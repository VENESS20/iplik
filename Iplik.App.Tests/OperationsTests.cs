using System.Text.Json;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.App.Views;
using Iplik.Core.Settings;
using Iplik.Core.Writing;

namespace Iplik.App.Tests;

public class OperationsTests
{
    private static readonly DateTime Today = new(2030, 1, 2, 9, 5, 0, DateTimeKind.Local);

    [Fact]
    public async Task Rename_updates_links_follows_open_tab_and_can_be_undone()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Zettelkasten.md");
        vm.ActiveTab!.Text += "\nkaydedilmemiş satır"; // plan öncesi kaydedilmeli

        var plan = vm.PlanRename("Kavramlar/Zettelkasten.md", "Not Kutusu", out string? error);
        Assert.Null(error);
        Assert.Equal(14, plan!.LinkCount);
        Assert.True(vm.ApplyRename(plan));

        Assert.Equal("Kavramlar/Not Kutusu.md", vm.ActiveTab!.Path);
        Assert.False(vm.ActiveTab.IsDirty);
        Assert.EndsWith("kaydedilmemiş satır", f.Read("Kavramlar/Not Kutusu.md"), StringComparison.Ordinal);
        Assert.Equal(14, vm.Backlinks.Count);
        Assert.Contains("[[Not Kutusu]]", f.Read("Arşiv/Eski Fikir.md"));
        Assert.Contains("14 bağlantı", vm.Status);

        Assert.True(vm.UndoLast());
        Assert.True(File.Exists(f.Full("Kavramlar/Zettelkasten.md")));
        Assert.False(File.Exists(f.Full("Kavramlar/Not Kutusu.md")));
        Assert.Equal("Kavramlar/Zettelkasten.md", vm.ActiveTab!.Path);
        Assert.Contains("[[Zettelkasten]]", f.Read("Arşiv/Eski Fikir.md"));
        Assert.Equal(42, vm.Snapshot.Count);
        session.Dispose();
    }

    [Fact]
    public async Task Rename_validation_and_moves()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.Null(vm.PlanRename("Kavramlar/Cay.md", "  ", out string? e1));
        Assert.Equal("Yeni ad boş olamaz.", e1);
        Assert.Null(vm.PlanRename("Kavramlar/Cay.md", "Çay", out string? e2)); // aynı klasörde zaten var
        Assert.NotNull(e2);
        Assert.Null(vm.PlanRename("Kavramlar/Cay.md", "../dışarı", out _));

        var move = vm.PlanRename("Kavramlar/Cay.md", "Arşiv/Cay Eski", out _);
        Assert.True(vm.ApplyRename(move!));
        Assert.True(File.Exists(f.Full("Arşiv/Cay Eski.md")));

        var folder = vm.PlanFolderRename("Projeler/İplik", "İplik Projesi", out string? e3);
        Assert.Null(e3);
        Assert.True(vm.ApplyRename(folder!));
        Assert.True(File.Exists(f.Full("Projeler/İplik Projesi/Bağlam.md")));
        Assert.Contains("[[Projeler/İplik Projesi/Bağlam|İplik projesi]]", f.Read("Ana Sayfa.md"));
        session.Dispose();
    }

    [Fact]
    public async Task Trash_restore_delete_forever_and_history()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.OpenNote("Kavramlar/Çay.md");
        Assert.True(vm.TrashNote("Kavramlar/Çay.md"));
        Assert.Empty(vm.Tabs);
        Assert.False(File.Exists(f.Full("Kavramlar/Çay.md")));
        Assert.Equal(41, vm.Snapshot.Count);
        var item = Assert.Single(vm.TrashItems());

        Assert.True(vm.RestoreFromTrash(item));
        Assert.True(File.Exists(f.Full("Kavramlar/Çay.md")));
        Assert.Equal(42, vm.Snapshot.Count);

        vm.TrashNote("Kavramlar/Cay.md");
        Assert.True(vm.DeleteForever(vm.TrashItems().Single()));
        Assert.Empty(vm.TrashItems());

        vm.TrashNote("Kavramlar/Boş.md");
        Assert.True(vm.UndoLast());
        Assert.True(File.Exists(f.Full("Kavramlar/Boş.md")));

        new VaultWriter(f.Vault, f.Paths.BackupDir, JournalSources.Claude).Create("Claude Notu.md", "c");
        Assert.Single(vm.History(onlyClaude: true));
        Assert.True(vm.History(onlyClaude: false).Count >= 5);
        Assert.True(vm.UndoLast(JournalSources.Claude));
        Assert.False(File.Exists(f.Full("Claude Notu.md")));
        session.Dispose();
    }

    [Fact]
    public async Task Today_note_templates_and_adjacent_days()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.Now = () => Today;
        vm.Settings.DailyTemplate = "Şablonlar/Günlük Şablonu.md";

        Assert.True(vm.OpenToday());
        Assert.Equal("Günlük/2030-01-02.md", vm.ActiveTab!.Path);
        Assert.Equal("# 2030-01-02\n\n- [ ] \n", f.Read("Günlük/2030-01-02.md"));
        Assert.True(vm.IsActiveDaily);
        Assert.True(vm.OpenToday());
        Assert.Single(vm.Tabs);

        Assert.True(vm.OpenAdjacentDaily(-1));
        Assert.Equal("Günlük/2026-12-02.md", vm.ActiveTab!.Path);
        Assert.True(vm.OpenAdjacentDaily(-1));
        Assert.Equal("Günlük/2026-12-01.md", vm.ActiveTab!.Path);
        Assert.True(vm.OpenAdjacentDaily(1));
        Assert.Equal("Günlük/2026-12-02.md", vm.ActiveTab!.Path);
        vm.OpenNote("Günlük/2026-11-01.md");
        Assert.False(vm.OpenAdjacentDaily(-1));
        Assert.Equal("Daha eski günlük not yok.", vm.Status);

        var template = Assert.Single(vm.Templates());
        Assert.True(vm.NewFromTemplate(template, "Kavramlar"));
        Assert.Equal("Kavramlar/Adsız.md", vm.ActiveTab!.Path);
        Assert.Equal("# 2030-01-02\n\n- [ ] \n", f.Read("Kavramlar/Adsız.md"));
        session.Dispose();
    }

    [Fact]
    public async Task Capture_flushes_open_target_and_appends()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        vm.Now = () => Today;
        Assert.True(vm.Capture("ilk fikir"));
        Assert.Equal("# 2030-01-02\n\n- 09:05 ilk fikir\n", f.Read("Günlük/2030-01-02.md"));

        vm.OpenToday();
        vm.ActiveTab!.Text += "elle yazdım\n"; // kaydedilmemiş
        Assert.True(vm.Capture("ikinci\nsatır"));
        Assert.Equal("# 2030-01-02\n\n- 09:05 ilk fikir\nelle yazdım\n- 09:05 ikinci\n  satır\n", f.Read("Günlük/2030-01-02.md"));
        Assert.False(vm.ActiveTab.HasConflict);
        Assert.Equal(f.Read("Günlük/2030-01-02.md"), vm.ActiveTab.Text);

        vm.Settings.CaptureTarget = "gelen-kutusu";
        Assert.True(vm.Capture("kutuya"));
        Assert.Equal("# Gelen Kutusu\n\n- 09:05 kutuya\n", f.Read("Gelen Kutusu.md"));
        Assert.False(vm.Capture("   "));
        session.Dispose();
    }
}

public class SettingsAndSystemTests
{
    [Fact]
    public void Settings_validation_rejects_bad_values_without_touching_target()
    {
        var target = new IplikSettings();
        var svm = new SettingsViewModel(target, @"C:\Kasa", null)
        {
            FontSize = "99",
            TrashRetentionDays = "0",
            CaptureHotkey = "I",
            DailyFormat = "yyyy/MM/dd",
            TemplatesFolder = "../dışarı",
            InboxNote = "C:\\x.md",
        };
        Assert.False(svm.TryApply(target));
        Assert.Contains("Yazı boyutu", svm.Error);
        Assert.Contains("Çöp saklama", svm.Error);
        Assert.Contains("Kısayol geçersiz", svm.Error);
        Assert.Contains("biçimi", svm.Error);
        Assert.Contains("Şablon klasörü", svm.Error);
        Assert.Contains("Gelen kutusu", svm.Error);
        Assert.Equal(15, target.FontSize);
        Assert.Equal("Ctrl+Alt+I", target.CaptureHotkey);
    }

    [Fact]
    public void Settings_apply_and_claude_commands()
    {
        var target = new IplikSettings();
        var svm = new SettingsViewModel(target, @"C:\Notlar Klasörü", @"C:\Dev\iplik\Iplik.Mcp.exe")
        {
            Theme = "koyu",
            FontSize = "16,5",
            CaptureHotkey = "alt+ctrl+k",
            CaptureToInbox = true,
            DailyFolder = "",
            DailyTemplate = "Şablonlar/Gün",
            ClaudeAllowWrite = true,
            ClaudeAllowEdit = true,
            ClaudeHiddenFolders = "Özel\r\n\r\nSağlık/\n",
            SoftwareRendering = true,
        };
        Assert.True(svm.TryApply(target));
        Assert.Null(svm.Error);
        Assert.Equal("koyu", target.Theme);
        Assert.Equal(16.5, target.FontSize);
        Assert.Equal("Ctrl+Alt+K", target.CaptureHotkey);
        Assert.Equal("gelen-kutusu", target.CaptureTarget);
        Assert.Equal(string.Empty, target.DailyFolder);
        Assert.Equal("Şablonlar/Gün.md", target.DailyTemplate);
        Assert.True(target.Claude.AllowWrite);
        Assert.True(target.Claude.AllowEdit);
        Assert.True(target.SoftwareRendering);
        Assert.Equal(new[] { "Özel", "Sağlık" }, target.Claude.HiddenFolders);

        Assert.Equal(@"claude mcp add --scope user iplik -- ""C:\Dev\iplik\Iplik.Mcp.exe"" --kasa ""C:\Notlar Klasörü""", svm.ClaudeCodeCommand);
        using var json = JsonDocument.Parse(svm.ClaudeDesktopJson);
        var server = json.RootElement.GetProperty("mcpServers").GetProperty("iplik");
        Assert.Equal(@"C:\Dev\iplik\Iplik.Mcp.exe", server.GetProperty("command").GetString());
        Assert.Equal(new[] { "--kasa", @"C:\Notlar Klasörü" }, server.GetProperty("args").EnumerateArray().Select(a => a.GetString()));
    }

    [Fact]
    public async Task Connection_test_runs_the_real_mcp_server()
    {
        string? exe = SettingsViewModel.FindMcpExe();
        if (exe is null)
        {
            return; // Sunucu derlenmemiş (yalnız uygulama derlendi).
        }

        using var f = new AppFixture();
        var svm = new SettingsViewModel(new IplikSettings(), f.Vault, exe);
        await svm.TestConnectionAsync();
        Assert.Contains("Notlar: ", svm.TestOutput);
        Assert.Contains("notlari_ara", svm.TestOutput);

        var missing = new SettingsViewModel(new IplikSettings(), f.Vault, null);
        await missing.TestConnectionAsync();
        Assert.Contains("bulunamadı", missing.TestOutput);
    }

    [Fact]
    public void Startup_registration_uses_given_registry_key()
    {
        string key = @"Software\IplikTest\Run-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            var reg = new StartupRegistration(key);
            Assert.False(reg.IsEnabled(@"C:\x\Iplik.exe"));
            reg.Set(true, @"C:\x\Iplik.exe");
            Assert.True(reg.IsEnabled(@"C:\x\Iplik.exe"));
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))
            {
                Assert.Equal("\"C:\\x\\Iplik.exe\" --tepside", k!.GetValue(StartupRegistration.ValueName));
            }

            reg.Set(false, @"C:\x\Iplik.exe");
            Assert.False(reg.IsEnabled(@"C:\x\Iplik.exe"));
            reg.Set(false, @"C:\x\Iplik.exe"); // yokken kaldırmak hata vermez
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\IplikTest", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Hotkey_keys_palettes_and_fullscreen_query()
    {
        Assert.Equal((uint)'I', GlobalHotkey.VirtualKey("I"));
        Assert.Equal((uint)'7', GlobalHotkey.VirtualKey("7"));
        Assert.Equal(0x70u, GlobalHotkey.VirtualKey("F1"));
        Assert.Equal(0x87u, GlobalHotkey.VirtualKey("F24"));
        Assert.Equal(0x20u, GlobalHotkey.VirtualKey("Space"));
        Assert.Equal(0u, GlobalHotkey.VirtualKey("Bilinmeyen"));

        Assert.Same(Palette.Dark, Palette.For("koyu"));
        Assert.Same(Palette.Light, Palette.For("acik"));
        Assert.Contains(Palette.For("sistem"), new[] { Palette.Light, Palette.Dark });
        _ = Fullscreen.IsActive(); // P/Invoke çalışır, istisna atmaz
    }

    [Fact]
    public void Small_windows_and_settings_window_can_be_built()
    {
        int captured = Sta.Run(() =>
        {
            var sent = new List<string>();
            var capture = new QuickCaptureWindow("2030-01-02", t => { sent.Add(t); return true; });
            var settings = new SettingsWindow(new SettingsViewModel(new IplikSettings(), @"C:\K", null), _ => true, () => { });
            capture.Close();
            settings.Close();
            return sent.Count;
        });
        Assert.Equal(0, captured);
    }

    [Fact]
    public async Task Undo_create_closes_tab_instead_of_retargeting_into_trash()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        Assert.True(vm.CreateAndOpen("Gecici.md", "# Merhaba"));
        Assert.Single(vm.Tabs);
        Assert.Equal("Gecici.md", vm.ActiveTab!.Path);

        Assert.True(vm.UndoLast());
        Assert.Empty(vm.Tabs);
        Assert.Null(vm.ActiveTab);
        session.Dispose();
    }
}
