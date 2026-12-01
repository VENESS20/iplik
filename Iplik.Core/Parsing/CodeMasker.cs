namespace Iplik.Core.Parsing;

/// <summary>
/// Çitli kod bloklarını (<c>```</c>, <c>~~~</c>; kapanış en az açılış kadar uzun olmalı) ve
/// satır içi kodu (eşit uzunlukta ters tırnak dizileri arası) boşlukla maskeler.
/// Girintili (4 boşluk) kod blokları kod SAYILMAZ: Obsidian'da iç içe listelerle karışır.
/// </summary>
internal static class CodeMasker
{
    public static List<TextSpan> MaskCode(char[] masked, string text, int start)
    {
        var spans = new List<TextSpan>();
        int pos = start;
        char fenceChar = '\0';
        int fenceLength = 0;
        int fenceStart = -1;

        while (pos < text.Length)
        {
            int lineStart = pos;
            int nl = text.IndexOf('\n', pos);
            int lineEnd = nl < 0 ? text.Length : nl;
            pos = nl < 0 ? text.Length : nl + 1;
            int contentEnd = lineEnd > lineStart && text[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;

            int i = lineStart;
            int indent = 0;
            while (i < contentEnd && text[i] == ' ' && indent < 4)
            {
                i++;
                indent++;
            }

            if (fenceStart >= 0)
            {
                if (indent <= 3 && IsClosingFence(text, i, contentEnd, fenceChar, fenceLength))
                {
                    var span = new TextSpan(fenceStart, contentEnd - fenceStart);
                    NoteParser.Mask(masked, span);
                    spans.Add(span);
                    fenceStart = -1;
                }

                continue;
            }

            if (indent <= 3 && i < contentEnd && (text[i] == '`' || text[i] == '~'))
            {
                char c = text[i];
                int run = 0;
                while (i + run < contentEnd && text[i + run] == c)
                {
                    run++;
                }

                bool infoOk = c == '~' || text.IndexOf('`', i + run, contentEnd - (i + run)) < 0;
                if (run >= 3 && infoOk)
                {
                    fenceChar = c;
                    fenceLength = run;
                    fenceStart = lineStart;
                    continue;
                }
            }

            MaskInline(masked, text, lineStart, contentEnd, spans);
        }

        if (fenceStart >= 0)
        {
            var span = new TextSpan(fenceStart, text.Length - fenceStart);
            NoteParser.Mask(masked, span);
            spans.Add(span);
        }

        return spans;
    }

    private static bool IsClosingFence(string text, int i, int end, char fenceChar, int fenceLength)
    {
        int run = 0;
        while (i + run < end && text[i + run] == fenceChar)
        {
            run++;
        }

        if (run < fenceLength)
        {
            return false;
        }

        for (int j = i + run; j < end; j++)
        {
            if (text[j] != ' ' && text[j] != '\t')
            {
                return false;
            }
        }

        return true;
    }

    private static void MaskInline(char[] masked, string text, int start, int end, List<TextSpan> spans)
    {
        int i = start;
        while (i < end)
        {
            if (text[i] != '`')
            {
                i++;
                continue;
            }

            int run = 0;
            while (i + run < end && text[i + run] == '`')
            {
                run++;
            }

            int j = i + run;
            int close = -1;
            while (j < end)
            {
                if (text[j] != '`')
                {
                    j++;
                    continue;
                }

                int r = 0;
                while (j + r < end && text[j + r] == '`')
                {
                    r++;
                }

                if (r == run)
                {
                    close = j;
                    break;
                }

                j += r;
            }

            if (close < 0)
            {
                i += run; // kapanmayan ters tırnak: düz metin
                continue;
            }

            var span = new TextSpan(i, close + run - i);
            NoteParser.Mask(masked, span);
            spans.Add(span);
            i = close + run;
        }
    }
}
