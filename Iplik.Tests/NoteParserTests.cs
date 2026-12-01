using Iplik.Core.Parsing;

namespace Iplik.Tests;

public class NoteParserTests
{
    private static ParsedNote P(string text, string path = "Klasör/Not.md") => NoteParser.Parse(path, text);

    [Fact]
    public void Path_and_name_are_normalized()
    {
        var n = P("", @".\Klasör\Alt\Benim Notum.md");
        Assert.Equal("Klasör/Alt/Benim Notum.md", n.Path);
        Assert.Equal("Benim Notum", n.Name);
    }

    [Fact]
    public void Wiki_link_forms()
    {
        var n = P("[[A]] [[B|görünen]] [[C#Başlık]] [[D#Başlık|takma]] ![[E]] [[klasör/F.md]] [[G#^blok]]");
        Assert.Collection(n.Links,
            l => { Assert.Equal("A", l.Target); Assert.Null(l.Heading); Assert.Null(l.Alias); Assert.False(l.IsEmbed); },
            l => { Assert.Equal("B", l.Target); Assert.Equal("görünen", l.Alias); },
            l => { Assert.Equal("C", l.Target); Assert.Equal("Başlık", l.Heading); },
            l => { Assert.Equal("D", l.Target); Assert.Equal("Başlık", l.Heading); Assert.Equal("takma", l.Alias); },
            l => { Assert.Equal("E", l.Target); Assert.True(l.IsEmbed); },
            l => Assert.Equal("klasör/F", l.Target),
            l => { Assert.Equal("G", l.Target); Assert.Equal("^blok", l.Heading); });
        Assert.All(n.Links, l => Assert.Equal(LinkSyntax.Wiki, l.Syntax));
    }

    [Fact]
    public void Link_span_covers_whole_link_including_embed_mark()
    {
        string text = "x ![[Hedef|y]] z";
        var link = Assert.Single(P(text).Links);
        Assert.Equal("![[Hedef|y]]", text.Substring(link.Span.Start, link.Span.Length));
    }

    [Fact]
    public void Self_heading_links_and_attachments_are_not_note_links()
    {
        var n = P("[[#Başlık]] ![[resim.png]] [[belge.pdf|PDF]] [[v1.2 planı]]");
        var link = Assert.Single(n.Links);
        Assert.Equal("v1.2 planı", link.Target);
        Assert.Equal(new[] { "resim.png", "belge.pdf" }, n.Attachments);
    }

    [Fact]
    public void Markdown_links_only_count_internal_md_targets()
    {
        var n = P("[a](Not.md) [b](alt/Diğer%20Not.md#Bölüm \"başlık\") [c](https://x.com/a.md) [d](mailto:a@b.c) ![e](Gömülü.md) [f](resim.png) [g](<Açılı Not.md>)");
        Assert.Collection(n.Links,
            l => { Assert.Equal("Not", l.Target); Assert.Equal("a", l.Alias); Assert.Equal(LinkSyntax.Markdown, l.Syntax); },
            l => { Assert.Equal("alt/Diğer Not", l.Target); Assert.Equal("Bölüm", l.Heading); },
            l => { Assert.Equal("Gömülü", l.Target); Assert.True(l.IsEmbed); },
            l => Assert.Equal("Açılı Not", l.Target));
        Assert.Equal(new[] { "resim.png" }, n.Attachments);
    }

    [Fact]
    public void Links_and_tags_inside_code_are_ignored()
    {
        string text = string.Join('\n',
            "Önce [[Gerçek1]] #gercek1",
            "```",
            "[[Kod1]] #kod1",
            "```",
            "~~~~",
            "~~~",
            "[[Kod2]]",
            "~~~~",
            "Satır içi `[[Kod3]] #kod3` ve ``a ` [[Kod4]]`` sonra [[Gerçek2]]",
            "Kapanmayan ` [[Gerçek3]]");
        var n = P(text);
        Assert.Equal(new[] { "Gerçek1", "Gerçek2", "Gerçek3" }, n.Links.Select(l => l.Target));
        Assert.Equal(new[] { "gercek1" }, n.Tags.Select(t => t.Name));
    }

    [Fact]
    public void Unclosed_fence_masks_until_end()
    {
        var n = P("[[A]]\n```\n[[B]]\n#etiket");
        Assert.Equal("A", Assert.Single(n.Links).Target);
        Assert.Empty(n.Tags);
    }

    [Fact]
    public void Fence_with_backtick_in_info_string_is_not_a_fence()
    {
        var n = P("``` a`b\n[[A]]");
        Assert.Equal("A", Assert.Single(n.Links).Target);
    }

    [Fact]
    public void Indented_text_is_not_code()
    {
        var n = P("- liste\n    [[Girintili]] #girinti");
        Assert.Equal("Girintili", Assert.Single(n.Links).Target);
        Assert.Equal("girinti", Assert.Single(n.Tags).Name);
    }

    [Theory]
    [InlineData("#etiket", "etiket")]
    [InlineData("metin #iç/içe son", "iç/içe")]
    [InlineData("(#parantez)", "parantez")]
    [InlineData("#a-b_c", "a-b_c")]
    [InlineData("#yıl2026", "yıl2026")]
    [InlineData("#sonu/", "sonu")]
    public void Tags_are_recognized(string text, string expected)
        => Assert.Equal(expected, Assert.Single(P(text).Tags).Name);

    [Theory]
    [InlineData("# Başlık")]
    [InlineData("## Alt başlık")]
    [InlineData("#2026")]
    [InlineData("kelime#değil")]
    [InlineData("http://site.com/#bolum")]
    [InlineData("yalnız #")]
    [InlineData("[[Not#Başlık]]")]
    [InlineData("[[#Başlık]]")]
    [InlineData("#-_/")]
    public void Non_tags_are_not_recognized(string text) => Assert.Empty(P(text).Tags);

    [Fact]
    public void Headings_are_parsed_outside_code()
    {
        var n = P("# Bir\ntext\n## İki ##\n   ### Üç\n    #### Dört değil\n####### Yedi değil\n```\n# Kod\n```\n#Boşluksuz\n# \n###### Altı");
        Assert.Equal(new[] { (1, "Bir"), (2, "İki"), (3, "Üç"), (6, "Altı") }, n.Headings.Select(h => (h.Level, h.Text)));
        Assert.Equal(new[] { 0, 2, 3, 11 }, n.Headings.Select(h => h.Line));
    }

    [Fact]
    public void Tasks_are_parsed()
    {
        var n = P("- [ ] bir\n- [x] iki [[Bağ]]\n* [X] üç\n+ [ ] dört\n1. [ ] beş\n2) [x] altı\n  - [ ] girintili\n[ ] madde işaretsiz\n- [ ]\n- [-] değil");
        Assert.Equal(
            new[] { (0, false, "bir"), (1, true, "iki [[Bağ]]"), (2, true, "üç"), (3, false, "dört"), (4, false, "beş"), (5, true, "altı"), (6, false, "girintili"), (8, false, "") },
            n.Tasks.Select(t => (t.Line, t.Done, t.Text)));
    }

    [Fact]
    public void Frontmatter_tags_aliases_and_claude_flag()
    {
        string text = "---\ntags: [bir, \"#iki\", 'üç']\naliases:\n  - Takma Bir\n  - \"Takma İki\"\nclaude: Kapalı\nbilinmeyen: değer\n---\n# Başlık\n[[A]]";
        var n = P(text);
        Assert.True(n.Frontmatter.Exists);
        Assert.Equal(new[] { "bir", "iki", "üç" }, n.Frontmatter.Tags);
        Assert.Equal(new[] { "Takma Bir", "Takma İki" }, n.Frontmatter.Aliases);
        Assert.True(n.Frontmatter.ClaudeHidden);
        Assert.Contains("bilinmeyen: değer", n.Frontmatter.Raw);
        Assert.Equal("Başlık", Assert.Single(n.Headings).Text);
        Assert.Equal(new[] { "bir", "iki", "üç" }, n.Tags.Select(t => t.Name));
        Assert.All(n.Tags, t => Assert.True(t.FromFrontmatter));
        Assert.Equal(text.IndexOf("# Başlık", StringComparison.Ordinal), n.Frontmatter.Span.End);
    }

    [Fact]
    public void Frontmatter_turkish_keys_and_scalar_forms()
    {
        var n = P("---\netiketler: proje, iplik ara\ntakma: Emre Y.\n---\n");
        Assert.Equal(new[] { "proje", "iplik", "ara" }, n.Frontmatter.Tags);
        Assert.Equal(new[] { "Emre Y." }, n.Frontmatter.Aliases);
        Assert.False(n.Frontmatter.ClaudeHidden);
    }

    [Fact]
    public void Links_and_tags_inside_frontmatter_are_ignored()
    {
        var n = P("---\nbaşlık: \"[[Gizli]]\"\nnot: #yok\n---\n[[Açık]]");
        Assert.Equal("Açık", Assert.Single(n.Links).Target);
        Assert.Empty(n.Tags);
    }

    [Fact]
    public void Unclosed_frontmatter_is_treated_as_body()
    {
        var n = P("---\ntags: [kırık\n[[A]]");
        Assert.False(n.Frontmatter.Exists);
        Assert.Empty(n.Frontmatter.Tags);
        Assert.Equal("A", Assert.Single(n.Links).Target);
    }

    [Fact]
    public void Frontmatter_must_start_on_first_line()
    {
        var n = P("\n---\ntags: x\n---\n");
        Assert.False(n.Frontmatter.Exists);
    }

    [Fact]
    public void Bom_and_crlf_keep_offsets_in_original_text()
    {
        string text = "﻿---\r\ntags: a\r\n---\r\n# Başlık\r\n[[Hedef]] #b\r\n";
        var n = P(text);
        Assert.True(n.Frontmatter.Exists);
        Assert.Equal(new[] { "a", "b" }, n.Tags.Select(t => t.Name));
        var link = Assert.Single(n.Links);
        Assert.Equal("[[Hedef]]", text.Substring(link.Span.Start, link.Span.Length));
        Assert.Equal(4, link.Line);
        Assert.Equal("[[Hedef]] #b", n.GetLine(text, 4));
        Assert.Equal("Başlık", Assert.Single(n.Headings).Text);
    }

    [Fact]
    public void Excluded_spans_cover_code_links_and_frontmatter()
    {
        string text = "---\na: b\n---\nmetin `kod` [[Bağ]] [md](x.md) son";
        var n = P(text);
        Assert.True(n.IsExcluded(new TextSpan(text.IndexOf("kod", StringComparison.Ordinal), 3)));
        Assert.True(n.IsExcluded(new TextSpan(text.IndexOf("Bağ", StringComparison.Ordinal), 3)));
        Assert.True(n.IsExcluded(new TextSpan(text.IndexOf("md]", StringComparison.Ordinal), 2)));
        Assert.True(n.IsExcluded(new TextSpan(4, 1)));
        Assert.False(n.IsExcluded(new TextSpan(text.IndexOf("son", StringComparison.Ordinal), 3)));
    }

    [Fact]
    public void Line_lookup()
    {
        string text = "a\nbb\n\nccc";
        var n = P(text);
        Assert.Equal(4, n.LineCount);
        Assert.Equal(0, n.LineOf(0));
        Assert.Equal(1, n.LineOf(2));
        Assert.Equal(3, n.LineOf(text.Length - 1));
        Assert.Equal("", n.GetLine(text, 2));
        Assert.Equal("", n.GetLine(text, 99));
    }

    [Fact]
    public void Empty_and_pathological_inputs_do_not_throw()
    {
        Assert.Empty(P("").Links);
        Assert.Empty(P("[[]] [[ ]] [[|x]] [[a").Links);
        var big = P(string.Concat(Enumerable.Repeat("[[Not]] #etiket `kod` ", 20000)));
        Assert.Equal(20000, big.Links.Count);
        Assert.Equal(20000, big.Tags.Count);
    }

    [Theory]
    [ClassData(typeof(CultureTheoryData))]
    public void Parsing_is_culture_independent(string culture)
    {
        TestSupport.InCulture(culture, () =>
        {
            var n = P("---\nTAGS: [İzmir]\nClaude: KAPALI\n---\n#Iğdır [[İSTANBUL]]");
            Assert.Equal(new[] { "İzmir", "Iğdır" }, n.Tags.Select(t => t.Name));
            Assert.True(n.Frontmatter.ClaudeHidden);
            Assert.Equal("İSTANBUL", Assert.Single(n.Links).Target);
        });
    }
}
