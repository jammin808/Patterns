using System.Buffers;
using System.Globalization;
using System.Text;

namespace Patterns.Rendering;

/// <summary>What a character asks of a line: the ones that draw right one after another, the ones with no picture of their own, and the text cleaned of what no font can draw.</summary>
public static class PlainText
{
    /// <summary>The ranges that draw right one glyph after another, left to right: no marks, no joiners, no controls, no right-to-left letters, no surrogates.</summary>
    private static readonly (int First, int Last)[] PlainRanges =
    {
        (0x20, 0x7E), (0xA0, 0xAC), (0xAE, 0x2FF), (0x370, 0x482), (0x48A, 0x58F), (0x10A0, 0x10FF), (0x1E00, 0x200A),
        (0x2010, 0x2027), (0x202F, 0x205F), (0x2070, 0x20CF), (0x2100, 0x2BFF), (0x3000, 0x3029), (0x3030, 0x3098),
        (0x309B, 0x31FF), (0x3400, 0x9FFF), (0xAC00, 0xD7A3), (0xF900, 0xFAFF), (0xFF01, 0xFF9F), (0xFFE0, 0xFFEE),
    };

    /// <summary>Whether a character needs nothing but its own glyph after the one before it.</summary>
    public static bool InPlainSet(int cp)
    {
        foreach (var (first, last) in PlainRanges)
        {
            if (cp < first) return false;
            if (cp <= last) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a character has no picture of its own (a joiner, a direction mark, a variation selector, a control): a font
    /// without it is short of nothing. The Arabic number signs share the joiners' category and do draw, so they are not silent.
    /// </summary>
    public static bool IsSilent(int cp)
    {
        if (cp is 0x34F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or 0x3164 or 0xFFA0
            or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0000 and <= 0xE0FFF)) return true;
        if (cp is (>= 0x600 and <= 0x605) or 0x6DD or 0x70F or 0x890 or 0x891 or 0x8E2 or 0x110BD or 0x110CD) return false;
        return CharUnicodeInfo.GetUnicodeCategory(cp) is UnicodeCategory.Format or UnicodeCategory.Control;
    }

    /// <summary>
    /// The text with half a surrogate pair, and the byte order mark read backwards (U+FFFE), as U+FFFD: a plain draw shows
    /// nothing at all of a text that holds the one, and normalising throws on either. The same string when it holds neither.
    /// </summary>
    public static string Whole(string s) => IsWhole(s) ? s : string.Concat(s.EnumerateRunes()).Replace(BackwardsMark, '\uFFFD');

    /// <summary>
    /// The text as it is laid out: whole, an accent typed as a mark of its own joined to the letter it sits on, and a control or
    /// a line break a space.
    /// </summary>
    public static string Clean(string s)
    {
        s = Composed(Whole(s));
        var i = 0;
        while (i < s.Length && !IsBreak(s[i])) i++;
        if (i == s.Length) return s;
        return string.Create(s.Length, s, static (to, from) =>
        {
            for (var k = 0; k < to.Length; k++) to[k] = IsBreak(from[k]) ? ' ' : from[k];
        });
    }

    /// <summary>
    /// The text composed (NFC), but for the compatibility ideographs, which stay as typed: composing would write a name with
    /// another form of its character. None of them composes with what stands beside it, so each stretch between is composed alone.
    /// </summary>
    private static string Composed(string s)
    {
        if (s.IsNormalized()) return s;
        var composed = new StringBuilder(s.Length);
        var from = 0;
        for (var i = 0; i < s.Length;)
        {
            var units = char.IsHighSurrogate(s[i]) ? 2 : 1;
            if (IsCompatibilityIdeograph(char.ConvertToUtf32(s, i)))
            {
                composed.Append(s[from..i].Normalize()).Append(s, i, units);
                from = i + units;
            }
            i += units;
        }
        return composed.Append(s[from..].Normalize()).ToString();
    }

    /// <summary>A Han character's other form, kept apart from the unified one that Unicode calls its equal.</summary>
    public static bool IsCompatibilityIdeograph(int cp) => cp is (>= 0xF900 and <= 0xFAFF) or (>= 0x2F800 and <= 0x2FA1F);

    /// <summary>The text without its silent characters; the same string when it has none.</summary>
    public static string WithoutSilent(string s)
    {
        StringBuilder? kept = null;
        var at = 0;
        foreach (var rune in s.EnumerateRunes())
        {
            var silent = IsSilent(rune.Value);
            if (silent && kept is null) kept = new StringBuilder(s.Length).Append(s, 0, at);
            if (!silent) kept?.Append(rune.ToString());
            at += rune.Utf16SequenceLength;
        }
        return kept?.ToString() ?? s;
    }

    /// <summary>
    /// The text in at most this many UTF-16 units, the last of them an ellipsis when it is cut. The cut falls between two
    /// characters as they are read: an accent or a vowel sign goes with its letter, and no pair is halved.
    /// </summary>
    public static string Cut(string s, int most)
    {
        if (s.Length <= most) return s;
        var end = 0;
        while (end + StringInfo.GetNextTextElementLength(s, end) is var next && next < most) end = next;
        return s[..end] + "…";
    }

    /// <summary>
    /// Somebody's words inside a line of the app's own: held apart from it when they read right to left, so that the figures and
    /// the words beside a name stand where the app put them and the name still reads its own way. The same string for any other.
    /// </summary>
    public static string Apart(string words)
    {
        var own = words.AsSpan().IndexOfAnyInRange('\u2066', '\u2069') < 0 ? words : string.Concat(words.Where(c => c is < '\u2066' or > '\u2069'));   // a code of theirs would end ours, or never end
        return Bidi.HasRightToLeft(own) ? $"\u2068{own}\u2069" : own;
    }

    /// <summary>A line cut from a longer text, marked to read as the whole does when its own first letter would turn it round.</summary>
    public static string ReadingAs(string line, int direction)
        => Bidi.DirectionOf(line) == direction ? line : (direction == 1 ? "\u200F" : "\u200E") + line;

    private static bool IsBreak(char c) => char.IsControl(c) || c is '\u2028' or '\u2029';

    private const char BackwardsMark = '\uFFFE';

    private static bool IsWhole(ReadOnlySpan<char> s)
    {
        if (s.Contains(BackwardsMark)) return false;
        while (!s.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(s, out _, out var units) != OperationStatus.Done) return false;
            s = s[units..];
        }
        return true;
    }
}
