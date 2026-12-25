using System.Globalization;
using System.Text;
using Patterns.Core.Model;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// One text as an element would draw it: the words, the family by name ("" the built-in), its size and the width of its box in
/// design pixels, and how many lines it may stand on. The box's height counts for more than one line only, and is nought for
/// one: a box made higher asks nothing again.
/// </summary>
public readonly record struct TextAsk(string Text, string Family, bool Bold, double SizePx, double WidthPx, bool Shrink, LowerThirdAlign Align, double HeightPx = 0, int Lines = 1);

/// <summary>What the drawing side makes of it: the letters no font here draws, whether it could not be laid out, whether the family is on this machine, and how far its longest line runs out of its box.</summary>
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

/// <summary>One thing found, in the desk's words. The person's id is "" for words that are only in a design, for the brand kit's company and for a design's font; the design's is "" when the words are wrong in any design. <paramref name="OnAir"/>: true of the copy the audience sees while EDIT SAFE is open, not of the edited show.</summary>
public sealed record NameFinding(NameTrouble Trouble, string PersonId, string Person, string DesignId, string Design, string ElementId, string Words, bool OnAir = false);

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

    /// <summary>How many of the things said of one person <see cref="OfPerson"/> gives in words before it counts the rest.</summary>
    public const int NamedOfPerson = 2;

    private readonly IReadOnlyDictionary<(string Design, string Person), List<string>> _places;
    private readonly IReadOnlyDictionary<string, List<string>> _people;

    internal NameReport(int names, IReadOnlyCollection<NameTrouble> inTrouble, int fonts, IReadOnlyList<NameFinding> findings, int more,
        IReadOnlyDictionary<(string Design, string Person), List<string>> places, IReadOnlyDictionary<string, List<string>> people, Exception? fault)
    {
        Checked = names;
        InTrouble = inTrouble.Count;
        Findings = findings;
        More = more;
        _places = places;
        _people = people;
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

    /// <summary>
    /// What is wrong with a person of the library in any design read, on one line: the first things said of them and how
    /// many more; "" when nothing is. Of everybody, not only those among the findings kept. The brand kit's company is
    /// nobody's and is not here.
    /// </summary>
    public string OfPerson(string personId)
    {
        if (!_people.TryGetValue(personId, out var said)) return "";
        var rest = said.Count - NamedOfPerson;
        return string.Join("; ", said.Take(NamedOfPerson)) + (rest > 0 ? $"; and {rest} more" : "");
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

    /// <summary>What is wrong with one text element as it stands, for the page that edits it: its words, its fit and its font. "" when nothing is, or when no probe can tell. <paramref name="people"/> is the library: words of somebody in it that it does not hold are said to be the design's. <paramref name="layout"/> is the layout it is asked in; null is the main one.</summary>
    public static string OfElement(LowerThirdDesign d, LowerThirdElement e, BrandKit brand, Func<TextAsk, TextVerdict>? ask, IEnumerable<LowerThirdEntry>? people = null, LowerThirdLayout? layout = null)
    {
        if (ask is null || e.Kind != LowerThirdElementKind.Text) return "";
        var text = TextOf(d, e, brand);
        var words = new List<string>(2);
        var verdict = Answer(ask, AskOf(e, layout, text, brand), out _);
        var lost = LostLetters(text, e.TextKind == LowerThirdTextKind.Name);
        var carried = people is null ? new List<LowerThirdEntry>() : Carried(d, people);
        var stale = StaleOf(d, e.TextKind, text, carried);
        if (lost)
        {
            var inSheet = OwnerOf(e.TextKind, text, carried) is not null;
            var brands = e.TextKind == LowerThirdTextKind.Company && d.Company.Length == 0;
            words.Add(LostWords(e.TextKind, text, inSheet) + (inSheet || stale is not null ? "" : brands ? BrandWords : TypeWords(d)));
        }
        else foreach (var (_, said) in Troubles(d, e, layout, text, verdict)) words.Add(said);
        if (words.Count > 0 && stale is not null) words[^1] += FillWords(d, stale);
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

    /// <summary>The words of a text element as the design stands. A live date or time has none of its own to check; its font is still the design's.</summary>
    private static string TextOf(LowerThirdDesign d, LowerThirdElement e, BrandKit brand) => e.TextKind switch
    {
        LowerThirdTextKind.Date => d.DateText,
        LowerThirdTextKind.Time => d.TimeText,
        LowerThirdTextKind.DateAndTime => d.DateText.Length > 0 && d.TimeText.Length > 0 ? $"{d.DateText} · {d.TimeText}" : "",
        LowerThirdTextKind.Custom => e.Text,
        _ => LowerThirdWords.Of(e.TextKind, d.PersonName, d.PersonRole, d.Company, brand.CompanyName ?? ""),
    };

    /// <summary>What a layout asks of the drawing side for a text element of a filled design.</summary>
    internal static TextAsk AskOf(LowerThirdDesign d, LowerThirdElement e, BrandKit brand, LowerThirdLayout? layout) => AskOf(e, layout, TextOf(d, e, brand), brand);

    private static string FamilyOf(LowerThirdElement e, BrandKit brand) => e.FontFamily.Length > 0 ? e.FontFamily : brand.FontFamily ?? "";

    private static TextAsk AskOf(LowerThirdElement e, LowerThirdLayout? layout, string text, BrandKit brand)
    {
        var place = LowerThirdLayouts.PlaceOf(layout, e);
        return new(e.Uppercase ? text.ToUpperInvariant() : text, FamilyOf(e, brand), e.Bold, place.FontSizePx, place.W, e.Shrink, place.Align,
            place.LineBreaks > 0 ? place.H : 0, place.LineBreaks + 1);
    }

    /// <summary>Where in a design the words run out: the design alone while it has one layout, else the layout too.</summary>
    private static string PlaceIn(LowerThirdDesign d, LowerThirdLayout? layout)
        => layout is not null ? $"the {LowerThirdShapes.Word(layout.Shape)} layout of '{Cut(d.Name, QuotedLength)}'"
            : d.Layouts is { Count: > 0 } ? $"the main layout of '{Cut(d.Name, QuotedLength)}'" : $"'{Cut(d.Name, QuotedLength)}'";

    // ---- what is said ---------------------------------------------------------------------------

    private static IEnumerable<(NameTrouble Trouble, string Words)> Troubles(LowerThirdDesign d, LowerThirdElement e, LowerThirdLayout? layout, string text, TextVerdict v)
    {
        if (v.Missing.Length == 0 && !v.Failed && v.OverPx <= OverPxAllowed) yield break;      // nearly every text: no words are made for it
        var who = $"{Label(e.TextKind)} '{Cut(text, QuotedLength)}'";
        if (v.Missing.Length > 0) yield return (NameTrouble.NoGlyph, $"{who} has letters no font on this machine draws: {Cut(v.Missing, MissingListed)}");
        if (v.Failed) yield return (NameTrouble.NotLaidOut, $"{who} could not be laid out on this machine");
        if (v.OverPx > OverPxAllowed)
        {
            var px = Math.Max(1, Math.Round(v.OverPx)).ToString("0", CultureInfo.InvariantCulture);
            yield return (NameTrouble.RunsOut, $"{who} runs {px} px out of its box in {PlaceIn(d, layout)}{(e.Shrink ? " at its smallest size" : " — Shrink to fit is off")}");
        }
    }

    /// <param name="inSheet">The word is a person's of the library. One that is not is mended where it is, by no import.</param>
    private static string LostWords(LowerThirdTextKind kind, string text, bool inSheet)
        => $"{Label(kind)} '{Cut(text, QuotedLength)}' lost letters before it reached this desk{(inSheet ? " — save the sheet as Excel or CSV UTF-8 and import it again" : "")}";

    /// <summary>What mends letters lost from a word nobody in the library has, behind the words of its trouble.</summary>
    private static string TypeWords(LowerThirdDesign d) => $". It is in '{Cut(d.Name, QuotedLength)}': type it again there";

    /// <summary>The same for the brand kit's company.</summary>
    private const string BrandWords = ". It is the brand kit's company: type it again there";

    /// <summary>
    /// The people of the library whose name the design reads: more than one may have it. A design filled before a name was
    /// mended reads the one person that name can be; the audience still sees the old one.
    /// </summary>
    private static List<LowerThirdEntry> Carried(LowerThirdDesign design, IEnumerable<LowerThirdEntry> people)
    {
        var library = people as IReadOnlyCollection<LowerThirdEntry> ?? people.ToList();
        var carried = library.Where(p => LowerThirdsConfig.Carries(design, p)).ToList();
        if (carried.Count > 0 || !NameFit.HoldsMarks(design.PersonName)) return carried;
        var held = new LowerThirdEntry { Name = design.PersonName, Role = design.PersonRole, Company = design.Company };
        return NameFit.OneOf(held, library) is { } one ? new List<LowerThirdEntry> { one } : carried;
    }

    /// <summary>The one of them whose own word this is, letter for letter; null when the design holds a word that is none of theirs.</summary>
    private static LowerThirdEntry? OwnerOf(LowerThirdTextKind kind, string text, List<LowerThirdEntry> carried)
        => carried.Find(p => LowerThirdWords.Of(kind, p.Name, p.Role, p.Company, "") == text);

    /// <summary>
    /// The person a design reads when this word of its own is not theirs: the library was mended after the design was
    /// filled, or the word was typed over. Null when it is theirs, when the design reads nobody of the library, and for
    /// words that are not the design's own (the brand kit's company, a text, a date).
    /// </summary>
    private static LowerThirdEntry? StaleOf(LowerThirdDesign d, LowerThirdTextKind kind, string text, List<LowerThirdEntry> carried)
        => carried.Count > 0 && kind is LowerThirdTextKind.Name or LowerThirdTextKind.Role or LowerThirdTextKind.Company
            && LowerThirdWords.Of(kind, d.PersonName, d.PersonRole, d.Company, "") == text && OwnerOf(kind, text, carried) is null ? carried[0] : null;

    /// <summary>What mends a word that is only in the design, behind the words of its trouble.</summary>
    private static string FillWords(LowerThirdDesign d, LowerThirdEntry person)
        => $". It is in '{Cut(d.Name, QuotedLength)}', not in the library: type it again there, or select it and USE {Cut(person.Name, QuotedLength)} again";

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

    /// <summary>
    /// A name in quotation marks for a line of the desk's that holds more than one, no longer than <see cref="QuotedLength"/>. A
    /// name with letters that read right to left stands between two left-to-right marks (U+200E): two such names side by side
    /// would else change places, and each would stand where the other's words are. The desk's text control does not heed the
    /// isolates the air's lines use. Codes in the name that would turn the line round it are left out.
    /// <paramref name="at"/> is where the part that tells the name from another one is, in characters as a reader counts them: a
    /// name too long for the line is cut before it too, at a word, so that part is always read.
    /// </summary>
    public static string Quoted(string name, int at = 0)
    {
        var clean = string.Concat(name.Where(c => c is not (>= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069')));
        var words = Cut(at < QuotedLength ? clean : From(clean, at), QuotedLength);
        return words.EnumerateRunes().Any(ReadsRightToLeft) ? $"'\u200E{words}\u200E'" : $"'{words}'";
    }

    /// <summary>Where the first letter was lost, in characters as a reader counts them; 0 when none was.</summary>
    public static int FirstLost(string name)
    {
        var elements = StringInfo.GetTextElementEnumerator(name);
        for (var n = 0; elements.MoveNext(); n++) if (NameFit.HoldsMarks(elements.GetTextElement())) return n;
        return 0;
    }

    /// <summary>The text from a word at most half a <see cref="QuotedLength"/> before <paramref name="at"/>, else from there.</summary>
    private static string From(string text, int at)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        if (at >= starts.Length) return text;
        var from = at - QuotedLength / 2;
        var word = from;
        while (word < at && !char.IsWhiteSpace(text[starts[word] - 1])) word++;
        return "…" + text[starts[word < at ? word : from]..];
    }

    /// <summary>The blocks Unicode keeps for right-to-left scripts, whole, and the right-to-left mark.</summary>
    private static bool ReadsRightToLeft(Rune r) => r.Value is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFE
        or >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF or 0x200F;

    /// <summary>The most code units one character as a reader counts them may take in a line: a family of emoji is under it, a letter with a hundred accents is not.</summary>
    private const int LongestCharacter = 32;

    /// <summary>The text on one line, cut between characters as a reader counts them: an accent stays on its letter. A character of more than <see cref="LongestCharacter"/> loses what is past it.</summary>
    internal static string Cut(string text, int most)
    {
        var words = new StringBuilder(Math.Min(text.Length, most * 2));
        var elements = StringInfo.GetTextElementEnumerator(text);
        for (var n = 0; elements.MoveNext(); n++)
        {
            if (n == most) return words.Append('…').ToString();
            var element = elements.GetTextElement();
            if (char.IsControl(element[0]) || element[0] is '\u2028' or '\u2029') words.Append(' ');
            else if (element.Length <= LongestCharacter) words.Append(element);
            else words.Append(element, 0, char.IsHighSurrogate(element[LongestCharacter - 1]) ? LongestCharacter - 1 : LongestCharacter);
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
        private readonly Dictionary<string, List<string>> _people = new(StringComparer.Ordinal);
        private readonly List<NameFinding> _findings = new();
        private int _more;
        private Exception? _fault;

        public NameReport Report() => new(_names.Count, _worst.Values, _fonts.Count, _findings, _more, _places, _people, _fault);

        /// <summary>Every layout a design can be drawn in: the main one (null), and those of the shapes it has.</summary>
        private static IEnumerable<LowerThirdLayout?> LayoutsOf(LowerThirdDesign d)
        {
            yield return null;
            foreach (var shape in LowerThirdShapes.Extra)
            {
                if (LowerThirdLayouts.For(d, shape) is { } layout) yield return layout;
            }
        }

        /// <summary>One entry of the library in each of the designs. Letters lost are lost in all of them: they are said once and nothing more is asked of those words.</summary>
        public void Person(LowerThirdEntry entry, List<LowerThirdDesign> designs, BrandKit brand)
        {
            var who = new Subject("person:" + entry.Id, entry.Id, entry.Name);
            foreach (var kind in Kinds)
            {
                var text = LowerThirdWords.Of(kind, entry.Name, entry.Role, entry.Company, "");
                if (!Lost(kind, text)) continue;
                Say(NameTrouble.LostLetters, who, null, "", LostWords(kind, text, inSheet: true), ("", entry.Id));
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
                    var lost = Lost(e.TextKind, text);
                    foreach (var layout in LayoutsOf(design))
                    {
                        var verdict = Ask(AskOf(e, layout, text, brand));
                        if (!verdict.FamilyFound) SayFont(design, e, brand, onAir: false);
                        if (lost) break;
                        foreach (var (trouble, words) in Troubles(design, e, layout, text, verdict)) Say(trouble, who, design, e.Id, words, (design.Id, entry.Id));
                    }
                }
            }
        }

        /// <summary>
        /// The words a design holds itself: a name typed on the page or written by the assistant is in no
        /// library. A word is a person's when the design reads their name and it is their own word, letter for letter, and is
        /// said once with theirs; any other is the design's, for nothing on their row would mend it. The words a new design
        /// opens with are nobody's.
        /// </summary>
        public void OwnWords(LowerThirdDesign design, IEnumerable<LowerThirdEntry> people, BrandKit brand, bool onAir)
        {
            var typed = design.PersonName.Trim();
            var carried = Carried(design, people);
            var named = carried.Count == 0 && typed.Length > 0 && design.PersonName != Untouched.PersonName;
            var itself = named ? new Subject("typed:" + typed.ToUpperInvariant(), "", design.PersonName) : new Subject("design:" + design.Id, "", "");
            foreach (var e in design.Elements)
            {
                if (!Names(e)) continue;
                var text = LowerThirdWords.Of(e.TextKind, design.PersonName, design.PersonRole, design.Company, "");
                if (text.Length == 0)
                {
                    if (e.TextKind == LowerThirdTextKind.Company) BrandCompany(design, e, brand, "", onAir);
                    continue;
                }
                var main = Ask(AskOf(e, null, text, brand));
                if (!main.FamilyFound) SayFont(design, e, brand, onAir);
                var owner = OwnerOf(e.TextKind, text, carried);
                if (e.TextKind == LowerThirdTextKind.Name && !named && carried.Count == 0) continue;
                if (e.TextKind == LowerThirdTextKind.Role && owner is null && text == Untouched.PersonRole) continue;
                if (named) _names.Add(itself.Key);
                var who = owner is null ? itself : new Subject("person:" + owner.Id, owner.Id, owner.Name);
                var stale = StaleOf(design, e.TextKind, text, carried);
                var mend = stale is null ? "" : FillWords(design, stale);
                if (Lost(e.TextKind, text)) Say(NameTrouble.LostLetters, who, design, e.Id, LostWords(e.TextKind, text, owner is not null), (design.Id, ""), onAir, owner is null && stale is null ? TypeWords(design) : mend);
                else foreach (var layout in LayoutsOf(design))
                {
                    foreach (var (trouble, words) in Troubles(design, e, layout, text, layout is null ? main : Ask(AskOf(e, layout, text, brand)))) Say(trouble, who, design, e.Id, words, (design.Id, ""), onAir, mend);
                }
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
            foreach (var layout in LayoutsOf(design))
            {
                var verdict = Ask(AskOf(e, layout, text, brand));
                if (!verdict.FamilyFound) SayFont(design, e, brand, onAir);
                if (Lost(e.TextKind, text))
                {
                    Say(NameTrouble.LostLetters, who, design, e.Id, LostWords(e.TextKind, text, inSheet: false), (design.Id, personId), onAir, BrandWords);
                    break;
                }
                foreach (var (trouble, words) in Troubles(design, e, layout, text, verdict)) Say(trouble, who, design, e.Id, words, (design.Id, personId), onAir);
            }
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
        /// <paramref name="mend"/> follows the words where the edited show's are to be mended; the air's are mended by taking the edit to it.
        /// </summary>
        private void Say(NameTrouble trouble, Subject who, LowerThirdDesign? design, string elementId, string words, (string Design, string Person) place, bool onAir = false, string mend = "")
        {
            var spoken = onAir ? "On air: " + words : words + mend;
            if (!onAir)
            {
                if (!_places.TryGetValue(place, out var there)) _places[place] = there = new List<string>(1);
                if (!there.Contains(spoken)) there.Add(spoken);
            }
            if (!_said.Add((who.Key, words))) return;
            if (trouble != NameTrouble.NoFont)
            {
                _names.Add(who.Key);
                _worst[who.Key] = _worst.TryGetValue(who.Key, out var worst) && worst < trouble ? worst : trouble;
            }
            if (who.PersonId.Length > 0)
            {
                if (!_people.TryGetValue(who.PersonId, out var theirs)) _people[who.PersonId] = theirs = new List<string>(1);
                theirs.Add(spoken);
            }
            if (_findings.Count >= NameReport.FindingsKept)
            {
                _more++;
                return;
            }
            _findings.Add(new NameFinding(trouble, who.PersonId, who.Name, design?.Id ?? "", design?.Name ?? "", elementId, spoken, onAir));
        }

        private readonly record struct Subject(string Key, string PersonId, string Name);
    }
}
