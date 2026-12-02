using System.Text.RegularExpressions;
using Iplik.Core.Parsing;

namespace Iplik.App.Editing;

public enum ConcealKind
{
    /// <summary>Gizle (yer kaplamaz).</summary>
    Hide,

    /// <summary>Liste işaretini "•" ile göster.</summary>
    Bullet,

    /// <summary>"- [ ] " → işaretlenmemiş kutu.</summary>
    TaskOpen,

    /// <summary>"- [x] " → işaretli kutu.</summary>
    TaskDone,

    /// <summary>"---" → yatay çizgi.</summary>
    Rule,
}

/// <param name="Start">Satır içindeki başlangıç.</param>
public sealed record Concealment(int Start, int Length, ConcealKind Kind);

/// <summary>
/// Canlı önizleme (Obsidian'daki gibi): imlecin olmadığı satırlarda Markdown işaretleri gizlenir, biçim kalır.
/// <c>## </c>, <c>**</c>, <c>*</c>, <c>~~</c>, <c>`</c>, <c>[[</c>/<c>]]</c> (takma adlıysa hedef de), <c>[metin](adres)</c>'teki
/// köşeli ayraç ve adres, <c>&gt; </c>; liste işareti "•", görev kutusu tıklanabilir kutu, <c>---</c> çizgi olur.
/// Kod bloğu ve ön bilgi satırlarına dokunulmaz. Saf işlevdir; aralıklar sıralı ve çakışmasızdır.
/// </summary>
public static partial class Conceal
{
    [GeneratedRegex(@"^ {0,3}(#{1,6})[ \t]+", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPrefix();

    [GeneratedRegex(@"^ {0,3}([-*_])(?:[ \t]*\1){2,}[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RuleLine();

    [GeneratedRegex(@"^ {0,3}> ?", RegexOptions.CultureInvariant)]
    internal static partial Regex QuotePrefix();

    [GeneratedRegex(@"^([ \t]*)([-*+])[ \t]+(?:(\[[ xX]\])[ \t]+)?", RegexOptions.CultureInvariant)]
    private static partial Regex ListPrefix();

    [GeneratedRegex(@"^ {0,3}(`{3,}|~{3,})", RegexOptions.CultureInvariant)]
    private static partial Regex FenceLine();

    [GeneratedRegex(@"(!?)\[([^\]\r\n]*)\]\(([^)\r\n]*)\)", RegexOptions.CultureInvariant)]
    internal static partial Regex MarkdownLink();

    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1", RegexOptions.CultureInvariant)]
    internal static partial Regex Bold();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~", RegexOptions.CultureInvariant)]
    internal static partial Regex Strike();

    [GeneratedRegex(@"(?<![*\w])\*(?=[^\s*])([^*\r\n]*?)(?<=[^\s*])\*(?![*\w])|(?<![_\w])_(?=[^\s_])([^_\r\n]*?)(?<=[^\s_])_(?![_\w])", RegexOptions.CultureInvariant)]
    internal static partial Regex Italic();

    public static IReadOnlyList<Concealment> Line(string line, bool inCode, bool inFrontmatter)
    {
        var result = new List<Concealment>();
        if (inCode && !inFrontmatter)
        {
            // Kod bloğunun açılış/kapanış çiti: ``` gizlenir, dil adı (```csharp → csharp) kalır. İçeriğe dokunulmaz.
            var fence = FenceLine().Match(line);
            if (fence.Success)
            {
                result.Add(new Concealment(0, fence.Length, ConcealKind.Hide));
            }

            return result;
        }

        if (inFrontmatter || line.Length == 0)
        {
            return result;
        }

        // Korunan alanlar: işaret aranmaz (kod ve bağlantı içi).
        var parsed = NoteParser.Parse("satir.md", line);
        var protectedSpans = new List<TextSpan>(parsed.ExcludedSpans);
        char[] masked = line.ToCharArray();

        void Add(int start, int length, ConcealKind kind)
        {
            if (length > 0 && !result.Any(r => r.Start < start + length && start < r.Start + r.Length))
            {
                result.Add(new Concealment(start, length, kind));
            }
        }

        void Mask(int start, int length)
        {
            for (int i = start; i < start + length && i < masked.Length; i++)
            {
                masked[i] = ' ';
            }
        }

        if (RuleLine().IsMatch(line))
        {
            result.Add(new Concealment(0, line.Length, ConcealKind.Rule));
            return result;
        }

        // Satır başı: başlık, alıntı, liste/görev.
        var heading = HeadingPrefix().Match(line);
        if (heading.Success)
        {
            Add(0, heading.Length, ConcealKind.Hide);
            Mask(0, heading.Length);
        }
        else
        {
            var quote = QuotePrefix().Match(line);
            if (quote.Success)
            {
                Add(0, quote.Length, ConcealKind.Hide);
                Mask(0, quote.Length);
            }

            var list = ListPrefix().Match(line, quote.Success ? quote.Length : 0);
            if (list.Success && list.Index == (quote.Success ? quote.Length : 0))
            {
                int markerStart = list.Groups[2].Index;
                int length = list.Index + list.Length - markerStart;
                var kind = !list.Groups[3].Success ? ConcealKind.Bullet
                    : list.Groups[3].Value == "[ ]" ? ConcealKind.TaskOpen : ConcealKind.TaskDone;
                Add(markerStart, length, kind);
                Mask(markerStart, length);
            }
        }

        // Wiki bağlantıları: [[ ve ]] gizlenir; takma ad varsa hedef de.
        foreach (var link in parsed.Links.Where(l => l.Syntax == LinkSyntax.Wiki))
        {
            string text = line.Substring(link.Span.Start, link.Span.Length);
            int open = text.StartsWith('!') ? 3 : 2;
            int pipe = text.IndexOf('|');
            int hideStart = pipe > 0 ? pipe + 1 : open;
            Add(link.Span.Start, hideStart, ConcealKind.Hide);
            Add(link.Span.End - 2, 2, ConcealKind.Hide);
        }

        // Çözülmeyen/ek dosya wiki bağlantıları ([[resim.png]], [[#Başlık]]) de köşeli ayraçsız görünsün.
        foreach (Match m in Regex.Matches(line, @"!?\[\[([^\[\]\r\n]+?)\]\]"))
        {
            if (parsed.Links.Any(l => l.Span.Start == m.Index) || IsCode(m.Index, m.Length))
            {
                continue;
            }

            int open = m.Value.StartsWith('!') ? 3 : 2;
            Add(m.Index, open, ConcealKind.Hide);
            Add(m.Index + m.Length - 2, 2, ConcealKind.Hide);
            protectedSpans.Add(new TextSpan(m.Index, m.Length));
        }

        // Markdown bağlantıları (dış adresler dahil): [metin](adres) → metin.
        foreach (Match m in MarkdownLink().Matches(line))
        {
            if (IsCode(m.Index, m.Length) || IsWiki(m.Index, m.Length))
            {
                continue;
            }

            Add(m.Index, m.Groups[1].Length + 1, ConcealKind.Hide);
            int closeStart = m.Groups[2].Index + m.Groups[2].Length;
            Add(closeStart, m.Index + m.Length - closeStart, ConcealKind.Hide);
            protectedSpans.Add(new TextSpan(m.Index, m.Length));
        }

        // Satır içi kod: ters tırnaklar gizlenir.
        foreach (var span in parsed.ExcludedSpans)
        {
            if (span.Length >= 2 && line[span.Start] == '`')
            {
                int run = 0;
                while (span.Start + run < span.End && line[span.Start + run] == '`')
                {
                    run++;
                }

                if (span.Length > run * 2)
                {
                    Add(span.Start, run, ConcealKind.Hide);
                    Add(span.End - run, run, ConcealKind.Hide);
                }
            }
        }

        // Vurgu: kalın, üstü çizili, italik (korunan alanların dışında). Korunan alanlar boşluk değil, boşluk
        // olmayan bir yer tutucuyla maskelenir; böylece "**[[Bağ]] içinde**" gibi vurgunun içindeki bağlantı
        // vurgunun sınırını bozmaz.
        foreach (var span in protectedSpans)
        {
            for (int i = span.Start; i < span.End && i < masked.Length; i++)
            {
                masked[i] = '\u0001';
            }
        }

        string scan = new string(masked);
        foreach (Match m in Bold().Matches(scan))
        {
            Add(m.Index, 2, ConcealKind.Hide);
            Add(m.Index + m.Length - 2, 2, ConcealKind.Hide);
            masked[m.Index] = masked[m.Index + 1] = masked[m.Index + m.Length - 1] = masked[m.Index + m.Length - 2] = ' ';
        }

        foreach (Match m in Strike().Matches(scan))
        {
            Add(m.Index, 2, ConcealKind.Hide);
            Add(m.Index + m.Length - 2, 2, ConcealKind.Hide);
        }

        foreach (Match m in Italic().Matches(new string(masked)))
        {
            Add(m.Index, 1, ConcealKind.Hide);
            Add(m.Index + m.Length - 1, 1, ConcealKind.Hide);
        }

        result.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;

        // Satır içi kod aralıkları ters tırnakla başlar; diğer dışlanan aralıklar bağlantılardır.
        bool IsCode(int start, int length) => parsed.ExcludedSpans.Any(s => line[s.Start] == '`' && s.Start < start + length && start < s.End);

        bool IsWiki(int start, int length) => parsed.Links.Any(l => l.Syntax == LinkSyntax.Wiki && l.Span.Start < start + length && start < l.Span.End);
    }

    /// <summary>Gizlemeler uygulanınca satırın görünen metni (testler ve tanılama için).</summary>
    public static string Render(string line, IReadOnlyList<Concealment> concealments)
    {
        var sb = new System.Text.StringBuilder();
        int pos = 0;
        foreach (var c in concealments)
        {
            sb.Append(line, pos, c.Start - pos);
            sb.Append(c.Kind switch
            {
                ConcealKind.Bullet => "• ",
                ConcealKind.TaskOpen => "☐ ",
                ConcealKind.TaskDone => "☑ ",
                ConcealKind.Rule => "────",
                _ => string.Empty,
            });
            pos = c.Start + c.Length;
        }

        sb.Append(line, pos, line.Length - pos);
        return sb.ToString();
    }
}
