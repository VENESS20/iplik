using Iplik.App.Infrastructure;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.App.Views;
using Iplik.Core.Graph;

namespace Iplik.App.Tests;

public class KozmosTests
{
    private static KozmosViewModel Create(Iplik.Core.Index.VaultSnapshot s, string? center)
        => new(() => s, ImmediateDispatcher.Instance, work => { work(); return Task.CompletedTask; }, center);

    [Fact]
    public async Task Local_and_global_views_with_filters()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        var k = Create(vm.Snapshot, "Kavramlar/Zettelkasten.md");
        Assert.True(k.IsLocal);
        int ready = 0;
        k.LayoutReady += () => ready++;

        k.Depth = 1;
        k.Refresh();
        Assert.Equal(1, ready);
        Assert.Equal(12, k.Model.Nodes.Count);
        Assert.Equal(12, k.Layout!.Count);
        Assert.False(k.IsBusy);
        // 11 merkez kenarı + komşular arası 5 kenar: Ana Sayfa → Bağlantılı Düşünme, İplik/Bağlam, 2026-12-01, Okuma Listesi;
        // 2026-12-01 → İplik/Bağlam.
        Assert.Equal("10 not, 16 bağlantı, 2 henüz yazılmamış", k.Status);

        k.HideGhosts = true;
        k.Refresh();
        Assert.Equal(10, k.Model.Nodes.Count);

        k.IsGlobal = true;
        Assert.False(k.IsLocal);
        k.Refresh();
        Assert.Equal(42, k.Model.Nodes.Count);

        k.Tag = "#günlük";
        k.Refresh();
        Assert.Equal(14, k.Model.Nodes.Count);

        // "Yalnız bağlantılı" görünüm İÇİNDEKİ bağlantılara bakar: bu 14 not yalnız (etiketsiz) Ana Sayfa'ya bağlanır.
        k.OnlyLinked = true;
        k.Refresh();
        Assert.Empty(k.Model.Nodes);
        k.OnlyLinked = false;

        k.Tag = string.Empty;
        k.Folder = "Yok";
        k.Refresh();
        Assert.Equal("Gösterilecek not yok.", k.Status);

        k.Release();
        Assert.Same(GraphModel.Empty, k.Model);
        Assert.Null(k.Layout);
        session.Dispose();
    }

    [Fact]
    public void Without_active_note_starts_global_and_depth_is_clamped()
    {
        var k = Create(Iplik.Core.Index.VaultIndex.Build(new Iplik.Core.Vault.MemoryVaultSource().Add("A.md", "[[B]]")), null);
        Assert.True(k.IsGlobal);
        k.Depth = 9;
        Assert.Equal(3, k.Depth);
        k.Refresh();
        Assert.Equal("1 not, 1 bağlantı, 1 henüz yazılmamış", k.Status);
    }

    [Fact]
    public void Truncation_is_reported()
    {
        var src = new Iplik.Core.Vault.MemoryVaultSource();
        for (int i = 0; i < 30; i++)
        {
            src.Add($"N{i}.md", $"[[N{(i + 1) % 30}]]");
        }

        var g = GraphModel.Global(Iplik.Core.Index.VaultIndex.Build(src), GraphFilter.Default, maxNodes: 10);
        Assert.EndsWith("en çok bağlantılı 10 düğüm gösteriliyor (toplam 30)", KozmosViewModel.Describe(g, local: false), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kozmos_window_and_canvas_can_be_built()
    {
        using var f = new AppFixture();
        var (session, vm) = await f.StartAsync();
        var snapshot = vm.Snapshot;
        int clicked = Sta.Run(() =>
        {
            var model = GraphModel.Local(snapshot, "Kavramlar/Zettelkasten.md", 1, GraphFilter.Default);
            var canvas = new GraphCanvas { Width = 400, Height = 300 };
            canvas.Measure(new System.Windows.Size(400, 300));
            canvas.Arrange(new System.Windows.Rect(0, 0, 400, 300));
            canvas.SetGraph(model, ForceLayout.Compute(model), Palette.Dark);
            canvas.Fit();
            canvas.Clear();

            var window = new KozmosWindow(Create(snapshot, "Kavramlar/Zettelkasten.md"), Palette.Light, _ => { });
            window.Close();
            return 0;
        });
        Assert.Equal(0, clicked);
        session.Dispose();
    }
}
