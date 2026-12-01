using Iplik.Core.Text;

namespace Iplik.Core.Parsing;

/// <summary>
/// En küçük YAML ön bilgi okuyucusu. Yalnız üst düzey <c>anahtar: değer</c>, <c>[a, b]</c> ve
/// <c>- öğe</c> listelerini anlar. Bilinmeyen alanlar <see cref="Frontmatter.Raw"/> içinde kalır.
/// Kapanış çizgisi yoksa ön bilgi yok sayılır ve metin gövde olarak ayrıştırılır.
/// </summary>
public static class FrontmatterParser
{
    private static readonly HashSet<string> TagKeys = new(StringComparer.Ordinal) { "tags", "tag", "etiketler", "etiket" };
    private static readonly HashSet<string> AliasKeys = new(StringComparer.Ordinal) { "aliases", "alias", "takma", "takmaadlar" };
    private static readonly HashSet<string> HiddenValues = new(StringComparer.Ordinal)
    {
        "kapali", "gizli", "false", "no", "off", "hayir",
    };

    /// <param name="offset">Metnin başlangıcı (BOM varsa 1).</param>
    public static Frontmatter Parse(string text, int offset)
    {
        if (!TryReadLine(text, offset, out string first, out int next) || first.TrimEnd() != "---")
        {
            return Frontmatter.None;
        }

        int contentStart = next;
        int pos = next;
        int closeEnd = -1;
        int contentEnd = -1;
        while (pos < text.Length)
        {
            int lineStart = pos;
            TryReadLine(text, pos, out string line, out pos);
            string t = line.TrimEnd();
            if (t is "---" or "...")
            {
                contentEnd = lineStart;
                closeEnd = pos;
                break;
            }
        }

        if (closeEnd < 0)
        {
            return Frontmatter.None;
        }

        string raw = text[contentStart..contentEnd];
        var values = ParseYaml(raw);

        var tags = new List<string>();
        var aliases = new List<string>();
        bool hidden = false;
        foreach (var (key, items, scalar) in values)
        {
            string k = TurkishText.Fold(key);
            if (TagKeys.Contains(k))
            {
                IEnumerable<string> source = items ?? SplitTags(scalar);
                foreach (string tag in source)
                {
                    string clean = tag.Trim().TrimStart('#').Trim();
                    if (clean.Length > 0 && !tags.Contains(clean))
                    {
                        tags.Add(clean);
                    }
                }
            }
            else if (AliasKeys.Contains(k))
            {
                IEnumerable<string> source = items is not null
                    ? items
                    : string.IsNullOrWhiteSpace(scalar) ? Array.Empty<string>() : new[] { scalar };
                foreach (string alias in source)
                {
                    string clean = alias.Trim();
                    if (clean.Length > 0 && !aliases.Contains(clean))
                    {
                        aliases.Add(clean);
                    }
                }
            }
            else if (k == "claude" && scalar is not null)
            {
                hidden = HiddenValues.Contains(TurkishText.Fold(scalar.Trim()));
            }
        }

        return new Frontmatter(true, tags, aliases, hidden, raw, new TextSpan(offset, closeEnd - offset));
    }

    private static IEnumerable<string> SplitTags(string? scalar)
        => string.IsNullOrWhiteSpace(scalar)
            ? Array.Empty<string>()
            : scalar.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>(anahtar, liste veya null, skaler veya null).</summary>
    private static List<(string Key, List<string>? Items, string? Scalar)> ParseYaml(string raw)
    {
        var result = new List<(string, List<string>?, string?)>();
        string[] lines = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            string key = Unquote(line[..colon].Trim());
            string value = line[(colon + 1)..].Trim();

            if (value.Length == 0)
            {
                var items = new List<string>();
                while (i + 1 < lines.Length)
                {
                    string nextLine = lines[i + 1];
                    string trimmed = nextLine.TrimStart();
                    if (nextLine.Length > 0 && !char.IsWhiteSpace(nextLine[0]) && !trimmed.StartsWith('-'))
                    {
                        break;
                    }

                    i++;
                    if (trimmed.StartsWith('-'))
                    {
                        string item = Unquote(trimmed[1..].Trim());
                        if (item.Length > 0)
                        {
                            items.Add(item);
                        }
                    }
                }

                result.Add((key, items, null));
            }
            else if (value.StartsWith('[') && value.EndsWith(']'))
            {
                var items = SplitFlow(value[1..^1]);
                result.Add((key, items, null));
            }
            else
            {
                result.Add((key, null, Unquote(value)));
            }
        }

        return result;
    }

    private static List<string> SplitFlow(string inner)
    {
        var items = new List<string>();
        var current = new System.Text.StringBuilder();
        char quote = '\0';
        foreach (char c in inner)
        {
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == ',')
            {
                Add();
            }
            else
            {
                current.Append(c);
            }
        }

        Add();
        return items;

        void Add()
        {
            string s = current.ToString().Trim();
            if (s.Length > 0)
            {
                items.Add(s);
            }

            current.Clear();
        }
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
        {
            return s[1..^1];
        }

        return s;
    }

    private static bool TryReadLine(string text, int start, out string line, out int next)
    {
        if (start >= text.Length)
        {
            line = string.Empty;
            next = text.Length;
            return false;
        }

        int nl = text.IndexOf('\n', start);
        int end = nl < 0 ? text.Length : nl;
        next = nl < 0 ? text.Length : nl + 1;
        if (end > start && text[end - 1] == '\r')
        {
            end--;
        }

        line = text[start..end];
        return true;
    }
}
