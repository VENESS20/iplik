using Iplik.App.Editing;
using Iplik.App.Infrastructure;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.App.ViewModels;

/// <summary>
/// Açık bir not (sekme). Metin değişince 1 sn sonra (tek seferlik geciktirici) kaydedilir; kayıt
/// <see cref="VaultWriter.Save"/> ile ve açılıştaki değişme zamanı beklenerek yapılır. Dosya dışarıda değiştiyse:
/// kaydedilmemiş değişiklik yoksa sessizce yeniden yüklenir, varsa çakışma şeridi açılır.
/// </summary>
public sealed class NoteTabViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly VaultWriter _writer;
    private readonly IDebouncer _saveDebouncer;
    private string _path;
    private string _text;
    private bool _isDirty;
    private bool _hasConflict;
    private bool _isDeletedOnDisk;
    private bool _readMode;
    private string? _diskText;
    private string? _error;

    public NoteTabViewModel(string path, string text, DateTime modifiedUtc, VaultWriter writer, IDebouncerFactory timers)
    {
        _path = path;
        _text = text;
        LoadedModifiedUtc = modifiedUtc;
        _writer = writer;
        _saveDebouncer = timers.Create(SaveDelay, () => Save());
    }

    public string Path
    {
        get => _path;
        private set
        {
            if (Set(ref _path, value))
            {
                Raise(nameof(Title));
            }
        }
    }

    public string Title => VaultPath.NameOf(Path);

    public string FullPath => System.IO.Path.Combine(_writer.VaultRoot, Path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>Düzenleyicideki metin. Kullanıcı değiştirince kirli olur ve kayıt geciktiricisi kurulur.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
            {
                return;
            }

            _text = value;
            Raise();
            IsDirty = true;
            if (!HasConflict)
            {
                _saveDebouncer.Trigger();
            }
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set => Set(ref _isDirty, value);
    }

    /// <summary>Açılıştaki/son kayıttaki diskteki değişme zamanı.</summary>
    public DateTime LoadedModifiedUtc { get; private set; }

    public bool HasConflict
    {
        get => _hasConflict;
        private set => Set(ref _hasConflict, value);
    }

    public bool IsDeletedOnDisk
    {
        get => _isDeletedOnDisk;
        private set => Set(ref _isDeletedOnDisk, value);
    }

    /// <summary>Çakışmada diskteki sürüm.</summary>
    public string? DiskText
    {
        get => _diskText;
        private set => Set(ref _diskText, value);
    }

    public DateTime? DiskModifiedUtc { get; private set; }

    public bool ReadMode
    {
        get => _readMode;
        set => Set(ref _readMode, value);
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public string ConflictMessage => IsDeletedOnDisk
        ? "Bu not diskte artık yok (silindi veya taşındı)."
        : "Dosya dışarıda değişti.";

    /// <summary>Başarılı kayıttan sonra (dizinin güncellenmesi için).</summary>
    public event Action<NoteTabViewModel>? Saved;

    /// <summary>Kaydedilmemiş değişiklik varsa kaydeder. Başarılıysa (veya kaydedilecek bir şey yoksa) true.</summary>
    public bool Save()
    {
        _saveDebouncer.Cancel();
        if (!IsDirty)
        {
            return true;
        }

        if (HasConflict)
        {
            return false;
        }

        var result = _writer.Save(Path, Text, LoadedModifiedUtc == default ? null : LoadedModifiedUtc);
        if (result.Success)
        {
            IsDirty = false;
            Error = null;
            LoadedModifiedUtc = File.GetLastWriteTimeUtc(FullPath);
            Saved?.Invoke(this);
            return true;
        }

        if (result.Error == WriteError.Conflict)
        {
            ReadDiskIntoConflict();
            return false;
        }

        Error = "Kaydedilemedi: " + result.Message;
        return false;
    }

    /// <summary>Bekleyen otomatik kaydı hemen yapar.</summary>
    public void Flush()
    {
        if (_saveDebouncer.IsPending || IsDirty)
        {
            Save();
        }
    }

    /// <summary>Dizin, bu notun diskte değiştiğini bildirdi.</summary>
    public void OnDiskChanged()
    {
        if (!File.Exists(FullPath))
        {
            if (!IsDeletedOnDisk)
            {
                _saveDebouncer.Cancel();
                IsDeletedOnDisk = true;
                DiskText = null;
                DiskModifiedUtc = null;
                HasConflict = true;
                Raise(nameof(ConflictMessage));
            }

            return;
        }

        var modified = File.GetLastWriteTimeUtc(FullPath);
        if (modified == LoadedModifiedUtc && !IsDeletedOnDisk)
        {
            return; // kendi yazdığımız
        }

        string disk;
        try
        {
            disk = TextFormat.Decode(File.ReadAllBytes(FullPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
        if (disk == Text)
        {
            LoadedModifiedUtc = modified;
            IsDirty = false;
            ClearConflict();
            return;
        }

        if (!IsDirty && !HasConflict)
        {
            LoadFromDisk(disk, modified);
            return;
        }

        _saveDebouncer.Cancel();
        IsDeletedOnDisk = false;
        DiskText = disk;
        DiskModifiedUtc = modified;
        HasConflict = true;
        Raise(nameof(ConflictMessage));
    }

    /// <summary>Çakışma: diskteki sürümü al (benim değişikliklerim atılır; uygulama sürüm yedeği tutmaz, bu yüzden arayüz önce sorar).</summary>
    public void TakeDisk()
    {
        if (DiskText is not null && DiskModifiedUtc is { } m)
        {
            LoadFromDisk(DiskText, m);
        }

        ClearConflict();
    }

    /// <summary>Çakışma: benim sürümümü yaz (diskteki sürüm, yazıcının yedeğine girer ve geri alınabilir).</summary>
    public bool KeepMine()
    {
        LoadedModifiedUtc = File.Exists(FullPath) ? File.GetLastWriteTimeUtc(FullPath) : default;
        ClearConflict();
        IsDirty = true;
        return Save();
    }

    /// <summary>Not yeniden adlandırıldı/taşındı: sekme yeni yolu izler.</summary>
    public void Retarget(string newPath)
    {
        Path = newPath;
        if (File.Exists(FullPath) && !IsDirty)
        {
            LoadedModifiedUtc = File.GetLastWriteTimeUtc(FullPath);
        }
    }

    public IReadOnlyList<DiffLine> Diff() => LineDiff.Compute(DiskText ?? string.Empty, Text);

    /// <summary>Okuma görünümünde görev kutusunu çevirir.</summary>
    public void ToggleTaskLine(int line)
    {
        var lines = Text.Split('\n');
        if (line < 0 || line >= lines.Length)
        {
            return;
        }

        string raw = lines[line].TrimEnd('\r');
        string? toggled = EditorText.ToggleTask(raw);
        if (toggled is null)
        {
            return;
        }

        lines[line] = lines[line].EndsWith('\r') ? toggled + "\r" : toggled;
        Text = string.Join('\n', lines);
    }

    public void Dispose() => _saveDebouncer.Dispose();

    private void LoadFromDisk(string text, DateTime modified)
    {
        _saveDebouncer.Cancel();
        _text = text;
        LoadedModifiedUtc = modified;
        IsDirty = false;
        Raise(nameof(Text));
    }

    private void ReadDiskIntoConflict()
    {
        if (File.Exists(FullPath))
        {
            try
            {
                DiskText = TextFormat.Decode(File.ReadAllBytes(FullPath));
                DiskModifiedUtc = File.GetLastWriteTimeUtc(FullPath);
                IsDeletedOnDisk = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Error = "Diskteki sürüm okunamadı: " + ex.Message;
                return;
            }
        }
        else
        {
            DiskText = null;
            DiskModifiedUtc = null;
            IsDeletedOnDisk = true;
        }

        HasConflict = true;
        Raise(nameof(ConflictMessage));
    }

    private void ClearConflict()
    {
        HasConflict = false;
        IsDeletedOnDisk = false;
        DiskText = null;
        DiskModifiedUtc = null;
        Raise(nameof(ConflictMessage));
    }
}
