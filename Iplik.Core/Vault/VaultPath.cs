namespace Iplik.Core.Vault;

/// <summary>Kasaya göreli yol yardımcıları. Göreli yollar her zaman '/' ayırıcı kullanır.</summary>
public static class VaultPath
{
    public const string NoteExtension = ".md";

    /// <summary>Ters eğik çizgiyi '/' yapar, baştaki "./" ve yinelenen '/' işaretlerini temizler. Baştaki '/' korunmaz.</summary>
    public static string Normalize(string path)
    {
        string p = path.Trim().Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal))
        {
            p = p[2..];
        }

        while (p.Contains("//", StringComparison.Ordinal))
        {
            p = p.Replace("//", "/", StringComparison.Ordinal);
        }

        return p.TrimStart('/');
    }

    /// <summary>Sondaki ".md" uzantısını (büyük/küçük harf duyarsız) kaldırır.</summary>
    public static string StripNoteExtension(string path)
        => path.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase) ? path[..^NoteExtension.Length] : path;

    public static bool HasNoteExtension(string path) => path.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Notun adı: son parça, uzantısız.</summary>
    public static string NameOf(string path)
    {
        string p = StripNoteExtension(path);
        int slash = p.LastIndexOf('/');
        return slash < 0 ? p : p[(slash + 1)..];
    }

    /// <summary>Notun klasörü ("" = kök).</summary>
    public static string FolderOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    /// <summary>
    /// Klasöre göre göreli yolu birleştirir; "." ve ".." parçalarını çözer.
    /// Kasa kökünün dışına çıkarsa <c>null</c> döner.
    /// </summary>
    public static string? Combine(string folder, string relative)
    {
        var parts = new List<string>();
        if (folder.Length > 0)
        {
            parts.AddRange(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (string part in relative.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (parts.Count == 0)
                {
                    return null;
                }

                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return string.Join('/', parts);
    }

    /// <summary><paramref name="fromFolder"/> klasöründen <paramref name="toPath"/> yoluna göreli yol ("../a/b.md").</summary>
    public static string Relative(string fromFolder, string toPath)
    {
        var from = fromFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var to = toPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int common = 0;
        while (common < from.Length && common < to.Length - 1
               && string.Equals(Text.TurkishText.FoldCase(from[common]), Text.TurkishText.FoldCase(to[common]), StringComparison.Ordinal))
        {
            common++;
        }

        var parts = Enumerable.Repeat("..", from.Length - common).Concat(to.Skip(common));
        return string.Join('/', parts);
    }

    /// <summary>Wiki bağlantısındaki hedef ek dosya mı (resim, PDF…)? Ek dosyalar not bağlantısı sayılmaz.</summary>
    public static bool IsAttachment(string target)
    {
        string name = target;
        int slash = name.LastIndexOf('/');
        if (slash >= 0)
        {
            name = name[(slash + 1)..];
        }

        int dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1)
        {
            return false;
        }

        return AttachmentExtensions.Contains(name[(dot + 1)..]);
    }

    private static readonly HashSet<string> AttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "png", "jpg", "jpeg", "gif", "bmp", "svg", "webp", "avif", "ico", "tif", "tiff",
        "pdf", "mp3", "wav", "ogg", "m4a", "flac", "webm", "mp4", "mov", "mkv", "avi",
        "txt", "csv", "json", "zip", "7z", "rar", "docx", "xlsx", "pptx", "canvas", "excalidraw", "base",
    };
}
