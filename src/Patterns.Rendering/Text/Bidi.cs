using System.Globalization;
using HarfBuzzSharp;

namespace Patterns.Rendering;

/// <summary>
/// Unicode's bidirectional algorithm (UAX #9) for one line: which way each character reads, and the order the eye meets them
/// in. Rules P2-P3, W1-W7, N0-N2, I1-I2 and L1-L2 are whole, and so are the isolates (X5a-X6a), which hold one stretch's reading
/// apart from the line round it; the explicit embedding and override codes are read as if they were not there.
/// </summary>
public static class Bidi
{
    /// <summary>The Bidi_Class values the rules name; an embedding or an override code counts as <see cref="BN"/>.</summary>
    private enum Kind : byte { L, R, AL, EN, ES, ET, AN, CS, NSM, BN, B, S, WS, ON, LRI, RLI, FSI, PDI }

    /// <summary>UAX #9 BD2: the deepest level an isolate may take; one that would go deeper reads as if its codes were plain signs.</summary>
    private const int Deepest = 125;

    /// <summary>UAX #9 BD16: how deep brackets nest before pairing stops.</summary>
    private const int BracketsDeep = 63;

    /// <summary>
    /// The embedding level of every code point (odd reads right to left), and the line's own as the answer.
    /// <paramref name="para"/> is 0 or 1 to set the line's direction, -1 to take it from the first letter with one.
    /// </summary>
    public static int Levels(ReadOnlySpan<int> cps, Span<byte> levels, int para = -1)
    {
        var n = cps.Length;
        var was = new Kind[n];
        for (var i = 0; i < n; i++) was[i] = KindOf(cps[i]);
        if (para < 0) para = FirstStrong(was);
        for (var i = 0; i < n; i++) levels[i] = (byte)para;
        Resolve(cps, was, levels, para);
        for (var i = 1; i < n; i++) if (was[i] == Kind.BN) levels[i] = levels[i - 1];

        var trailing = true;                                                                     // L1: spaces at the end, and separators, read as the line does
        for (var i = n - 1; i >= 0; i--)
        {
            if (was[i] is Kind.B or Kind.S) trailing = true;
            else if (was[i] is not (Kind.WS or Kind.BN) && !IsIsolateCode(was[i])) trailing = false;
            if (trailing) levels[i] = (byte)para;
        }
        return para;
    }

    /// <summary>Which way a text reads on its own: 1 when its first letter with a direction is a right-to-left one, else 0.</summary>
    public static int DirectionOf(string text)
    {
        var kinds = new Kind[text.Length];
        var n = 0;
        foreach (var rune in text.EnumerateRunes()) kinds[n++] = KindOf(rune.Value);
        return FirstStrong(kinds.AsSpan(0, n));
    }

    /// <summary>Whether any character of a text reads right to left, or is a number that does.</summary>
    public static bool HasRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value >= 0x590 && KindOf(rune.Value) is Kind.R or Kind.AL or Kind.AN) return true;
        return false;
    }

    /// <summary>
    /// A stretch at one embedding level. What an isolate holds is resolved alone, a level up in its own direction, and the
    /// stretch round it sees only the two codes, as signs of no direction.
    /// </summary>
    private static void Resolve(ReadOnlySpan<int> cps, ReadOnlySpan<Kind> was, Span<byte> levels, int level)
    {
        var at = new int[cps.Length];
        var m = 0;
        for (var i = 0; i < cps.Length; i++)
        {
            if (was[i] == Kind.BN) continue;                                                     // X9: a boundary neutral takes no part
            at[m++] = i;
            if (!Isolates(was[i])) continue;
            var end = i + 1 + EndOfIsolate(was[(i + 1)..]);
            var held = was[(i + 1)..end];
            var way = was[i] switch { Kind.LRI => 0, Kind.RLI => 1, _ => FirstStrong(held) };
            var inner = level + ((level & 1) == way ? 2 : 1);                                    // X5a-X5c: the next level that reads its way
            if (inner > Deepest) continue;
            Resolve(cps[(i + 1)..end], held, levels[(i + 1)..end], inner);
            i = end - 1;
        }
        var edge = (level & 1) == 1 ? Kind.R : Kind.L;                                           // the start and the end of the stretch read as it does
        var kinds = new Kind[m];
        for (var i = 0; i < m; i++) kinds[i] = IsIsolateCode(was[at[i]]) ? Kind.ON : was[at[i]];

        ResolveWeak(kinds, edge);
        ResolveBrackets(cps, at.AsSpan(0, m), was, kinds, edge);
        ResolveNeutral(kinds, edge);

        for (var i = 0; i < m; i++) levels[at[i]] = (byte)(level + StepOf(kinds[i], level));     // I1, I2
    }

    private static bool Isolates(Kind kind) => kind is Kind.LRI or Kind.RLI or Kind.FSI;

    private static bool IsIsolateCode(Kind kind) => kind is Kind.LRI or Kind.RLI or Kind.FSI or Kind.PDI;

    /// <summary>BD9: where the code stands that closes an isolate opened just before this stretch; the stretch's end when none does.</summary>
    private static int EndOfIsolate(ReadOnlySpan<Kind> kinds)
    {
        var open = 0;
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Isolates(kinds[i])) open++;
            else if (kinds[i] == Kind.PDI && open-- == 0) return i;
        }
        return kinds.Length;
    }

    /// <summary>Rule L2: the places from left to right, each naming the item that stands there. The items may be characters or whole runs, each with its level.</summary>
    public static void VisualOrder(ReadOnlySpan<byte> levels, Span<int> order)
    {
        int highest = 0, lowestOdd = byte.MaxValue;
        for (var i = 0; i < levels.Length; i++)
        {
            order[i] = i;
            highest = Math.Max(highest, levels[i]);
            if ((levels[i] & 1) == 1) lowestOdd = Math.Min(lowestOdd, levels[i]);
        }
        for (var level = highest; level >= lowestOdd; level--)
        {
            var i = 0;
            while (i < levels.Length)
            {
                var end = i;
                while (end < levels.Length && levels[order[end]] >= level) end++;
                order[i..end].Reverse();
                i = Math.Max(end, i + 1);
            }
        }
    }

    /// <summary>The bracket that closes this one; the same code point for an opening mark that is no bracket of the algorithm's.</summary>
    private static int ClosingOf(int open) => open switch
    {
        0x2329 => 0x3009,                                                                        // canonically the same pair as U+3008
        0x201A or 0x201E or 0x301D or 0xFD3F => open,                                            // quotation marks and the ornate parenthesis are opening punctuation and not brackets
        _ => UnicodeFunctions.Default.GetMirroring(open),
    };

    private static int FirstStrong(ReadOnlySpan<Kind> kinds)                                      // P2, P3: what an isolate holds says nothing of the line
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] == Kind.L) return 0;
            if (kinds[i] is Kind.R or Kind.AL) return 1;
            if (Isolates(kinds[i])) i += EndOfIsolate(kinds[(i + 1)..]);
        }
        return 0;
    }

    private static int StepOf(Kind kind, int para) => (para & 1) == 0
        ? kind switch { Kind.R => 1, Kind.AN or Kind.EN => 2, _ => 0 }
        : kind == Kind.R ? 0 : 1;

    private static void ResolveWeak(Span<Kind> t, Kind edge)
    {
        var before = edge;                                                                       // W1: a mark is what it sits on
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] == Kind.NSM) t[i] = before;
            before = t[i];
        }
        var strong = edge;                                                                       // W2, W3: digits after an Arabic letter are Arabic numbers
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] is Kind.L or Kind.R or Kind.AL) strong = t[i];
            else if (t[i] == Kind.EN && strong == Kind.AL) t[i] = Kind.AN;
        }
        foreach (ref var kind in t) if (kind == Kind.AL) kind = Kind.R;
        for (var i = 1; i < t.Length - 1; i++)                                                   // W4: one separator between two numbers of a kind is part of them
        {
            if (t[i - 1] != t[i + 1]) continue;
            if ((t[i] == Kind.ES && t[i - 1] == Kind.EN) || (t[i] == Kind.CS && t[i - 1] is Kind.EN or Kind.AN)) t[i] = t[i - 1];
        }
        for (var i = 0; i < t.Length; i++)                                                       // W5: a run of terminators beside a number is part of it
        {
            if (t[i] != Kind.ET) continue;
            var end = i;
            while (end < t.Length && t[end] == Kind.ET) end++;
            if ((i > 0 && t[i - 1] == Kind.EN) || (end < t.Length && t[end] == Kind.EN)) t[i..end].Fill(Kind.EN);
            i = end - 1;
        }
        foreach (ref var kind in t) if (kind is Kind.ES or Kind.ET or Kind.CS) kind = Kind.ON;   // W6
        strong = edge;                                                                           // W7: a number among left-to-right letters reads with them
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] is Kind.L or Kind.R) strong = t[i];
            else if (t[i] == Kind.EN && strong == Kind.L) t[i] = Kind.L;
        }
    }

    /// <summary>N0: a pair of brackets reads one way, by what stands inside it and then by what stands before it.</summary>
    private static void ResolveBrackets(ReadOnlySpan<int> cps, ReadOnlySpan<int> at, ReadOnlySpan<Kind> was, Span<Kind> t, Kind edge)
    {
        foreach (var (open, close) in PairsOf(cps, at, t))
        {
            bool along = false, against = false;
            for (var i = open + 1; i < close && !along; i++)
            {
                if (!HasDirection(t[i])) continue;
                if (DirectionOf(t[i]) == edge) along = true;
                else against = true;
            }
            if (!along && !against) continue;
            var to = along ? edge : LastDirection(t[..open], edge);
            t[open] = t[close] = to;
            for (var i = open + 1; i < t.Length && was[at[i]] == Kind.NSM; i++) t[i] = to;       // a mark on a bracket goes with it
            for (var i = close + 1; i < t.Length && was[at[i]] == Kind.NSM; i++) t[i] = to;
        }
    }

    private static List<(int Open, int Close)> PairsOf(ReadOnlySpan<int> cps, ReadOnlySpan<int> at, ReadOnlySpan<Kind> t)
    {
        var pairs = new List<(int Open, int Close)>();
        Span<(int Closing, int At)> open = stackalloc (int, int)[BracketsDeep];
        var depth = 0;
        for (var i = 0; i < t.Length; i++)
        {
            if (t[i] != Kind.ON) continue;
            var c = cps[at[i]];
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.OpenPunctuation)
            {
                var closing = ClosingOf(c);
                if (closing == c) continue;
                if (depth == BracketsDeep) return new List<(int, int)>();
                open[depth++] = (closing, i);
            }
            else if (category == UnicodeCategory.ClosePunctuation)
            {
                if (c == 0x232A) c = 0x3009;
                for (var k = depth - 1; k >= 0; k--)
                {
                    if (open[k].Closing != c) continue;
                    pairs.Add((open[k].At, i));
                    depth = k;
                    break;
                }
            }
        }
        pairs.Sort(static (a, b) => a.Open.CompareTo(b.Open));
        return pairs;
    }

    private static void ResolveNeutral(Span<Kind> t, Kind edge)                                   // N1, N2
    {
        for (var i = 0; i < t.Length; i++)
        {
            if (!IsNeutral(t[i])) continue;
            var end = i;
            while (end < t.Length && IsNeutral(t[end])) end++;
            var before = i == 0 ? edge : DirectionOf(t[i - 1]);
            var after = end == t.Length ? edge : DirectionOf(t[end]);
            t[i..end].Fill(before == after ? before : edge);
            i = end - 1;
        }
    }

    private static Kind LastDirection(ReadOnlySpan<Kind> t, Kind edge)
    {
        for (var i = t.Length - 1; i >= 0; i--) if (HasDirection(t[i])) return DirectionOf(t[i]);
        return edge;
    }

    private static bool IsNeutral(Kind kind) => kind is Kind.ON or Kind.WS or Kind.S or Kind.B;

    private static bool HasDirection(Kind kind) => kind is Kind.L or Kind.R or Kind.EN or Kind.AN;

    /// <summary>N0 and N1: beside a neutral, a number reads as a right-to-left letter does.</summary>
    private static Kind DirectionOf(Kind kind) => kind == Kind.L ? Kind.L : Kind.R;

    private static bool In(int c, int first, int last) => c >= first && c <= last;

    /// <summary>
    /// The symbols, numbers and punctuation that read left to right as letters do (Bidi_Class L): the danda, circled letters,
    /// the letter pairs of a flag. Only a character of those categories is looked for here; a range may run over others.
    /// </summary>
    private static readonly (int First, int Last)[] LeftToRightSigns =
    {
        (0x482, 0x589), (0x964, 0xBF2), (0xC77, 0xC77), (0xC7F, 0xF38), (0xF85, 0x137C), (0x166D, 0x166E), (0x16EB, 0x17DA), (0x19DA, 0x19DA),
        (0x1A1E, 0x1CD3), (0x214F, 0x214F), (0x2336, 0x237A), (0x2395, 0x2395), (0x249C, 0x24E9), (0x26AC, 0x26AC), (0x2800, 0x28FF),
        (0x2D70, 0x2D70), (0x3190, 0x319F), (0x3200, 0x321C), (0x3220, 0x324F), (0x3260, 0x327B), (0x327F, 0x32B0), (0x32C0, 0x32CB),
        (0x32D0, 0x3376), (0x337B, 0x33DD), (0x33E0, 0x33FE), (0xA4FE, 0xA4FF), (0xA6F2, 0xA6F7), (0xA789, 0xA78A), (0xA830, 0xA837),
        (0xA8CE, 0xAB5B), (0xABEB, 0xABEB), (0x10100, 0x10100), (0x10102, 0x1013F), (0x1018D, 0x1018E), (0x101D0, 0x101FC), (0x10320, 0x1104D),
        (0x110BB, 0x11643), (0x116B9, 0x11FD4), (0x11FFF, 0x16E9A), (0x1BC9C, 0x1D1E8), (0x1D2C0, 0x1D2F3), (0x1D360, 0x1D378), (0x1D800, 0x1E5FF),
        (0x1F110, 0x1F12E), (0x1F130, 0x1F169), (0x1F170, 0x1F1AC), (0x1F1E6, 0x1F251),
    };

    private static bool IsLeftToRightSign(int c)
    {
        foreach (var (first, last) in LeftToRightSigns)
        {
            if (c < first) return false;
            if (c <= last) return true;
        }
        return false;
    }

    /// <summary>Bidi_Class from the code point's ranges and its general category: a letter, a digit, a mark and a sign each read as Unicode says.</summary>
    private static Kind KindOf(int c)
    {
        if (c < 0x80) return KindOfAscii(c);
        switch (c)
        {
            case 0x85 or 0x2029:
                return Kind.B;
            case 0xA0 or 0x60C or 0x202F or 0x2044 or 0xFE50 or 0xFE52 or 0xFE55 or 0xFF0C or 0xFF0E or 0xFF0F or 0xFF1A:
                return Kind.CS;
            case 0x207A or 0x207B or 0x208A or 0x208B or 0x2212 or 0xFB29 or 0xFE62 or 0xFE63 or 0xFF0B or 0xFF0D:
                return Kind.ES;
            case 0xB0 or 0xB1 or 0x609 or 0x60A or 0x66A or 0x2213 or 0x212E or 0xFE5F or 0xFE6A or 0xFF03 or 0xFF05:
            case >= 0x2030 and <= 0x2034:
                return Kind.ET;
            case 0xB2 or 0xB3 or 0xB9 or 0x2070:
            case >= 0x2074 and <= 0x2079:
            case >= 0x2080 and <= 0x2089:
            case >= 0x6F0 and <= 0x6F9:
            case >= 0xFF10 and <= 0xFF19:
            case >= 0x2488 and <= 0x249B:
            case >= 0x1D7CE and <= 0x1D7FF:
            case >= 0x1FBF0 and <= 0x1FBF9:
                return Kind.EN;
            case >= 0x600 and <= 0x605:
            case >= 0x660 and <= 0x669:
            case 0x66B or 0x66C or 0x6DD or 0x890 or 0x891 or 0x8E2:
            case >= 0x10D30 and <= 0x10D39:
            case >= 0x10D40 and <= 0x10D49:
            case >= 0x10E60 and <= 0x10E7E:
                return Kind.AN;
            case 0x200E:
                return Kind.L;
            case 0x200F:
                return Kind.R;
            case 0x61C:
                return Kind.AL;
            case 0x2066:
                return Kind.LRI;
            case 0x2067:
                return Kind.RLI;
            case 0x2068:
                return Kind.FSI;
            case 0x2069:
                return Kind.PDI;
        }
        var category = CharUnicodeInfo.GetUnicodeCategory(c);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) return Kind.NSM;
        if (category is UnicodeCategory.Format or UnicodeCategory.Control || (c & 0xFFFE) == 0xFFFE || In(c, 0xFDD0, 0xFDEF) || In(c, 0xE0000, 0xE0FFF)) return Kind.BN;
        if (category is UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator) return Kind.WS;
        return KindOfRightToLeft(c) ?? category switch
        {
            UnicodeCategory.CurrencySymbol => Kind.ET,
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.LetterNumber or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.PrivateUse
                or UnicodeCategory.OtherNotAssigned => Kind.L,
            _ => IsLeftToRightSign(c) ? Kind.L : Kind.ON,
        };
    }

    private static Kind KindOfAscii(int c)
    {
        if (In(c | 0x20, 'a', 'z')) return Kind.L;
        if (In(c, '0', '9')) return Kind.EN;
        return c switch
        {
            '+' or '-' => Kind.ES,
            '#' or '$' or '%' => Kind.ET,
            ',' or '.' or '/' or ':' => Kind.CS,
            ' ' or 0x0C => Kind.WS,
            0x09 or 0x0B or 0x1F => Kind.S,
            0x0A or 0x0D or 0x1C or 0x1D or 0x1E => Kind.B,
            < 0x20 or 0x7F => Kind.BN,
            _ => Kind.ON,
        };
    }

    /// <summary>The blocks whose letters read right to left, an unassigned place in one included; null outside them.</summary>
    private static Kind? KindOfRightToLeft(int c)
    {
        if (c < 0x590) return null;
        if (In(c, 0x600, 0x7BF) || In(c, 0x860, 0x8FF)) return c is 0x606 or 0x607 or 0x60E or 0x60F or 0x6DE or 0x6E9 ? Kind.ON : Kind.AL;
        if (In(c, 0x590, 0x85F)) return In(c, 0x7F6, 0x7F9) ? Kind.ON : Kind.R;
        if (In(c, 0xFB1D, 0xFB4F)) return Kind.R;
        if (In(c, 0xFB50, 0xFDFF) || In(c, 0xFE70, 0xFEFF)) return In(c, 0xFD3E, 0xFD4F) || c == 0xFDCF || In(c, 0xFDFD, 0xFDFF) ? Kind.ON : Kind.AL;
        if (In(c, 0x10D00, 0x10D3F) || In(c, 0x10EC0, 0x10EFF) || In(c, 0x10F30, 0x10F6F) || In(c, 0x1EC70, 0x1ECBF)
            || In(c, 0x1ED00, 0x1ED4F) || In(c, 0x1EE00, 0x1EEFF)) return c is 0x1EEF0 or 0x1EEF1 ? Kind.ON : Kind.AL;
        if (In(c, 0x10800, 0x10FFF) || In(c, 0x1E800, 0x1EFFF)) return c is 0x1091F or 0x10D6E || In(c, 0x10B39, 0x10B3F) ? Kind.ON : Kind.R;
        return null;
    }
}
