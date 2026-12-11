using Iplik.Core.Settings;

namespace Iplik.Tests;

public class SettingsTests
{
    [Fact]
    public void Missing_file_gives_safe_defaults()
    {
        using var v = new TempVault();
        var s = IplikSettings.Load(Path.Combine(v.Base, "yok.json"), out string? warning);
        Assert.Null(warning);
        Assert.False(s.Claude.AllowWrite); // Claude varsayılan olarak salt okunur
        Assert.Equal(new[] { "Özel" }, s.Claude.HiddenFolders);
        Assert.Equal("Ctrl+Alt+I", s.CaptureHotkey);
        Assert.Equal(30, s.TrashRetentionDays);
        Assert.Equal("Günlük", s.DailyFolder);
    }

    [Fact]
    public void Corrupt_file_gives_defaults_and_warning()
    {
        using var v = new TempVault();
        string path = Path.Combine(v.Base, "settings.json");
        File.WriteAllText(path, "{ \"Claude\": { \"AllowWrite\": tru");
        var s = IplikSettings.Load(path, out string? warning);
        Assert.NotNull(warning);
        Assert.False(s.Claude.AllowWrite);
    }

    [Fact]
    public void Invalid_values_are_normalized()
    {
        using var v = new TempVault();
        string path = Path.Combine(v.Base, "settings.json");
        File.WriteAllText(path, """
        {
          "theme": "KOYU",
          "fontSize": 400,
          "maxLineWidth": -5,
          "dailyFolder": "../dışarı",
          "dailyFormat": "yyyy/MM/dd",
          "templatesFolder": ".gizli",
          "captureTarget": "nereye",
          "inboxNote": "C:\\x.md",
          "captureHotkey": "I",
          "trashRetentionDays": 0,
          "claude": { "allowWrite": true, "hiddenFolders": ["Özel/", "  ", "özel", "Kişisel\\Günlük"] }
        }
        """);
        var s = IplikSettings.Load(path, out string? warning);
        Assert.NotNull(warning);
        Assert.Equal("koyu", s.Theme);
        Assert.Equal(40, s.FontSize);
        Assert.Equal(760, s.MaxLineWidth);
        Assert.Equal("Günlük", s.DailyFolder);
        Assert.Equal("yyyy-MM-dd", s.DailyFormat);
        Assert.Equal("Şablonlar", s.TemplatesFolder);
        Assert.Equal("gunluk", s.CaptureTarget);
        Assert.Equal("Gelen Kutusu.md", s.InboxNote);
        Assert.Equal("Ctrl+Alt+I", s.CaptureHotkey);
        Assert.Equal(1, s.TrashRetentionDays);
        Assert.True(s.Claude.AllowWrite);
        Assert.Equal(new[] { "Özel", "Kişisel/Günlük" }, s.Claude.HiddenFolders);
    }

    [Fact]
    public void Save_and_load_roundtrip()
    {
        using var v = new TempVault();
        string path = Path.Combine(v.Base, "alt", "settings.json");
        var s = new IplikSettings { VaultPath = @"C:\Notlar", CaptureHotkey = "alt+ctrl+n", CaptureTarget = "gelen-kutusu" };
        s.Claude.AllowWrite = true;
        s.Claude.HiddenFolders.Add("Sağlık");
        s.Save(path);
        Assert.Contains("Sağlık", File.ReadAllText(path)); // Türkçe karakterler kaçışsız
        var loaded = IplikSettings.Load(path, out string? warning);
        Assert.Null(warning);
        Assert.Equal(@"C:\Notlar", loaded.VaultPath);
        Assert.Equal("Ctrl+Alt+N", loaded.CaptureHotkey);
        Assert.Equal("gelen-kutusu", loaded.CaptureTarget);
        Assert.True(loaded.Claude.AllowWrite);
        Assert.Equal(new[] { "Özel", "Sağlık" }, loaded.Claude.HiddenFolders);
        Assert.True(loaded.Claude.ToVisibility().IsHiddenPath("sağlık/tahlil.md"));
    }

    [Theory]
    [InlineData("Ctrl+Alt+I", "Ctrl+Alt+I")]
    [InlineData("alt + ctrl + i", "Ctrl+Alt+I")]
    [InlineData("Control+Shift+F5", "Ctrl+Shift+F5")]
    [InlineData("Win+Space", "Win+Space")]
    [InlineData("Ctrl+Alt+Shift+Win+9", "Ctrl+Alt+Shift+Win+9")]
    [InlineData("CTRL+pageup", "Ctrl+PageUp")]
    public void Valid_hotkeys(string text, string expected)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(expected, g!.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("I")]
    [InlineData("Shift+I")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Ctrl+I")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Ğ")]
    [InlineData("Ctrl+I+Alt")]
    [InlineData("Ctrl+Bilinmeyen")]
    public void Invalid_hotkeys(string? text) => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Fact]
    public void Settings_file_with_utf8_bom_is_read()
    {
        using var v = new TempVault();
        string path = Path.Combine(v.Base, "settings.json");
        File.WriteAllText(path, "{ \"Theme\": \"koyu\", \"Claude\": { \"AllowWrite\": true } }", new System.Text.UTF8Encoding(true));
        Assert.Equal(0xEF, File.ReadAllBytes(path)[0]);
        var s = IplikSettings.Load(path, out string? warning);
        Assert.Null(warning);
        Assert.Equal("koyu", s.Theme);
        Assert.True(s.Claude.AllowWrite);
    }

    [Fact]
    public void DailyFormat_reserved_name_is_normalized()
    {
        var s = new IplikSettings { DailyFormat = "'CON'" };
        var fixes = s.Normalize();
        Assert.Equal("yyyy-MM-dd", s.DailyFormat);
        Assert.NotEmpty(fixes);
    }
}
