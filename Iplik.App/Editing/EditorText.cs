using System.Text.RegularExpressions;
using Iplik.Core.Parsing;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.App.Editing;

public enum TokenKind
{
    Heading,
    WikiLink,
    GhostLink,
    MarkdownLink,
    Tag,
    InlineCode,
    CodeBlock,
    Frontmatter,
    Bold,
    TaskBox,
    Italic,
    Strike,
    Quote,
    TaskDoneText,
}

/// <param name="Level">Başlıklar için 1–6.</param>
public sealed record Token(TokenKind Kind, int Start, int Length, int Level = 0);

/// <summary>Her satırın çitli kod bloğu veya ön bilgi içinde olup olmadığı (renklendirme için).</summary>
public sealed class LineContext
{
    public LineContext(bool[] code, bool[] frontmatter)
    {
        Code = code;
        Frontmatter = frontmatter;
    }

    public bool[] Code { get; }

    public bool[] Frontmatter { get; }

    public static LineContext Compute(IReadOnlyList<string> lines)
    {
        var code = new bool[lines.Count];
        var fm = new bool[lines.Count];
        int start = 0;
        if (lines.Count > 0 && lines[0].TrimStart('﻿').TrimEnd() == "---")
        {
            for (int i = 1; i < lines.Count; i++)
            {
                string t = lines[i].TrimEnd();
                if (t is "---" or "...")
                {
                    for (int j = 0; j <= i; j++)
                    {
                        fm[j] = true;
                    }

                    start = i + 1;
                    break;
                }
            }
        }

        char fenceChar = '\0';
        int fenceLen = 0;
        for (int i = start; i < lines.Count; i++)
        {
            string line = lines[i];
            string trimmed = line.TrimStart(' ');
            int indent = line.Length - trimmed.Length;
            if (fenceChar != '\0')
            {
                code[i] = true;
                int run = trimmed.TakeWhile(c => c == fenceChar).Count();
                if (indent <= 3 && run >= fenceLen && trimmed[run..].Trim().Length == 0)
                {
                    fenceChar = '\0';
                }

                continue;
            }

            if (indent <= 3 && trimmed.Length >= 3 && (trimmed[0] == '`' || trimmed[0] == '~'))
            {
                char c = trimmed[0];
                int run = trimmed.TakeWhile(x => x == c).Count();
                if (run >= 3 && (c == '~' || !trimmed[run..].Contains('`')))
                {
                    fenceChar = c;
                    fenceLen = run;
                    code[i] = true;
                }
            }
        }

        return new LineContext(code, fm);
    }
}

/// <summary>Satır renklendirme ve düzenleyici yardımcıları (saf işlevler; WPF'ye bağımlı değil).</summary>
public static partial class EditorText
{
    [GeneratedRegex(@"\*\*[^*\r\n]+\*\*|__[^_\r\n]+__", RegexOptions.CultureInvariant)]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"^[ \t]*(?:[-*+]|\d{1,9}[.)])[ \t]+(\[[ xX]\])", RegexOptions.CultureInvariant)]
    private static partial Regex TaskBoxRegex();

    /// <summary>
    /// Tek satırın belirteçleri. <paramref name="isLink"/> wiki bağlantısının çözülüp çözülmediğini söyler
    /// (null ise hepsi çözülmüş sayılır).
    /// </summary>
    public static IReadOnlyList<Token> Classify(string line, bool inCode, bool inFrontmatter, Func<string, bool>? isLink = null)
    {
        if (inFrontmatter)
        {
            return new[] { new Token(TokenKind.Frontmatter, 0, line.Length) };
        }

        if (inCode)
        {
            return new[] { new Token(TokenKind.CodeBlock, 0, line.Length) };
        }

        var parsed = NoteParser.Parse("satir.md", line);
        var tokens = new List<Token>();
        foreach (var h in parsed.Headings)
        {
            tokens.Add(new Token(TokenKind.Heading, h.Span.Start, h.Span.Length, h.Level));
        }

        var linkSpans = new List<TextSpan>();
        foreach (var l in parsed.Links)
        {
            linkSpans.Add(l.Span);
            var kind = l.Syntax == LinkSyntax.Markdown
                ? TokenKind.MarkdownLink
                : (isLink is null || isLink(l.Target) ? TokenKind.WikiLink : TokenKind.GhostLink);
            tokens.Add(new Token(kind, l.Span.Start, l.Span.Length));
        }

        // Dış adresli Markdown bağlantıları ([metin](https://…)) ayrıştırıcıda not bağlantısı sayılmaz; yine de
        // bağlantı renginde görünsünler.
        foreach (Match m in Conceal.MarkdownLink().Matches(line))
        {
            var span = new TextSpan(m.Index, m.Length);
            if (!linkSpans.Any(s => s.Overlaps(span)) && !parsed.ExcludedSpans.Any(s => line[s.Start] == '`' && s.Overlaps(span)))
            {
                linkSpans.Add(span);
                tokens.Add(new Token(TokenKind.MarkdownLink, m.Index, m.Length));
            }
        }

        foreach (var t in parsed.Tags)
        {
            tokens.Add(new Token(TokenKind.Tag, t.Span.Start, t.Span.Length));
        }

        foreach (var ex in parsed.ExcludedSpans)
        {
            if (!linkSpans.Any(s => s.Overlaps(ex)))
            {
                tokens.Add(new Token(TokenKind.InlineCode, ex.Start, ex.Length));
            }
        }

        foreach (Match m in BoldRegex().Matches(line))
        {
            var span = new TextSpan(m.Index, m.Length);
            if (!parsed.IsExcluded(span))
            {
                tokens.Add(new Token(TokenKind.Bold, m.Index, m.Length));
            }
        }

        foreach (Match m in Conceal.Strike().Matches(line))
        {
            if (!parsed.IsExcluded(new TextSpan(m.Index, m.Length)))
            {
                tokens.Add(new Token(TokenKind.Strike, m.Index, m.Length));
            }
        }

        foreach (Match m in Conceal.Italic().Matches(line))
        {
            if (!parsed.IsExcluded(new TextSpan(m.Index, m.Length)))
            {
                tokens.Add(new Token(TokenKind.Italic, m.Index, m.Length));
            }
        }

        var quote = Conceal.QuotePrefix().Match(line);
        if (quote.Success)
        {
            tokens.Add(new Token(TokenKind.Quote, 0, line.Length));
        }

        var task = TaskBoxRegex().Match(line);
        if (task.Success)
        {
            tokens.Add(new Token(TokenKind.TaskBox, task.Groups[1].Index, task.Groups[1].Length));
            if (task.Groups[1].Value != "[ ]")
            {
                int after = task.Groups[1].Index + task.Groups[1].Length;
                tokens.Add(new Token(TokenKind.TaskDoneText, after, line.Length - after));
            }
        }

        tokens.Sort((a, b) => a.Start.CompareTo(b.Start));
        return tokens;
    }

    /// <summary>
    /// İmleç bir <c>[[</c> bağlantısının içindeyse (kapanmamış ve <c>|</c>/<c>#</c> yazılmamış) sorgu metnini verir.
    /// <paramref name="start"/> sorgunun satırdaki başlangıcıdır ("[[" sonrası).
    /// </summary>
    public static bool TryGetLinkQuery(string line, int caret, out int start, out string query)
    {
        start = 0;
        query = string.Empty;
        if (caret < 2 || caret > line.Length)
        {
            return false;
        }

        int open = line.LastIndexOf("[[", caret - 1, StringComparison.Ordinal);
        if (open < 0 || open + 2 > caret)
        {
            return false;
        }

        string between = line[(open + 2)..caret];
        if (between.Contains("]]", StringComparison.Ordinal) || between.Contains('[') || between.Contains('|') || between.Contains('#'))
        {
            return false;
        }

        start = open + 2;
        query = between;
        return true;
    }

    /// <summary>İmleç bir <c>#etiket</c> yazımının sonundaysa etiket sorgusunu verir ('#' hariç).</summary>
    public static bool TryGetTagQuery(string line, int caret, out int start, out string query)
    {
        start = 0;
        query = string.Empty;
        if (caret < 1 || caret > line.Length)
        {
            return false;
        }

        int i = caret - 1;
        while (i >= 0 && (char.IsLetterOrDigit(line[i]) || line[i] is '_' or '-' or '/'))
        {
            i--;
        }

        if (i < 0 || line[i] != '#')
        {
            return false;
        }

        if (i > 0 && !(char.IsWhiteSpace(line[i - 1]) || line[i - 1] is '(' or '[' or '{' or ',' or ';'))
        {
            return false;
        }

        // Satır başında "# " başlıktır (boşluk etiket karakteri değil); "#" hemen ardından yazı geliyorsa etikettir.
        start = i + 1;
        query = line[start..caret];
        return true;
    }

    /// <summary>Satırdaki konumda bir bağlantı varsa hedefini verir (Ctrl+Tık için).</summary>
    public static LinkRef? LinkAt(string line, int column)
    {
        var parsed = NoteParser.Parse("satir.md", line);
        return parsed.Links.FirstOrDefault(l => column >= l.Span.Start && column <= l.Span.End);
    }

    /// <summary>Görev kutusunu çevirir ("[ ]" ↔ "[x]"); satırda görev yoksa null.</summary>
    public static string? ToggleTask(string line)
    {
        var m = TaskBoxRegex().Match(line);
        if (!m.Success)
        {
            return null;
        }

        var g = m.Groups[1];
        string replacement = g.Value == "[ ]" ? "[x]" : "[ ]";
        return line[..g.Index] + replacement + line[(g.Index + g.Length)..];
    }

    /// <summary>Boşlukla ayrılmış sözcük sayısı (durum çubuğu için).</summary>
    public static int CountWords(string text)
    {
        int count = 0;
        bool inWord = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                count++;
            }
        }

        return count;
    }

    /// <summary>Klasörde boş bir ad bulur: "Adsız.md", "Adsız 2.md", "Adsız 3.md"…</summary>
    public static string NewNoteFileName(IEnumerable<string> existingPaths, string folder, string baseName = "Adsız")
    {
        var taken = new HashSet<string>(existingPaths.Select(p => TurkishText.FoldCase(p)), StringComparer.Ordinal);
        string prefix = folder.Length > 0 ? folder.TrimEnd('/') + "/" : string.Empty;
        string candidate = prefix + baseName + VaultPath.NoteExtension;
        for (int i = 2; taken.Contains(TurkishText.FoldCase(candidate)); i++)
        {
            candidate = $"{prefix}{baseName} {i}{VaultPath.NoteExtension}";
        }

        return candidate;
    }
}

public enum DiffKind
{
    Same,
    Added,
    Removed,
}

public sealed record DiffLine(DiffKind Kind, string Text);

/// <summary>Satır tabanlı fark (en uzun ortak alt dizi). Çok büyük metinlerde kaba farka düşer.</summary>
public static class LineDiff
{
    public const int MaxCells = 4_000_000;

    public static IReadOnlyList<DiffLine> Compute(string before, string after)
    {
        string[] a = Split(before);
        string[] b = Split(after);
        int prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < a.Length - prefix && suffix < b.Length - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix])
        {
            suffix++;
        }

        var result = new List<DiffLine>();
        result.AddRange(a.Take(prefix).Select(l => new DiffLine(DiffKind.Same, l)));
        var midA = a.Skip(prefix).Take(a.Length - prefix - suffix).ToArray();
        var midB = b.Skip(prefix).Take(b.Length - prefix - suffix).ToArray();

        if ((long)midA.Length * midB.Length > MaxCells)
        {
            result.AddRange(midA.Select(l => new DiffLine(DiffKind.Removed, l)));
            result.AddRange(midB.Select(l => new DiffLine(DiffKind.Added, l)));
        }
        else
        {
            int n = midA.Length, m = midB.Length;
            var lcs = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = m - 1; j >= 0; j--)
                {
                    lcs[i, j] = midA[i] == midB[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
                }
            }

            int x = 0, y = 0;
            while (x < n && y < m)
            {
                if (midA[x] == midB[y])
                {
                    result.Add(new DiffLine(DiffKind.Same, midA[x]));
                    x++;
                    y++;
                }
                else if (lcs[x + 1, y] >= lcs[x, y + 1])
                {
                    result.Add(new DiffLine(DiffKind.Removed, midA[x++]));
                }
                else
                {
                    result.Add(new DiffLine(DiffKind.Added, midB[y++]));
                }
            }

            while (x < n)
            {
                result.Add(new DiffLine(DiffKind.Removed, midA[x++]));
            }

            while (y < m)
            {
                result.Add(new DiffLine(DiffKind.Added, midB[y++]));
            }
        }

        result.AddRange(a.Skip(a.Length - suffix).Select(l => new DiffLine(DiffKind.Same, l)));
        return result;
    }

    private static string[] Split(string s) => s.Length == 0 ? Array.Empty<string>() : s.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}
