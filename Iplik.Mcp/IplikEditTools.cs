using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Iplik.Mcp;

/// <summary>
/// Claude için düzenleme araçları: var olan bir notun bölümünü değiştirmek ve notu uygulamanın çöpüne taşımak.
/// Yalnız ayarlarda hem "Claude not yazabilsin" hem "Claude notları değiştirebilsin" açıksa sunucuya eklenir ve her
/// çağrıda iki izin yeniden denetlenir. Kalıcı silme aracı YOKTUR: çöpe taşınan not İplik → Çöp'ten geri yüklenir,
/// değiştirilen bölümün önceki hâli yedeklenir. Her işlem <c>claude</c> kaynağıyla günlüğe yazılır ve geri alınabilir.
/// Gizli notlar, var olmayan notlarla aynı "Not bulunamadı" yanıtını alır.
/// </summary>
[McpServerToolType]
public sealed class IplikEditTools
{
    internal const string EditDisabled = "Claude'un notları değiştirme izni kapalı (İplik → Ayarlar → Claude).";

    private readonly VaultService _vault;
    private readonly IplikReadTools _read;

    public IplikEditTools(VaultService vault)
    {
        _vault = vault;
        _read = new IplikReadTools(vault);
    }

    [McpServerTool(Name = "bolum_degistir", Title = "Bölüm değiştir", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Var olan bir notta verilen başlığın altındaki bölümü (alt başlıklar dahil, bir sonraki aynı ya da üst " +
                 "düzey başlığa kadar) yeni metinle DEĞİŞTİRİR. Başlık satırı korunur; içeriğe başlığı yazma. Önce " +
                 "notu_oku ile bölümü oku ve yalnız gerçekten değişmesi gerekeni değiştir. Boş içerik bölümü boşaltır. " +
                 "Başlık notta birden çok kez geçiyorsa hata döner. Önceki hâli yedeklenir; kullanıcı İplik'ten geri alabilir.")]
    public string ReplaceSection(
        [Description("Kasaya göreli yol veya not adı")] string yol_veya_ad,
        [Description("Bölümün başlığı, '#' olmadan, örn. 'Kararlar'")] string baslik,
        [Description("Bölümün yeni Markdown gövdesi (başlık satırı hariç)")] string icerik)
    {
        EnsureAllowed("bolum_degistir", yol_veya_ad);
        if (string.IsNullOrWhiteSpace(baslik))
        {
            throw _read.Fail("bolum_degistir", yol_veya_ad, "Başlık gerekli.");
        }

        icerik ??= string.Empty;
        if (icerik.Length > IplikWriteTools.MaxContent)
        {
            throw _read.Fail("bolum_degistir", yol_veya_ad, $"İçerik çok uzun (en çok {IplikWriteTools.MaxContent:N0} karakter).");
        }

        var note = _read.FindNote(_vault.Visible(), yol_veya_ad, "bolum_degistir");
        var result = _vault.Writer.ReplaceSection(note.Path, baslik, icerik);
        return IplikWriteTools.Report(_vault, _read, "bolum_degistir", result, $"Değiştirildi: {result.Path} → {baslik.Trim().TrimStart('#').Trim()}");
    }

    [McpServerTool(Name = "cope_tasi", Title = "Çöpe taşı", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Notu İplik'in çöp kutusuna taşır (kalıcı silmez). Kullanıcı İplik → Çöp'ten geri yükleyebilir; çöpteki " +
                 "notlar ayarlardaki süre dolunca kalıcı silinir. Yalnız kullanıcı açıkça isterse veya bir notu senin " +
                 "oluşturduğun ve artık gereksiz olduğu belliyse kullan.")]
    public string MoveToTrash([Description("Kasaya göreli yol veya not adı")] string yol_veya_ad)
    {
        EnsureAllowed("cope_tasi", yol_veya_ad);
        var note = _read.FindNote(_vault.Visible(), yol_veya_ad, "cope_tasi");
        var result = _vault.Writer.MoveToTrash(note.Path);
        int days = _vault.Settings.TrashRetentionDays;
        string success = $"Çöpe taşındı: {note.Path}. İplik → Çöp'ten geri yüklenebilir; {days} gün sonra kalıcı silinir.";
        return IplikWriteTools.Report(_vault, _read, "cope_tasi", result with { Path = note.Path }, success);
    }

    private void EnsureAllowed(string tool, string? path)
    {
        if (!_vault.Settings.Claude.CanEdit)
        {
            throw _read.Fail(tool, path, EditDisabled);
        }
    }
}
