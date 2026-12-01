using Iplik.Core.Index;
using Iplik.Core.Vault;
using Iplik.Core.Writing;

namespace Iplik.Tests;

/// <summary>Geçici kasa (sistem TEMP altında). Gerçek kullanıcı klasörlerine dokunmaz; Dispose ile silinir.</summary>
internal sealed class TempVault : IDisposable
{
    public TempVault(bool copyFixture = false)
    {
        Base = Path.Combine(Path.GetTempPath(), "iplik-test-" + Guid.NewGuid().ToString("N")[..12]);
        Root = Path.Combine(Base, "kasa");
        BackupDir = Path.Combine(Base, "yedek");
        Directory.CreateDirectory(Root);
        if (copyFixture)
        {
            CopyDirectory(TestSupport.FixtureVault, Root);
        }
    }

    public string Base { get; }

    public string Root { get; }

    public string BackupDir { get; }

    public TestClock Clock { get; } = new();

    public VaultWriter Writer(string source = JournalSources.User) => new(Root, BackupDir, source, Clock);

    public VaultSnapshot Snapshot() => VaultIndex.Build(new DiskVaultSource(Root));

    public string Full(string rel) => Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));

    public void Write(string rel, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(rel))!);
        File.WriteAllText(Full(rel), text, new System.Text.UTF8Encoding(false));
    }

    public void WriteBytes(string rel, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(rel))!);
        File.WriteAllBytes(Full(rel), bytes);
    }

    public string Read(string rel) => File.ReadAllText(Full(rel));

    public byte[] Bytes(string rel) => File.ReadAllBytes(Full(rel));

    public bool Exists(string rel) => File.Exists(Full(rel));

    /// <summary>".iplik" dışındaki bütün dosyaların göreli yol → içerik eşlemi.</summary>
    public SortedDictionary<string, string> Contents()
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(Root, file).Replace('\\', '/');
            if (!rel.StartsWith(".iplik/", StringComparison.Ordinal))
            {
                result[rel] = Convert.ToBase64String(File.ReadAllBytes(file));
            }
        }

        return result;
    }

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(Base))
            {
                return;
            }

            // Önce bağlantı noktalarını (hedeflerine girmeden) kaldır, sonra klasörü sil.
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(Base));
            while (stack.Count > 0)
            {
                foreach (var sub in stack.Pop().EnumerateDirectories())
                {
                    if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        sub.Attributes = FileAttributes.Normal | FileAttributes.Directory;
                        sub.Delete(recursive: false);
                    }
                    else
                    {
                        stack.Push(sub);
                    }
                }
            }

            Directory.Delete(Base, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // TEMP altında artık kalabilir; testin sonucunu etkilemez.
        }
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (string dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        }

        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
        }
    }

    /// <summary>Dizin bağlantı noktası (junction) oluşturur; yönetici izni gerektirmez. Başarısızsa false.</summary>
    public static bool TryCreateJunction(string link, string target)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var p = System.Diagnostics.Process.Start(psi)!;
            p.WaitForExit(10_000);
            return Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}

internal sealed class TestClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Advance(TimeSpan by) => UtcNow += by;
}
