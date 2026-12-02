using Iplik.Core.Settings;
using Iplik.Core.Writing;

namespace Iplik.Tests;

public class DailyNotesTests
{
    private static readonly DateTime Day = new(2026, 12, 2, 9, 5, 0, DateTimeKind.Local);

    [Fact]
    public void Template_placeholders()
    {
        Assert.Equal("# 2026-12-02 09:05 Toplantı / Toplantı",
            NoteTemplates.Expand("# {{tarih}} {{saat}} {{başlık}} / {{baslik}}", Day, "Toplantı"));
        Assert.Equal("{{bilinmeyen}}", NoteTemplates.Expand("{{bilinmeyen}}", Day, "x"));
    }

    [Fact]
    public void Daily_path_and_date_roundtrip()
    {
        var s = new IplikSettings();
        Assert.Equal("Günlük/2026-12-02.md", DailyNotes.PathFor(s, Day));
        Assert.True(DailyNotes.TryGetDate(s, "günlük/2026-12-02.md", out var d));
        Assert.Equal(new DateTime(2026, 12, 2), d);
        Assert.False(DailyNotes.TryGetDate(s, "Kavramlar/2026-12-02.md", out _));
        Assert.False(DailyNotes.TryGetDate(s, "Günlük/Not.md", out _));

        var custom = new IplikSettings { DailyFolder = "", DailyFormat = "dd.MM.yyyy" };
        custom.Normalize();
        Assert.Equal("02.12.2026.md", DailyNotes.PathFor(custom, Day));
    }

    [Fact]
    public void Initial_text_uses_template_when_present()
    {
        var s = new IplikSettings { DailyTemplate = "Şablonlar/Gün.md" };
        var withTemplate = TestSupport.Memory(("Şablonlar/Gün.md", "# {{tarih}}\n## Yapılacaklar\n"));
        Assert.Equal("# 2026-12-02\n## Yapılacaklar\n", DailyNotes.InitialText(s, withTemplate, Day));
        Assert.Equal("# 2026-12-02\n\n", DailyNotes.InitialText(s, TestSupport.Memory(), Day));
        Assert.Equal(new[] { "Gün" }, NoteTemplates.List(withTemplate, s).Select(n => n.Name));
    }

    [Fact]
    public void Entry_format_keeps_multiline_text_indented()
    {
        Assert.Equal("- 09:05 süt al", QuickCapture.FormatEntry("  süt al  ", Day));
        Assert.Equal("- 09:05 (Claude) özet", QuickCapture.FormatEntry("özet", Day, "(Claude) "));
        Assert.Equal("- 09:05 ilk\n  ikinci\n  üçüncü", QuickCapture.FormatEntry("ilk\r\nikinci\nüçüncü\n", Day));
    }

    [Fact]
    public void Capture_creates_daily_note_then_appends()
    {
        using var v = new TempVault();
        var s = new IplikSettings();
        var w = v.Writer();
        Assert.True(QuickCapture.Append(w, s, v.Snapshot(), "bir", Day).Success);
        Assert.True(QuickCapture.Append(w, s, v.Snapshot(), "iki\nüç", Day).Success);
        Assert.Equal("# 2026-12-02\n\n- 09:05 bir\n- 09:05 iki\n  üç\n", v.Read("Günlük/2026-12-02.md"));
        Assert.False(QuickCapture.Append(w, s, v.Snapshot(), "   ", Day).Success);
    }

    [Fact]
    public void Capture_to_inbox()
    {
        using var v = new TempVault();
        var s = new IplikSettings { CaptureTarget = "gelen-kutusu" };
        Assert.Equal("Gelen Kutusu.md", QuickCapture.TargetPath(s, Day));
        Assert.True(QuickCapture.Append(v.Writer(), s, v.Snapshot(), "fikir", Day).Success);
        Assert.Equal("# Gelen Kutusu\n\n- 09:05 fikir\n", v.Read("Gelen Kutusu.md"));
    }
}
