using System.ComponentModel;
using System.Globalization;
using Iplik.Core.Paths;
using Iplik.Core.Writing;
using ModelContextProtocol.Server;

namespace Iplik.Mcp;

/// <summary>
/// Claude için yazma araçları. Yalnız ayarlarda "Claude not yazabilsin" açıksa sunucuya eklenir ve her çağrıda
/// izin yeniden denetlenir. Silme, yeniden adlandırma, taşıma ve üzerine yazma aracı YOKTUR. Her yazma
/// <see cref="VaultWriter"/> üzerinden (kaynak: claude) geçer ve uygulamadan geri alınabilir.
/// </summary>
[McpServerToolType]
public sealed class IplikWriteTools
{
    public const int MaxContent = 100_000;

    /// <summary>Gizli ve var olan yollar için aynı ileti: gizli notların varlığı sızmaz.</summary>
    internal const string CannotCreate = "Bu yolda zaten bir not var veya bu yola yazılamaz.";

    private readonly VaultService _vault;
    private readonly IplikReadTools _read;

    public IplikWriteTools(VaultService vault)
    {
        _vault = vault;
        _read = new IplikReadTools(vault);
    }

    [McpServerTool(Name = "not_olustur", Title = "Not oluştur", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Yeni bir not oluşturur. Var olan bir notun üzerine ASLA yazmaz (hata döner). Yol kasaya göredir, " +
                 "'.md' yoksa eklenir, klasörler gerekirse oluşturulur. Bağlantılar için [[Not adı]] sözdizimini kullan.")]
    public string Create(
        [Description("Kasaya göreli yol, örn. 'Projeler/İplik/Oturumlar/2026-12-01 MCP.md'")] string yol,
        [Description("Markdown içerik")] string icerik)
    {
        EnsureAllowed("not_olustur", yol);
        CheckContent("not_olustur", yol, icerik);
        var error = VaultPaths.Validate(VaultPaths.EnsureNoteExtension(yol ?? string.Empty), requireNoteExtension: true, out string rel);
        if (error != PathError.None)
        {
            throw _read.Fail("not_olustur", yol, $"Geçersiz yol ({error}).");
        }

        if (_vault.Visibility.IsHiddenPath(rel) || _vault.Current().TryGet(rel) is not null)
        {
            throw _read.Fail("not_olustur", rel, CannotCreate);
        }

        var result = _vault.Writer.Create(rel, icerik);
        return Report("not_olustur", result, $"Oluşturuldu: {result.Path}");
    }

    [McpServerTool(Name = "nota_ekle", Title = "Nota ekle", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Var olan bir notun sonuna, ya da verilen başlığın bölümünün sonuna metin ekler. Var olan metni " +
                 "değiştirmez veya silmez. Not yolla ya da adla verilebilir.")]
    public string Append(
        [Description("Kasaya göreli yol veya not adı")] string yol_veya_ad,
        [Description("Eklenecek Markdown metin")] string icerik,
        [Description("İsteğe bağlı: bu başlığın bölümünün sonuna ekle")] string? baslik = null)
    {
        EnsureAllowed("nota_ekle", yol_veya_ad);
        CheckContent("nota_ekle", yol_veya_ad, icerik);
        var note = _read.FindNote(_vault.Visible(), yol_veya_ad, "nota_ekle");
        var result = _vault.Writer.Append(note.Path, icerik, baslik);
        return Report("nota_ekle", result, $"Eklendi: {result.Path}");
    }

    [McpServerTool(Name = "gunluge_ekle", Title = "Günlüğe ekle", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Bugünün günlük notuna '- SS:dd (Claude) metin' satırı ekler. Not yoksa şablondan oluşturur. " +
                 "Bir oturumda yapılanları kısaca kaydetmek için kullan.")]
    public string AppendToday([Description("Tek satırlık özet")] string icerik)
    {
        string path = _vault.TodayPath();
        EnsureAllowed("gunluge_ekle", path);
        CheckContent("gunluge_ekle", path, icerik);
        if (_vault.Visibility.IsHiddenPath(path))
        {
            throw _read.Fail("gunluge_ekle", path, CannotCreate);
        }

        var all = _vault.Current();
        var existing = all.TryGet(path);
        if (existing is not null && _vault.Visibility.IsHidden(existing))
        {
            throw _read.Fail("gunluge_ekle", path, CannotCreate);
        }

        var now = _vault.Clock.UtcNow.ToLocalTime();
        if (existing is null)
        {
            var created = _vault.Writer.Create(path, DailyTemplate(now));
            if (!created.Success && created.Error != WriteError.AlreadyExists)
            {
                return Report("gunluge_ekle", created, string.Empty);
            }
        }

        string line = "- " + now.ToString("HH:mm", CultureInfo.InvariantCulture) + " (Claude) "
                      + icerik.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        var result = _vault.Writer.Append(path, line);
        return Report("gunluge_ekle", result, $"Eklendi: {result.Path}");
    }

    private string DailyTemplate(DateTime now)
    {
        string date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string? template = _vault.Settings.DailyTemplate;
        if (!string.IsNullOrWhiteSpace(template))
        {
            var note = _vault.Visible().TryGet(template);
            if (note is not null && note.IsParsed)
            {
                return note.Text
                    .Replace("{{tarih}}", date, StringComparison.Ordinal)
                    .Replace("{{saat}}", now.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{{başlık}}", date, StringComparison.Ordinal);
            }
        }

        return $"# {date}\n\n";
    }

    private void EnsureAllowed(string tool, string? path)
    {
        if (!_vault.Settings.Claude.AllowWrite)
        {
            throw _read.Fail(tool, path, "Claude'un not yazma izni kapalı (İplik → Ayarlar → Claude).");
        }
    }

    private void CheckContent(string tool, string? path, string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw _read.Fail(tool, path, "İçerik boş.");
        }

        if (content.Length > MaxContent)
        {
            throw _read.Fail(tool, path, $"İçerik çok uzun (en çok {MaxContent:N0} karakter).");
        }
    }

    private string Report(string tool, WriteResult result, string success)
    {
        if (result.Success)
        {
            _vault.Log.Write(tool, result.Path, "ok");
            return success + " (İplik'te geri alınabilir.)";
        }

        string message = result.Error switch
        {
            WriteError.AlreadyExists => CannotCreate,
            WriteError.HeadingNotFound => result.Message ?? "Başlık bulunamadı.",
            WriteError.NotFound => "Not bulunamadı.",
            WriteError.InvalidPath => "Geçersiz yol.",
            _ => "Yazılamadı: " + result.Message,
        };
        throw _read.Fail(tool, result.Path, message);
    }
}
