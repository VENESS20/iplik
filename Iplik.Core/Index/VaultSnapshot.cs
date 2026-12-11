using Iplik.Core.Parsing;
using Iplik.Core.Text;
using Iplik.Core.Vault;

namespace Iplik.Core.Index;

/// <summary>Kasanın değişmez dizin görüntüsü. İş parçacıkları arasında güvenle paylaşılabilir.</summary>
public sealed class VaultSnapshot
{
    private static readonly IComparer<NoteEntry> ShortestPathFirst = Comparer<NoteEntry>.Create((a, b) =>
    {
        int c = a.Path.Length.CompareTo(b.Path.Length);
        return c != 0 ? c : string.CompareOrdinal(a.Path, b.Path);
    });

    private readonly Dictionary<string, NoteEntry> _byPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<NoteEntry>> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<NoteEntry>> _byAlias = new(StringComparer.Ordinal);
    private readonly Dictionary<NoteEntry, IReadOnlyList<ResolvedLink>> _outgoing = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NoteEntry, List<ResolvedLink>> _incoming = new(ReferenceEqualityComparer.Instance);
    private readonly List<GhostLink> _ghosts;
    private readonly List<TagCount> _tags;

    internal VaultSnapshot(IEnumerable<NoteEntry> entries, CancellationToken cancellationToken)
    {
        Notes = entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();

        foreach (var note in Notes)
        {
            _byPath.TryAdd(note.CaseKeyPath, note);
            AddTo(_byName, note.CaseKeyName, note);
            foreach (string alias in note.Aliases)
            {
                AddTo(_byAlias, TurkishText.FoldCase(alias.Trim()), note);
            }
        }

        foreach (var list in _byName.Values)
        {
            list.Sort(ShortestPathFirst);
        }

        foreach (var list in _byAlias.Values)
        {
            list.Sort(ShortestPathFirst);
        }

        var ghosts = new Dictionary<string, (string Display, List<ResolvedLink> Refs)>(StringComparer.Ordinal);
        int counter = 0;
        foreach (var note in Notes)
        {
            if ((++counter & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var resolved = new List<ResolvedLink>(note.Parsed.Links.Count);
            foreach (var link in note.Parsed.Links)
            {
                var r = ResolveDetailed(link.Target, note.Path, link.Syntax);
                string? ghostKey = r.Note is null ? TurkishText.FoldCase(VaultPath.Normalize(link.Target)) : null;
                var rl = new ResolvedLink(note, link, r.Note, r.Ambiguous, ghostKey);
                resolved.Add(rl);

                if (r.Note is not null)
                {
                    if (!_incoming.TryGetValue(r.Note, out var inc))
                    {
                        _incoming[r.Note] = inc = new List<ResolvedLink>();
                    }

                    inc.Add(rl);
                }
                else
                {
                    if (!ghosts.TryGetValue(ghostKey!, out var g))
                    {
                        ghosts[ghostKey!] = g = (link.Target, new List<ResolvedLink>());
                    }

                    g.Refs.Add(rl);
                }
            }

            _outgoing[note] = resolved;
        }

        _ghosts = ghosts
            .Select(kv => new GhostLink(kv.Key, kv.Value.Display, kv.Value.Refs))
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

        var tagCounts = new Dictionary<string, (string Display, int Count)>(StringComparer.Ordinal);
        foreach (var note in Notes)
        {
            foreach (var key in note.Parsed.Tags
                         .Select(t => (Key: TurkishText.FoldCase(t.Name), t.Name))
                         .GroupBy(t => t.Key, StringComparer.Ordinal)
                         .Select(g => g.First()))
            {
                tagCounts[key.Key] = tagCounts.TryGetValue(key.Key, out var existing)
                    ? (existing.Display, existing.Count + 1)
                    : (key.Name, 1);
            }
        }

        _tags = tagCounts
            .Select(kv => new TagCount(kv.Value.Display, kv.Value.Count))
            .OrderByDescending(t => t.NoteCount)
            .ThenBy(t => TurkishText.FoldCase(t.Name), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Bu görüntü oluşturulurken diskten okunan ve önbellekten alınan not sayıları.</summary>
    public BuildStats Stats { get; internal set; } = new(0, 0);

    /// <summary>
    /// Değişiklikleri uygulayıp YENİ bir görüntü döndürür; bu görüntü değişmez. Yalnız değişen notlar yeniden
    /// okunup ayrıştırılır, bağlantılar bütün kasa için yeniden çözülür (sonuç tam yeniden kurulumla aynıdır).
    /// Klasör yeniden adlandırma gibi toplu olaylarda <see cref="VaultIndex.Build(IVaultSource, CancellationToken)"/> çağırın.
    /// </summary>
    public VaultSnapshot Apply(IReadOnlyList<VaultChange> changes, IVaultSource source, CancellationToken cancellationToken = default)
    {
        // NTFS dosya kimliği (OrdinalIgnoreCase): "Ismail.md" ve "İsmail.md" birlikte var olabilir; çakışmasın.
        var map = new Dictionary<string, NoteEntry>(Notes.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var note in Notes)
        {
            map[VaultPath.StripNoteExtension(note.Path)] = note;
        }

        int read = 0;

        void Remove(string path) => map.Remove(VaultPath.StripNoteExtension(VaultPath.Normalize(path)));

        void Upsert(string path)
        {
            Remove(path);
            var info = source.GetInfo(path);
            if (info is null)
            {
                return;
            }

            string? text = source.ReadText(info.Path);
            var entry = new NoteEntry(info, text, NoteParser.Parse(info.Path, text ?? string.Empty));
            map[VaultPath.StripNoteExtension(entry.Path)] = entry;
            read++;
        }

        foreach (var change in changes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (change.Kind)
            {
                case VaultChangeKind.Deleted:
                    Remove(change.Path);
                    break;
                case VaultChangeKind.Renamed:
                    if (change.OldPath is not null)
                    {
                        Remove(change.OldPath);
                    }

                    Upsert(change.Path);
                    break;
                default:
                    Upsert(change.Path);
                    break;
            }
        }

        return new VaultSnapshot(map.Values, cancellationToken) { Stats = new BuildStats(read, Math.Max(0, map.Count - read)) };
    }

    /// <summary>
    /// Claude'a gösterilecek görünüm: gizli notlar (<c>claude: kapali</c> ve kapalı klasörler) hiç yokmuş gibi
    /// çıkarılır. Onlara giden bağlantılar hayalet olur, onlardan gelen geri bağlantılar ve anmalar kaybolur.
    /// </summary>
    public VaultSnapshot WithoutHidden(ClaudeVisibility rules)
    {
        var visible = Notes.Where(n => !rules.IsHidden(n)).ToList();
        return visible.Count == Notes.Count ? this : new VaultSnapshot(visible, CancellationToken.None) { Stats = Stats };
    }

    /// <summary>Tüm notlar, yola göre sıralı (ordinal).</summary>
    public IReadOnlyList<NoteEntry> Notes { get; }

    public int Count => Notes.Count;

    /// <summary>Yolla not bulur (".md" isteğe bağlı, büyük/küçük harf duyarsız).</summary>
    public NoteEntry? TryGet(string path)
        => _byPath.TryGetValue(TurkishText.FoldCase(VaultPath.StripNoteExtension(VaultPath.Normalize(path))), out var n) ? n : null;

    /// <summary>Bağlantı hedefini çözer. Bkz. <see cref="ResolveDetailed"/>.</summary>
    public NoteEntry? Resolve(string target, string? fromPath = null, LinkSyntax syntax = LinkSyntax.Wiki)
        => ResolveDetailed(target, fromPath, syntax).Note;

    /// <summary>
    /// Bağlantı çözümü (Obsidian uyumlu):
    /// Markdown bağlantıları ve "./", "../" ile başlayan hedefler önce kaynağın klasörüne göre çözülür.
    /// "/" ile başlayan hedef kasa köküne göredir. "/" içeren hedef önce kökten tam yol, sonra yol sonu eşleşmesi.
    /// Yalnız ad: önce kaynakla aynı klasördeki not, sonra en kısa yollu aynı adlı not, sonra takma ad.
    /// Karşılaştırma <see cref="TurkishText.FoldCase"/> iledir.
    /// </summary>
    public LinkResolution ResolveDetailed(string target, string? fromPath = null, LinkSyntax syntax = LinkSyntax.Wiki)
    {
        string raw = target.Trim().Replace('\\', '/');
        if (raw.Length == 0)
        {
            return new LinkResolution(null, false);
        }

        bool rooted = raw.StartsWith('/');
        bool relative = raw.StartsWith("./", StringComparison.Ordinal) || raw.StartsWith("../", StringComparison.Ordinal);
        string fromFolder = fromPath is null ? string.Empty : VaultPath.FolderOf(VaultPath.Normalize(fromPath));
        string t = VaultPath.StripNoteExtension(VaultPath.Normalize(raw));
        if (t.Length == 0)
        {
            return new LinkResolution(null, false);
        }

        if (!rooted && (relative || syntax == LinkSyntax.Markdown))
        {
            string? combined = VaultPath.Combine(fromFolder, VaultPath.StripNoteExtension(raw));
            if (combined is not null && _byPath.TryGetValue(TurkishText.FoldCase(combined), out var rel))
            {
                return new LinkResolution(rel, false);
            }

            if (relative)
            {
                return new LinkResolution(null, false);
            }
        }

        string key = TurkishText.FoldCase(t);
        if (t.Contains('/'))
        {
            if (_byPath.TryGetValue(key, out var exact))
            {
                return new LinkResolution(exact, false);
            }

            if (rooted)
            {
                return new LinkResolution(null, false);
            }

            string suffix = "/" + key;
            var matches = Notes.Where(n => n.CaseKeyPath.EndsWith(suffix, StringComparison.Ordinal)).ToList();
            if (matches.Count > 0)
            {
                matches.Sort(ShortestPathFirst);
                return new LinkResolution(matches[0], matches.Count > 1);
            }

            return new LinkResolution(null, false);
        }

        if (_byName.TryGetValue(key, out var byName))
        {
            return Pick(byName, fromFolder);
        }

        if (_byAlias.TryGetValue(key, out var byAlias))
        {
            return Pick(byAlias, fromFolder);
        }

        return new LinkResolution(null, false);
    }

    private static LinkResolution Pick(List<NoteEntry> candidates, string fromFolder)
    {
        if (candidates.Count == 1)
        {
            return new LinkResolution(candidates[0], false);
        }

        string folderKey = TurkishText.FoldCase(fromFolder);
        foreach (var c in candidates)
        {
            if (string.Equals(TurkishText.FoldCase(c.Folder), folderKey, StringComparison.Ordinal))
            {
                return new LinkResolution(c, false);
            }
        }

        return new LinkResolution(candidates[0], true);
    }

    /// <summary>Notun giden bağlantıları (çözülmüş veya hayalet), metindeki sırayla.</summary>
    public IReadOnlyList<ResolvedLink> OutgoingLinks(string path)
    {
        var note = TryGet(path);
        return note is not null && _outgoing.TryGetValue(note, out var list) ? list : Array.Empty<ResolvedLink>();
    }

    /// <summary>Bu nota bağlanan diğer notlar (kendine bağlantılar hariç), kaynak yolu ve satıra göre sıralı.</summary>
    public IReadOnlyList<Backlink> Backlinks(string path)
    {
        var note = TryGet(path);
        if (note is null || !_incoming.TryGetValue(note, out var inc))
        {
            return Array.Empty<Backlink>();
        }

        return inc
            .Where(r => !ReferenceEquals(r.Source, note))
            .OrderBy(r => r.Source.Path, StringComparer.Ordinal)
            .ThenBy(r => r.Link.Span.Start)
            .Select(r => new Backlink(r.Source, r.Link, r.Source.GetLine(r.Link.Line)))
            .ToList();
    }

    /// <summary>
    /// Notun adının veya takma adının (en az 3 karakter) başka notlarda bağlantısız, tam kelime olarak geçtiği yerler.
    /// Kod, ön bilgi ve bağlantı içindeki geçişler sayılmaz. Karşılaştırma <see cref="TurkishText.FoldCase"/> iledir.
    /// </summary>
    public IReadOnlyList<Mention> UnlinkedMentions(string path, int limit = 500)
    {
        var note = TryGet(path);
        if (note is null)
        {
            return Array.Empty<Mention>();
        }

        var names = new[] { note.Name }
            .Concat(note.Aliases)
            .Select(n => n.Trim())
            .Where(n => n.Length >= 3)
            .ToList();
        var caseKeys = names.Select(TurkishText.FoldCase).Distinct(StringComparer.Ordinal).OrderByDescending(k => k.Length).ToList();
        var searchKeys = names.Select(TurkishText.Fold).Distinct(StringComparer.Ordinal).ToList();
        var result = new List<Mention>();
        if (caseKeys.Count == 0)
        {
            return result;
        }

        foreach (var other in Notes)
        {
            if (ReferenceEquals(other, note) || !other.IsParsed || !searchKeys.Any(k => other.FoldedText.Contains(k, StringComparison.Ordinal)))
            {
                continue;
            }

            var taken = new List<TextSpan>();
            for (int line = 0; line < other.Parsed.LineCount; line++)
            {
                string lineText = other.Parsed.GetLine(other.Text, line);
                string foldedLine = TurkishText.Fold(lineText);
                if (!searchKeys.Any(k => foldedLine.Contains(k, StringComparison.Ordinal)))
                {
                    continue;
                }

                var ft = TurkishText.FoldWithMap(lineText, stripDiacritics: false);
                int lineStart = other.Parsed.LineStarts[line];
                foreach (string key in caseKeys)
                {
                    int idx = 0;
                    while ((idx = ft.Text.IndexOf(key, idx, StringComparison.Ordinal)) >= 0)
                    {
                        int end = idx + key.Length;
                        bool boundary = (idx == 0 || !TurkishText.IsWordChar(ft.Text[idx - 1]))
                                        && (end == ft.Text.Length || !TurkishText.IsWordChar(ft.Text[end]));
                        if (boundary)
                        {
                            var (os, ol) = ft.ToOriginal(idx, key.Length);
                            var span = new TextSpan(lineStart + os, ol);
                            if (!other.Parsed.IsExcluded(span) && !taken.Any(s => s.Overlaps(span)))
                            {
                                taken.Add(span);
                                string display = lineText.Length <= 200 ? lineText : lineText[..200] + "…";
                                result.Add(new Mention(other, line, span, display, lineText.Substring(os, ol)));
                                if (result.Count >= limit)
                                {
                                    return result;
                                }
                            }
                        }

                        idx = end;
                    }
                }
            }
        }

        return result
            .OrderBy(m => m.Source.Path, StringComparer.Ordinal)
            .ThenBy(m => m.Span.Start)
            .ToList();
    }

    /// <summary>Çözülemeyen bağlantı hedefleri (katlanmış anahtara göre sıralı).</summary>
    public IReadOnlyList<GhostLink> Ghosts() => _ghosts;

    /// <summary>Etiketler ve kaç notta geçtikleri (çoktan aza, sonra ada göre).</summary>
    public IReadOnlyList<TagCount> Tags() => _tags;

    /// <summary>Etiketi (veya alt etiketini: "proje" → "proje/alt") taşıyan notlar. Arama katlamasıyla karşılaştırır.</summary>
    public IReadOnlyList<NoteEntry> NotesWithTag(string tag)
    {
        string key = TurkishText.Fold(tag.Trim().TrimStart('#'));
        return Notes.Where(n => HasTag(n, key)).ToList();
    }

    internal static bool HasTag(NoteEntry note, string foldedTag)
    {
        foreach (string t in note.FoldedTags)
        {
            if (t == foldedTag || (t.Length > foldedTag.Length && t.StartsWith(foldedTag, StringComparison.Ordinal) && t[foldedTag.Length] == '/'))
            {
                return true;
            }
        }

        return false;
    }

    private static void AddTo(Dictionary<string, List<NoteEntry>> map, string key, NoteEntry note)
    {
        if (key.Length == 0)
        {
            return;
        }

        if (!map.TryGetValue(key, out var list))
        {
            map[key] = list = new List<NoteEntry>();
        }

        if (!list.Contains(note))
        {
            list.Add(note);
        }
    }
}

/// <summary>Kasa dizini oluşturucu.</summary>
public static class VaultIndex
{
    /// <summary>Kaynaktaki tüm notları okuyup ayrıştırır (paralel) ve değişmez bir görüntü döndürür.</summary>
    public static VaultSnapshot Build(IVaultSource source, CancellationToken cancellationToken = default)
        => Build(source, cache: null, cancellationToken);

    /// <summary>
    /// <paramref name="cache"/> içinde yolu, boyutu ve değişme zamanı aynı olan notların metni kaynaktan okunmaz.
    /// Sonuç, önbelleksiz kurulumla aynıdır.
    /// </summary>
    public static VaultSnapshot Build(IVaultSource source, IReadOnlyDictionary<string, CachedNote>? cache, CancellationToken cancellationToken = default)
    {
        var files = source.EnumerateNotes(cancellationToken).ToArray();
        var entries = new NoteEntry[files.Length];
        int reused = 0;
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2),
        };

        Parallel.For(0, files.Length, options, i =>
        {
            var file = files[i];
            string? text;
            if (cache is not null && cache.TryGetValue(file.Path, out var cached)
                && cached.Length == file.Length && cached.ModifiedTicks == file.ModifiedUtc.Ticks)
            {
                text = cached.Text;
                Interlocked.Increment(ref reused);
            }
            else
            {
                text = source.ReadText(file.Path);
            }

            var parsed = NoteParser.Parse(file.Path, text ?? string.Empty);
            entries[i] = new NoteEntry(file, text, parsed);
        });

        return new VaultSnapshot(entries, cancellationToken) { Stats = new BuildStats(files.Length - reused, reused) };
    }
}
