using Iplik.Core.Parsing;
using Iplik.Core.Paths;
using Iplik.Core.Text;

namespace Iplik.Core.Writing;

public enum WriteError
{
    None,
    InvalidPath,
    NotFound,
    AlreadyExists,
    Conflict,
    HeadingNotFound,
    AmbiguousHeading,
    NothingToUndo,
    IoError,
}

public sealed record WriteResult(bool Success, WriteError Error, string? Path, string? Message, JournalEntry? Entry)
{
    internal static WriteResult Ok(string? path, JournalEntry? entry) => new(true, WriteError.None, path, null, entry);

    internal static WriteResult Fail(WriteError error, string message, string? path = null) => new(false, error, path, message, null);
}

/// <summary>
/// Kasaya yazmanın TEK kapısı (uygulama ve MCP). Bütün yollar <see cref="VaultPaths"/> ile doğrulanır,
/// bütün yazmalar atomiktir, dosyanın BOM ve satır sonu biçimi korunur, değişen içerik önce yedeklenir ve
/// her işlem <c>.iplik/gunluk.json</c> günlüğüne geri alınabilir biçimde yazılır. Hiçbir işlem notu kalıcı
/// silmez; yalnız <see cref="DeleteForever"/> ve <see cref="PurgeTrash"/> çöpteki dosyaları siler.
/// </summary>
public sealed class VaultWriter
{
    private readonly VaultState _state;
    private readonly BackupStore _backups;
    private readonly IClock _clock;

    /// <param name="backupDirectory">Kasa dışında sürüm yedekleri klasörü (örn. <c>%LocalAppData%\Iplik\yedek</c>).</param>
    /// <param name="source">Günlükte görünecek kaynak: <see cref="JournalSources.User"/> veya <see cref="JournalSources.Claude"/>.</param>
    public VaultWriter(string vaultRoot, string backupDirectory, string source = JournalSources.User, IClock? clock = null)
    {
        string full = Path.GetFullPath(vaultRoot);
        VaultRoot = Path.GetPathRoot(full) == full ? full : full.TrimEnd(Path.DirectorySeparatorChar);
        Source = source;
        _clock = clock ?? SystemClock.Instance;
        _state = new VaultState(VaultRoot);
        _backups = new BackupStore(backupDirectory, _clock);
    }

    public string VaultRoot { get; }

    public string Source { get; }

    public BackupStore Backups => _backups;

    // ---------------------------------------------------------------- not yazma

    /// <summary>
    /// Var olan notu kaydeder (yoksa oluşturur). <paramref name="expectedModifiedUtc"/> verilirse ve dosya
    /// o zamandan sonra dışarıda değiştiyse yazmaz, <see cref="WriteError.Conflict"/> döner.
    /// </summary>
    public WriteResult Save(string relativePath, string text, DateTime? expectedModifiedUtc = null)
    {
        if (!Resolve(relativePath, out var safe, out var fail))
        {
            return fail!;
        }

        return Guard(safe!.Relative, () => _state.WithLock(() =>
        {
            if (!File.Exists(safe.Full))
            {
                return CreateCore(safe, text, JournalKind.Create);
            }

            if (expectedModifiedUtc is { } expected && File.GetLastWriteTimeUtc(safe.Full) != expected)
            {
                return WriteResult.Fail(WriteError.Conflict, "Dosya dışarıda değişti.", safe.Relative);
            }

            byte[] before = File.ReadAllBytes(safe.Full);
            byte[] after = TextFormat.Detect(before).Encode(text);
            if (before.AsSpan().SequenceEqual(after))
            {
                return WriteResult.Ok(safe.Relative, null);
            }

            return ReplaceContent(safe, before, after, JournalKind.Save);
        }));
    }

    /// <summary>Yeni not oluşturur. Dosya varsa ASLA üzerine yazmaz.</summary>
    public WriteResult Create(string relativePath, string text)
    {
        if (!Resolve(relativePath, out var safe, out var fail))
        {
            return fail!;
        }

        return Guard(safe!.Relative, () => _state.WithLock(() =>
            File.Exists(safe.Full) || Directory.Exists(safe.Full)
                ? WriteResult.Fail(WriteError.AlreadyExists, "Bu adla bir not zaten var.", safe.Relative)
                : CreateCore(safe, text, JournalKind.Create)));
    }

    /// <summary>
    /// Notun sonuna veya <paramref name="underHeading"/> başlığının bölümünün sonuna (bir sonraki aynı/üst
    /// düzey başlıktan önce) ekler. Var olan metni değiştirmez.
    /// </summary>
    public WriteResult Append(string relativePath, string text, string? underHeading = null)
    {
        if (!Resolve(relativePath, out var safe, out var fail))
        {
            return fail!;
        }

        return Guard(safe!.Relative, () => _state.WithLock(() =>
        {
            if (!File.Exists(safe.Full))
            {
                return WriteResult.Fail(WriteError.NotFound, "Not bulunamadı.", safe.Relative);
            }

            byte[] before = File.ReadAllBytes(safe.Full);
            var format = TextFormat.Detect(before);
            string current = TextFormat.Decode(before).Replace("\r\n", "\n", StringComparison.Ordinal);
            int insertAt = current.Length;

            if (!string.IsNullOrWhiteSpace(underHeading))
            {
                var parsed = NoteParser.Parse(safe.Relative, current);
                string wanted = TurkishText.FoldCase(underHeading.Trim().TrimStart('#').Trim());
                var heading = parsed.Headings.FirstOrDefault(h => TurkishText.FoldCase(h.Text) == wanted);
                if (heading is null)
                {
                    return WriteResult.Fail(WriteError.HeadingNotFound, $"Başlık bulunamadı: {underHeading}", safe.Relative);
                }

                var next = parsed.Headings.FirstOrDefault(h => h.Line > heading.Line && h.Level <= heading.Level);
                insertAt = next is null ? current.Length : next.Span.Start;

                // Bölüm sonundaki boş satırların önüne ekle.
                while (insertAt > 0 && insertAt <= current.Length && insertAt >= 2 && current[insertAt - 1] == '\n' && current[insertAt - 2] == '\n')
                {
                    insertAt--;
                }
            }

            string addition = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n";
            string prefix = insertAt > 0 && current[insertAt - 1] != '\n' ? "\n" : string.Empty;
            string updated = current[..insertAt] + prefix + addition + current[insertAt..];
            return ReplaceContent(safe, before, format.Encode(updated), JournalKind.Append);
        }));
    }

    /// <summary>
    /// <paramref name="heading"/> başlığının bölüm gövdesini <paramref name="newBody"/> ile değiştirir. Başlık satırı
    /// korunur; gövde, başlığın altından bir sonraki aynı/üst düzey başlığa kadardır (alt başlıklar dahil). Önceki
    /// içerik yedeklenir ve işlem geri alınabilir. Başlık notta birden çok kez geçiyorsa hiçbir şey yapmaz
    /// (<see cref="WriteError.AmbiguousHeading"/>). Boş <paramref name="newBody"/> bölümü boşaltır.
    /// </summary>
    public WriteResult ReplaceSection(string relativePath, string heading, string newBody)
    {
        if (!Resolve(relativePath, out var safe, out var fail))
        {
            return fail!;
        }

        return Guard(safe!.Relative, () => _state.WithLock(() =>
        {
            if (!File.Exists(safe.Full))
            {
                return WriteResult.Fail(WriteError.NotFound, "Not bulunamadı.", safe.Relative);
            }

            byte[] before = File.ReadAllBytes(safe.Full);
            var format = TextFormat.Detect(before);
            string current = TextFormat.Decode(before).Replace("\r\n", "\n", StringComparison.Ordinal);
            var parsed = NoteParser.Parse(safe.Relative, current);
            string wanted = TurkishText.FoldCase((heading ?? string.Empty).Trim().TrimStart('#').Trim());
            var matches = parsed.Headings.Where(h => TurkishText.FoldCase(h.Text) == wanted).ToList();
            if (wanted.Length == 0 || matches.Count == 0)
            {
                return WriteResult.Fail(WriteError.HeadingNotFound, $"Başlık bulunamadı: {heading}", safe.Relative);
            }

            if (matches.Count > 1)
            {
                return WriteResult.Fail(WriteError.AmbiguousHeading, $"Bu başlık notta {matches.Count} kez geçiyor: {heading}", safe.Relative);
            }

            var target = matches[0];
            int lineEnd = current.IndexOf('\n', target.Span.Start);
            int bodyStart = lineEnd < 0 ? current.Length : lineEnd + 1;
            var next = parsed.Headings.FirstOrDefault(h => h.Line > target.Line && h.Level <= target.Level);
            int bodyEnd = next?.Span.Start ?? current.Length;

            string head = current[..bodyStart];
            if (!head.EndsWith('\n'))
            {
                head += "\n";
            }

            string body = newBody.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n');
            string tail = current[bodyEnd..];
            string middle = (body.Length > 0 ? body + "\n" : string.Empty) + (tail.Length > 0 ? "\n" : string.Empty);
            string updated = head + middle + tail;
            if (updated == current)
            {
                return WriteResult.Ok(safe.Relative, null);
            }

            return ReplaceContent(safe, before, format.Encode(updated), JournalKind.Save);
        }));
    }

    // ---------------------------------------------------------------- çöp

    /// <summary>Notu <c>.iplik/cop/</c> altına (aynı göreli yolla) taşır. Kalıcı silmez.</summary>
    public WriteResult MoveToTrash(string relativePath)
    {
        if (!Resolve(relativePath, out var safe, out var fail))
        {
            return fail!;
        }

        return Guard(safe!.Relative, () => _state.WithLock(() =>
        {
            if (!File.Exists(safe.Full))
            {
                return WriteResult.Fail(WriteError.NotFound, "Not bulunamadı.", safe.Relative);
            }

            string trashFull = FileOps.UniqueName(FileOps.ToFull(VaultRoot, VaultState.TrashFolder + "/" + safe.Relative));
            Directory.CreateDirectory(Path.GetDirectoryName(trashFull)!);
            File.Move(safe.Full, trashFull);
            string trashRel = FileOps.ToRelative(VaultRoot, trashFull);

            var items = _state.ReadTrash();
            items.Add(new TrashItem { TrashPath = trashRel, OriginalPath = safe.Relative, DeletedUtc = _clock.UtcNow, Source = Source });
            _state.WriteTrash(items);

            var entry = NewEntry(JournalKind.Trash, new FileChange { OldPath = safe.Relative, Path = trashRel, AfterHash = FileOps.HashFile(trashFull) });
            return WriteResult.Ok(trashRel, Record(entry));
        }));
    }

    public IReadOnlyList<TrashItem> ListTrash()
        => _state.WithLock(() => _state.ReadTrash()
            .Where(t => File.Exists(FileOps.ToFull(VaultRoot, t.TrashPath)))
            .OrderByDescending(t => t.DeletedUtc)
            .ToList());

    /// <summary>Çöpteki notu özgün yerine geri koyar. Orada yeni bir not varsa <see cref="WriteError.AlreadyExists"/>.</summary>
    public WriteResult RestoreFromTrash(string trashPath)
        => Guard(trashPath, () => _state.WithLock(() => RestoreCore(trashPath, recordEntry: true)));

    /// <summary>Çöpteki notu KALICI siler (arayüz önce onay almalı). Geri alınamaz.</summary>
    public WriteResult DeleteForever(string trashPath)
        => Guard(trashPath, () => _state.WithLock(() =>
        {
            var items = _state.ReadTrash();
            var item = items.FirstOrDefault(t => string.Equals(t.TrashPath, trashPath, StringComparison.OrdinalIgnoreCase));
            if (item is null || !TryTrashFull(item.TrashPath, out string full))
            {
                return WriteResult.Fail(WriteError.NotFound, "Çöpte bulunamadı.", trashPath);
            }

            if (File.Exists(full))
            {
                File.Delete(full);
            }

            items.Remove(item);
            _state.WriteTrash(items);
            return WriteResult.Ok(trashPath, Record(NewEntry(JournalKind.DeleteForever, new FileChange { OldPath = trashPath })));
        }));

    /// <summary>Çöpte <paramref name="retentionDays"/> günden eski notları kalıcı siler. Silinen sayısını döndürür.</summary>
    public int PurgeTrash(int retentionDays)
        => _state.WithLock(() =>
        {
            var limit = _clock.UtcNow.AddDays(-Math.Max(0, retentionDays));
            var items = _state.ReadTrash();
            int removed = 0;
            foreach (var item in items.Where(t => t.DeletedUtc < limit).ToList())
            {
                if (TryTrashFull(item.TrashPath, out string full) && File.Exists(full))
                {
                    File.Delete(full);
                }

                items.Remove(item);
                removed++;
            }

            if (removed > 0)
            {
                _state.WriteTrash(items);
            }

            return removed;
        });

    // ---------------------------------------------------------------- yeniden adlandırma

    /// <summary>
    /// <see cref="RenamePlanner"/> planını tek işlem olarak uygular: önce bağlantı düzenlemeleri, sonra taşımalar.
    /// Planlanan bir dosya plandan sonra değiştiyse hiçbir şey yapmadan <see cref="WriteError.Conflict"/> döner.
    /// Bir adım başarısız olursa yapılanlar geri alınır.
    /// </summary>
    public WriteResult Apply(RenamePlan plan)
        => Guard(plan.Moves.FirstOrDefault()?.From ?? string.Empty, () => _state.WithLock(() =>
        {
            var moves = new List<(SafePath From, SafePath To)>();
            foreach (var move in plan.Moves)
            {
                var from = VaultPaths.TryResolve(VaultRoot, move.From);
                var to = VaultPaths.TryResolve(VaultRoot, move.To);
                if (from is null || to is null)
                {
                    return WriteResult.Fail(WriteError.InvalidPath, $"Geçersiz yol: {move.From} → {move.To}");
                }

                if (!File.Exists(from.Full))
                {
                    return WriteResult.Fail(WriteError.NotFound, "Not bulunamadı.", move.From);
                }

                bool caseOnly = string.Equals(from.Full, to.Full, StringComparison.OrdinalIgnoreCase);
                if (!caseOnly && (File.Exists(to.Full) || Directory.Exists(to.Full)))
                {
                    return WriteResult.Fail(WriteError.AlreadyExists, "Hedefte bir not zaten var.", move.To);
                }

                moves.Add((from, to));
            }

            var edits = new List<(SafePath Path, byte[] Before, byte[] After)>();
            foreach (var edit in plan.Edits)
            {
                var safe = VaultPaths.TryResolve(VaultRoot, edit.Path);
                if (safe is null || !File.Exists(safe.Full))
                {
                    return WriteResult.Fail(WriteError.NotFound, "Düzenlenecek not bulunamadı.", edit.Path);
                }

                byte[] before = File.ReadAllBytes(safe.Full);
                if (TextFormat.Decode(before) != edit.OldText)
                {
                    return WriteResult.Fail(WriteError.Conflict, "Not plandan sonra değişti; planı yeniden oluşturun.", edit.Path);
                }

                edits.Add((safe, before, TextFormat.Detect(before).Encode(edit.NewText)));
            }

            var changes = new Dictionary<string, FileChange>(StringComparer.OrdinalIgnoreCase);
            var doneEdits = new List<(SafePath Path, byte[] Before)>();
            var doneMoves = new List<(SafePath From, SafePath To)>();
            try
            {
                foreach (var (path, before, after) in edits)
                {
                    string backup = _backups.Put(path.Relative, before);
                    FileOps.WriteAtomic(path.Full, after);
                    doneEdits.Add((path, before));
                    changes[path.Relative] = new FileChange { OldPath = path.Relative, Path = path.Relative, BackupId = backup };
                }

                foreach (var (from, to) in moves)
                {
                    MoveFile(from.Full, to.Full);
                    doneMoves.Add((from, to));
                    if (!changes.TryGetValue(from.Relative, out var change))
                    {
                        changes[from.Relative] = change = new FileChange { OldPath = from.Relative };
                    }

                    change.Path = to.Relative;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                foreach (var (from, to) in Enumerable.Reverse(doneMoves))
                {
                    TryIgnore(() => MoveFile(to.Full, from.Full));
                }

                foreach (var (path, before) in Enumerable.Reverse(doneEdits))
                {
                    TryIgnore(() => FileOps.WriteAtomic(path.Full, before));
                }

                return WriteResult.Fail(WriteError.IoError, "Yeniden adlandırma tamamlanamadı, değişiklikler geri alındı: " + ex.Message);
            }

            foreach (var change in changes.Values)
            {
                change.AfterHash = FileOps.HashFile(FileOps.ToFull(VaultRoot, change.Path!));
            }

            var entry = NewEntry(JournalKind.Rename, changes.Values.ToArray());
            return WriteResult.Ok(moves.Count > 0 ? moves[0].To.Relative : null, Record(entry));
        }));

    // ---------------------------------------------------------------- günlük ve geri alma

    /// <summary>İşlem günlüğü, en yeni önce.</summary>
    public IReadOnlyList<JournalEntry> Journal()
        => _state.WithLock(() => Enumerable.Reverse(_state.ReadJournal()).ToList());

    /// <summary>Verilen kaynağın (null = herhangi) en son geri alınabilir işlemini geri alır.</summary>
    public WriteResult UndoLast(string? source = null)
    {
        var last = Journal().FirstOrDefault(e => !e.Undone && e.Kind is not (JournalKind.Undo or JournalKind.DeleteForever)
                                                 && (source is null || e.Source == source));
        return last is null ? WriteResult.Fail(WriteError.NothingToUndo, "Geri alınacak işlem yok.") : Undo(last.Id);
    }

    /// <summary>
    /// İşlemi geri alır. Etkilenen dosyalardan biri işlemden sonra değiştiyse hiçbir şey yapmaz ve
    /// <see cref="WriteError.Conflict"/> döner (sonraki düzenlemeler asla ezilmez).
    /// </summary>
    public WriteResult Undo(string entryId)
        => Guard(entryId, () => _state.WithLock(() =>
        {
            var journal = _state.ReadJournal();
            var entry = journal.FirstOrDefault(e => e.Id == entryId);
            if (entry is null || entry.Undone || entry.Kind is JournalKind.Undo or JournalKind.DeleteForever)
            {
                return WriteResult.Fail(WriteError.NothingToUndo, "Bu işlem geri alınamaz.");
            }

            foreach (var change in entry.Changes)
            {
                if (change.Path is null)
                {
                    continue;
                }

                string full = FileOps.ToFull(VaultRoot, change.Path);
                if (FileOps.HashFile(full) != change.AfterHash)
                {
                    return WriteResult.Fail(WriteError.Conflict, "Dosya bu işlemden sonra değişti; geri alınamaz.", change.Path);
                }

                if (change.OldPath is not null && change.OldPath != change.Path && entry.Kind != JournalKind.Restore
                    && File.Exists(FileOps.ToFull(VaultRoot, change.OldPath))
                    && !string.Equals(change.OldPath, change.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return WriteResult.Fail(WriteError.AlreadyExists, "Özgün konumda yeni bir not var.", change.OldPath);
                }

                if (change.BackupId is not null && _backups.Get(change.BackupId) is null)
                {
                    return WriteResult.Fail(WriteError.NothingToUndo, "Yedek bulunamadı.", change.Path);
                }
            }

            var undoChanges = new List<FileChange>();
            switch (entry.Kind)
            {
                case JournalKind.Create:
                    foreach (var c in entry.Changes)
                    {
                        // Oluşturmanın geri alınması da notu silmez: çöpe taşır.
                        string trashFull = FileOps.UniqueName(FileOps.ToFull(VaultRoot, VaultState.TrashFolder + "/" + c.Path));
                        Directory.CreateDirectory(Path.GetDirectoryName(trashFull)!);
                        File.Move(FileOps.ToFull(VaultRoot, c.Path!), trashFull);
                        string trashRel = FileOps.ToRelative(VaultRoot, trashFull);
                        var items = _state.ReadTrash();
                        items.Add(new TrashItem { TrashPath = trashRel, OriginalPath = c.Path!, DeletedUtc = _clock.UtcNow, Source = Source });
                        _state.WriteTrash(items);
                        undoChanges.Add(new FileChange { OldPath = c.Path, Path = trashRel, AfterHash = FileOps.HashFile(trashFull) });
                    }

                    break;

                case JournalKind.Save:
                case JournalKind.Append:
                case JournalKind.Rename:
                    foreach (var c in Enumerable.Reverse(entry.Changes))
                    {
                        string currentFull = FileOps.ToFull(VaultRoot, c.Path!);
                        string originalFull = FileOps.ToFull(VaultRoot, c.OldPath!);
                        string? backup = c.BackupId is null ? null : _backups.Put(c.Path!, File.ReadAllBytes(currentFull));
                        if (!string.Equals(c.Path, c.OldPath, StringComparison.Ordinal))
                        {
                            MoveFile(currentFull, originalFull);
                        }

                        if (c.BackupId is not null)
                        {
                            FileOps.WriteAtomic(originalFull, _backups.Get(c.BackupId)!);
                        }

                        undoChanges.Add(new FileChange { OldPath = c.Path, Path = c.OldPath, BackupId = backup, AfterHash = FileOps.HashFile(originalFull) });
                    }

                    break;

                case JournalKind.Trash:
                    foreach (var c in entry.Changes)
                    {
                        var r = RestoreCore(c.Path!, recordEntry: false);
                        if (!r.Success)
                        {
                            return r;
                        }

                        undoChanges.Add(new FileChange { OldPath = c.Path, Path = c.OldPath, AfterHash = FileOps.HashFile(FileOps.ToFull(VaultRoot, c.OldPath!)) });
                    }

                    break;

                case JournalKind.Restore:
                    foreach (var c in entry.Changes)
                    {
                        string full = FileOps.ToFull(VaultRoot, c.Path!);
                        string trashFull = FileOps.UniqueName(FileOps.ToFull(VaultRoot, c.OldPath!));
                        Directory.CreateDirectory(Path.GetDirectoryName(trashFull)!);
                        File.Move(full, trashFull);
                        string trashRel = FileOps.ToRelative(VaultRoot, trashFull);
                        var items = _state.ReadTrash();
                        items.Add(new TrashItem { TrashPath = trashRel, OriginalPath = c.Path!, DeletedUtc = _clock.UtcNow, Source = Source });
                        _state.WriteTrash(items);
                        undoChanges.Add(new FileChange { OldPath = c.Path, Path = trashRel, AfterHash = FileOps.HashFile(trashFull) });
                    }

                    break;
            }

            journal = _state.ReadJournal();
            var stored = journal.First(e => e.Id == entryId);
            stored.Undone = true;
            var undo = NewEntry(JournalKind.Undo, undoChanges.ToArray());
            undo.UndoOf = entryId;
            journal.Add(undo);
            _state.WriteJournal(journal);
            return WriteResult.Ok(entry.Changes.FirstOrDefault()?.OldPath, undo);
        }));

    // ---------------------------------------------------------------- yardımcılar

    private bool Resolve(string relativePath, out SafePath? safe, out WriteResult? fail)
    {
        if (VaultPaths.TryResolve(VaultRoot, relativePath, out safe, out var error))
        {
            fail = null;
            return true;
        }

        fail = WriteResult.Fail(WriteError.InvalidPath, $"Geçersiz yol ({error}).", relativePath);
        return false;
    }

    private static WriteResult Guard(string path, Func<WriteResult> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return WriteResult.Fail(WriteError.IoError, ex.Message, path);
        }
    }

    private WriteResult CreateCore(SafePath safe, string text, JournalKind kind)
    {
        byte[] bytes = TextFormat.NewFile.Encode(text);
        try
        {
            FileOps.WriteAtomic(safe.Full, bytes, mustNotExist: true);
        }
        catch (IOException) when (File.Exists(safe.Full))
        {
            return WriteResult.Fail(WriteError.AlreadyExists, "Bu adla bir not zaten var.", safe.Relative);
        }

        var entry = NewEntry(kind, new FileChange { Path = safe.Relative, AfterHash = FileOps.Hash(bytes) });
        return WriteResult.Ok(safe.Relative, Record(entry));
    }

    private WriteResult ReplaceContent(SafePath safe, byte[] before, byte[] after, JournalKind kind)
    {
        string backup = _backups.Put(safe.Relative, before);
        FileOps.WriteAtomic(safe.Full, after);
        var entry = NewEntry(kind, new FileChange { OldPath = safe.Relative, Path = safe.Relative, BackupId = backup, AfterHash = FileOps.Hash(after) });
        return WriteResult.Ok(safe.Relative, Record(entry));
    }

    private WriteResult RestoreCore(string trashPath, bool recordEntry)
    {
        var items = _state.ReadTrash();
        var item = items.FirstOrDefault(t => string.Equals(t.TrashPath, trashPath, StringComparison.OrdinalIgnoreCase));
        if (item is null || !TryTrashFull(item.TrashPath, out string trashFull) || !File.Exists(trashFull))
        {
            return WriteResult.Fail(WriteError.NotFound, "Çöpte bulunamadı.", trashPath);
        }

        var target = VaultPaths.TryResolve(VaultRoot, item.OriginalPath);
        if (target is null)
        {
            return WriteResult.Fail(WriteError.InvalidPath, "Özgün yol geçersiz.", item.OriginalPath);
        }

        if (File.Exists(target.Full))
        {
            return WriteResult.Fail(WriteError.AlreadyExists, "Özgün konumda yeni bir not var.", item.OriginalPath);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target.Full)!);
        File.Move(trashFull, target.Full);
        items.Remove(item);
        _state.WriteTrash(items);
        if (!recordEntry)
        {
            return WriteResult.Ok(target.Relative, null);
        }

        var entry = NewEntry(JournalKind.Restore, new FileChange { OldPath = item.TrashPath, Path = target.Relative, AfterHash = FileOps.HashFile(target.Full) });
        return WriteResult.Ok(target.Relative, Record(entry));
    }

    private bool TryTrashFull(string trashPath, out string full)
    {
        try
        {
            full = Path.GetFullPath(FileOps.ToFull(VaultRoot, trashPath));
            string trashRoot = Path.GetFullPath(FileOps.ToFull(VaultRoot, VaultState.TrashFolder)) + Path.DirectorySeparatorChar;
            return full.StartsWith(trashRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = string.Empty;
            return false;
        }
    }

    private static void MoveFile(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && !string.Equals(from, to, StringComparison.Ordinal))
        {
            string temp = from + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            File.Move(from, temp);
            File.Move(temp, to);
            return;
        }

        File.Move(from, to, overwrite: false);
    }

    private JournalEntry NewEntry(JournalKind kind, params FileChange[] changes)
        => new() { TimeUtc = _clock.UtcNow, Source = Source, Kind = kind, Changes = changes.ToList() };

    private JournalEntry Record(JournalEntry entry)
    {
        var journal = _state.ReadJournal();
        journal.Add(entry);
        _state.WriteJournal(journal);
        return entry;
    }

    private static void TryIgnore(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Geri alma sırasında en iyi çaba; özgün hata raporlanır.
        }
    }
}
