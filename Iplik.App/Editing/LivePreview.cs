using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace Iplik.App.Editing;

/// <summary>Belge sürümü başına bir kez hesaplanan satır bağlamı (kod bloğu / ön bilgi). Renklendirici ve önizleme paylaşır.</summary>
public sealed class LineContextCache
{
    private ITextSourceVersion? _version;
    private TextDocument? _document;
    private LineContext? _context;

    public LineContext Get(TextDocument doc)
    {
        if (_context is null || !ReferenceEquals(doc, _document) || doc.Version is null || !ReferenceEquals(doc.Version, _version))
        {
            var lines = new string[doc.LineCount];
            for (int i = 1; i <= doc.LineCount; i++)
            {
                lines[i - 1] = doc.GetText(doc.GetLineByNumber(i));
            }

            _context = LineContext.Compute(lines);
            _version = doc.Version;
            _document = doc;
        }

        return _context;
    }
}

/// <summary>
/// Canlı önizleme (Obsidian'daki gibi): imlecin veya seçimin olmadığı satırlarda Markdown işaretlerini gizler,
/// liste işaretini "•", görev kutusunu tıklanabilir kutu, "---" satırını çizgi olarak gösterir. Metin değişmez;
/// yalnız görünüm değişir. İmlecin olduğu satır her zaman ham gösterilir, böylece işaretler düzenlenebilir.
/// </summary>
public sealed class LivePreviewGenerator : VisualLineElementGenerator
{
    private readonly LineContextCache _cache;
    private readonly Func<int, bool> _isRawLine;
    private readonly Action<int> _toggleTask;
    private readonly Func<Iplik.App.Services.Palette> _palette;
    private List<Concealment> _current = new();
    private int _lineOffset;

    /// <param name="isRawLine">Satır numarası (1 tabanlı) ham gösterilecekse true (imleç veya seçim satırı).</param>
    /// <param name="toggleTask">Görev kutusuna tıklandı (0 tabanlı satır).</param>
    public LivePreviewGenerator(LineContextCache cache, Func<int, bool> isRawLine, Action<int> toggleTask, Func<Iplik.App.Services.Palette> palette)
    {
        _cache = cache;
        _isRawLine = isRawLine;
        _toggleTask = toggleTask;
        _palette = palette;
    }

    public bool Enabled { get; set; } = true;

    public override void StartGeneration(ITextRunConstructionContext context)
    {
        base.StartGeneration(context);
        _current = new List<Concealment>();
        var line = context.VisualLine.FirstDocumentLine;
        _lineOffset = line.Offset;
        if (!Enabled || _isRawLine(line.LineNumber) || line.Length == 0)
        {
            return;
        }

        var ctx = _cache.Get(context.Document as TextDocument ?? throw new InvalidOperationException());
        int index = line.LineNumber - 1;
        if (index >= ctx.Code.Length)
        {
            return;
        }

        _current = Conceal.Line(context.Document.GetText(line), ctx.Code[index], ctx.Frontmatter[index]).ToList();
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        foreach (var c in _current)
        {
            int abs = _lineOffset + c.Start;
            if (abs >= startOffset)
            {
                return abs;
            }
        }

        return -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        var c = _current.FirstOrDefault(x => _lineOffset + x.Start == offset);
        if (c is null)
        {
            return null;
        }

        var palette = _palette();
        switch (c.Kind)
        {
            case ConcealKind.Hide:
                return new HiddenElement(c.Length);

            case ConcealKind.Bullet:
            {
                var text = Format("•  ", palette.Soluk);
                return new FormattedTextElement(text, c.Length);
            }

            case ConcealKind.Rule:
            {
                var text = Format(new string('─', 48), palette.Cizgi);
                return new FormattedTextElement(text, c.Length);
            }

            default:
            {
                int lineIndex = CurrentContext.Document.GetLineByOffset(offset).LineNumber - 1;
                var box = new CheckBox
                {
                    Style = Application.Current?.TryFindResource("GorevKutusu") as Style,
                    IsChecked = c.Kind == ConcealKind.TaskDone,
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Focusable = false,
                };
                box.Click += (_, _) => _toggleTask(lineIndex);
                return new InlineObjectElement(c.Length, box);
            }
        }

        TextLine Format(string s, Color color)
        {
            var props = CurrentContext.GlobalTextRunProperties;
            var formatted = FormattedTextElement.PrepareText(
                TextFormatter.Create(),
                s,
                new SimpleRunProperties(props, new SolidColorBrush(color)));
            return formatted;
        }
    }

    /// <summary>Metni gizleyen (yer kaplamayan) öğe.</summary>
    private sealed class HiddenElement : VisualLineElement
    {
        public HiddenElement(int documentLength)
            : base(1, documentLength)
        {
        }

        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context) => new TextHidden(1);

        public override int GetNextCaretPosition(int visualColumn, System.Windows.Documents.LogicalDirection direction, CaretPositioningMode mode)
            => -1;
    }

    /// <summary>Genel yazı özelliklerini yalnız ön plan rengi değişmiş olarak kopyalar.</summary>
    private sealed class SimpleRunProperties : TextRunProperties
    {
        private readonly TextRunProperties _base;
        private readonly Brush _foreground;

        public SimpleRunProperties(TextRunProperties @base, Brush foreground)
        {
            _base = @base;
            _foreground = foreground;
        }

        public override Typeface Typeface => _base.Typeface;

        public override double FontRenderingEmSize => _base.FontRenderingEmSize;

        public override double FontHintingEmSize => _base.FontHintingEmSize;

        public override TextDecorationCollection TextDecorations => _base.TextDecorations;

        public override Brush ForegroundBrush => _foreground;

        public override Brush BackgroundBrush => _base.BackgroundBrush;

        public override System.Globalization.CultureInfo CultureInfo => _base.CultureInfo;

        public override TextEffectCollection TextEffects => _base.TextEffects;
    }
}
