using System.Diagnostics;
using System.Text;
using Iplik.Core.Index;
using Iplik.Core.Search;
using Iplik.Core.Vault;
using Xunit.Abstractions;

namespace Iplik.Tests;

/// <summary>
/// 5.000 notluk üretilmiş kasada dizinleme ve arama ölçümü. Sonuçlar test çıktısına yazılır.
/// Eşikler yalnız felaket gerilemelerini yakalamak için geniştir; SPEC hedefi arama p95 &lt; 50 ms'dir (7. taşta README'ye).
/// </summary>
public class PerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output) => _output = output;

    private static readonly string[] Words =
    {
        "proje", "karar", "toplantı", "çay", "kahve", "şartname", "yazılım", "ağaç", "dizin", "bağlantı",
        "öneri", "güncelleme", "İstanbul", "Iğdır", "ışık", "gölge", "kod", "test", "ölçüm", "hız",
        "not", "fikir", "zaman", "günlük", "rapor", "müşteri", "sunucu", "istemci", "arayüz", "çekirdek",
    };

    internal static MemoryVaultSource Generate(int count, int seed = 42)
    {
        var rng = new Random(seed);
        var src = new MemoryVaultSource();
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            sb.Clear();
            sb.Append("# Not ").Append(i).Append('\n');
            if (i % 10 == 0)
            {
                sb.Append("---\ntags: [deneme").Append(i % 7).Append("]\n---\n");
            }

            int words = 150 + rng.Next(200);
            for (int w = 0; w < words; w++)
            {
                sb.Append(Words[rng.Next(Words.Length)]).Append(w % 12 == 11 ? '\n' : ' ');
                if (rng.Next(40) == 0)
                {
                    sb.Append("[[Not ").Append(rng.Next(count + 50)).Append("]] ");
                }

                if (rng.Next(80) == 0)
                {
                    sb.Append("#etiket").Append(rng.Next(30)).Append(' ');
                }
            }

            src.Add($"Klasör{i % 20}/Not {i}.md", sb.ToString(), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i));
        }

        return src;
    }

    [Fact]
    public void Index_and_search_5000_notes()
    {
        var src = Generate(5000);
        var sw = Stopwatch.StartNew();
        var snapshot = VaultIndex.Build(src);
        sw.Stop();
        long buildMs = sw.ElapsedMilliseconds;
        Assert.Equal(5000, snapshot.Count);

        string[] queries =
        {
            "kahve", "çay şartname", "ISIK", "\"karar toplantı\"", "proje -kahve", "etiket:etiket3", "yol:Klasör3/ arayüz",
            "olmayankelime", "istanbul igdir", "müşteri sunucu istemci",
        };

        // Isınma
        foreach (string q in queries)
        {
            VaultSearch.Run(snapshot, q, 50);
        }

        var times = new List<double>();
        for (int round = 0; round < 20; round++)
        {
            foreach (string q in queries)
            {
                sw.Restart();
                VaultSearch.Run(snapshot, q, 50);
                sw.Stop();
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
        }

        times.Sort();
        double avg = times.Average();
        double p95 = times[(int)(times.Count * 0.95) - 1];
        double max = times[^1];

        var qsTimes = new List<double>();
        foreach (string q in new[] { "not 12", "n4", "klasör3/not 1", "zzz", "not 4999" })
        {
            for (int r = 0; r < 10; r++)
            {
                sw.Restart();
                QuickSwitcher.Match(snapshot, q, 20);
                sw.Stop();
                qsTimes.Add(sw.Elapsed.TotalMilliseconds);
            }
        }

        qsTimes.Sort();
        double qsP95 = qsTimes[(int)(qsTimes.Count * 0.95) - 1];

        sw.Restart();
        var mentions = snapshot.UnlinkedMentions("Klasör1/Not 1.md");
        sw.Stop();
        double mentionsMs = sw.Elapsed.TotalMilliseconds;

        _output.WriteLine($"Notlar: {snapshot.Count}, toplam {snapshot.Notes.Sum(n => n.Length) / 1024} KB metin, {Environment.ProcessorCount} mantıksal çekirdek");
        _output.WriteLine($"Dizinleme (bellekten, ayrıştırma + bağlantı çözümü): {buildMs} ms");
        _output.WriteLine($"Tam metin arama ({times.Count} sorgu): ortalama {avg:F2} ms, p95 {p95:F2} ms, en kötü {max:F2} ms");
        _output.WriteLine($"Hızlı geçiş p95: {qsP95:F2} ms");
        _output.WriteLine($"Bağlanmamış anmalar ('Not 1', {mentions.Count} sonuç): {mentionsMs:F2} ms");

        Assert.True(buildMs < 30_000, $"Dizinleme çok yavaş: {buildMs} ms");
        Assert.True(p95 < 250, $"Arama p95 çok yavaş: {p95:F2} ms");
        Assert.True(qsP95 < 250, $"Hızlı geçiş p95 çok yavaş: {qsP95:F2} ms");
    }

    [Fact]
    public void Mcp_calls_on_5000_notes_on_disk()
    {
        using var v = new TempVault();
        var src = Generate(5000);
        foreach (var f in src.EnumerateNotes())
        {
            v.Write(f.Path, src.ReadText(f.Path)!);
        }

        var sw = Stopwatch.StartNew();
        var service = new Iplik.Mcp.VaultService(v.Root, settingsPath: null, v.BackupDir, new Iplik.Mcp.AccessLog(null));
        long startMs = sw.ElapsedMilliseconds;
        var tools = new Iplik.Mcp.IplikReadTools(service);
        tools.Search("kahve"); // ısınma

        var calls = new List<(string Name, double Ms)>();
        void Time(string name, Action call)
        {
            for (int i = 0; i < 10; i++)
            {
                sw.Restart();
                call();
                sw.Stop();
                calls.Add((name, sw.Elapsed.TotalMilliseconds));
            }
        }

        Time("notlari_ara", () => tools.Search("çay şartname"));
        Time("notu_oku", () => tools.Read("Klasör3/Not 123.md"));
        Time("baglantilar", () => tools.Links("Klasör3/Not 123.md"));
        Time("not_listesi", () => tools.List(klasor: "Klasör7"));
        Time("etiketler", () => tools.Tags());

        _output.WriteLine($"MCP sunucusu açılışı (5.000 not, diskten): {startMs} ms");
        foreach (var g in calls.GroupBy(c => c.Name))
        {
            var ms = g.Select(c => c.Ms).OrderBy(x => x).ToList();
            _output.WriteLine($"{g.Key}: ortalama {ms.Average():F1} ms, en kötü {ms[^1]:F1} ms");
        }

        double worst = calls.Max(c => c.Ms);
        Assert.True(worst < 1000, $"MCP çağrısı çok yavaş: {worst:F1} ms");
    }
}
