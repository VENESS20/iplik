using Iplik.Core.Parsing;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Index;

/// <summary>Dizindeki bir not. Değişmezdir.</summary>
public sealed class NoteEntry
{
    internal NoteEntry(VaultFileInfo file, string? text, ParsedNote parsed)
    {
        Path = parsed.Path;
        Name = parsed.Name;
        Folder = VaultPath.FolderOf(parsed.Path);
        Length = file.Length;
        ModifiedUtc = file.ModifiedUtc;
        IsParsed = text is not null;
        Text = text ?? string.Empty;
        Parsed = parsed;
        FoldedText = TurkishText.Fold(Text);
        FoldedName = TurkishText.Fold(Name);
        FoldedPath = TurkishText.Fold(VaultPath.StripNoteExtension(Path));
        CaseKeyName = TurkishText.FoldCase(Name);
        CaseKeyPath = TurkishText.FoldCase(VaultPath.StripNoteExtension(Path));
        FoldedTags = parsed.Tags.Select(t => TurkishText.Fold(t.Name)).Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Kasaya göreli yol, ".md" dahil.</summary>
    public string Path { get; }

    /// <summary>Dosya adı, uzantısız.</summary>
    public string Name { get; }

    /// <summary>Klasör ("" = kök).</summary>
    public string Folder { get; }

    public long Length { get; }

    public DateTime ModifiedUtc { get; }

    /// <summary>false ise dosya çok büyük, ikili veya okunamadı; yalnız adıyla dizinlendi.</summary>
    public bool IsParsed { get; }

    public string Text { get; }

    public ParsedNote Parsed { get; }

    public IReadOnlyList<string> Aliases => Parsed.Frontmatter.Aliases;

    public bool ClaudeHidden => Parsed.Frontmatter.ClaudeHidden;

    internal string FoldedText { get; }

    internal string FoldedName { get; }

    internal string FoldedPath { get; }

    internal string CaseKeyName { get; }

    internal string CaseKeyPath { get; }

    internal string[] FoldedTags { get; }

    /// <summary>Satır metni (en çok <paramref name="maxLength"/> karakter).</summary>
    public string GetLine(int line, int maxLength = 200)
    {
        string s = Parsed.GetLine(Text, line);
        return s.Length <= maxLength ? s : s[..maxLength] + "…";
    }

    public override string ToString() => Path;
}

/// <summary>Bir bağlantının çözüm sonucu.</summary>
/// <param name="Target">Çözüldüyse hedef not, değilse null (hayalet).</param>
/// <param name="Ambiguous">Aynı adlı birden çok aday vardı; kural gereği biri seçildi.</param>
/// <param name="GhostKey">Hayaletse katlanmış hedef anahtarı.</param>
public sealed record ResolvedLink(NoteEntry Source, LinkRef Link, NoteEntry? Target, bool Ambiguous, string? GhostKey)
{
    public bool IsGhost => Target is null;
}

public sealed record LinkResolution(NoteEntry? Note, bool Ambiguous);

/// <summary>Bu nota bağlanan bir bağlantı.</summary>
public sealed record Backlink(NoteEntry Source, LinkRef Link, string LineText);

/// <summary>Notun adının (veya takma adının) bağlantısız geçtiği yer.</summary>
public sealed record Mention(NoteEntry Source, int Line, TextSpan Span, string LineText, string MatchedText);

/// <summary>Çözülemeyen bağlantı hedefi.</summary>
/// <param name="Target">İlk görüldüğü yazılış.</param>
public sealed record GhostLink(string Key, string Target, IReadOnlyList<ResolvedLink> References)
{
    public IReadOnlyList<string> SourcePaths => References.Select(r => r.Source.Path).Distinct(StringComparer.Ordinal).ToList();
}

/// <param name="Name">İlk görüldüğü yazılış.</param>
public sealed record TagCount(string Name, int NoteCount);
