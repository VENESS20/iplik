using Iplik.Core.Vault;

namespace Iplik.Core.Paths;

/// <summary>Doğrulanmış, kasa içinde kalan yol.</summary>
/// <param name="Relative">Kasaya göreli, '/' ayırıcılı.</param>
/// <param name="Full">Tam dosya sistemi yolu.</param>
public sealed record SafePath(string Relative, string Full);

public enum PathError
{
    None,
    Empty,
    Rooted,
    Traversal,
    InvalidCharacter,
    ReservedName,
    HiddenOrIgnored,
    NotANote,
    TooLong,
    OutsideVault,
    ReparsePoint,
}

/// <summary>
/// Dışarıdan gelen (kullanıcı, Claude/MCP) yolların güvenlik kapısı. Reddedilenler: boş yol, mutlak yol,
/// sürücü harfi, UNC, <c>..</c>, <c>:</c> (alternatif veri akışı), geçersiz karakterler, ayrılmış Windows adları
/// (<c>CON</c>, <c>NUL</c>, <c>COM1</c>…), sonu nokta/boşlukla biten parçalar, <c>.</c> ile başlayan veya
/// yok sayılan klasörler, kasa dışına çıkan tam yol ve yol üzerindeki sembolik bağlantı / bağlantı noktaları.
/// </summary>
public static class VaultPaths
{
    public const int MaxSegmentLength = 255;
    public const int MaxFullPathLength = 4096;

    private static readonly char[] Invalid = { '<', '>', '"', '|', '?', '*', ':' };

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>Doğrulanmış yol veya <c>null</c>.</summary>
    public static SafePath? TryResolve(string vaultRoot, string? userPath, bool requireNoteExtension = true)
        => TryResolve(vaultRoot, userPath, out var safe, out _, requireNoteExtension) ? safe : null;

    public static bool TryResolve(string vaultRoot, string? userPath, out SafePath? safe, out PathError error, bool requireNoteExtension = true)
    {
        safe = null;
        error = Validate(userPath, requireNoteExtension, out string relative);
        if (error != PathError.None)
        {
            return false;
        }

        string root = Path.GetFullPath(vaultRoot);
        string rootWithSep = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(rootWithSep, relative.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = PathError.InvalidCharacter;
            return false;
        }

        if (full.Length > MaxFullPathLength)
        {
            error = PathError.TooLong;
            return false;
        }

        if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            error = PathError.OutsideVault;
            return false;
        }

        // Kökten hedefe kadar var olan her parça sembolik bağlantı / bağlantı noktası olmamalı.
        string current = rootWithSep;
        foreach (string segment in relative.Split('/'))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!info.Exists)
            {
                break;
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
            {
                error = PathError.ReparsePoint;
                return false;
            }
        }

        safe = new SafePath(relative, full);
        return true;
    }

    /// <summary>Yalnız metinsel denetim (dosya sistemine bakmaz). Başarılıysa normalleştirilmiş göreli yolu verir.</summary>
    public static PathError Validate(string? userPath, bool requireNoteExtension, out string relative)
    {
        relative = string.Empty;
        if (string.IsNullOrWhiteSpace(userPath))
        {
            return PathError.Empty;
        }

        string p = userPath.Trim();
        if (p.IndexOf('\0') >= 0 || p.Any(c => c < 0x20))
        {
            return PathError.InvalidCharacter;
        }

        if (p.StartsWith('/') || p.StartsWith('\\') || Path.IsPathRooted(p) || (p.Length >= 2 && p[1] == ':'))
        {
            return PathError.Rooted;
        }

        if (p.IndexOfAny(Invalid) >= 0)
        {
            return PathError.InvalidCharacter;
        }

        var parts = new List<string>();
        foreach (string raw in p.Replace('\\', '/').Split('/'))
        {
            if (raw.Length == 0 || raw == ".")
            {
                continue;
            }

            if (raw == "..")
            {
                return PathError.Traversal;
            }

            if (raw.Length > MaxSegmentLength)
            {
                return PathError.TooLong;
            }

            if (raw != raw.TrimEnd('.', ' ') || raw != raw.TrimStart(' '))
            {
                return PathError.InvalidCharacter;
            }

            string stem = raw.Split('.')[0];
            if (Reserved.Contains(stem.TrimEnd(' ')))
            {
                return PathError.ReservedName;
            }

            if (raw.StartsWith('.') || string.Equals(raw, "node_modules", StringComparison.OrdinalIgnoreCase))
            {
                return PathError.HiddenOrIgnored;
            }

            parts.Add(raw);
        }

        if (parts.Count == 0)
        {
            return PathError.Empty;
        }

        relative = string.Join('/', parts);
        if (requireNoteExtension && !VaultPath.HasNoteExtension(relative))
        {
            return PathError.NotANote;
        }

        return PathError.None;
    }

    /// <summary>Uzantı yoksa ".md" ekler (Claude'un "Projeler/Not" gibi yolları için).</summary>
    public static string EnsureNoteExtension(string path)
        => VaultPath.HasNoteExtension(path) ? path : path.TrimEnd() + VaultPath.NoteExtension;
}
