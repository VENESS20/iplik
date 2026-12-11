using System.Globalization;
using Iplik.Core.Settings;
using Iplik.Core.Writing;
using Iplik.Mcp;
using ModelContextProtocol;

namespace Iplik.Tests;

/// <summary>MCP araçlarının doğrudan (süreç başlatmadan) testleri. Her test geçici kasa ve ayar dosyası kullanır.</summary>
public class McpToolsTests
{
    internal sealed class Env : IDisposable
    {
        public Env(bool allowWrite, params string[] hiddenFolders)
        {
            Vault = new TempVault(copyFixture: true);
            SettingsPath = Path.Combine(Vault.Base, "settings.json");
            LogPath = Path.Combine(Vault.Base, "mcp.log");
            var s = new IplikSettings();
            s.Claude.AllowWrite = allowWrite;
            s.Claude.HiddenFolders = hiddenFolders.Length > 0 ? hiddenFolders.ToList() : new List<string> { "Özel" };
            s.Save(SettingsPath);
            Service = new VaultService(Vault.Root, SettingsPath, Vault.BackupDir, new AccessLog(LogPath), Vault.Clock);
            Read = new IplikReadTools(Service);
            Write = new IplikWriteTools(Service);
            Edit = new IplikEditTools(Service);
        }

        public IplikEditTools Edit { get; }

        public void SetAllowEdit(bool allow)
        {
            var s = IplikSettings.Load(SettingsPath, out _);
            s.Claude.AllowEdit = allow;
            s.Save(SettingsPath);
            File.SetLastWriteTimeUtc(SettingsPath, DateTime.UtcNow.AddSeconds(allow ? 6 : 8));
        }

        public TempVault Vault { get; }

        public string SettingsPath { get; }

        public string LogPath { get; }

        public VaultService Service { get; }

        public IplikReadTools Read { get; }

        public IplikWriteTools Write { get; }

        public string Log => File.Exists(LogPath) ? File.ReadAllText(LogPath) : string.Empty;

        public void SetAllowWrite(bool allow)
        {
            var s = IplikSettings.Load(SettingsPath, out _);
            s.Claude.AllowWrite = allow;
            s.Save(SettingsPath);
            File.SetLastWriteTimeUtc(SettingsPath, DateTime.UtcNow.AddSeconds(allow ? 2 : 4));
        }

        public void Dispose() => Vault.Dispose();
    }

    private static string Message(Action action) => Assert.Throws<McpException>(action).Message;

    [Fact]
    public void Search_reads_and_hides_private_notes()
    {
        using var e = new Env(allowWrite: false);
        string hits = e.Read.Search("zettelkasten");
        Assert.StartsWith("10 not bulundu.", hits, StringComparison.Ordinal);
        Assert.Contains("## Kavramlar/Zettelkasten.md", hits);
        Assert.Contains("etiketler: kavram, yöntem", hits);

        Assert.DoesNotContain("Özel/", e.Read.Search("gizli"));
        Assert.DoesNotContain("MCP Güvenliği.md", e.Read.Search("kapali"));
        Assert.Equal("Sonuç yok.", e.Read.Search("burada gizli şeyler"));
    }

    [Fact]
    public void Hidden_notes_look_exactly_like_missing_notes()
    {
        using var e = new Env(allowWrite: false);
        Assert.Equal("Not bulunamadı: Özel/Şifreler.md", Message(() => e.Read.Read("Özel/Şifreler.md")));
        Assert.Equal("Not bulunamadı: Yok/Hiç.md", Message(() => e.Read.Read("Yok/Hiç.md")));
        Assert.Equal("Not bulunamadı: Şifreler", Message(() => e.Read.Read("Şifreler")));
        Assert.Equal("Not bulunamadı: MCP Güvenliği", Message(() => e.Read.Read("MCP Güvenliği")));
        Assert.Equal("Not bulunamadı: Kavramlar/MCP Güvenliği.md", Message(() => e.Read.Links("Kavramlar/MCP Güvenliği.md")));
        Assert.Equal("Not yok.", e.Read.List(klasor: "Özel"));
    }

    [Theory]
    [InlineData("../beklenen-baglantilar.tsv")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData(".iplik/gunluk.json")]
    [InlineData("\\\\sunucu\\pay\\x.md")]
    public void Paths_outside_the_vault_are_rejected(string path)
    {
        using var e = new Env(allowWrite: true);
        Assert.StartsWith("Geçersiz yol", Message(() => e.Read.Read(path)), StringComparison.Ordinal);
        Assert.StartsWith("Geçersiz yol", Message(() => e.Write.Append(path, "x")), StringComparison.Ordinal);
    }

    [Fact]
    public void No_tool_output_leaks_hidden_notes()
    {
        using var e = new Env(allowWrite: false, "Özel", "Arşiv");
        var outputs = new List<string>
        {
            e.Read.List(sinir: 500), e.Read.Tags(), e.Read.Today(), e.Read.ProjectContext("İplik"), e.Read.ProjectContext("OyunPort"),
        };
        foreach (string q in new[] { "a", "e", "i", "zettelkasten", "gizli", "kapali", "eski", "ana sayfa", "etiket:karar", "yol:Arşiv/" })
        {
            outputs.Add(e.Read.Search(q, 50));
        }

        foreach (var note in e.Service.Visible().Notes)
        {
            outputs.Add(e.Read.Read(note.Path));
            outputs.Add(e.Read.Links(note.Path));
        }

        string[] secrets =
        {
            "Özel/Şifreler", "Kavramlar/MCP Güvenliği.md", "Arşiv/", "Burada gizli şeyler var", "Bu not Claude'a kapalı", "Eski ana sayfa", "Eski Fikir",
        };
        foreach (string output in outputs)
        {
            foreach (string secret in secrets)
            {
                Assert.DoesNotContain(secret, output);
            }
        }
    }

    [Fact]
    public void Read_section_links_tags_list_and_project_context()
    {
        using var e = new Env(allowWrite: false);
        string section = e.Read.Read("Zettelkasten", bolum: "kaynaklar");
        Assert.Contains("## Kaynaklar", section);
        Assert.Contains("[[Luhmann]]", section);
        Assert.DoesNotContain("Not kutusu yöntemi", section);
        Assert.Equal("Başlık bulunamadı: Yok", Message(() => e.Read.Read("Zettelkasten", "Yok")));

        string links = e.Read.Links("Kavramlar/Zettelkasten.md");
        Assert.Contains("- Kavramlar/Bağlantılı Düşünme.md", links);
        Assert.Contains("- [[Okuma Listesi]]", links);
        Assert.Contains("- Arşiv/Eski Fikir.md:3 — [[Zettelkasten]]", links);

        Assert.Contains("#günlük (14)", e.Read.Tags());
        Assert.StartsWith("2 not.", e.Read.List(etiket: "proje"), StringComparison.Ordinal);
        Assert.StartsWith("17 not (ilk 3 gösteriliyor).", e.Read.List(klasor: "günlük", sinir: 3), StringComparison.Ordinal);

        string project = e.Read.ProjectContext("iplik");
        Assert.Contains("# Proje: Projeler/iplik", project);
        Assert.Contains("Amaç: yerel not uygulaması.", project);
        Assert.Contains("## Notlar (3)", project);
        Assert.StartsWith("Proje bulunamadı", Message(() => e.Read.ProjectContext("Yok")), StringComparison.Ordinal);
        Assert.Equal("Geçersiz proje adı.", Message(() => e.Read.ProjectContext("../Kişiler")));
        Assert.Equal("Geçersiz proje adı.", Message(() => e.Read.ProjectContext("İplik/Alt")));
    }

    [Fact]
    public void Today_note_follows_settings_and_clock()
    {
        using var e = new Env(allowWrite: false);
        e.Vault.Clock.UtcNow = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        string date = e.Vault.Clock.UtcNow.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal($"Günlük/{date}.md", e.Service.TodayPath());
        Assert.Contains("# 1 Aralık 2026", e.Read.Today());

        e.Vault.Clock.UtcNow = new DateTime(2030, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.StartsWith("Bugünün notu henüz yok (Günlük/2030-06-01.md)", e.Read.Today(), StringComparison.Ordinal);
    }

    [Fact]
    public void Service_sees_external_changes_without_restart()
    {
        using var e = new Env(allowWrite: false);
        Assert.Equal("Sonuç yok.", e.Read.Search("yenieklenenkelime"));
        e.Vault.Write("Dışarıdan.md", "yenieklenenkelime");
        Assert.Contains("Dışarıdan.md", e.Read.Search("yenieklenenkelime"));
        File.Delete(e.Vault.Full("Dışarıdan.md"));
        Assert.Equal("Sonuç yok.", e.Read.Search("yenieklenenkelime"));

        // Ayarda gizli klasör eklenince hemen gizlenir.
        var s = IplikSettings.Load(e.SettingsPath, out _);
        s.Claude.HiddenFolders.Add("Kişiler");
        s.Save(e.SettingsPath);
        File.SetLastWriteTimeUtc(e.SettingsPath, DateTime.UtcNow.AddSeconds(3));
        Assert.Equal("Not bulunamadı: Kişiler/Emre.md", Message(() => e.Read.Read("Kişiler/Emre.md")));
    }

    [Fact]
    public void Access_log_never_contains_queries_or_content()
    {
        using var e = new Env(allowWrite: true);
        e.Read.Search("benzersizsorgu123");
        e.Read.Read("Kavramlar/Çay.md");
        e.Write.Create("Claude/Yeni.md", "gizli içerik 456");
        string log = e.Log;
        Assert.Contains("\tnotlari_ara\t-\t0 sonuç", log);
        Assert.Contains("\tnotu_oku\tKavramlar/Çay.md\tok", log);
        Assert.Contains("\tnot_olustur\tClaude/Yeni.md\tok", log);
        Assert.DoesNotContain("benzersizsorgu123", log);
        Assert.DoesNotContain("Sıcak içilir", log);
        Assert.DoesNotContain("gizli içerik 456", log);
    }

    [Fact]
    public void Write_tools_refuse_when_permission_is_off()
    {
        using var e = new Env(allowWrite: false);
        string expected = "Claude'un not yazma izni kapalı (İplik → Ayarlar → Claude).";
        Assert.Equal(expected, Message(() => e.Write.Create("A.md", "x")));
        Assert.Equal(expected, Message(() => e.Write.Append("Ana Sayfa", "x")));
        Assert.Equal(expected, Message(() => e.Write.AppendToday("x")));
        Assert.False(e.Vault.Exists("A.md"));
    }

    [Fact]
    public void Turning_permission_off_takes_effect_immediately()
    {
        using var e = new Env(allowWrite: true);
        Assert.StartsWith("Oluşturuldu", e.Write.Create("A.md", "x"), StringComparison.Ordinal);
        e.SetAllowWrite(false);
        Assert.StartsWith("Claude'un not yazma izni kapalı", Message(() => e.Write.Create("B.md", "x")), StringComparison.Ordinal);
        Assert.False(e.Vault.Exists("B.md"));
    }

    [Fact]
    public void Create_never_overwrites_and_never_reveals_hidden_notes()
    {
        using var e = new Env(allowWrite: true);
        Assert.Equal("Oluşturuldu: Projeler/İplik/Oturumlar/2026-12-01.md (İplik'te geri alınabilir.)",
            e.Write.Create("Projeler/İplik/Oturumlar/2026-12-01", "# Oturum\n- [[Kararlar]] okundu"));
        Assert.Equal("# Oturum\n- [[Kararlar]] okundu", e.Vault.Read("Projeler/İplik/Oturumlar/2026-12-01.md"));

        string ana = e.Vault.Read("Ana Sayfa.md");
        Assert.Equal(IplikWriteTools.CannotCreate, Message(() => e.Write.Create("Ana Sayfa.md", "ezmeye çalış")));
        Assert.Equal(ana, e.Vault.Read("Ana Sayfa.md"));

        // Gizli klasör, gizli not ve gerçekten var olan not aynı yanıtı alır.
        Assert.Equal(IplikWriteTools.CannotCreate, Message(() => e.Write.Create("Özel/Yeni.md", "x")));
        Assert.Equal(IplikWriteTools.CannotCreate, Message(() => e.Write.Create("Özel/Şifreler.md", "x")));
        Assert.Equal(IplikWriteTools.CannotCreate, Message(() => e.Write.Create("Kavramlar/MCP Güvenliği.md", "x")));
        Assert.False(e.Vault.Exists("Özel/Yeni.md"));

        Assert.StartsWith("Geçersiz yol", Message(() => e.Write.Create("../dışarı.md", "x")), StringComparison.Ordinal);
        Assert.StartsWith("Geçersiz yol", Message(() => e.Write.Create(".obsidian/x.md", "x")), StringComparison.Ordinal);
        Assert.Equal("İçerik boş.", Message(() => e.Write.Create("Boş.md", "  ")));
        Assert.StartsWith("İçerik çok uzun", Message(() => e.Write.Create("Uzun.md", new string('a', IplikWriteTools.MaxContent + 1))), StringComparison.Ordinal);

        var entry = e.Vault.Writer().Journal().First();
        Assert.Equal(JournalSources.Claude, entry.Source);
        Assert.Equal(JournalKind.Create, entry.Kind);
    }

    [Fact]
    public void Append_only_adds_and_respects_hidden_notes()
    {
        using var e = new Env(allowWrite: true);
        Assert.StartsWith("Eklendi: Kavramlar/Zettelkasten.md", e.Write.Append("Zettelkasten", "- [[Sönke Ahrens]]", baslik: "Kaynaklar"), StringComparison.Ordinal);
        Assert.EndsWith("- [[Luhmann]]\n- [[Sönke Ahrens]]\n", e.Vault.Read("Kavramlar/Zettelkasten.md"), StringComparison.Ordinal);

        Assert.Equal("Not bulunamadı: Özel/Şifreler.md", Message(() => e.Write.Append("Özel/Şifreler.md", "x")));
        Assert.Equal("Not bulunamadı: MCP Güvenliği", Message(() => e.Write.Append("MCP Güvenliği", "x")));
        Assert.Equal("Başlık bulunamadı: Yok", Message(() => e.Write.Append("Zettelkasten", "x", baslik: "Yok")));
        Assert.Equal("Burada gizli şeyler var. [[Ana Sayfa]]", e.Vault.Read("Özel/Şifreler.md").Split('\n')[2]);
    }

    [Fact]
    public void Append_today_creates_from_template_and_adds_lines()
    {
        using var e = new Env(allowWrite: true);
        e.Vault.Write("Şablonlar/Gün.md", "# {{tarih}}\n\n## Notlar\n");
        var s = IplikSettings.Load(e.SettingsPath, out _);
        s.DailyTemplate = "Şablonlar/Gün.md";
        s.Save(e.SettingsPath);
        File.SetLastWriteTimeUtc(e.SettingsPath, DateTime.UtcNow.AddSeconds(3));

        e.Vault.Clock.UtcNow = new DateTime(2030, 6, 1, 9, 5, 0, DateTimeKind.Utc);
        var local = e.Vault.Clock.UtcNow.ToLocalTime();
        string path = e.Service.TodayPath();
        Assert.StartsWith("Eklendi: " + path, e.Write.AppendToday("İplik MCP\nyazıldı"), StringComparison.Ordinal);
        e.Write.AppendToday("ikinci");

        string day = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        string expected = $"# {day}\n\n## Notlar\n- {time} (Claude) İplik MCP yazıldı\n- {time} (Claude) ikinci\n";
        Assert.Equal(expected, e.Vault.Read(path));
    }

    [Fact]
    public void Claude_changes_can_be_undone_from_the_app()
    {
        using var e = new Env(allowWrite: true);
        e.Write.Create("Claude Notu.md", "x");
        e.Vault.Writer().Create("Benim Notum.md", "y");
        Assert.True(e.Vault.Writer().UndoLast(JournalSources.Claude).Success);
        Assert.False(e.Vault.Exists("Claude Notu.md"));
        Assert.True(e.Vault.Exists("Benim Notum.md"));
    }

    [Fact]
    public void Edit_tools_need_both_permissions()
    {
        using var e = new Env(allowWrite: true);
        string zettel = e.Vault.Read("Kavramlar/Zettelkasten.md");
        Assert.Equal(IplikEditTools.EditDisabled, Message(() => e.Edit.ReplaceSection("Zettelkasten", "Kaynaklar", "x")));
        Assert.Equal(IplikEditTools.EditDisabled, Message(() => e.Edit.MoveToTrash("Zettelkasten")));

        e.SetAllowEdit(true);
        e.SetAllowWrite(false); // düzenleme izni tek başına yetmez
        Assert.Equal(IplikEditTools.EditDisabled, Message(() => e.Edit.MoveToTrash("Zettelkasten")));
        Assert.Equal(zettel, e.Vault.Read("Kavramlar/Zettelkasten.md"));
    }

    [Fact]
    public void Replace_section_changes_one_section_and_can_be_undone()
    {
        using var e = new Env(allowWrite: true);
        e.SetAllowEdit(true);
        string before = e.Vault.Read("Kavramlar/Zettelkasten.md");

        Assert.StartsWith("Değiştirildi: Kavramlar/Zettelkasten.md → Kaynaklar", e.Edit.ReplaceSection("Zettelkasten", "## Kaynaklar", "- [[Sönke Ahrens]]"), StringComparison.Ordinal);
        string after = e.Vault.Read("Kavramlar/Zettelkasten.md");
        Assert.EndsWith("## Kaynaklar\n- [[Sönke Ahrens]]\n", after, StringComparison.Ordinal);
        Assert.Contains("Not kutusu yöntemi.", after);
        Assert.DoesNotContain("[[Luhmann]]", after);

        var entry = e.Vault.Writer().Journal().First();
        Assert.Equal(JournalSources.Claude, entry.Source);
        Assert.True(e.Vault.Writer().UndoLast(JournalSources.Claude).Success);
        Assert.Equal(before, e.Vault.Read("Kavramlar/Zettelkasten.md"));

        Assert.Equal("Başlık bulunamadı: Yok", Message(() => e.Edit.ReplaceSection("Zettelkasten", "Yok", "x")));
        Assert.Equal("Başlık gerekli.", Message(() => e.Edit.ReplaceSection("Zettelkasten", " ", "x")));
        Assert.Equal("Not bulunamadı: Özel/Şifreler.md", Message(() => e.Edit.ReplaceSection("Özel/Şifreler.md", "x", "x")));
        Assert.Contains("\tbolum_degistir\tKavramlar/Zettelkasten.md\tok", e.Log);
        Assert.DoesNotContain("Sönke", e.Log);
    }

    [Fact]
    public void Trash_moves_to_app_trash_never_deletes_and_hides_private_notes()
    {
        using var e = new Env(allowWrite: true);
        e.SetAllowEdit(true);
        string before = e.Vault.Read("Kavramlar/Çay.md");

        string result = e.Edit.MoveToTrash("Kavramlar/Çay.md");
        Assert.StartsWith("Çöpe taşındı: Kavramlar/Çay.md. İplik → Çöp'ten geri yüklenebilir; 30 gün sonra kalıcı silinir.", result, StringComparison.Ordinal);
        Assert.False(e.Vault.Exists("Kavramlar/Çay.md"));
        var trash = Assert.Single(e.Vault.Writer().ListTrash());
        Assert.Equal("Kavramlar/Çay.md", trash.OriginalPath);
        Assert.Equal(JournalSources.Claude, trash.Source);
        Assert.Equal(before, e.Vault.Read(trash.TrashPath));
        Assert.Equal("Not bulunamadı: Kavramlar/Çay.md", Message(() => e.Read.Read("Kavramlar/Çay.md")));

        Assert.True(e.Vault.Writer().UndoLast(JournalSources.Claude).Success);
        Assert.Equal(before, e.Vault.Read("Kavramlar/Çay.md"));

        Assert.Equal("Not bulunamadı: Özel/Şifreler.md", Message(() => e.Edit.MoveToTrash("Özel/Şifreler.md")));
        Assert.Equal("Not bulunamadı: MCP Güvenliği", Message(() => e.Edit.MoveToTrash("MCP Güvenliği")));
        Assert.True(e.Vault.Exists("Özel/Şifreler.md"));
        Assert.StartsWith("Geçersiz yol", Message(() => e.Edit.MoveToTrash(".iplik/cop.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Options_parsing()
    {
        Assert.True(McpOptions.TryParse(new[] { "--kasa", "C:\\K", "--ayarlar", "a.json", "--sina" }, out var o, out _));
        Assert.Equal("C:\\K", o.VaultPath);
        Assert.Equal("a.json", o.SettingsPath);
        Assert.True(o.SelfTest);
        Assert.False(McpOptions.TryParse(new[] { "--kasa" }, out _, out string? error));
        Assert.Equal("--kasa için değer eksik.", error);
        Assert.False(McpOptions.TryParse(new[] { "--bilinmeyen" }, out _, out error));
        Assert.True(McpOptions.TryParse(Array.Empty<string>(), out var d, out _));
        Assert.Null(d.VaultPath);
        Assert.EndsWith(Path.Combine("Iplik", "settings.json"), d.SettingsPath, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_deletion_reverts_to_defaults_and_revokes_write()
    {
        using var e = new Env(allowWrite: true);
        Assert.True(e.Service.Settings.Claude.AllowWrite);

        File.Delete(e.SettingsPath);
        Assert.False(e.Service.Settings.Claude.AllowWrite);
        Assert.Contains("izni kapalı", Message(() => e.Write.Create("Yasak.md", "x")));
    }

    [Fact]
    public void Turkish_ntfs_distinct_filenames_do_not_crash_vault_service()
    {
        using var e = new Env(allowWrite: false);
        e.Vault.Write("Kavramlar/Ismail.md", "# ASCII");
        e.Vault.Write("Kavramlar/İsmail.md", "# Dotted");
        var snap = e.Service.Current();
        Assert.Contains(snap.Notes, n => n.Path == "Kavramlar/Ismail.md");
        Assert.Contains(snap.Notes, n => n.Path == "Kavramlar/İsmail.md");
    }

    [Fact]
    public void List_with_slash_folder_returns_notes()
    {
        using var e = new Env(allowWrite: false);
        string output = e.Read.List(klasor: "/");
        Assert.DoesNotContain("Not yok.", output);
    }
}
