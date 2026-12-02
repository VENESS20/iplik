using System.Text;
using Iplik.App.ViewModels;
using Iplik.Core.Parsing;
using Iplik.Core.Writing;

namespace Iplik.App.Tests;

public class NoteTabTests
{
    private static NoteTabViewModel Open(AppFixture f, string rel, VaultWriter? writer = null)
    {
        string full = f.Full(rel);
        return new NoteTabViewModel(rel, TextFormat.Decode(File.ReadAllBytes(full)), File.GetLastWriteTimeUtc(full),
            writer ?? new VaultWriter(f.Vault, f.Paths.BackupDir), f.Timers);
    }

    [Fact]
    public void Typing_marks_dirty_and_saves_once_after_debounce()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        var debouncer = f.Timers.Created.Single();
        Assert.Equal(NoteTabViewModel.SaveDelay, debouncer.Delay);
        Assert.False(debouncer.IsPending); // boştayken zamanlayıcı yok

        tab.Text += "\nbir";
        tab.Text += "\niki";
        Assert.True(tab.IsDirty);
        Assert.True(debouncer.IsPending);
        Assert.Equal("# Çay\n\nSıcak içilir. Bkz. [[Kahve]]\n", f.Read("Kavramlar/Çay.md")); // henüz yazılmadı

        f.Timers.FireAll();
        Assert.False(tab.IsDirty);
        Assert.False(debouncer.IsPending);
        Assert.EndsWith("\nbir\niki", f.Read("Kavramlar/Çay.md"), StringComparison.Ordinal);
        Assert.Equal(File.GetLastWriteTimeUtc(f.Full("Kavramlar/Çay.md")), tab.LoadedModifiedUtc);
    }

    [Fact]
    public void Save_keeps_bom_and_crlf()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/BOM.md");
        Assert.Contains("\r\n", tab.Text);
        tab.Text = tab.Text.Replace("#bom", "#bom #yeni", StringComparison.Ordinal);
        Assert.True(tab.Save());
        byte[] bytes = File.ReadAllBytes(f.Full("Kavramlar/BOM.md"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Equal("# BOM\r\n\r\n[[Zettelkasten]]\r\n#bom #yeni\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }

    [Fact]
    public void Own_save_is_not_an_external_change()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        tab.Text += "x";
        tab.Save();
        tab.OnDiskChanged();
        Assert.False(tab.HasConflict);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public void External_change_reloads_clean_tab_silently()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        f.WriteExternally("Kavramlar/Çay.md", "dışarıdan yazıldı");
        tab.OnDiskChanged();
        Assert.Equal("dışarıdan yazıldı", tab.Text);
        Assert.False(tab.IsDirty);
        Assert.False(tab.HasConflict);
    }

    [Fact]
    public void External_change_with_unsaved_edits_opens_conflict_and_never_overwrites()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        tab.Text = "benim sürümüm";
        f.WriteExternally("Kavramlar/Çay.md", "onların sürümü");
        tab.OnDiskChanged();
        Assert.True(tab.HasConflict);
        Assert.Equal("onların sürümü", tab.DiskText);
        Assert.Equal("Dosya dışarıda değişti.", tab.ConflictMessage);

        f.Timers.FireAll();
        Assert.False(tab.Save());
        Assert.Equal("onların sürümü", f.Read("Kavramlar/Çay.md"));
        Assert.Contains(tab.Diff(), d => d.Kind == Iplik.App.Editing.DiffKind.Added && d.Text == "benim sürümüm");

        Assert.True(tab.KeepMine());
        Assert.Equal("benim sürümüm", f.Read("Kavramlar/Çay.md"));
        Assert.False(tab.HasConflict);

        // Diskteki sürüm yedekte: geri alınabilir.
        Assert.True(new VaultWriter(f.Vault, f.Paths.BackupDir).UndoLast().Success);
        Assert.Equal("onların sürümü", f.Read("Kavramlar/Çay.md"));
    }

    [Fact]
    public void Save_detects_change_that_happened_between_debounce_and_write()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        tab.Text = "benim";
        f.WriteExternally("Kavramlar/Çay.md", "araya giren"); // izleyici henüz bildirmedi
        f.Timers.FireAll();
        Assert.True(tab.HasConflict);
        Assert.Equal("araya giren", f.Read("Kavramlar/Çay.md"));
        tab.TakeDisk();
        Assert.Equal("araya giren", tab.Text);
        Assert.False(tab.IsDirty);
    }

    [Fact]
    public void Deleted_on_disk_can_be_recreated()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Kavramlar/Çay.md");
        File.Delete(f.Full("Kavramlar/Çay.md"));
        tab.OnDiskChanged();
        Assert.True(tab.IsDeletedOnDisk);
        Assert.Contains("diskte artık yok", tab.ConflictMessage);
        Assert.True(tab.KeepMine());
        Assert.Equal("# Çay\n\nSıcak içilir. Bkz. [[Kahve]]\n", f.Read("Kavramlar/Çay.md"));
    }

    [Fact]
    public void Toggle_task_line_from_read_view()
    {
        using var f = new AppFixture();
        var tab = Open(f, "Projeler/İplik/Yapılacaklar.md");
        tab.ToggleTaskLine(3);
        Assert.Contains("- [x] Ayrıştırıcıyı yaz [[Kararlar]]", tab.Text);
        Assert.True(tab.IsDirty);
        tab.ToggleTaskLine(0); // başlık: değişmez
        tab.ToggleTaskLine(99);
        Assert.Equal(1, tab.Text.Split('\n').Count(l => l.StartsWith("- [x] Ayrıştırıcı", StringComparison.Ordinal)));
    }
}

public class MainViewModelTests
{
    [Fact]
    public async Task Startup_builds_tree_tags_and_status()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.True(vm.IsReady);
        Assert.Equal("42 not", vm.Status);
        Assert.Contains(vm.TreeRoots, n => n.IsFolder && n.Name == "Kavramlar");
        Assert.Equal("günlük", vm.Tags[0].Name);
        session.Dispose();
    }

    [Fact]
    public async Task Open_note_shows_backlinks_outgoing_headings_and_mentions()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.True(vm.OpenNote("kavramlar/zettelkasten.md"));
        Assert.Equal("Kavramlar/Zettelkasten.md", vm.ActiveTab!.Path);
        Assert.Equal(14, vm.Backlinks.Count);
        Assert.Contains(vm.Outgoing, o => o.Display == "Bağlantılı Düşünme" && !o.IsGhost);
        Assert.Contains(vm.Outgoing, o => o.Display == "Luhmann" && o.IsGhost);
        Assert.Equal(new[] { "Zettelkasten", "Kaynaklar" }, vm.Headings.Select(h => h.Text));

        vm.OpenNote("Kişiler/Emre.md");
        Assert.Equal(3, vm.Mentions.Count);
        Assert.Equal(2, vm.Tabs.Count);
        Assert.False(vm.OpenNote("../dışarı.md"));
        Assert.False(vm.OpenNote("Yok.md"));
        session.Dispose();
    }

    [Fact]
    public async Task Opening_same_note_twice_reuses_tab_and_max_tabs_is_enforced()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Ana Sayfa.md");
        vm.OpenNote("ana sayfa.md");
        Assert.Single(vm.Tabs);

        for (int d = 1; d <= 10; d++)
        {
            vm.OpenNote($"Günlük/2026-11-{d:00}.md");
        }

        Assert.Equal(MainViewModel.MaxTabs, vm.Tabs.Count);
        Assert.Equal("Günlük/2026-11-10.md", vm.ActiveTab!.Path);
        Assert.DoesNotContain(vm.Tabs, t => t.Path == "Ana Sayfa.md");
        session.Dispose();
    }

    [Fact]
    public async Task Closing_a_tab_saves_it()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Çay.md");
        vm.ActiveTab!.Text += "\nkapatmadan önce";
        Assert.True(vm.CloseTab(vm.ActiveTab));
        Assert.Null(vm.ActiveTab);
        Assert.EndsWith("kapatmadan önce", f.Read("Kavramlar/Çay.md"), StringComparison.Ordinal);
        session.Dispose();
    }

    [Fact]
    public async Task Tab_with_unresolved_conflict_is_not_closed()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Çay.md");
        var tab = vm.ActiveTab!;
        tab.Text = "benim";
        f.WriteExternally("Kavramlar/Çay.md", "onların");
        tab.OnDiskChanged();
        Assert.False(vm.CloseTab(tab));
        Assert.Contains(tab, vm.Tabs);
        Assert.Equal("onların", f.Read("Kavramlar/Çay.md"));
        session.Dispose();
    }

    [Fact]
    public async Task Links_open_existing_notes_or_create_ghosts()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Ana Sayfa.md");
        Assert.True(vm.OpenLink(new LinkRef(LinkSyntax.Wiki, false, "Bağlantılı Düşünme", "Neden", null, default, 0), "Ana Sayfa.md"));
        Assert.Equal("Kavramlar/Bağlantılı Düşünme.md", vm.ActiveTab!.Path);

        Assert.True(vm.OpenLink(new LinkRef(LinkSyntax.Wiki, false, "Okuma Listesi", null, null, default, 0), "Ana Sayfa.md"));
        Assert.Equal("Okuma Listesi.md", vm.ActiveTab!.Path);
        Assert.True(File.Exists(f.Full("Okuma Listesi.md")));
        Assert.Equal(43, vm.Snapshot.Count); // dizin hemen güncellendi
        Assert.DoesNotContain(vm.Snapshot.Ghosts(), g => g.Target == "Okuma Listesi");

        Assert.True(vm.OpenLink(new LinkRef(LinkSyntax.Markdown, false, "Olmayan", null, null, default, 0), "Kavramlar/Markdown Bağlantıları.md"));
        Assert.Equal("Kavramlar/Olmayan.md", vm.ActiveTab!.Path);
        session.Dispose();
    }

    [Fact]
    public async Task New_note_and_quick_switcher()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.True(vm.NewNote());
        Assert.Equal("Adsız.md", vm.ActiveTab!.Path);
        Assert.True(vm.NewNote("Kavramlar"));
        Assert.Equal("Kavramlar/Adsız.md", vm.ActiveTab!.Path);

        vm.ShowQuickSwitcher();
        Assert.True(vm.QuickSwitcher.IsOpen);
        vm.QuickSwitcher.Query = "zet";
        Assert.Equal("Kavramlar/Zettelkasten.md", vm.QuickSwitcher.Selected!.Note.Path);
        vm.AcceptQuickSwitcher();
        Assert.False(vm.QuickSwitcher.IsOpen);
        Assert.Equal("Kavramlar/Zettelkasten.md", vm.ActiveTab!.Path);

        vm.ShowQuickSwitcher();
        vm.QuickSwitcher.Query = "qqq yepyeni";
        Assert.True(vm.QuickSwitcher.WillCreate);
        vm.AcceptQuickSwitcher();
        Assert.Equal("qqq yepyeni.md", vm.ActiveTab!.Path);
        Assert.True(File.Exists(f.Full("qqq yepyeni.md")));
        session.Dispose();
    }

    [Fact]
    public async Task Search_runs_in_background_and_tags_search()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.Search.Query = "sicak icilir";
        Assert.Empty(vm.Search.Results); // geciktirici bekliyor
        f.Timers.FireAll();
        Assert.Equal("Kavramlar/Çay.md", vm.Search.Results.Single().Path);
        Assert.Equal("1 not", vm.Search.Status);

        vm.SearchTag(vm.Tags.First(t => t.Name == "günlük"));
        Assert.True(vm.IsSearchVisible);
        Assert.Equal(14, vm.Search.Results.Count);
        Assert.Equal("etiket:günlük", vm.Search.Query);
        session.Dispose();
    }

    [Fact]
    public async Task Saving_updates_index_and_backlinks()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Çay.md");
        vm.ActiveTab!.Text += "\n[[Zettelkasten]]";
        vm.ActiveTab.Save();
        vm.OpenNote("Kavramlar/Zettelkasten.md");
        Assert.Equal(15, vm.Backlinks.Count);
        Assert.Contains(vm.Backlinks, b => b.Source.Path == "Kavramlar/Çay.md");
        session.Dispose();
    }

    [Fact]
    public async Task Link_mention_in_closed_and_open_notes()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kişiler/Emre.md");
        var closedNote = vm.Mentions.Single(m => m.Source.Path == "Günlük/2026-11-30.md");
        Assert.True(vm.LinkMention(closedNote));
        Assert.Equal("# 30 Kasım\n\nBoş gün. [[Emre|emre]] aradı.\n", f.Read("Günlük/2026-11-30.md"));

        vm.OpenNote("Projeler/OyunPort/Toplantı Notları.md");
        vm.OpenNote("Kişiler/Emre.md");
        var openNote = vm.Mentions.Single(m => m.Source.Path == "Projeler/OyunPort/Toplantı Notları.md");
        Assert.True(vm.LinkMention(openNote));
        Assert.Contains("[[Emre]] bugün katıldı.", f.Read("Projeler/OyunPort/Toplantı Notları.md"));
        Assert.Single(vm.Mentions); // yalnız 2026-12-01 kaldı
        session.Dispose();
    }

    [Fact]
    public async Task Snapshot_changes_reload_open_tabs()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Çay.md");
        f.WriteExternally("Kavramlar/Çay.md", "# Çay\nyeni [[Kahve]]");
        session.Notify(new Iplik.Core.Index.VaultChange(Iplik.Core.Index.VaultChangeKind.Changed, "Kavramlar/Çay.md"));
        Assert.Equal("# Çay\nyeni [[Kahve]]", vm.ActiveTab!.Text);
        Assert.False(vm.ActiveTab.HasConflict);
        session.Dispose();
    }

    [Fact]
    public async Task Cache_is_written_and_reused()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.Equal(42, session.Snapshot.Stats.FilesRead);
        session.SaveCache();
        session.Dispose();
        vm.Dispose();

        var (session2, _) = await f.StartAsync();
        Assert.Equal(42, session2.Snapshot.Stats.FilesReused);
        session2.Dispose();
    }
}
