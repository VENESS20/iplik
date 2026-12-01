using System.IO.Compression;
using System.Text;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Index;

public enum VaultChangeKind
{
    Created,
    Changed,
    Deleted,
    Renamed,
}

/// <param name="OldPath">Yalnız <see cref="VaultChangeKind.Renamed"/> için.</param>
public sealed record VaultChange(VaultChangeKind Kind, string Path, string? OldPath = null);

/// <param name="FilesRead">Diskten (kaynaktan) okunup ayrıştırılan not sayısı.</param>
/// <param name="FilesReused">Önbellekten veya önceki görüntüden yeniden kullanılan not sayısı.</param>
public sealed record BuildStats(int FilesRead, int FilesReused);

/// <summary>Claude'a kapalı notların kuralı: ön bilgide <c>claude: kapali</c> veya kapalı klasörlerden birinin içinde olmak.</summary>
public sealed class ClaudeVisibility
{
    private readonly string[] _folderKeys;

    public ClaudeVisibility(IEnumerable<string> hiddenFolders)
    {
        HiddenFolders = hiddenFolders
            .Select(f => VaultPath.Normalize(f).TrimEnd('/'))
            .Where(f => f.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _folderKeys = HiddenFolders.Select(f => TurkishText.FoldCase(f) + "/").ToArray();
    }

    public static readonly ClaudeVisibility OnlyFrontmatter = new(Array.Empty<string>());

    public IReadOnlyList<string> HiddenFolders { get; }

    public bool IsHidden(NoteEntry note) => note.ClaudeHidden || IsHiddenPath(note.Path);

    /// <summary>Yol kapalı klasörlerden birinde mi (dosya henüz yoksa da kullanılabilir).</summary>
    public bool IsHiddenPath(string path)
    {
        string key = TurkishText.FoldCase(VaultPath.Normalize(path));
        return _folderKeys.Any(f => key.StartsWith(f, StringComparison.Ordinal));
    }
}

/// <summary>Önbellekten gelen not metni.</summary>
public sealed record CachedNote(string Path, long Length, long ModifiedTicks, string? Text);

/// <summary>
/// Dizin önbelleği (örn. <c>%LocalAppData%\Iplik\dizin\&lt;kasa&gt;.bin</c>): gzip'li ikili biçim, sürümlü.
/// Yol + boyut + değişme zamanı aynı olan notların metni diskten yeniden okunmaz. Bozuk veya eski sürüm
/// önbellek sessizce yok sayılır (<c>null</c>).
/// </summary>
public static class IndexCache
{
    private const int Magic = 0x4B4C5049; // "IPLK"
    private const int Version = 1;

    public static void Save(VaultSnapshot snapshot, Stream stream)
    {
        using var gz = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        using var w = new BinaryWriter(gz, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(Version);
        w.Write(snapshot.Count);
        foreach (var n in snapshot.Notes)
        {
            w.Write(n.Path);
            w.Write(n.Length);
            w.Write(n.ModifiedUtc.Ticks);
            w.Write(n.IsParsed);
            if (n.IsParsed)
            {
                w.Write(n.Text);
            }
        }
    }

    public static IReadOnlyDictionary<string, CachedNote>? TryLoad(Stream stream)
    {
        try
        {
            using var gz = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var r = new BinaryReader(gz, Encoding.UTF8, leaveOpen: true);
            if (r.ReadInt32() != Magic || r.ReadInt32() != Version)
            {
                return null;
            }

            int count = r.ReadInt32();
            if (count < 0 || count > 10_000_000)
            {
                return null;
            }

            var result = new Dictionary<string, CachedNote>(count, StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string path = r.ReadString();
                long length = r.ReadInt64();
                long ticks = r.ReadInt64();
                string? text = r.ReadBoolean() ? r.ReadString() : null;
                result[path] = new CachedNote(path, length, ticks, text);
            }

            return result;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException or FormatException or ArgumentException)
        {
            return null;
        }
    }
}
