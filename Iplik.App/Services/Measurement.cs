using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Iplik.App.Services;

/// <summary>Bellek ölçümü ve tepsideyken çalışma kümesinin kırpılması.</summary>
public static class Memory
{
    public sealed record Snapshot(double WorkingSetMb, double PrivateMb, double ManagedHeapMb, double GcCommittedMb);

    public static Snapshot Measure()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        var info = GC.GetGCMemoryInfo();
        return new Snapshot(
            Math.Round(p.WorkingSet64 / 1048576.0, 1),
            Math.Round(p.PrivateMemorySize64 / 1048576.0, 1),
            Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            Math.Round(info.TotalCommittedBytes / 1048576.0, 1));
    }

    /// <summary>
    /// Pencere kapandıktan sonra: yönetilen yığını sıkıştırır ve kullanılmayan sayfaları Windows'a geri verir.
    /// Tepside beklerken bellek izi küçülür; sayfalar gerekirse yeniden yüklenir.
    /// </summary>
    public static void TrimForTray()
    {
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            using var p = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(p.Handle, -1, -1);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ErrorLog.Write("bellek kırpma", ex);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);
}

/// <summary>
/// Ölçüm kipi (<c>--olcum dosya.json [--olcum-sure sn]</c>): dizin hazır olunca hazır olma süresini, pencere açıkken
/// belleği, boşta (dokunulmadan) işlemci kullanımını ve pencere kapatıldıktan sonra tepsideki belleği ölçer,
/// JSON olarak yazar ve uygulamadan çıkar. Ölçüm betiği (<c>araclar/olcum.ps1</c>) bunu kullanır.
/// </summary>
public sealed class MeasurementRun
{
    private readonly string _output;
    private readonly int _idleSeconds;
    private readonly DateTime _processStart = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>Tanılama bilgisi (iş parçacığı sayısı, GC, çizim katmanı).</summary>
    public object? Diagnostics { get; private set; }

    public MeasurementRun(string output, int idleSeconds)
    {
        _output = output;
        _idleSeconds = Math.Clamp(idleSeconds, 5, 600);
    }

    public async Task RunAsync(Func<int> noteCount, Func<Iplik.Core.Index.BuildStats> stats, Action closeWindow, Action exit)
    {
        double readyMs = (DateTime.UtcNow - _processStart).TotalMilliseconds;
        await Task.Delay(TimeSpan.FromSeconds(5));
        var windowOpen = Memory.Measure();
        var gc = GC.GetGCMemoryInfo();
        Diagnostics = new
        {
            Threads = Process.GetCurrentProcess().Threads.Count,
            GcHeapMb = Math.Round(gc.HeapSizeBytes / 1048576.0, 1),
            GcFragmentedMb = Math.Round(gc.FragmentedBytes / 1048576.0, 1),
            RenderTier = System.Windows.Media.RenderCapability.Tier >> 16,
            Modules = Process.GetCurrentProcess().Modules.Count,
        };

        using var p = Process.GetCurrentProcess();
        var cpuStart = p.TotalProcessorTime;
        var wallStart = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(_idleSeconds));
        p.Refresh();
        double cpuPercent = (p.TotalProcessorTime - cpuStart).TotalMilliseconds / (wallStart.Elapsed.TotalMilliseconds * Environment.ProcessorCount) * 100;
        double cpuOneCorePercent = (p.TotalProcessorTime - cpuStart).TotalMilliseconds / wallStart.Elapsed.TotalMilliseconds * 100;

        closeWindow();
        await Task.Delay(TimeSpan.FromSeconds(1));
        Memory.TrimForTray();
        await Task.Delay(TimeSpan.FromSeconds(4));
        var tray = Memory.Measure();

        var result = new
        {
            Notlar = noteCount(),
            DiskOkunan = stats().FilesRead,
            OnbellektenGelen = stats().FilesReused,
            HazirOlmaMs = Math.Round(readyMs),
            PencereAcik = windowOpen,
            BostaSaniye = _idleSeconds,
            BostaCpuYuzdeTumCekirdekler = Math.Round(cpuPercent, 3),
            BostaCpuYuzdeTekCekirdek = Math.Round(cpuOneCorePercent, 3),
            Tepside = tray,
            Cekirdek = Environment.ProcessorCount,
            Tani = Diagnostics,
            Zaman = DateTime.UtcNow,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_output))!);
        await File.WriteAllTextAsync(_output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        exit();
    }
}
