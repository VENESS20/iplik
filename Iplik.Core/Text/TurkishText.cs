using System.Globalization;
using System.Text;

namespace Iplik.Core.Text;

/// <summary>
/// Kültürden bağımsız Türkçe metin katlama.
/// <para><see cref="Fold"/>: arama için. Büyük/küçük harf ve aksan duyarsız (ş→s, ğ→g, ü→u, ö→o, ç→c; İ/I/ı/i → i).</para>
/// <para><see cref="FoldCase"/>: bağlantı/ad karşılaştırması için. Yalnız büyük/küçük harf duyarsız; aksanlar korunur
/// (ş≠s), fakat noktalı/noktasız i ailesi (İ, I, ı, i) tek harf sayılır. NFC'ye normalleştirir.</para>
/// Sonuçlar <see cref="CultureInfo.CurrentCulture"/>'dan etkilenmez.
/// </summary>
public static class TurkishText
{
    private const int TableSize = 0x250; // Latin-1 + Latin Extended-A/B
    private const char Drop = '￿';

    private static readonly char[] SearchTable = BuildTable(stripDiacritics: true);
    private static readonly char[] CaseTable = BuildTable(stripDiacritics: false);

    private static char[] BuildTable(bool stripDiacritics)
    {
        var table = new char[TableSize];
        for (int i = 0; i < TableSize; i++)
        {
            char c = (char)i;
            if (c is 'I' or 'i' or 'İ' or 'ı')
            {
                table[i] = 'i';
                continue;
            }

            char baseChar = c;
            if (stripDiacritics)
            {
                string decomposed = c.ToString().Normalize(NormalizationForm.FormD);
                if (decomposed.Length > 0 && !IsMark(decomposed[0]))
                {
                    baseChar = decomposed[0];
                }
                else if (decomposed.Length > 0)
                {
                    table[i] = Drop;
                    continue;
                }
            }

            char lower = char.ToLowerInvariant(baseChar);
            table[i] = lower is 'İ' or 'ı' or 'I' ? 'i' : lower;
        }

        return table;
    }

    private static bool IsMark(char c)
    {
        var cat = CharUnicodeInfo.GetUnicodeCategory(c);
        return cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;
    }

    /// <summary>Arama katlaması: büyük/küçük harf ve aksan duyarsız.</summary>
    public static string Fold(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        Span<char> buffer = s.Length <= 512 ? stackalloc char[s.Length] : new char[s.Length];
        int n = 0;
        foreach (char c in s)
        {
            char f = FoldSearchChar(c);
            if (f != Drop)
            {
                buffer[n++] = f;
            }
        }

        return new string(buffer[..n]);
    }

    /// <summary>Ad/bağlantı katlaması: yalnız büyük/küçük harf duyarsız (aksanlar korunur), NFC.</summary>
    public static string FoldCase(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return string.Empty;
        }

        if (!s.IsNormalized(NormalizationForm.FormC))
        {
            s = s.Normalize(NormalizationForm.FormC);
        }

        Span<char> buffer = s.Length <= 512 ? stackalloc char[s.Length] : new char[s.Length];
        for (int i = 0; i < s.Length; i++)
        {
            buffer[i] = FoldCaseChar(s[i]);
        }

        return new string(buffer);
    }

    /// <summary>İki adın <see cref="FoldCase"/> eşitliği.</summary>
    public static bool EqualsCase(string? a, string? b) => string.Equals(FoldCase(a), FoldCase(b), StringComparison.Ordinal);

    /// <summary><paramref name="foldedNeedle"/> önceden <see cref="Fold"/> ile katlanmış olmalı.</summary>
    public static bool ContainsFolded(string haystack, string foldedNeedle)
        => foldedNeedle.Length == 0 || Fold(haystack).Contains(foldedNeedle, StringComparison.Ordinal);

    /// <summary>
    /// Katlanmış metin + her katlanmış karakterin özgün metindeki aralığı. Vurgulama ve özgün konum bulma içindir.
    /// Metin öğesi (grafem) bazında çalışır; birleşik/ayrık Unicode biçimleri aynı sonucu verir.
    /// </summary>
    public static FoldedText FoldWithMap(string s, bool stripDiacritics)
    {
        var sb = new StringBuilder(s.Length);
        var starts = new List<int>(s.Length);
        var ends = new List<int>(s.Length);
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext())
        {
            int start = e.ElementIndex;
            string element = (string)e.Current;
            int end = start + element.Length;
            string folded = stripDiacritics ? Fold(element) : FoldCase(element);
            foreach (char c in folded)
            {
                sb.Append(c);
                starts.Add(start);
                ends.Add(end);
            }
        }

        return new FoldedText(sb.ToString(), starts.ToArray(), ends.ToArray());
    }

    private static char FoldSearchChar(char c)
    {
        if (c < TableSize)
        {
            return SearchTable[c];
        }

        if (IsMark(c))
        {
            return Drop;
        }

        return char.ToLowerInvariant(c);
    }

    private static char FoldCaseChar(char c)
    {
        if (c < TableSize)
        {
            return CaseTable[c];
        }

        return char.ToLowerInvariant(c);
    }

    /// <summary>Harf, rakam veya birleştirici işaret mi (kelime sınırı denetimi için).</summary>
    public static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || IsMark(c) || c == '_';
}

/// <summary>Katlanmış metin ve özgün metne eşleme. <c>Starts[i]..Ends[i]</c>, katlanmış i. karakterin özgün aralığıdır.</summary>
public sealed record FoldedText(string Text, int[] Starts, int[] Ends)
{
    /// <summary>Katlanmış aralığı özgün metin aralığına çevirir.</summary>
    public (int Start, int Length) ToOriginal(int foldedStart, int foldedLength)
    {
        if (foldedLength <= 0)
        {
            int at = foldedStart < Starts.Length ? Starts[foldedStart] : (Ends.Length > 0 ? Ends[^1] : 0);
            return (at, 0);
        }

        int start = Starts[foldedStart];
        int end = Ends[foldedStart + foldedLength - 1];
        return (start, end - start);
    }
}
