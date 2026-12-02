using System.Collections.ObjectModel;
using Iplik.App.Editing;
using Iplik.App.Infrastructure;
using Iplik.App.Services;
using Iplik.Core.Index;
using Iplik.Core.Parsing;
using Iplik.Core.Paths;
using Iplik.Core.Settings;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.App.ViewModels;

public sealed record OutgoingItem(string Display, string? Path, bool IsGhost, int Count);

/// <summary>
/// Ana pencerenin durumu: sekmeler, kasa ağacı, etiketler, sağ panel (geri bağlantılar, bağlanmamış anmalar,
/// giden bağlantılar, başlıklar), hızlı geçiş ve arama. Pencere kapatılınca (tepside kalınca) bu nesne yaşar,
/// görünüm yok edilir; yeniden açılınca aynı sekmeler gelir.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public const int MaxTabs = 8;

    private readonly IUiDispatcher _ui;
    private readonly IDebouncerFactory _timers;
    private readonly BackgroundRunner _background;
    private readonly IDebouncer _outlineDebouncer;
    private readonly List<string> _recent = new();
    private NoteTabViewModel? _activeTab;
    private VaultSnapshot _snapshot;
    private bool _isSearchVisible;
    private string _status = "Kasa dizinleniyor…";
    private int _mentionsVersion;
    private bool _isReady;

    public MainViewModel(VaultSession session, IplikSettings settings, IUiDispatcher ui, IDebouncerFactory timers, BackgroundRunner? background = null)
    {
        Session = session;
        Settings = settings;
        _ui = ui;
        _timers = timers;
        _background = background ?? (work => Task.Run(work));
        _snapshot = session.Snapshot;
        _outlineDebouncer = timers.Create(TimeSpan.FromMilliseconds(300), RefreshOutline);
        QuickSwitcher = new QuickSwitcherViewModel(() => Snapshot, () => _recent);
        Search = new SearchViewModel(() => Snapshot, ui, timers, _background);
        session.SnapshotChanged += OnSnapshotChanged;
    }

    public VaultSession Session { get; }

    public IplikSettings Settings { get; }

    public VaultSnapshot Snapshot
    {
        get => _snapshot;
        private set => Set(ref _snapshot, value);
    }

    public bool IsReady
    {
        get => _isReady;
        private set => Set(ref _isReady, value);
    }

    public ObservableCollection<NoteTabViewModel> Tabs { get; } = new();

    public NoteTabViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (_activeTab == value)
            {
                return;
            }

            if (_activeTab is not null)
            {
                _activeTab.PropertyChanged -= OnActiveTabPropertyChanged;
            }

            _activeTab = value;
            if (value is not null)
            {
                value.PropertyChanged += OnActiveTabPropertyChanged;
                Touch(value.Path);
            }

            Raise();
            Raise(nameof(HasActiveTab));
            Raise(nameof(IsActiveDaily));
            RefreshSidePanels();
        }
    }

    public bool HasActiveTab => ActiveTab is not null;

    public ObservableCollection<TreeNode> TreeRoots { get; } = new();

    public ObservableCollection<TagCount> Tags { get; } = new();

    public ObservableCollection<Backlink> Backlinks { get; } = new();

    public ObservableCollection<Mention> Mentions { get; } = new();

    public ObservableCollection<OutgoingItem> Outgoing { get; } = new();

    public ObservableCollection<Heading> Headings { get; } = new();

    public QuickSwitcherViewModel QuickSwitcher { get; }

    public SearchViewModel Search { get; }

    public bool IsSearchVisible
    {
        get => _isSearchVisible;
        set => Set(ref _isSearchVisible, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    /// <summary>Görünüm, bu sekmeyi bu satıra kaydırmalı (0 tabanlı).</summary>
    public event Action<NoteTabViewModel, int>? GoToLineRequested;

    // ------------------------------------------------------------------ dizin

    private void OnSnapshotChanged(VaultSnapshot snapshot, IReadOnlyList<VaultChange>? changes)
    {
        Snapshot = snapshot;
        IsReady = true;
        bool structural = changes is null || changes.Any(c => c.Kind != VaultChangeKind.Changed);
        if (structural || TreeRoots.Count == 0)
        {
            RebuildTree();
        }

        Tags.Clear();
        foreach (var t in snapshot.Tags())
        {
            Tags.Add(t);
        }

        foreach (var tab in Tabs.ToList())
        {
            if (changes is null || changes.Any(c => Same(c.Path, tab.Path) || (c.OldPath is not null && Same(c.OldPath, tab.Path))))
            {
                tab.OnDiskChanged();
            }
        }

        Status = $"{snapshot.Count} not";
        RefreshSidePanels();
    }

    private void RebuildTree()
    {
        var expanded = TreeNode.ExpandedPaths(TreeRoots);
        TreeRoots.Clear();
        foreach (var n in TreeNode.Build(Snapshot.Notes.Select(n => n.Path), expanded))
        {
            TreeRoots.Add(n);
        }
    }

    // ------------------------------------------------------------------ notlar

    /// <summary>Notu açar (zaten açıksa o sekmeye geçer). Başarısızsa false.</summary>
    public bool OpenNote(string path, int line = -1)
    {
        var existing = Tabs.FirstOrDefault(t => Same(t.Path, path));
        if (existing is not null)
        {
            ActiveTab = existing;
            if (line >= 0)
            {
                GoToLineRequested?.Invoke(existing, line);
            }

            return true;
        }

        var safe = VaultPaths.TryResolve(Session.Root, path);
        if (safe is null || !File.Exists(safe.Full))
        {
            Status = $"Not bulunamadı: {path}";
            return false;
        }

        string text;
        DateTime modified;
        try
        {
            text = TextFormat.Decode(File.ReadAllBytes(safe.Full));
            modified = File.GetLastWriteTimeUtc(safe.Full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("not açma", ex);
            Status = "Not açılamadı: " + ex.Message;
            return false;
        }

        // Diskteki yazılışı kullan (dizinde varsa).
        string actualPath = Snapshot.TryGet(safe.Relative)?.Path ?? safe.Relative;
        while (Tabs.Count >= MaxTabs)
        {
            var oldest = Tabs.FirstOrDefault(t => t != ActiveTab && !t.HasConflict) ?? Tabs[0];
            if (!CloseTab(oldest))
            {
                break;
            }
        }

        var tab = new NoteTabViewModel(actualPath, text, modified, Session.Writer, _timers);
        tab.Saved += OnTabSaved;
        Tabs.Add(tab);
        ActiveTab = tab;
        if (line >= 0)
        {
            GoToLineRequested?.Invoke(tab, line);
        }

        return true;
    }

    /// <summary>Sekmeyi kaydedip kapatır. Kaydedilemeyen (çakışmalı) bir sekme kapatılmaz.</summary>
    public bool CloseTab(NoteTabViewModel tab)
    {
        if (!tab.Save() && tab.IsDirty)
        {
            ActiveTab = tab;
            Status = $"\"{tab.Title}\" kaydedilemediği için kapatılmadı.";
            return false;
        }

        int index = Tabs.IndexOf(tab);
        tab.Saved -= OnTabSaved;
        Tabs.Remove(tab);
        tab.Dispose();
        if (ActiveTab == tab)
        {
            ActiveTab = Tabs.Count == 0 ? null : Tabs[Math.Clamp(index - 1, 0, Tabs.Count - 1)];
        }

        return true;
    }

    /// <summary>Bağlantıyı açar; hedef yoksa notu oluşturup açar.</summary>
    public bool OpenLink(LinkRef link, string? fromPath)
    {
        var target = Snapshot.Resolve(link.Target, fromPath, link.Syntax);
        if (target is not null)
        {
            int line = HeadingLine(target, link.Heading);
            return OpenNote(target.Path, line);
        }

        string path = link.Target.Replace('\\', '/');
        if (link.Syntax == LinkSyntax.Markdown && !path.StartsWith('/') && fromPath is not null)
        {
            path = VaultPath.Combine(VaultPath.FolderOf(fromPath), path) ?? path;
        }

        return CreateAndOpen(VaultPaths.EnsureNoteExtension(path.TrimStart('/')), string.Empty);
    }

    /// <summary>Yeni boş not ("Adsız", "Adsız 2"…) oluşturup açar.</summary>
    public bool NewNote(string? folder = null)
    {
        string name = EditorText.NewNoteFileName(Snapshot.Notes.Select(n => n.Path), folder ?? string.Empty);
        return CreateAndOpen(name, string.Empty);
    }

    public bool CreateAndOpen(string path, string text)
    {
        var r = Session.Writer.Create(path, text);
        if (!r.Success)
        {
            Status = r.Error == WriteError.AlreadyExists ? "Bu adla bir not zaten var." : "Not oluşturulamadı: " + r.Message;
            return r.Error == WriteError.AlreadyExists && OpenNote(path);
        }

        Session.Notify(new VaultChange(VaultChangeKind.Created, r.Path!));
        return OpenNote(r.Path!);
    }

    public void SaveAll()
    {
        foreach (var t in Tabs)
        {
            t.Flush();
        }
    }

    public void ToggleReadMode()
    {
        if (ActiveTab is not null)
        {
            ActiveTab.ReadMode = !ActiveTab.ReadMode;
        }
    }

    // ------------------------------------------------------------------ hızlı geçiş ve arama

    public void ShowQuickSwitcher() => QuickSwitcher.Open();

    /// <summary>Hızlı geçişte Enter: seçili notu açar; sonuç yoksa sorgu adıyla not oluşturur.</summary>
    public void AcceptQuickSwitcher()
    {
        var hit = QuickSwitcher.Selected;
        string query = QuickSwitcher.Query.Trim();
        QuickSwitcher.Close();
        if (hit is not null)
        {
            OpenNote(hit.Note.Path);
        }
        else if (query.Length > 0)
        {
            CreateAndOpen(VaultPaths.EnsureNoteExtension(query), string.Empty);
        }
    }

    public void ShowSearch(string? query = null)
    {
        IsSearchVisible = true;
        if (query is not null)
        {
            Search.RunNow(query);
        }
    }

    public void SearchTag(TagCount tag) => ShowSearch("etiket:" + tag.Name);

    // ------------------------------------------------------------------ sağ panel

    /// <summary>Bağlanmamış anmayı <c>[[Ad]]</c> (veya <c>[[Ad|metin]]</c>) bağlantısına çevirir.</summary>
    public bool LinkMention(Mention mention)
    {
        if (ActiveTab is null)
        {
            return false;
        }

        string name = QuickSwitcherLinkText(ActiveTab.Path);
        string replacement = TurkishText.EqualsCase(mention.MatchedText, name) && mention.MatchedText == name
            ? $"[[{name}]]"
            : $"[[{name}|{mention.MatchedText}]]";

        var open = Tabs.FirstOrDefault(t => Same(t.Path, mention.Source.Path));
        string current = open?.Text ?? mention.Source.Text;
        if (mention.Span.End > current.Length || current.Substring(mention.Span.Start, mention.Span.Length) != mention.MatchedText)
        {
            Status = "Not bu arada değişti; anma güncellenemedi.";
            return false;
        }

        string updated = current[..mention.Span.Start] + replacement + current[mention.Span.End..];
        if (open is not null)
        {
            open.Text = updated;
            open.Flush();
            return true;
        }

        var r = Session.Writer.Save(mention.Source.Path, updated, mention.Source.ModifiedUtc);
        if (!r.Success)
        {
            Status = "Anma bağlanamadı: " + r.Message;
            return false;
        }

        Session.Notify(new VaultChange(VaultChangeKind.Changed, mention.Source.Path));
        return true;
    }

    public void RefreshSidePanels()
    {
        Backlinks.Clear();
        Outgoing.Clear();
        Mentions.Clear();
        var tab = ActiveTab;
        if (tab is null)
        {
            Headings.Clear();
            return;
        }

        foreach (var b in Snapshot.Backlinks(tab.Path))
        {
            Backlinks.Add(b);
        }

        foreach (var g in Snapshot.OutgoingLinks(tab.Path)
                     .GroupBy(r => r.Target?.Path ?? "?" + r.GhostKey, StringComparer.Ordinal))
        {
            var first = g.First();
            Outgoing.Add(new OutgoingItem(first.Target?.Name ?? first.Link.Target, first.Target?.Path, first.Target is null, g.Count()));
        }

        RefreshOutline();

        int version = ++_mentionsVersion;
        var snapshot = Snapshot;
        string path = tab.Path;
        _background(() =>
        {
            var mentions = snapshot.UnlinkedMentions(path, 200);
            _ui.Post(() =>
            {
                if (version != _mentionsVersion)
                {
                    return;
                }

                Mentions.Clear();
                foreach (var m in mentions)
                {
                    Mentions.Add(m);
                }
            });
        });
    }

    private void RefreshOutline()
    {
        Headings.Clear();
        if (ActiveTab is null)
        {
            return;
        }

        foreach (var h in NoteParser.Parse(ActiveTab.Path, ActiveTab.Text).Headings)
        {
            Headings.Add(h);
        }
    }

    private void OnActiveTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NoteTabViewModel.Text))
        {
            _outlineDebouncer.Trigger();
        }
    }

    private void OnTabSaved(NoteTabViewModel tab) => Session.Notify(new VaultChange(VaultChangeKind.Changed, tab.Path));

    // ------------------------------------------------------------------ yardımcılar

    public IReadOnlyList<string> RecentPaths => _recent;

    private void Touch(string path)
    {
        _recent.RemoveAll(p => Same(p, path));
        _recent.Insert(0, path);
        if (_recent.Count > 50)
        {
            _recent.RemoveAt(_recent.Count - 1);
        }
    }

    private string QuickSwitcherLinkText(string path)
    {
        var note = Snapshot.TryGet(path);
        return note is null ? VaultPath.NameOf(path) : Iplik.Core.Search.QuickSwitcher.LinkTextFor(Snapshot, note);
    }

    private static int HeadingLine(NoteEntry note, string? heading)
    {
        if (string.IsNullOrWhiteSpace(heading))
        {
            return -1;
        }

        string key = TurkishText.FoldCase(heading);
        return note.Parsed.Headings.FirstOrDefault(h => TurkishText.FoldCase(h.Text) == key)?.Line ?? -1;
    }

    private static bool Same(string a, string b) => TurkishText.EqualsCase(VaultPath.Normalize(a), VaultPath.Normalize(b));

    public void Dispose()
    {
        Session.SnapshotChanged -= OnSnapshotChanged;
        SaveAll();
        _outlineDebouncer.Dispose();
        Search.Dispose();
        foreach (var t in Tabs)
        {
            t.Dispose();
        }
    }
}
