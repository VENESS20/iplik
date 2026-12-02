using System.Security.Cryptography;
using System.Text;
using Iplik.Core.Text;

namespace Iplik.App.Services;

/// <summary>
/// Uygulamanın kasa dışındaki dosyaları. Geliştirme ve testte <c>IPLIK_DATA_DIRECTORY</c> ortam değişkeni ile
/// tek bir klasöre yönlendirilebilir (gerçek %AppData% / %LocalAppData% kullanılmaz).
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string roamingDir, string localDir)
    {
        RoamingDir = roamingDir;
        LocalDir = localDir;
    }

    public static AppPaths Default()
    {
        string? overrideDir = Environment.GetEnvironmentVariable("IPLIK_DATA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            return new AppPaths(Path.Combine(overrideDir, "roaming"), Path.Combine(overrideDir, "local"));
        }

        return new AppPaths(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Iplik"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Iplik"));
    }

    public string RoamingDir { get; }

    public string LocalDir { get; }

    public string SettingsFile => Path.Combine(RoamingDir, "settings.json");

    public string BackupDir => Path.Combine(LocalDir, "yedek");

    public string ErrorLog => Path.Combine(LocalDir, "hata.log");

    public bool IsDefaultLocation => Environment.GetEnvironmentVariable("IPLIK_DATA_DIRECTORY") is null;

    /// <summary>Kasaya özel dizin önbelleği dosyası.</summary>
    public string CacheFileFor(string vaultRoot)
    {
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TurkishText.FoldCase(Path.GetFullPath(vaultRoot)))))[..16];
        return Path.Combine(LocalDir, "dizin", key + ".bin");
    }
}

/// <summary>
/// <c>hata.log</c>: yalnız istisna türü, iletisi ve yığın. Not içeriği ASLA yazılmaz.
/// </summary>
public static class ErrorLog
{
    private static readonly object Gate = new();

    public static string? Path { get; set; }

    public static void Write(string where, Exception ex)
    {
        if (Path is null)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.AppendAllText(Path, $"{DateTime.UtcNow:O}\t{where}\t{ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex.StackTrace}{Environment.NewLine}{Environment.NewLine}");
            }
        }
        catch (Exception logEx) when (logEx is IOException or UnauthorizedAccessException)
        {
            // Günlük yazılamıyorsa yapılacak bir şey yok.
        }
    }
}
