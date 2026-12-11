using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Iplik.Core.Settings;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Iplik.Tests;

/// <summary>
/// Gerçek <c>Iplik.Mcp</c> sürecini başlatıp stdio üzerinden konuşan uçtan uca testler.
/// Sunucu, testin kendi derleme yapılandırmasındaki (<c>bin/Release</c> veya <c>bin/Debug</c>) çıktıdan çalıştırılır.
/// </summary>
public class McpEndToEndTests
{
    private static readonly string[] ReadTools =
        { "baglantilar", "bugunun_notu", "etiketler", "not_listesi", "notlari_ara", "notu_oku", "proje_baglami" };

    private static readonly string[] WriteTools = { "gunluge_ekle", "not_olustur", "nota_ekle" };

    private static readonly string[] EditTools = { "bolum_degistir", "cope_tasi" };

    private static string ServerDll
    {
        get
        {
            string config = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                ? "Release" : "Debug";
            string root = Path.GetFullPath(Path.Combine(TestSupport.FixtureVault, "..", "..", ".."));
            string dll = Path.Combine(root, "Iplik.Mcp", "bin", config, "net8.0", "Iplik.Mcp.dll");
            Assert.True(File.Exists(dll), "Sunucu derlenmemiş: " + dll);
            return dll;
        }
    }

    private sealed class Server : IDisposable
    {
        public Server(bool allowWrite, bool allowEdit = false)
        {
            Vault = new TempVault(copyFixture: true);
            SettingsPath = Path.Combine(Vault.Base, "settings.json");
            LogPath = Path.Combine(Vault.Base, "mcp.log");
            var s = new IplikSettings();
            s.Claude.AllowWrite = allowWrite;
            s.Claude.AllowEdit = allowEdit;
            s.Save(SettingsPath);
        }

        public TempVault Vault { get; }

        public string SettingsPath { get; }

        public string LogPath { get; }

        public List<string> Arguments => new()
        {
            ServerDll, "--kasa", Vault.Root, "--ayarlar", SettingsPath, "--yedek", Vault.BackupDir, "--gunluk", LogPath,
        };

        public Task<McpClient> ConnectAsync(CancellationToken ct)
            => McpClient.CreateAsync(
                new StdioClientTransport(new StdioClientTransportOptions { Name = "iplik", Command = "dotnet", Arguments = Arguments }),
                cancellationToken: ct);

        public void Dispose() => Vault.Dispose();
    }

    private static string Text(CallToolResult r) => string.Concat(r.Content.OfType<TextContentBlock>().Select(b => b.Text));

    private static Dictionary<string, object?> Args(params (string Key, object? Value)[] values)
        => values.ToDictionary(v => v.Key, v => v.Value);

    [Fact]
    public async Task Read_only_server_lists_only_read_tools_and_hides_private_notes()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var server = new Server(allowWrite: false);
        await using var client = await server.ConnectAsync(cts.Token);

        Assert.Equal("iplik", client.ServerInfo?.Name);
        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        Assert.Equal(ReadTools, tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(tools, t => Assert.True(t.ProtocolTool.Annotations?.ReadOnlyHint));
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));

        var search = await client.CallToolAsync("notlari_ara", Args(("sorgu", "çay")), cancellationToken: cts.Token);
        Assert.NotEqual(true, search.IsError);
        Assert.Contains("Kavramlar/Çay.md", Text(search));
        Assert.Contains("değişti:", Text(search)); // Türkçe karakterler stdio'da bozulmadan

        var hidden = await client.CallToolAsync("notu_oku", Args(("yol_veya_ad", "Özel/Şifreler.md")), cancellationToken: cts.Token);
        Assert.True(hidden.IsError);
        Assert.Contains("Not bulunamadı", Text(hidden));
        Assert.DoesNotContain("gizli şeyler", Text(hidden));

        var outside = await client.CallToolAsync("notu_oku", Args(("yol_veya_ad", "../../settings.json")), cancellationToken: cts.Token);
        Assert.True(outside.IsError);
        Assert.Contains("Geçersiz yol", Text(outside));

        bool refused;
        try
        {
            var write = await client.CallToolAsync("not_olustur", Args(("yol", "x.md"), ("icerik", "x")), cancellationToken: cts.Token);
            refused = write.IsError == true;
        }
        catch (ModelContextProtocol.McpException)
        {
            refused = true; // araç yok: protokol hatası
        }

        Assert.True(refused);
        Assert.False(server.Vault.Exists("x.md"));

        string log = File.ReadAllText(server.LogPath);
        Assert.Contains("notlari_ara", log);
        Assert.DoesNotContain("çay", log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Write_enabled_server_creates_and_appends_but_never_overwrites()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var server = new Server(allowWrite: true);
        await using var client = await server.ConnectAsync(cts.Token);

        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        Assert.Equal(ReadTools.Concat(WriteTools).OrderBy(n => n, StringComparer.Ordinal), tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(tools.Where(t => WriteTools.Contains(t.Name)), t => Assert.False(t.ProtocolTool.Annotations?.DestructiveHint ?? true));

        var created = await client.CallToolAsync("not_olustur", Args(("yol", "Projeler/İplik/Oturumlar/Test"), ("icerik", "# Test\n[[Kararlar]]")), cancellationToken: cts.Token);
        Assert.NotEqual(true, created.IsError);
        Assert.Equal("# Test\n[[Kararlar]]", server.Vault.Read("Projeler/İplik/Oturumlar/Test.md"));

        string before = server.Vault.Read("Ana Sayfa.md");
        var overwrite = await client.CallToolAsync("not_olustur", Args(("yol", "Ana Sayfa.md"), ("icerik", "ezildi")), cancellationToken: cts.Token);
        Assert.True(overwrite.IsError);
        Assert.Equal(before, server.Vault.Read("Ana Sayfa.md"));

        var appended = await client.CallToolAsync("nota_ekle", Args(("yol_veya_ad", "Test"), ("icerik", "ek satır")), cancellationToken: cts.Token);
        Assert.NotEqual(true, appended.IsError);
        Assert.Equal("# Test\n[[Kararlar]]\nek satır\n", server.Vault.Read("Projeler/İplik/Oturumlar/Test.md"));

        // Uygulamanın gördüğü işlem günlüğünde kaynak "claude".
        Assert.All(server.Vault.Writer().Journal(), e => Assert.Equal("claude", e.Source));
    }

    [Fact]
    public async Task Edit_tools_are_listed_only_with_both_permissions()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using (var editOnly = new Server(allowWrite: false, allowEdit: true))
        await using (var client = await editOnly.ConnectAsync(cts.Token))
        {
            var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
            Assert.Equal(ReadTools, tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
        }

        using var server = new Server(allowWrite: true, allowEdit: true);
        await using var editClient = await server.ConnectAsync(cts.Token);
        var all = await editClient.ListToolsAsync(cancellationToken: cts.Token);
        Assert.Equal(ReadTools.Concat(WriteTools).Concat(EditTools).OrderBy(n => n, StringComparer.Ordinal), all.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(all.Where(t => EditTools.Contains(t.Name)), t => Assert.True(t.ProtocolTool.Annotations?.DestructiveHint));

        var trashed = await editClient.CallToolAsync("cope_tasi", Args(("yol_veya_ad", "Kavramlar/Çay.md")), cancellationToken: cts.Token);
        Assert.NotEqual(true, trashed.IsError);
        Assert.Contains("Çöpe taşındı", Text(trashed));
        Assert.False(server.Vault.Exists("Kavramlar/Çay.md"));
        Assert.Single(server.Vault.Writer().ListTrash());
    }

    [Fact]
    public async Task Stdout_contains_only_json_rpc_messages()
    {
        using var server = new Server(allowWrite: false);
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardInputEncoding = new UTF8Encoding(false),
        };
        foreach (string a in server.Arguments)
        {
            psi.ArgumentList.Add(a);
        }

        using var process = Process.Start(psi)!;
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            string[] requests =
            {
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
                """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
                """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
                """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"notlari_ara","arguments":{"sorgu":"İSMAİL"}}}""",
            };
            foreach (string r in requests)
            {
                await process.StandardInput.WriteLineAsync(r);
            }

            await process.StandardInput.FlushAsync();

            var lines = new List<string>();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!lines.Any(l => l.Contains("\"id\":3", StringComparison.Ordinal)))
            {
                string? line = await process.StandardOutput.ReadLineAsync(cts.Token);
                Assert.NotNull(line);
                lines.Add(line!);
            }

            foreach (string line in lines)
            {
                using var doc = JsonDocument.Parse(line); // JSON olmayan tek bir satır bile testi düşürür
                Assert.Equal("2.0", doc.RootElement.GetProperty("jsonrpc").GetString());
            }

            using var answer = JsonDocument.Parse(lines.Single(l => l.Contains("\"id\":3", StringComparison.Ordinal)));
            string text = answer.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            Assert.Contains("Kişiler/İsmail.md", text);

            process.StandardInput.Close(); // istemci ayrılınca sunucu kendiliğinden kapanmalı
            using var exitCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(exitCts.Token);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }

        Assert.DoesNotContain("fail", (await stderr).ToLowerInvariant());
    }

    [Fact]
    public async Task Self_test_and_bad_arguments()
    {
        using var server = new Server(allowWrite: true);
        var (code, output, _) = await RunAsync(server.Arguments.Append("--sina"));
        Assert.Equal(0, code);
        Assert.Contains("Notlar: 40 görünür, 2 Claude'a kapalı", output);
        Assert.Contains("Yazma izni: açık", output);
        Assert.Contains("  not_olustur", output);

        var (badCode, badOut, badErr) = await RunAsync(new[] { ServerDll, "--bilinmeyen" });
        Assert.Equal(2, badCode);
        Assert.Equal(string.Empty, badOut);
        Assert.Contains("Bilinmeyen seçenek", badErr);

        var (missingCode, _, missingErr) = await RunAsync(new[] { ServerDll, "--kasa", Path.Combine(server.Vault.Base, "yok"), "--ayarlar", server.SettingsPath });
        Assert.Equal(2, missingCode);
        Assert.Contains("Kasa klasörü bulunamadı", missingErr);
    }

    private static async Task<(int Code, string Out, string Err)> RunAsync(IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await p.WaitForExitAsync(cts.Token);
        return (p.ExitCode, await stdout, await stderr);
    }
}
