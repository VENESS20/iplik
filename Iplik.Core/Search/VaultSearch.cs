using Iplik.Core.Index;
using Iplik.Core.Text;

namespace Iplik.Core.Search;

/// <param name="Line">0 tabanlı satır.</param>
/// <param name="Text">Satır metni (en çok 200 karakter; uzun satırlarda ilk eşleşmenin çevresi).</param>
public sealed record LineHit(int Line, string Text);

/// <param name="NameMatched">Terimlerden biri notun adında geçiyor.</param>
public sealed record SearchHit(NoteEntry Note, double Score, bool NameMatched, IReadOnlyList<LineHit> Lines);

/// <summary>Tam metin arama. Türkçe büyük/küçük harf ve aksan duyarsız, kültürden bağımsız.</summary>
public static class VaultSearch
{
    public const int MaxLinesPerNote = 5;

    public static IReadOnlyList<SearchHit> Run(VaultSnapshot snapshot, string query, int limit = 50, CancellationToken cancellationToken = default)
        => Run(snapshot, SearchQuery.Parse(query), limit, cancellationToken);

    /// <summary>
    /// Sıralama: puan (ad eşleşmesi + geçiş sayısı) azalan, sonra değişme zamanı (yeni önce), sonra yol.
    /// Yalnız etiket/yol koşulu varsa koşula uyan tüm notlar değişme zamanına göre döner.
    /// </summary>
    public static IReadOnlyList<SearchHit> Run(VaultSnapshot snapshot, SearchQuery query, int limit = 50, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (query.IsEmpty || limit <= 0)
        {
            return Array.Empty<SearchHit>();
        }

        var positives = query.PositiveTextParts.ToList();
        string joined = string.Join(' ', query.Terms);
        var matches = new List<(NoteEntry Note, double Score, bool NameMatched)>();
        int counter = 0;

        foreach (var note in snapshot.Notes)
        {
            if ((++counter & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!PassesFilters(note, query))
            {
                continue;
            }

            bool ok = true;
            double score = 0;
            bool nameMatched = false;
            foreach (string part in positives)
            {
                bool inName = note.FoldedName.Contains(part, StringComparison.Ordinal);
                int count = CountOccurrences(note.FoldedText, part, 20);
                if (!inName && count == 0)
                {
                    ok = false;
                    break;
                }

                if (inName)
                {
                    nameMatched = true;
                    score += 50;
                }

                score += count;
            }

            if (!ok)
            {
                continue;
            }

            foreach (string ex in query.ExcludedTerms)
            {
                if (note.FoldedText.Contains(ex, StringComparison.Ordinal) || note.FoldedName.Contains(ex, StringComparison.Ordinal))
                {
                    ok = false;
                    break;
                }
            }

            if (!ok)
            {
                continue;
            }

            if (joined.Length > 0 && note.FoldedName == joined)
            {
                score += 200;
            }

            matches.Add((note, score, nameMatched));
        }

        return matches
            .OrderByDescending(m => m.Score)
            .ThenByDescending(m => m.Note.ModifiedUtc)
            .ThenBy(m => m.Note.Path, StringComparer.Ordinal)
            .Take(limit)
            .Select(m => new SearchHit(m.Note, m.Score, m.NameMatched, positives.Count == 0 ? Array.Empty<LineHit>() : MatchingLines(m.Note, positives)))
            .ToList();
    }

    private static bool PassesFilters(NoteEntry note, SearchQuery q)
    {
        foreach (string p in q.Paths)
        {
            if (!note.FoldedPath.StartsWith(p, StringComparison.Ordinal))
            {
                return false;
            }
        }

        foreach (string p in q.ExcludedPaths)
        {
            if (note.FoldedPath.StartsWith(p, StringComparison.Ordinal))
            {
                return false;
            }
        }

        foreach (string t in q.Tags)
        {
            if (!VaultSnapshot.HasTag(note, t))
            {
                return false;
            }
        }

        foreach (string t in q.ExcludedTags)
        {
            if (VaultSnapshot.HasTag(note, t))
            {
                return false;
            }
        }

        return true;
    }

    private static int CountOccurrences(string haystack, string needle, int cap)
    {
        int count = 0;
        int idx = 0;
        while (count < cap && (idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += needle.Length;
        }

        return count;
    }

    private static IReadOnlyList<LineHit> MatchingLines(NoteEntry note, List<string> parts)
    {
        var lines = new List<LineHit>();
        if (!note.IsParsed)
        {
            return lines;
        }

        for (int line = 0; line < note.Parsed.LineCount && lines.Count < MaxLinesPerNote; line++)
        {
            string text = note.Parsed.GetLine(note.Text, line);
            string folded = TurkishText.Fold(text);
            int first = -1;
            foreach (string p in parts)
            {
                int i = folded.IndexOf(p, StringComparison.Ordinal);
                if (i >= 0 && (first < 0 || i < first))
                {
                    first = i;
                }
            }

            if (first >= 0)
            {
                lines.Add(new LineHit(line, Excerpt(text, folded, first)));
            }
        }

        return lines;
    }

    private static string Excerpt(string text, string folded, int foldedIndex)
    {
        const int max = 200;
        if (text.Length <= max)
        {
            return text;
        }

        // Katlanmış konum özgün konuma yakındır (yalnız birleştirici işaretler düşer).
        int center = Math.Min(foldedIndex + (text.Length - folded.Length), text.Length - 1);
        int start = Math.Clamp(center - 60, 0, text.Length - max);
        string s = text.Substring(start, max);
        return (start > 0 ? "…" : string.Empty) + s + (start + max < text.Length ? "…" : string.Empty);
    }
}
