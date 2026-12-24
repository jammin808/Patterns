using System.Globalization;
using SkiaSharp;

namespace Patterns.Rendering;

/// <summary>A text stood on the lines it is drawn on: each line's words, and the size they are drawn at.</summary>
public sealed record BrokenText(IReadOnlyList<string> Lines, float Size);

/// <summary>
/// Chooses the lines of a text that may stand on more than one: for each count up to the most allowed, the breaks whose
/// longest line is shortest, and of those the count drawn largest. Broken at ordinary spaces only, so a no-break space holds
/// two words together and no word is ever cut; every word is on some line. Each word is measured once and the widths added:
/// laying out every line that might be is what a script that is shaped cannot afford.
/// </summary>
internal static class LineBreaker
{
    /// <summary>
    /// The lines of a text in a box, the font at the size asked for and left there. One line is not held to the box's height,
    /// as it never was; more than one is, by the lines' own heights. A text that shrinks takes the largest size, then the one
    /// that runs out least, then the fewest lines. One that does not takes the fewest lines that fit the box, then the fewest
    /// that fit its width, then the shortest longest line.
    /// </summary>
    public static BrokenText Of(PaintCache pc, string text, SKFont font, float width, float height, int most, bool shrink, float floor)
    {
        var size = font.Size;
        var whole = new[] { text };
        var words = text.Length > LineShaper.LongestShaped ? new List<string>() : WordsOf(text);
        var best = Weigh(whole, pc.WidthOf(text, font));
        if (words.Count < 2) return new BrokenText(best.Lines, best.Size);

        var ends = new float[words.Count + 1];                                         // ends[i]: the first i words, and a space behind each
        var space = font.MeasureText(" ");
        for (var i = 0; i < words.Count; i++) ends[i + 1] = ends[i] + pc.MeasureOnce(words[i], font) + space;
        float Across(int from, int to) => ends[to] - ends[from] - space;

        var plain = PaintCache.DrawsPlainly(text, font);
        var direction = plain ? 0 : Bidi.DirectionOf(text);
        string Read(int from, int to)
        {
            var line = string.Join(' ', words.GetRange(from, to - from));
            return plain ? line : PlainText.ReadingAs(line, direction);
        }

        for (var count = 2; count <= Math.Min(most, words.Count); count++)
        {
            var at = Breaks(Across, words.Count, count);
            var lines = new string[count];
            var longest = 0f;
            for (var i = 0; i < count; i++)
            {
                lines[i] = Read(i == 0 ? 0 : at[i - 1], i == count - 1 ? words.Count : at[i]);
                longest = MathF.Max(longest, pc.WidthOf(lines[i], font));
            }
            var next = Weigh(lines, longest);
            if (next.IsBetterThan(in best, shrink)) best = next;
        }
        return new BrokenText(best.Lines, best.Size);

        Choice Weigh(string[] lines, float longest)
        {
            var high = lines.Length == 1 ? 0 : lines.Length * StepOf(font);
            var drawn = size;
            if (shrink)
            {
                if (longest > width) drawn = MathF.Min(drawn, size * width / longest);
                if (high > height) drawn = MathF.Min(drawn, size * height / high);
                drawn = MathF.Max(drawn, size * floor);
            }
            return new Choice(lines, drawn, MathF.Max(0, longest * drawn / size - width), high * drawn / size <= height);
        }
    }

    /// <summary>From one line's baseline to the next, at the font's size.</summary>
    public static float StepOf(SKFont font)
    {
        var m = font.Metrics;
        return m.Descent - m.Ascent + m.Leading;
    }

    private readonly record struct Choice(string[] Lines, float Size, float Past, bool FitsHeight)
    {
        /// <summary>Asked of a choice of more lines against one of fewer, so what is equal keeps the fewer.</summary>
        public bool IsBetterThan(in Choice fewer, bool shrink)
        {
            if (shrink) return Size > fewer.Size || (Size.Equals(fewer.Size) && Past < fewer.Past);
            if (Rank != fewer.Rank) return Rank < fewer.Rank;
            return Rank == 2 && Past < fewer.Past;
        }

        private int Rank => Past > 0 ? 2 : FitsHeight ? 0 : 1;
    }

    /// <summary>The words between ordinary spaces. A space that carries a combining mark is that mark's letter and breaks nothing.</summary>
    private static List<string> WordsOf(string text)
    {
        var words = new List<string>();
        var from = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && (text[i] != ' ' || (i + 1 < text.Length && IsMark(text[i + 1])))) continue;
            if (i > from) words.Add(text[from..i]);
            from = i + 1;
        }
        return words;
    }

    private static bool IsMark(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>Where the lines after the first begin, for the break of two or three lines whose longest is shortest; the earlier break when two are equal.</summary>
    private static int[] Breaks(Func<int, int, float> across, int words, int count)
    {
        if (count == 2) return new[] { Halve(across, 0, words).At };
        var at = new int[2];
        var least = float.PositiveInfinity;
        for (var first = 1; first <= words - 2; first++)
        {
            var head = across(0, first);
            if (head >= least) break;                                                  // a longer first line only makes it worse
            var (second, rest) = Halve(across, first, words);
            var longest = MathF.Max(head, rest);
            if (longest >= least) continue;
            least = longest;
            at[0] = first;
            at[1] = second;
        }
        return at;
    }

    /// <summary>The words from one on, as two lines: where the second begins and how wide the wider is. The first line grows and the second shrinks with the break, so it is where they cross.</summary>
    private static (int At, float Longest) Halve(Func<int, int, float> across, int from, int to)
    {
        int low = from + 1, high = to - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (across(from, middle) >= across(middle, to)) high = middle;
            else low = middle + 1;
        }
        var after = MathF.Max(across(from, low), across(low, to));
        if (low == from + 1) return (low, after);
        var before = MathF.Max(across(from, low - 1), across(low - 1, to));
        return before <= after ? (low - 1, before) : (low, after);
    }
}
