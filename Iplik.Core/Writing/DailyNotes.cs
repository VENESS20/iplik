using System.Globalization;
using Iplik.Core.Index;
using Iplik.Core.Settings;
using Iplik.Core.Vault;

namespace Iplik.Core.Writing;

/// <summary>Şablon yer tutucuları: <c>{{tarih}}</c> (yyyy-MM-dd), <c>{{saat}}</c> (SS:dd), <c>{{başlık}}</c> / <c>{{baslik}}</c>.</summary>
public static class NoteTemplates
{
    public static string Expand(string template, DateTime local, string title)
        => template
            .Replace("{{tarih}}", local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{saat}}", local.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{başlık}}", title, StringComparison.Ordinal)
            .Replace("{{baslik}}", title, StringComparison.Ordinal);

    /// <summary>Şablon klasöründeki notlar (ada göre sıralı).</summary>
    public static IReadOnlyList<NoteEntry> List(VaultSnapshot snapshot, IplikSettings settings)
    {
        string prefix = Text.TurkishText.FoldCase(settings.TemplatesFolder.TrimEnd('/')) + "/";
        return snapshot.Notes
            .Where(n => Text.TurkishText.FoldCase(n.Path).StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(n => Text.TurkishText.Fold(n.Name), StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>Günlük notlar: yol, ilk içerik ve günler arası gezinme.</summary>
public static class DailyNotes
{
    public static string PathFor(IplikSettings settings, DateTime localDate)
    {
        string name = localDate.ToString(settings.DailyFormat, CultureInfo.InvariantCulture);
        return (settings.DailyFolder.Length > 0 ? settings.DailyFolder.TrimEnd('/') + "/" : string.Empty) + name + VaultPath.NoteExtension;
    }

    /// <summary>Yeni günlük notun metni: ayardaki şablon varsa genişletilmiş hâli, yoksa <c># yyyy-MM-dd</c>.</summary>
    public static string InitialText(IplikSettings settings, VaultSnapshot snapshot, DateTime local)
    {
        string date = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(settings.DailyTemplate))
        {
            var template = snapshot.TryGet(settings.DailyTemplate);
            if (template is not null && template.IsParsed)
            {
                return NoteTemplates.Expand(template.Text, local, date);
            }
        }

        return $"# {date}\n\n";
    }

    /// <summary>Yol bir günlük notsa tarihini verir.</summary>
    public static bool TryGetDate(IplikSettings settings, string path, out DateTime date)
    {
        date = default;
        string folder = VaultPath.FolderOf(VaultPath.Normalize(path));
        if (!string.Equals(folder, settings.DailyFolder.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return DateTime.TryParseExact(VaultPath.NameOf(path), settings.DailyFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}

/// <summary>
/// Hızlı yakalama: metni hedef nota (bugünün notu veya gelen kutusu) <c>- SS:dd metin</c> satırı olarak ekler.
/// Hedef yoksa oluşturur (günlükse şablondan). Çok satırlı metnin sonraki satırları girintili devam eder.
/// </summary>
public static class QuickCapture
{
    public static string TargetPath(IplikSettings settings, DateTime local)
        => settings.CaptureTarget == "gelen-kutusu" ? settings.InboxNote : DailyNotes.PathFor(settings, local);

    public static string FormatEntry(string text, DateTime local, string? prefix = null)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n').Split('\n');
        string head = "- " + local.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + (prefix ?? string.Empty) + lines[0].Trim();
        return string.Join('\n', new[] { head }.Concat(lines.Skip(1).Select(l => "  " + l.TrimEnd())));
    }

    /// <param name="target">null: ayardaki hedef.</param>
    public static WriteResult Append(VaultWriter writer, IplikSettings settings, VaultSnapshot snapshot, string text, DateTime local,
        string? prefix = null, string? target = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new WriteResult(false, WriteError.None, null, "Boş metin eklenmez.", null);
        }

        string path = target ?? TargetPath(settings, local);
        var safe = Paths.VaultPaths.TryResolve(writer.VaultRoot, path);
        if (safe is null)
        {
            return writer.Create(path, string.Empty);
        }

        if (snapshot.TryGet(safe.Relative) is null && !File.Exists(safe.Full))
        {
            bool daily = string.Equals(safe.Relative, DailyNotes.PathFor(settings, local), StringComparison.OrdinalIgnoreCase);
            string initial = daily ? DailyNotes.InitialText(settings, snapshot, local) : $"# {VaultPath.NameOf(safe.Relative)}\n\n";
            var created = writer.Create(safe.Relative, initial);
            if (!created.Success && created.Error != WriteError.AlreadyExists)
            {
                return created;
            }
        }

        return writer.Append(safe.Relative, FormatEntry(text, local, prefix));
    }
}
