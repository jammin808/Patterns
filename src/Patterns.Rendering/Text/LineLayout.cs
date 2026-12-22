using SkiaSharp;

namespace Patterns.Rendering;

/// <summary>One glyph as the shaper placed it, in ems so that it holds at every size. The offsets move the glyph alone, right and down; the advance moves the pen.</summary>
public readonly record struct LaidGlyph(ushort Id, int Cluster, float AdvanceEm, float XEm, float YEm);

/// <summary>A stretch of a line in one font, one script and one direction, its glyphs in the order they stand from left to right.</summary>
public sealed class LaidRun
{
    internal LaidRun(SKTypeface face, bool asDrawn, bool rightToLeft, IReadOnlyList<LaidGlyph> glyphs)
    {
        Face = face;
        AsDrawn = asDrawn;
        RightToLeft = rightToLeft;
        Glyphs = glyphs;
    }

    public SKTypeface Face { get; }

    /// <summary>Whether the glyphs take the font's own advances at the size, as a simple text's do: a Latin name keeps its places when another script joins its line.</summary>
    public bool AsDrawn { get; }

    public bool RightToLeft { get; }

    public IReadOnlyList<LaidGlyph> Glyphs { get; }
}

/// <summary>
/// A line laid out for every size: its runs from left to right. No runs is a simple line, whose <see cref="Text"/> draws one
/// glyph after another in the font asked for.
/// </summary>
public sealed class LineLayout
{
    internal LineLayout(string text, IReadOnlyList<LaidRun>? runs = null, string missing = "", bool failed = false)
    {
        Text = text;
        Runs = runs ?? Array.Empty<LaidRun>();
        Missing = missing;
        Failed = failed;
    }

    /// <summary>The text that draws: the one asked for when it is simple as it stands, else that text cleaned.</summary>
    public string Text { get; }

    public IReadOnlyList<LaidRun> Runs { get; }

    /// <summary>The letters no font draws, each once, in reading order.</summary>
    public string Missing { get; }

    /// <summary>Whether the layout failed, and the text draws unshaped.</summary>
    public bool Failed { get; }
}
