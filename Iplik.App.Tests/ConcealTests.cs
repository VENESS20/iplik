using Iplik.App.Editing;

namespace Iplik.App.Tests;

public class ConcealTests
{
    private static string Shown(string line) => Conceal.Render(line, Conceal.Line(line, inCode: false, inFrontmatter: false));

    [Theory]
    [InlineData("# Başlık", "Başlık")]
    [InlineData("### Üç #etiket", "Üç #etiket")]
    [InlineData("#etiket başlık değil", "#etiket başlık değil")]
    [InlineData("**kalın** ve __da kalın__", "kalın ve da kalın")]
    [InlineData("*italik* ve _italik_", "italik ve italik")]
    [InlineData("~~çizik~~ metin", "çizik metin")]
    [InlineData("çarpım 2 * 3 * 4 ve snake_case_ad", "çarpım 2 * 3 * 4 ve snake_case_ad")]
    [InlineData("`kod **değil**` sonra **kalın**", "kod **değil** sonra kalın")]
    [InlineData("``a ` b`` son", "a ` b son")]
    [InlineData("bak [[Zettelkasten]] ve [[Not|görünen]]", "bak Zettelkasten ve görünen")]
    [InlineData("[[Not#Bölüm]] ve ![[Gömülü]]", "Not#Bölüm ve Gömülü")]
    [InlineData("![[resim.png]] [[#Yerel]]", "resim.png #Yerel")]
    [InlineData("[site](https://example.com) ve [not](Diğer%20Not.md \"başlık\")", "site ve not")]
    [InlineData("**[[Bağ]] içinde** kalın", "Bağ içinde kalın")]
    [InlineData("> alıntı **vurgu**", "alıntı vurgu")]
    [InlineData("- madde", "• madde")]
    [InlineData("  * iç madde", "  • iç madde")]
    [InlineData("- [ ] yapılacak", "☐ yapılacak")]
    [InlineData("- [x] bitti", "☑ bitti")]
    [InlineData("1. numaralı kalır", "1. numaralı kalır")]
    [InlineData("---", "────")]
    [InlineData("* * *", "────")]
    [InlineData("düz metin", "düz metin")]
    [InlineData("", "")]
    public void Conceals_markdown_syntax(string line, string expected) => Assert.Equal(expected, Shown(line));

    [Fact]
    public void Code_and_frontmatter_lines_are_left_alone()
    {
        Assert.Empty(Conceal.Line("# kod içinde **değil**", inCode: true, inFrontmatter: false));
        Assert.Equal("csharp", Conceal.Render("```csharp", Conceal.Line("```csharp", inCode: true, inFrontmatter: false)));
        Assert.Equal(string.Empty, Conceal.Render("~~~~", Conceal.Line("~~~~", inCode: true, inFrontmatter: false)));
        Assert.Equal("```", Conceal.Render("```", Conceal.Line("```", inCode: false, inFrontmatter: false)));
        Assert.Empty(Conceal.Line("tags: [a]", inCode: false, inFrontmatter: true));
    }

    [Fact]
    public void Concealments_are_sorted_and_never_overlap()
    {
        string[] lines =
        {
            "## **[[A|b]]** `c` ~~d~~ *e* [f](g) ![[h]]",
            "- [ ] **[x](y)** [[z]]",
            "> - iç içe **x**",
            "***kalın italik***",
            "**açık kalmış kalın",
            "[[a]][[b]]**c**",
        };
        foreach (string line in lines)
        {
            var c = Conceal.Line(line, false, false);
            for (int i = 0; i < c.Count; i++)
            {
                Assert.InRange(c[i].Start, 0, line.Length);
                Assert.True(c[i].Start + c[i].Length <= line.Length, line);
                if (i > 0)
                {
                    Assert.True(c[i - 1].Start + c[i - 1].Length <= c[i].Start, $"çakışma: {line}");
                }
            }
        }

        Assert.Equal("**açık kalmış kalın", Shown("**açık kalmış kalın"));
        Assert.Equal("AB", Shown("[[A]][[B]]"));
    }
}
