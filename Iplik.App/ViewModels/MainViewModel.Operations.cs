using Iplik.Core.Index;
using Iplik.Core.Paths;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.App.ViewModels;

/// <summary>Not işlemleri: yeniden adlandırma/taşıma, çöp, geri alma, günlük not, şablonlar, hızlı yakalama.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Yerel saat (testlerde sabitlenir).</summary>
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    // ------------------------------------------------------------------ yeniden adlandırma / taşıma

    /// <summary>
    /// Yeniden adlandırma planı. <paramref name="newPathOrName"/> yalnız ad ise not aynı klasörde kalır; "/" içeriyorsa
    /// kasa köküne göre yeni yoldur. Önce bütün sekmeler kaydedilir. Hata varsa plan null, <paramref name="error"/> dolu.
    /// </summary>
    public RenamePlan? PlanRename(string path, string newPathOrName, out string? error)
    {
        error = null;
        SaveAll();
        string input = newPathOrName.Trim().Replace('\\', '/');
        if (input.Length == 0)
        {
            error = "Yeni ad boş olamaz.";
            return null;
        }

        string target = input.Contains('/') ? input : CombineFolder(VaultPath.FolderOf(path), input);
        try
        {
            return RenamePlanner.Plan(Snapshot, path, VaultPaths.EnsureNoteExtension(target));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Klasör yeniden adlandırma/taşıma planı (yalnız ad verilirse aynı üst klasörde kalır).</summary>
    public RenamePlan? PlanFolderRename(string folder, string newPathOrName, out string? error)
    {
        error = null;
        SaveAll();
        string input = newPathOrName.Trim().Replace('\\', '/').TrimEnd('/');
        if (input.Length == 0)
        {
            error = "Yeni ad boş olamaz.";
            return null;
        }

        string target = input.Contains('/') ? input : CombineFolder(VaultPath.FolderOf(folder), input);
        if (VaultPaths.Validate(target, requireNoteExtension: false, out string rel) != PathError.None)
        {
            error = "Geçersiz klasör adı.";
            return null;
        }

        try
        {
            return RenamePlanner.PlanFolder(Snapshot, folder, rel);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Planı uygular; açık sekmeler yeni yolları izler. Tek adımda geri alınabilir.</summary>
    public bool ApplyRename(RenamePlan plan)
    {
        SaveAll();
        var result = Session.Writer.Apply(plan);
        if (!result.Success)
        {
            Status = "Yeniden adlandırılamadı: " + result.Message;
            return false;
        }

        var changes = new List<VaultChange>();
        foreach (var move in plan.Moves)
        {
            Tabs.FirstOrDefault(t => Same(t.Path, move.From))?.Retarget(move.To);
            changes.Add(new VaultChange(VaultChangeKind.Renamed, move.To, move.From));
        }

        foreach (var edit in plan.Edits.Where(e => !plan.Moves.Any(m => Same(m.From, e.Path))))
        {
            changes.Add(new VaultChange(VaultChangeKind.Changed, edit.Path));
        }

        Session.Notify(changes.ToArray());
        Status = plan.LinkCount == 0
            ? "Yeniden adlandırıldı."
            : $"Yeniden adlandırıldı; {plan.FileCount} dosyada {plan.LinkCount} bağlantı güncellendi. Geri almak için Ctrl+Alt+Z.";
        return true;
    }

    // ------------------------------------------------------------------ çöp, geçmiş, geri alma

    /// <summary>Notu çöpe taşır (açıksa önce kaydedip sekmesini kapatır).</summary>
    public bool TrashNote(string path)
    {
        var tab = Tabs.FirstOrDefault(t => Same(t.Path, path));
        if (tab is not null && !CloseTab(tab))
        {
            return false;
        }

        var r = Session.Writer.MoveToTrash(path);
        if (!r.Success)
        {
            Status = "Çöpe taşınamadı: " + r.Message;
            return false;
        }

        Session.Notify(new VaultChange(VaultChangeKind.Deleted, path));
        Status = $"\"{VaultPath.NameOf(path)}\" çöpe taşındı. Geri almak için Ctrl+Alt+Z.";
        return true;
    }

    public IReadOnlyList<TrashItem> TrashItems() => Session.Writer.ListTrash();

    public bool RestoreFromTrash(TrashItem item)
    {
        var r = Session.Writer.RestoreFromTrash(item.TrashPath);
        if (!r.Success)
        {
            Status = r.Error == WriteError.AlreadyExists ? "Özgün yerde aynı adla bir not var." : "Geri yüklenemedi: " + r.Message;
            return false;
        }

        Session.Notify(new VaultChange(VaultChangeKind.Created, r.Path!));
        Status = $"\"{VaultPath.NameOf(r.Path!)}\" geri yüklendi.";
        return true;
    }

    /// <summary>Çöpteki notu kalıcı siler (arayüz önce onay alır).</summary>
    public bool DeleteForever(TrashItem item)
    {
        var r = Session.Writer.DeleteForever(item.TrashPath);
        Status = r.Success ? "Kalıcı olarak silindi." : "Silinemedi: " + r.Message;
        return r.Success;
    }

    public IReadOnlyList<JournalEntry> History(bool onlyClaude)
        => Session.Writer.Journal().Where(e => !onlyClaude || e.Source == JournalSources.Claude).ToList();

    /// <summary>Son dosya işlemini (oluşturma, kayıt, yeniden adlandırma, çöp…) geri alır.</summary>
    public bool UndoLast(string? source = null)
    {
        var last = Session.Writer.Journal().FirstOrDefault(e => !e.Undone && e.Kind is not (JournalKind.Undo or JournalKind.DeleteForever)
                                                                  && (source is null || e.Source == source));
        return last is not null ? Undo(last) : SetStatus("Geri alınacak işlem yok.");
    }

    public bool Undo(JournalEntry entry)
    {
        SaveAll();
        var r = Session.Writer.Undo(entry.Id);
        if (!r.Success)
        {
            return SetStatus(r.Error == WriteError.Conflict
                ? "Geri alınamadı: dosya bu işlemden sonra değişti."
                : "Geri alınamadı: " + r.Message);
        }

        foreach (var c in r.Entry?.Changes ?? new List<FileChange>())
        {
            if (c.OldPath is null || c.Path is null || Same(c.OldPath, c.Path))
            {
                continue;
            }

            if (entry.Kind == JournalKind.Rename)
            {
                Tabs.FirstOrDefault(t => Same(t.Path, c.OldPath))?.Retarget(c.Path);
            }
            else if (entry.Kind is JournalKind.Create or JournalKind.Restore)
            {
                // Oluşturma/geri yükleme geri alınınca not .iplik/cop/ altına taşınır; açık sekmeyi çöpe yönlendirme.
                var open = Tabs.FirstOrDefault(t => Same(t.Path, c.OldPath));
                if (open is not null)
                {
                    CloseTab(open);
                }
            }
        }

        _background(Session.Rescan);
        return Ok($"Geri alındı: {KindText(entry.Kind)}.");
    }

    public static string KindText(JournalKind kind) => kind switch
    {
        JournalKind.Create => "oluşturma",
        JournalKind.Save => "kayıt",
        JournalKind.Append => "ekleme",
        JournalKind.Rename => "yeniden adlandırma",
        JournalKind.Trash => "çöpe taşıma",
        JournalKind.Restore => "geri yükleme",
        JournalKind.DeleteForever => "kalıcı silme",
        _ => "geri alma",
    };

    // ------------------------------------------------------------------ günlük not ve şablonlar

    /// <summary>Bugünün notunu açar; yoksa şablondan oluşturur.</summary>
    public bool OpenToday()
    {
        var now = Now();
        string path = DailyNotes.PathFor(Settings, now);
        if (Snapshot.TryGet(path) is not null || File.Exists(Full(path)))
        {
            return OpenNote(path, int.MaxValue);
        }

        return CreateAndOpen(path, DailyNotes.InitialText(Settings, Snapshot, now));
    }

    /// <summary>Etkin günlük notun önceki/sonraki (var olan) günlük notunu açar.</summary>
    public bool OpenAdjacentDaily(int direction)
    {
        DateTime current = ActiveTab is not null && DailyNotes.TryGetDate(Settings, ActiveTab.Path, out var d) ? d : Now().Date;
        var days = Snapshot.Notes
            .Select(n => (Note: n, Ok: DailyNotes.TryGetDate(Settings, n.Path, out var date), Date: date))
            .Where(x => x.Ok)
            .OrderBy(x => x.Date)
            .ToList();
        var next = direction < 0 ? days.LastOrDefault(x => x.Date < current) : days.FirstOrDefault(x => x.Date > current);
        return next.Note is not null ? OpenNote(next.Note.Path) : SetStatus(direction < 0 ? "Daha eski günlük not yok." : "Daha yeni günlük not yok.");
    }

    public bool IsActiveDaily => ActiveTab is not null && DailyNotes.TryGetDate(Settings, ActiveTab.Path, out _);

    public IReadOnlyList<NoteEntry> Templates() => NoteTemplates.List(Snapshot, Settings);

    /// <summary>Şablondan yeni not ("Adsız", klasörde); <c>{{başlık}}</c> yeni notun adıyla doldurulur.</summary>
    public bool NewFromTemplate(NoteEntry template, string? folder = null)
    {
        string path = Iplik.App.Editing.EditorText.NewNoteFileName(Snapshot.Notes.Select(n => n.Path), folder ?? string.Empty);
        return CreateAndOpen(path, NoteTemplates.Expand(template.Text, Now(), VaultPath.NameOf(path)));
    }

    // ------------------------------------------------------------------ hızlı yakalama

    /// <summary>Metni ayardaki hedefe (bugünün notu / gelen kutusu) ekler. Hedef açıksa önce kaydedilir.</summary>
    public bool Capture(string text)
    {
        var now = Now();
        string target = QuickCapture.TargetPath(Settings, now);
        var open = Tabs.FirstOrDefault(t => Same(t.Path, target));
        open?.Flush();
        bool existed = File.Exists(Full(target));
        var r = QuickCapture.Append(Session.Writer, Settings, Snapshot, text, now);
        if (!r.Success)
        {
            return SetStatus("Eklenemedi: " + (r.Message ?? r.Error.ToString()));
        }

        Session.Notify(new VaultChange(existed ? VaultChangeKind.Changed : VaultChangeKind.Created, r.Path!));
        return Ok($"{VaultPath.NameOf(r.Path!)} notuna eklendi.");
    }

    // ------------------------------------------------------------------ yardımcılar

    private string Full(string rel) => Path.Combine(Session.Root, rel.Replace('/', Path.DirectorySeparatorChar));

    private static string CombineFolder(string folder, string name) => folder.Length == 0 ? name : folder + "/" + name;

    /// <summary>Durum iletisini yazar ve false döner (başarısız işlem).</summary>
    private bool SetStatus(string text)
    {
        Status = text;
        return false;
    }

    /// <summary>Durum iletisini yazar ve true döner (başarılı işlem).</summary>
    private bool Ok(string text)
    {
        Status = text;
        return true;
    }
}
