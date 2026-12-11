using Iplik.Core.Index;
using Iplik.Core.Vault;

namespace Iplik.Tests;

public class IncrementalAndCacheTests
{
    /// <summary>İki görüntünün dışarıdan görülebilen her şeyi aynı mı?</summary>
    private static void AssertEquivalent(VaultSnapshot expected, VaultSnapshot actual, string context)
    {
        Assert.True(expected.Notes.Select(n => n.Path).SequenceEqual(actual.Notes.Select(n => n.Path)), context + ": not listesi farklı");
        foreach (var n in expected.Notes)
        {
            var a = expected.OutgoingLinks(n.Path).Select(r => (r.Target?.Path, r.GhostKey, r.Ambiguous, r.Link.Span));
            var b = actual.OutgoingLinks(n.Path).Select(r => (r.Target?.Path, r.GhostKey, r.Ambiguous, r.Link.Span));
            Assert.True(a.SequenceEqual(b), $"{context}: {n.Path} bağlantıları farklı");
            Assert.Equal(expected.Backlinks(n.Path).Count, actual.Backlinks(n.Path).Count);
            Assert.Equal(n.Text, actual.TryGet(n.Path)!.Text);
        }

        Assert.Equal(expected.Ghosts().Select(g => (g.Key, g.References.Count)), actual.Ghosts().Select(g => (g.Key, g.References.Count)));
        Assert.Equal(expected.Tags(), actual.Tags());
    }

    [Fact]
    public void Random_change_sequences_match_full_rebuild()
    {
        var rng = new Random(20261201);
        string[] names = { "Ana", "Çay", "Cay", "İsmail", "ismail2", "Proje", "Bağlam", "Not", "Kahve", "Emre" };
        string[] folders = { "", "A/", "B/", "A/İç/" };
        var src = new MemoryVaultSource();
        var paths = new List<string>();
        var clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        string RandomText()
        {
            var parts = new List<string>();
            for (int i = rng.Next(1, 6); i > 0; i--)
            {
                string n = names[rng.Next(names.Length)];
                parts.Add(rng.Next(5) switch
                {
                    0 => $"[[{n}]]",
                    1 => $"[[{folders[rng.Next(folders.Length)]}{n}|takma]]",
                    2 => $"#{n.ToLowerInvariant()}",
                    3 => $"[md]({n}.md)",
                    _ => $"`[[{n}]]` düz {n}",
                });
            }

            string fm = rng.Next(4) == 0 ? $"---\naliases: [{names[rng.Next(names.Length)]}x]\n---\n" : string.Empty;
            return fm + string.Join(' ', parts);
        }

        string NewPath() => folders[rng.Next(folders.Length)] + names[rng.Next(names.Length)] + rng.Next(3) + ".md";

        for (int i = 0; i < 15; i++)
        {
            string p = NewPath();
            src.Add(p, RandomText(), clock);
            if (!paths.Contains(p, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(p);
            }
        }

        var snapshot = VaultIndex.Build(src);
        for (int round = 0; round < 60; round++)
        {
            var changes = new List<VaultChange>();
            for (int k = rng.Next(1, 5); k > 0; k--)
            {
                clock = clock.AddMinutes(1);
                int op = paths.Count == 0 ? 0 : rng.Next(4);
                switch (op)
                {
                    case 0:
                    {
                        string p = NewPath();
                        bool existed = src.GetInfo(p) is not null;
                        src.Add(p, RandomText(), clock);
                        if (!existed)
                        {
                            paths.Add(p);
                        }

                        changes.Add(new VaultChange(existed ? VaultChangeKind.Changed : VaultChangeKind.Created, p));
                        break;
                    }

                    case 1:
                    {
                        string p = paths[rng.Next(paths.Count)];
                        src.Add(p, RandomText(), clock);
                        changes.Add(new VaultChange(VaultChangeKind.Changed, p));
                        break;
                    }

                    case 2:
                    {
                        string p = paths[rng.Next(paths.Count)];
                        src.Remove(p);
                        paths.Remove(p);
                        changes.Add(new VaultChange(VaultChangeKind.Deleted, p));
                        break;
                    }

                    default:
                    {
                        string from = paths[rng.Next(paths.Count)];
                        string to = NewPath();
                        if (src.GetInfo(to) is not null)
                        {
                            break;
                        }

                        string text = src.ReadText(from)!;
                        src.Remove(from);
                        src.Add(to, text, clock);
                        paths.Remove(from);
                        paths.Add(to);
                        changes.Add(new VaultChange(VaultChangeKind.Renamed, to, from));
                        break;
                    }
                }
            }

            snapshot = snapshot.Apply(changes, src);
            AssertEquivalent(VaultIndex.Build(src), snapshot, $"tur {round}");
            Assert.True(snapshot.Stats.FilesRead <= changes.Count);
        }
    }

    [Fact]
    public void Apply_ignores_non_notes_and_ignored_folders()
    {
        var src = new MemoryVaultSource().Add("A.md", "[[B]]");
        var s = VaultIndex.Build(src);
        src.Add(".obsidian/B.md", "x").Add("B.txt", "x").Add("node_modules/B.md", "x");
        var s2 = s.Apply(new[]
        {
            new VaultChange(VaultChangeKind.Created, ".obsidian/B.md"),
            new VaultChange(VaultChangeKind.Created, "B.txt"),
            new VaultChange(VaultChangeKind.Created, "node_modules/B.md"),
            new VaultChange(VaultChangeKind.Deleted, "yok.md"),
        }, src);
        Assert.Single(s2.Notes);
        Assert.Single(s2.Ghosts());
        Assert.Single(s.Notes); // eski görüntü değişmedi
    }

    [Fact]
    public void Apply_on_disk_source()
    {
        using var v = new TempVault(copyFixture: true);
        var src = new DiskVaultSource(v.Root);
        var s = VaultIndex.Build(src);
        v.Write("Kavramlar/Luhmann.md", "# Luhmann");
        File.Move(v.Full("Kişiler/Emre.md"), v.Full("Kişiler/Emre Y.md"));
        File.Delete(v.Full("Kavramlar/Boş.md"));
        var s2 = s.Apply(new[]
        {
            new VaultChange(VaultChangeKind.Created, "Kavramlar/Luhmann.md"),
            new VaultChange(VaultChangeKind.Renamed, "Kişiler/Emre Y.md", "Kişiler/Emre.md"),
            new VaultChange(VaultChangeKind.Deleted, "Kavramlar/Boş.md"),
        }, src);
        AssertEquivalent(VaultIndex.Build(src), s2, "disk");
        // 6 hayalet − Luhmann (artık var) + [[Emre]] ve [[Kişiler/Emre|…]] (not yeniden adlandırıldı, bağlantılar güncellenmedi)
        Assert.Equal(7, s2.Ghosts().Count);
        Assert.Equal(new BuildStats(2, 40), s2.Stats);
    }

    [Fact]
    public void Cache_roundtrip_reuses_unchanged_notes()
    {
        using var v = new TempVault(copyFixture: true);
        var src = new DiskVaultSource(v.Root);
        var first = VaultIndex.Build(src);
        Assert.Equal(new BuildStats(42, 0), first.Stats);

        using var ms = new MemoryStream();
        IndexCache.Save(first, ms);
        ms.Position = 0;
        var cache = IndexCache.TryLoad(ms);
        Assert.NotNull(cache);
        Assert.Equal(42, cache!.Count);

        v.Write("Ana Sayfa.md", "# Değişti\n[[Kahve]]");
        File.SetLastWriteTimeUtc(v.Full("Ana Sayfa.md"), new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var second = VaultIndex.Build(src, cache);
        Assert.Equal(new BuildStats(1, 41), second.Stats);
        AssertEquivalent(VaultIndex.Build(src), second, "önbellek");
    }

    [Fact]
    public void Corrupt_or_foreign_cache_is_ignored()
    {
        Assert.Null(IndexCache.TryLoad(new MemoryStream()));
        Assert.Null(IndexCache.TryLoad(new MemoryStream(new byte[] { 1, 2, 3, 4, 5 })));

        using var ms = new MemoryStream();
        IndexCache.Save(TestSupport.Fixture, ms);
        byte[] bytes = ms.ToArray();
        Assert.Null(IndexCache.TryLoad(new MemoryStream(bytes[..(bytes.Length / 2)])));

        using var other = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(other, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        using (var w = new BinaryWriter(gz))
        {
            w.Write(0x4B4C5049);
            w.Write(999); // gelecek sürüm
        }

        other.Position = 0;
        Assert.Null(IndexCache.TryLoad(other));
    }

    [Fact]
    public void Without_hidden_removes_notes_and_their_traces()
    {
        var s = TestSupport.Fixture;
        var visible = s.WithoutHidden(new ClaudeVisibility(new[] { "Özel", "Arşiv/" }));
        Assert.Null(visible.TryGet("Kavramlar/MCP Güvenliği.md"));
        Assert.Null(visible.TryGet("Özel/Şifreler.md"));
        Assert.Null(visible.TryGet("Arşiv/Eski Fikir.md"));
        Assert.Equal(42 - 4, visible.Count);

        // Gizli nota giden bağlantı hayalet olur; gizli notlardan gelen geri bağlantılar görünmez.
        Assert.Contains(visible.Ghosts(), g => g.Target == "MCP Güvenliği");
        Assert.Equal(17, visible.Backlinks("Ana Sayfa.md").Count);
        Assert.DoesNotContain(visible.Backlinks("Kavramlar/Zettelkasten.md"), b => b.Source.Path.StartsWith("Arşiv/", StringComparison.Ordinal));
        Assert.DoesNotContain(visible.Backlinks("Projeler/İplik/Kararlar.md"), b => b.Source.Path == "Kavramlar/MCP Güvenliği.md");
        Assert.DoesNotContain(Iplik.Core.Search.VaultSearch.Run(visible, "gizli"), h => h.Note.Path.StartsWith("Özel/", StringComparison.Ordinal));

        Assert.Equal(41, s.WithoutHidden(ClaudeVisibility.OnlyFrontmatter).Count);
        var none = TestSupport.Memory(("A.md", "a"));
        Assert.Same(none, none.WithoutHidden(new ClaudeVisibility(new[] { "Yok" })));
        Assert.True(new ClaudeVisibility(new[] { "özel" }).IsHiddenPath("ÖZEL/yeni.md"));
        Assert.False(new ClaudeVisibility(new[] { "Özel" }).IsHiddenPath("Özellikler/x.md"));
    }

    [Fact]
    public void Apply_handles_turkish_ntfs_distinct_filenames()
    {
        using var v = new TempVault();
        v.Write("Ismail.md", "# ASCII I");
        v.Write("İsmail.md", "# Dotted İ");
        var src = new DiskVaultSource(v.Root);
        var s = VaultIndex.Build(src);
        Assert.Equal(2, s.Count);

        v.Write("Yeni.md", "# Yeni");
        var s2 = s.Apply(new[] { new VaultChange(VaultChangeKind.Created, "Yeni.md") }, src);
        Assert.Equal(3, s2.Count);
    }
}
