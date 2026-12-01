using System.Reflection;
using System.Text;
using Iplik.Core.Settings;
using Iplik.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

// ÖNEMLİ: MCP kipinde stdout yalnız MCP iletileri içindir. Her türlü günlük stderr'e veya mcp.log'a gider.
Console.OutputEncoding = new UTF8Encoding(false);

if (!McpOptions.TryParse(args, out var options, out string? error))
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(McpOptions.Usage);
    return 2;
}

string? vaultRoot = options.VaultPath;
if (vaultRoot is null)
{
    var settings = IplikSettings.Load(options.SettingsPath, out _);
    vaultRoot = settings.VaultPath;
}

if (string.IsNullOrWhiteSpace(vaultRoot))
{
    Console.Error.WriteLine("Kasa klasörü bilinmiyor: --kasa <klasör> verin veya İplik'te bir kasa seçin.");
    return 2;
}

VaultService vault;
try
{
    vault = new VaultService(vaultRoot, options.SettingsPath, options.BackupDirectory, new AccessLog(options.LogPath));
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

if (options.SelfTest)
{
    var visible = vault.Visible();
    var all = vault.Current();
    Console.WriteLine($"İplik MCP {ServerInfo.Version}");
    Console.WriteLine($"Kasa: {vault.VaultRoot}");
    Console.WriteLine($"Notlar: {visible.Count} görünür, {all.Count - visible.Count} Claude'a kapalı");
    Console.WriteLine($"Kapalı klasörler: {string.Join(", ", vault.Settings.Claude.HiddenFolders.DefaultIfEmpty("(yok)"))}");
    Console.WriteLine($"Yazma izni: {(vault.AllowWriteAtStartup ? "açık" : "kapalı")}");
    Console.WriteLine("Araçlar:");
    foreach (string name in ServerInfo.ToolNames(vault.AllowWriteAtStartup))
    {
        Console.WriteLine("  " + name);
    }

    return 0;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = Array.Empty<string>(),
    ContentRootPath = AppContext.BaseDirectory,
    DisableDefaults = true,
});
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(vault);

var mcp = builder.Services
    .AddMcpServer(o =>
    {
        o.ServerInfo = new Implementation { Name = "iplik", Title = "İplik", Version = ServerInfo.Version };
        o.ServerInstructions = ServerInfo.Instructions(vault.AllowWriteAtStartup);
    })
    .WithStdioServerTransport()
    .WithTools<IplikReadTools>();
if (vault.AllowWriteAtStartup)
{
    mcp.WithTools<IplikWriteTools>();
}

await builder.Build().RunAsync();
return 0;

namespace Iplik.Mcp
{
    internal static class ServerInfo
    {
        public static string Version
            => typeof(ServerInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0";

        public static IEnumerable<string> ToolNames(bool includeWrite)
        {
            var types = includeWrite ? new[] { typeof(IplikReadTools), typeof(IplikWriteTools) } : new[] { typeof(IplikReadTools) };
            return types.SelectMany(t => t.GetMethods())
                .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
                .Where(n => n is not null)
                .Select(n => n!);
        }

        public static string Instructions(bool canWrite)
            => "İplik, kullanıcının yerel Markdown not kasasıdır. Notlar [[Not adı]] bağlantılarıyla birbirine bağlıdır. " +
               "Bir projede çalışmaya başlarken proje_baglami ile bağlamı topla; ayrıntı için notlari_ara ve notu_oku kullan. " +
               "Bazı notlar kullanıcı tarafından Claude'a kapatılmıştır; bulunamayan bir notun gizli olabileceğini tahmin etmeye veya aramaya çalışma. " +
               (canWrite
                   ? "Yazma araçları açık: oturum sonunda yapılanları Projeler/<proje>/Oturumlar/ altına not_olustur ile veya gunluge_ekle ile kısaca kaydedebilirsin. Var olan metni değiştirmek veya silmek mümkün değildir."
                   : "Yazma araçları kapalı; yalnız okuyabilirsin.");
    }
}
