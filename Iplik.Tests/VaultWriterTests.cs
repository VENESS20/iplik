using System.Text;
using Iplik.Core.Writing;

namespace Iplik.Tests;

public class VaultWriterTests
{
    private static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };

    [Fact]
    public void Create_never_overwrites()
    {
        using var v = new TempVault();
        var w = v.Writer();
        var r1 = w.Create("Klasör/Yeni.md", "ilk\r\nsatır");
        Assert.True(r1.Success);
        Assert.Equal("Klasör/Yeni.md", r1.Path);
        Assert.Equal("ilk\nsatır", v.Read("Klasör/Yeni.md")); // yeni dosya: BOM'suz, LF

        var r2 = w.Create("klasör/yeni.md", "ikinci");
        Assert.False(r2.Success);
        Assert.Equal(WriteError.AlreadyExists, r2.Error);
        Assert.Equal("ilk\nsatır", v.Read("Klasör/Yeni.md"));
    }

    [Fact]
    public void Invalid_paths_never_touch_disk()
    {
        using var v = new TempVault();
        var w = v.Writer();
        foreach (string bad in new[] { "../dışarı.md", "C:\\x.md", ".iplik/gunluk.md", "x.txt", "CON.md" })
        {
            Assert.Equal(WriteError.InvalidPath, w.Create(bad, "x").Error);
            Assert.Equal(WriteError.InvalidPath, w.Save(bad, "x").Error);
            Assert.Equal(WriteError.InvalidPath, w.Append(bad, "x").Error);
            Assert.Equal(WriteError.InvalidPath, w.MoveToTrash(bad).Error);
        }

        Assert.False(File.Exists(Path.Combine(v.Base, "dışarı.md")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(v.Root));
    }

    [Fact]
    public void Save_preserves_bom_and_crlf()
    {
        using var v = new TempVault();
        v.WriteBytes("BOM.md", Bom.Concat(Encoding.UTF8.GetBytes("a\r\nb\r\n")).ToArray());
        v.WriteBytes("LF.md", Encoding.UTF8.GetBytes("a\nb\n"));
        var w = v.Writer();

        Assert.True(w.Save("BOM.md", "x\ny\nçay\n").Success);
        Assert.Equal(Bom.Concat(Encoding.UTF8.GetBytes("x\r\ny\r\nçay\r\n")).ToArray(), v.Bytes("BOM.md"));

        Assert.True(w.Save("LF.md", "\uFEFFx\r\ny").Success);
        Assert.Equal(Encoding.UTF8.GetBytes("x\ny"), v.Bytes("LF.md"));
    }

    [Fact]
    public void Save_without_changes_writes_nothing()
    {
        using var v = new TempVault();
        v.Write("A.md", "aynı\n");
        var w = v.Writer();
        var r = w.Save("A.md", "aynı\n");
        Assert.True(r.Success);
        Assert.Null(r.Entry);
        Assert.Empty(w.Journal());
    }

    [Fact]
    public void Save_detects_external_change()
    {
        using var v = new TempVault();
        v.Write("A.md", "bir");
        var stamp = File.GetLastWriteTimeUtc(v.Full("A.md"));
        File.SetLastWriteTimeUtc(v.Full("A.md"), stamp.AddSeconds(5)); // başka program yazdı
        var w = v.Writer();
        var r = w.Save("A.md", "benim", expectedModifiedUtc: stamp);
        Assert.Equal(WriteError.Conflict, r.Error);
        Assert.Equal("bir", v.Read("A.md"));
        Assert.True(w.Save("A.md", "benim", File.GetLastWriteTimeUtc(v.Full("A.md"))).Success);
    }

    [Fact]
    public void Save_creates_missing_file_and_keeps_backups()
    {
        using var v = new TempVault();
        var w = v.Writer();
        Assert.Equal(JournalKind.Create, w.Save("Yeni.md", "0").Entry!.Kind);
        for (int i = 1; i <= 25; i++)
        {
            v.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(w.Save("Yeni.md", i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Success);
        }

        Assert.Equal("25", v.Read("Yeni.md"));
        Assert.Equal(BackupStore.KeepPerNote, w.Backups.CountFor("Yeni.md"));
        Assert.False(Directory.Exists(Path.Combine(v.Root, "yedek")));
        Assert.Empty(Directory.GetFiles(v.Root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Append_to_end_and_under_heading()
    {
        using var v = new TempVault();
        v.WriteBytes("N.md", Encoding.UTF8.GetBytes("# Başlık\r\nmetin\r\n\r\n## Alt\r\nalt metin\r\n\r\n# Sonraki\r\nson"));
        var w = v.Writer();

        Assert.True(w.Append("N.md", "sona eklendi").Success);
        Assert.True(w.Append("N.md", "- madde", underHeading: "başlık").Success);
        Assert.True(w.Append("N.md", "alta", underHeading: "## Alt").Success);
        Assert.Equal(WriteError.HeadingNotFound, w.Append("N.md", "x", underHeading: "Yok").Error);
        Assert.Equal(WriteError.NotFound, w.Append("Yok.md", "x").Error);

        // "Başlık" bölümü alt başlıkları da kapsar: ekleme bir sonraki 1. düzey başlıktan önce yapılır.
        string expected = "# Başlık\r\nmetin\r\n\r\n## Alt\r\nalt metin\r\n- madde\r\nalta\r\n\r\n# Sonraki\r\nson\r\nsona eklendi\r\n";
        Assert.Equal(expected, v.Read("N.md"));
    }

    [Fact]
    public void Trash_restore_and_purge()
    {
        using var v = new TempVault();
        v.Write("K/A.md", "a");
        var w = v.Writer();

        var trashed = w.MoveToTrash("K/A.md");
        Assert.True(trashed.Success);
        Assert.Equal(".iplik/cop/K/A.md", trashed.Path);
        Assert.False(v.Exists("K/A.md"));
        Assert.Equal("a", v.Read(".iplik/cop/K/A.md"));

        v.Write("K/A.md", "yeni a");
        var second = w.MoveToTrash("K/A.md");
        Assert.Equal(".iplik/cop/K/A (2).md", second.Path);
        Assert.Equal(2, w.ListTrash().Count);

        v.Write("K/A.md", "üçüncü");
        Assert.Equal(WriteError.AlreadyExists, w.RestoreFromTrash(".iplik/cop/K/A.md").Error);
        File.Delete(v.Full("K/A.md"));
        Assert.True(w.RestoreFromTrash(".iplik/cop/K/A.md").Success);
        Assert.Equal("a", v.Read("K/A.md"));

        v.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Equal(1, w.PurgeTrash(30));
        Assert.Empty(w.ListTrash());
        Assert.False(v.Exists(".iplik/cop/K/A (2).md"));
        Assert.True(v.Exists("K/A.md")); // kasadaki not etkilenmez
    }

    [Fact]
    public void Delete_forever_only_affects_trash()
    {
        using var v = new TempVault();
        v.Write("A.md", "a");
        var w = v.Writer();
        Assert.Equal(WriteError.NotFound, w.DeleteForever("A.md").Error);
        Assert.Equal(WriteError.NotFound, w.DeleteForever(".iplik/cop/../../A.md").Error);
        Assert.True(v.Exists("A.md"));

        string trashPath = w.MoveToTrash("A.md").Path!;
        Assert.True(w.DeleteForever(trashPath).Success);
        Assert.False(v.Exists(trashPath));
        Assert.Empty(w.ListTrash());
    }

    [Fact]
    public void Journal_records_source_and_persists()
    {
        using var v = new TempVault();
        v.Writer(JournalSources.Claude).Create("C.md", "claude yazdı");
        v.Writer().Create("K.md", "ben yazdım");
        var journal = v.Writer().Journal();
        Assert.Equal(new[] { ("K.md", JournalSources.User), ("C.md", JournalSources.Claude) }, journal.Select(e => (e.Changes[0].Path!, e.Source)));
        Assert.Contains("\"Kind\": \"Create\"", File.ReadAllText(v.Full(".iplik/gunluk.json")));
    }

    [Fact]
    public void Undo_save_append_create_trash_and_restore()
    {
        using var v = new TempVault();
        v.WriteBytes("A.md", Bom.Concat(Encoding.UTF8.GetBytes("bir\r\n")).ToArray());
        byte[] original = v.Bytes("A.md");
        var w = v.Writer();

        w.Save("A.md", "iki\n");
        w.Append("A.md", "üç");
        Assert.True(w.UndoLast().Success);
        Assert.Equal(Bom.Concat(Encoding.UTF8.GetBytes("iki\r\n")).ToArray(), v.Bytes("A.md"));
        Assert.True(w.UndoLast().Success);
        Assert.Equal(original, v.Bytes("A.md"));

        w.Create("B.md", "b");
        Assert.True(w.UndoLast().Success);
        Assert.False(v.Exists("B.md"));
        Assert.Single(w.ListTrash()); // oluşturmanın geri alınması da silmez, çöpe taşır

        string trash = w.MoveToTrash("A.md").Path!;
        Assert.True(w.UndoLast().Success);
        Assert.Equal(original, v.Bytes("A.md"));
        Assert.False(v.Exists(trash));

        string trashB = w.ListTrash()[0].TrashPath;
        Assert.True(w.RestoreFromTrash(trashB).Success);
        Assert.True(v.Exists("B.md"));
        Assert.True(w.UndoLast().Success);
        Assert.False(v.Exists("B.md"));
    }

    [Fact]
    public void Undo_refuses_when_file_changed_afterwards()
    {
        using var v = new TempVault();
        v.Write("A.md", "bir");
        var w = v.Writer();
        var saved = w.Save("A.md", "iki");
        v.Write("A.md", "dışarıdan üç");
        var undo = w.Undo(saved.Entry!.Id);
        Assert.Equal(WriteError.Conflict, undo.Error);
        Assert.Equal("dışarıdan üç", v.Read("A.md"));
    }

    [Fact]
    public void Undo_twice_and_undo_of_undo_are_rejected()
    {
        using var v = new TempVault();
        v.Write("A.md", "bir");
        var w = v.Writer();
        var saved = w.Save("A.md", "iki");
        var undo = w.Undo(saved.Entry!.Id);
        Assert.True(undo.Success);
        Assert.Equal(WriteError.NothingToUndo, w.Undo(saved.Entry.Id).Error);
        Assert.Equal(WriteError.NothingToUndo, w.Undo(undo.Entry!.Id).Error);
        Assert.Equal(WriteError.NothingToUndo, w.Undo("yok").Error);
        Assert.Equal("bir", v.Read("A.md"));
    }

    [Fact]
    public void UndoLast_can_be_limited_to_claude()
    {
        using var v = new TempVault();
        v.Writer(JournalSources.Claude).Create("C.md", "c");
        v.Writer().Create("K.md", "k");
        Assert.True(v.Writer().UndoLast(JournalSources.Claude).Success);
        Assert.False(v.Exists("C.md"));
        Assert.True(v.Exists("K.md"));
    }

    [Fact]
    public void Corrupt_state_files_are_set_aside_not_fatal()
    {
        using var v = new TempVault();
        v.Write(".iplik/gunluk.json", "{ bozuk");
        v.Write(".iplik/cop.json", "[");
        var w = v.Writer();
        Assert.True(w.Create("A.md", "a").Success);
        Assert.Single(w.Journal());
        Assert.NotEmpty(Directory.GetFiles(v.Full(".iplik"), "gunluk.json.bozuk-*"));
    }

    [Fact]
    public async Task Concurrent_writers_do_not_lose_journal_entries()
    {
        using var v = new TempVault();
        var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(() =>
        {
            var w = new VaultWriter(v.Root, v.BackupDir, i % 2 == 0 ? JournalSources.User : JournalSources.Claude);
            return w.Create($"Not {i}.md", i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Success;
        })).ToArray();
        bool[] results = await Task.WhenAll(tasks);
        Assert.All(results, Assert.True);
        Assert.Equal(20, v.Writer().Journal().Count);
    }

    [Fact]
    public void Text_format_detection()
    {
        Assert.Equal(new TextFormat(false, false), TextFormat.Detect(Array.Empty<byte>()));
        Assert.Equal(new TextFormat(true, true), TextFormat.Detect(Bom.Concat(Encoding.UTF8.GetBytes("a\r\nb\r\nc\n")).ToArray()));
        Assert.Equal(new TextFormat(false, false), TextFormat.Detect(Encoding.UTF8.GetBytes("a\r\nb\nc\n")));
        Assert.Equal("çay", TextFormat.Decode(Bom.Concat(Encoding.UTF8.GetBytes("çay")).ToArray()));
    }

    [Fact]
    public void State_files_with_utf8_bom_are_read()
    {
        using var v = new TempVault();
        v.Writer().Create("A.md", "a");
        string journal = v.Full(".iplik/gunluk.json");
        File.WriteAllBytes(journal, Bom.Concat(File.ReadAllBytes(journal)).ToArray());
        Assert.Single(v.Writer().Journal());
        Assert.Empty(Directory.GetFiles(v.Full(".iplik"), "gunluk.json.bozuk-*"));
    }
}
