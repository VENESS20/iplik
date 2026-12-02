using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace Iplik.App.Editing;

/// <summary>
/// Hafif Markdown renklendirme. Yalnız görünür satırlar boyanır (AvalonEdit bunu kendisi sınırlar);
/// kod bloğu/ön bilgi bağlamı belge sürümü değişince bir kez hesaplanır.
/// </summary>
public sealed class MarkdownColorizer : DocumentColorizingTransformer
{
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    private readonly Func<string, bool> _isLink;
    private readonly Brush HeadingBrush;
    private readonly Brush LinkBrush;
    private readonly Brush GhostBrush;
    private readonly Brush TagBrush;
    private readonly Brush CodeBrush;
    private readonly Brush CodeBack;
    private readonly Brush DimBrush;
    private ITextSourceVersion? _version;
    private LineContext? _context;

    public MarkdownColorizer(Func<string, bool> isLink, Iplik.App.Services.Palette palette)
    {
        _isLink = isLink;
        HeadingBrush = Freeze(new SolidColorBrush(palette.Heading));
        LinkBrush = Freeze(new SolidColorBrush(palette.Link));
        GhostBrush = Freeze(new SolidColorBrush(palette.Ghost));
        TagBrush = Freeze(new SolidColorBrush(palette.Tag));
        CodeBrush = Freeze(new SolidColorBrush(palette.Code));
        CodeBack = Freeze(new SolidColorBrush(palette.CodeBack));
        DimBrush = Freeze(new SolidColorBrush(palette.Dim));
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        var doc = CurrentContext.Document;
        if (_context is null || _version is null || doc.Version is null || !ReferenceEquals(_version, doc.Version))
        {
            var lines = new string[doc.LineCount];
            for (int i = 1; i <= doc.LineCount; i++)
            {
                lines[i - 1] = doc.GetText(doc.GetLineByNumber(i));
            }

            _context = LineContext.Compute(lines);
            _version = doc.Version;
        }

        int index = line.LineNumber - 1;
        if (line.Length == 0 || index >= _context.Code.Length)
        {
            return;
        }

        string text = doc.GetText(line);
        foreach (var token in EditorText.Classify(text, _context.Code[index], _context.Frontmatter[index], _isLink))
        {
            int start = line.Offset + token.Start;
            int end = Math.Min(line.EndOffset, start + token.Length);
            if (end <= start)
            {
                continue;
            }

            ChangeLinePart(start, end, el => Apply(el, token));
        }
    }

    private void Apply(VisualLineElement el, Token token)
    {
        var p = el.TextRunProperties;
        switch (token.Kind)
        {
            case TokenKind.Heading:
                p.SetForegroundBrush(HeadingBrush);
                p.SetTypeface(new Typeface(p.Typeface.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal));
                p.SetFontRenderingEmSize(p.FontRenderingEmSize * token.Level switch { 1 => 1.45, 2 => 1.25, 3 => 1.12, _ => 1.0 });
                break;
            case TokenKind.WikiLink:
            case TokenKind.MarkdownLink:
                p.SetForegroundBrush(LinkBrush);
                break;
            case TokenKind.GhostLink:
                p.SetForegroundBrush(GhostBrush);
                break;
            case TokenKind.Tag:
                p.SetForegroundBrush(TagBrush);
                break;
            case TokenKind.InlineCode:
            case TokenKind.CodeBlock:
                p.SetForegroundBrush(CodeBrush);
                p.SetBackgroundBrush(CodeBack);
                p.SetTypeface(new Typeface(Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal));
                break;
            case TokenKind.Frontmatter:
                p.SetForegroundBrush(DimBrush);
                break;
            case TokenKind.Bold:
                p.SetTypeface(new Typeface(p.Typeface.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal));
                break;
            case TokenKind.TaskBox:
                p.SetForegroundBrush(HeadingBrush);
                break;
        }
    }

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}

/// <summary><c>[[</c> ve <c>#</c> tamamlama önerisi.</summary>
public sealed class SuggestionData : ICompletionData
{
    private readonly string _insert;
    private readonly bool _closeLink;

    /// <param name="insert">Yazılacak metin (bağlantı hedefi veya etiket).</param>
    /// <param name="closeLink">Bağlantıysa sonuna "]]" ekle (zaten yoksa).</param>
    public SuggestionData(string display, string insert, string? description, bool closeLink, double priority)
    {
        Content = display;
        Text = display;
        _insert = insert;
        _closeLink = closeLink;
        Description = description;
        Priority = priority;
    }

    public ImageSource? Image => null;

    public string Text { get; }

    public object Content { get; }

    public object? Description { get; }

    public double Priority { get; }

    public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
    {
        var doc = textArea.Document;
        string insert = _insert;
        int end = completionSegment.EndOffset;
        if (_closeLink)
        {
            bool closed = end + 2 <= doc.TextLength && doc.GetText(end, 2) == "]]";
            if (!closed)
            {
                insert += "]]";
            }
            else
            {
                end += 2;
                insert += "]]";
            }
        }

        doc.Replace(completionSegment.Offset, end - completionSegment.Offset, insert);
        textArea.Caret.Offset = completionSegment.Offset + insert.Length;
    }
}
