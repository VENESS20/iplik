using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Iplik.App.ViewModels;
using Iplik.Core.Writing;

namespace Iplik.App.Views;

/// <summary>
/// Hızlı yakalama kutusu (genel kısayol). Çerçevesiz, küçük, ekranın ortasında; odak kaybedince kapanmaz ve
/// yazılanı kaybetmez. Enter ekler, Shift+Enter yeni satır, Esc vazgeçer. Saydam pencere kullanılmaz.
/// </summary>
public sealed class QuickCaptureWindow : Window
{
    private readonly TextBox _box;
    private readonly TextBlock _error;
    private readonly Func<string, bool> _submit;

    public QuickCaptureWindow(string targetDescription, Func<string, bool> submit)
    {
        _submit = submit;
        Title = "İplik – hızlı yakala";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Width = 540;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Zemin");
        SetResourceReference(BorderBrushProperty, "Vurgu");
        BorderThickness = new Thickness(1);

        var header = new TextBlock { Text = "Hızlı yakala → " + targetDescription, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        header.SetResourceReference(TextBlock.ForegroundProperty, "Vurgu");
        _box = new TextBox
        {
            FontSize = 15,
            Padding = new Thickness(6, 4, 6, 4),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false,
            MinHeight = 34,
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _box.PreviewKeyDown += OnKey;
        _error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        var hint = new TextBlock { Text = "Enter: ekle   ·   Shift+Enter: yeni satır   ·   Esc: vazgeç", FontSize = 11, Margin = new Thickness(0, 6, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
        Content = new StackPanel { Margin = new Thickness(12), Children = { header, _box, _error, hint } };
        Loaded += (_, _) =>
        {
            Activate();
            _box.Focus();
            Keyboard.Focus(_box);
        };
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            int caret = _box.CaretIndex;
            _box.Text = _box.Text.Insert(caret, Environment.NewLine);
            _box.CaretIndex = caret + Environment.NewLine.Length;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (string.IsNullOrWhiteSpace(_box.Text))
            {
                Close();
            }
            else if (_submit(_box.Text))
            {
                Close();
            }
            else
            {
                _error.Text = "Eklenemedi; ayrıntı ana penceredeki durum satırında.";
                _error.Visibility = Visibility.Visible;
            }
        }
    }
}

/// <summary>Tek satırlık metin sorar (yeniden adlandırma vb.).</summary>
public static class InputDialog
{
    public static string? Ask(Window owner, string title, string prompt, string initial)
    {
        var box = new TextBox { Text = initial, Padding = new Thickness(4, 3, 4, 3), MinWidth = 380 };
        var ok = new Button { Content = "Tamam", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Vazgeç", IsCancel = true, MinWidth = 80 };
        var window = new Window
        {
            Title = title,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Children =
                {
                    new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                    box,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) =>
        {
            box.Focus();
            int dot = box.Text.LastIndexOf('.');
            int slash = box.Text.LastIndexOf('/');
            box.Select(slash + 1, (dot > slash ? dot : box.Text.Length) - slash - 1);
        };
        return window.ShowDialog() == true ? box.Text : null;
    }
}

/// <summary>Çöp ve işlem geçmişi ("Claude'un son değişiklikleri" süzgeciyle).</summary>
public sealed class TrashHistoryWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly ListBox _trash = new() { BorderThickness = new Thickness(0) };
    private readonly ListBox _history = new() { BorderThickness = new Thickness(0) };
    private readonly CheckBox _onlyClaude = new() { Content = "Yalnız Claude'un değişiklikleri", Margin = new Thickness(0, 0, 0, 6) };

    public TrashHistoryWindow(MainViewModel vm, bool claudeFirst)
    {
        _vm = vm;
        Title = "Çöp ve geçmiş – İplik";
        Width = 760;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var restore = new Button { Content = "Geri yükle", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 8, 0) };
        var forever = new Button { Content = "Kalıcı sil…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 0) };
        restore.Click += (_, _) =>
        {
            if (_trash.SelectedItem is ListBoxItem { Tag: TrashItem item } && _vm.RestoreFromTrash(item))
            {
                Refresh();
            }
        };
        forever.Click += (_, _) =>
        {
            if (_trash.SelectedItem is ListBoxItem { Tag: TrashItem item }
                && MessageBox.Show(this, $"\"{item.OriginalPath}\" kalıcı olarak silinecek. Bu işlem geri alınamaz. Devam edilsin mi?",
                    "Kalıcı sil", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            {
                _vm.DeleteForever(item);
                Refresh();
            }
        };
        var undo = new Button { Content = "Bu işlemi geri al", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        undo.Click += (_, _) =>
        {
            if (_history.SelectedItem is ListBoxItem { Tag: JournalEntry entry })
            {
                _vm.Undo(entry);
                Refresh();
            }
        };
        _onlyClaude.IsChecked = claudeFirst;
        _onlyClaude.Checked += (_, _) => Refresh();
        _onlyClaude.Unchecked += (_, _) => Refresh();

        var trashPanel = new DockPanel { Margin = new Thickness(8) };
        var trashButtons = new StackPanel { Orientation = Orientation.Horizontal, Children = { restore, forever } };
        DockPanel.SetDock(trashButtons, Dock.Bottom);
        trashPanel.Children.Add(trashButtons);
        trashPanel.Children.Add(_trash);

        var historyPanel = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(_onlyClaude, Dock.Top);
        DockPanel.SetDock(undo, Dock.Bottom);
        historyPanel.Children.Add(_onlyClaude);
        historyPanel.Children.Add(undo);
        historyPanel.Children.Add(_history);

        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "Geçmiş", Content = historyPanel });
        tabs.Items.Add(new TabItem { Header = "Çöp", Content = trashPanel });
        Content = tabs;
        Refresh();
    }

    private void Refresh()
    {
        _trash.Items.Clear();
        foreach (var t in _vm.TrashItems())
        {
            _trash.Items.Add(new ListBoxItem
            {
                Tag = t,
                Content = $"{t.OriginalPath}    ·  {t.DeletedUtc.ToLocalTime():dd.MM.yyyy HH:mm}{(t.Source == JournalSources.Claude ? "  · Claude" : string.Empty)}",
            });
        }

        if (_trash.Items.Count == 0)
        {
            _trash.Items.Add(new ListBoxItem { Content = "Çöp boş.", IsEnabled = false });
        }

        _history.Items.Clear();
        foreach (var e in _vm.History(_onlyClaude.IsChecked == true).Take(200))
        {
            string paths = string.Join(", ", e.Changes.Select(c => c.OldPath is not null && c.Path is not null && c.OldPath != c.Path ? $"{c.OldPath} → {c.Path}" : c.Path ?? c.OldPath).Distinct().Take(3));
            string who = e.Source == JournalSources.Claude ? "Claude" : "Siz";
            string state = e.Undone ? "  (geri alındı)" : string.Empty;
            _history.Items.Add(new ListBoxItem
            {
                Tag = e,
                Content = $"{e.TimeUtc.ToLocalTime().ToString("dd.MM HH:mm", CultureInfo.InvariantCulture)}  ·  {who}  ·  {MainViewModel.KindText(e.Kind)}  ·  {paths}{state}",
                IsEnabled = !e.Undone && e.Kind is not (JournalKind.Undo or JournalKind.DeleteForever),
            });
        }

        if (_history.Items.Count == 0)
        {
            _history.Items.Add(new ListBoxItem { Content = "Henüz işlem yok.", IsEnabled = false });
        }
    }
}
