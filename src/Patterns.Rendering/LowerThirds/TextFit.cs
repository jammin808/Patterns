using Patterns.Core.LowerThirds;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds;

/// <summary>A text fitted to its box: the line at the size it is drawn, that size, the room kept at the box's sides, and how far the line runs past the box's edge (nought or less inside it).</summary>
public readonly record struct FitResult(TextLine Line, float Size, float PadX, float OverPx);

/// <summary>How an element's words are fitted to its box: the one rule the air draws by and the checks measure by.</summary>
public static class TextFit
{
    /// <summary>A text shrinks to this share of the size it was given and no further.</summary>
    public const float Floor = 0.4f;

    /// <summary>
    /// Fits a text to a box of this width, shrinking when it may; the font is left at the size drawn.
    /// The words may use the padding, which is only where they start: past the box is what counts as
    /// out of it, on the right for a line set from the left, on the left for one set from the right,
    /// and both sides together for a centred one.
    /// </summary>
    public static FitResult Of(PaintCache pc, string text, SKFont font, float size, float boxW, bool shrink, LowerThirdAlign align)
    {
        font.Size = size;
        var padX = MathF.Min(boxW * 0.1f, size * 0.35f);
        var avail = MathF.Max(1, boxW - 2 * padX);
        var line = pc.Line(text, font);
        if (shrink && line.Width > avail)
        {
            size = MathF.Max(size * Floor, size * avail / line.Width);
            font.Size = size;
            line = pc.Line(text, font);
        }
        var over = align == LowerThirdAlign.Center ? line.Width - boxW : line.Width + padX - boxW;
        return new FitResult(line, size, padX, over);
    }
}
