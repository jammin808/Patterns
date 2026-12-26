using Patterns.Core.LowerThirds;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds;

/// <summary>
/// A text fitted to its box: its lines at the size they are drawn, that size, the room kept at the box's sides, how far the
/// longest line runs past the box's edge (nought or less inside it), and how far one line stands under the one before.
/// </summary>
public readonly record struct FitResult(TextLine Line, float Size, float PadX, float OverPx, float Step = 0, TextLine? Second = null, TextLine? Third = null)
{
    public int Count => Third is not null ? 3 : Second is not null ? 2 : 1;

    public TextLine this[int line] => line switch { 0 => Line, 1 when Second is { } second => second, 2 when Third is { } third => third, _ => throw new ArgumentOutOfRangeException(nameof(line)) };
}

/// <summary>How an element's words are fitted to its box: the one rule the air draws by and the checks measure by.</summary>
public static class TextFit
{
    /// <summary>A text shrinks to this share of the size it was given and no further.</summary>
    public const float Floor = 0.4f;

    /// <summary>
    /// Fits a text to a box of this width, shrinking when it may; the font is left at the size drawn.
    /// The words may use the padding, which is only where they start: past the box is what counts as
    /// out of it, on the right for a line set from the left, on the left for one set from the right,
    /// and both sides together for a centred one. Given more than one line it may stand on, it takes the
    /// number it is drawn largest on, held to the box's height too; one line is not.
    /// </summary>
    public static FitResult Of(PaintCache pc, string text, SKFont font, float size, float boxW, bool shrink, LowerThirdAlign align, float boxH = 0, int lines = 1)
    {
        font.Size = size;
        var avail = Room(size, boxW, out var padX);
        if (lines > 1 && pc.Broken(text, font, avail, boxH, lines, shrink) is { Lines.Count: > 1 } broken) return Of(pc, broken, font, boxW, padX, align);
        var line = pc.Line(text, font);
        if (shrink && line.Width > avail)
        {
            size = MathF.Max(size * Floor, size * avail / line.Width);
            font.Size = size;
            line = pc.Line(text, font);
        }
        return new FitResult(line, size, padX, Over(line.Width, boxW, padX, align));
    }

    /// <summary>The words of each line <see cref="Of(PaintCache, string, SKFont, float, float, bool, LowerThirdAlign, float, int)"/> draws of the same text in the same box.</summary>
    public static IReadOnlyList<string> LinesOf(PaintCache pc, string text, SKFont font, float size, float boxW, bool shrink, float boxH = 0, int lines = 1)
    {
        font.Size = size;
        return lines > 1 ? pc.Broken(text, font, Room(size, boxW, out _), boxH, lines, shrink).Lines : new[] { text };
    }

    /// <summary>How wide a line may be in a box, inside the padding at its sides.</summary>
    private static float Room(float size, float boxW, out float padX)
    {
        padX = MathF.Min(boxW * 0.1f, size * 0.35f);
        return MathF.Max(1, boxW - 2 * padX);
    }

    private static FitResult Of(PaintCache pc, BrokenText broken, SKFont font, float boxW, float padX, LowerThirdAlign align)
    {
        font.Size = broken.Size;
        var first = pc.Line(broken.Lines[0], font);
        var second = pc.Line(broken.Lines[1], font);
        var third = broken.Lines.Count > 2 ? pc.Line(broken.Lines[2], font) : null;
        var longest = MathF.Max(MathF.Max(first.Width, second.Width), third?.Width ?? 0);
        return new FitResult(first, broken.Size, padX, Over(longest, boxW, padX, align), LineBreaker.StepOf(font), second, third);
    }

    private static float Over(float width, float boxW, float padX, LowerThirdAlign align) => align == LowerThirdAlign.Center ? width - boxW : width + padX - boxW;
}
