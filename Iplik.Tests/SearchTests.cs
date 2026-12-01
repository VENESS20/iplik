using Iplik.Core.Search;

namespace Iplik.Tests;

public class SearchTests
{
    private static IReadOnlyList<string> Paths(string query, int limit = 100)
        => VaultSearch.Run(TestSupport.Fixture, query, limit).Select(h => h.Note.Path).ToList();

    [Fact]
    public void Query_parsing()
    {
        var q = SearchQuery.Parse("  Süt  \"Sıcak   İçilir\" -çay etiket:#Proje -tag:eski yol:Projeler\\İplik/ -path:Arşiv  - ");
        Assert.Equal(new[] { "sut" }, q.Terms);
        Assert.Equal(new[] { "sicak icilir" }, q.Phrases);
        Assert.Equal(new[] { "cay" }, q.ExcludedTerms);
        Assert.Equal(new[] { "proje" }, q.Tags);
        Assert.Equal(new[] { "eski" }, q.ExcludedTags);
        Assert.Equal(new[] { "projeler/iplik/" }, q.Paths);
        Assert.Equal(new[] { "arsiv" }, q.ExcludedPaths);
        Assert.True(SearchQuery.Parse("   ").IsEmpty);
        Assert.True(SearchQuery.Parse("-yalnızhariç").IsEmpty);
        Assert.Equal(new[] { "acik ifade" }, SearchQuery.Parse("\"açık ifade").Phrases);
    }

    [Theory]
    [ClassData(typeof(CultureTheoryData))]
    public void Turkish_insensitive_search(string culture)
    {
        TestSupport.InCulture(culture, () =>
        {
            Assert.Equal(new[] { "Kavramlar/Çay.md" }, Paths("SICAK icilir"));
            Assert.Contains("Kişiler/İsmail.md", Paths("ISMAIL"));
            Assert.Contains("Kişiler/İsmail.md", Paths("ismail"));
            Assert.Contains("Kişiler/Ayşe.md", Paths("ayse"));
        });
    }

    [Fact]
    public void Name_match_ranks_first()
    {
        var hits = VaultSearch.Run(TestSupport.Fixture, "zettelkasten");
        Assert.Equal("Kavramlar/Zettelkasten.md", hits[0].Note.Path);
        Assert.True(hits[0].NameMatched);
        Assert.Equal(10, hits.Count); // not + 9 bağlantı veren not
    }

    [Fact]
    public void All_terms_must_match()
    {
        Assert.Equal(new[] { "Kavramlar/Bağlantılı Düşünme.md" }, Paths("zettelkasten fikirler"));
        Assert.Empty(Paths("zettelkasten olmayankelime"));
    }

    [Fact]
    public void Phrase_and_exclusion()
    {
        Assert.Equal(new[] { "Kişiler/Ayşe.md" }, Paths("\"kendine bağlantı\""));
        Assert.Empty(Paths("\"bağlantı kendine\""));

        var emre = Paths("emre -yol:Günlük/");
        Assert.Equal(
            new[] { "Kişiler/Emre.md", "Projeler/OyunPort/Bağlam.md", "Projeler/OyunPort/Toplantı Notları.md", "Projeler/İplik/Bağlam.md" },
            emre.OrderBy(p => p, StringComparer.Ordinal));

        Assert.DoesNotContain("Kavramlar/Zettelkasten.md", Paths("zettelkasten -luhmann"));
    }

    [Fact]
    public void Tag_and_path_filters()
    {
        Assert.Equal(new[] { "Kavramlar/Zettelkasten.md" }, Paths("zettelkasten etiket:kavram"));
        Assert.Equal(14, Paths("yol:Günlük/ ana sayfa").Count);
        Assert.Equal(14, Paths("etiket:günlük").Count);
        Assert.Equal(14, Paths("tag:GUNLUK").Count);
        Assert.Equal(2, Paths("etiket:proje").Count);
        Assert.Single(Paths("etiket:proje -etiket:oyun"));
        Assert.Single(Paths("etiket:düşünce")); // alt etiketi de kapsar
        Assert.Equal(new[] { "Günlük/2026-12-01.md", "Günlük/2026-12-02.md" }, Paths("yol:günlük/2026-12 -yol:x").OrderBy(p => p, StringComparer.Ordinal));
    }

    [Fact]
    public void Code_and_frontmatter_text_is_searchable()
    {
        Assert.Equal(new[] { "Projeler/İplik/Kararlar.md" }, Paths("kodetiketi"));
        Assert.Contains("Kavramlar/MCP Güvenliği.md", Paths("kapali"));
    }

    [Fact]
    public void Matching_lines_are_reported()
    {
        var hit = Assert.Single(VaultSearch.Run(TestSupport.Fixture, "emre bugün"));
        Assert.Equal("Projeler/OyunPort/Toplantı Notları.md", hit.Note.Path);
        Assert.Contains(hit.Lines, l => l.Line == 5 && l.Text == "Emre bugün katıldı.");
        Assert.True(hit.Lines.Count <= VaultSearch.MaxLinesPerNote);

        var tagOnly = VaultSearch.Run(TestSupport.Fixture, "etiket:karar");
        Assert.Empty(Assert.Single(tagOnly).Lines);
    }

    [Fact]
    public void Long_lines_are_excerpted_around_match()
    {
        string line = new string('a', 500) + " hedefkelime " + new string('b', 500);
        var s = TestSupport.Memory(("Uzun.md", line));
        var hit = Assert.Single(VaultSearch.Run(s, "hedefkelime"));
        string text = Assert.Single(hit.Lines).Text;
        Assert.Contains("hedefkelime", text);
        Assert.True(text.Length <= 202);
    }

    [Fact]
    public void Ordering_is_deterministic_for_equal_scores()
    {
        var s = TestSupport.Memory(("b.md", "ortak"), ("a.md", "ortak"), ("c.md", "ortak"));
        Assert.Equal(new[] { "a.md", "b.md", "c.md" }, VaultSearch.Run(s, "ortak").Select(h => h.Note.Path));
    }

    [Fact]
    public void Limit_and_cancellation()
    {
        Assert.Equal(3, Paths("ana", 3).Count);
        Assert.Empty(VaultSearch.Run(TestSupport.Fixture, "ana", 0));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => VaultSearch.Run(TestSupport.Fixture, "a", 10, cts.Token));
    }
}
