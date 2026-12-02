using System.Windows;
using Iplik.App.ViewModels;

namespace Iplik.App.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private readonly Func<SettingsViewModel, bool> _apply;
    private readonly Action _changeVault;

    /// <param name="apply">Doğrulayıp uygular; başarılıysa pencere kapanır.</param>
    public SettingsWindow(SettingsViewModel vm, Func<SettingsViewModel, bool> apply, Action changeVault)
    {
        InitializeComponent();
        _vm = vm;
        _apply = apply;
        _changeVault = changeVault;
        DataContext = vm;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_apply(_vm))
        {
            DialogResult = true;
        }
    }

    private void OnChangeVault(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        _changeVault();
    }

    private void OnCopyCommand(object sender, RoutedEventArgs e) => Copy(_vm.ClaudeCodeCommand);

    private void OnCopyJson(object sender, RoutedEventArgs e) => Copy(_vm.ClaudeDesktopJson);

    private async void OnTest(object sender, RoutedEventArgs e)
    {
        try
        {
            await _vm.TestConnectionAsync();
        }
        catch (Exception ex)
        {
            Services.ErrorLog.Write("bağlantı sınama", ex);
        }
    }

    private static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Pano başka bir programca kilitli olabilir.
        }
    }
}
