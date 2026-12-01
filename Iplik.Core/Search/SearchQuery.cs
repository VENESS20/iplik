using System.Text;
using Iplik.Core.Text;

namespace Iplik.Core.Search;

/// <summary>
/// Arama sorgusu. Sözdizimi: <c>terim</c> (hepsi geçmeli), <c>"tam ifade"</c>, <c>etiket:proje</c> / <c>tag:</c>,
/// <c>yol:Projeler/</c> / <c>path:</c> (yol öneki), başına <c>-</c> koyunca hariç tutar.
/// Tüm değerler <see cref="TurkishText.Fold"/> ile katlanmıştır.
/// </summary>
public sealed class SearchQuery
{
    public IReadOnlyList<string> Terms { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> Phrases { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> ExcludedTerms { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> Tags { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> ExcludedTags { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> Paths { get; private init; } = Array.Empty<string>();

    public IReadOnlyList<string> ExcludedPaths { get; private init; } = Array.Empty<string>();

    /// <summary>Olumlu bir koşul yoksa sorgu boştur (yalnız hariç tutma sonuç döndürmez).</summary>
    public bool IsEmpty => Terms.Count == 0 && Phrases.Count == 0 && Tags.Count == 0 && Paths.Count == 0;

    /// <summary>Metin koşulu (terim/ifade) var mı?</summary>
    public bool HasTextConditions => Terms.Count > 0 || Phrases.Count > 0;

    /// <summary>Satır vurgulama için tüm olumlu metin parçaları.</summary>
    public IEnumerable<string> PositiveTextParts => Phrases.Concat(Terms);

    public static SearchQuery Parse(string? text)
    {
        var terms = new List<string>();
        var phrases = new List<string>();
        var exTerms = new List<string>();
        var tags = new List<string>();
        var exTags = new List<string>();
        var paths = new List<string>();
        var exPaths = new List<string>();

        string s = text ?? string.Empty;
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            if (i >= s.Length)
            {
                break;
            }

            bool negate = false;
            if (s[i] == '-' && i + 1 < s.Length && !char.IsWhiteSpace(s[i + 1]))
            {
                negate = true;
                i++;
            }

            if (s[i] == '"')
            {
                int close = s.IndexOf('"', i + 1);
                string phrase = close < 0 ? s[(i + 1)..] : s[(i + 1)..close];
                i = close < 0 ? s.Length : close + 1;
                string folded = CollapseSpaces(TurkishText.Fold(phrase));
                if (folded.Length > 0)
                {
                    (negate ? exTerms : phrases).Add(folded);
                }

                continue;
            }

            int start = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]))
            {
                i++;
            }

            string token = s[start..i];
            string foldedToken = TurkishText.Fold(token);
            if (TryPrefix(foldedToken, out string value, "etiket:", "tag:"))
            {
                value = value.TrimStart('#');
                if (value.Length > 0)
                {
                    (negate ? exTags : tags).Add(value);
                }
            }
            else if (TryPrefix(foldedToken, out value, "yol:", "path:"))
            {
                value = value.Replace('\\', '/').TrimStart('/');
                if (value.Length > 0)
                {
                    (negate ? exPaths : paths).Add(value);
                }
            }
            else if (foldedToken.Trim('-').Length > 0)
            {
                (negate ? exTerms : terms).Add(foldedToken);
            }
        }

        return new SearchQuery
        {
            Terms = terms.Distinct(StringComparer.Ordinal).ToList(),
            Phrases = phrases.Distinct(StringComparer.Ordinal).ToList(),
            ExcludedTerms = exTerms.Distinct(StringComparer.Ordinal).ToList(),
            Tags = tags,
            ExcludedTags = exTags,
            Paths = paths,
            ExcludedPaths = exPaths,
        };
    }

    private static bool TryPrefix(string token, out string value, params string[] prefixes)
    {
        foreach (string p in prefixes)
        {
            if (token.StartsWith(p, StringComparison.Ordinal))
            {
                value = token[p.Length..];
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    private static string CollapseSpaces(string s)
    {
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (char c in s.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (!space)
                {
                    sb.Append(' ');
                }

                space = true;
            }
            else
            {
                sb.Append(c);
                space = false;
            }
        }

        return sb.ToString();
    }
}
