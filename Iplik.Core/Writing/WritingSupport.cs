using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Iplik.Core.Text;

namespace Iplik.Core.Writing;

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();

    public DateTime UtcNow => DateTime.UtcNow;
}

/// <summary>Dosyanın kodlama biçimi: UTF-8 BOM ve satır sonu.</summary>
public readonly record struct TextFormat(bool Bom, bool Crlf)
{
    public static readonly TextFormat NewFile = new(false, false);

    private static readonly UTF8Encoding Utf8 = new(false);

    public static TextFormat Detect(byte[] bytes)
    {
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        int crlf = 0, lf = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                if (i > 0 && bytes[i - 1] == (byte)'\r')
                {
                    crlf++;
                }
                else
                {
                    lf++;
                }
            }
        }

        return new TextFormat(bom, crlf > lf);
    }

    /// <summary>Metni bu biçimde kodlar: satır sonları tek tipe çevrilir, BOM gerekiyorsa eklenir.</summary>
    public byte[] Encode(string text)
    {
        string t = text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        t = t.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (Crlf)
        {
            t = t.Replace("\n", "\r\n", StringComparison.Ordinal);
        }

        byte[] body = Utf8.GetBytes(t);
        if (!Bom)
        {
            return body;
        }

        var result = new byte[body.Length + 3];
        result[0] = 0xEF;
        result[1] = 0xBB;
        result[2] = 0xBF;
        body.CopyTo(result, 3);
        return result;
    }

    /// <summary>Baytları metne çevirir (BOM atılır, satır sonları korunur).</summary>
    public static string Decode(byte[] bytes)
    {
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Utf8.GetString(bytes, offset, bytes.Length - offset);
    }
}

internal static class FileOps
{
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Baştaki UTF-8 BOM'u atar (Not Defteri/PowerShell ile kaydedilen JSON dosyaları için).</summary>
    public static ReadOnlySpan<byte> WithoutBom(byte[] bytes)
        => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? bytes.AsSpan(3) : bytes;

    public static string? HashFile(string full) => File.Exists(full) ? Hash(File.ReadAllBytes(full)) : null;

    /// <summary>
    /// Atomik yazma: aynı klasörde gizli geçici dosyaya yazar, sonra yer değiştirir.
    /// <paramref name="mustNotExist"/> ise hedef varken başarısız olur (yarış durumunda da).
    /// </summary>
    public static void WriteAtomic(string full, byte[] bytes, bool mustNotExist = false)
    {
        string dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }

            if (mustNotExist)
            {
                File.Move(temp, full, overwrite: false);
            }
            else if (File.Exists(full))
            {
                try
                {
                    File.Replace(temp, full, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                catch (IOException)
                {
                    File.Move(temp, full, overwrite: true);
                }
            }
            else
            {
                File.Move(temp, full, overwrite: false);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>Hedef varsa " (2)", " (3)"… ekleyerek boş bir ad bulur.</summary>
    public static string UniqueName(string full)
    {
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            return full;
        }

        string dir = Path.GetDirectoryName(full)!;
        string name = Path.GetFileNameWithoutExtension(full);
        string ext = Path.GetExtension(full);
        for (int i = 2; ; i++)
        {
            string candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    public static string ToRelative(string root, string full) => Path.GetRelativePath(root, full).Replace('\\', '/');

    public static string ToFull(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>
/// Not sürüm yedekleri (kasa dışında, örn. <c>%LocalAppData%\Iplik\yedek</c>). Not başına son <see cref="KeepPerNote"/> sürüm.
/// </summary>
public sealed class BackupStore
{
    public const int KeepPerNote = 20;

    private readonly string _root;
    private readonly IClock _clock;

    public BackupStore(string root, IClock clock)
    {
        _root = Path.GetFullPath(root);
        _clock = clock;
    }

    /// <summary>İçeriği saklar, kimliğini döndürür ("klasör/dosya").</summary>
    public string Put(string relativePath, byte[] content)
    {
        string bucket = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TurkishText.FoldCase(relativePath))))[..16];
        string dir = Path.Combine(_root, bucket);
        Directory.CreateDirectory(dir);
        string name = _clock.UtcNow.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture)
                      + "-" + Guid.NewGuid().ToString("N")[..8] + ".md";
        File.WriteAllBytes(Path.Combine(dir, name), content);

        var old = new DirectoryInfo(dir).GetFiles("*.md")
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Skip(KeepPerNote);
        foreach (var f in old)
        {
            f.Delete();
        }

        return bucket + "/" + name;
    }

    public byte[]? Get(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(id))
        {
            return null;
        }

        string rootWithSep = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(rootWithSep, id.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    public int CountFor(string relativePath)
    {
        string bucket = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TurkishText.FoldCase(relativePath))))[..16];
        string dir = Path.Combine(_root, bucket);
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.md").Length : 0;
    }
}

public enum JournalKind
{
    Create,
    Save,
    Append,
    Rename,
    Trash,
    Restore,
    DeleteForever,
    Undo,
}

public static class JournalSources
{
    public const string User = "kullanici";
    public const string Claude = "claude";
}

/// <summary>Bir işlemin tek dosyaya etkisi.</summary>
public sealed class FileChange
{
    /// <summary>İşlemden önceki yol (oluşturmada null).</summary>
    public string? OldPath { get; set; }

    /// <summary>İşlemden sonraki yol (kalıcı silmede null).</summary>
    public string? Path { get; set; }

    /// <summary>İçerik değiştiyse önceki içeriğin yedek kimliği.</summary>
    public string? BackupId { get; set; }

    /// <summary>İşlemden sonra dosyanın SHA-256 özeti; geri almadan önce dosyanın sonradan değişmediği denetlenir.</summary>
    public string? AfterHash { get; set; }
}

public sealed class JournalEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime TimeUtc { get; set; }

    public string Source { get; set; } = JournalSources.User;

    public JournalKind Kind { get; set; }

    public List<FileChange> Changes { get; set; } = new();

    public bool Undone { get; set; }

    /// <summary>Geri alma kaydıysa geri alınan kaydın kimliği.</summary>
    public string? UndoOf { get; set; }
}

public sealed class TrashItem
{
    /// <summary>Kasaya göreli çöp yolu (".iplik/cop/…").</summary>
    public string TrashPath { get; set; } = string.Empty;

    public string OriginalPath { get; set; } = string.Empty;

    public DateTime DeletedUtc { get; set; }

    public string Source { get; set; } = JournalSources.User;
}

/// <summary>
/// Kasa içi <c>.iplik/</c> durumu: işlem günlüğü (<c>gunluk.json</c>) ve çöp dizini (<c>cop.json</c>).
/// Uygulama ve MCP sunucusu aynı anda yazabildiği için her okuma-değiştirme-yazma <c>.iplik/kilit</c> dosya kilidiyle yapılır.
/// </summary>
internal sealed class VaultState
{
    public const string StateFolder = ".iplik";
    public const string TrashFolder = ".iplik/cop";
    public const int MaxJournalEntries = 200;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _root;

    public VaultState(string vaultRoot) => _root = vaultRoot;

    private string StateDir => Path.Combine(_root, StateFolder);

    private string JournalFile => Path.Combine(StateDir, "gunluk.json");

    private string TrashFile => Path.Combine(StateDir, "cop.json");

    public T WithLock<T>(Func<T> action)
    {
        Directory.CreateDirectory(StateDir);
        string lockFile = Path.Combine(StateDir, "kilit");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            try
            {
                using var fs = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                return action();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && DateTime.UtcNow < deadline)
            {
                Thread.Sleep(25);
            }
        }
    }

    public List<JournalEntry> ReadJournal() => Read<List<JournalEntry>>(JournalFile) ?? new List<JournalEntry>();

    public void WriteJournal(List<JournalEntry> entries)
    {
        if (entries.Count > MaxJournalEntries)
        {
            entries.RemoveRange(0, entries.Count - MaxJournalEntries);
        }

        Write(JournalFile, entries);
    }

    public List<TrashItem> ReadTrash() => Read<List<TrashItem>>(TrashFile) ?? new List<TrashItem>();

    public void WriteTrash(List<TrashItem> items) => Write(TrashFile, items);

    private static T? Read<T>(string file)
        where T : class
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<T>(FileOps.WithoutBom(File.ReadAllBytes(file)), Json) : null;
        }
        catch (JsonException)
        {
            // Bozuk durum dosyası: yedeğini al, boş başla. Kullanıcı notları etkilenmez.
            File.Copy(file, file + ".bozuk-" + DateTime.UtcNow.Ticks, overwrite: false);
            return null;
        }
    }

    private static void Write<T>(string file, T value) => FileOps.WriteAtomic(file, JsonSerializer.SerializeToUtf8Bytes(value, Json));
}
