using System.Text;
using Iplik.Core.Index;
using Iplik.Core.Parsing;
using Iplik.Core.Paths;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Writing;

public sealed record NoteMove(string From, string To);

/// <param name="Path">Düzenlenecek notun ŞU ANKİ yolu (taşınacaksa taşınmadan önceki).</param>
/// <param name="OldText">Planlandığı andaki metin; uygulamada diskteki metinle karşılaştırılır.</param>
public sealed record FileEdit(string Path, string OldText, string NewText, int LinksChanged);

/// <summary>Yeniden adlandırma/taşıma planı. Arayüz onaydan önce "N dosyada M bağlantı" özetini gösterir.</summary>
public sealed record RenamePlan(IReadOnlyList<NoteMove> Moves, IReadOnlyList<FileEdit> Edits)
{
    public int LinkCount => Edits.Sum(e => e.LinksChanged);

    public int FileCount => Edits.Count;
}

/// <summary>
/// Not veya klasör yeniden adlandırma/taşıma planlayıcısı. Taşınan notlara giden bütün bağlantıları ve taşınan
/// notların kendi göreli bağlantılarını, bağlantılar aynı hedefi göstermeye devam edecek biçimde yeniden yazar.
/// Yalnız bağlantı aralıkları değişir; kod blokları, ön bilgi ve diğer metin bayt bayt korunur.
/// </summary>
/// <remarks>
/// Kurallar: wiki bağlantısı yalnız ad ile yazılmışsa ve yeni ad kasada tekse yeni ad yazılır, değilse kasa yolu
/// (uzantısız) yazılır. Yol biçimindeki wiki bağlantıları ("a/b", "../b") kasa yoluna çevrilir. Markdown bağlantıları
/// kaynağa göreli kalır ("/" ile başlayanlar köke göreli). Başlık (#), görünen metin (|) ve gömme (!) korunur.
/// Takma adla verilen bağlantılara dokunulmaz (takma ad notla birlikte taşınır).
/// </remarks>
public static class RenamePlanner
{
    public static RenamePlan Plan(VaultSnapshot snapshot, string fromPath, string toPath)
        => Plan(snapshot, new[] { new NoteMove(fromPath, toPath) });

    /// <summary>Klasördeki (alt klasörler dahil) bütün notları <paramref name="toFolder"/> altına taşır.</summary>
    public static RenamePlan PlanFolder(VaultSnapshot snapshot, string fromFolder, string toFolder)
    {
        string from = VaultPath.Normalize(fromFolder).TrimEnd('/');
        string to = VaultPath.Normalize(toFolder).TrimEnd('/');
        string fromKey = TurkishText.FoldCase(from) + "/";
        if ((TurkishText.FoldCase(to) + "/").StartsWith(fromKey, StringComparison.Ordinal))
        {
            throw new ArgumentException("Klasör kendi içine taşınamaz.", nameof(toFolder));
        }

        var moves = snapshot.Notes
            .Where(n => (TurkishText.FoldCase(n.Path)).StartsWith(fromKey, StringComparison.Ordinal))
            .Select(n => new NoteMove(n.Path, (to.Length == 0 ? string.Empty : to + "/") + n.Path[(from.Length + 1)..]))
            .ToList();
        if (moves.Count == 0)
        {
            throw new ArgumentException("Klasörde not yok.", nameof(fromFolder));
        }

        return Plan(snapshot, moves);
    }

    public static RenamePlan Plan(VaultSnapshot snapshot, IReadOnlyList<NoteMove> moves)
    {
        var moved = new Dictionary<NoteEntry, string>(ReferenceEqualityComparer.Instance);
        var targets = new HashSet<string>(StringComparer.Ordinal);
        var normalizedMoves = new List<NoteMove>();
        foreach (var move in moves)
        {
            var note = snapshot.TryGet(move.From) ?? throw new ArgumentException($"Not bulunamadı: {move.From}", nameof(moves));
            var error = VaultPaths.Validate(VaultPaths.EnsureNoteExtension(move.To), requireNoteExtension: true, out string to);
            if (error != PathError.None)
            {
                throw new ArgumentException($"Geçersiz hedef ({error}): {move.To}", nameof(moves));
            }

            if (!targets.Add(TurkishText.FoldCase(to)))
            {
                throw new ArgumentException($"Aynı hedefe iki not taşınamaz: {to}", nameof(moves));
            }

            moved[note] = to;
            normalizedMoves.Add(new NoteMove(note.Path, to));
        }

        foreach (var (note, to) in moved)
        {
            var occupant = snapshot.TryGet(to);
            if (occupant is not null && !ReferenceEquals(occupant, note) && !moved.ContainsKey(occupant))
            {
                throw new InvalidOperationException($"Hedefte bir not zaten var: {to}");
            }
        }

        string NewPath(NoteEntry n) => moved.TryGetValue(n, out var p) ? p : n.Path;

        var nameCounts = snapshot.Notes
            .GroupBy(n => TurkishText.FoldCase(VaultPath.NameOf(NewPath(n))), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var edits = new List<FileEdit>();
        foreach (var note in snapshot.Notes)
        {
            if (!note.IsParsed)
            {
                continue;
            }

            bool sourceMoved = moved.ContainsKey(note);
            string sourceNew = NewPath(note);
            var replacements = new List<(TextSpan Span, string Text)>();

            foreach (var rl in snapshot.OutgoingLinks(note.Path))
            {
                if (rl.Target is null)
                {
                    continue;
                }

                var link = rl.Link;
                string raw = link.Target.Trim().Replace('\\', '/');
                bool relativeForm = link.Syntax == LinkSyntax.Markdown
                    ? !raw.StartsWith('/')
                    : raw.StartsWith("./", StringComparison.Ordinal) || raw.StartsWith("../", StringComparison.Ordinal);
                bool targetMoved = moved.ContainsKey(rl.Target);
                if (!targetMoved && !(sourceMoved && relativeForm))
                {
                    continue;
                }

                if (link.Syntax == LinkSyntax.Wiki && !raw.Contains('/')
                    && TurkishText.FoldCase(raw) != TurkishText.FoldCase(rl.Target.Name))
                {
                    continue; // takma adla bağlantı
                }

                string original = note.Text.Substring(link.Span.Start, link.Span.Length);
                string targetNew = NewPath(rl.Target);
                string? replacement = link.Syntax == LinkSyntax.Wiki
                    ? WikiReplacement(link, raw, targetNew, nameCounts)
                    : MarkdownReplacement(original, raw, sourceNew, targetNew);

                if (replacement is not null && replacement != original)
                {
                    replacements.Add((link.Span, replacement));
                }
            }

            if (replacements.Count == 0)
            {
                continue;
            }

            var sb = new StringBuilder(note.Text);
            foreach (var (span, text) in replacements.OrderByDescending(r => r.Span.Start))
            {
                sb.Remove(span.Start, span.Length).Insert(span.Start, text);
            }

            edits.Add(new FileEdit(note.Path, note.Text, sb.ToString(), replacements.Count));
        }

        return new RenamePlan(normalizedMoves, edits);
    }

    private static string WikiReplacement(LinkRef link, string raw, string targetNew, Dictionary<string, int> nameCounts)
    {
        bool pathForm = raw.Contains('/');
        string name = VaultPath.NameOf(targetNew);
        bool unique = nameCounts.TryGetValue(TurkishText.FoldCase(name), out int count) && count == 1;
        string target = pathForm || !unique ? VaultPath.StripNoteExtension(targetNew) : name;
        var sb = new StringBuilder();
        if (link.IsEmbed)
        {
            sb.Append('!');
        }

        sb.Append("[[").Append(target);
        if (link.Heading is not null)
        {
            sb.Append('#').Append(link.Heading);
        }

        if (link.Alias is not null)
        {
            sb.Append('|').Append(link.Alias);
        }

        return sb.Append("]]").ToString();
    }

    private static string? MarkdownReplacement(string original, string raw, string sourceNew, string targetNew)
    {
        if (!NoteParser.TryGetMarkdownUrl(original, out int start, out int length))
        {
            return null;
        }

        string url = original.Substring(start, length);
        bool angle = url.StartsWith('<') && url.EndsWith('>');
        string inner = angle ? url[1..^1] : url;
        int hash = inner.IndexOf('#');
        string fragment = hash >= 0 ? inner[hash..] : string.Empty;

        string path = raw.StartsWith('/')
            ? "/" + targetNew
            : VaultPath.Relative(VaultPath.FolderOf(sourceNew), targetNew);
        string newUrl = angle
            ? "<" + path + fragment + ">"
            : path.Replace("%", "%25", StringComparison.Ordinal)
                  .Replace(" ", "%20", StringComparison.Ordinal)
                  .Replace("(", "%28", StringComparison.Ordinal)
                  .Replace(")", "%29", StringComparison.Ordinal) + fragment;

        return original[..start] + newUrl + original[(start + length)..];
    }
}
