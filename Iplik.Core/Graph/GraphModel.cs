using Iplik.Core.Index;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Graph;

/// <param name="Key">Not yolu (katlanmış değil, özgün) veya hayaletler için "?" + hayalet anahtarı.</param>
/// <param name="Path">Not yolu; hayaletse null.</param>
/// <param name="Group">Renk grubu: en üst klasör, kökteki notlar için "", hayaletler için "?".</param>
/// <param name="Degree">Farklı komşu sayısı (yönsüz).</param>
public sealed record GraphNode(int Index, string Key, string Label, string? Path, bool IsGhost, string Group, int Degree, int Backlinks);

/// <param name="Weight">İki not arasındaki bağlantı sayısı (iki yön toplamı).</param>
public sealed record GraphEdge(int From, int To, int Weight);

/// <summary>Kozmos süzgeçleri.</summary>
/// <param name="Tag">Yalnız bu etiketi (alt etiketler dahil) taşıyan notlar.</param>
/// <param name="Folder">Yalnız bu klasördeki (alt klasörler dahil) notlar.</param>
public sealed record GraphFilter(bool IncludeGhosts = true, bool OnlyLinked = false, string? Tag = null, string? Folder = null)
{
    public static readonly GraphFilter Default = new();
}

/// <summary>
/// Notlar ve bağlantılarından oluşan yönsüz grafik. Düğümler anahtara göre (ordinal) sıralıdır; aynı dizin ve
/// süzgeç her zaman aynı grafiği verir. Kendine bağlantılar çizilmez.
/// </summary>
public sealed class GraphModel
{
    private GraphModel(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, int totalNodes, string? centerKey)
    {
        Nodes = nodes;
        Edges = edges;
        TotalNodes = totalNodes;
        CenterIndex = centerKey is null ? -1 : nodes.FirstOrDefault(n => n.Key == centerKey)?.Index ?? -1;
    }

    public IReadOnlyList<GraphNode> Nodes { get; }

    public IReadOnlyList<GraphEdge> Edges { get; }

    /// <summary>Sınırlamadan önceki düğüm sayısı.</summary>
    public int TotalNodes { get; }

    public bool Truncated => TotalNodes > Nodes.Count;

    /// <summary>Yerel görünümde merkez düğüm; yoksa -1.</summary>
    public int CenterIndex { get; }

    public static readonly GraphModel Empty = new(Array.Empty<GraphNode>(), Array.Empty<GraphEdge>(), 0, null);

    /// <summary>Tüm kasa. Düğüm sayısı <paramref name="maxNodes"/>'u aşarsa en çok bağlantılı olanlar tutulur.</summary>
    public static GraphModel Global(VaultSnapshot snapshot, GraphFilter filter, int maxNodes = 2000)
    {
        var full = BuildFull(snapshot, filter);
        var keep = full.Keys.Keys.ToList();
        if (filter.OnlyLinked)
        {
            keep = keep.Where(k => full.Adjacency[k].Count > 0).ToList();
        }

        int total = keep.Count;
        if (keep.Count > maxNodes)
        {
            keep = keep
                .OrderByDescending(k => full.Adjacency[k].Count)
                .ThenBy(k => k, StringComparer.Ordinal)
                .Take(maxNodes)
                .ToList();
        }

        return Assemble(full, keep.ToHashSet(StringComparer.Ordinal), total, null);
    }

    /// <summary>
    /// Yerel görünüm: <paramref name="centerPath"/> notundan <paramref name="depth"/> (1–3) adım uzaklıktaki notlar.
    /// Süzgeçler merkez dışındaki düğümlere uygulanır. Merkez bulunamazsa boş grafik.
    /// </summary>
    public static GraphModel Local(VaultSnapshot snapshot, string centerPath, int depth, GraphFilter filter)
    {
        var center = snapshot.TryGet(centerPath);
        if (center is null)
        {
            return Empty;
        }

        var full = BuildFull(snapshot, filter, alwaysInclude: center.Path);
        var seen = new HashSet<string>(StringComparer.Ordinal) { center.Path };
        var frontier = new List<string> { center.Path };
        for (int d = 0; d < Math.Clamp(depth, 1, 3); d++)
        {
            var next = new List<string>();
            foreach (string key in frontier)
            {
                foreach (string n in full.Adjacency[key].Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (seen.Add(n))
                    {
                        next.Add(n);
                    }
                }
            }

            frontier = next;
        }

        return Assemble(full, seen, seen.Count, center.Path);
    }

    private sealed record Full(
        Dictionary<string, (string Label, string? Path, bool Ghost, string Group, int Backlinks)> Keys,
        Dictionary<string, Dictionary<string, int>> Adjacency);

    private static Full BuildFull(VaultSnapshot snapshot, GraphFilter filter, string? alwaysInclude = null)
    {
        string? folderKey = string.IsNullOrWhiteSpace(filter.Folder) ? null : TurkishText.FoldCase(VaultPath.Normalize(filter.Folder).TrimEnd('/')) + "/";
        var tagged = string.IsNullOrWhiteSpace(filter.Tag) ? null : snapshot.NotesWithTag(filter.Tag).Select(n => n.Path).ToHashSet(StringComparer.Ordinal);

        bool Included(NoteEntry n) =>
            n.Path == alwaysInclude
            || ((folderKey is null || TurkishText.FoldCase(n.Path).StartsWith(folderKey, StringComparison.Ordinal))
                && (tagged is null || tagged.Contains(n.Path)));

        var keys = new Dictionary<string, (string, string?, bool, string, int)>(StringComparer.Ordinal);
        var adjacency = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

        void AddNode(string key, string label, string? path, bool ghost, string group, int backlinks)
        {
            if (!keys.ContainsKey(key))
            {
                keys[key] = (label, path, ghost, group, backlinks);
                adjacency[key] = new Dictionary<string, int>(StringComparer.Ordinal);
            }
        }

        foreach (var note in snapshot.Notes.Where(Included))
        {
            int slash = note.Path.IndexOf('/');
            AddNode(note.Path, note.Name, note.Path, false, slash < 0 ? string.Empty : note.Path[..slash], snapshot.Backlinks(note.Path).Count);
        }

        foreach (var note in snapshot.Notes.Where(n => keys.ContainsKey(n.Path)))
        {
            foreach (var link in snapshot.OutgoingLinks(note.Path))
            {
                string target;
                if (link.Target is not null)
                {
                    if (!keys.ContainsKey(link.Target.Path))
                    {
                        continue; // süzgeç dışı
                    }

                    target = link.Target.Path;
                }
                else
                {
                    if (!filter.IncludeGhosts)
                    {
                        continue;
                    }

                    target = "?" + link.GhostKey;
                    AddNode(target, link.Link.Target, null, true, "?", 0);
                }

                if (target == note.Path)
                {
                    continue; // kendine bağlantı
                }

                Increment(adjacency[note.Path], target);
                Increment(adjacency[target], note.Path);
            }
        }

        return new Full(keys, adjacency);

        static void Increment(Dictionary<string, int> map, string key) => map[key] = map.TryGetValue(key, out int c) ? c + 1 : 1;
    }

    private static GraphModel Assemble(Full full, HashSet<string> keep, int total, string? centerKey)
    {
        var ordered = keep.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < ordered.Count; i++)
        {
            index[ordered[i]] = i;
        }

        var nodes = new List<GraphNode>(ordered.Count);
        var edges = new List<GraphEdge>();
        foreach (string key in ordered)
        {
            var (label, path, ghost, group, backlinks) = full.Keys[key];
            int degree = full.Adjacency[key].Keys.Count(keep.Contains);
            nodes.Add(new GraphNode(index[key], key, label, path, ghost, group, degree, backlinks));
            foreach (var (other, weight) in full.Adjacency[key])
            {
                // Her kenar bir kez (küçük indisten büyüğe). Ağırlık iki yönün toplamıdır; komşuluk iki yönü de saydı.
                if (index.TryGetValue(other, out int j) && index[key] < j)
                {
                    edges.Add(new GraphEdge(index[key], j, weight));
                }
            }
        }

        return new GraphModel(nodes, edges, total, centerKey);
    }
}
