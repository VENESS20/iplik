namespace Iplik.Core.Parsing;

/// <summary>Özgün metindeki karakter aralığı.</summary>
public readonly record struct TextSpan(int Start, int Length)
{
    public int End => Start + Length;

    public bool Overlaps(TextSpan other) => Start < other.End && other.Start < End;
}

public enum LinkSyntax
{
    /// <summary><c>[[Hedef]]</c>, <c>[[Hedef|metin]]</c>, <c>[[Hedef#Başlık]]</c>.</summary>
    Wiki,

    /// <summary><c>[metin](yol.md)</c>: yalnız kasa içi .md hedefleri.</summary>
    Markdown,
}

/// <summary>Notun içindeki bir bağlantı.</summary>
/// <param name="Target">Hedef, yazıldığı gibi (uzantısız; Markdown'da URL kodu çözülmüş).</param>
/// <param name="Heading">"#" sonrası başlık veya blok (<c>^id</c>), yoksa null.</param>
/// <param name="Alias">Görünen metin (wiki'de "|" sonrası, Markdown'da köşeli parantez içi), yoksa null.</param>
/// <param name="Span">Bağlantının tamamının (<c>![[...]]</c> dahil) özgün metindeki aralığı.</param>
/// <param name="Line">0 tabanlı satır.</param>
public sealed record LinkRef(LinkSyntax Syntax, bool IsEmbed, string Target, string? Heading, string? Alias, TextSpan Span, int Line);

/// <param name="Level">1–6.</param>
public sealed record Heading(int Level, string Text, int Line, TextSpan Span);

/// <param name="Name">"#" olmadan, yazıldığı gibi.</param>
/// <param name="Line">Ön bilgiden geliyorsa -1.</param>
public sealed record TagRef(string Name, int Line, TextSpan Span, bool FromFrontmatter);

public sealed record TaskItem(int Line, bool Done, string Text);

/// <summary>Ön bilgi (frontmatter). <see cref="Exists"/> false ise not ön bilgisizdir.</summary>
public sealed record Frontmatter(
    bool Exists,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Aliases,
    bool ClaudeHidden,
    string? Raw,
    TextSpan Span)
{
    public static readonly Frontmatter None = new(false, Array.Empty<string>(), Array.Empty<string>(), false, null, default);
}

/// <summary>Bir notun ayrıştırma sonucu. Saf veridir; G/Ç içermez.</summary>
public sealed record ParsedNote(
    string Path,
    string Name,
    Frontmatter Frontmatter,
    IReadOnlyList<Heading> Headings,
    IReadOnlyList<LinkRef> Links,
    IReadOnlyList<string> Attachments,
    IReadOnlyList<TagRef> Tags,
    IReadOnlyList<TaskItem> Tasks,
    IReadOnlyList<TextSpan> ExcludedSpans,
    IReadOnlyList<int> LineStarts)
{
    /// <summary>Satır sayısı.</summary>
    public int LineCount => LineStarts.Count;

    /// <summary>Özgün metinden 0 tabanlı satırı döndürür (satır sonu karakterleri olmadan).</summary>
    public string GetLine(string text, int line)
    {
        if (line < 0 || line >= LineStarts.Count)
        {
            return string.Empty;
        }

        int start = LineStarts[line];
        int end = line + 1 < LineStarts.Count ? LineStarts[line + 1] : text.Length;
        while (end > start && (text[end - 1] == '\n' || text[end - 1] == '\r'))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>Konumun hangi satırda olduğu.</summary>
    public int LineOf(int offset)
    {
        int lo = 0, hi = LineStarts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (LineStarts[mid] <= offset)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    /// <summary>Aralık kod, ön bilgi veya bağlantı içinde mi?</summary>
    public bool IsExcluded(TextSpan span)
    {
        foreach (var s in ExcludedSpans)
        {
            if (s.Overlaps(span))
            {
                return true;
            }
        }

        return false;
    }
}
