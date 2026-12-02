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
    // Obsidian'a yakın: nötr gri zeminler, tek bir mor vurgu rengi (bağlantı, etiket, seçili öğe).
    public static readonly Palette Light = new(
        Rgb(0xFFFFFF), Rgb(0xF6F6F6), Rgb(0xE3E3E3), Rgb(0x222222), Rgb(0x6E6E6E), Rgb(0x705DCF), Rgb(0xECE9FA), Rgb(0x8A5CF5), Rgb(0xFFF4CE), Rgb(0xE7C766),
        Rgb(0x1A1A1A), Rgb(0x705DCF), Rgb(0xA9A3C9), Rgb(0x705DCF), Rgb(0xB0476A), Rgb(0xF4F2F7), Rgb(0x8A8A8A));

    public static readonly Palette Dark = new(
        Rgb(0x1E1E1E), Rgb(0x262626), Rgb(0x363636), Rgb(0xDCDDDE), Rgb(0x999999), Rgb(0xA88BFA), Rgb(0x2F2B3D), Rgb(0x9D85F7), Rgb(0x3A3220), Rgb(0x7A6326),
        Rgb(0xEDEDED), Rgb(0xA88BFA), Rgb(0x7D7896), Rgb(0xA88BFA), Rgb(0xE3A08A), Rgb(0x2A2A2A), Rgb(0x8A8A8A));

    public bool IsDark => ReferenceEquals(this, Dark);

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
        Set("EtiketZemin", Color.FromArgb(0x24, Vurgu.R, Vurgu.G, Vurgu.B));

        // Ağaç ve metin kutusu seçimleri Windows mavisi yerine temanın vurgu rengini kullansın.
        SetKey(System.Windows.SystemColors.HighlightBrushKey, Color.FromArgb(0x50, Vurgu.R, Vurgu.G, Vurgu.B));
        SetKey(System.Windows.SystemColors.InactiveSelectionHighlightBrushKey, Color.FromArgb(0x30, Vurgu.R, Vurgu.G, Vurgu.B));
        SetKey(System.Windows.SystemColors.HighlightTextBrushKey, Yazi);
        SetKey(System.Windows.SystemColors.InactiveSelectionHighlightTextBrushKey, Yazi);

        void SetKey(object key, Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            resources[key] = brush;
        }

        void Set(string key, Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            resources[key] = brush;
        }
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}

/// <summary>Windows 10 (20H1+) / 11 başlık çubuğunu koyu veya açık yapar. Desteklenmeyen sürümde sessizce hiçbir şey yapmaz.</summary>
public static class TitleBar
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    public static void Apply(System.Windows.Window window, bool dark)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int value = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
