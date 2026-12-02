using Iplik.App.Editing;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.Core.Index;
using Iplik.Core.Vault;

namespace Iplik.App.Tests;

public class EditorHelperTests
{
    private static IReadOnlyList<(TokenKind Kind, string Text)> Tokens(string line, bool code = false, bool fm = false, Func<string, bool>? isLink = null)
        => EditorText.Classify(line, code, fm, isLink).Select(t => (t.Kind, line.Substring(t.Start, t.Length))).ToList();

    [Fact]
    public void Classify_marks_headings_links_tags_code_and_tasks()
    {
        Assert.Equal(new[] { (TokenKind.Heading, "## Başlık #etiket") , (TokenKind.Tag, "#etiket") }, Tokens("## Başlık #etiket"));
        Assert.Equal(2, EditorText.Classify("## Başlık", false, false).Single().Level);

        var t = Tokens("- [ ] git [[Var]] ve [[Yok|y]] `[[kod]]` **kalın** [md](a.md)", isLink: target => target == "Var");
        Assert.Equal(
            new[]
            {
                (TokenKind.TaskBox, "[ ]"), (TokenKind.WikiLink, "[[Var]]"), (TokenKind.GhostLink, "[[Yok|y]]"),
                (TokenKind.InlineCode, "`[[kod]]`"), (TokenKind.Bold, "**kalın**"), (TokenKind.MarkdownLink, "[md](a.md)"),
            },
            t);

        Assert.Equal(new[] { (TokenKind.CodeBlock, "[[içeride]] #yok") }, Tokens("[[içeride]] #yok", code: true));
        Assert.Equal(new[] { (TokenKind.Frontmatter, "tags: [a]") }, Tokens("tags: [a]", fm: true));
        Assert.Empty(Tokens("düz metin"));
    }

    [Fact]
    public void External_markdown_links_are_colored_but_not_inside_code()
    {
        Assert.Equal(new[] { (TokenKind.MarkdownLink, "[site](https://example.com)") }, Tokens("bak: [site](https://example.com)"));
        Assert.DoesNotContain(Tokens("`[site](https://x.y)`"), t => t.Kind == TokenKind.MarkdownLink);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("bir", 1)]
    [InlineData("  iki  kelime\n\tüç ", 3)]
    [InlineData("**kalın** ve [[bağ]]", 3)]
    public void Words_are_counted_by_whitespace(string text, int expected)
        => Assert.Equal(expected, EditorText.CountWords(text));

    [Fact]
    public void Line_context_finds_fences_and_frontmatter()
    {
        var ctx = LineContext.Compute(new[] { "---", "a: b", "---", "metin", "```", "kod", "```", "son", "~~~~", "açık" });
        Assert.Equal(new[] { true, true, true, false, false, false, false, false, false, false }, ctx.Frontmatter);
        Assert.Equal(new[] { false, false, false, false, true, true, true, false, true, true }, ctx.Code);
    }

    [Theory]
    [InlineData("ara [[Zet", 9, true, "Zet", 6)]
    [InlineData("ara [[", 6, true, "", 6)]
    [InlineData("[[Çay şeker", 11, true, "Çay şeker", 2)]
    [InlineData("[[Tamam]] sonra", 15, false, "", 0)]
    [InlineData("[[Not|takma", 11, false, "", 0)]
    [InlineData("[[Not#Başlık", 12, false, "", 0)]
    [InlineData("tek [", 5, false, "", 0)]
    [InlineData("", 0, false, "", 0)]
    public void Link_query(string line, int caret, bool ok, string query, int start)
    {
        Assert.Equal(ok, EditorText.TryGetLinkQuery(line, caret, out int s, out string q));
        if (ok)
        {
            Assert.Equal(query, q);
            Assert.Equal(start, s);
        }
    }

    [Theory]
    [InlineData("metin #pro", 10, true, "pro")]
    [InlineData("#", 1, true, "")]
    [InlineData("(#iç/içe", 8, true, "iç/içe")]
    [InlineData("kelime#değil", 12, false, "")]
    [InlineData("# Başlık", 8, false, "")]
    [InlineData("boşluk ", 7, false, "")]
    public void Tag_query(string line, int caret, bool ok, string query)
    {
        Assert.Equal(ok, EditorText.TryGetTagQuery(line, caret, out _, out string q));
        if (ok)
        {
            Assert.Equal(query, q);
        }
    }

    [Fact]
    public void Link_at_column_and_task_toggle()
    {
        string line = "bak [[Hedef#Bölüm|metin]] ve [x](Diğer%20Not.md)";
        Assert.Equal("Hedef", EditorText.LinkAt(line, 6)!.Target);
        Assert.Equal("Bölüm", EditorText.LinkAt(line, 6)!.Heading);
        Assert.Equal("Diğer Not", EditorText.LinkAt(line, 32)!.Target);
        Assert.Null(EditorText.LinkAt(line, 1));

        Assert.Equal("- [x] iş", EditorText.ToggleTask("- [ ] iş"));
        Assert.Equal("  1. [ ] iş", EditorText.ToggleTask("  1. [X] iş"));
        Assert.Null(EditorText.ToggleTask("[ ] madde işaretsiz"));
    }

    [Fact]
    public void New_note_names_are_unique_case_insensitively()
    {
        var existing = new[] { "Adsız.md", "Klasör/adsız.md", "Klasör/ADSIZ 2.md" };
        Assert.Equal("Adsız 2.md", EditorText.NewNoteFileName(existing, string.Empty));
        Assert.Equal("Klasör/Adsız 3.md", EditorText.NewNoteFileName(existing, "Klasör"));
        Assert.Equal("Boş/Adsız.md", EditorText.NewNoteFileName(existing, "Boş/"));
    }

    [Fact]
    public void Line_diff()
    {
        var d = LineDiff.Compute("a\nb\nc\nd", "a\nB\nc\nd\ne");
        Assert.Equal(
            new[] { (DiffKind.Same, "a"), (DiffKind.Removed, "b"), (DiffKind.Added, "B"), (DiffKind.Same, "c"), (DiffKind.Same, "d"), (DiffKind.Added, "e") },
            d.Select(x => (x.Kind, x.Text)));
        Assert.Empty(LineDiff.Compute(string.Empty, string.Empty));
        Assert.All(LineDiff.Compute("x\r\ny", "x\ny"), l => Assert.Equal(DiffKind.Same, l.Kind));
    }

    [Fact]
    public void Tree_orders_folders_first_and_keeps_expansion()
    {
        var paths = new[] { "Zeytin.md", "Çay.md", "B/İç/x.md", "a.md", "B/y.md", "Ç Klasör/z.md" };
        var roots = TreeNode.Build(paths, new HashSet<string> { "B" });
        Assert.Equal(new[] { "B", "Ç Klasör", "a", "Çay", "Zeytin" }, roots.Select(r => r.Name));
        Assert.True(roots[0].IsExpanded);
        Assert.False(roots[1].IsExpanded);
        Assert.Equal(new[] { "İç", "y" }, roots[0].Children.Select(c => c.Name));
        Assert.Equal("B/İç/x.md", roots[0].Children[0].Children[0].Path);
        Assert.Equal(new[] { "B" }, TreeNode.ExpandedPaths(roots));
    }

    [Fact]
    public void Change_collector_maps_watcher_events()
    {
        var snap = VaultIndex.Build(new MemoryVaultSource().Add("K/a.md", "x").Add("b.md", "y"));
        var changes = ChangeCollector.ToVaultChanges(new[]
        {
            new RawChange(RawChangeKind.Changed, "b.md"),
            new RawChange(RawChangeKind.Created, "yeni.md"),
            new RawChange(RawChangeKind.Created, ".obsidian/x.md"),
            new RawChange(RawChangeKind.Changed, "resim.png"),
            new RawChange(RawChangeKind.Renamed, "b.md", ".b.md.abcd.tmp"), // atomik kayıt
            new RawChange(RawChangeKind.Renamed, "c.md", "b.md"),
            new RawChange(RawChangeKind.Deleted, "K/a.md"),
        }, snap)!;
        Assert.Equal(
            new[]
            {
                new VaultChange(VaultChangeKind.Changed, "b.md"), new VaultChange(VaultChangeKind.Created, "yeni.md"),
                new VaultChange(VaultChangeKind.Created, "b.md"), new VaultChange(VaultChangeKind.Renamed, "c.md", "b.md"),
                new VaultChange(VaultChangeKind.Deleted, "K/a.md"),
            },
            changes);

        Assert.Null(ChangeCollector.ToVaultChanges(new[] { new RawChange(RawChangeKind.Overflow, string.Empty) }, snap));
        Assert.Null(ChangeCollector.ToVaultChanges(new[] { new RawChange(RawChangeKind.Renamed, "L", "K") }, snap));
        Assert.Null(ChangeCollector.ToVaultChanges(new[] { new RawChange(RawChangeKind.Deleted, "K") }, snap));
        Assert.Null(ChangeCollector.ToVaultChanges(new[] { new RawChange(RawChangeKind.Created, "Yeni Klasör", null, IsDirectory: true) }, snap));
        Assert.Empty(ChangeCollector.ToVaultChanges(new[] { new RawChange(RawChangeKind.Deleted, "boş klasör") }, snap)!);
    }

    [Fact]
    public void Read_view_prepares_wiki_links_but_not_code()
    {
        string prepared = ReadViewRenderer.PrepareWikiLinks("[[Çay|içecek]] ve [[Not#Bölüm]] `[[kod]]`\n- [ ] [[Görev]]");
        Assert.Equal("[içecek](iplik:%C3%87ay) ve [Not › Bölüm](iplik:Not%23B%C3%B6l%C3%BCm) `[[kod]]`\n- [ ] [Görev](iplik:G%C3%B6rev)", prepared);
    }

    [Fact]
    public void Read_view_renders_and_maps_task_lines()
    {
        var toggled = new List<int>();
        int blocks = Sta.Run(() =>
        {
            var doc = ReadViewRenderer.Render("---\ntags: x\n---\n# Başlık\n\nParagraf **kalın** [[Bağ]]\n\n- [ ] bir\n- [x] iki\n\n```\nkod\n```\n> alıntı", 14, _ => { }, toggled.Add);
            return doc.Blocks.Count;
        });
        Assert.Equal(5, blocks); // başlık, paragraf, liste, kod, alıntı (ön bilgi atlanır)
    }
}
