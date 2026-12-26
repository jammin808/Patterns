using Patterns.Core.LowerThirds;

namespace Patterns.Rendering.LowerThirds;

/// <summary>
/// Answers the core's question about a name (<see cref="TextProbe"/>) by fitting it as the air does. The
/// lines and fonts are its own, never a sink's, which belong to that sink's thread; the lock is held for
/// one text at a time, so the page that asks at a keystroke never waits for a whole read.
/// </summary>
public static class TextFitProbe
{
    private static readonly object Gate = new();
    private static readonly PaintCache Paints = new();

    public static TextVerdict Ask(TextAsk asked)
    {
        var here = FontBook.Shared.Has(asked.Family);
        lock (Gate) return Fit(Paints, here, asked);
    }

    /// <summary>The answer in the fonts of a cache's own book: a test hands in a machine of its own.</summary>
    public static TextVerdict Fit(PaintCache paints, bool familyFound, TextAsk asked)
    {
        var font = paints.FontFor(asked.Family, asked.Bold);
        var fit = TextFit.Of(paints, asked.Text, font, (float)asked.SizePx, MathF.Max(1, (float)asked.WidthPx), asked.Shrink, asked.Align, (float)asked.HeightPx, asked.Lines);
        var (missing, failed) = (fit.Line.Missing, fit.Line.Failed);
        for (var i = 1; i < fit.Count; i++)
        {
            missing = string.Concat(missing.EnumerateRunes().Union(fit[i].Missing.EnumerateRunes()));
            failed |= fit[i].Failed;
        }
        return new TextVerdict(missing, failed, familyFound, fit.OverPx);
    }
}
