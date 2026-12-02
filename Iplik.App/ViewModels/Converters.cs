using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Iplik.App.ViewModels;

/// <summary>null veya boş dizge → Collapsed, değilse Visible.</summary>
public sealed class NullToCollapsed : IValueConverter
{
    public static readonly NullToCollapsed Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is null || (value is string s && s.Length == 0) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Başlık düzeyine göre sol girinti.</summary>
public sealed class LevelIndent : IValueConverter
{
    public static readonly LevelIndent Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => new Thickness(4 + (Math.Max(1, value is int level ? level : 1) - 1) * 12, 0, 4, 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
