using System.Globalization;
using Iplik.Core.Index;
using Iplik.Core.Vault;

namespace Iplik.Tests;

internal static class TestSupport
{
    private static readonly Lazy<string> RepoRoot = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Iplik.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Iplik.sln bulunamadı.");
    });

    /// <summary>Kaynak ağacındaki örnek kasa (yalnız okunur; testler buraya yazmaz).</summary>
    public static string FixtureVault => Path.Combine(RepoRoot.Value, "Iplik.Tests", "Data", "ornek-kasa");

    public static string ExpectedLinksFile => Path.Combine(RepoRoot.Value, "Iplik.Tests", "Data", "beklenen-baglantilar.tsv");

    private static readonly Lazy<VaultSnapshot> FixtureSnapshot = new(() => VaultIndex.Build(new DiskVaultSource(FixtureVault)));

    public static VaultSnapshot Fixture => FixtureSnapshot.Value;

    public static VaultSnapshot BuildFixtureFresh() => VaultIndex.Build(new DiskVaultSource(FixtureVault));

    public static void InCulture(string name, Action action)
    {
        var oldCulture = CultureInfo.CurrentCulture;
        var oldUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentUICulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = oldCulture;
            CultureInfo.CurrentUICulture = oldUi;
        }
    }

    public static VaultSnapshot Memory(params (string Path, string Text)[] notes)
    {
        var src = new MemoryVaultSource();
        foreach (var (path, text) in notes)
        {
            src.Add(path, text);
        }

        return VaultIndex.Build(src);
    }
}

public class CultureTheoryData : TheoryData<string>
{
    public CultureTheoryData()
    {
        Add("tr-TR");
        Add("en-US");
        Add("");
    }
}
