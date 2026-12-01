using Iplik.Core.Paths;

namespace Iplik.Tests;

public class VaultPathsTests
{
    public static TheoryData<string?, PathError> Rejected => new()
    {
        { null, PathError.Empty },
        { "", PathError.Empty },
        { "   ", PathError.Empty },
        { "./", PathError.Empty },
        { "..", PathError.Traversal },
        { "../dışarı.md", PathError.Traversal },
        { "a/../../dışarı.md", PathError.Traversal },
        { "a/../b.md", PathError.Traversal },
        { "a\\..\\..\\b.md", PathError.Traversal },
        { "/kök.md", PathError.Rooted },
        { "\\kök.md", PathError.Rooted },
        { "C:\\Windows\\win.md", PathError.Rooted },
        { "C:not.md", PathError.Rooted },
        { "c:/x.md", PathError.Rooted },
        { "\\\\sunucu\\pay\\x.md", PathError.Rooted },
        { "//sunucu/pay/x.md", PathError.Rooted },
        { "\\\\?\\C:\\x.md", PathError.Rooted },
        { "not.md:gizli", PathError.InvalidCharacter },
        { "a:b.md", PathError.Rooted }, // Windows'ta "A: sürücüsüne göreli" yol
        { "ab:c.md", PathError.InvalidCharacter },
        { "soru?.md", PathError.InvalidCharacter },
        { "yıldız*.md", PathError.InvalidCharacter },
        { "boru|.md", PathError.InvalidCharacter },
        { "<a>.md", PathError.InvalidCharacter },
        { "tırnak\".md", PathError.InvalidCharacter },
        { "satır\nsonu.md", PathError.InvalidCharacter },
        { "boş\0.md", PathError.InvalidCharacter },
        { "nokta./x.md", PathError.InvalidCharacter },
        { "boşluk /x.md", PathError.InvalidCharacter },
        { "x.md.", PathError.InvalidCharacter },
        { "CON.md", PathError.ReservedName },
        { "con", PathError.ReservedName },
        { "klasör/NUL.md", PathError.ReservedName },
        { "aux.txt.md", PathError.ReservedName },
        { "COM1.md", PathError.ReservedName },
        { "lpt9/x.md", PathError.ReservedName },
        { "COM¹.md", PathError.ReservedName },
        { ".obsidian/x.md", PathError.HiddenOrIgnored },
        { ".iplik/gunluk.md", PathError.HiddenOrIgnored },
        { "a/.git/x.md", PathError.HiddenOrIgnored },
        { ".gizli.md", PathError.HiddenOrIgnored },
        { "node_modules/x.md", PathError.HiddenOrIgnored },
        { "resim.png", PathError.NotANote },
        { "not", PathError.NotANote },
        { "not.md.exe", PathError.NotANote },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Dangerous_paths_are_rejected(string? path, PathError expected)
    {
        using var v = new TempVault();
        Assert.False(VaultPaths.TryResolve(v.Root, path, out var safe, out var error));
        Assert.Null(safe);
        Assert.Equal(expected, error);
    }

    [Fact]
    public void Too_long_segment_and_path_are_rejected()
    {
        using var v = new TempVault();
        Assert.Equal(PathError.TooLong, Error(v, new string('a', 256) + ".md"));
        Assert.Equal(PathError.TooLong, Error(v, string.Join('/', Enumerable.Repeat(new string('b', 200), 25)) + "/x.md"));
    }

    [Theory]
    [InlineData("Not.md", "Not.md")]
    [InlineData("./Klasör/Alt/Not.MD", "Klasör/Alt/Not.MD")]
    [InlineData("Klasör\\Not.md", "Klasör/Not.md")]
    [InlineData("Klasör//Not.md", "Klasör/Not.md")]
    [InlineData("  Projeler/İplik/Bağlam.md  ", "Projeler/İplik/Bağlam.md")]
    [InlineData("v1.2 planı.md", "v1.2 planı.md")]
    [InlineData("Konsol.md", "Konsol.md")]
    [InlineData("COM10.md", "COM10.md")]
    [InlineData("a..b.md", "a..b.md")]
    public void Safe_paths_are_normalized(string path, string expected)
    {
        using var v = new TempVault();
        var safe = VaultPaths.TryResolve(v.Root, path);
        Assert.NotNull(safe);
        Assert.Equal(expected, safe!.Relative);
        Assert.StartsWith(v.Root + Path.DirectorySeparatorChar, safe.Full, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Folders_can_be_validated_without_extension()
    {
        Assert.Equal(PathError.None, VaultPaths.Validate("Projeler/İplik", requireNoteExtension: false, out string rel));
        Assert.Equal("Projeler/İplik", rel);
        Assert.Equal("Projeler/Not.md", VaultPaths.EnsureNoteExtension("Projeler/Not"));
        Assert.Equal("Not.MD", VaultPaths.EnsureNoteExtension("Not.MD"));
    }

    [Fact]
    public void Junctions_on_the_path_are_rejected()
    {
        using var v = new TempVault();
        string outside = Path.Combine(v.Base, "dışarısı");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "sır.md"), "gizli");
        if (!TempVault.TryCreateJunction(v.Full("bağ"), outside))
        {
            return; // Bu ortamda bağlantı noktası oluşturulamıyor; denetim çalıştırılamadı.
        }

        Assert.Equal(PathError.ReparsePoint, Error(v, "bağ/sır.md"));
        Assert.Equal(PathError.ReparsePoint, Error(v, "bağ/yeni.md"));
        Assert.Null(new Iplik.Core.Vault.DiskVaultSource(v.Root).GetInfo("bağ/sır.md"));
        Assert.DoesNotContain(Iplik.Core.Index.VaultIndex.Build(new Iplik.Core.Vault.DiskVaultSource(v.Root)).Notes, n => n.Path.StartsWith("bağ/", StringComparison.Ordinal));
        Assert.Equal(Iplik.Core.Writing.WriteError.InvalidPath, v.Writer().Create("bağ/yeni.md", "x").Error);
        Assert.False(File.Exists(Path.Combine(outside, "yeni.md")));
    }

    private static PathError Error(TempVault v, string path)
    {
        VaultPaths.TryResolve(v.Root, path, out _, out var error);
        return error;
    }
}
