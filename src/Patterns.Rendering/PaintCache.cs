using Patterns.Core.Model;
using Patterns.Core.Services;
using SkiaSharp;

namespace Patterns.Rendering;

/// <summary>
/// Per-sink paint/font pool. The render hot path mutates these cached objects instead of
/// allocating — a sink renders on exactly one thread, so this is safe by construction.
/// </summary>
/// <param name="book">Which font draws what: the process's own, or a test's.</param>
public sealed class PaintCache(FontBook? book = null) : IDisposable
{
    private readonly FontBook _book = book ?? FontBook.Shared;

    private readonly SKPaint _fill = new() { IsAntialias = false, Style = SKPaintStyle.Fill };
    private readonly SKPaint _stroke = new() { IsAntialias = false, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
    private readonly SKPaint _fillAA = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _strokeAA = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
    private readonly SKPaint _text = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKFont FontRegular { get; } = new(Typefaces.Regular, 16) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
    public SKFont FontBold { get; } = new(Typefaces.SemiBold, 16) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };

    public SKPath ScratchPath { get; } = new();

    /// <summary>
    /// How many of a kind of thing each of a cache's two tables holds: the lines of text, the spaced
    /// words. A frame that draws no more different ones than this makes none of them again while it is
    /// held; a wall map with a label on each of its 200 tiles is such a frame.
    /// </summary>
    public const int LinesKept = 256;

    /// <summary>A text of more characters than this is a long one, kept in tables of its own: a feed may be megabytes, and each change of it is a new text.</summary>
    public const int LongText = 1024;

    /// <summary>How many long texts each of their two tables holds.</summary>
    public const int LongLinesKept = 4;

    /// <summary>How many wrapped texts each of their two tables holds: a board shows one at a time.</summary>
    public const int WrapsKept = 4;

    /// <summary>How many system fonts each of the two tables holds: a name typed letter by letter asks for one at every letter.</summary>
    public const int FamiliesKept = 16;

    private readonly TwoTables<(string Family, bool Bold), FamilyFont> _familyFonts = new(FamiliesKept);

    /// <summary>
    /// Font for a system family name (overlay text); empty/unknown falls back to the built-in
    /// Inter so text never disappears. Cached per sink. A font let go is disposed; its typeface is
    /// not, because the font book hands the same one to everybody who asks.
    /// </summary>
    public SKFont FontFor(string? family, bool bold)
    {
        if (string.IsNullOrWhiteSpace(family))
        {
            return bold ? FontBold : FontRegular;
        }
        var key = (family, bold);
        return (_familyFonts.Find(key) ?? _familyFonts.Keep(key, new FamilyFont(_book.Family(family, bold)))).Font;
    }

    /// <summary>A family's font with its typeface in hand: what is worked out once for a typeface is found by the object, and a font alone does not keep that alive.</summary>
    private sealed class FamilyFont(SKTypeface face) : IDisposable
    {
        public SKTypeface Face { get; } = face;

        public SKFont Font { get; } = new(face, 16) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };

        public void Dispose() => Font.Dispose();
    }

    /// <summary>The system fonts held (tests read it).</summary>
    public int FamilyCount => _familyFonts.Count;

    /// <summary>Aliased fill — for pixel-exact rects.</summary>
    public SKPaint Fill(SKColor color)
    {
        _fill.Color = color;
        _fill.Shader = null;
        _fill.BlendMode = SKBlendMode.SrcOver;
        return _fill;
    }

    /// <summary>Aliased 1px stroke — for pixel-exact hairlines.</summary>
    public SKPaint Stroke(SKColor color, float width = 1)
    {
        _stroke.Color = color;
        _stroke.StrokeWidth = width;
        _stroke.PathEffect = null;
        return _stroke;
    }

    public SKPaint FillAA(SKColor color)
    {
        _fillAA.Color = color;
        _fillAA.Shader = null;
        _fillAA.BlendMode = SKBlendMode.SrcOver;
        return _fillAA;
    }

    public SKPaint StrokeAA(SKColor color, float width = 1, SKPathEffect? dash = null)
    {
        _strokeAA.Color = color;
        _strokeAA.StrokeWidth = width;
        _strokeAA.PathEffect = dash;
        return _strokeAA;
    }

    public SKPaint Text(SKColor color)
    {
        _text.Color = color;
        return _text;
    }

    private SKRoundRect? _roundRect;

    /// <summary>One round rect to clip or draw with, set to the rect and radius asked for — never a new object per frame.</summary>
    public SKRoundRect RoundRect(SKRect rect, float radius)
    {
        _roundRect ??= new SKRoundRect();
        _roundRect.SetRect(rect, radius, radius);
        return _roundRect;
    }

    private readonly TwoTables<(string Text, SKFont Font, float Size), TextLine> _lines = new(LinesKept);
    private readonly TwoTables<(string Text, SKFont Font, float Size), TextLine> _longLines = new(LongLinesKept);
    private readonly TwoTables<(string[] Letters, SKFont Font, float Size, float Spacing), TextLine> _spaced = new(LinesKept);

    /// <summary>
    /// A text at a font's size as one line, laid out in whatever script it is written: its glyphs and
    /// its width, worked out once and drawn every frame after with nothing allocated while the frame
    /// has no more than <see cref="LinesKept"/> different lines (<see cref="LongLinesKept"/> long
    /// ones). Bounded — a text that changes every second cycles the tables — and a line in hand
    /// outlives as many new ones of its own kind. An empty text is a line of no width that draws
    /// nothing.
    /// </summary>
    public TextLine Line(string text, SKFont font)
    {
        var table = text.Length > LongText ? _longLines : _lines;
        var key = (text, font, font.Size);
        return table.Find(key) ?? table.Keep(key, LineShaper.Build(LineShaper.Lay(text, FaceOf(font), _book), font));
    }

    /// <summary>
    /// How wide <see cref="Line"/> would be. A plain text is measured and not kept: a wrap or a cut
    /// asks after many texts and draws few of them, and none of the others may push a drawn one out.
    /// </summary>
    public float WidthOf(string text, SKFont font) => DrawsPlainly(text, font) ? font.MeasureText(text) : Line(text, font).Width;

    private readonly TwoTables<(string Text, SKFont Font, float Size, float Width, int Most), IReadOnlyList<string>> _wraps = new(WrapsKept);

    /// <summary>
    /// A text's lines of at most a width at the font's size, broken at spaces (a word longer than a line stands alone), and no
    /// more of them than asked for. Worked out once and kept: every break tried in a script that is shaped is a line laid out,
    /// and a long text that stands still would lay all of them out again for every frame. Each line reads the way its paragraph
    /// does, whatever word it starts with.
    /// </summary>
    public IReadOnlyList<string> Wrap(string text, SKFont font, float maxWidth, int most = int.MaxValue)
    {
        var key = (text, font, font.Size, maxWidth, most);
        return _wraps.Find(key) ?? _wraps.Keep(key, Break(text, font, maxWidth, most));
    }

    private List<string> Break(string text, SKFont font, float maxWidth, int most)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var plain = DrawsPlainly(paragraph, font);
            var direction = plain ? 0 : Bidi.DirectionOf(paragraph);
            string Read(string line) => plain ? line : PlainText.ReadingAs(line, direction);
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length == 0 || WidthOf(Read(candidate), font) <= maxWidth)
                {
                    line = candidate;
                    continue;
                }
                lines.Add(Read(line));
                if (lines.Count >= most) return lines;
                line = word;
            }
            if (line.Length > 0) lines.Add(Read(line));
            if (lines.Count >= most) return lines;
        }
        return lines;
    }

    private readonly TwoTables<(string Text, SKFont Font, float Size, float Width, float Height, int Most, bool Shrink), BrokenText> _broken = new(LinesKept);

    /// <summary>
    /// The lines a text stands on in a box of this room, at most so many, and the size they are drawn at: chosen once
    /// (<see cref="LineBreaker"/>) and kept, so the air asks at every frame for nothing. The words are kept and not their
    /// glyphs, which <see cref="Line"/> holds. The font is at the size asked for, and is left there.
    /// </summary>
    public BrokenText Broken(string text, SKFont font, float width, float height, int most, bool shrink)
    {
        var key = (text, font, font.Size, width, height, most, shrink);
        return _broken.Find(key) ?? _broken.Keep(key, LineBreaker.Of(this, text, font, width, height, most, shrink, LowerThirds.TextFit.Floor));
    }

    /// <summary>How wide a text is, laid out for the answer alone and not kept in any script: a word asked about once, to be drawn with others round it.</summary>
    internal float MeasureOnce(string text, SKFont font)
    {
        if (DrawsPlainly(text, font)) return font.MeasureText(text);
        using var line = LineShaper.Build(LineShaper.Lay(text, FaceOf(font), _book), font);
        return line.Width;
    }

    /// <summary>The faces a text's line is drawn in, in this font and out of this cache's book: the font's own first, which says where the line sits even when it has none of its letters, then one for each stretch.</summary>
    internal IEnumerable<SKTypeface> FacesOf(string text, SKFont font)
    {
        var asked = FaceOf(font);
        return LineShaper.Lay(text, asked, _book).Runs.Select(run => run.Face).Prepend(asked).Distinct();
    }

    /// <summary>Whether a text draws right one glyph after another in this font, as the canvas's own string draw puts it.</summary>
    public static bool DrawsPlainly(string text, SKFont font) => FaceTables.Of(FaceOf(font)).IsSimple(text);

    private static SKTypeface FaceOf(SKFont font) => font.Typeface ?? SKTypeface.Default;

    /// <summary>White, because a recorded picture folds the alpha of a black layer into the draw inside it, and a shaped line's joins would show again.</summary>
    private readonly SKPaint _layer = new();

    /// <summary>
    /// Draws a line with its left edge, its middle or its right edge at <paramref name="x"/>. The
    /// picture of a simple text is the one the canvas's own string draw gives, whatever scale and turn
    /// the line was drawn under before. The glyphs of a shaped line overlap where they join, and a
    /// translucent paint would show every join twice as strong: they are drawn opaque into one layer
    /// and the layer takes the paint's alpha. <paramref name="blurSigma"/> is the paint's blur, the
    /// room that layer has to leave round the line; a line drawn straight to the canvas needs none and
    /// does not read it.
    /// </summary>
    public void DrawLine(SKCanvas c, TextLine line, float x, float baseline, SKTextAlign align, SKPaint paint, float blurSigma = 0)
    {
        var left = align switch
        {
            SKTextAlign.Center => x - line.Width * 0.5f,
            SKTextAlign.Right => x - line.Width,
            _ => x,
        };
        var colour = paint.Color;
        var layered = line.Shaped && colour.Alpha < byte.MaxValue;
        if (layered)
        {
            var room = line.BlobUnder(c.TotalMatrix).Bounds;
            room.Offset(left, baseline);
            room.Inflate(3 * blurSigma + 1, 3 * blurSigma + 1);
            _layer.Color = SKColors.White.WithAlpha(colour.Alpha);
            c.SaveLayer(room, _layer);
            paint.Color = colour.WithAlpha(byte.MaxValue);
        }
        c.DrawText(line.BlobUnder(c.TotalMatrix), left, baseline, paint);
        if (!layered) return;
        paint.Color = colour;
        c.Restore();
    }

    /// <summary>The glyphs of <see cref="Line"/>, for a caller that places them itself.</summary>
    public SKTextBlob TextBlob(string text, SKFont font) => Line(text, font).Blob;

    /// <summary>A word drawn letter by letter with a set spacing — the badge's name — as one positioned blob, with its width; built when the size or the spacing changes.</summary>
    public (SKTextBlob Blob, float Width) SpacedWord(string[] letters, SKFont font, float spacing)
    {
        var key = (letters, font, font.Size, spacing);
        var word = _spaced.Find(key) ?? _spaced.Keep(key, Space(letters, font, spacing));
        return (word.Blob, word.Width);
    }

    private static TextLine Space(string[] letters, SKFont font, float spacing)
    {
        using var builder = new SKTextBlobBuilder();
        var glyphs = new List<ushort>(letters.Length);
        var positions = new List<SKPoint>(letters.Length);
        float x = 0;
        foreach (var letter in letters)
        {
            var advance = font.MeasureText(letter);
            var letterGlyphs = font.GetGlyphs(letter);
            if (letterGlyphs.Length == 1)
            {
                glyphs.Add(letterGlyphs[0]);
                positions.Add(new SKPoint(x, 0));
            }
            else if (letterGlyphs.Length > 1)
            {
                // A letter of several glyphs (a ligature's parts): each at its own advance inside the letter.
                var widths = font.GetGlyphWidths(letterGlyphs);
                var gx = x;
                for (var i = 0; i < letterGlyphs.Length; i++)
                {
                    glyphs.Add(letterGlyphs[i]);
                    positions.Add(new SKPoint(gx, 0));
                    gx += widths[i];
                }
            }
            x += advance + spacing;
        }
        var run = builder.AllocatePositionedRun(font, glyphs.Count);
        run.SetGlyphs(glyphs.ToArray());
        run.SetPositions(positions.ToArray());
        var blob = builder.Build() ?? SKTextBlob.Create(" ", font)!;
        return new TextLine(blob, Math.Max(0, x - spacing));
    }

    /// <summary>The lines and spaced words held (tests read it).</summary>
    public int BlobCount => _lines.Count + _longLines.Count + _spaced.Count;

    public void Dispose()
    {
        _fill.Dispose();
        _stroke.Dispose();
        _fillAA.Dispose();
        _strokeAA.Dispose();
        _text.Dispose();
        _layer.Dispose();
        FontRegular.Dispose();
        FontBold.Dispose();
        _familyFonts.Dispose();
        ScratchPath.Dispose();
        _lines.Dispose();
        _longLines.Dispose();
        _wraps.Dispose();
        _broken.Dispose();
        _spaced.Dispose();
        _roundRect?.Dispose();
        _roundRect = null;
    }

    /// <summary>
    /// A bounded cache in two tables. A thing asked for is moved to the young table; when that one is
    /// full it becomes the old one, and only then is what the old one still held let go. So what is
    /// used every frame stays, as long as a frame uses no more than one table holds, and a thing in
    /// hand outlives the next table's worth of new ones.
    /// </summary>
    private sealed class TwoTables<TKey, TValue>(int size) : IDisposable
        where TKey : notnull
        where TValue : class
    {
        private Dictionary<TKey, TValue> _young = new();
        private Dictionary<TKey, TValue> _old = new();

        public int Count => _young.Count + _old.Count;

        public TValue? Find(TKey key)
        {
            if (_young.TryGetValue(key, out var hit)) return hit;
            return _old.Remove(key, out hit) ? Keep(key, hit) : null;
        }

        public TValue Keep(TKey key, TValue value)
        {
            if (_young.Count >= size)
            {
                (_young, _old) = (_old, _young);
                Forget(_young);
            }
            _young[key] = value;
            return value;
        }

        private static void Forget(Dictionary<TKey, TValue> table)
        {
            foreach (var value in table.Values) (value as IDisposable)?.Dispose();
            table.Clear();
        }

        public void Dispose()
        {
            Forget(_young);
            Forget(_old);
        }
    }
}

/// <summary>Resolved colours for one frame. Measurement lines stay neutral; accents take branding.</summary>
public readonly record struct Palette
{
    public required SKColor Bg { get; init; }
    public required SKColor Line { get; init; }
    public required SKColor SubtleLine { get; init; }
    public required SKColor Accent { get; init; }
    public required SKColor Secondary { get; init; }
    public required SKColor Text { get; init; }
    public required SKColor ChipBg { get; init; }
    public required bool Branded { get; init; }

    public static Palette Resolve(ShowSnapshot s)
    {
        var brand = s.State.Brand;
        var branded = brand.ApplyToPatterns;
        var accent = s.Color(brand.PrimaryColor, new SKColor(0x3E, 0xC1, 0xF3));
        var secondary = s.Color(brand.SecondaryColor, new SKColor(0xF0, 0x3E, 0xAE));
        return new Palette
        {
            Bg = branded ? s.Color(brand.BackgroundColor, SKColors.Black) : SKColors.Black,
            Line = SKColors.White,
            SubtleLine = new SKColor(0xFF, 0xFF, 0xFF, 0x46),
            Accent = accent,
            Secondary = secondary,
            Text = branded ? s.Color(brand.TextColor, SKColors.White) : SKColors.White,
            ChipBg = new SKColor(0x00, 0x00, 0x00, 0xB4),
            Branded = branded,
        };
    }
}
