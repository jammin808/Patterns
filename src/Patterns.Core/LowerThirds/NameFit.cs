using System.Globalization;
using System.Text;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// What a list read in says of the people already here whose names had lost letters. <paramref name="Mended"/> came back
/// spelt whole. <paramref name="Unplaced"/> could be somebody in the list and are surely nobody. <paramref name="Gone"/> hold a
/// question mark that may be their own, and nobody in the list could be them. <paramref name="Steps"/> is what the search cost.
/// </summary>
public sealed record NameMends(
    IReadOnlyList<(LowerThirdEntry Was, LowerThirdEntry Now)> Mended, IReadOnlyList<LowerThirdEntry> Unplaced, IReadOnlyList<LowerThirdEntry> Gone, long Steps);

/// <summary>
/// Whether a name with marks where letters were ("Dvo?ák") can be the same name spelt whole ("Dvořák"). The wrong
/// person on air is far worse than a cue to pick again, so every doubt is a no: the letters that are left must be the
/// same in the same order, a mark stands only for what a code page can lose, a word nothing is left of proves nothing,
/// a role or a company that says otherwise is another person's, and a name that could be two people's is nobody's.
/// Each name is therefore read by two measures: <see cref="Fits(LowerThirdEntry, LowerThirdEntry)"/> asks whether this is
/// surely the person, and <see cref="Could"/>, much wider, whether it may be: that alone puts everybody else in doubt.
/// </summary>
public static class NameFit
{
    /// <summary>A text of more letters and accents is a paragraph, not a name, and is surely nobody; what is read of it so far may still cast a doubt.</summary>
    public const int LongestName = 120;

    /// <summary>
    /// What one import may cost: every letter compared is a step. A thousand real names against a thousand take less than a
    /// tenth of it. Only a damaged file comes here, and whoever is not read by then is in doubt.
    /// </summary>
    public const long MostSteps = 50_000_000;

    private const char Replacement = '\uFFFD';

    /// <summary>The text has a mark that may stand where a letter was: a question mark or the replacement character.</summary>
    public static bool HoldsMarks(string text) => text.AsSpan().IndexOfAny('?', Replacement) >= 0;

    /// <summary>
    /// The people of <paramref name="was"/> who are in <paramref name="now"/> under a name spelt whole. A pair stands when each fits
    /// the other and could be nobody else in either list: a name that could also be somebody's who is matched already is in
    /// doubt. A name on two rows of the sheet is one person, and no row of theirs may say otherwise. Whoever has their name in
    /// both lists is matched already; but a name whose letters are surely lost is only what is left of one, and with another
    /// role or company beside it on any row, it is in doubt too. Each name is taken apart once, and a search ends at the second
    /// who could be meant, so a sheet of a thousand names is read at once.
    /// </summary>
    public static NameMends Between(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyCollection<LowerThirdEntry> now)
    {
        var rows = now.ToLookup(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var mended = new List<(LowerThirdEntry, LowerThirdEntry)>();
        var (unplaced, gone, torn) = (new List<LowerThirdEntry>(), new List<LowerThirdEntry>(), new List<Parts>());
        var steps = new Steps();
        foreach (var e in was.Where(e => HoldsMarks(e.Name)))
        {
            if (!rows.Contains(e.Name.Trim())) torn.Add(new Parts(e));
            else if (NameChecks.LostLetters(e.Name, name: true) && (rows[e.Name.Trim()].Any(row => SaysOtherwise(e, row, steps)) || steps.Spent)) unplaced.Add(e);
        }
        if (torn.Count == 0) return new NameMends(mended, unplaced, gone, steps.Taken);

        var here = was.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var everybody = now.Concat(was.Where(e => !HoldsMarks(e.Name))).Select(e => new Parts(e)).ToList();
        foreach (var old in torn)
        {
            var whole = Two(old, everybody, steps);
            if (whole.Count == 1 && !here.Contains(whole[0].Entry.Name.Trim()) && Fits(old, whole[0], rows[whole[0].Entry.Name.Trim()].ToList(), steps)
                && !torn.Exists(other => other != old && Could(other, whole[0], steps)))
            {
                mended.Add((old.Entry, whole[0].Entry));
            }
            else
            {
                (whole.Count > 0 || NameChecks.LostLetters(old.Entry.Name, name: true) ? unplaced : gone).Add(old.Entry);
            }
        }
        return new NameMends(mended, unplaced, gone, steps.Taken);
    }

    /// <summary>The one of <paramref name="people"/> whom a name with marks surely is; null when it could be nobody, or two.</summary>
    public static LowerThirdEntry? OneOf(LowerThirdEntry was, IEnumerable<LowerThirdEntry> people)
    {
        var (old, steps) = (new Parts(was), new Steps());
        var whole = Two(old, people.Select(p => new Parts(p)), steps);
        return whole.Count == 1 && Fits(old, whole[0], [whole[0].Entry], steps) ? whole[0].Entry : null;
    }

    /// <summary>
    /// <paramref name="now"/> can be <paramref name="was"/> with the letters back. When a letter is left in a word that lost some,
    /// the name speaks for itself; else ("????? ????", "Dr. ????", "Al-????") the role or the company must be the same in both.
    /// For either, neither may say otherwise, though the other agrees: at one event half the people share a company, or are
    /// all "Speaker", so one that agrees does not outweigh one that differs. Somebody promoted in the same sheet that spells
    /// them whole is picked again; the other way round a colleague of nearly their name would be on air.
    /// </summary>
    public static bool Fits(LowerThirdEntry was, LowerThirdEntry now) => Fits(new Parts(was), new Parts(now), [now], new Steps());

    /// <summary>
    /// Everybody in a list who may be somebody whose name lost letters, whatever their role and company say: whom a mark goes to that one of them has to have.
    /// All the names of one list share one bound, and past it everybody may be.
    /// </summary>
    internal sealed class Doubts(IEnumerable<LowerThirdEntry> people)
    {
        private readonly Steps _steps = new();
        private List<Parts>? _people;

        public IEnumerable<LowerThirdEntry> Of(LowerThirdEntry was)
        {
            var torn = new Parts(was);
            return (_people ??= people.Select(p => new Parts(p)).ToList()).FindAll(p => Could(torn, p, _steps)).Select(p => p.Entry);
        }
    }

    /// <summary>The fit of a name that stands on <paramref name="rows"/> of the sheet: no row may say otherwise, and any may be the one that agrees.</summary>
    private static bool Fits(Parts was, Parts now, IReadOnlyCollection<LowerThirdEntry> rows, Steps steps)
        => new Reading(was, now, steps).Matches() && !rows.Any(row => SaysOtherwise(was.Entry, row, steps))
           && (was.SpeaksForItself || rows.Any(row => Same(was.Entry.Role, row.Role, steps) is true || Same(was.Entry.Company, row.Company, steps) is true))
           && !steps.Spent;

    /// <summary>
    /// This may be the person after all, whatever the role and the company say: people are promoted. Both names are read plain
    /// (<see cref="Plain"/>), so no accent, space, hyphen or apostrophe that either has alone makes them two. The marks may be of
    /// any number and stand for whatever a code page loses. The sheet may have a name that speaks for itself typed without
    /// accents now ("Muller", "Mueller"), or with a title or another word before or behind it; of one that is lost whole, every
    /// short word and every word of a longer name would do. Where one has a space more than the other they are read once more
    /// without any, and then as many letters must be there as marks. A search that ran out of steps is in doubt.
    /// </summary>
    private static bool Could(Parts was, Parts now, Steps steps)
        => steps.Spent || new Doubt(was.Plain, now.Plain, was.SpeaksForItself, steps).Matches()
           || (was.Plain.Spaces != now.Plain.Spaces && new Doubt(was.Joined, now.Joined, was.SpeaksForItself, steps).Matches()) || steps.Spent;

    /// <summary>The first two names among <paramref name="people"/> that could be this one: a second is enough to be in doubt.</summary>
    private static List<Parts> Two(Parts old, IEnumerable<Parts> people, Steps steps)
        => people.Where(p => Could(old, p, steps)).DistinctBy(p => p.Entry.Name.Trim(), StringComparer.OrdinalIgnoreCase).Take(2).ToList();

    /// <summary>What a search has cost so far.</summary>
    private sealed class Steps
    {
        public long Taken { get; private set; }

        public bool Spent => Taken >= MostSteps;

        public void Take(int steps) => Taken += steps;
    }

    /// <summary>A person's name taken apart, once for all it is read against.</summary>
    private sealed class Parts
    {
        private Plain? _plain, _joined;

        public Parts(LowerThirdEntry entry) : this(entry, entry.Name)
        {
        }

        public Parts(LowerThirdEntry entry, string text)
        {
            Entry = entry;
            Runes = Apart(text.Trim());
            SpeaksForItself = LetterBesideAMark(Runes);
        }

        public LowerThirdEntry Entry { get; }

        public Rune[] Runes { get; }

        public Plain Plain => _plain ??= new Plain(Runes, joined: false);

        public Plain Joined => _joined ??= new Plain(Runes, joined: true);

        public bool SpeaksForItself { get; }

        public bool IsName => Runes.Length is > 0 and <= LongestName;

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

    /// <summary>
    /// A name as the doubt reads it: what a code page's nearest letter, a person typing and a sheet's own habits change is not in it.
    /// Capitals without their accents; a letter whose stroke or ligature is no accent as the plain one Windows writes for it; every
    /// run of spaces, hyphens and other signs one space; no apostrophe and no code without a picture. A longer text is read as far as the longest name.
    /// </summary>
    private sealed class Plain
    {
        private readonly List<Rune> _letters = [];
        private readonly List<bool> _lost = [];
        private readonly List<int> _dropped = [];

        public Plain(Rune[] text, bool joined)
        {
            var (dropped, space, lostSpace) = (0, false, false);
            foreach (var r in text)
            {
                if (IsAccent(r) || IsDropped(r))
                {
                    dropped++;
                    if (_lost.Count > 0 && !space && IsAccent(r)) _lost[^1] = true;
                    continue;
                }
                if (!IsMark(r) && !Rune.IsLetterOrDigit(r))
                {
                    dropped += joined ? 1 : 0;
                    space = !joined && _letters.Count > 0;
                    lostSpace |= !r.IsAscii;
                    continue;
                }
                if (_letters.Count >= LongestName)
                {
                    IsCut = true;
                    break;
                }
                if (space)
                {
                    Add(new Rune(' '), lostSpace, dropped);
                    Spaces++;
                }
                else if (IsMark(r) && _letters.Count > 0 && Rune.IsLetter(_letters[^1]))
                {
                    _lost[^1] = true;                                                       // torn another way: the accent went and left its letter
                }
                Add(IsMark(r) ? new Rune('?') : Unstroked(r), !r.IsAscii || IsMark(r), dropped);
                (space, lostSpace) = (false, false);
            }
            _dropped.Add(dropped);
            FirstMark = _letters.FindIndex(IsMark);
            IsJoined = joined;
        }

        public int Length => _letters.Count;

        public Rune this[int at] => _letters[at];

        /// <summary>Where the first run of marks begins; -1 when there is none.</summary>
        public int FirstMark { get; }

        public bool IsJoined { get; }

        /// <summary>How many spaces stand between its words.</summary>
        public int Spaces { get; }

        /// <summary>The text goes on: what is read of it can only say that nobody is somebody else yet.</summary>
        public bool IsCut { get; }

        /// <summary>A code page can lose what stands here.</summary>
        public bool CanBeLost(int at) => _lost[at];

        /// <summary>How much of the text is not read, from the letter before <paramref name="from"/> to <paramref name="to"/>: an accent, a sign or a space may have left a mark of its own.</summary>
        public int Dropped(int from, int to) => _dropped[to] - (from > 0 ? _dropped[from - 1] : 0);

        /// <summary>One letter more than another desk writes for the same: the second of "ae", "oe", "ue", "aa" and "ss".</summary>
        public bool IsExtra(int at)
        {
            if (at == 0 || at >= Length) return false;
            var (before, here) = (_letters[at - 1].Value, _letters[at].Value);
            return here == 'E' ? before is 'A' or 'O' or 'U' : here is 'A' or 'S' && before == here;
        }

        private void Add(Rune letter, bool lost, int dropped)
        {
            _letters.Add(letter);
            _lost.Add(lost);
            _dropped.Add(dropped);
        }

        private static bool IsDropped(Rune r) => r.Value is '\'' or '`' or '"' or '\u00B4' or '\u05F3' or '\u05F4' or 0x02BB or 0x02BC or 0x02BE or 0x02BF or (>= 0x2018 and <= 0x201F)
            || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format;

        private static Rune Unstroked(Rune r) => Rune.ToUpperInvariant(r).Value switch
        {
            'Ł' => new Rune('L'), 'Đ' or 'Ð' => new Rune('D'), 'Ø' or 'Œ' or 'Ɵ' => new Rune('O'), 'ı' or 'Ɨ' => new Rune('I'), 'Ħ' => new Rune('H'), 'Ŧ' => new Rune('T'),
            'Æ' => new Rune('A'), 'ß' or 'ẞ' => new Rune('S'), var other => new Rune(other),
        };
    }

    private static bool IsMark(Rune r) => r.Value is '?' or Replacement;

    private static bool IsAccent(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>The role or the company is given in both, and is not the same.</summary>
    private static bool SaysOtherwise(LowerThirdEntry was, LowerThirdEntry now, Steps steps)
        => Same(was.Role, now.Role, steps) is false || Same(was.Company, now.Company, steps) is false;

    /// <summary>
    /// Whether two words are the same, though one may have lost an accent to the nearest letter; null when one is empty, or lost
    /// letters itself and could be the other. One whose letters that are left are not the other's says so: "Pr?sident" is no "Director".
    /// </summary>
    private static bool? Same(string was, string now, Steps steps)
    {
        if (string.IsNullOrWhiteSpace(was) || string.IsNullOrWhiteSpace(now)) return null;
        var (tornWas, tornNow) = (HoldsMarks(was), HoldsMarks(now));
        if (tornWas && tornNow) return null;
        if (!tornWas && !tornNow && string.Equals(was.Trim(), now.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        var nobody = new LowerThirdEntry();
        var (left, whole) = tornNow ? (new Parts(nobody, now), new Parts(nobody, was)) : (new Parts(nobody, was), new Parts(nobody, now));
        if (tornWas || tornNow) return Could(left, whole, steps) ? null : false;
        if (!new Doubt(left.Plain, whole.Plain, wide: false, steps).Matches()) return false;
        return left.Plain.IsCut || whole.Plain.IsCut ? null : true;
    }

    /// <summary>One name with marks read against one spelt whole, to be sure: from its first letter to its last. It lives on the stack: a sheet read in is a great many of them.</summary>
    private ref struct Reading(Parts was, Parts now, Steps steps)
    {
        private readonly Rune[] _left = was.Runes, _whole = now.Runes;

        /// <summary>The runs of marks already read and found to lead nowhere, so a name of many marks is read once.</summary>
        private bool[,]? _dead;

        public bool Matches() => was.IsName && now.IsName && From(0, 0);

        private bool From(int i, int j)
        {
            for (; i < _left.Length && !IsMark(_left[i]); i++, j++)
            {
                steps.Take(1);
                if (j == _whole.Length || (_left[i] != _whole[j] && Rune.ToUpperInvariant(_left[i]) != Rune.ToUpperInvariant(_whole[j]))) return false;
            }
            if (i == _left.Length) return j == _whole.Length;
            if (_dead is not null && _dead[i, j]) return false;
            var end = i;
            while (end < _left.Length && IsMark(_left[end])) end++;
            if (AfterTheMarks(i, end, j)) return true;
            _dead ??= new bool[_left.Length, _whole.Length + 1];
            _dead[i, j] = true;
            return false;
        }

        /// <summary>The marks stand for one or more letters from <paramref name="j"/> on, each of them one a code page can lose; an accent goes with its letter, or alone when the letter is left.</summary>
        private bool AfterTheMarks(int start, int end, int j)
        {
            var letters = false;
            for (var k = j; k < _whole.Length && CanBeLost(k) && !steps.Spent; k++)
            {
                steps.Take(1);
                letters |= !IsJoiner(_whole[k]);
                var next = k + 1;
                if (letters && !(next < _whole.Length && IsAccent(_whole[next])) && Leaves(start, end, j, next) && From(end, next)) return true;
            }
            return false;
        }

        /// <summary>A letter outside ASCII, a plain one that carries an accent, an accent, a curly apostrophe, or what joins two letters; never a plain letter, a digit or a space.</summary>
        private bool CanBeLost(int k)
        {
            var r = _whole[k];
            return r.IsAscii ? Rune.IsLetter(r) && k + 1 < _whole.Length && IsAccent(_whole[k + 1])
                : Rune.IsLetter(r) || IsAccent(r) || IsJoiner(r) || r.Value is '\u2018' or '\u2019';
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

    /// <summary>The same two names read plain, to be in doubt. <paramref name="wide"/>: enough is left of the name to know it among words and letters that were never lost.</summary>
    private ref struct Doubt(Plain left, Plain whole, bool wide, Steps steps)
    {
        /// <summary>As in <see cref="Reading"/>; the first run is reached once from each beginning and needs no note.</summary>
        private bool[,]? _dead;

        /// <summary>A name is read from its first letter to its last; a wide one also where either has words the other has not, before or behind.</summary>
        public bool Matches()
        {
            if (From(0, 0)) return true;
            if (!wide || whole.IsJoined) return false;
            for (var j = 1; j < whole.Length; j++) if (IsSpace(whole[j - 1]) && From(0, j)) return true;
            for (var i = 1; i <= left.FirstMark; i++) if (IsSpace(left[i - 1]) && From(i, 0)) return true;
            return false;
        }

        private static bool IsSpace(Rune r) => r.Value == ' ';

        /// <summary>The name ends here, or a word of it does. One that is cut has said nothing yet that tells the two apart.</summary>
        private bool Ends(Plain text, int at) => at == text.Length || (wide && IsSpace(text[at]));

        private bool From(int i, int j)
        {
            while (i < left.Length && !IsMark(left[i]))
            {
                steps.Take(1);
                if (j < whole.Length && left[i] == whole[j])
                {
                    i++;
                    j++;
                }
                else if (whole.IsExtra(j)) j++;
                else if (left.IsExtra(i)) i++;
                else return (j == whole.Length && whole.IsCut) || (wide && left.FirstMark >= 0 && i > left.FirstMark && Ends(whole, j) && Ends(left, i));
            }
            if (i == left.Length) return left.IsCut || Ends(whole, j) || (whole.IsExtra(j) && Ends(whole, j + 1));
            if (_dead is not null && _dead[i, j]) return false;
            var end = i;
            while (end < left.Length && IsMark(left[end])) end++;
            if (AfterTheMarks(end - i, end, j)) return true;
            if (i == left.FirstMark) return false;
            _dead ??= new bool[left.Length, whole.Length + 1];
            _dead[i, j] = true;
            return false;
        }

        /// <summary>
        /// The marks stand for what a code page loses from <paramref name="j"/> on, or for what the plain reading left out there. In a
        /// name that speaks for itself they may stand for letters typed plain, one at most for each mark: "Muller", and "Mueller" by its extra letter.
        /// </summary>
        private bool AfterTheMarks(int marks, int end, int j)
        {
            if (whole.IsJoined) return AsMany(marks, end, j);
            for (var k = j; k < whole.Length && whole.CanBeLost(k) && !steps.Spent; k++)
            {
                steps.Take(1);
                if (From(end, k + 1)) return true;
            }
            if (!steps.Spent && whole.Dropped(j, j) > 0 && From(end, j)) return true;
            if (!wide) return false;
            for (var k = j; k < whole.Length && k - j < marks && whole[k].IsAscii && Rune.IsLetter(whole[k]) && !steps.Spent; k++)
            {
                if (From(end, k + 1)) return true;
            }
            return false;
        }

        /// <summary>Without its spaces a name is told from others by its length alone: one mark for each letter, and one at most for each sign, space or accent among them.</summary>
        private bool AsMany(int marks, int end, int j)
        {
            for (var k = j; k - j <= marks && !steps.Spent; k++)
            {
                steps.Take(1);
                if (marks <= k - j + whole.Dropped(j, k) && From(end, k)) return true;
                if (k == whole.Length) return whole.IsCut;
                if (!wide && !whole.CanBeLost(k)) return false;
            }
            return false;
        }
    }
}
