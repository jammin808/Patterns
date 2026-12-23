using System.Globalization;
using System.Text;

namespace Patterns.Core.LowerThirds;

/// <summary>What a list read in says of the people already here whose names had lost letters: who came back spelt whole, and who found nobody.</summary>
public sealed record NameMends(IReadOnlyList<(LowerThirdEntry Was, LowerThirdEntry Now)> Mended, IReadOnlyList<LowerThirdEntry> Unplaced);

/// <summary>
/// Whether a name with marks where letters were ("Dvo?ák") can be the same name spelt whole ("Dvořák"). The wrong
/// person on air is far worse than a cue to pick again, so every doubt is a no: the letters that are left must be the
/// same in the same order, a mark stands only for what a code page can lose, a word nothing is left of proves nothing,
/// and a name that could be two people's is nobody's.
/// </summary>
public static class NameFit
{
    /// <summary>A text of more letters and accents is a paragraph, not a name, and is matched to nobody.</summary>
    public const int LongestName = 120;

    private const char Replacement = '\uFFFD';

    /// <summary>The text has a mark that may stand where a letter was: a question mark or the replacement character.</summary>
    public static bool HoldsMarks(string text) => text.AsSpan().IndexOfAny('?', Replacement) >= 0;

    /// <summary>
    /// The people of <paramref name="was"/> who are in <paramref name="now"/> under a name spelt whole. Whoever has their name in
    /// both lists is matched already. Of the rest a pair stands when each fits the other and nobody else in either list: a
    /// name that could also be somebody's who is matched already is in doubt. Each name is taken apart once, and a search
    /// ends at the second fit, so a sheet of a thousand names is read at once.
    /// </summary>
    public static NameMends Between(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyCollection<LowerThirdEntry> now)
    {
        var coming = now.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var torn = was.Where(e => HoldsMarks(e.Name) && !coming.Contains(e.Name.Trim())).Select(e => new Parts(e)).ToList();
        var mended = new List<(LowerThirdEntry, LowerThirdEntry)>();
        var unplaced = new List<LowerThirdEntry>();
        if (torn.Count == 0) return new NameMends(mended, unplaced);

        var here = was.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var everybody = now.Concat(was.Where(e => !HoldsMarks(e.Name))).Select(e => new Parts(e)).ToList();
        foreach (var old in torn)
        {
            var whole = Two(old, everybody);
            if (whole.Count == 1 && !here.Contains(whole[0].Entry.Name.Trim()) && Fits(old, whole[0], counted: true)
                && !torn.Exists(other => other != old && Fits(other, whole[0], counted: false)))
            {
                mended.Add((old.Entry, whole[0].Entry));
            }
            else if (whole.Count > 0 || NameChecks.LostLetters(old.Entry.Name, name: true))
            {
                unplaced.Add(old.Entry);
            }
        }
        return new NameMends(mended, unplaced);
    }

    /// <summary>The one of <paramref name="people"/> whom a name with marks surely is; null when it could be nobody, or two.</summary>
    public static LowerThirdEntry? OneOf(LowerThirdEntry was, IEnumerable<LowerThirdEntry> people)
    {
        var old = new Parts(was);
        var whole = Two(old, people.Select(p => new Parts(p)));
        return whole.Count == 1 && Fits(old, whole[0], counted: true) ? whole[0].Entry : null;
    }

    /// <summary>
    /// <paramref name="now"/> can be <paramref name="was"/> with the letters back. When a letter is left in a word that lost some,
    /// the name speaks for itself; else ("????? ????", "Dr. ????", "Al-????") the role or the company must be the same in both,
    /// and neither may say otherwise.
    /// </summary>
    public static bool Fits(LowerThirdEntry was, LowerThirdEntry now) => Fits(new Parts(was), new Parts(now), counted: true);

    /// <summary>The first two names among <paramref name="people"/> that could be this one: a second is enough to be in doubt.</summary>
    private static List<Parts> Two(Parts old, IEnumerable<Parts> people)
        => people.Where(p => Fits(old, p, counted: false)).DistinctBy(p => p.Entry.Name.Trim(), StringComparer.OrdinalIgnoreCase).Take(2).ToList();

    /// <summary>
    /// Read twice, by two measures. <paramref name="counted"/> is the fit itself. Without it the question is only whether this
    /// could be the person after all: the marks may be of any number and stand for whatever a code page loses, and a role
    /// or a company that says nothing is no evidence against. Such a fit is a doubt about somebody else's, never enough by itself.
    /// </summary>
    private static bool Fits(Parts was, Parts now, bool counted)
        => was.Runes.Length is > 0 and <= LongestName && now.Runes.Length is > 0 and <= LongestName
           && (was.SpeaksForItself || Agree(was.Entry, now.Entry, counted))
           && new Reading(was, now, counted).Matches();

    /// <summary>A person's name taken apart, once for all it is read against.</summary>
    private sealed class Parts
    {
        public Parts(LowerThirdEntry entry)
        {
            Entry = entry;
            Runes = Apart(entry.Name.Trim());
            FirstMark = Array.FindIndex(Runes, IsMark);
            SpeaksForItself = LetterBesideAMark(Runes);
        }

        public LowerThirdEntry Entry { get; }

        public Rune[] Runes { get; }

        /// <summary>Where the first run of marks begins; -1 when there is none.</summary>
        public int FirstMark { get; }

        public bool SpeaksForItself { get; }

        /// <summary>
        /// The text taken apart: an accent stands behind its letter and a Hangul syllable whole, because a code page that has it
        /// loses no part of it. Half of a surrogate pair, and a number that is no character, is a replacement mark.
        /// </summary>
        private static Rune[] Apart(string text)
        {
            var clean = new StringBuilder(text.Length);
            foreach (var rune in text.EnumerateRunes()) clean.Append((IsNoCharacter(rune) ? Rune.ReplacementChar : rune).ToString());
            var apart = clean.ToString().Normalize(NormalizationForm.FormD);
            return (apart.AsSpan().IndexOfAnyInRange(FirstJamo, LastJamo) < 0 ? apart : Syllables(apart)).EnumerateRunes().ToArray();
        }

        private const char FirstJamo = '\u1100', LastJamo = '\u11FF';

        /// <summary>The parts of Hangul syllables put together again; every other letter stays apart.</summary>
        private static string Syllables(string apart)
        {
            var text = new StringBuilder(apart.Length);
            for (var i = 0; i < apart.Length;)
            {
                var end = i;
                while (end < apart.Length && apart[end] is >= FirstJamo and <= LastJamo) end++;
                if (end == i) text.Append(apart[i++]);
                else text.Append(apart[i..end].Normalize());
                i = Math.Max(i, end);
            }
            return text.ToString();
        }

        /// <summary>The code points Unicode keeps out of every text. Normalizing one of them throws.</summary>
        private static bool IsNoCharacter(Rune r) => (r.Value & 0xFFFE) == 0xFFFE || r.Value is >= 0xFDD0 and <= 0xFDEF;

        /// <summary>A letter is left in a word that lost some. A word is letters, accents and marks: the "Dr." of "Dr.????" and the "Al" of "Al-????" are words of their own, and anybody's.</summary>
        private static bool LetterBesideAMark(Rune[] left)
        {
            bool letter = false, mark = false;
            foreach (var r in left)
            {
                if (Rune.IsLetter(r)) letter = true;
                else if (IsMark(r)) mark = true;
                else if (!IsAccent(r)) (letter, mark) = (false, false);
                if (letter && mark) return true;
            }
            return false;
        }
    }

    private static bool IsMark(Rune r) => r.Value is '?' or Replacement;

    private static bool IsAccent(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Neither the role nor the company says otherwise, and when the fit is <paramref name="counted"/> one of them says so.</summary>
    private static bool Agree(LowerThirdEntry was, LowerThirdEntry now, bool counted)
    {
        var (role, company) = (Same(was.Role, now.Role), Same(was.Company, now.Company));
        return (role ?? true) && (company ?? true) && (!counted || (role ?? company) is not null);
    }

    /// <summary>Whether two words are the same; null when one is empty or lost letters itself, and says nothing.</summary>
    private static bool? Same(string was, string now)
        => was.Trim().Length == 0 || now.Trim().Length == 0 || HoldsMarks(was) || HoldsMarks(now)
            ? null
            : string.Equals(was.Trim(), now.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>One name with marks read against one spelt whole, both taken apart. It lives on the stack: a sheet read in is a great many of them.</summary>
    private ref struct Reading(Parts was, Parts now, bool counted)
    {
        private readonly Rune[] _left = was.Runes, _whole = now.Runes;

        /// <summary>The runs of marks already read and found to lead nowhere, so a name of many marks is read once. The first run is reached once and needs no note.</summary>
        private bool[,]? _dead;

        public bool Matches() => From(0, 0);

        private bool From(int i, int j)
        {
            while (i < _left.Length && !IsMark(_left[i]))
            {
                if (j == _whole.Length || (_left[i] != _whole[j] && Rune.ToUpperInvariant(_left[i]) != Rune.ToUpperInvariant(_whole[j]))) return false;
                i++;
                j++;
            }
            if (i == _left.Length) return j == _whole.Length;
            if (_dead is not null && _dead[i, j]) return false;
            var end = i;
            while (end < _left.Length && IsMark(_left[end])) end++;
            if (AfterTheMarks(i, end, j)) return true;
            if (i == was.FirstMark) return false;
            _dead ??= new bool[_left.Length, _whole.Length + 1];
            _dead[i, j] = true;
            return false;
        }

        /// <summary>The marks stand for one or more letters from <paramref name="j"/> on, each of them one a code page can lose; an accent goes with its letter, or alone when the letter is left.</summary>
        private bool AfterTheMarks(int start, int end, int j)
        {
            var letters = false;
            for (var k = j; k < _whole.Length && CanBeLost(k); k++)
            {
                letters |= !counted || !IsJoiner(_whole[k]);
                var next = k + 1;
                if (letters && !(next < _whole.Length && IsAccent(_whole[next])) && (!counted || Leaves(start, end, j, next)) && From(end, next)) return true;
            }
            return false;
        }

        /// <summary>
        /// A letter outside ASCII, a plain one that carries an accent, an accent, a curly apostrophe, or what joins two letters;
        /// never a plain letter, a digit or a space. To be in doubt, whatever else a code page loses too: a wide space, a middle dot,
        /// a hyphen or a direction mark outside ASCII, or a mark where the sheet is torn another way.
        /// </summary>
        private bool CanBeLost(int k)
        {
            var r = _whole[k];
            if (r.IsAscii) return (Rune.IsLetter(r) && k + 1 < _whole.Length && IsAccent(_whole[k + 1])) || (!counted && IsMark(r));
            return !counted || Rune.IsLetter(r) || IsAccent(r) || IsJoiner(r) || r.Value is '\u2018' or '\u2019';
        }

        /// <summary>
        /// That many marks are what those letters leave: one for each letter, for each half of a surrogate pair, for each letter
        /// and accent apart, or for each byte of UTF-8. The replacement character comes once for each bad byte or once for all.
        /// </summary>
        private bool Leaves(int start, int end, int from, int to)
        {
            var marks = end - start;
            var apart = string.Concat(_whole[from..to]).Normalize(NormalizationForm.FormD);
            var most = Encoding.UTF8.GetByteCount(apart);
            if (Array.Exists(_left[start..end], r => r.Value == Replacement)) return marks <= most;
            var composed = apart.Normalize();
            return marks == composed.EnumerateRunes().Count() || marks == composed.Length || marks == apart.Length
                || marks == Encoding.UTF8.GetByteCount(composed) || marks == most;
        }

        /// <summary>The zero-width joiner and non-joiner, which Persian and Indic names are spelt with.</summary>
        private static bool IsJoiner(Rune r) => r.Value is 0x200C or 0x200D;
    }
}
