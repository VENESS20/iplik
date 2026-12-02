using System.Diagnostics;
using Iplik.Core.Graph;
using Iplik.Core.Index;
using Xunit.Abstractions;

namespace Iplik.Tests;

public class GraphTests
{
    private readonly ITestOutputHelper _output;

    public GraphTests(ITestOutputHelper output) => _output = output;

    private static VaultSnapshot S => TestSupport.Fixture;

    [Fact]
    public void Global_graph_of_fixture()
    {
        var g = GraphModel.Global(S, GraphFilter.Default);
        Assert.Equal(48, g.Nodes.Count); // 42 not + 6 hayalet
        Assert.False(g.Truncated);
        Assert.Equal(6, g.Nodes.Count(n => n.IsGhost));
        Assert.Equal(g.Nodes.Select(n => n.Key).OrderBy(k => k, StringComparer.Ordinal), g.Nodes.Select(n => n.Key));
        Assert.All(g.Edges, e => Assert.True(e.From < e.To));
        Assert.Equal(g.Edges.Count, g.Edges.Select(e => (e.From, e.To)).Distinct().Count());

        var z = g.Nodes.Single(n => n.Path == "Kavramlar/Zettelkasten.md");
        Assert.Equal(11, z.Degree); // 9 kaynak + Okuma Listesi + Luhmann (Bağlantılı Düşünme iki yönlü, bir komşu)
        Assert.Equal(14, z.Backlinks);
        Assert.Equal("Kavramlar", z.Group);
        var eski = g.Nodes.Single(n => n.Path == "Arşiv/Eski Fikir.md");
        Assert.Equal(4, g.Edges.Single(e => (e.From == eski.Index && e.To == z.Index) || (e.From == z.Index && e.To == eski.Index)).Weight);

        // Kendine bağlantılar çizilmez.
        var ayse = g.Nodes.Single(n => n.Path == "Kişiler/Ayşe.md");
        Assert.Equal(0, ayse.Degree);
    }

    [Fact]
    public void Global_filters()
    {
        Assert.Equal(42, GraphModel.Global(S, new GraphFilter(IncludeGhosts: false)).Nodes.Count);

        // Bağlantısız notlar: Boş, Günlük Şablonu, 2026-11-30, Ayşe ve İsmail (yalnız kendine), Arşiv/Ana Sayfa (yalnız kendine).
        var linked = GraphModel.Global(S, new GraphFilter(IncludeGhosts: false, OnlyLinked: true));
        Assert.Equal(36, linked.Nodes.Count);
        Assert.All(linked.Nodes, n => Assert.True(n.Degree > 0));

        var tag = GraphModel.Global(S, new GraphFilter(Tag: "proje"));
        Assert.Contains(tag.Nodes, n => n.Path == "Projeler/İplik/Bağlam.md");
        Assert.All(tag.Nodes.Where(n => !n.IsGhost), n => Assert.StartsWith("Projeler/", n.Path, StringComparison.Ordinal));

        var folder = GraphModel.Global(S, new GraphFilter(IncludeGhosts: false, Folder: "günlük"));
        Assert.Equal(17, folder.Nodes.Count);
    }

    [Fact]
    public void Global_truncates_to_most_connected()
    {
        var g = GraphModel.Global(S, GraphFilter.Default, maxNodes: 5);
        Assert.Equal(5, g.Nodes.Count);
        Assert.True(g.Truncated);
        Assert.Equal(48, g.TotalNodes);
        Assert.Contains(g.Nodes, n => n.Path == "Kavramlar/Zettelkasten.md");
        Assert.Contains(g.Nodes, n => n.Path == "Ana Sayfa.md");
    }

    [Fact]
    public void Local_graph_by_depth()
    {
        var d1 = GraphModel.Local(S, "Kavramlar/Zettelkasten.md", 1, GraphFilter.Default);
        Assert.Equal(12, d1.Nodes.Count); // merkez + 9 kaynak + 2 hayalet
        Assert.Equal("Kavramlar/Zettelkasten.md", d1.Nodes[d1.CenterIndex].Path);
        Assert.Equal(10, GraphModel.Local(S, "Kavramlar/Zettelkasten.md", 1, new GraphFilter(IncludeGhosts: false)).Nodes.Count);

        var d2 = GraphModel.Local(S, "Kavramlar/Zettelkasten.md", 2, GraphFilter.Default);
        Assert.True(d2.Nodes.Count > d1.Nodes.Count);
        Assert.Contains(d2.Nodes, n => n.Path == "README.md"); // Ana Sayfa üzerinden
        Assert.DoesNotContain(d1.Nodes, n => n.Path == "README.md");

        var lonely = GraphModel.Local(S, "Kişiler/Ayşe.md", 3, GraphFilter.Default);
        Assert.Single(lonely.Nodes);
        Assert.Equal(0, lonely.CenterIndex);

        Assert.Same(GraphModel.Empty, GraphModel.Local(S, "Yok.md", 1, GraphFilter.Default));

        // Süzgeç merkeze uygulanmaz.
        var filtered = GraphModel.Local(S, "Kavramlar/Zettelkasten.md", 1, new GraphFilter(Folder: "Arşiv"));
        Assert.Equal(new[] { "Arşiv/Eski Fikir.md", "Kavramlar/Zettelkasten.md" }, filtered.Nodes.Where(n => !n.IsGhost).Select(n => n.Path));
    }

    [Fact]
    public void Layout_is_deterministic_finite_and_inside_bounds()
    {
        var g = GraphModel.Global(S, GraphFilter.Default);
        var a = ForceLayout.Compute(g);
        var b = ForceLayout.Compute(g);
        Assert.Equal(a.X, b.X);
        Assert.Equal(a.Y, b.Y);
        Assert.All(a.X.Concat(a.Y), v => Assert.True(double.IsFinite(v) && v >= 0 && v <= 1000, v.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // Bağlı düğümler ortalamada bağlantısız çiftlerden daha yakın.
        double Dist(int i, int j) => Math.Sqrt(Math.Pow(a.X[i] - a.X[j], 2) + Math.Pow(a.Y[i] - a.Y[j], 2));
        double linked = g.Edges.Average(e => Dist(e.From, e.To));
        var all = new List<double>();
        for (int i = 0; i < g.Nodes.Count; i++)
        {
            for (int j = i + 1; j < g.Nodes.Count; j++)
            {
                all.Add(Dist(i, j));
            }
        }

        Assert.True(linked < all.Average(), $"bağlı {linked:F1} / tüm {all.Average():F1}");
    }

    [Fact]
    public void Layout_edge_cases_and_pinning()
    {
        Assert.Equal(0, ForceLayout.Compute(GraphModel.Empty).Count);
        var single = GraphModel.Local(S, "Kişiler/Ayşe.md", 1, GraphFilter.Default);
        Assert.Equal(1, ForceLayout.Compute(single).Count);

        var g = GraphModel.Local(S, "Kavramlar/Zettelkasten.md", 1, GraphFilter.Default);
        var pinned = new Dictionary<int, (double, double)> { [g.CenterIndex] = (123, 456) };
        var l = ForceLayout.Compute(g, pinned: pinned);
        Assert.Equal(123, l.X[g.CenterIndex]);
        Assert.Equal(456, l.Y[g.CenterIndex]);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => ForceLayout.Compute(g, cancellationToken: cts.Token));
    }

    [Fact]
    public void Layout_2000_nodes_within_budget()
    {
        var snapshot = VaultIndex.Build(PerformanceTests.Generate(3000));
        var g = GraphModel.Global(snapshot, new GraphFilter(IncludeGhosts: false), maxNodes: 2000);
        Assert.Equal(2000, g.Nodes.Count);

        var sw = Stopwatch.StartNew();
        var model = GraphModel.Global(snapshot, new GraphFilter(IncludeGhosts: false), maxNodes: 2000);
        long modelMs = sw.ElapsedMilliseconds;
        sw.Restart();
        var layout = ForceLayout.Compute(model);
        long coldMs = sw.ElapsedMilliseconds;
        sw.Restart();
        var again = ForceLayout.Compute(model);
        sw.Stop();
        Assert.Equal(layout.X, again.X); // paralel hesap belirlenimci
        _output.WriteLine($"Kozmos: {model.Nodes.Count} düğüm, {model.Edges.Count} kenar; grafik {modelMs} ms, yerleşim ilk {coldMs} ms, sonraki {sw.ElapsedMilliseconds} ms ({Environment.ProcessorCount} çekirdek)");
        Assert.All(layout.X, v => Assert.True(double.IsFinite(v)));
        Assert.True(sw.ElapsedMilliseconds < 5000, $"yerleşim çok yavaş: {sw.ElapsedMilliseconds} ms");
    }
}
