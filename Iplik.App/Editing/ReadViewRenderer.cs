using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Iplik.Core.Parsing;
using Markdig;
using Markdig.Extensions.TaskLists;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;

namespace Iplik.App.Editing;

/// <summary>
/// Okuma görünümü (<c>Ctrl+E</c>): Markdig ile ayrıştırıp salt okunur <see cref="FlowDocument"/> üretir.
/// Wiki bağlantıları önce <c>[metin](iplik:hedef)</c> biçimine çevrilir (kod içindekiler hariç); satır sayısı değişmez,
/// böylece görev kutuları kaynak satıra eşlenir.
/// </summary>
public static class ReadViewRenderer
{
    public const string Scheme = "iplik:";

    [ThreadStatic]
    private static Brush? _heading;

    [ThreadStatic]
    private static Brush? _codeBack;

    [ThreadStatic]
    private static Brush? _rule;

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter()
        .UseTaskLists()
        .UseEmphasisExtras()
        .Build();

    /// <summary>Wiki bağlantılarını Markdown bağlantısına çevirir (yalnız kod dışındakiler).</summary>
    public static string PrepareWikiLinks(string text)
    {
        var parsed = NoteParser.Parse("okuma.md", text);
        var sb = new StringBuilder(text);
        foreach (var link in parsed.Links.Where(l => l.Syntax == LinkSyntax.Wiki).OrderByDescending(l => l.Span.Start))
        {
            string label = Escape(link.Alias ?? (link.Heading is null ? link.Target : $"{link.Target} › {link.Heading}"));
            string target = Uri.EscapeDataString(link.Target) + (link.Heading is null ? string.Empty : "%23" + Uri.EscapeDataString(link.Heading));
            sb.Remove(link.Span.Start, link.Span.Length).Insert(link.Span.Start, $"[{label}]({Scheme}{target})");
        }

        return sb.ToString();
    }

    public static FlowDocument Render(string text, double fontSize, Action<string> openLink, Action<int> toggleTask, Iplik.App.Services.Palette? palette = null)
    {
        var p = palette ?? Iplik.App.Services.Palette.Light;
        _heading = new SolidColorBrush(p.Heading);
        _codeBack = new SolidColorBrush(p.CodeBack);
        _rule = new SolidColorBrush(p.Ghost);
        var doc = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = fontSize,
            Foreground = new SolidColorBrush(p.Yazi),
            PagePadding = new Thickness(24, 16, 24, 32),
            TextAlignment = TextAlignment.Left,
        };
        var md = Markdown.Parse(PrepareWikiLinks(text), Pipeline);
        foreach (var block in md)
        {
            var b = RenderBlock(block, fontSize, openLink, toggleTask);
            if (b is not null)
            {
                doc.Blocks.Add(b);
            }
        }

        return doc;
    }

    private static System.Windows.Documents.Block? RenderBlock(MdBlock block, double fontSize, Action<string> openLink, Action<int> toggleTask)
    {
        switch (block)
        {
            case YamlFrontMatterBlock:
                return null;

            case HeadingBlock h:
            {
                var p = new Paragraph { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };
                p.FontSize = fontSize * h.Level switch { 1 => 1.6, 2 => 1.35, 3 => 1.15, _ => 1.0 };
                p.Foreground = _heading;
                AddInlines(p.Inlines, h.Inline, openLink, toggleTask, h.Line);
                return p;
            }

            case ParagraphBlock pb:
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
                AddInlines(p.Inlines, pb.Inline, openLink, toggleTask, pb.Line);
                return p;
            }

            case ListBlock list:
            {
                var l = new List { MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(20, 0, 0, 0) };
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    var li = new ListItem();
                    foreach (var child in item)
                    {
                        var rb = RenderBlock(child, fontSize, openLink, toggleTask);
                        if (rb is not null)
                        {
                            if (rb is Paragraph para)
                            {
                                para.Margin = new Thickness(0, 0, 0, 2);
                            }

                            li.Blocks.Add(rb);
                        }
                    }

                    if (item.Count > 0 && item[0] is ParagraphBlock first && first.Inline?.FirstChild is TaskList)
                    {
                        l.MarkerStyle = TextMarkerStyle.None;
                    }

                    l.ListItems.Add(li);
                }

                return l;
            }

            case QuoteBlock quote:
            {
                var section = new Section
                {
                    BorderBrush = _rule,
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(10, 0, 0, 0),
                    Foreground = _rule,
                };
                foreach (var child in quote)
                {
                    var rb = RenderBlock(child, fontSize, openLink, toggleTask);
                    if (rb is not null)
                    {
                        section.Blocks.Add(rb);
                    }
                }

                return section;
            }

            case CodeBlock code:
            {
                var sb = new StringBuilder();
                foreach (var line in code.Lines.Lines.Take(code.Lines.Count))
                {
                    sb.AppendLine(line.ToString());
                }

                return new Paragraph(new Run(sb.ToString().TrimEnd()))
                {
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    FontSize = fontSize * 0.9,
                    Background = _codeBack,
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 10),
                };
            }

            case ThematicBreakBlock:
                return new Paragraph { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 6, 0, 10) };

            case LeafBlock leaf when leaf.Lines.Count > 0:
                return new Paragraph(new Run(leaf.Lines.ToString())) { Margin = new Thickness(0, 0, 0, 8) };

            default:
                return null;
        }
    }

    private static void AddInlines(InlineCollection target, ContainerInline? container, Action<string> openLink, Action<int> toggleTask, int line)
    {
        if (container is null)
        {
            return;
        }

        foreach (var inline in container)
        {
            AddInline(target, inline, openLink, toggleTask, line);
        }
    }

    private static void AddInline(InlineCollection target, MdInline inline, Action<string> openLink, Action<int> toggleTask, int line)
    {
        switch (inline)
        {
            case LiteralInline lit:
                target.Add(new Run(lit.Content.ToString()));
                break;

            case EmphasisInline em:
            {
                var span = new Span();
                if (em.DelimiterCount >= 2 && em.DelimiterChar is '*' or '_')
                {
                    span.FontWeight = FontWeights.Bold;
                }
                else if (em.DelimiterChar == '~')
                {
                    span.TextDecorations = TextDecorations.Strikethrough;
                }
                else
                {
                    span.FontStyle = FontStyles.Italic;
                }

                foreach (var child in em)
                {
                    AddInline(span.Inlines, child, openLink, toggleTask, line);
                }

                target.Add(span);
                break;
            }

            case CodeInline code:
                target.Add(new Run(code.Content)
                {
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    Background = _codeBack,
                });
                break;

            case LinkInline link when link.IsImage:
                target.Add(new Run("[" + (link.Url ?? string.Empty) + "]") { Foreground = Brushes.Gray });
                break;

            case LinkInline link:
            {
                string url = link.Url ?? string.Empty;
                var h = new Hyperlink { ToolTip = url.StartsWith(Scheme, StringComparison.Ordinal) ? SafeUnescape(url[Scheme.Length..]) : url };
                foreach (var child in link)
                {
                    AddInline(h.Inlines, child, openLink, toggleTask, line);
                }

                if (url.StartsWith(Scheme, StringComparison.Ordinal) || !url.Contains("://", StringComparison.Ordinal))
                {
                    h.Click += (_, _) => openLink(url);
                }

                target.Add(h);
                break;
            }

            case TaskList task:
            {
                var box = new CheckBox { IsChecked = task.Checked, Margin = new Thickness(0, 0, 6, -3), Cursor = System.Windows.Input.Cursors.Hand };
                box.Click += (_, _) => toggleTask(line);
                target.Add(new InlineUIContainer(box) { BaselineAlignment = BaselineAlignment.Center });
                break;
            }

            case LineBreakInline br:
                target.Add(br.IsHard ? new LineBreak() : new Run(" "));
                break;

            case HtmlInline html:
                target.Add(new Run(html.Tag) { Foreground = Brushes.Gray });
                break;

            case ContainerInline c:
                foreach (var child in c)
                {
                    AddInline(target, child, openLink, toggleTask, line);
                }

                break;

            default:
                target.Add(new Run(inline.ToString() ?? string.Empty));
                break;
        }
    }

    private static string Escape(string s) => s.Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal);

    internal static string SafeUnescape(string s)
    {
        try
        {
            return Uri.UnescapeDataString(s);
        }
        catch (UriFormatException)
        {
            return s;
        }
    }
}
