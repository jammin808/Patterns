using System.Globalization;
using Patterns.Rendering;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The bidirectional algorithm against Unicode 16's own conformance lines: the levels of every character and the order the eye
/// meets them in. The sample, its source and its licence are in Assets; every line of it passes, none is excused.
/// </summary>
public class BidiTests
{
    private readonly record struct Case(string Line, int[] Codes, int Asked, int Paragraph, string[] Levels, int[] Order);

    private static List<Case> Sample()
    {
        using var stream = typeof(BidiTests).Assembly.GetManifestResourceStream("BidiCharacterTest-Sample.txt")!;
        using var reader = new StreamReader(stream);
        var cases = new List<Case>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split(';');
            var asked = int.Parse(fields[1], CultureInfo.InvariantCulture);
            cases.Add(new Case(
                line,
                fields[0].Split(' ').Select(c => int.Parse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray(),
                asked == 2 ? -1 : asked,                                                          // the file's 2 leaves the direction to the text
                int.Parse(fields[2], CultureInfo.InvariantCulture),
                fields[3].Split(' '),
                fields[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(i => int.Parse(i, CultureInfo.InvariantCulture)).ToArray()));
        }
        return cases;
    }

    private static string LevelsOf(string text)
    {
        var codes = text.EnumerateRunes().Select(r => r.Value).ToArray();
        var levels = new byte[codes.Length];
        Bidi.Levels(codes, levels);
        return string.Concat(levels);
    }

    [Fact]
    public void EveryLineOfUnicodesSampleTakesItsLevelsAndItsOrder()
    {
        var cases = Sample();
        Assert.True(cases.Count > 600, $"{cases.Count} lines");
        Assert.True(cases.Count(c => c.Asked == 0) > 200 && cases.Count(c => c.Asked == 1) > 200 && cases.Exists(c => c.Asked == -1), "the sample reads one way only");
        Assert.True(cases.Count(c => c.Codes.Any(code => code is >= 0x2066 and <= 0x2069)) > 20, "the sample holds no isolate");
        var wrong = new List<string>();
        foreach (var c in cases)
        {
            var levels = new byte[c.Codes.Length];
            var paragraph = Bidi.Levels(c.Codes, levels, c.Asked);
            var kept = Enumerable.Range(0, levels.Length).Where(i => c.Levels[i] != "x").ToArray();
            var right = paragraph == c.Paragraph && kept.All(i => levels[i] == int.Parse(c.Levels[i], CultureInfo.InvariantCulture));
            var order = new int[kept.Length];
            Bidi.VisualOrder(kept.Select(i => levels[i]).ToArray(), order);
            if (!right || !order.Select(i => kept[i]).SequenceEqual(c.Order))
                wrong.Add($"{c.Line} — got {paragraph};{string.Join(' ', levels)};{string.Join(' ', order.Select(i => kept[i]))}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {cases.Count} lines are wrong:\n{string.Join("\n", wrong.Take(10))}");
    }

    [Theory]
    [InlineData("Anna", 0)]
    [InlineData("123 محمد", 1)]                                                                    // a digit gives no direction
    [InlineData("(דוד) Cohen", 1)]
    [InlineData("12 / 34", 0)]
    public void ALinesDirectionIsItsFirstLettersOwn(string text, int direction)
    {
        var codes = text.EnumerateRunes().Select(r => r.Value).ToArray();
        Assert.Equal(direction, Bidi.Levels(codes, new byte[codes.Length]));
    }

    [Theory]
    [InlineData("محمد \U0001F1EC\U0001F1E7", "11111 22")]                                          // a flag is two letters, and keeps their order
    [InlineData("محمد प्रिया।", "11111 2222222")]                                                     // the danda stands after the word it ends
    [InlineData("محمد ⓐ㈱", "11111 22")]
    [InlineData("محمد ☎ a", "1111111 2")]                                                           // a picture has no direction, and takes the line's
    [InlineData("Anna \U0001F1EC\U0001F1E7", "00000 00")]
    public void ASignOfLettersReadsLeftToRightInARightToLeftLine(string text, string expected)
        => Assert.Equal(expected.Replace(" ", "", StringComparison.Ordinal), LevelsOf(text));

    /// <summary>A name held apart leaves the line its direction and its figures; an isolate nobody closes ends with the line, and a code that closes nothing is a sign.</summary>
    [Theory]
    [InlineData("\u2068محمد 12\u2069 · 34×56", "0 1111122 0 000 00000")]
    [InlineData("\u2068دוד\u2069 34×56", "0 111 0 0 00000")]
    [InlineData("34 \u2067ab", "00 0 0 22")]
    [InlineData("محمد \u2066ab 1\u2069 2", "1111 1 1 2222 1 1 2")]
    [InlineData("ab\u2069 34×56", "00 0 0 00000")]
    public void AnIsolateIsReadAlone(string text, string expected)
        => Assert.Equal(expected.Replace(" ", "", StringComparison.Ordinal), LevelsOf(text));

    /// <summary>Isolates inside isolates past the deepest level the algorithm has are read as signs, and the line still ends.</summary>
    [Fact]
    public void IsolatesMayNestWithoutEnd()
    {
        var codes = Enumerable.Repeat(0x2067, 3000).Append(0x5D0).ToArray();
        var levels = new byte[codes.Length];
        Assert.Equal(0, Bidi.Levels(codes, levels));
        Assert.All(levels, level => Assert.InRange(level, 0, 126));
        Assert.Equal(1, levels[^1] & 1);
    }

    [Fact]
    public void AnEmptyLineHasNoOrderAndReadsLeftToRight()
    {
        Assert.Equal(0, Bidi.Levels(ReadOnlySpan<int>.Empty, Span<byte>.Empty));
        Bidi.VisualOrder(ReadOnlySpan<byte>.Empty, Span<int>.Empty);
        Span<int> one = stackalloc int[1];
        Bidi.VisualOrder(stackalloc byte[] { 1 }, one);
        Assert.Equal(0, one[0]);
    }
}
