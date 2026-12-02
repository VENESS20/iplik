using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using Iplik.Core.Settings;
using Microsoft.Win32;

namespace Iplik.App.Services;

/// <summary>
/// Tam ekran algılama (<c>SHQueryUserNotificationState</c>). Yoklama yapılmaz; yalnız gerektiğinde (kısayol basılınca,
/// dizin yenilemeden önce) sorulur.
/// </summary>
public static class Fullscreen
{
    private enum QueryUserNotificationState
    {
        NotPresent = 1,
        Busy = 2,
        RunningD3DFullScreen = 3,
        PresentationMode = 4,
        AcceptsNotifications = 5,
        QuietTime = 6,
        App = 7,
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QueryUserNotificationState state);

    /// <summary>Tam ekran oyun, sunum veya başka bir tam ekran uygulama ön planda mı?</summary>
    public static bool IsActive()
    {
        try
        {
            return SHQueryUserNotificationState(out var state) == 0
                   && state is QueryUserNotificationState.Busy or QueryUserNotificationState.RunningD3DFullScreen or QueryUserNotificationState.PresentationMode;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }
}

/// <summary>
/// Genel kısayol (<c>RegisterHotKey</c>). Görünmez bir ileti penceresi üzerinden çalışır; boştayken hiçbir iş yapmaz.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int Id = 0x4950; // "IP"
    private readonly HwndSource _source;
    private bool _registered;

    public GlobalHotkey()
    {
        _source = new HwndSource(new HwndSourceParameters("IplikKisayol") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
        _source.AddHook(Hook);
    }

    public event Action? Pressed;

    public HotkeyGesture? Current { get; private set; }

    /// <summary>Kısayolu kaydeder (öncekini bırakır). Başka bir program kullanıyorsa false.</summary>
    public bool Register(HotkeyGesture gesture)
    {
        Unregister();
        uint mods = 0x4000; // MOD_NOREPEAT
        if (gesture.Alt)
        {
            mods |= 0x1;
        }

        if (gesture.Ctrl)
        {
            mods |= 0x2;
        }

        if (gesture.Shift)
        {
            mods |= 0x4;
        }

        if (gesture.Win)
        {
            mods |= 0x8;
        }

        uint vk = VirtualKey(gesture.Key);
        if (vk == 0)
        {
            return false;
        }

        _registered = RegisterHotKey(_source.Handle, Id, mods, vk);
        Current = _registered ? gesture : null;
        return _registered;
    }

    public void Unregister()
    {
        if (_registered)
        {
            UnregisterHotKey(_source.Handle, Id);
            _registered = false;
            Current = null;
        }
    }

    public void Dispose()
    {
        Unregister();
        _source.RemoveHook(Hook);
        _source.Dispose();
    }

    internal static uint VirtualKey(string key)
    {
        if (key.Length == 1 && (char.IsAsciiLetterUpper(key[0]) || char.IsAsciiDigit(key[0])))
        {
            return key[0];
        }

        if (key.Length >= 2 && key[0] == 'F' && int.TryParse(key[1..], out int f) && f is >= 1 and <= 24)
        {
            return (uint)(0x70 + f - 1);
        }

        return key switch
        {
            "Space" => 0x20,
            "Enter" => 0x0D,
            "Tab" => 0x09,
            "Insert" => 0x2D,
            "Delete" => 0x2E,
            "Home" => 0x24,
            "End" => 0x23,
            "PageUp" => 0x21,
            "PageDown" => 0x22,
            "Up" => 0x26,
            "Down" => 0x28,
            "Left" => 0x25,
            "Right" => 0x27,
            "Pause" => 0x13,
            "PrintScreen" => 0x2C,
            "Back" => 0x08,
            _ => 0,
        };
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == Id)
        {
            handled = true;
            Pressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

/// <summary>Windows ile başlat: <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c> (testte başka bir anahtar).</summary>
public sealed class StartupRegistration
{
    public const string DefaultKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "Iplik";

    private readonly string _keyPath;

    public StartupRegistration(string keyPath = DefaultKey) => _keyPath = keyPath;

    public bool IsEnabled(string exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(ValueName) is string value && value.Contains(exePath, StringComparison.OrdinalIgnoreCase);
    }

    public void Set(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);
        if (enabled)
        {
            key.SetValue(ValueName, $"\"{exePath}\" --tepside");
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName);
        }
    }
}

/// <summary>Açık / koyu tema renkleri. Uygulama kaynaklarındaki fırçaları değiştirir.</summary>
public sealed record Palette(
    Color Zemin, Color Panel, Color Cizgi, Color Yazi, Color Soluk, Color Vurgu, Color VurguAcik, Color Iplik, Color Uyari, Color UyariCizgi,
    Color Heading, Color Link, Color Ghost, Color Tag, Color Code, Color CodeBack, Color Dim)
{
    public static readonly Palette Light = new(
        Rgb(0xFAFAF7), Rgb(0xF1F0EB), Rgb(0xDDDAD2), Rgb(0x1F2328), Rgb(0x6B6F76), Rgb(0x1F3A5F), Rgb(0xE3E9F2), Rgb(0xC99A1E), Rgb(0xFFF4CE), Rgb(0xE7C766),
        Rgb(0x1F3A5F), Rgb(0x2563EB), Rgb(0x939AA6), Rgb(0xA16A00), Rgb(0x6B4F8A), Rgb(0xF0EEF4), Rgb(0x8A8F98));

    public static readonly Palette Dark = new(
        Rgb(0x1B1D21), Rgb(0x23262B), Rgb(0x34383F), Rgb(0xE4E6EA), Rgb(0x9AA0A8), Rgb(0x8FB4E8), Rgb(0x2C3644), Rgb(0xE2B33C), Rgb(0x3A3220), Rgb(0x7A6326),
        Rgb(0xA9C7F0), Rgb(0x6EA8FF), Rgb(0x6B717B), Rgb(0xE0A93B), Rgb(0xC6A7E8), Rgb(0x2A2D35), Rgb(0x7C828C));

    /// <summary>"acik", "koyu" veya "sistem" (Windows uygulama teması).</summary>
    public static Palette For(string theme) => theme switch
    {
        "koyu" => Dark,
        "acik" => Light,
        _ => SystemPrefersDark() ? Dark : Light,
    };

    public static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Uygulama kaynaklarına uygular (DynamicResource kullanan her şey güncellenir).</summary>
    public void Apply(System.Windows.ResourceDictionary resources)
    {
        Set("Zemin", Zemin);
        Set("Panel", Panel);
        Set("Cizgi", Cizgi);
        Set("Yazi", Yazi);
        Set("Soluk", Soluk);
        Set("Vurgu", Vurgu);
        Set("VurguAcik", VurguAcik);
        Set("Iplik", Iplik);
        Set("Uyari", Uyari);
        Set("UyariCizgi", UyariCizgi);
        Set("KodZemin", CodeBack);

        void Set(string key, Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            resources[key] = brush;
        }
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
