using System;
using System.Collections.Generic;
using System.Text;

internal static class MeshTextLayout
{
    private const string Opening = "（〔［【《〈「『“‘([{";
    private const string Closing = "，。！？；：、）〕］】》〉」』”’…,.!?;:)]}";

    internal static string Wrap(string text, IDictionary<int, tk2dFontChar> glyphs, float limit, float spacing)
    {
        var output = new StringBuilder(text.Length);
        foreach (string paragraph in text.Split('\n'))
        {
            AppendParagraph(output, paragraph, glyphs, limit, spacing);
            output.Append('\n');
        }
        return output.ToString(0, output.Length - 1);
    }

    private static void AppendParagraph(StringBuilder output, string text, IDictionary<int, tk2dFontChar> glyphs, float limit, float spacing)
    {
        int numberEnd = 0;
        while (numberEnd < text.Length && text[numberEnd] >= '0' && text[numberEnd] <= '9')
            numberEnd++;
        if (numberEnd == 0 || numberEnd + 1 >= text.Length || text[numberEnd] != '.' || text[numberEnd + 1] != ' ')
            numberEnd = -1;
        else
            numberEnd += 2;

        int start = 0;
        while (start < text.Length)
        {
            int end = start;
            int boundary = start;
            float width = 0;
            while (end < text.Length)
            {
                tk2dFontChar glyph;
                if (!glyphs.TryGetValue(text[end], out glyph))
                    glyph = glyphs[0];
                float advance = glyph.advance + spacing;
                if (end > start && end > numberEnd && width + Math.Max(glyph.p1.x, advance) > limit)
                    break;
                width += advance;
                end++;
                if (end == text.Length || (end > numberEnd && CanBreak(text[end - 1], text[end])))
                    boundary = end;
            }
            int next = boundary > start ? boundary : end;
            int last = next;
            while (next < text.Length && last > start && text[last - 1] == ' ')
                last--;
            output.Append(text, start, last - start);
            while (next < text.Length && text[next] == ' ')
                next++;
            if (next < text.Length)
                output.Append('\n');
            start = next;
        }
    }

    private static bool CanBreak(char previous, char next)
    {
        return Opening.IndexOf(previous) < 0 && Closing.IndexOf(next) < 0 &&
               !(IsWordCharacter(previous) && IsWordCharacter(next));
    }

    private static bool IsWordCharacter(char character)
    {
        return character <= 127 && (char.IsLetterOrDigit(character) || character == '_' || character == '-');
    }
}
