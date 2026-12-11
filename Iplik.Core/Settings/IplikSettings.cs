using System.Text.Json;
using System.Text.Json.Serialization;
using Iplik.Core.Index;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.Core.Settings;

/// <summary>Genel kısayol: en az bir Ctrl/Alt/Win + bir tuş. Örn. <c>Ctrl+Alt+I</c>.</summary>
public sealed record HotkeyGesture(bool Ctrl, bool Alt, bool Shift, bool Win, string Key)
{
    private static readonly HashSet<string> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Space", "Enter", "Tab", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
        "Up", "Down", "Left", "Right", "Pause", "PrintScreen", "Back",
    };

    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        bool ctrl = false, alt = false, shift = false, win = false;
        string? key = null;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            string folded = TurkishText.Fold(part);
            bool last = i == parts.Length - 1;
            switch (folded)
            {
                case "ctrl" or "control" when !last:
                    if (ctrl) return false;
                    ctrl = true;
                    break;
                case "alt" when !last:
                    if (alt) return false;
                    alt = true;
                    break;
                case "shift" when !last:
                    if (shift) return false;
                    shift = true;
                    break;
                case "win" or "windows" when !last:
                    if (win) return false;
                    win = true;
                    break;
                default:
                    if (!last)
                    {
                        return false;
                    }

                    key = NormalizeKey(part);
                    break;
            }
        }

        if (key is null || !(ctrl || alt || win))
        {
            return false;
        }

        gesture = new HotkeyGesture(ctrl, alt, shift, win, key);
        return true;
    }

    private static string? NormalizeKey(string part)
    {
        if (part.Length == 1 && (part[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'))
        {
            return part.ToUpperInvariant();
        }

        if ((part.StartsWith('F') || part.StartsWith('f')) && int.TryParse(part[1..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int f) && f is >= 1 and <= 24)
        {
            return "F" + f.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return NamedKeys.FirstOrDefault(k => string.Equals(k, part, StringComparison.OrdinalIgnoreCase));
    }

    public override string ToString()
        => string.Join('+', new[] { Ctrl ? "Ctrl" : null, Alt ? "Alt" : null, Shift ? "Shift" : null, Win ? "Win" : null, Key }.Where(s => s is not null));
}

public sealed class ClaudeSettings
{
    /// <summary>Claude not yazabilsin mi (yazma araçları yalnız açıkken listelenir). Varsayılan KAPALI.</summary>
    public bool AllowWrite { get; set; }

    /// <summary>
    /// Claude var olan notların bölümlerini değiştirebilsin ve notları uygulamanın çöpüne taşıyabilsin mi.
    /// Yalnız <see cref="AllowWrite"/> da açıkken etkilidir. Varsayılan KAPALI. Kalıcı silme Claude'a hiçbir zaman açılmaz.
    /// </summary>
    public bool AllowEdit { get; set; }

    /// <summary>Düzenleme araçları gerçekten kullanılabilir mi (iki izin de açık).</summary>
    [JsonIgnore]
    public bool CanEdit => AllowWrite && AllowEdit;

    /// <summary>Claude'a kapalı klasörler (alt klasörler dahil).</summary>
    public List<string> HiddenFolders { get; set; } = new() { "Özel" };

    public ClaudeVisibility ToVisibility() => new(HiddenFolders);
}

/// <summary>
/// Uygulama ayarları (<c>%AppData%\Iplik\settings.json</c>). <see cref="Load"/> her zaman geçerli bir nesne döndürür:
/// dosya yoksa varsayılanlar, bozuksa varsayılanlar + uyarı. Değerler <see cref="Normalize"/> ile sınırlanır.
/// </summary>
public sealed class IplikSettings
{
    public const string DefaultCaptureHotkey = "Ctrl+Alt+I";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string? VaultPath { get; set; }

    /// <summary>"sistem", "acik" veya "koyu".</summary>
    public string Theme { get; set; } = "sistem";

    public string FontFamily { get; set; } = "Segoe UI";

    public double FontSize { get; set; } = 15;

    /// <summary>Düzenleyici satır genişliği sınırı (DIP); 0 = sınırsız.</summary>
    public double MaxLineWidth { get; set; } = 760;

    public string DailyFolder { get; set; } = "Günlük";

    public string DailyFormat { get; set; } = "yyyy-MM-dd";

    public string? DailyTemplate { get; set; }

    public string TemplatesFolder { get; set; } = "Şablonlar";

    public string ProjectsFolder { get; set; } = "Projeler";

    /// <summary>"gunluk" (bugünün notu) veya "gelen-kutusu".</summary>
    public string CaptureTarget { get; set; } = "gunluk";

    public string InboxNote { get; set; } = "Gelen Kutusu.md";

    public string CaptureHotkey { get; set; } = DefaultCaptureHotkey;

    public int TrashRetentionDays { get; set; } = 30;

    public bool CloseToTray { get; set; } = true;

    public bool StartWithWindows { get; set; }

    /// <summary>Tam ekran oyun sırasında hızlı yakalama yerine tepside bildirim göster.</summary>
    public bool FullscreenNotify { get; set; } = true;

    /// <summary>
    /// Düşük bellek kipi: WPF ekran kartı yerine yazılımla çizer (~95 MB daha az bellek, çizimde biraz daha fazla
    /// işlemci). Uygulama yeniden başlatılınca etkili olur.
    /// </summary>
    public bool SoftwareRendering { get; set; }

    /// <summary>
    /// Canlı önizleme (Obsidian gibi): Markdown işaretleri (##, **, [[ ]]…) yalnız imlecin olduğu satırda görünür.
    /// </summary>
    public bool LivePreview { get; set; } = true;

    public ClaudeSettings Claude { get; set; } = new();

    /// <summary>Ayarları yükler. Uyarı varsa (bozuk dosya, düzeltilen değer) <paramref name="warning"/> doludur.</summary>
    public static IplikSettings Load(string path, out string? warning)
    {
        warning = null;
        IplikSettings settings;
        try
        {
            settings = File.Exists(path)
                ? JsonSerializer.Deserialize<IplikSettings>(Writing.FileOps.WithoutBom(File.ReadAllBytes(path)), Json) ?? new IplikSettings()
                : new IplikSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            warning = "Ayar dosyası okunamadı, varsayılanlar kullanılıyor: " + ex.Message;
            settings = new IplikSettings();
        }

        var fixes = settings.Normalize();
        if (fixes.Count > 0)
        {
            warning = string.Join(" ", new[] { warning }.Concat(fixes).Where(s => s is not null));
        }

        return settings;
    }

    public void Save(string path)
    {
        Normalize();
        FileOps.WriteAtomic(Path.GetFullPath(path), JsonSerializer.SerializeToUtf8Bytes(this, Json));
    }

    /// <summary>Geçersiz değerleri düzeltir; yapılan düzeltmelerin açıklamasını döndürür.</summary>
    public IReadOnlyList<string> Normalize()
    {
        var fixes = new List<string>();
        Theme = TurkishText.Fold(Theme) is "acik" or "koyu" or "sistem" ? TurkishText.Fold(Theme) : Fix("tema", "sistem");
        if (string.IsNullOrWhiteSpace(FontFamily))
        {
            FontFamily = Fix("yazı tipi", "Segoe UI");
        }

        if (double.IsNaN(FontSize) || FontSize < 9 || FontSize > 40)
        {
            FontSize = Fix("yazı boyutu", double.IsNaN(FontSize) ? 15 : Math.Clamp(FontSize, 9, 40));
        }

        if (double.IsNaN(MaxLineWidth) || MaxLineWidth < 0 || MaxLineWidth > 4000)
        {
            MaxLineWidth = Fix("satır genişliği", 760d);
        }

        // Boş günlük klasörü geçerlidir: günlük notlar kasa kökünde durur.
        DailyFolder = DailyFolder is not null && DailyFolder.Trim().Length == 0 ? string.Empty : CleanFolder(DailyFolder, "Günlük", "günlük klasörü");
        TemplatesFolder = CleanFolder(TemplatesFolder, "Şablonlar", "şablon klasörü");
        ProjectsFolder = CleanFolder(ProjectsFolder, "Projeler", "proje klasörü");

        try
        {
            string sample = new DateTime(2026, 12, 1).ToString(DailyFormat, System.Globalization.CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(DailyFormat)
                || sample.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0
                || Paths.VaultPaths.Validate(sample + Vault.VaultPath.NoteExtension, requireNoteExtension: true, out _) != Paths.PathError.None)
            {
                DailyFormat = Fix("günlük not biçimi", "yyyy-MM-dd");
            }
        }
        catch (FormatException)
        {
            DailyFormat = Fix("günlük not biçimi", "yyyy-MM-dd");
        }

        string target = TurkishText.Fold(CaptureTarget);
        CaptureTarget = target is "gelen-kutusu" or "gunluk" ? target : Fix("yakalama hedefi", "gunluk");
        if (Paths.VaultPaths.Validate(InboxNote, requireNoteExtension: true, out string inbox) != Paths.PathError.None)
        {
            InboxNote = Fix("gelen kutusu notu", "Gelen Kutusu.md");
        }
        else
        {
            InboxNote = inbox;
        }

        if (!HotkeyGesture.TryParse(CaptureHotkey, out var hk))
        {
            CaptureHotkey = Fix("hızlı yakalama kısayolu", DefaultCaptureHotkey);
        }
        else
        {
            CaptureHotkey = hk!.ToString();
        }

        if (TrashRetentionDays is < 1 or > 3650)
        {
            TrashRetentionDays = Fix("çöp saklama günü", Math.Clamp(TrashRetentionDays, 1, 3650));
        }

        Claude ??= new ClaudeSettings();
        Claude.HiddenFolders = (Claude.HiddenFolders ?? new List<string>())
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => Vault.VaultPath.Normalize(f).TrimEnd('/'))
            .Where(f => f.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return fixes;

        T Fix<T>(string what, T value)
        {
            fixes.Add($"Geçersiz {what} düzeltildi.");
            return value;
        }

        string CleanFolder(string? folder, string fallback, string what)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return Fix(what, fallback);
            }

            var error = Paths.VaultPaths.Validate(folder, requireNoteExtension: false, out string rel);
            return error == Paths.PathError.None ? rel : Fix(what, fallback);
        }
    }
}
