using Iplik.Core.Index;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Search;

/// <param name="MatchedAlias">Eşleşme takma ad üzerindense o takma ad, değilse null.</param>
public sealed record NameHit(NoteEntry Note, int Score, string? MatchedAlias);

/// <summary>
/// Hızlı geçiş (<c>Ctrl+O</c>) ve <c>[[</c> otomatik tamamlama için bulanık ad eşleştirici.
/// Türkçe büyük/küçük harf ve aksan duyarsız. Sıra: tam eşleşme &gt; önek &gt; kelime başı &gt; içerir &gt;
/// baş harfler &gt; alt dizi. Eşit puanda kısa ad, sonra kısa yol, sonra yol (ordinal).
/// </summary>
public static class QuickSwitcher
{
    public static IReadOnlyList<NameHit> Match(VaultSnapshot snapshot, string? query, int limit = 20, IReadOnlyList<string>? recentPaths = null)
    {
        if (limit <= 0)
        {
            return Array.Empty<NameHit>();
        }

        string q = TurkishText.Fold(query?.Trim()).Replace('\\', '/');
        var recentRank = new Dictionary<NoteEntry, int>(ReferenceEqualityComparer.Instance);
        if (recentPaths is not null)
        {
            for (int i = 0; i < recentPaths.Count; i++)
            {
                var n = snapshot.TryGet(recentPaths[i]);
                if (n is not null && !recentRank.ContainsKey(n))
                {
                    recentRank[n] = i;
                }
            }
        }

        if (q.Length == 0)
        {
            return snapshot.Notes
                .OrderBy(n => recentRank.TryGetValue(n, out int r) ? r : int.MaxValue)
                .ThenByDescending(n => n.ModifiedUtc)
                .ThenBy(n => n.Path, StringComparer.Ordinal)
                .Take(limit)
                .Select(n => new NameHit(n, 0, null))
                .ToList();
        }

        bool pathQuery = q.Contains('/');
        var hits = new List<NameHit>();
        foreach (var note in snapshot.Notes)
        {
            int best = Score(q, note.FoldedName);
            string? alias = null;

            foreach (string a in note.Aliases)
            {
                int s = Score(q, TurkishText.Fold(a));
                if (s > 0 && s - 30 > best)
                {
                    best = s - 30;
                    alias = a;
                }
            }

            if (pathQuery)
            {
                int s = Score(q, note.FoldedPath);
                if (s > 0 && s - 10 > best)
                {
                    best = s - 10;
                    alias = null;
                }
            }

            if (best <= 0)
            {
                continue;
            }

            if (recentRank.TryGetValue(note, out int rank))
            {
                best += Math.Max(5, 25 - rank);
            }

            hits.Add(new NameHit(note, best, alias));
        }

        return hits
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Note.Name.Length)
            .ThenBy(h => h.Note.Path.Length)
            .ThenBy(h => h.Note.Path, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }

    /// <summary>0 = eşleşme yok. Her iki dizge de <see cref="TurkishText.Fold"/> ile katlanmış olmalı.</summary>
    internal static int Score(string q, string s)
    {
        if (s.Length == 0)
        {
            return 0;
        }

        if (s == q)
        {
            return 1000;
        }

        if (s.StartsWith(q, StringComparison.Ordinal))
        {
            return Math.Max(800, 900 - (s.Length - q.Length));
        }

        int idx = s.IndexOf(q, StringComparison.Ordinal);
        while (idx > 0 && !IsSeparator(s[idx - 1]))
        {
            idx = s.IndexOf(q, idx + 1, StringComparison.Ordinal);
        }

        if (idx > 0)
        {
            return Math.Max(650, 700 - idx);
        }

        int contains = s.IndexOf(q, StringComparison.Ordinal);
        if (contains >= 0)
        {
            return Math.Max(500, 600 - contains);
        }

        string initials = Initials(s);
        if (initials.Length >= q.Length && initials.StartsWith(q, StringComparison.Ordinal))
        {
            return 450;
        }

        // Alt dizi: her sorgu karakteri sırayla geçmeli. Boşluklar ve dağınıklık puanı düşürür.
        int gaps = 0;
        int first = -1;
        int pos = 0;
        foreach (char c in q)
        {
            if (c == ' ')
            {
                continue;
            }

            int found = s.IndexOf(c, pos);
            if (found < 0)
            {
                return 0;
            }

            if (first < 0)
            {
                first = found;
            }
            else
            {
                gaps += found - pos;
            }

            pos = found + 1;
        }

        return Math.Max(100, 300 - (gaps * 5) - first);
    }

    private static bool IsSeparator(char c) => c is ' ' or '/' or '-' or '_' or '.' or '(' or '[';

    private static string Initials(string s)
    {
        var chars = new List<char>();
        bool atStart = true;
        foreach (char c in s)
        {
            if (IsSeparator(c))
            {
                atStart = true;
                continue;
            }

            if (atStart)
            {
                chars.Add(c);
                atStart = false;
            }
        }

        return new string(chars.ToArray());
    }

    /// <summary><c>[[</c> tamamlaması için: sonuçlar ad, gerekirse yol ile.</summary>
    public static string LinkTextFor(VaultSnapshot snapshot, NoteEntry note)
    {
        var sameName = snapshot.Notes.Count(n => n.CaseKeyName == note.CaseKeyName);
        return sameName > 1 ? VaultPath.StripNoteExtension(note.Path) : note.Name;
    }
}
