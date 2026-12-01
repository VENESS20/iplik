using System.Text.RegularExpressions;
using Iplik.Core.Vault;

namespace Iplik.Core.Parsing;

/// <summary>
/// Markdown notu ayrıştırıcı: ön bilgi, başlıklar, wiki/Markdown bağlantıları, etiketler ve görevler.
/// Kod blokları (<c>```</c>/<c>~~~</c>) ve satır içi kod içindeki bağlantı/etiket/başlıklar yok sayılır.
/// Tüm konumlar özgün metne göredir. Saf işlevdir, kültürden bağımsızdır.
/// </summary>
public static partial class NoteParser
{
    [GeneratedRegex(@"(!?)\[\[([^\[\]\r\n]+?)\]\]", RegexOptions.CultureInvariant)]
    private static partial Regex WikiLinkRegex();

    [GeneratedRegex(@"(!?)\[([^\]\r\n]*)\]\(\s*(<[^>\r\n]+>|[^\s)\r\n]+)(?:\s+(?:""[^""\r\n]*""|'[^'\r\n]*'))?\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"(?<=^|[\s(\[{,;])#([\p{L}\p{N}\p{M}_/\-]+)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^[ \t]*(?:[-*+]|\d{1,9}[.)])[ \t]+\[([ xX])\](?:[ \t]+(.*))?$", RegexOptions.CultureInvariant)]
    private static partial Regex TaskRegex();

    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9+.\-]*:", RegexOptions.CultureInvariant)]
    private static partial Regex SchemeRegex();

    public static ParsedNote Parse(string path, string text)
    {
        string normalizedPath = VaultPath.Normalize(path);
        string name = VaultPath.NameOf(normalizedPath);
        int bodyStart = text.Length > 0 && text[0] == '﻿' ? 1 : 0;

        var lineStarts = ComputeLineStarts(text);
        var frontmatter = FrontmatterParser.Parse(text, bodyStart);

        char[] masked = text.ToCharArray();
        var excluded = new List<TextSpan>();
        if (frontmatter.Exists)
        {
            Mask(masked, frontmatter.Span);
            excluded.Add(frontmatter.Span);
        }

        int scanStart = frontmatter.Exists ? frontmatter.Span.End : bodyStart;
        excluded.AddRange(CodeMasker.MaskCode(masked, text, scanStart));

        var headings = ParseHeadings(masked, text, lineStarts, scanStart);

        var links = new List<LinkRef>();
        var attachments = new List<string>();
        string scan = new string(masked);

        foreach (Match m in WikiLinkRegex().Matches(scan))
        {
            var span = new TextSpan(m.Index, m.Length);
            Mask(masked, span);
            excluded.Add(span);

            bool embed = m.Groups[1].Length > 0;
            string inner = m.Groups[2].Value;
            string? alias = null;
            int pipe = inner.IndexOf('|');
            if (pipe >= 0)
            {
                alias = inner[(pipe + 1)..].Trim();
                inner = inner[..pipe];
            }

            string? heading = null;
            int hash = inner.IndexOf('#');
            if (hash >= 0)
            {
                heading = inner[(hash + 1)..].Trim();
                inner = inner[..hash];
            }

            string target = inner.Trim();
            if (target.Length == 0)
            {
                continue; // [[#Başlık]]: not içi bağlantı
            }

            if (VaultPath.IsAttachment(target))
            {
                attachments.Add(target);
                continue;
            }

            target = VaultPath.StripNoteExtension(target);
            links.Add(new LinkRef(LinkSyntax.Wiki, embed, target, NullIfEmpty(heading), NullIfEmpty(alias), span, LineOf(lineStarts, m.Index)));
        }

        scan = new string(masked);
        foreach (Match m in MarkdownLinkRegex().Matches(scan))
        {
            string url = m.Groups[3].Value;
            if (url.StartsWith('<') && url.EndsWith('>'))
            {
                url = url[1..^1];
            }

            if (SchemeRegex().IsMatch(url))
            {
                continue; // https:, mailto:, file: …
            }

            string? heading = null;
            int hash = url.IndexOf('#');
            if (hash >= 0)
            {
                heading = Unescape(url[(hash + 1)..]);
                url = url[..hash];
            }

            url = Unescape(url);
            if (url.Length == 0)
            {
                continue;
            }

            var span = new TextSpan(m.Index, m.Length);
            if (!VaultPath.HasNoteExtension(url))
            {
                if (VaultPath.IsAttachment(url))
                {
                    attachments.Add(url);
                    Mask(masked, span);
                    excluded.Add(span);
                }

                continue;
            }

            Mask(masked, span);
            excluded.Add(span);
            string alias = m.Groups[2].Value.Trim();
            links.Add(new LinkRef(
                LinkSyntax.Markdown,
                m.Groups[1].Length > 0,
                VaultPath.StripNoteExtension(url.Replace('\\', '/')),
                NullIfEmpty(heading),
                NullIfEmpty(alias),
                span,
                LineOf(lineStarts, m.Index)));
        }

        links.Sort((a, b) => a.Span.Start.CompareTo(b.Span.Start));

        var tags = new List<TagRef>();
        foreach (string t in frontmatter.Tags)
        {
            tags.Add(new TagRef(t, -1, frontmatter.Span, true));
        }

        scan = new string(masked);
        foreach (Match m in TagRegex().Matches(scan, scanStart))
        {
            string tag = m.Groups[1].Value.TrimEnd('/');
            if (tag.Length == 0 || !tag.Any(c => !char.IsDigit(c) && c != '/' && c != '-' && c != '_'))
            {
                continue;
            }

            tags.Add(new TagRef(tag, LineOf(lineStarts, m.Index), new TextSpan(m.Index, tag.Length + 1), false));
        }

        var tasks = ParseTasks(masked, text, lineStarts, scanStart);

        excluded.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new ParsedNote(normalizedPath, name, frontmatter, headings, links, attachments, tags, tasks, excluded, lineStarts);
    }

    /// <summary>Markdown bağlantı metninde (<c>[a](url "başlık")</c>) URL kısmının aralığı (açılı ayraçlar dahil).</summary>
    internal static bool TryGetMarkdownUrl(string linkText, out int start, out int length)
    {
        var m = MarkdownLinkRegex().Match(linkText);
        if (!m.Success || m.Index != 0)
        {
            start = length = 0;
            return false;
        }

        start = m.Groups[3].Index;
        length = m.Groups[3].Length;
        return true;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string Unescape(string s)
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

    internal static void Mask(char[] masked, TextSpan span)
    {
        int end = Math.Min(span.End, masked.Length);
        for (int i = span.Start; i < end; i++)
        {
            if (masked[i] != '\n' && masked[i] != '\r')
            {
                masked[i] = ' ';
            }
        }
    }

    private static int[] ComputeLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts.ToArray();
    }

    private static int LineOf(int[] lineStarts, int offset)
    {
        int idx = Array.BinarySearch(lineStarts, offset);
        return idx >= 0 ? idx : ~idx - 1;
    }

    private static List<Heading> ParseHeadings(char[] masked, string text, int[] lineStarts, int scanStart)
    {
        var result = new List<Heading>();
        for (int line = LineOf(lineStarts, scanStart); line < lineStarts.Length; line++)
        {
            int start = Math.Max(lineStarts[line], scanStart);
            int end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : masked.Length;
            while (end > start && (masked[end - 1] == '\n' || masked[end - 1] == '\r'))
            {
                end--;
            }

            int i = start;
            int indent = 0;
            while (i < end && masked[i] == ' ' && indent < 4)
            {
                i++;
                indent++;
            }

            if (indent > 3 || i >= end || masked[i] != '#')
            {
                continue;
            }

            int level = 0;
            while (i < end && masked[i] == '#')
            {
                level++;
                i++;
            }

            if (level > 6 || (i < end && masked[i] != ' ' && masked[i] != '\t'))
            {
                continue;
            }

            string content = text[i..end].Trim();
            content = content.TrimEnd('#').TrimEnd();
            if (content.Length == 0)
            {
                continue;
            }

            result.Add(new Heading(level, content, line, new TextSpan(start, end - start)));
        }

        return result;
    }

    private static List<TaskItem> ParseTasks(char[] masked, string text, int[] lineStarts, int scanStart)
    {
        var result = new List<TaskItem>();
        for (int line = LineOf(lineStarts, scanStart); line < lineStarts.Length; line++)
        {
            int start = Math.Max(lineStarts[line], scanStart);
            int end = line + 1 < lineStarts.Length ? lineStarts[line + 1] : masked.Length;
            while (end > start && (masked[end - 1] == '\n' || masked[end - 1] == '\r'))
            {
                end--;
            }

            // Bağlantılar maskelendiğinden eşleşmeyi maskeli metinde, metni özgün satırdan al.
            var m = TaskRegex().Match(new string(masked, start, end - start));
            if (!m.Success)
            {
                continue;
            }

            string original = text[start..end];
            var om = TaskRegex().Match(original);
            string taskText = om.Success ? om.Groups[2].Value.Trim() : m.Groups[2].Value.Trim();
            result.Add(new TaskItem(line, m.Groups[1].Value is "x" or "X", taskText));
        }

        return result;
    }
}
