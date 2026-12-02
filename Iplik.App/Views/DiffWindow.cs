using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Iplik.App.Editing;

namespace Iplik.App.Views;

/// <summary>Diskteki sürüm ile benim sürümüm arasındaki satır farkı (salt okunur).</summary>
public sealed class DiffWindow : Window
{
    public DiffWindow(string title, IReadOnlyList<DiffLine> lines)
    {
        Title = $"Fark: {title} (− diskteki, + benimki)";
        Width = 820;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var list = new ListBox
        {
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            BorderThickness = new Thickness(0),
        };
        VirtualizingPanel.SetIsVirtualizing(list, true);
        foreach (var line in lines)
        {
            var (prefix, back) = line.Kind switch
            {
                DiffKind.Added => ("+ ", Color.FromRgb(0xE6, 0xF4, 0xEA)),
                DiffKind.Removed => ("− ", Color.FromRgb(0xFD, 0xEC, 0xEC)),
                _ => ("  ", Colors.Transparent),
            };
            list.Items.Add(new TextBlock { Text = prefix + line.Text, Background = new SolidColorBrush(back), Padding = new Thickness(4, 0, 4, 0) });
        }

        Content = list;
    }
}
