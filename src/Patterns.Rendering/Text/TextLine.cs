using SkiaSharp;

namespace Patterns.Rendering;

/// <summary>
/// One line of text ready to draw: its glyphs in place as one blob, and how wide it is. The width is
/// the sum of the advances, what an alignment and a fit are worked out from; the blob's own bounds
/// are a loose box round the glyphs and measure nothing.
/// </summary>
public sealed class TextLine(SKTextBlob blob, float width, bool shaped = false, string missing = "", bool failed = false) : IDisposable
{
    public SKTextBlob Blob { get; private set; } = blob;

    /// <summary>Makes the same glyphs again as a new blob; null is a line that has only the one.</summary>
    public Func<SKTextBlob>? Remake { get; init; }

    public float Width { get; } = width;

    /// <summary>The glyphs were placed by a shaper and may overlap; false is a line drawn letter after letter.</summary>
    public bool Shaped { get; } = shaped;

    /// <summary>The letters no font on this machine draws, each once, in reading order; empty when every one draws.</summary>
    public string Missing { get; } = missing;

    /// <summary>The line could not be laid out and is drawn letter after letter instead.</summary>
    public bool Failed { get; } = failed;

    private SKMatrix _drawnUnder;
    private bool _drawn;

    /// <summary>
    /// The glyphs to draw under this canvas matrix. A blob is drawn under one scale and turn only: a
    /// GPU canvas keeps what it built for a blob, outlines or pixels, and may draw that again at another
    /// size, so the picture would hang on what the line went through before. Another scale or turn is
    /// given a new blob; a line that stands or only travels keeps the one it has.
    /// </summary>
    public SKTextBlob BlobUnder(in SKMatrix matrix)
    {
        if (_drawn && Remake is not null && !SameButForPlace(in matrix, in _drawnUnder))
        {
            var again = Remake();
            Blob.Dispose();
            Blob = again;
        }
        _drawnUnder = matrix;
        _drawn = true;
        return Blob;
    }

    private static bool SameButForPlace(in SKMatrix a, in SKMatrix b)
        => a.ScaleX.Equals(b.ScaleX) && a.ScaleY.Equals(b.ScaleY) && a.SkewX.Equals(b.SkewX) && a.SkewY.Equals(b.SkewY)
           && a.Persp0.Equals(b.Persp0) && a.Persp1.Equals(b.Persp1) && a.Persp2.Equals(b.Persp2);

    public void Dispose() => Blob.Dispose();
}
