using Iplik.Core.Index;
using Iplik.Core.Parsing;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Tests;

/// <summary>Örnek kasa (Iplik.Tests/Data/ornek-kasa) üzerinde uçtan uca dizin testleri.</summary>
public class FixtureVaultTests
{
    private static VaultSnapshot S => TestSupport.Fixture;

    [Fact]
    public void Indexes_exactly_the_42_notes_and_skips_ignored_folders()
    {
        Assert.Equal(42, S.Count);
        Assert.DoesNotContain(S.Notes, n => n.Path.StartsWith(".", StringComparison.Ordinal));
        Assert.DoesNotContain(S.Notes, n => n.Path.Contains("node_modules", StringComparison.Ordinal));
        Assert.DoesNotContain(S.Notes, n => n.Path.EndsWith(".txt", StringComparison.Ordinal));
        Assert.Equal(S.Notes.Select(n => n.Path).OrderBy(p => p, StringComparer.Ordinal), S.Notes.Select(n => n.Path));
    }

    [Theory]
    [ClassData(typeof(CultureTheoryData))]
    public void Resolved_links_match_the_hand_made_table_exactly(string culture)
    {
        TestSupport.InCulture(culture, () =>
        {
            var snapshot = TestSupport.BuildFixtureFresh();
            var expected = ReadExpected();
            var actual = snapshot.Notes
                .SelectMany(n => snapshot.OutgoingLinks(n.Path))
                .GroupBy(r => (Source: r.Source.Path, Target: r.Target?.Path ?? "?" + r.GhostKey))
                .ToDictionary(g => g.Key, g => g.Count());

            var missing = expected.Where(kv => !actual.TryGetValue(kv.Key, out int c) || c != kv.Value)
                .Select(kv => $"{kv.Key.Source} → {kv.Key.Target}: beklenen {kv.Value}, bulunan {(actual.TryGetValue(kv.Key, out int c2) ? c2 : 0)}");
            var extra = actual.Where(kv => !expected.ContainsKey(kv.Key))
                .Select(kv => $"{kv.Key.Source} → {kv.Key.Target}: beklenmeyen {kv.Value}");
            var problems = missing.Concat(extra).ToList();
            Assert.True(problems.Count is 0, string.Join(Environment.NewLine, problems));
        });
    }

    private static Dictionary<(string Source, string Target), int> ReadExpected()
    {
        var result = new Dictionary<(string, string), int>();
        foreach (string line in File.ReadAllLines(TestSupport.ExpectedLinksFile))
        {
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var parts = line.Split('\t');
            string target = parts[1].StartsWith('?') ? "?" + TurkishText.FoldCase(parts[1][1..]) : parts[1];
            result.Add((parts[0], target), int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
        }

        return result;
    }

    [Fact]
    public void Same_name_resolution_prefers_same_folder_then_shortest_path()
    {
        var fromKararlar = S.ResolveDetailed("Bağlam", "Projeler/İplik/Kararlar.md");
        Assert.Equal("Projeler/İplik/Bağlam.md", fromKararlar.Note!.Path);
        Assert.False(fromKararlar.Ambiguous);

        var fromToplanti = S.ResolveDetailed("Bağlam", "Projeler/OyunPort/Toplantı Notları.md");
        Assert.Equal("Projeler/OyunPort/Bağlam.md", fromToplanti.Note!.Path);
        Assert.False(fromToplanti.Ambiguous);

        var fromGunluk = S.ResolveDetailed("Bağlam", "Günlük/2026-12-02.md");
        Assert.Equal("Projeler/İplik/Bağlam.md", fromGunluk.Note!.Path);
        Assert.True(fromGunluk.Ambiguous);

        Assert.Equal("Ana Sayfa.md", S.Resolve("Ana Sayfa", "Özel/Şifreler.md")!.Path);
        Assert.Equal("Arşiv/Ana Sayfa.md", S.Resolve("Ana Sayfa", "Arşiv/Eski Fikir.md")!.Path);
    }

    [Fact]
    public void Path_alias_relative_and_rooted_resolution()
    {
        Assert.Equal("Projeler/OyunPort/Bağlam.md", S.Resolve("OyunPort Bağlam")!.Path);
        Assert.Equal("Projeler/OyunPort/Bağlam.md", S.Resolve("op")!.Path);
        Assert.Equal("Projeler/İplik/Bağlam.md", S.Resolve("İplik Bağlamı")!.Path);
        Assert.Equal("Kişiler/Emre.md", S.Resolve("Emre Y.")!.Path);
        Assert.Equal("Projeler/İplik/Bağlam.md", S.Resolve("../İplik/Bağlam", "Projeler/OyunPort/Bağlam.md")!.Path);
        Assert.Null(S.Resolve("../../../dışarı", "Projeler/OyunPort/Bağlam.md"));
        Assert.Equal("Kavramlar/Zettelkasten.md", S.Resolve("/Kavramlar/Zettelkasten.md", "Ana Sayfa.md", LinkSyntax.Markdown)!.Path);
        Assert.Equal("Projeler/İplik/Kararlar.md", S.Resolve("İplik/Kararlar")!.Path); // yol sonu eşleşmesi
        Assert.Equal("Kişiler/İsmail.md", S.Resolve("KİŞİLER/ISMAIL")!.Path);
        Assert.Null(S.Resolve("/İplik/Kararlar"));
        Assert.Null(S.Resolve(""));
        Assert.Equal("Kavramlar/Çay.md", S.TryGet("kavramlar/ÇAY")!.Path);
        Assert.Equal("Kavramlar/Cay.md", S.TryGet("Kavramlar/Cay.md")!.Path);
    }

    [Fact]
    public void Backlinks_exclude_self_and_are_sorted()
    {
        var back = S.Backlinks("Kavramlar/Zettelkasten.md");
        Assert.Equal(14, back.Count);
        Assert.Equal(9, back.Select(b => b.Source.Path).Distinct().Count());
        Assert.Equal(back.OrderBy(b => b.Source.Path, StringComparer.Ordinal).ThenBy(b => b.Link.Span.Start), back);
        Assert.Contains(back, b => b.Source.Path == "Kavramlar/BOM.md" && b.LineText == "[[Zettelkasten]]");

        Assert.Empty(S.Backlinks("Kişiler/Ayşe.md"));
        Assert.Empty(S.Backlinks("Arşiv/Ana Sayfa.md"));
    }

    [Fact]
    public void Ana_sayfa_backlink_count_is_exact()
    {
        // README (3) + 2026-11-01..14 (14) + Özel/Şifreler (1) = 18
        Assert.Equal(18, S.Backlinks("Ana Sayfa.md").Count);
    }

    [Fact]
    public void Ghosts_are_collected_case_insensitively()
    {
        var ghosts = S.Ghosts();
        Assert.Equal(6, ghosts.Count);
        var okuma = Assert.Single(ghosts, g => g.Target == "Okuma Listesi");
        Assert.Equal(new[] { "Ana Sayfa.md", "Kavramlar/Zettelkasten.md" }, okuma.SourcePaths);
        var turkce = Assert.Single(ghosts, g => g.Key == TurkishText.FoldCase("şçğüöı"));
        Assert.Equal("şçğüöı", turkce.Target);
        Assert.Equal(2, turkce.References.Count);
    }

    [Fact]
    public void Unlinked_mentions_respect_word_boundaries_links_and_case()
    {
        var mentions = S.UnlinkedMentions("Kişiler/Emre.md");
        Assert.Equal(
            new[] { "Günlük/2026-11-30.md", "Günlük/2026-12-01.md", "Projeler/OyunPort/Toplantı Notları.md" },
            mentions.Select(m => m.Source.Path));
        var lower = mentions[0];
        Assert.Equal("emre", lower.MatchedText);
        Assert.Equal("emre", lower.Source.Text.Substring(lower.Span.Start, lower.Span.Length));
        Assert.Equal(5, mentions[2].Line);
    }

    [Fact]
    public void Unlinked_mentions_ignore_code_and_frontmatter()
    {
        var s = TestSupport.Memory(
            ("Kahve.md", "# Kahve"),
            ("A.md", "---\nbaşlık: Kahve\n---\n`Kahve` ve Kahveci değil. [[Kahve]] var. Kahve, gerçek."),
            ("B.md", "```\nKahve\n```\nkahve"));
        var m = s.UnlinkedMentions("Kahve.md");
        Assert.Equal(new[] { ("A.md", "Kahve"), ("B.md", "kahve") }, m.Select(x => (x.Source.Path, x.MatchedText)));
    }

    [Fact]
    public void Tags_are_counted_per_note()
    {
        var tags = S.Tags().ToDictionary(t => TurkishText.FoldCase(t.Name), t => t.NoteCount);
        Assert.Equal(13, tags.Count);
        int Count(string tag) => tags[TurkishText.FoldCase(tag)];
        Assert.Equal(14, Count("günlük"));
        Assert.Equal(2, Count("proje"));
        Assert.Equal(1, Count("düşünce/bağlantı"));
        Assert.Equal(1, Count("toplantı"));
        Assert.Equal(1, Count("bom"));
        Assert.False(tags.ContainsKey("kodetiketi"));
        Assert.False(tags.ContainsKey("gizlietiket"));
        Assert.Equal("günlük", S.Tags()[0].Name);

        Assert.Equal(new[] { "Kavramlar/Bağlantılı Düşünme.md" }, S.NotesWithTag("#dusunce").Select(n => n.Path));
        Assert.Equal(2, S.NotesWithTag("PROJE").Count);
    }

    [Fact]
    public void Note_metadata_from_fixture()
    {
        var hidden = S.TryGet("Kavramlar/MCP Güvenliği.md")!;
        Assert.True(hidden.ClaudeHidden);
        Assert.False(S.TryGet("Özel/Şifreler.md")!.ClaudeHidden); // klasör kuralı 2. taşta (ayarlar)

        var todo = S.TryGet("Projeler/İplik/Yapılacaklar.md")!;
        Assert.Equal(5, todo.Parsed.Tasks.Count);
        Assert.Equal(2, todo.Parsed.Tasks.Count(t => t.Done));

        var empty = S.TryGet("Kavramlar/Boş.md")!;
        Assert.True(empty.IsParsed);
        Assert.Equal(string.Empty, empty.Text);

        var bom = S.TryGet("Kavramlar/BOM.md")!;
        Assert.Equal(new[] { "bom" }, bom.Parsed.Tags.Select(t => t.Name));

        var broken = S.TryGet("Kavramlar/Bozuk Ön Bilgi.md")!;
        Assert.False(broken.Parsed.Frontmatter.Exists);

        var z = S.TryGet("Kavramlar/Zettelkasten.md")!;
        Assert.Equal(new[] { "kavram", "yöntem" }, z.Parsed.Frontmatter.Tags);
        Assert.Equal(new[] { "Zettelkasten", "Kaynaklar" }, z.Parsed.Headings.Select(h => h.Text));
    }

    [Fact]
    public void Disk_source_skips_large_and_binary_files()
    {
        string dir = Path.Combine(Path.GetTempPath(), "iplik-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Büyük.md"), new string('a', 2000) + "[[X]]");
            File.WriteAllBytes(Path.Combine(dir, "İkili.md"), new byte[] { 0x5B, 0x5B, 0x00, 0x01 });
            File.WriteAllText(Path.Combine(dir, "Normal.MD"), "[[Büyük]]");
            File.WriteAllText(Path.Combine(dir, "değil.mdx"), "[[X]]");
            var s = VaultIndex.Build(new DiskVaultSource(dir, maxParseBytes: 1000));
            Assert.Equal(3, s.Count);
            Assert.False(s.TryGet("Büyük.md")!.IsParsed);
            Assert.False(s.TryGet("İkili.md")!.IsParsed);
            Assert.True(s.TryGet("Normal.MD")!.IsParsed);
            Assert.Equal("Büyük.md", s.Resolve("Büyük")!.Path); // büyük not adıyla yine bulunur
            Assert.Empty(s.Ghosts());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Disk_source_refuses_paths_outside_the_vault()
    {
        var src = new DiskVaultSource(TestSupport.FixtureVault);
        Assert.Null(src.ReadText("../beklenen-baglantilar.tsv"));
        Assert.Null(src.ReadText("../../Iplik.Tests.csproj"));
        Assert.NotNull(src.ReadText("Ana Sayfa.md"));
    }

    [Fact]
    public void Build_is_deterministic()
    {
        var a = TestSupport.BuildFixtureFresh();
        var b = TestSupport.BuildFixtureFresh();
        Assert.Equal(a.Notes.Select(n => n.Path), b.Notes.Select(n => n.Path));
        Assert.Equal(
            a.Notes.SelectMany(n => a.OutgoingLinks(n.Path)).Select(r => (r.Source.Path, r.Target?.Path, r.GhostKey, r.Ambiguous)),
            b.Notes.SelectMany(n => b.OutgoingLinks(n.Path)).Select(r => (r.Source.Path, r.Target?.Path, r.GhostKey, r.Ambiguous)));
    }

    [Fact]
    public void Build_honours_cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => VaultIndex.Build(new DiskVaultSource(TestSupport.FixtureVault), cts.Token));
    }
}
