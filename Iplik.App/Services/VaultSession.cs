using Iplik.App.Infrastructure;
using Iplik.Core.Index;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.App.Services;

public enum RawChangeKind
{
    Created,
    Changed,
    Deleted,
    Renamed,
    Overflow,
}

/// <param name="Path">Kasaya göreli yol ('/' ayırıcılı).</param>
public sealed record RawChange(RawChangeKind Kind, string Path, string? OldPath = null, bool IsDirectory = false);

/// <summary>
/// Dosya izleyici olaylarını dizin değişikliklerine çevirir (saf mantık, testlenebilir).
/// Klasör olayları veya taşma tam yeniden taramayı gerektirir (<c>null</c> döner).
/// </summary>
public static class ChangeCollector
{
    public static IReadOnlyList<VaultChange>? ToVaultChanges(IReadOnlyList<RawChange> raw, VaultSnapshot current)
    {
        var result = new List<VaultChange>();
        foreach (var r in raw)
        {
            if (r.Kind == RawChangeKind.Overflow || r.IsDirectory)
            {
                return null;
            }

            bool isNote = VaultPath.HasNoteExtension(r.Path) && !DiskVaultSource.IsIgnoredPath(r.Path) && !IsHiddenName(r.Path);
            switch (r.Kind)
            {
                case RawChangeKind.Created:
                case RawChangeKind.Changed:
                    if (isNote)
                    {
                        result.Add(new VaultChange(r.Kind == RawChangeKind.Created ? VaultChangeKind.Created : VaultChangeKind.Changed, r.Path));
                    }

                    break;

                case RawChangeKind.Deleted:
                    if (isNote)
                    {
                        result.Add(new VaultChange(VaultChangeKind.Deleted, r.Path));
                    }
                    else if (!VaultPath.HasNoteExtension(r.Path) && HasNotesUnder(current, r.Path))
                    {
                        return null; // silinen bir klasör
                    }

                    break;

                case RawChangeKind.Renamed:
                    bool oldWasNote = r.OldPath is not null && VaultPath.HasNoteExtension(r.OldPath)
                                      && !DiskVaultSource.IsIgnoredPath(r.OldPath) && !IsHiddenName(r.OldPath);
                    if (!oldWasNote && !isNote && r.OldPath is not null && HasNotesUnder(current, r.OldPath))
                    {
                        return null; // yeniden adlandırılan bir klasör
                    }

                    if (oldWasNote && isNote)
                    {
                        result.Add(new VaultChange(VaultChangeKind.Renamed, r.Path, r.OldPath));
                    }
                    else if (oldWasNote)
                    {
                        result.Add(new VaultChange(VaultChangeKind.Deleted, r.OldPath!));
                    }
                    else if (isNote)
                    {
                        result.Add(new VaultChange(VaultChangeKind.Created, r.Path)); // örn. geçici dosyadan atomik yer değiştirme
                    }

                    break;
            }
        }

        return result;
    }

    private static bool IsHiddenName(string path) => VaultPath.NameOf(path).StartsWith('.');

    private static bool HasNotesUnder(VaultSnapshot snapshot, string folder)
    {
        string prefix = TurkishText.FoldCase(VaultPath.Normalize(folder).TrimEnd('/')) + "/";
        return snapshot.Notes.Any(n => TurkishText.FoldCase(n.Path).StartsWith(prefix, StringComparison.Ordinal));
    }
}

/// <summary>
/// Açık kasanın yaşam döngüsü: arka planda (önbellekle) dizinleme, olay tabanlı dosya izleme (300 ms toplama,
/// yoklama yok), değişmez dizin görüntüsünün güncellenmesi ve çıkışta önbelleğin yazılması.
/// <see cref="SnapshotChanged"/> her zaman arayüz iş parçacığında çağrılır.
/// </summary>
public sealed class VaultSession : IDisposable
{
    private readonly object _gate = new();
    private readonly IUiDispatcher _ui;
    private readonly AppPaths _paths;
    private readonly List<RawChange> _pending = new();
    private readonly Timer _collectTimer;
    private FileSystemWatcher? _watcher;
    private VaultSnapshot _snapshot = VaultIndex.Build(new MemoryVaultSource());
    private bool _disposed;
    private int _working;

    private readonly bool _watch;

    /// <param name="watch">false: dosya izleyici başlatılmaz (testler; değişiklikler <see cref="Notify"/> ile bildirilir).</param>
    public VaultSession(string root, AppPaths paths, IUiDispatcher ui, bool watch = true)
    {
        Root = Path.GetFullPath(root);
        _paths = paths;
        _ui = ui;
        _watch = watch;
        Source = new DiskVaultSource(Root);
        Writer = new VaultWriter(Root, paths.BackupDir, JournalSources.User);
        _collectTimer = new Timer(_ => ProcessPending(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public string Root { get; }

    public DiskVaultSource Source { get; }

    public VaultWriter Writer { get; }

    public VaultSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    public bool IsReady { get; private set; }

    /// <summary>
    /// true dönerse (örn. tam ekran oyun) bekleyen dizin yenilemesi 10 sn sonraya ertelenir; değişiklikler kaybolmaz.
    /// </summary>
    public Func<bool>? IsBusy { get; set; }

    /// <summary>Yeni görüntü ve (artımlıysa) değişiklikler; tam yeniden taramada değişiklik listesi null.</summary>
    public event Action<VaultSnapshot, IReadOnlyList<VaultChange>?>? SnapshotChanged;

    /// <summary>Arka planda dizinler, sonra izlemeyi başlatır.</summary>
    public Task StartAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        IReadOnlyDictionary<string, CachedNote>? cache = null;
        string cacheFile = _paths.CacheFileFor(Root);
        try
        {
            if (File.Exists(cacheFile))
            {
                using var fs = File.OpenRead(cacheFile);
                cache = IndexCache.TryLoad(fs);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("önbellek okuma", ex);
        }

        var snapshot = VaultIndex.Build(Source, cache, ct);
        bool startWatcher;
        lock (_gate)
        {
            _snapshot = snapshot;
            startWatcher = _watch && !_disposed;
        }

        if (startWatcher)
        {
            StartWatcher();
        }

        IsReady = true;
        if (!_disposed)
        {
            _ui.Post(() => SnapshotChanged?.Invoke(snapshot, null));
        }
    }, ct);

    /// <summary>Kendi yazdıklarımızın da hemen görünmesi için (izleyiciyi beklemeden) değişiklik bildirir.</summary>
    public void Notify(params VaultChange[] changes)
    {
        if (changes.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            _snapshot = _snapshot.Apply(changes, Source);
        }

        var s = Snapshot;
        _ui.Post(() => SnapshotChanged?.Invoke(s, changes));
    }

    /// <summary>Tam yeniden tarama (arka planda).</summary>
    public Task RescanAsync() => Task.Run(Rescan);

    public void SaveCache()
    {
        try
        {
            string file = _paths.CacheFileFor(Root);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var ms = new MemoryStream();
            IndexCache.Save(Snapshot, ms);
            File.WriteAllBytes(file, ms.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("önbellek yazma", ex);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _watcher?.Dispose();
        _collectTimer.Dispose();
    }

    private void StartWatcher()
    {
        var w = new FileSystemWatcher(Root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        w.Created += (_, e) => Enqueue(new RawChange(RawChangeKind.Created, Rel(e.FullPath), null, Directory.Exists(e.FullPath)));
        w.Changed += (_, e) =>
        {
            if (!Directory.Exists(e.FullPath))
            {
                Enqueue(new RawChange(RawChangeKind.Changed, Rel(e.FullPath)));
            }
        };
        w.Deleted += (_, e) => Enqueue(new RawChange(RawChangeKind.Deleted, Rel(e.FullPath)));
        w.Renamed += (_, e) => Enqueue(new RawChange(RawChangeKind.Renamed, Rel(e.FullPath), Rel(e.OldFullPath), Directory.Exists(e.FullPath)));
        w.Error += (_, _) => Enqueue(new RawChange(RawChangeKind.Overflow, string.Empty));
        w.EnableRaisingEvents = true;
        _watcher = w;
    }

    private string Rel(string full) => Path.GetRelativePath(Root, full).Replace('\\', '/');

    private void Enqueue(RawChange change)
    {
        if (change.Path.Equals(".iplik", StringComparison.OrdinalIgnoreCase)
            || change.Path.StartsWith(".iplik/", StringComparison.OrdinalIgnoreCase)
            || change.Path.Equals(".git", StringComparison.OrdinalIgnoreCase)
            || change.Path.StartsWith(".git/", StringComparison.OrdinalIgnoreCase))
        {
            return; // kendi durum dosyalarımız ve Git iç dosyaları: hızlı ele
        }

        lock (_pending)
        {
            _pending.Add(change);
        }

        ScheduleCollect(300); // tek seferlik; sürekli zamanlayıcı yok
    }

    private void ScheduleCollect(int delayMs)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _collectTimer.Change(delayMs, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void ProcessPending()
    {
        if (Interlocked.Exchange(ref _working, 1) == 1)
        {
            ScheduleCollect(300); // önceki iş sürüyor, biraz sonra tekrar dene
            return;
        }

        try
        {
            if (IsBusy?.Invoke() == true)
            {
                ScheduleCollect(10_000);
                return;
            }

            List<RawChange> batch;
            lock (_pending)
            {
                batch = _pending.ToList();
                _pending.Clear();
            }

            if (batch.Count == 0 || _disposed)
            {
                return;
            }

            var changes = ChangeCollector.ToVaultChanges(batch, Snapshot);
            if (changes is null)
            {
                Rescan();
                return;
            }

            if (changes.Count == 0)
            {
                return;
            }

            VaultSnapshot s;
            lock (_gate)
            {
                _snapshot = _snapshot.Apply(changes, Source);
                s = _snapshot;
            }

            _ui.Post(() => SnapshotChanged?.Invoke(s, changes));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("izleyici", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _working, 0);
        }
    }

    /// <summary>Tam yeniden tarama (çağıran iş parçacığında).</summary>
    public void Rescan()
    {
        var s = VaultIndex.Build(Source);
        lock (_gate)
        {
            _snapshot = s;
        }

        _ui.Post(() => SnapshotChanged?.Invoke(s, null));
    }
}
