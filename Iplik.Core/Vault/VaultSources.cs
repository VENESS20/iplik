using System.Text;

namespace Iplik.Core.Vault;

/// <param name="Path">Kasaya göreli, '/' ayırıcılı yol (".md" dahil).</param>
public sealed record VaultFileInfo(string Path, long Length, DateTime ModifiedUtc);

/// <summary>Kasa içeriğinin kaynağı (disk veya bellek). Yalnız okur.</summary>
public interface IVaultSource
{
    /// <summary>Kasadaki notlar. Yok sayılan klasörler ve sembolik bağlantılar dahil edilmez.</summary>
    IEnumerable<VaultFileInfo> EnumerateNotes(CancellationToken cancellationToken = default);

    /// <summary>Notun metni; okunamıyorsa, çok büyükse veya ikili dosyaysa <c>null</c>.</summary>
    string? ReadText(string relativePath);

    /// <summary>Tek notun bilgisi; yoksa, not değilse veya yok sayılan yerdeyse <c>null</c>.</summary>
    VaultFileInfo? GetInfo(string relativePath);
}

/// <summary>Testler ve üretilmiş kasalar için bellek içi kaynak.</summary>
public sealed class MemoryVaultSource : IVaultSource
{
    private readonly Dictionary<string, (string Text, DateTime Modified)> _files = new(StringComparer.OrdinalIgnoreCase);

    public MemoryVaultSource Add(string path, string text, DateTime? modifiedUtc = null)
    {
        _files[VaultPath.Normalize(path)] = (text, modifiedUtc ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return this;
    }

    public IEnumerable<VaultFileInfo> EnumerateNotes(CancellationToken cancellationToken = default)
        => _files
            .Where(kv => VaultPath.HasNoteExtension(kv.Key) && !DiskVaultSource.IsIgnoredPath(kv.Key))
            .Select(kv => new VaultFileInfo(kv.Key, kv.Value.Text.Length, kv.Value.Modified))
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToList();

    public bool Remove(string path) => _files.Remove(VaultPath.Normalize(path));

    public string? ReadText(string relativePath)
        => _files.TryGetValue(VaultPath.Normalize(relativePath), out var f) ? f.Text : null;

    public VaultFileInfo? GetInfo(string relativePath)
    {
        string p = VaultPath.Normalize(relativePath);
        if (!VaultPath.HasNoteExtension(p) || DiskVaultSource.IsIgnoredPath(p) || !_files.TryGetValue(p, out var f))
        {
            return null;
        }

        // Sözlük büyük/küçük harf duyarsız; kayıtlı yazılışı döndür.
        string actual = _files.Keys.First(k => string.Equals(k, p, StringComparison.OrdinalIgnoreCase));
        return new VaultFileInfo(actual, f.Text.Length, f.Modified);
    }
}

/// <summary>
/// Diskteki kasa. Nokta ile başlayan klasörleri (<c>.git</c>, <c>.obsidian</c>, <c>.iplik</c>…),
/// <c>node_modules</c> klasörünü ve sembolik bağlantı / bağlantı noktası (reparse point) olan
/// klasör ve dosyaları atlar. Hiçbir şey yazmaz.
/// </summary>
public sealed class DiskVaultSource : IVaultSource
{
    /// <summary>Bu boyuttan büyük notlar yalnız adıyla dizinlenir (metni okunmaz).</summary>
    public const long DefaultMaxParseBytes = 5 * 1024 * 1024;

    private readonly string _root;
    private readonly long _maxParseBytes;

    public DiskVaultSource(string root, long maxParseBytes = DefaultMaxParseBytes)
    {
        _root = Path.GetFullPath(root);
        _maxParseBytes = maxParseBytes;
    }

    public string Root => _root;

    public static bool IsIgnoredDirectoryName(string name)
        => name.StartsWith('.') || string.Equals(name, "node_modules", StringComparison.OrdinalIgnoreCase);

    public static bool IsIgnoredPath(string relativePath)
    {
        var parts = VaultPath.Normalize(relativePath).Split('/');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (IsIgnoredDirectoryName(parts[i]))
            {
                return true;
            }
        }

        return false;
    }

    public IEnumerable<VaultFileInfo> EnumerateNotes(CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Device,
            MatchCasing = MatchCasing.CaseInsensitive,
        };

        var result = new List<VaultFileInfo>();
        var stack = new Stack<string>();
        stack.Push(_root);
        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string dir = stack.Pop();
            DirectoryInfo info = new(dir);

            IEnumerable<FileInfo> files;
            IEnumerable<DirectoryInfo> dirs;
            try
            {
                files = info.EnumerateFiles("*.md", options).ToList();
                dirs = info.EnumerateDirectories("*", options).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                if (!VaultPath.HasNoteExtension(file.Name))
                {
                    continue; // "*.md" deseni ".mdx" gibi uzantıları da yakalayabilir
                }

                string rel = Path.GetRelativePath(_root, file.FullName).Replace('\\', '/');
                result.Add(new VaultFileInfo(rel, file.Length, file.LastWriteTimeUtc));
            }

            foreach (var sub in dirs)
            {
                if (!IsIgnoredDirectoryName(sub.Name))
                {
                    stack.Push(sub.FullName);
                }
            }
        }

        result.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return result;
    }

    public VaultFileInfo? GetInfo(string relativePath)
    {
        string rel = VaultPath.Normalize(relativePath);
        if (!VaultPath.HasNoteExtension(rel) || IsIgnoredPath(rel))
        {
            return null;
        }

        string full;
        string rootWithSep = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        try
        {
            full = Path.GetFullPath(Path.Combine(rootWithSep, rel.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fi = new FileInfo(full);
        if (!fi.Exists || fi.Attributes.HasFlag(FileAttributes.ReparsePoint) || HasReparseAncestor(fi))
        {
            return null;
        }

        return new VaultFileInfo(rel, fi.Length, fi.LastWriteTimeUtc);
    }

    public string? ReadText(string relativePath)
    {
        string full;
        string rootWithSep = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        try
        {
            full = Path.GetFullPath(Path.Combine(rootWithSep, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var fi = new FileInfo(full);
            if (!fi.Exists || fi.Length > _maxParseBytes || fi.Attributes.HasFlag(FileAttributes.ReparsePoint) || HasReparseAncestor(fi))
            {
                return null;
            }

            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
            string text = reader.ReadToEnd();
            return text.Contains('\0') ? null : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool HasReparseAncestor(FileInfo fi)
    {
        // Yol üzerindeki klasörler bağlantı noktası olmamalı (tam taramayla aynı sonuç).
        for (var dir = fi.Directory; dir is not null && dir.FullName.Length > _root.Length; dir = dir.Parent)
        {
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }
        }

        return false;
    }
}
