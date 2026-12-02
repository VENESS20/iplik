using Iplik.App.Infrastructure;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.Core.Settings;

namespace Iplik.App.Tests;

/// <summary>Örnek kasanın geçici kopyası + uygulama veri klasörleri (gerçek AppData'ya dokunmaz).</summary>
internal sealed class AppFixture : IDisposable
{
    private static readonly string RepoRoot = FindRoot();

    public AppFixture(bool copyVault = true)
    {
        Base = Path.Combine(Path.GetTempPath(), "iplik-app-test-" + Guid.NewGuid().ToString("N")[..12]);
        Vault = Path.Combine(Base, "kasa");
        Directory.CreateDirectory(Vault);
        if (copyVault)
        {
            Copy(Path.Combine(RepoRoot, "Iplik.Tests", "Data", "ornek-kasa"), Vault);
        }

        Paths = new AppPaths(Path.Combine(Base, "roaming"), Path.Combine(Base, "local"));
        Timers = new ManualDebouncerFactory();
    }

    public string Base { get; }

    public string Vault { get; }

    public AppPaths Paths { get; }

    public ManualDebouncerFactory Timers { get; }

    public string Full(string rel) => Path.Combine(Vault, rel.Replace('/', Path.DirectorySeparatorChar));

    public string Read(string rel) => File.ReadAllText(Full(rel));

    public void Write(string rel, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(rel))!);
        File.WriteAllText(Full(rel), text, new System.Text.UTF8Encoding(false));
    }

    /// <summary>Dosyayı dışarıdan değiştirir ve değişme zamanını kesin olarak ileri alır.</summary>
    public void WriteExternally(string rel, string text)
    {
        var before = File.Exists(Full(rel)) ? File.GetLastWriteTimeUtc(Full(rel)) : DateTime.UtcNow;
        Write(rel, text);
        File.SetLastWriteTimeUtc(Full(rel), before.AddSeconds(5));
    }

    public async Task<(VaultSession Session, MainViewModel Vm)> StartAsync()
    {
        var session = new VaultSession(Vault, Paths, ImmediateDispatcher.Instance, watch: false);
        var vm = new MainViewModel(session, new IplikSettings(), ImmediateDispatcher.Instance, Timers, work =>
        {
            work();
            return Task.CompletedTask;
        });
        await session.StartAsync();
        return (session, vm);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Base, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Iplik.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Iplik.sln bulunamadı.");
    }

    private static void Copy(string from, string to)
    {
        foreach (string d in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        }

        foreach (string f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(f, Path.Combine(to, Path.GetRelativePath(from, f)));
        }
    }
}

internal static class Sta
{
    /// <summary>WPF nesneleri gerektiren kodu STA iş parçacığında çalıştırır.</summary>
    public static T Run<T>(Func<T> func)
    {
        T result = default!;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                result = func();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("STA iş parçacığında hata", error);
        }

        return result;
    }
}
