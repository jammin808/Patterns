using System.Globalization;
using System.Text;
using Patterns.Core.Model;

namespace Patterns.Core.LowerThirds;

/// <summary>One text as an element would draw it: the words, the family by name ("" the built-in), its size and the width of its box in design pixels.</summary>
public readonly record struct TextAsk(string Text, string Family, bool Bold, double SizePx, double WidthPx, bool Shrink, LowerThirdAlign Align);

/// <summary>What the drawing side makes of it: the letters no font here draws, whether it could not be laid out, whether the family is on this machine, and how far it runs out of its box.</summary>
public sealed record TextVerdict(string Missing, bool Failed, bool FamilyFound, double OverPx);

/// <summary>
/// What the core asks of a drawing side for text and cannot do alone. The render module registers its
/// probe when it is built; null is a build that cannot tell, and nothing is said of a name then.
/// </summary>
public static class TextProbe
{
    public static Func<TextAsk, TextVerdict>? Ask { get; set; }
}

/// <summary>What is wrong with a name, the one to mend first at the top; a name is counted under its first.</summary>
public enum NameTrouble
{
    /// <summary>The letters were gone before the words reached this desk.</summary>
    LostLetters,
    /// <summary>No font on this machine has them.</summary>
    NoGlyph,
    /// <summary>The words could not be laid out and are drawn letter after letter.</summary>
    NotLaidOut,
    /// <summary>The words run out of their box at the size they are drawn.</summary>
    RunsOut,
    /// <summary>A design's font is not on this machine; it is the design's, and names no person.</summary>
    NoFont,
}

/// <summary>How the last report stands to the show.</summary>
public enum NameStanding
{
    /// <summary>The report is the show's as it stands, or this build has none to give.</summary>
    Level,
    /// <summary>The show has moved since: a read is waiting or running, and the report is of the show before the edit.</summary>
    Reading,
    /// <summary>The last read did not finish and there is no report.</summary>
    Failed,
}

/// <summary>One thing found, in the desk's words. The person's id is "" for a name that is only in a design, for the brand kit's company and for a design's font; the design's is "" when the words are wrong in any design.</summary>
public sealed record NameFinding(NameTrouble Trouble, string PersonId, string Person, string DesignId, string Design, string ElementId, string Words);

/// <summary>
/// What one read of the show's names found. Every reader takes these words and counts; none measures
/// for itself. Immutable, so any thread may hold one.
/// </summary>
public sealed class NameReport
{
    /// <summary>How many findings are kept with their words; the rest are counted.</summary>
    public const int FindingsKept = 200;

    /// <summary>How many the Super Check's note names before it counts the rest.</summary>
    public const int Named = 4;

    private readonly IReadOnlyDictionary<(string Design, string Person), List<string>> _places;

    internal NameReport(int names, IReadOnlyCollection<NameTrouble> inTrouble, int fonts, IReadOnlyList<NameFinding> findings, int more,
        IReadOnlyDictionary<(string Design, string Person), List<string>> places, Exception? fault)
    {
        Checked = names;
        InTrouble = inTrouble.Count;
        Findings = findings;
        More = more;
        _places = places;
        Fault = fault;
        if (findings.Count == 0)
        {
            Value = names == 1 ? "1 name draws and fits" : $"{names} names draw and fit";
            return;
        }
        var fontWords = fonts == 0 ? "" : fonts == 1 ? "1 font is not on this machine" : $"{fonts} fonts are not on this machine";
        Value = InTrouble == 0 ? fontWords : $"{InTrouble} of {names} {(names == 1 ? "name" : "names")} {(InTrouble == 1 ? "needs" : "need")} a look";
        var rest = findings.Count + more - Named;
        Note = "FIX: " + string.Join("; ", findings.Take(Named).Select(f => f.Words)) + (rest > 0 ? $"; and {rest} more" : "");
        Brief = BriefOf(inTrouble, fontWords, InTrouble + fonts == 1);
    }

    /// <summary>The names read: everybody in the library a checked design shows, and each name typed straight into a design. A design's own role or company, and the brand kit's, count when something is wrong with them.</summary>
    public int Checked { get; }

    /// <summary>How many of them have something wrong.</summary>
    public int InTrouble { get; }

    /// <summary>What was found, the library's order first, at most <see cref="FindingsKept"/>.</summary>
    public IReadOnlyList<NameFinding> Findings { get; }

    /// <summary>The findings past those kept.</summary>
    public int More { get; }

    /// <summary>The count in words: "200 names draw and fit", "7 of 200 names need a look".</summary>
    public string Value { get; }

    /// <summary>"FIX: " and the first findings; "" when there are none. It carries people's names.</summary>
    public string Note { get; } = "";

    /// <summary>The same in counts alone, for a reader off this machine: no name and no font is in it.</summary>
    public string Brief { get; } = "";

    /// <summary>The first error the probe threw at a text of this read, for the log: that text is among the findings as one that could not be laid out, and the others keep theirs. Null when none did.</summary>
    public Exception? Fault { get; }

    /// <summary>What is wrong with a person in a design, or with a design's own words and font when the person is ""; "" when nothing is.</summary>
    public string For(string designId, string personId)
    {
        var anywhere = personId.Length > 0 && _places.TryGetValue(("", personId), out var everywhere) ? everywhere : null;
        var here = _places.TryGetValue((designId, personId), out var there) ? there : null;
        if (anywhere is null && here is null) return "";
        return string.Join("; ", (anywhere ?? Enumerable.Empty<string>()).Concat(here ?? Enumerable.Empty<string>()));
    }

    private string BriefOf(IReadOnlyCollection<NameTrouble> inTrouble, string fontWords, bool one)
    {
        var parts = new List<string>(4);
        void Count(NameTrouble trouble, string single, string many)
        {
            var n = inTrouble.Count(t => t == trouble);
            if (n > 0) parts.Add($"{n} {(n == 1 ? single : many)}");
        }
        Count(NameTrouble.LostLetters, "lost letters", "lost letters");
        Count(NameTrouble.NoGlyph, "with no font here", "with no font here");
        Count(NameTrouble.NotLaidOut, "not laid out", "not laid out");
        Count(NameTrouble.RunsOut, "past its box", "past their boxes");
        var names = parts.Count == 0 ? "" : $"{Value}: {string.Join(", ", parts)}";
        var both = names.Length > 0 && fontWords.Length > 0 ? names + "; " + fontWords : names + fontWords;
        return $"{both} — the Lower thirds page names {(one ? "it" : "them")}";
    }
}

/// <summary>
/// The answers of the last finished read, kept for the next one: an edit asks only of the texts it changed. Measuring
/// makes objects the collector must clear away with every thread stopped, the air's among them, so what is known is
/// not asked again. A read given up leaves what it measured for the next, so reads overtaken one after another still get to
/// the end. Bounded by the show: an answer the next finished read does not use is dropped. One read at a time uses it.
/// </summary>
public sealed class NameAnswers
{
    private Dictionary<TextAsk, TextVerdict> _last = new();
    private Dictionary<TextAsk, TextVerdict> _now = new();

    /// <summary>The answer this read or the last one had, else the probe's. A text that could not be laid out is tried again at each read.</summary>
    internal TextVerdict Of(TextAsk asked, Func<TextAsk, TextVerdict> ask)
    {
        if (_now.TryGetValue(asked, out var known)) return known;
        if (!_last.TryGetValue(asked, out known) || known.Failed) known = ask(asked);
        return _now[asked] = known;
    }

    /// <summary>The read has ended: a finished one's answers take the place of the last's; those of one given up join them.</summary>
    internal void End(bool finished)
    {
        if (finished) (_last, _now) = (_now, _last);
        else foreach (var (asked, known) in _now) _last[asked] = known;
        _now.Clear();
    }
}

/// <summary>
/// Reads every name the show may put on a screen as the design would draw it and says which will not:
/// the letters lost on the way here, those no font draws, the words that run out of their box. Pure:
/// the measuring is the drawing side's (<see cref="TextProbe"/>), handed in.
/// </summary>
public static class NameChecks
{
    /// <summary>A text this far past its box is a fault; less is the rounding of the last pixel.</summary>
    public const double OverPxAllowed = 0.5;

    /// <summary>A name is quoted up to this many characters as a reader counts them.</summary>
    public const int QuotedLength = 40;

    /// <summary>How many missing letters are listed.</summary>
    public const int MissingListed = 8;

    private static readonly LowerThirdDesign Untouched = new();

    /// <summary>
    /// The names of the edited show, and of the air's lower third while the two are apart (EDIT SAFE):
    /// everybody in the library in the default design, in those the cues name, in the selected one and
    /// in the one on air; then the words each design holds itself. Null when no probe can tell, or when
    /// <paramref name="stale"/> says the show has moved on: a read overtaken is given up, not finished.
    /// <paramref name="nowUtc"/> is the master clock's: a timed lower third that has left by itself is not on air.
    /// <paramref name="kept"/> holds the same probe's answers from read to read.
    /// </summary>
    public static NameReport? Read(ShowState edited, ShowState air, string selectedDesignId, DateTime nowUtc, Func<TextAsk, TextVerdict>? ask, Func<bool> stale, NameAnswers? kept = null)
    {
        if (ask is null) return null;
        var answers = kept ?? new NameAnswers();
        NameReport? report = null;
        try
        {
            report = Read(edited, air, selectedDesignId, nowUtc, new Reading(ask, answers), stale);
        }
        finally
        {
            answers.End(finished: report is not null);
        }
        return report;
    }

    private static NameReport? Read(ShowState edited, ShowState air, string selectedDesignId, DateTime nowUtc, Reading read, Func<bool> stale)
    {
        var lowers = edited.LowerThirds;
        var designs = Walked(edited, air, selectedDesignId);
        foreach (var entry in lowers.Entries)
        {
            if (stale()) return null;
            read.Person(entry, designs, edited.Brand);
        }
        foreach (var design in lowers.Designs)
        {
            if (stale()) return null;
            read.OwnWords(design, lowers.Entries, edited.Brand, onAir: false);
        }
        if (!ReferenceEquals(edited, air) && air.LowerThirds.Active is { } showing && LowerThirdClock.IsLive(air.LowerThirds, nowUtc))
        {
            read.OwnWords(showing, lowers.Entries, air.Brand, onAir: true);
        }
        return stale() ? null : read.Report();
    }

    /// <summary>What is wrong with one text element as it stands, for the page that edits it: its words, its fit and its font. "" when nothing is, or when no probe can tell.</summary>
    public static string OfElement(LowerThirdDesign d, LowerThirdElement e, BrandKit brand, Func<TextAsk, TextVerdict>? ask)
    {
        if (ask is null || e.Kind != LowerThirdElementKind.Text) return "";
        // A live date or time has no words of its own to check; its font is still the design's.
        var text = e.TextKind switch
        {
            LowerThirdTextKind.Date => d.DateText,
            LowerThirdTextKind.Time => d.TimeText,
            LowerThirdTextKind.DateAndTime => d.DateText.Length > 0 && d.TimeText.Length > 0 ? $"{d.DateText} · {d.TimeText}" : "",
            LowerThirdTextKind.Custom => e.Text,
            _ => LowerThirdWords.Of(e.TextKind, d.PersonName, d.PersonRole, d.Company, brand.CompanyName ?? ""),
        };
        var words = new List<string>(2);
        var verdict = Answer(ask, AskOf(e, text, brand), out _);
        if (LostLetters(text, e.TextKind == LowerThirdTextKind.Name)) words.Add(LostWords(e.TextKind, text));
        else foreach (var (_, said) in Troubles(d, e, text, verdict)) words.Add(said);
        if (!verdict.FamilyFound) words.Add(FontWords(d, FamilyOf(e, brand)));
        return string.Join("; ", words);
    }

    /// <summary>
    /// The text was saved in a code page without its letters somewhere before this desk: a replacement mark, or question
    /// marks where a question has none. Those are one or more between two letters or at the head of a word; two or more
    /// standing alone with more words after them, or after something that leads on ("Dr. ???", "CEO, ???", "(???)"); and
    /// nothing but question marks. A question that ends in one, or in three, is a question, and an address keeps its query.
    /// A person's <paramref name="name"/> is no question: in one, a mark at the end of a word before another word, and marks
    /// alone behind the name, are lost letters too.
    /// Some texts can be read both ways. "Luka Modri?" may be a question and is let through; "?uestlove" and "Why?Now" are
    /// taken for losses, the price of catching a lost first letter.
    /// </summary>
    public static bool LostLetters(string text, bool name = false)
    {
        if (text.Contains('\uFFFD', StringComparison.Ordinal)) return true;
        var marks = 0;
        var others = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '?')
            {
                others |= !char.IsWhiteSpace(text[i]);
                continue;
            }
            var end = i;
            while (end < text.Length && text[end] == '?') end++;
            if (InAddress(text, i, end))
            {
                others = true;
            }
            else
            {
                var behindLetter = i > 0 && char.IsLetter(text[i - 1]);
                if ((i == 0 || char.IsWhiteSpace(text[i - 1]) || behindLetter) && end < text.Length && char.IsLetter(text[end])) return true;
                var wordsAfter = HoldsWords(text.AsSpan(end));
                if (name && behindLetter && wordsAfter) return true;
                if (end - i >= 2 && !EndsWords(text, i) && (name || wordsAfter || LeadsOn(text, i))) return true;
                marks += end - i;
            }
            i = end - 1;
        }
        return marks >= 2 && !others;
    }

    private static bool HoldsWords(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c)) return true;
        }
        return false;
    }

    /// <summary>The marks from <paramref name="start"/> to <paramref name="end"/> are the query of a web address: in their word stands a scheme, "www.", an '=' after them, or a dotted host and its path before them.</summary>
    private static bool InAddress(string text, int start, int end)
    {
        var first = start;
        while (first > 0 && !char.IsWhiteSpace(text[first - 1])) first--;
        var last = end;
        while (last < text.Length && !char.IsWhiteSpace(text[last])) last++;
        var before = text.AsSpan(first, start - first);
        if (before.Contains("://", StringComparison.Ordinal) || before.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return true;
        if (text.AsSpan(end, last - end).Contains('=')) return true;
        var dot = before.IndexOf('.');
        return dot > 0 && before[(dot + 1)..].IndexOf('/') > 0;
    }

    /// <summary>The marks at <paramref name="at"/> stand right behind words, as a question's do: a letter, a digit, a closing quote or bracket, another mark's end or an ellipsis.</summary>
    private static bool EndsWords(string text, int at)
    {
        if (at == 0) return false;
        var before = text[at - 1];
        return char.IsLetterOrDigit(before) || CharUnicodeInfo.GetUnicodeCategory(before) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
            || "!)]\"'”’»…".Contains(before, StringComparison.Ordinal) || (before == '.' && at > 1 && text[at - 2] == '.');
    }

    /// <summary>What stands before <paramref name="at"/> leads on to more words ("Dr.", "CEO,", an opening bracket), or nothing does.</summary>
    private static bool LeadsOn(string text, int at)
    {
        for (var i = at - 1; i >= 0; i--)
        {
            if (char.IsWhiteSpace(text[i])) continue;
            return ".,;:-–—(/[&+·|@".Contains(text[i], StringComparison.Ordinal);
        }
        return true;
    }

    // ---- what is asked --------------------------------------------------------------------------

    /// <summary>The probe's answer. One it throws at is a text that could not be laid out: the error is handed back and the other texts keep their answers.</summary>
    private static TextVerdict Answer(Func<TextAsk, TextVerdict> ask, TextAsk asked, out Exception? fault)
    {
        fault = null;
        try
        {
            return ask(asked);
        }
        catch (Exception ex)
        {
            fault = ex;
            return new TextVerdict("", Failed: true, FamilyFound: true, OverPx: 0);
        }
    }

    /// <summary>The designs everybody in the library is read in, each once.</summary>
    private static List<LowerThirdDesign> Walked(ShowState edited, ShowState air, string selectedDesignId)
    {
        var lowers = edited.LowerThirds;
        var designs = new List<LowerThirdDesign>();
        void Add(LowerThirdDesign? d)
        {
            if (d is not null && !designs.Contains(d)) designs.Add(d);
        }
        Add(lowers.DefaultDesign);
        foreach (var stack in edited.Stacks)
        {
            foreach (var cue in stack.Cues)
            {
                foreach (var action in cue.Actions)
                {
                    if (action.Kind is ShowActionKind.LowerThirdShow or ShowActionKind.LowerThirdPreview or ShowActionKind.LowerThirdShowFor or ShowActionKind.LowerThirdHold
                        && action.Target.Length > 0) Add(lowers.Find(action.Target));
                }
            }
        }
        Add(lowers.Find(selectedDesignId));
        if (air.LowerThirds.IsShowing) Add(lowers.Find(air.LowerThirds.ActiveId));
        return designs;
    }

    private static string FamilyOf(LowerThirdElement e, BrandKit brand) => e.FontFamily.Length > 0 ? e.FontFamily : brand.FontFamily ?? "";

    private static TextAsk AskOf(LowerThirdElement e, string text, BrandKit brand)
        => new(e.Uppercase ? text.ToUpperInvariant() : text, FamilyOf(e, brand), e.Bold, e.FontSizePx, e.W, e.Shrink, e.Align);

    // ---- what is said ---------------------------------------------------------------------------

    private static IEnumerable<(NameTrouble Trouble, string Words)> Troubles(LowerThirdDesign d, LowerThirdElement e, string text, TextVerdict v)
    {
        if (v.Missing.Length == 0 && !v.Failed && v.OverPx <= OverPxAllowed) yield break;      // nearly every text: no words are made for it
        var who = $"{Label(e.TextKind)} '{Cut(text, QuotedLength)}'";
        if (v.Missing.Length > 0) yield return (NameTrouble.NoGlyph, $"{who} has letters no font on this machine draws: {Cut(v.Missing, MissingListed)}");
        if (v.Failed) yield return (NameTrouble.NotLaidOut, $"{who} could not be laid out on this machine");
        if (v.OverPx > OverPxAllowed)
        {
            var px = Math.Max(1, Math.Round(v.OverPx)).ToString("0", CultureInfo.InvariantCulture);
            yield return (NameTrouble.RunsOut, $"{who} runs {px} px out of its box in '{Cut(d.Name, QuotedLength)}'{(e.Shrink ? " at its smallest size" : " — Shrink to fit is off")}");
        }
    }

    private static string LostWords(LowerThirdTextKind kind, string text)
        => $"{Label(kind)} '{Cut(text, QuotedLength)}' lost letters before it reached this desk — save the sheet as Excel or CSV UTF-8 and import it again";

    private static string FontWords(LowerThirdDesign d, string family)
        => $"Font '{Cut(family, QuotedLength)}' is not on this machine: '{Cut(d.Name, QuotedLength)}' draws in the built-in Inter — install it, then start Patterns again";

    private static string Label(LowerThirdTextKind kind) => kind switch
    {
        LowerThirdTextKind.Name => "Name",
        LowerThirdTextKind.Role => "Role",
        LowerThirdTextKind.Company => "Company",
        LowerThirdTextKind.Custom => "Text",
        LowerThirdTextKind.Date => "Date",
        LowerThirdTextKind.Time => "Time",
        _ => "Date and time",
    };

    /// <summary>The text on one line, cut between characters as a reader counts them: an accent stays on its letter.</summary>
    private static string Cut(string text, int most)
    {
        var words = new StringBuilder(Math.Min(text.Length, most * 2));
        var elements = StringInfo.GetTextElementEnumerator(text);
        for (var n = 0; elements.MoveNext(); n++)
        {
            if (n == most) return words.Append('…').ToString();
            var element = elements.GetTextElement();
            if (char.IsControl(element[0])) words.Append(' ');
            else words.Append(element);
        }
        return words.ToString();
    }

    /// <summary>One read under way: what has been asked, what has been found, and who has been counted.</summary>
    private sealed class Reading(Func<TextAsk, TextVerdict> ask, NameAnswers answers)
    {
        private static readonly LowerThirdTextKind[] Kinds = { LowerThirdTextKind.Name, LowerThirdTextKind.Role, LowerThirdTextKind.Company };

        private readonly HashSet<string> _names = new(StringComparer.Ordinal);
        private readonly Dictionary<string, NameTrouble> _worst = new(StringComparer.Ordinal);
        private readonly HashSet<string> _fonts = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<(string Who, string Words)> _said = new();
        private readonly Dictionary<(string Design, string Person), List<string>> _places = new();
        private readonly List<NameFinding> _findings = new();
        private int _more;
        private Exception? _fault;

        public NameReport Report() => new(_names.Count, _worst.Values, _fonts.Count, _findings, _more, _places, _fault);

        /// <summary>One entry of the library in each of the designs. Letters lost are lost in all of them: they are said once and nothing more is asked of those words.</summary>
        public void Person(LowerThirdEntry entry, List<LowerThirdDesign> designs, BrandKit brand)
        {
            var who = new Subject("person:" + entry.Id, entry.Id, entry.Name);
            foreach (var kind in Kinds)
            {
                var text = LowerThirdWords.Of(kind, entry.Name, entry.Role, entry.Company, "");
                if (!Lost(kind, text)) continue;
                Say(NameTrouble.LostLetters, who, null, "", LostWords(kind, text), ("", entry.Id));
            }
            foreach (var design in designs)
            {
                foreach (var e in design.Elements)
                {
                    if (!Names(e)) continue;
                    var text = LowerThirdWords.Of(e.TextKind, entry.Name, entry.Role, entry.Company, "");
                    if (text.Length == 0)
                    {
                        if (e.TextKind == LowerThirdTextKind.Company) BrandCompany(design, e, brand, entry.Id, onAir: false);
                        continue;
                    }
                    _names.Add(who.Key);
                    var verdict = Ask(AskOf(e, text, brand));
                    if (!verdict.FamilyFound) SayFont(design, e, brand, onAir: false);
                    if (Lost(e.TextKind, text)) continue;
                    foreach (var (trouble, words) in Troubles(design, e, text, verdict)) Say(trouble, who, design, e.Id, words, (design.Id, entry.Id));
                }
            }
        }

        /// <summary>
        /// The words a design holds itself: a name typed on the page or written by the assistant is in no
        /// library. A name that is somebody's is theirs, said once; the words a new design opens with are nobody's.
        /// </summary>
        public void OwnWords(LowerThirdDesign design, IEnumerable<LowerThirdEntry> people, BrandKit brand, bool onAir)
        {
            var typed = design.PersonName.Trim();
            var person = LowerThirdsConfig.PersonOf(design, people);
            var named = person is null && typed.Length > 0 && design.PersonName != Untouched.PersonName;
            var who = person is not null ? new Subject("person:" + person.Id, person.Id, person.Name)
                : named ? new Subject("typed:" + typed.ToUpperInvariant(), "", design.PersonName)
                : new Subject("design:" + design.Id, "", "");
            foreach (var e in design.Elements)
            {
                if (!Names(e)) continue;
                var text = LowerThirdWords.Of(e.TextKind, design.PersonName, design.PersonRole, design.Company, "");
                if (text.Length == 0)
                {
                    if (e.TextKind == LowerThirdTextKind.Company) BrandCompany(design, e, brand, "", onAir);
                    continue;
                }
                var verdict = Ask(AskOf(e, text, brand));
                if (!verdict.FamilyFound) SayFont(design, e, brand, onAir);
                if (e.TextKind == LowerThirdTextKind.Name && !named && person is null) continue;
                if (e.TextKind == LowerThirdTextKind.Role && person is null && text == Untouched.PersonRole) continue;
                if (named) _names.Add(who.Key);
                if (Lost(e.TextKind, text)) Say(NameTrouble.LostLetters, who, design, e.Id, LostWords(e.TextKind, text), (design.Id, ""), onAir);
                else foreach (var (trouble, words) in Troubles(design, e, text, verdict)) Say(trouble, who, design, e.Id, words, (design.Id, ""), onAir);
            }
        }

        /// <summary>
        /// The brand kit's company, which a design draws for whoever has none of their own. It is nobody's: said once
        /// with no person, and found at the place of each person, and of the design itself, that shows it.
        /// </summary>
        private void BrandCompany(LowerThirdDesign design, LowerThirdElement e, BrandKit brand, string personId, bool onAir)
        {
            var text = brand.CompanyName ?? "";
            if (text.Length == 0) return;
            var who = new Subject("brand", "", "");
            var verdict = Ask(AskOf(e, text, brand));
            if (!verdict.FamilyFound) SayFont(design, e, brand, onAir);
            if (Lost(e.TextKind, text)) Say(NameTrouble.LostLetters, who, design, e.Id, LostWords(e.TextKind, text), (design.Id, personId), onAir);
            else foreach (var (trouble, words) in Troubles(design, e, text, verdict)) Say(trouble, who, design, e.Id, words, (design.Id, personId), onAir);
        }

        private static bool Lost(LowerThirdTextKind kind, string text) => LostLetters(text, kind == LowerThirdTextKind.Name);

        /// <summary>The element names somebody: it shows a name, a role or a company, and is drawn.</summary>
        private static bool Names(LowerThirdElement e)
            => e.Enabled && e.Kind == LowerThirdElementKind.Text && e.TextKind is LowerThirdTextKind.Name or LowerThirdTextKind.Role or LowerThirdTextKind.Company;

        private TextVerdict Ask(TextAsk asked) => answers.Of(asked, text =>
        {
            var verdict = Answer(ask, text, out var fault);
            _fault ??= fault;
            return verdict;
        });

        private void SayFont(LowerThirdDesign design, LowerThirdElement e, BrandKit brand, bool onAir)
        {
            var family = FamilyOf(e, brand);
            _fonts.Add(family);
            Say(NameTrouble.NoFont, new Subject("font:" + design.Id, "", ""), design, e.Id, FontWords(design, family), (design.Id, ""), onAir);
        }

        /// <summary>
        /// The same words of the same name are said once however many designs they are true in, and at each
        /// place a reader may ask for. The air's copy adds only what the edited show does not already say.
        /// </summary>
        private void Say(NameTrouble trouble, Subject who, LowerThirdDesign? design, string elementId, string words, (string Design, string Person) place, bool onAir = false)
        {
            if (!onAir)
            {
                if (!_places.TryGetValue(place, out var there)) _places[place] = there = new List<string>(1);
                if (!there.Contains(words)) there.Add(words);
            }
            if (!_said.Add((who.Key, words))) return;
            if (trouble != NameTrouble.NoFont)
            {
                _names.Add(who.Key);
                _worst[who.Key] = _worst.TryGetValue(who.Key, out var worst) && worst < trouble ? worst : trouble;
            }
            if (_findings.Count >= NameReport.FindingsKept)
            {
                _more++;
                return;
            }
            _findings.Add(new NameFinding(trouble, who.PersonId, who.Name, design?.Id ?? "", design?.Name ?? "", elementId, onAir ? "On air: " + words : words));
        }

        private readonly record struct Subject(string Key, string PersonId, string Name);
    }
}
