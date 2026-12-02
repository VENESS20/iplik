namespace Iplik.Core.Graph;

public sealed record LayoutOptions(int Iterations = 250, double Size = 1000, double Gravity = 0.06)
{
    public static readonly LayoutOptions Default = new();
}

/// <summary>Düğüm konumları (<see cref="GraphModel.Nodes"/> sırasıyla), [0, Size] aralığında.</summary>
public sealed record GraphLayout(double[] X, double[] Y)
{
    public int Count => X.Length;
}

/// <summary>
/// Belirlenimci kuvvet yönelimli yerleşim (Fruchterman–Reingold, ızgara ile yaklaşık itme).
/// Rastgelelik yoktur: başlangıç konumları ayçiçeği (phyllotaxis) sarmalıdır ve her adım aynı sırayla hesaplanır;
/// aynı grafik her zaman aynı yerleşimi verir. İtme yalnız komşu ızgara hücrelerindeki düğümler arasında
/// hesaplanır (ortalama O(n) adım başına).
/// </summary>
public static class ForceLayout
{
    /// <param name="pinned">Sabitlenecek düğümler (indis → konum), örn. kullanıcının sürüklediği düğümler.</param>
    public static GraphLayout Compute(GraphModel graph, LayoutOptions? options = null, CancellationToken cancellationToken = default,
        IReadOnlyDictionary<int, (double X, double Y)>? pinned = null)
    {
        var o = options ?? LayoutOptions.Default;
        int n = graph.Nodes.Count;
        var x = new double[n];
        var y = new double[n];
        if (n == 0)
        {
            return new GraphLayout(x, y);
        }

        double size = o.Size;
        double center = size / 2;
        double k = Math.Sqrt(size * size / n) * 0.9; // ideal kenar uzunluğu

        // Ayçiçeği sarmalı: derecesi yüksek düğümler (önce gelirler) merkeze yakın başlar.
        var order = Enumerable.Range(0, n)
            .OrderByDescending(i => graph.Nodes[i].Degree)
            .ThenBy(i => i)
            .ToArray();
        double golden = Math.PI * (3 - Math.Sqrt(5));
        for (int r = 0; r < n; r++)
        {
            int i = order[r];
            double radius = size * 0.45 * Math.Sqrt((r + 0.5) / n);
            x[i] = center + radius * Math.Cos(r * golden);
            y[i] = center + radius * Math.Sin(r * golden);
        }

        bool[] fixedNode = new bool[n];
        if (pinned is not null)
        {
            foreach (var (i, p) in pinned)
            {
                if (i >= 0 && i < n)
                {
                    x[i] = p.X;
                    y[i] = p.Y;
                    fixedNode[i] = true;
                }
            }
        }

        if (n == 1)
        {
            return new GraphLayout(x, y);
        }

        var dx = new double[n];
        var dy = new double[n];
        double cell = 2 * k;
        int gridSize = Math.Max(1, (int)Math.Ceiling(size * 2 / cell));
        var buckets = new Dictionary<long, List<int>>();
        double startTemp = size / 10;

        // Büyük grafiklerde adım sayısı sınırlanır (1.000+ düğümde 160 adım yerleşimi pek değiştirmez, süreyi yarıya indirir).
        int iterations = n > 1000 ? Math.Min(o.Iterations, 160) : o.Iterations;
        for (int iter = 0; iter < iterations; iter++)
        {
            if ((iter & 15) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            Array.Clear(dx);
            Array.Clear(dy);

            // Izgara: her düğüm, konumunun hücresine (ızgara alanı genişletilmiş; dışarıdakiler kenar hücrelerde).
            foreach (var list in buckets.Values)
            {
                list.Clear();
            }

            for (int i = 0; i < n; i++)
            {
                long key = CellKey(x[i], y[i], cell, gridSize, size);
                if (!buckets.TryGetValue(key, out var list))
                {
                    buckets[key] = list = new List<int>(8);
                }

                list.Add(i);
            }

            // İtme: k² / d, yalnız 3x3 komşu hücre. Her düğüm yalnız KENDİ kuvvetini, sabit sırayla toplar;
            // bu yüzden paralel çalışma sonucu değiştirmez (belirlenimci).
            var parallel = new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
            Parallel.For(0, n, parallel, i =>
            {
                int cx = CellCoord(x[i], cell, gridSize, size);
                int cy = CellCoord(y[i], cell, gridSize, size);
                double fx = 0, fy = 0;
                for (int ox = -1; ox <= 1; ox++)
                {
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        if (!buckets.TryGetValue(Pack(cx + ox, cy + oy), out var list))
                        {
                            continue;
                        }

                        foreach (int j in list)
                        {
                            if (j == i)
                            {
                                continue;
                            }

                            double ddx = x[i] - x[j];
                            double ddy = y[i] - y[j];
                            double d2 = (ddx * ddx) + (ddy * ddy);
                            if (d2 < 0.01)
                            {
                                // Çakışan düğümler: belirlenimci küçük ayırma (i ile j için ters yönde).
                                int a = Math.Min(i, j), b = Math.Max(i, j);
                                double sx = ((a * 7919) % 13) - 6 + 0.5;
                                double sy = ((b * 104729) % 13) - 6 + 0.5;
                                ddx = i < j ? sx : -sx;
                                ddy = i < j ? sy : -sy;
                                d2 = (ddx * ddx) + (ddy * ddy);
                            }

                            if (d2 > cell * cell)
                            {
                                continue;
                            }

                            double f = k * k / d2;
                            fx += ddx * f;
                            fy += ddy * f;
                        }
                    }
                }

                dx[i] = fx;
                dy[i] = fy;
            });

            // Çekme: d² / k, kenar ağırlığıyla hafifçe artar.
            foreach (var e in graph.Edges)
            {
                double ddx = x[e.From] - x[e.To];
                double ddy = y[e.From] - y[e.To];
                double d = Math.Sqrt((ddx * ddx) + (ddy * ddy)) + 0.01;
                double f = d / k * (1 + Math.Log(e.Weight));
                dx[e.From] -= ddx * f;
                dy[e.From] -= ddy * f;
                dx[e.To] += ddx * f;
                dy[e.To] += ddy * f;
            }

            // Merkeze çekim (bağlantısız düğümler dağılmasın) ve sıcaklıkla sınırlı adım.
            double temp = startTemp * (1 - ((double)iter / iterations)) + 0.5;
            for (int i = 0; i < n; i++)
            {
                if (fixedNode[i])
                {
                    continue;
                }

                dx[i] += (center - x[i]) * o.Gravity * k / size * 10;
                dy[i] += (center - y[i]) * o.Gravity * k / size * 10;
                double len = Math.Sqrt((dx[i] * dx[i]) + (dy[i] * dy[i]));
                if (len > 0)
                {
                    double step = Math.Min(len, temp);
                    x[i] += dx[i] / len * step;
                    y[i] += dy[i] / len * step;
                }
            }
        }

        Normalize(x, y, size, fixedNode);
        return new GraphLayout(x, y);
    }

    /// <summary>Yerleşimi [5%, 95%] aralığına sığdırır (sabitlenmiş düğüm yoksa).</summary>
    private static void Normalize(double[] x, double[] y, double size, bool[] fixedNode)
    {
        if (fixedNode.Any(f => f) || x.Length < 2)
        {
            return;
        }

        double minX = x.Min(), maxX = x.Max(), minY = y.Min(), maxY = y.Max();
        double span = Math.Max(Math.Max(maxX - minX, maxY - minY), 1e-6);
        double scale = size * 0.9 / span;
        double offX = (size - ((maxX - minX) * scale)) / 2;
        double offY = (size - ((maxY - minY) * scale)) / 2;
        for (int i = 0; i < x.Length; i++)
        {
            x[i] = ((x[i] - minX) * scale) + offX;
            y[i] = ((y[i] - minY) * scale) + offY;
        }
    }

    private static int CellCoord(double v, double cell, int grid, double size)
        => Math.Clamp((int)Math.Floor((v + (size / 2)) / cell), -1, grid + 1);

    private static long CellKey(double x, double y, double cell, int grid, double size)
        => Pack(CellCoord(x, cell, grid, size), CellCoord(y, cell, grid, size));

    private static long Pack(int a, int b) => ((long)a << 32) ^ (uint)b;
}
