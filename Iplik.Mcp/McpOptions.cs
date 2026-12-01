namespace Iplik.Mcp;

/// <summary>Komut satırı seçenekleri. Kasa yolu verilmezse ayar dosyasındaki <c>VaultPath</c> kullanılır.</summary>
public sealed class McpOptions
{
    public string? VaultPath { get; init; }

    public string SettingsPath { get; init; } = DefaultSettingsPath;

    public string BackupDirectory { get; init; } = Path.Combine(LocalData, "yedek");

    public string LogPath { get; init; } = Path.Combine(LocalData, "mcp.log");

    /// <summary><c>--sina</c>: MCP başlatmadan araç listesini ve kasa özetini yazdırıp çıkar.</summary>
    public bool SelfTest { get; init; }

    public static string DefaultSettingsPath
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Iplik", "settings.json");

    private static string LocalData
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Iplik");

    public const string Usage =
        "Kullanım: Iplik.Mcp.exe [--kasa <klasör>] [--ayarlar <settings.json>] [--yedek <klasör>] [--gunluk <mcp.log>] [--sina]";

    public static bool TryParse(string[] args, out McpOptions options, out string? error)
    {
        string? vault = null, settings = null, backup = null, log = null;
        bool test = false;
        string? problem = null;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next()
            {
                if (i + 1 >= args.Length)
                {
                    problem = $"{a} için değer eksik.";
                    return null;
                }

                return args[++i];
            }

            switch (a.ToLowerInvariant())
            {
                case "--kasa" or "--vault":
                    vault = Next();
                    break;
                case "--ayarlar" or "--settings":
                    settings = Next();
                    break;
                case "--yedek" or "--backup":
                    backup = Next();
                    break;
                case "--gunluk" or "--log":
                    log = Next();
                    break;
                case "--sina" or "--test":
                    test = true;
                    break;
                default:
                    problem = $"Bilinmeyen seçenek: {a}";
                    break;
            }

            if (problem is not null)
            {
                options = new McpOptions();
                error = problem;
                return false;
            }
        }

        error = null;

        options = new McpOptions
        {
            VaultPath = vault,
            SettingsPath = settings ?? DefaultSettingsPath,
            BackupDirectory = backup ?? Path.Combine(LocalData, "yedek"),
            LogPath = log ?? Path.Combine(LocalData, "mcp.log"),
            SelfTest = test,
        };
        return true;
    }
}
