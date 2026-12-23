using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Patterns.Rendering;

/// <summary>
/// What is kept of one typeface for the life of the process: the characters that need no shaping in it, and the shaper's own
/// font at the typeface's design units, one for every size. Any thread may ask; a shape holds the font's own lock. Each part is
/// built when it is first asked for, so a text every character of which is simple never reaches the shaper.
/// </summary>
public sealed class FaceTables
{
    private const int PageSize = 256;
    private const int WordBits = 64;

    private static readonly ConditionalWeakTable<SKTypeface, FaceTables> All = new();

    private readonly SKTypeface _typeface;
    private readonly ulong[]?[] _simple = new ulong[0x10000 / PageSize][];
    private readonly Lazy<HB.Font> _font;
    private readonly object _shaping = new();

    private FaceTables(SKTypeface typeface)
    {
        _typeface = typeface;
        UnitsPerEm = Math.Max(1, typeface.UnitsPerEm);
        _font = new Lazy<HB.Font>(() => ShaperFont(typeface, UnitsPerEm));
    }

    public static FaceTables Of(SKTypeface t) => All.GetValue(t, static typeface => new FaceTables(typeface));

    public int UnitsPerEm { get; }

    /// <summary>Whether every character of a text is in the plain set and in this typeface: it then draws right one glyph after another.</summary>
    public bool IsSimple(ReadOnlySpan<char> text)
    {
        foreach (var c in text) if (!IsSimple(c)) return false;
        return true;
    }

    /// <summary>How many pages of characters this typeface has been asked about (tests read it): a new font on the air waits for the letters of its line, not for all it holds.</summary>
    public int PagesRead => _simple.Count(static page => page is not null);

    private bool IsSimple(char c)
    {
        ref var kept = ref _simple[c / PageSize];
        var page = Volatile.Read(ref kept);
        if (page is null)
        {
            page = SimplePage(_typeface, c / PageSize * PageSize);                                   // two threads may read a page twice, and read the same
            Volatile.Write(ref kept, page);
        }
        var at = c % PageSize;
        return ((page[at / WordBits] >> (at % WordBits)) & 1) != 0;
    }

    /// <summary>
    /// The glyphs a plain draw of this stretch would take, one after another from the left, its silent characters left out; null
    /// when the stretch is not simple in this typeface. A variation selector asks for another form of its letter, which only the shaper answers.
    /// </summary>
    internal LaidGlyph[]? PlainGlyphs(string s, int from, int to)
    {
        var ids = new List<ushort>(to - from);
        var clusters = new List<int>(to - from);
        for (var i = from; i < to; i++)
        {
            var c = s[i];
            if (IsSimple(c))
            {
                ids.Add(_typeface.GetGlyph(c));
                clusters.Add(i);
            }
            else if (!PlainText.IsSilent(c) || c is >= '\uFE00' and <= '\uFE0F') return null;
        }
        // At one pixel a unit, with nothing fitted to the grid, a width in pixels is the font's own in units.
        using var font = new SKFont(_typeface, UnitsPerEm) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };
        var widths = font.GetGlyphWidths(ids.ToArray());
        var glyphs = new LaidGlyph[ids.Count];
        for (var i = 0; i < glyphs.Length; i++) glyphs[i] = new LaidGlyph(ids[i], clusters[i], widths[i] / UnitsPerEm, 0, 0);
        return glyphs;
    }

    /// <summary>Whether a typeface has a glyph for each of these.</summary>
    internal static bool Has(SKTypeface typeface, ReadOnlySpan<int> cps)
    {
        foreach (var cp in cps) if (typeface.GetGlyph(cp) == 0) return false;
        return true;
    }

    /// <summary>Turns the buffer's characters into this typeface's glyphs, in design units.</summary>
    internal void Shape(HB.Buffer buffer, HB.Feature[] features)
    {
        lock (_shaping) _font.Value.Shape(buffer, features);
    }

    /// <summary>One bit for each UTF-16 unit of a page: a look-up per character is all a simple text costs once its pages are read.</summary>
    private static ulong[] SimplePage(SKTypeface typeface, int first)
    {
        Span<int> cps = stackalloc int[PageSize];
        Span<ushort> glyphs = stackalloc ushort[PageSize];
        for (var i = 0; i < PageSize; i++) cps[i] = PlainText.InPlainSet(first + i) ? first + i : ' ';
        using (var font = new SKFont(typeface, 16)) font.GetGlyphs(cps, glyphs);
        var page = new ulong[PageSize / WordBits];
        for (var i = 0; i < PageSize; i++)
            if (glyphs[i] != 0 && PlainText.InPlainSet(first + i)) page[i / WordBits] |= 1UL << (i % WordBits);
        return page;
    }

    /// <summary>The tables are handed over as the shaper asks for each, so a font of many megabytes is not copied to read its rules.</summary>
    private static HB.Font ShaperFont(SKTypeface typeface, int unitsPerEm)
    {
        var face = new HB.Face((_, tag) => typeface.TryGetTableData((uint)tag, out var table) ? Pinned(table) : HB.Blob.Empty) { UnitsPerEm = unitsPerEm };
        var font = new HB.Font(face);
        font.SetScale(unitsPerEm, unitsPerEm);
        font.SetFunctionsOpenType();
        return font;
    }

    private static HB.Blob Pinned(byte[] table)
    {
        var pin = GCHandle.Alloc(table, GCHandleType.Pinned);
        return new HB.Blob(pin.AddrOfPinnedObject(), table.Length, HB.MemoryMode.ReadOnly, pin.Free);
    }
}
