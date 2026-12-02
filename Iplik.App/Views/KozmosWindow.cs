using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.Core.Graph;

namespace Iplik.App.Views;

/// <summary>
/// Kozmos penceresi (Ctrl+G). Kapatılınca grafik ve yerleşim verisi bırakılır (yeniden açılınca yeniden hesaplanır).
/// </summary>
public sealed class KozmosWindow : Window
{
    private readonly KozmosViewModel _vm;
    private readonly GraphCanvas _canvas = new();
    private readonly Palette _palette;
    private readonly Action<GraphNode> _open;

    public KozmosWindow(KozmosViewModel vm, Palette palette, Action<GraphNode> open)
    {
        _vm = vm;
        _palette = palette;
        _open = open;
        DataContext = vm;
        Title = "Kozmos – İplik";
        Width = 1000;
        Height = 720;
        MinWidth = 520;
        MinHeight = 360;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        SetResourceReference(BackgroundProperty, "Panel");
        Icon = AppIcon.CreateImageSource(32);

        var local = new RadioButton { Content = "Yerel", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, GroupName = "kip" };
        local.SetBinding(ToggleButton_IsChecked, new Binding(nameof(KozmosViewModel.IsLocal)));
        local.IsEnabled = vm.CenterPath is not null;
        var global = new RadioButton { Content = "Tüm kasa", Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, GroupName = "kip" };
        global.SetBinding(ToggleButton_IsChecked, new Binding(nameof(KozmosViewModel.IsGlobal)));
        var depth = new ComboBox { ItemsSource = new[] { 1, 2, 3 }, Width = 48, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Yerel görünümde kaç adım uzağa kadar" };
        depth.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(KozmosViewModel.Depth)));
        var ghosts = new CheckBox { Content = "Hayaletleri gizle", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        ghosts.SetBinding(ToggleButton_IsChecked, new Binding(nameof(KozmosViewModel.HideGhosts)));
        var linked = new CheckBox { Content = "Yalnız bağlantılı", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        linked.SetBinding(ToggleButton_IsChecked, new Binding(nameof(KozmosViewModel.OnlyLinked)));
        var tag = new TextBox { Width = 110, Margin = new Thickness(4, 0, 10, 0), ToolTip = "Etiket süzgeci (alt etiketler dahil)" };
        tag.SetBinding(TextBox.TextProperty, new Binding(nameof(KozmosViewModel.Tag)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        var folder = new TextBox { Width = 130, Margin = new Thickness(4, 0, 10, 0), ToolTip = "Klasör süzgeci (alt klasörler dahil)" };
        folder.SetBinding(TextBox.TextProperty, new Binding(nameof(KozmosViewModel.Folder)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        var apply = new Button { Content = "Uygula", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0) };
        apply.Click += (_, _) => _vm.Refresh();
        var fit = new Button { Content = "Sığdır", Padding = new Thickness(10, 2, 10, 2), ToolTip = "Bütün grafiği göster" };
        fit.Click += (_, _) => _canvas.Fit();
        tag.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _vm.Refresh(); } };
        folder.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _vm.Refresh(); } };
        local.Checked += (_, _) => _vm.Refresh();
        global.Checked += (_, _) => _vm.Refresh();
        ghosts.Click += (_, _) => _vm.Refresh();
        linked.Click += (_, _) => _vm.Refresh();
        depth.SelectionChanged += (_, _) => { if (IsLoaded) { _vm.Refresh(); } };

        var status = new TextBlock { Margin = new Thickness(8, 4, 8, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(KozmosViewModel.Status)));

        var bar = new WrapPanel { Margin = new Thickness(8, 6, 8, 2) };
        foreach (UIElement el in new UIElement[]
                 {
                     local, global, new TextBlock { Text = "Derinlik", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) }, depth,
                     ghosts, linked, new TextBlock { Text = "#", VerticalAlignment = VerticalAlignment.Center }, tag,
                     new TextBlock { Text = "Klasör", VerticalAlignment = VerticalAlignment.Center }, folder, apply, fit,
                 })
        {
            // Yalnız zemini şeffaf olan denetimler tema yazı rengini alır; düğme, kutu ve metin alanı kendi
            // (açık) zeminini çizdiği için varsayılan koyu yazıyla kalır (koyu temada okunabilirlik).
            if (el is RadioButton or CheckBox)
            {
                ((Control)el).SetResourceReference(ForegroundProperty, "Yazi");
            }
            else if (el is TextBlock t)
            {
                t.SetResourceReference(TextBlock.ForegroundProperty, "Yazi");
            }

            bar.Children.Add(el);
        }

        var hint = new TextBlock
        {
            Text = "Tekerlek: yakınlaştır · boş alanı sürükle: kaydır · düğümü sürükle: taşı · tıkla: notu aç",
            FontSize = 11,
            Margin = new Thickness(8, 0, 8, 4),
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(status, Dock.Top);
        DockPanel.SetDock(hint, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(status);
        root.Children.Add(hint);
        root.Children.Add(_canvas);
        Content = root;

        _canvas.NodeClicked += node => _open(node);
        _vm.LayoutReady += OnLayoutReady;
        Loaded += (_, _) => _vm.Refresh();
        Closed += (_, _) =>
        {
            _vm.LayoutReady -= OnLayoutReady;
            _vm.Release();
            _canvas.Clear();
        };
    }

    private static DependencyProperty ToggleButton_IsChecked => System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty;

    /// <summary>Yerel görünümü başka bir notta ortalar.</summary>
    public void Recenter(string? path)
    {
        if (path is null)
        {
            return;
        }

        _vm.CenterPath = path;
        _vm.IsLocal = true;
        _vm.Refresh();
    }

    private void OnLayoutReady()
    {
        if (_vm.Layout is { } layout)
        {
            _canvas.SetGraph(_vm.Model, layout, _palette);
        }
    }
}
