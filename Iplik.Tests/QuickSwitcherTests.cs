using Iplik.Core.Search;

namespace Iplik.Tests;

public class QuickSwitcherTests
{
    private static IReadOnlyList<NameHit> M(string q, IReadOnlyList<string>? recent = null)
        => QuickSwitcher.Match(TestSupport.Fixture, q, 20, recent);

    [Fact]
    public void Prefix_beats_substring_and_subsequence()
    {
        Assert.Equal("Kavramlar/Zettelkasten.md", M("zet")[0].Note.Path);
        Assert.Equal("Kavramlar/Zettelkasten.md", M("ZETTEL")[0].Note.Path);
        Assert.Equal("Kavramlar/Zettelkasten.md", M("zttl")[0].Note.Path); // alt dizi
    }

    [Fact]
    public void Turkish_insensitive_and_initials()
    {
        Assert.Equal("Kavramlar/Bağlantılı Düşünme.md", M("baglantili dus")[0].Note.Path);
        Assert.Equal("Kavramlar/Bağlantılı Düşünme.md", M("bd")[0].Note.Path);
        Assert.Equal("Kişiler/İsmail.md", M("ISM")[0].Note.Path);
        Assert.Equal("Kavramlar/Türkçe Karakterler.md", M("turkce")[0].Note.Path);
    }

    [Fact]
    public void Exact_alias_is_found_and_reported()
    {
        var hit = M("op")[0];
        Assert.Equal("Projeler/OyunPort/Bağlam.md", hit.Note.Path);
        Assert.Equal("OP", hit.MatchedAlias);
    }

    [Fact]
    public void Same_name_ties_break_by_shorter_path()
    {
        var hits = M("bağlam").Take(2).Select(h => h.Note.Path).ToList();
        Assert.Equal(new[] { "Projeler/İplik/Bağlam.md", "Projeler/OyunPort/Bağlam.md" }, hits);
    }

    [Fact]
    public void Path_queries_match_folders()
    {
        Assert.Equal("Projeler/OyunPort/Toplantı Notları.md", M("oyunport/topl")[0].Note.Path);
    }

    [Fact]
    public void Word_start_beats_inner_substring()
    {
        var s = TestSupport.Memory(("İçinde Notlar.md", ""), ("Notlar Listesi.md", ""), ("Bilgi Notları.md", ""));
        var hits = QuickSwitcher.Match(s, "not").Select(h => h.Note.Name).ToList();
        Assert.Equal("Notlar Listesi", hits[0]);
        Assert.Equal(3, hits.Count);
    }

    [Fact]
    public void Empty_query_returns_recent_then_newest()
    {
        var recent = new[] { "Kişiler/Ayşe.md", "olmayan.md", "Ana Sayfa.md" };
        var hits = M("", recent);
        Assert.Equal("Kişiler/Ayşe.md", hits[0].Note.Path);
        Assert.Equal("Ana Sayfa.md", hits[1].Note.Path);
        Assert.Equal(20, hits.Count);
    }

    [Fact]
    public void Recent_notes_get_a_small_boost()
    {
        var without = M("kar");
        var with = M("kar", new[] { "Kavramlar/Türkçe Karakterler.md" });
        Assert.Equal("Projeler/İplik/Kararlar.md", without[0].Note.Path);
        Assert.Contains(with, h => h.Note.Path == "Kavramlar/Türkçe Karakterler.md");
        Assert.True(with.First(h => h.Note.Path == "Kavramlar/Türkçe Karakterler.md").Score
                    > without.First(h => h.Note.Path == "Kavramlar/Türkçe Karakterler.md").Score);
    }

    [Fact]
    public void No_match_and_limits()
    {
        Assert.Empty(M("qqqqzzz"));
        Assert.Empty(QuickSwitcher.Match(TestSupport.Fixture, "a", 0));
        Assert.True(QuickSwitcher.Match(TestSupport.Fixture, "a", 5).Count <= 5);
    }

    [Fact]
    public void Link_text_uses_path_only_for_duplicate_names()
    {
        var s = TestSupport.Fixture;
        Assert.Equal("Zettelkasten", QuickSwitcher.LinkTextFor(s, s.TryGet("Kavramlar/Zettelkasten.md")!));
        Assert.Equal("Projeler/OyunPort/Bağlam", QuickSwitcher.LinkTextFor(s, s.TryGet("Projeler/OyunPort/Bağlam.md")!));
    }
}
