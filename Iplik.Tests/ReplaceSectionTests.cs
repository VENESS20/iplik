using System.Text;
using Iplik.Core.Writing;

namespace Iplik.Tests;

public class ReplaceSectionTests
{
    private static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };

    [Fact]
    public void Replaces_only_the_section_body_and_keeps_the_heading()
    {
        using var v = new TempVault();
        v.Write("A.md", "# Başlık\n\nGiriş.\n\n## Kararlar\n- eski 1\n- eski 2\n\n### Alt\nalt metin\n\n## Sonra\nkalır\n");
        var w = v.Writer();

        var r = w.ReplaceSection("A.md", "## kararlar", "- yeni\r\n");
        Assert.True(r.Success);
        Assert.Equal("# Başlık\n\nGiriş.\n\n## Kararlar\n- yeni\n\n## Sonra\nkalır\n", v.Read("A.md"));
        Assert.Equal(JournalKind.Save, w.Journal()[0].Kind);
    }

    [Fact]
    public void Last_section_empty_body_and_heading_without_newline()
    {
        using var v = new TempVault();
        v.Write("A.md", "# A\nmetin\n## Son\neski");
        var w = v.Writer();

        Assert.True(w.ReplaceSection("A.md", "Son", "yeni").Success);
        Assert.Equal("# A\nmetin\n## Son\nyeni\n", v.Read("A.md"));

        Assert.True(w.ReplaceSection("A.md", "A", string.Empty).Success);
        Assert.Equal("# A\n", v.Read("A.md")); // # A bölümü ## Son'u da kapsar

        v.Write("B.md", "# Tek");
        Assert.True(w.ReplaceSection("B.md", "Tek", "gövde").Success);
        Assert.Equal("# Tek\ngövde\n", v.Read("B.md"));
    }

    [Fact]
    public void Preserves_bom_and_crlf_and_can_be_undone()
    {
        using var v = new TempVault();
        byte[] original = Bom.Concat(Encoding.UTF8.GetBytes("## A\r\neski\r\n\r\n## B\r\nb\r\n")).ToArray();
        v.WriteBytes("A.md", original);
        var w = v.Writer();

        Assert.True(w.ReplaceSection("A.md", "A", "çay").Success);
        Assert.Equal(Bom.Concat(Encoding.UTF8.GetBytes("## A\r\nçay\r\n\r\n## B\r\nb\r\n")).ToArray(), v.Bytes("A.md"));

        Assert.True(w.UndoLast().Success);
        Assert.Equal(original, v.Bytes("A.md"));
    }

    [Fact]
    public void Missing_ambiguous_or_coded_headings_change_nothing()
    {
        using var v = new TempVault();
        string text = "# A\n## Not\n1\n## Not\n2\n```\n## Kod\n```\n";
        v.Write("A.md", text);
        var w = v.Writer();

        Assert.Equal(WriteError.HeadingNotFound, w.ReplaceSection("A.md", "Yok", "x").Error);
        Assert.Equal(WriteError.HeadingNotFound, w.ReplaceSection("A.md", "Kod", "x").Error);
        Assert.Equal(WriteError.HeadingNotFound, w.ReplaceSection("A.md", "  ", "x").Error);
        Assert.Equal(WriteError.AmbiguousHeading, w.ReplaceSection("A.md", "not", "x").Error);
        Assert.Equal(WriteError.NotFound, w.ReplaceSection("Yok.md", "A", "x").Error);
        Assert.Equal(WriteError.InvalidPath, w.ReplaceSection("../A.md", "A", "x").Error);
        Assert.Equal(text, v.Read("A.md"));
        Assert.Empty(w.Journal());
    }

    [Fact]
    public void Same_content_writes_nothing()
    {
        using var v = new TempVault();
        v.Write("A.md", "# A\nmetin\n");
        var w = v.Writer();
        Assert.True(w.ReplaceSection("A.md", "A", "metin").Success);
        Assert.Empty(w.Journal());
    }
}
