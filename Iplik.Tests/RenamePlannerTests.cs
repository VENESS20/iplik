using Iplik.Core.Index;
using Iplik.Core.Text;
using Iplik.Core.Writing;

namespace Iplik.Tests;

public class RenamePlannerTests
{
    /// <summary>
    /// Değişmez: taşımadan önce X'e çözülen her bağlantı, taşımadan sonra aynı kaynakta (taşındıysa yeni yolunda),
    /// aynı sırada, X'in yeni yoluna çözülür. Hayaletler aynı kalır.
    /// </summary>
    private static void AssertLinksPreserved(VaultSnapshot before, VaultSnapshot after, IReadOnlyDictionary<string, string> moves)
    {
        string Map(string p) => moves.TryGetValue(p, out var n) ? n : p;
        Assert.Equal(before.Count, after.Count);
        var problems = new List<string>();
        foreach (var note in before.Notes)
        {
            var oldLinks = before.OutgoingLinks(note.Path);
            var newLinks = after.OutgoingLinks(Map(note.Path));
            if (oldLinks.Count != newLinks.Count)
            {
                problems.Add($"{note.Path}: bağlantı sayısı {oldLinks.Count} → {newLinks.Count}");
                continue;
            }

            for (int i = 0; i < oldLinks.Count; i++)
            {
                string expected = oldLinks[i].Target is { } t ? Map(t.Path) : "?" + oldLinks[i].GhostKey;
                string actual = newLinks[i].Target?.Path ?? "?" + newLinks[i].GhostKey;
                if (expected != actual)
                {
                    problems.Add($"{note.Path} #{i}: beklenen {expected}, bulunan {actual}");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.Equal(before.Ghosts().Select(g => g.Key), after.Ghosts().Select(g => g.Key));
    }

    [Fact]
    public void Rename_note_updates_every_link_form()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.Plan(before, "Kavramlar/Zettelkasten.md", "Kavramlar/Not Kutusu");
        Assert.Equal("Kavramlar/Not Kutusu.md", plan.Moves.Single().To);
        Assert.Equal(14, plan.LinkCount);
        Assert.Equal(9, plan.FileCount);

        var result = v.Writer().Apply(plan);
        Assert.True(result.Success, result.Message);
        var after = v.Snapshot();
        AssertLinksPreserved(before, after, new Dictionary<string, string> { ["Kavramlar/Zettelkasten.md"] = "Kavramlar/Not Kutusu.md" });

        Assert.Equal("# Eski Fikir\n\n[[Not Kutusu]] [[Not Kutusu]] [[Not Kutusu|Z]] [[Not Kutusu#Kaynaklar|kaynaklar]]\n", v.Read("Arşiv/Eski Fikir.md"));
        string md = v.Read("Kavramlar/Markdown Bağlantıları.md");
        Assert.Contains("[mutlak](/Kavramlar/Not%20Kutusu.md)", md);
        Assert.Contains("![alt](Not%20Kutusu.md)", md);
        Assert.Contains("[başlıklı](Not%20Kutusu.md#Kaynaklar \"başlık\")", md);
        Assert.Contains("- 13:00 ![[Not Kutusu]]", v.Read("Günlük/2026-12-01.md"));

        string code = v.Read("Kavramlar/Kod Örnekleri.md");
        Assert.Contains("`[[tek]]`", code);
        Assert.Contains("[[Hâlâ Kod]]", code);
        Assert.Contains("ama [[Not Kutusu]] gerçek", code);

        byte[] bom = v.Bytes("Kavramlar/BOM.md");
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bom[..3]);
        Assert.Equal("# BOM\r\n\r\n[[Not Kutusu]]\r\n#bom\r\n", TextFormat.Decode(bom));
    }

    [Fact]
    public void Undo_rename_restores_every_byte()
    {
        using var v = new TempVault(copyFixture: true);
        var original = v.Contents();
        var w = v.Writer();
        Assert.True(w.Apply(RenamePlanner.Plan(v.Snapshot(), "Kavramlar/Zettelkasten.md", "Arşiv/Kutu.md")).Success);
        Assert.NotEqual(original, v.Contents());
        var undo = w.UndoLast();
        Assert.True(undo.Success, undo.Message);
        Assert.Equal(original, v.Contents());
    }

    [Fact]
    public void Move_folder_keeps_all_links_including_relative_ones()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.PlanFolder(before, "Projeler/İplik", "Arşiv/İplik");
        Assert.Equal(3, plan.Moves.Count);
        Assert.True(v.Writer().Apply(plan).Success);

        var moves = plan.Moves.ToDictionary(m => m.From, m => m.To);
        AssertLinksPreserved(before, v.Snapshot(), moves);
        Assert.Contains("[kararlar](../../Arşiv/İplik/Kararlar.md#Kararlar)", v.Read("Projeler/OyunPort/Toplantı Notları.md"));
        Assert.Contains("[[Arşiv/İplik/Bağlam]]", v.Read("Projeler/OyunPort/Bağlam.md"));
        Assert.False(Directory.EnumerateFiles(v.Full("Projeler/İplik")).Any());
    }

    [Fact]
    public void Moving_a_note_rewrites_its_own_relative_links()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.Plan(before, "Projeler/OyunPort/Toplantı Notları.md", "Toplantı Notları.md");
        Assert.True(v.Writer().Apply(plan).Success);
        AssertLinksPreserved(before, v.Snapshot(), new Dictionary<string, string> { ["Projeler/OyunPort/Toplantı Notları.md"] = "Toplantı Notları.md" });
        string text = v.Read("Toplantı Notları.md");
        Assert.Contains("[Bağlam dosyası](Projeler/OyunPort/Bağlam.md)", text);
        Assert.Contains("[Boşluklu](Kavramlar/Bağlantılı%20Düşünme.md)", text);
        Assert.Contains("[site](https://example.com/sayfa.md)", text);
    }

    [Fact]
    public void Duplicate_name_after_rename_uses_path_form()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.Plan(before, "Kavramlar/Çay.md", "Arşiv/Eski Fikir.md".Replace("Eski Fikir", "Cay"));
        Assert.True(v.Writer().Apply(plan).Success);
        AssertLinksPreserved(before, v.Snapshot(), new Dictionary<string, string> { ["Kavramlar/Çay.md"] = "Arşiv/Cay.md" });
        string t = v.Read("Kavramlar/Türkçe Karakterler.md");
        Assert.Contains("[[Arşiv/Cay]]", t);  // "Cay" adı artık iki notta: yol biçimi
        Assert.Contains("[[Cay]] ayrı nottur", t); // diğer Cay'a giden bağlantıya dokunulmadı
    }

    [Fact]
    public void Alias_links_and_self_links()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.Plan(before, "Projeler/OyunPort/Bağlam.md", "Projeler/OyunPort/Genel.md");
        Assert.True(v.Writer().Apply(plan).Success);
        AssertLinksPreserved(before, v.Snapshot(), new Dictionary<string, string> { ["Projeler/OyunPort/Bağlam.md"] = "Projeler/OyunPort/Genel.md" });
        Assert.Contains("[[OyunPort Bağlam]], [[OP]]", v.Read("Kişiler/Emre.md")); // takma ad bağlantıları aynen

        var before2 = v.Snapshot();
        var plan2 = RenamePlanner.Plan(before2, "Kişiler/Ayşe.md", "Kişiler/Ayşe Hanım.md");
        Assert.Equal(3, plan2.LinkCount);
        Assert.True(v.Writer().Apply(plan2).Success);
        Assert.Equal("# Ayşe\n\n[[Ayşe Hanım]] kendine bağlantı. [[Ayşe Hanım]] da öyle. [[Kişiler/Ayşe Hanım]]\n", v.Read("Kişiler/Ayşe Hanım.md"));
    }

    [Fact]
    public void Case_only_rename_works()
    {
        using var v = new TempVault(copyFixture: true);
        var before = v.Snapshot();
        var plan = RenamePlanner.Plan(before, "Kavramlar/Cay.md", "Kavramlar/CAY.md");
        var r = v.Writer().Apply(plan);
        Assert.True(r.Success, r.Message);
        Assert.Contains("CAY.md", Directory.GetFiles(v.Full("Kavramlar")).Select(Path.GetFileName));
        Assert.Contains("[[CAY]] ayrı nottur", v.Read("Kavramlar/Türkçe Karakterler.md"));
    }

    [Fact]
    public void Invalid_plans_are_rejected()
    {
        var s = TestSupport.Fixture;
        Assert.Throws<ArgumentException>(() => RenamePlanner.Plan(s, "Yok.md", "Var.md"));
        Assert.Throws<ArgumentException>(() => RenamePlanner.Plan(s, "Ana Sayfa.md", "../dışarı.md"));
        Assert.Throws<ArgumentException>(() => RenamePlanner.Plan(s, "Ana Sayfa.md", ".obsidian/x.md"));
        Assert.Throws<InvalidOperationException>(() => RenamePlanner.Plan(s, "Ana Sayfa.md", "Kavramlar/Çay.md"));
        Assert.Throws<ArgumentException>(() => RenamePlanner.PlanFolder(s, "Projeler", "Projeler/Alt"));
        Assert.Throws<ArgumentException>(() => RenamePlanner.PlanFolder(s, "Yok", "Başka"));
    }

    [Fact]
    public void Apply_refuses_stale_plan_and_occupied_target()
    {
        using var v = new TempVault(copyFixture: true);
        var plan = RenamePlanner.Plan(v.Snapshot(), "Kavramlar/Zettelkasten.md", "Kavramlar/Z2.md");
        var original = v.Contents();

        v.Write("Ana Sayfa.md", v.Read("Ana Sayfa.md") + "\nyeni satır");
        var stale = v.Writer().Apply(plan);
        Assert.Equal(WriteError.Conflict, stale.Error);

        var plan2 = RenamePlanner.Plan(v.Snapshot(), "Kavramlar/Zettelkasten.md", "Kavramlar/Z2.md");
        v.Write("Kavramlar/Z2.md", "araya giren not");
        Assert.Equal(WriteError.AlreadyExists, v.Writer().Apply(plan2).Error);
        Assert.True(v.Exists("Kavramlar/Zettelkasten.md"));
        Assert.Equal(original["Arşiv/Eski Fikir.md"], v.Contents()["Arşiv/Eski Fikir.md"]);
    }

    [Fact]
    public void Undo_rename_refuses_after_later_edit()
    {
        using var v = new TempVault(copyFixture: true);
        var w = v.Writer();
        Assert.True(w.Apply(RenamePlanner.Plan(v.Snapshot(), "Kavramlar/Zettelkasten.md", "Kavramlar/Z2.md")).Success);
        v.Write("Arşiv/Eski Fikir.md", "sonradan düzenlendi");
        Assert.Equal(WriteError.Conflict, w.UndoLast().Error);
        Assert.True(v.Exists("Kavramlar/Z2.md"));
        Assert.Equal("sonradan düzenlendi", v.Read("Arşiv/Eski Fikir.md"));
    }

    [Fact]
    public void Plan_is_pure_and_deterministic()
    {
        var s = TestSupport.Fixture;
        var a = RenamePlanner.Plan(s, "Kavramlar/Zettelkasten.md", "X.md");
        var b = RenamePlanner.Plan(s, "kavramlar/zettelkasten", "X.md");
        Assert.Equal(a.Edits.Select(e => (e.Path, e.NewText)), b.Edits.Select(e => (e.Path, e.NewText)));
        Assert.Equal(TurkishText.FoldCase("Kavramlar/Zettelkasten.md"), TurkishText.FoldCase(b.Moves[0].From));
    }
}
