using System.Globalization;
using Iplik.Core.Index;
using Iplik.Core.Settings;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.Mcp;

/// <summary>
/// MCP sunucusunun kasa erişimi. Her çağrıda diskteki değişiklikleri artımlı olarak alır (uygulama, Obsidian
/// veya Git aynı anda değiştiriyor olabilir) ve Claude'a yalnız gizli olmayan notların görünümünü verir.
/// Ayarlar her çağrıda (dosya değiştiyse) yeniden okunur; böylece "Claude not yazabilsin" kapatılınca yazma
/// araçları çalışan sunucuda da hemen reddedilir.
/// </summary>
public sealed class VaultService
{
    private readonly object _gate = new();
    private readonly DiskVaultSource _source;
    private readonly string? _settingsPath;
    private VaultSnapshot _snapshot;
    private IplikSettings _settings;
    private DateTime _settingsStamp;

    public VaultService(string vaultRoot, string? settingsPath, string backupDirectory, AccessLog log, IClock? clock = null)
    {
        VaultRoot = Path.GetFullPath(vaultRoot);
        if (!Directory.Exists(VaultRoot))
        {
            throw new DirectoryNotFoundException($"Kasa klasörü bulunamadı: {VaultRoot}");
        }

        _settingsPath = settingsPath;
        Clock = clock ?? SystemClock.Instance;
        Log = log;
        _source = new DiskVaultSource(VaultRoot);
        _settings = LoadSettings();
        _snapshot = VaultIndex.Build(_source);
        Writer = new VaultWriter(VaultRoot, backupDirectory, JournalSources.Claude, Clock);
        AllowWriteAtStartup = _settings.Claude.AllowWrite;
        AllowEditAtStartup = _settings.Claude.CanEdit;
    }

    public string VaultRoot { get; }

    public IClock Clock { get; }

    public AccessLog Log { get; }

    public VaultWriter Writer { get; }

    /// <summary>Sunucu başlarken yazma izni açık mıydı (yazma araçları yalnız o zaman listelenir).</summary>
    public bool AllowWriteAtStartup { get; }

    /// <summary>Sunucu başlarken düzenleme izni (yazma + düzenleme) açık mıydı (düzenleme araçları yalnız o zaman listelenir).</summary>
    public bool AllowEditAtStartup { get; }

    public IplikSettings Settings
    {
        get
        {
            lock (_gate)
            {
                if (_settingsPath is not null)
                {
                    DateTime stamp = File.Exists(_settingsPath) ? File.GetLastWriteTimeUtc(_settingsPath) : default;
                    if (stamp != _settingsStamp)
                    {
                        _settings = LoadSettings();
                    }
                }

                return _settings;
            }
        }
    }

    public ClaudeVisibility Visibility => Settings.Claude.ToVisibility();

    /// <summary>Güncel ve Claude'a görünür dizin.</summary>
    public VaultSnapshot Visible() => Current().WithoutHidden(Visibility);

    /// <summary>Gizli notlar dahil güncel dizin (yalnız iç denetimler için; içeriği Claude'a verilmez).</summary>
    public VaultSnapshot Current()
    {
        lock (_gate)
        {
            // NTFS dosya kimliği (OrdinalIgnoreCase): "Ismail.md" ve "İsmail.md" birlikte var olabilir; çakışmasın.
            var onDisk = new Dictionary<string, VaultFileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in _source.EnumerateNotes())
            {
                onDisk[f.Path] = f;
            }

            var known = new Dictionary<string, NoteEntry>(_snapshot.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var n in _snapshot.Notes)
            {
                known[n.Path] = n;
            }
            var changes = new List<VaultChange>();
            foreach (var (key, file) in onDisk)
            {
                if (!known.TryGetValue(key, out var note))
                {
                    changes.Add(new VaultChange(VaultChangeKind.Created, file.Path));
                }
                else if (note.Length != file.Length || note.ModifiedUtc != file.ModifiedUtc || note.Path != file.Path)
                {
                    changes.Add(note.Path != file.Path
                        ? new VaultChange(VaultChangeKind.Renamed, file.Path, note.Path)
                        : new VaultChange(VaultChangeKind.Changed, file.Path));
                }
            }

            foreach (var (key, note) in known)
            {
                if (!onDisk.ContainsKey(key))
                {
                    changes.Add(new VaultChange(VaultChangeKind.Deleted, note.Path));
                }
            }

            if (changes.Count > 0)
            {
                _snapshot = _snapshot.Apply(changes, _source);
            }

            return _snapshot;
        }
    }

    /// <summary>Bugünün notunun yolu (yerel saate göre).</summary>
    public string TodayPath()
    {
        var s = Settings;
        string name = Clock.UtcNow.ToLocalTime().ToString(s.DailyFormat, CultureInfo.InvariantCulture);
        return (s.DailyFolder.Length > 0 ? s.DailyFolder + "/" : string.Empty) + name + VaultPath.NoteExtension;
    }

    private IplikSettings LoadSettings()
    {
        if (_settingsPath is null)
        {
            return new IplikSettings();
        }

        _settingsStamp = File.Exists(_settingsPath) ? File.GetLastWriteTimeUtc(_settingsPath) : default;
        return IplikSettings.Load(_settingsPath, out _);
    }
}

/// <summary>
/// <c>mcp.log</c>: yalnız zaman, araç adı, kasaya göreli yol ve sonuç. Not içeriği ve arama metni ASLA yazılmaz.
/// </summary>
public sealed class AccessLog
{
    private readonly string? _path;
    private readonly object _gate = new();

    public AccessLog(string? path) => _path = path;

    public void Write(string tool, string? relativePath, string status)
    {
        if (_path is null)
        {
            return;
        }

        string line = string.Join('\t',
            DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            tool,
            Clean(relativePath) ?? "-",
            status) + Environment.NewLine;
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                File.AppendAllText(_path, line);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Günlük yazılamazsa araç yine çalışır.
        }
    }

    private static string? Clean(string? s)
        => s is null ? null : new string(s.Where(c => !char.IsControl(c) && c != '\t').Take(260).ToArray());
}
