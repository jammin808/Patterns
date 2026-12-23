using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Patterns.Core.Services;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Patterns.Rendering;

/// <summary>
/// A line of text laid out in any script. A simple line keeps the plain draw, glyph after glyph, and never reaches the shaper;
/// any other is cut where its direction, its script or its font changes and each stretch is shaped with the whole line around it.
/// </summary>
public static class LineShaper
{
    /// <summary>The longest text that is shaped, in UTF-16 units: a feed is written elsewhere, and a layout's cost grows faster than its length.</summary>
    public const int LongestShaped = 4096;

    /// <summary>How many of one character's marks are looked for in a font before it is chosen; the shaped glyphs are the test either way.</summary>
    private const int MarksAsked = 64;

    private const int FailuresKept = 256;

    private static readonly ConcurrentDictionary<string, bool> Told = new();

    /// <summary>Lays a text out in the typeface asked for, borrowing from the book what it lacks. Never throws: a layout that fails says so and draws the text plainly.</summary>
    public static LineLayout Lay(string text, SKTypeface asked, FontBook book)
    {
        try
        {
            var tables = FaceTables.Of(asked);
            if (tables.IsSimple(text)) return new LineLayout(text);
            if (text.Length > LongestShaped) return new LineLayout(PlainText.Whole(text));
            var clean = PlainText.Clean(text);
            if (tables.IsSimple(clean)) return new LineLayout(clean);
            var bare = PlainText.WithoutSilent(clean);
            return tables.IsSimple(bare) ? new LineLayout(bare) : Shape(clean, asked, book);
        }
        catch (Exception ex)
        {
            if (Told.Count >= FailuresKept) Told.Clear();
            if (Told.TryAdd(text, true)) Log.Warn($"A line of {text.Length.ToString(CultureInfo.InvariantCulture)} characters could not be laid out; it draws unshaped.", ex);
            return new LineLayout(PlainText.Whole(text), failed: true);
        }
    }

    /// <summary>
    /// The layout at a font's size, ready to draw, and to be made again as the same glyphs in the same places. The font is read,
    /// never kept: whoever owns it may size it for another line or let it go while this one is held.
    /// </summary>
    public static TextLine Build(LineLayout layout, SKFont font)
    {
        var look = FontLook.Of(font);
        if (layout.Runs.Count == 0)
        {
            var asked = font.Typeface;
            return new TextLine(Glyphs(layout.Text, font), font.MeasureText(layout.Text), missing: layout.Missing, failed: layout.Failed)
            {
                Remake = () =>
                {
                    using var again = look.In(asked);
                    return Glyphs(layout.Text, again);
                },
            };
        }

        var placed = new PlacedRun[layout.Runs.Count];
        float x = 0;
        for (var r = 0; r < placed.Length; r++)
        {
            var run = layout.Runs[r];
            using var face = look.In(run.Face);
            var ids = new ushort[run.Glyphs.Count];
            for (var i = 0; i < ids.Length; i++) ids[i] = run.Glyphs[i].Id;
            var own = run.AsDrawn ? face.GetGlyphWidths(ids) : null;
            var em = font.Size * font.ScaleX;
            var places = new SKPoint[ids.Length];
            for (var i = 0; i < ids.Length; i++)
            {
                var glyph = run.Glyphs[i];
                places[i] = new SKPoint(x + glyph.XEm * em, glyph.YEm * font.Size);
                x += own is not null && glyph.AdvanceEm != 0 ? own[i] : glyph.AdvanceEm * em;
            }
            placed[r] = new PlacedRun(run.Face, ids, places);
        }
        return new TextLine(Glyphs(placed, look), x, shaped: true, layout.Missing, layout.Failed) { Remake = () => Glyphs(placed, look) };
    }

    /// <summary>A text one glyph after another; a blank for one with nothing to draw.</summary>
    private static SKTextBlob Glyphs(string text, SKFont font) => SKTextBlob.Create(text, font) ?? SKTextBlob.Create(" ", font)!;

    private static SKTextBlob Glyphs(PlacedRun[] runs, FontLook look)
    {
        using var builder = new SKTextBlobBuilder();
        foreach (var run in runs)
        {
            using var face = look.In(run.Face);
            builder.AddPositionedRun(run.Ids, face, run.Places);
        }
        return builder.Build()!;                                                                     // a shaped line has a run, and a run a glyph
    }

    /// <summary>The glyphs of one run and where each stands on the line, at the line's size.</summary>
    private sealed record PlacedRun(SKTypeface Face, ushort[] Ids, SKPoint[] Places);

    /// <summary>Everything of a font but its typeface, so that a borrowed face draws as the asked one does.</summary>
    private readonly record struct FontLook(
        float Size, float ScaleX, float SkewX, SKFontEdging Edging, SKFontHinting Hinting,
        bool Subpixel, bool Embolden, bool LinearMetrics, bool ForceAutoHinting, bool BaselineSnap, bool EmbeddedBitmaps)
    {
        internal static FontLook Of(SKFont font) => new(
            font.Size, font.ScaleX, font.SkewX, font.Edging, font.Hinting,
            font.Subpixel, font.Embolden, font.LinearMetrics, font.ForceAutoHinting, font.BaselineSnap, font.EmbeddedBitmaps);

        internal SKFont In(SKTypeface face) => new(face, Size, ScaleX, SkewX)
        {
            Edging = Edging, Hinting = Hinting, Subpixel = Subpixel, Embolden = Embolden, LinearMetrics = LinearMetrics,
            ForceAutoHinting = ForceAutoHinting, BaselineSnap = BaselineSnap, EmbeddedBitmaps = EmbeddedBitmaps,
        };
    }

    private static LineLayout Shape(string s, SKTypeface asked, FontBook book)
    {
        var line = new Characters(s);
        var levels = new byte[line.Count];
        Bidi.Levels(line.Codes, levels);
        var scripts = ScriptsOf(line.Codes);
        var language = LanguageOf(scripts);
        var faces = FacesOf(line, scripts, asked, book, language);

        var starts = new List<int>();
        for (var i = 0; i < line.Count; i++)
            if (i == 0 || levels[i] != levels[i - 1] || scripts[i] != scripts[i - 1] || !ReferenceEquals(faces[i], faces[i - 1])) starts.Add(i);
        var order = new int[starts.Count];
        Bidi.VisualOrder(starts.Select(i => levels[i]).ToArray(), order);

        using var buffer = new HB.Buffer();
        var plain = FaceTables.Of(asked);
        // Always set: left out, the shaper takes the machine's own language, and one show would draw two ways on two desks.
        using var spoken = new HB.Language(language.Length == 0 ? "und" : language);
        var runs = new List<LaidRun>(order.Length);
        var missing = new SortedSet<int>();
        foreach (var r in order)
        {
            var from = starts[r];
            var to = r + 1 < starts.Count ? starts[r + 1] : line.Count;
            var ofAsked = ReferenceEquals(faces[from], asked);
            var tables = ofAsked ? plain : FaceTables.Of(faces[from]);
            var asDrawn = DrawsAsWritten(scripts[from]) || (ofAsked && IsOfNoScript(line.Codes[from..to]));   // a time after an Arabic name stands as it does alone
            var rightToLeft = (levels[from] & 1) == 1;
            if (ofAsked && asDrawn && !rightToLeft && plain.PlainGlyphs(s, line.At(from), line.At(to)) is { } drawn)
            {
                if (drawn.Length > 0) runs.Add(new LaidRun(asked, asDrawn, rightToLeft, drawn));
                continue;
            }
            buffer.ClearContents();
            buffer.ContentType = HB.ContentType.Unicode;
            buffer.AddUtf16(s, line.At(from), line.At(to) - line.At(from));                       // the whole line is the context: a letter joins across a change of font
            buffer.Direction = rightToLeft ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
            buffer.Script = scripts[from];
            buffer.Language = spoken;
            tables.Shape(buffer, asDrawn ? Unshaped.Features : Array.Empty<HB.Feature>());

            var infos = buffer.GetGlyphInfoSpan();
            var places = buffer.GetGlyphPositionSpan();
            var em = 1f / tables.UnitsPerEm;
            var glyphs = new List<LaidGlyph>(infos.Length);
            for (var i = 0; i < infos.Length; i++)
            {
                var cluster = (int)infos[i].Cluster;
                if (infos[i].Codepoint == 0 && !AddLacking(missing, faces[from], s, line.GraphemeAt(cluster), EndOfCluster(infos, i, rightToLeft, line.At(to))))
                    continue;                                                                        // the box of a silent character the shaper does not hide
                glyphs.Add(new LaidGlyph((ushort)infos[i].Codepoint, cluster, places[i].XAdvance * em, places[i].XOffset * em, -places[i].YOffset * em));
            }
            if (glyphs.Count > 0) runs.Add(new LaidRun(faces[from], asDrawn, rightToLeft, glyphs));
        }
        return new LineLayout(s, runs, string.Concat(missing.Select(at => StringInfo.GetNextTextElement(s, at)).Distinct(StringComparer.Ordinal)));
    }

    /// <summary>The script of each character; a sign of no script of its own takes the one before it, and a leading one the first after it.</summary>
    private static HB.Script[] ScriptsOf(ReadOnlySpan<int> codes)
    {
        var scripts = new HB.Script[codes.Length];
        var last = HB.Script.Common;
        for (var i = 0; i < codes.Length; i++)
        {
            var script = HB.UnicodeFunctions.Default.GetScript(codes[i]);
            if (script == HB.Script.Common || script == HB.Script.Inherited || script == HB.Script.Unknown)
            {
                scripts[i] = last;
                continue;
            }
            if (last == HB.Script.Common) scripts.AsSpan(0, i).Fill(script);
            scripts[i] = last = script;
        }
        return scripts;
    }

    /// <summary>The language a line's letters give away: kana is Japanese and Hangul Korean, and Han with neither is written in the Simplified forms.</summary>
    private static string LanguageOf(HB.Script[] scripts) =>
        scripts.Contains(HB.Script.Hiragana) || scripts.Contains(HB.Script.Katakana) ? "ja"
        : scripts.Contains(HB.Script.Hangul) ? "ko"
        : scripts.Contains(HB.Script.Han) ? "zh-Hans"
        : "";

    /// <summary>
    /// The font of each character, chosen for a whole grapheme at a time. A space or a stop inside a borrowed font's text stays in
    /// that font. Digits do not, and nor do brackets and quotation marks: a pair opened beside one script and closed beside
    /// another would be drawn by two hands.
    /// </summary>
    private static SKTypeface[] FacesOf(Characters line, HB.Script[] scripts, SKTypeface asked, FontBook book, string language)
    {
        var faces = new SKTypeface[line.Count];
        var last = asked;
        Span<int> need = stackalloc int[MarksAsked];
        for (var i = 0; i < line.Count;)
        {
            var end = line.GraphemeEnd(i);
            var asks = 0;
            for (var k = i; k < end && asks < need.Length; k++)
                if (!PlainText.IsSilent(line.Codes[k])) need[asks++] = line.Codes[k];
            var wanted = need[..asks];
            var stays = !ReferenceEquals(last, asked) && i > 0 && scripts[i] == scripts[i - 1] && IsStop(line.Codes[i]) && FaceTables.Has(last, wanted);
            if (!stays) last = FaceTables.Has(asked, wanted) ? asked : book.For(wanted, scripts[i], asked.FontWeight, language) ?? FaceOfUnified(wanted, scripts[i], asked, book, language);
            faces.AsSpan(i, end - i).Fill(last);
            i = end;
        }
        return faces;
    }

    /// <summary>
    /// The last resort for a compatibility ideograph no font has: the font of the unified character Unicode calls its equal, which
    /// the shaper then draws in its place. The font asked for when there is none, and for any other character.
    /// </summary>
    private static SKTypeface FaceOfUnified(ReadOnlySpan<int> wanted, HB.Script script, SKTypeface asked, FontBook book, string language)
    {
        if (wanted.Length != 1 || !PlainText.IsCompatibilityIdeograph(wanted[0])) return asked;
        var typed = char.ConvertFromUtf32(wanted[0]);
        var unified = char.ConvertToUtf32(typed.Normalize(), 0);
        if (unified == wanted[0]) return asked;
        ReadOnlySpan<int> instead = stackalloc int[] { unified };
        return FaceTables.Has(asked, instead) ? asked : book.For(instead, script, asked.FontWeight, language) ?? asked;
    }

    /// <summary>Where the text behind a glyph ends, in UTF-16 units: the shaper may join a mark to the silent character before it, so one glyph's text can be more than a grapheme.</summary>
    private static int EndOfCluster(ReadOnlySpan<HB.GlyphInfo> infos, int glyph, bool rightToLeft, int runEnd)
    {
        var step = rightToLeft ? -1 : 1;
        for (var i = glyph + step; i >= 0 && i < infos.Length; i += step)
            if (infos[i].Cluster != infos[glyph].Cluster) return (int)infos[i].Cluster;
        return runEnd;
    }

    /// <summary>Notes where each grapheme of this stretch starts that the font is short of a letter of, and whether there was one. A silent character is no letter.</summary>
    private static bool AddLacking(SortedSet<int> missing, SKTypeface face, string s, int from, int to)
    {
        var any = false;
        while (from < to)
        {
            var grapheme = StringInfo.GetNextTextElement(s, from);
            foreach (var rune in grapheme.EnumerateRunes())
            {
                if (PlainText.IsSilent(rune.Value) || face.GetGlyph(rune.Value) != 0) continue;
                missing.Add(from);
                any = true;
                break;
            }
            from += grapheme.Length;
        }
        return any;
    }

    /// <summary>Whether every character belongs to no script of its own: digits, signs, spaces.</summary>
    private static bool IsOfNoScript(ReadOnlySpan<int> codes)
    {
        foreach (var code in codes) if (!PlainText.IsSilent(code) && HB.UnicodeFunctions.Default.GetScript(code) != HB.Script.Common) return false;
        return true;
    }

    /// <summary>A space, a dash or a stop that belongs to no script of its own. A straight quotation mark opens and closes, so it is none.</summary>
    private static bool IsStop(int code) =>
        code is not ('"' or '\'')
        && CharUnicodeInfo.GetUnicodeCategory(code) is UnicodeCategory.SpaceSeparator or UnicodeCategory.DashPunctuation or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.OtherPunctuation
        && HB.UnicodeFunctions.Default.GetScript(code) == HB.Script.Common;

    /// <summary>The scripts whose letters stand one after another: they keep the places a simple line gives them.</summary>
    private static bool DrawsAsWritten(HB.Script script) =>
        script == HB.Script.Latin || script == HB.Script.Greek || script == HB.Script.Cyrillic || script == HB.Script.Armenian || script == HB.Script.Georgian
        || script == HB.Script.Han || script == HB.Script.Hiragana || script == HB.Script.Katakana || script == HB.Script.Hangul || script == HB.Script.Common;

    /// <summary>What the shaper is told to leave alone in a script that draws as written. Apart from the rest, so that a simple line never loads the shaper.</summary>
    private static class Unshaped
    {
        internal static readonly HB.Feature[] Features = { Off("kern"), Off("liga"), Off("clig"), Off("calt") };

        private static HB.Feature Off(string tag) => new(HB.Tag.Parse(tag), 0u);
    }

    /// <summary>A line's code points, where each starts in its UTF-16 text, and the grapheme each belongs to.</summary>
    private sealed class Characters
    {
        private readonly int[] _codes;
        private readonly int[] _at;
        private readonly int[] _graphemes;

        internal Characters(string s)
        {
            _codes = new int[s.Length];
            _at = new int[s.Length + 1];
            foreach (var rune in s.EnumerateRunes())
            {
                _codes[Count] = rune.Value;
                _at[Count + 1] = _at[Count] + rune.Utf16SequenceLength;
                Count++;
            }
            _graphemes = new int[s.Length];
            for (var start = 0; start < s.Length;)
            {
                var length = StringInfo.GetNextTextElementLength(s.AsSpan(start));
                _graphemes.AsSpan(start, length).Fill(start);
                start += length;
            }
        }

        internal int Count { get; }

        internal ReadOnlySpan<int> Codes => _codes.AsSpan(0, Count);

        /// <summary>Where a code point starts, in UTF-16 units; the count itself is the text's end.</summary>
        internal int At(int index) => _at[index];

        /// <summary>Where the grapheme over a UTF-16 unit starts.</summary>
        internal int GraphemeAt(int unit) => _graphemes[unit];

        /// <summary>The first code point after the grapheme this one starts.</summary>
        internal int GraphemeEnd(int index)
        {
            var end = index + 1;
            while (end < Count && _graphemes[_at[end]] == _graphemes[_at[index]]) end++;
            return end;
        }
    }
}
