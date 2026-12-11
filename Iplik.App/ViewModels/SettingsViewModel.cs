using System.Diagnostics;
using System.Globalization;
using System.Text;
using Iplik.App.Infrastructure;
using Iplik.Core.Paths;
using Iplik.Core.Settings;

namespace Iplik.App.ViewModels;

/// <summary>
/// Ayarlar penceresi. Ayarların bir kopyası üzerinde çalışır; <see cref="TryApply"/> doğrular, asıl nesneye yazar
/// ve dosyaya kaydeder. Claude sekmesi kurulum komutlarını gösterir; uygulama Claude'un ayar dosyalarına DOKUNMAZ.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private string? _error;
    private string _testOutput = string.Empty;
    private bool _claudeAllowWrite;

    public SettingsViewModel(IplikSettings source, string vaultRoot, string? mcpExePath)
    {
        VaultRoot = vaultRoot;
        McpExePath = mcpExePath;
        Theme = source.Theme;
        FontFamily = source.FontFamily;
        FontSize = source.FontSize.ToString(CultureInfo.InvariantCulture);
        MaxLineWidth = source.MaxLineWidth.ToString(CultureInfo.InvariantCulture);
        DailyFolder = source.DailyFolder;
        DailyFormat = source.DailyFormat;
        DailyTemplate = source.DailyTemplate ?? string.Empty;
        TemplatesFolder = source.TemplatesFolder;
        ProjectsFolder = source.ProjectsFolder;
        CaptureToInbox = source.CaptureTarget == "gelen-kutusu";
        InboxNote = source.InboxNote;
        CaptureHotkey = source.CaptureHotkey;
        TrashRetentionDays = source.TrashRetentionDays.ToString(CultureInfo.InvariantCulture);
        CloseToTray = source.CloseToTray;
        StartWithWindows = source.StartWithWindows;
        FullscreenNotify = source.FullscreenNotify;
        SoftwareRendering = source.SoftwareRendering;
        LivePreview = source.LivePreview;
        _claudeAllowWrite = source.Claude.AllowWrite;
        ClaudeAllowEdit = source.Claude.AllowEdit;
        ClaudeHiddenFolders = string.Join(Environment.NewLine, source.Claude.HiddenFolders);
    }

    public string VaultRoot { get; }

    public string? McpExePath { get; }

    public IReadOnlyList<string> Themes { get; } = new[] { "sistem", "acik", "koyu" };

    public string Theme { get; set; }

    public string FontFamily { get; set; }

    public string FontSize { get; set; }

    public string MaxLineWidth { get; set; }

    public string DailyFolder { get; set; }

    public string DailyFormat { get; set; }

    public string DailyTemplate { get; set; }

    public string TemplatesFolder { get; set; }

    public string ProjectsFolder { get; set; }

    public bool CaptureToInbox { get; set; }

    public string InboxNote { get; set; }

    public string CaptureHotkey { get; set; }

    public string TrashRetentionDays { get; set; }

    public bool CloseToTray { get; set; }

    public bool StartWithWindows { get; set; }

    public bool FullscreenNotify { get; set; }

    public bool SoftwareRendering { get; set; }

    public bool LivePreview { get; set; }

    public bool ClaudeAllowWrite
    {
        get => _claudeAllowWrite;
        set => Set(ref _claudeAllowWrite, value);
    }

    /// <summary>Claude var olan notları değiştirebilsin / çöpe taşıyabilsin. Yalnız <see cref="ClaudeAllowWrite"/> açıkken etkili.</summary>
    public bool ClaudeAllowEdit { get; set; }

    /// <summary>Satır başına bir klasör.</summary>
    public string ClaudeHiddenFolders { get; set; }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public string TestOutput
    {
        get => _testOutput;
        private set => Set(ref _testOutput, value);
    }

    public string ExeDisplay => McpExePath ?? "<Iplik.Mcp.exe yolu> (önce 'dotnet build -c Release' ile derleyin)";

    public string ClaudeCodeCommand
        => $"claude mcp add --scope user iplik -- \"{ExeDisplay}\" --kasa \"{VaultRoot}\"";

    public string ClaudeDesktopJson
    {
        get
        {
            string Esc(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"mcpServers\": {");
            sb.AppendLine("    \"iplik\": {");
            sb.AppendLine($"      \"command\": \"{Esc(ExeDisplay)}\",");
            sb.AppendLine($"      \"args\": [\"--kasa\", \"{Esc(VaultRoot)}\"]");
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.Append('}');
            return sb.ToString();
        }
    }

    /// <summary>Doğrular ve <paramref name="target"/>'a yazar. Hata varsa false ve <see cref="Error"/> dolu; hedef değişmez.</summary>
    public bool TryApply(IplikSettings target)
    {
        var errors = new List<string>();
        if (!double.TryParse(FontSize.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double fontSize) || fontSize is < 9 or > 40)
        {
            errors.Add("Yazı boyutu 9 ile 40 arasında olmalı.");
        }

        if (!double.TryParse(MaxLineWidth.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double width) || width is < 0 or > 4000)
        {
            errors.Add("Satır genişliği 0 (sınırsız) ile 4000 arasında olmalı.");
        }

        if (!int.TryParse(TrashRetentionDays, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) || days is < 1 or > 3650)
        {
            errors.Add("Çöp saklama süresi 1 ile 3650 gün arasında olmalı.");
        }

        if (!HotkeyGesture.TryParse(CaptureHotkey, out var hotkey))
        {
            errors.Add("Kısayol geçersiz. Örnek: Ctrl+Alt+I (en az bir Ctrl/Alt/Win tuşu ve bir harf, rakam veya F tuşu).");
        }

        CheckFolder(DailyFolder, "Günlük klasörü", allowEmpty: true);
        CheckFolder(TemplatesFolder, "Şablon klasörü", allowEmpty: false);
        CheckFolder(ProjectsFolder, "Proje klasörü", allowEmpty: false);
        if (!string.IsNullOrWhiteSpace(DailyTemplate) && VaultPaths.Validate(VaultPaths.EnsureNoteExtension(DailyTemplate), true, out _) != PathError.None)
        {
            errors.Add("Günlük şablonu geçerli bir not yolu olmalı.");
        }

        if (VaultPaths.Validate(VaultPaths.EnsureNoteExtension(InboxNote), true, out string inbox) != PathError.None)
        {
            errors.Add("Gelen kutusu geçerli bir not yolu olmalı.");
        }

        try
        {
            string sample = new DateTime(2026, 12, 2).ToString(DailyFormat, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(DailyFormat)
                || sample.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0
                || VaultPaths.Validate(sample + Iplik.Core.Vault.VaultPath.NoteExtension, true, out _) != PathError.None)
            {
                errors.Add("Günlük not biçimi dosya adında kullanılamayan karakter üretiyor (örn. yyyy-MM-dd kullanın).");
            }
        }
        catch (FormatException)
        {
            errors.Add("Günlük not biçimi geçersiz.");
        }

        if (errors.Count > 0)
        {
            Error = string.Join(Environment.NewLine, errors);
            return false;
        }

        target.Theme = Theme;
        target.FontFamily = FontFamily;
        target.FontSize = fontSize;
        target.MaxLineWidth = width;
        target.DailyFolder = DailyFolder.Trim();
        target.DailyFormat = DailyFormat;
        target.DailyTemplate = string.IsNullOrWhiteSpace(DailyTemplate) ? null : VaultPaths.EnsureNoteExtension(DailyTemplate.Trim());
        target.TemplatesFolder = TemplatesFolder;
        target.ProjectsFolder = ProjectsFolder;
        target.CaptureTarget = CaptureToInbox ? "gelen-kutusu" : "gunluk";
        target.InboxNote = inbox;
        target.CaptureHotkey = hotkey!.ToString();
        target.TrashRetentionDays = days;
        target.CloseToTray = CloseToTray;
        target.StartWithWindows = StartWithWindows;
        target.FullscreenNotify = FullscreenNotify;
        target.SoftwareRendering = SoftwareRendering;
        target.LivePreview = LivePreview;
        target.Claude.AllowWrite = ClaudeAllowWrite;
        target.Claude.AllowEdit = ClaudeAllowEdit;
        target.Claude.HiddenFolders = ClaudeHiddenFolders
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        target.Normalize();
        Error = null;
        return true;

        void CheckFolder(string value, string what, bool allowEmpty)
        {
            if (allowEmpty && string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            if (VaultPaths.Validate(value, requireNoteExtension: false, out _) != PathError.None)
            {
                errors.Add($"{what} kasa içinde geçerli bir klasör olmalı.");
            }
        }
    }

    /// <summary>MCP sunucusunu <c>--sina</c> ile çalıştırıp çıktısını gösterir.</summary>
    public async Task TestConnectionAsync()
    {
        if (McpExePath is null)
        {
            TestOutput = "Iplik.Mcp.exe bulunamadı. Önce çözümü derleyin: dotnet build -c Release";
            return;
        }

        TestOutput = "Sınanıyor…";
        try
        {
            var psi = new ProcessStartInfo(McpExePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
            };
            psi.ArgumentList.Add("--kasa");
            psi.ArgumentList.Add(VaultRoot);
            psi.ArgumentList.Add("--sina");
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await p.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    p.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                throw;
            }

            TestOutput = p.ExitCode == 0 ? await output : "Hata: " + await error;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OperationCanceledException or IOException)
        {
            TestOutput = "Çalıştırılamadı: " + ex.Message;
        }
    }

    /// <summary>MCP sunucusunun yolu: uygulamanın yanında veya geliştirme düzeninde (repo/Iplik.Mcp/bin/...).</summary>
    public static string? FindMcpExe()
    {
        string baseDir = AppContext.BaseDirectory;
        string beside = Path.Combine(baseDir, "Iplik.Mcp.exe");
        if (File.Exists(beside))
        {
            return beside;
        }

        var dir = new DirectoryInfo(baseDir);
        for (int i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
        {
            foreach (string config in new[] { "Release", "Debug" })
            {
                string candidate = Path.Combine(dir.FullName, "Iplik.Mcp", "bin", config, "net8.0", "Iplik.Mcp.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
