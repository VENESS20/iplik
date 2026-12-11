using System.ComponentModel;
using System.Globalization;
using System.Text;
using Iplik.Core.Index;
using Iplik.Core.Paths;
using Iplik.Core.Search;
using Iplik.Core.Text;
using Iplik.Core.Vault;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Iplik.Mcp;

/// <summary>Claude için salt okunur araçlar. Hepsi yalnız gizli olmayan notları görür.</summary>
[McpServerToolType]
public sealed class IplikReadTools
{
    /// <summary>Tek yanıtın en büyük boyutu (karakter).</summary>
    public const int MaxResponse = 100_000;

    private readonly VaultService _vault;

    public IplikReadTools(VaultService vault) => _vault = vault;

    [McpServerTool(Name = "notlari_ara", Title = "Notlarda ara", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("İplik notlarında tam metin arama. Türkçe büyük/küçük harf ve aksan duyarsızdır (\"cay\" → \"Çay\"). " +
                 "Sözdizimi: kelimeler (hepsi geçmeli), \"tam ifade\", etiket:proje, yol:Projeler/İplik/, başına - koyunca hariç tutar. " +
                 "Her sonuç için yol, değişme zamanı, etiketler ve eşleşen satırlar döner. Okumak için notu_oku kullan.")]
    public string Search(
        [Description("Arama sorgusu, örn. 'mcp güvenlik etiket:karar -taslak'")] string sorgu,
        [Description("En çok kaç not (1–50, varsayılan 20)")] int sinir = 20)
    {
        var snapshot = _vault.Visible();
        var hits = VaultSearch.Run(snapshot, sorgu ?? string.Empty, Math.Clamp(sinir, 1, 50));
        _vault.Log.Write("notlari_ara", null, $"{hits.Count} sonuç");
        if (hits.Count == 0)
        {
            return "Sonuç yok.";
        }

        var sb = new StringBuilder();
        sb.Append(hits.Count.ToString(CultureInfo.InvariantCulture)).Append(" not bulundu.\n");
        foreach (var hit in hits)
        {
            sb.Append("\n## ").Append(hit.Note.Path).Append('\n');
            sb.Append(Meta(hit.Note)).Append('\n');
            foreach (var line in hit.Lines)
            {
                sb.Append("  ").Append((line.Line + 1).ToString(CultureInfo.InvariantCulture)).Append(": ").Append(line.Text).Append('\n');
            }
        }

        return Limit(sb.ToString());
    }

    [McpServerTool(Name = "notu_oku", Title = "Notu oku", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Bir notun tamamını veya bir başlığının altındaki bölümü okur. Not yolla (\"Projeler/İplik/Bağlam.md\") " +
                 "veya adla (\"Bağlam\", [[bağlantı]] kurallarıyla) verilebilir. 100.000 karakterden uzun notlar kesilir.")]
    public string Read(
        [Description("Kasaya göreli yol veya not adı")] string yol_veya_ad,
        [Description("İsteğe bağlı: yalnız bu başlığın bölümünü döndür")] string? bolum = null)
    {
        var note = FindNote(_vault.Visible(), yol_veya_ad, "notu_oku");
        string text = note.Text;
        if (!string.IsNullOrWhiteSpace(bolum))
        {
            text = Section(note, bolum) ?? throw Fail("notu_oku", note.Path, $"Başlık bulunamadı: {bolum}");
        }

        _vault.Log.Write("notu_oku", note.Path, "ok");
        var sb = new StringBuilder();
        sb.Append("# ").Append(note.Path).Append('\n').Append(Meta(note)).Append("\n\n");
        if (!note.IsParsed)
        {
            sb.Append("(Bu not çok büyük veya metin değil; içeriği okunamadı.)");
        }
        else
        {
            sb.Append(text);
        }

        return Limit(sb.ToString());
    }

    [McpServerTool(Name = "not_listesi", Title = "Notları listele", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Notları en son değişen önce listeler: yol, değişme zamanı ve etiketler. Klasör ve/veya etiketle süzülebilir.")]
    public string List(
        [Description("İsteğe bağlı klasör, örn. 'Projeler/İplik' (alt klasörler dahil)")] string? klasor = null,
        [Description("İsteğe bağlı etiket, örn. 'proje' (alt etiketler dahil)")] string? etiket = null,
        [Description("En çok kaç not (1–500, varsayılan 100)")] int sinir = 100)
    {
        var snapshot = _vault.Visible();
        IEnumerable<NoteEntry> notes = snapshot.Notes;
        if (!string.IsNullOrWhiteSpace(klasor))
        {
            string norm = VaultPath.Normalize(klasor).TrimEnd('/');
            if (norm.Length > 0)
            {
                string prefix = TurkishText.FoldCase(norm) + "/";
                notes = notes.Where(n => TurkishText.FoldCase(n.Path).StartsWith(prefix, StringComparison.Ordinal));
            }
        }

        if (!string.IsNullOrWhiteSpace(etiket))
        {
            var tagged = snapshot.NotesWithTag(etiket).ToHashSet(ReferenceEqualityComparer.Instance);
            notes = notes.Where(n => tagged.Contains(n));
        }

        var list = notes.OrderByDescending(n => n.ModifiedUtc).ThenBy(n => n.Path, StringComparer.Ordinal).ToList();
        _vault.Log.Write("not_listesi", klasor, $"{list.Count} not");
        if (list.Count == 0)
        {
            return "Not yok.";
        }

        int limit = Math.Clamp(sinir, 1, 500);
        var sb = new StringBuilder();
        sb.Append(list.Count.ToString(CultureInfo.InvariantCulture)).Append(" not");
        if (list.Count > limit)
        {
            sb.Append(" (ilk ").Append(limit.ToString(CultureInfo.InvariantCulture)).Append(" gösteriliyor)");
        }

        sb.Append(".\n");
        foreach (var n in list.Take(limit))
        {
            sb.Append("- ").Append(n.Path).Append(" · ").Append(Meta(n)).Append('\n');
        }

        return Limit(sb.ToString());
    }

    [McpServerTool(Name = "baglantilar", Title = "Bağlantıları göster", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Bir notun giden bağlantılarını, ona bağlanan notları (geri bağlantılar, satırıyla) ve henüz yazılmamış " +
                 "notlara giden bağlantıları (hayaletler) gösterir.")]
    public string Links([Description("Kasaya göreli yol veya not adı")] string yol_veya_ad)
    {
        var snapshot = _vault.Visible();
        var note = FindNote(snapshot, yol_veya_ad, "baglantilar");
        var outgoing = snapshot.OutgoingLinks(note.Path);
        var back = snapshot.Backlinks(note.Path);
        _vault.Log.Write("baglantilar", note.Path, "ok");

        var sb = new StringBuilder();
        sb.Append("# ").Append(note.Path).Append("\n\n## Giden bağlantılar\n");
        var resolved = outgoing.Where(r => r.Target is not null).GroupBy(r => r.Target!.Path).ToList();
        if (resolved.Count == 0)
        {
            sb.Append("(yok)\n");
        }

        foreach (var g in resolved)
        {
            sb.Append("- ").Append(g.Key);
            if (g.Count() > 1)
            {
                sb.Append(" (×").Append(g.Count().ToString(CultureInfo.InvariantCulture)).Append(')');
            }

            sb.Append('\n');
        }

        var ghosts = outgoing.Where(r => r.Target is null).Select(r => r.Link.Target).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        sb.Append("\n## Henüz yazılmamış notlar\n");
        sb.Append(ghosts.Count == 0 ? "(yok)\n" : string.Concat(ghosts.Select(g => $"- [[{g}]]\n")));

        sb.Append("\n## Geri bağlantılar\n");
        if (back.Count == 0)
        {
            sb.Append("(yok)\n");
        }

        foreach (var b in back)
        {
            sb.Append("- ").Append(b.Source.Path).Append(':').Append((b.Link.Line + 1).ToString(CultureInfo.InvariantCulture))
              .Append(" — ").Append(b.LineText).Append('\n');
        }

        return Limit(sb.ToString());
    }

    [McpServerTool(Name = "etiketler", Title = "Etiketleri listele", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Kasadaki etiketleri ve her birinin kaç notta geçtiğini listeler (çoktan aza).")]
    public string Tags()
    {
        var tags = _vault.Visible().Tags();
        _vault.Log.Write("etiketler", null, $"{tags.Count} etiket");
        return tags.Count == 0
            ? "Etiket yok."
            : Limit(string.Concat(tags.Select(t => $"#{t.Name} ({t.NoteCount.ToString(CultureInfo.InvariantCulture)})\n")));
    }

    [McpServerTool(Name = "bugunun_notu", Title = "Bugünün notu", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Bugünün günlük notunu okur. Yoksa oluşturmaz, yolunu söyler.")]
    public string Today()
    {
        string path = _vault.TodayPath();
        var note = _vault.Visible().TryGet(path);
        _vault.Log.Write("bugunun_notu", path, note is null ? "yok" : "ok");
        return note is null
            ? $"Bugünün notu henüz yok ({path})."
            : Limit($"# {note.Path}\n{Meta(note)}\n\n{(note.IsParsed ? note.Text : "(Bu not çok büyük veya metin değil; içeriği okunamadı.)")}");
    }

    [McpServerTool(Name = "proje_baglami", Title = "Proje bağlamı", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Bir projenin bağlamını tek çağrıda toplar: Projeler/<proje>/Bağlam.md içeriği (varsa) ve proje klasöründeki " +
                 "notların listesi (en yeni önce). Bir projede çalışmaya başlarken ilk bunu çağır.")]
    public string ProjectContext([Description("Proje klasörünün adı, örn. 'İplik'")] string proje)
    {
        var s = _vault.Settings;
        if (VaultPaths.Validate(proje, requireNoteExtension: false, out string rel) != PathError.None || rel.Contains('/'))
        {
            throw Fail("proje_baglami", proje, "Geçersiz proje adı.");
        }

        string folder = (s.ProjectsFolder.Length > 0 ? s.ProjectsFolder + "/" : string.Empty) + rel;
        string prefix = TurkishText.FoldCase(folder) + "/";
        var snapshot = _vault.Visible();
        var notes = snapshot.Notes
            .Where(n => TurkishText.FoldCase(n.Path).StartsWith(prefix, StringComparison.Ordinal))
            .OrderByDescending(n => n.ModifiedUtc)
            .ThenBy(n => n.Path, StringComparer.Ordinal)
            .ToList();
        if (notes.Count == 0)
        {
            throw Fail("proje_baglami", folder, $"Proje bulunamadı: {folder}/ altında not yok.");
        }

        _vault.Log.Write("proje_baglami", folder, $"{notes.Count} not");
        var context = snapshot.TryGet(folder + "/Bağlam.md");
        var sb = new StringBuilder();
        sb.Append("# Proje: ").Append(folder).Append("\n\n");
        if (context is not null)
        {
            string body = context.IsParsed ? context.Text.TrimEnd() : "(Bu not çok büyük veya metin değil; içeriği okunamadı.)";
            sb.Append("## ").Append(context.Path).Append('\n').Append(body).Append("\n\n");
        }
        else
        {
            sb.Append("(").Append(folder).Append("/Bağlam.md yok. Amaç, kararlar ve açık sorular için oluşturulabilir.)\n\n");
        }

        sb.Append("## Notlar (").Append(notes.Count.ToString(CultureInfo.InvariantCulture)).Append(")\n");
        foreach (var n in notes)
        {
            sb.Append("- ").Append(n.Path).Append(" · ").Append(Meta(n)).Append('\n');
        }

        return Limit(sb.ToString());
    }

    // ------------------------------------------------------------------ ortak

    internal NoteEntry FindNote(VaultSnapshot visible, string? pathOrName, string tool)
    {
        if (string.IsNullOrWhiteSpace(pathOrName))
        {
            throw Fail(tool, null, "Not yolu veya adı gerekli.");
        }

        string input = pathOrName.Trim();
        bool looksLikePath = input.Contains('/') || input.Contains('\\') || VaultPath.HasNoteExtension(input);
        NoteEntry? note;
        if (looksLikePath)
        {
            var error = VaultPaths.Validate(VaultPaths.EnsureNoteExtension(input), requireNoteExtension: true, out string rel);
            if (error != PathError.None)
            {
                throw Fail(tool, input, $"Geçersiz yol ({error}).");
            }

            note = visible.TryGet(rel) ?? visible.Resolve(VaultPath.StripNoteExtension(rel));
        }
        else
        {
            note = visible.Resolve(input);
        }

        // Gizli notlar görünümde olmadığından burada "bulunamadı" ile aynı yanıtı alır (varlıkları sızmaz).
        return note ?? throw Fail(tool, input, $"Not bulunamadı: {input}");
    }

    internal McpException Fail(string tool, string? path, string message)
    {
        _vault.Log.Write(tool, path, "hata");
        return new McpException(message);
    }

    internal static string Meta(NoteEntry n)
    {
        string time = n.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var tags = n.Parsed.Tags.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return tags.Count == 0 ? $"değişti: {time}" : $"değişti: {time} · etiketler: {string.Join(", ", tags)}";
    }

    internal static string Limit(string s)
        => s.Length <= MaxResponse ? s : s[..MaxResponse] + $"\n\n[Yanıt {MaxResponse:N0} karakterde kesildi; tamamı {s.Length:N0} karakter.]";

    private static string? Section(NoteEntry note, string heading)
    {
        string wanted = TurkishText.FoldCase(heading.Trim().TrimStart('#').Trim());
        var headings = note.Parsed.Headings;
        var h = headings.FirstOrDefault(x => TurkishText.FoldCase(x.Text) == wanted);
        if (h is null)
        {
            return null;
        }

        var next = headings.FirstOrDefault(x => x.Line > h.Line && x.Level <= h.Level);
        int end = next?.Span.Start ?? note.Text.Length;
        return note.Text[h.Span.Start..end].TrimEnd();
    }
}
