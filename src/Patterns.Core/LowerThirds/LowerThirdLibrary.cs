using System.Globalization;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>What an import made of a people sheet: the entries, and the notes an operator should read.</summary>
public sealed class LowerThirdLibraryImport
{
    public List<LowerThirdEntry> Entries { get; } = new();

    /// <summary>"Row 4: no name — skipped."</summary>
    public List<string> Notes { get; } = new();

    /// <summary>The note that names the columns nothing is taken from, or "": whoever wrote one believes it is read, so it is said whatever else there is to say.</summary>
    public string NotRead { get; set; } = "";

    public int Rows { get; set; }

    /// <summary>The sheet has an Id column. In one without it nobody's id is said to be gone.</summary>
    public bool HasIds { get; set; }

    /// <summary>The sheet has a Hold back column. In one without it everybody keeps the mark they have.</summary>
    public bool HasHolds { get; set; }

    /// <summary>The rows that say in so many words that nobody is held back; an empty cell says nothing of somebody a sheet is added to.</summary>
    internal HashSet<LowerThirdEntry> SaidNo { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Why the whole sheet is refused, or "": then there is no entry, and nothing is taken from it.</summary>
    public string Refusal { get; set; } = "";

    public string Summary
    {
        get
        {
            var people = $"{Entries.Count} {(Entries.Count == 1 ? "entry" : "entries")} from {Rows} row{(Rows == 1 ? "" : "s")}";
            return Notes.Count == 0 ? people : $"{people} — {Notes.Count} note{(Notes.Count == 1 ? "" : "s")}";
        }
    }
}

/// <summary>
/// The lower-thirds library as a spreadsheet, both ways: a speaker list (a CSV or the first
/// sheet of an .xlsx) becomes entries, the library goes out as the same columns, and a template
/// shows the columns with a few rows to copy. Pure — the caller decides where the entries go.
/// </summary>
public static class LowerThirdLibrary
{
    /// <summary>The columns. A library where nobody has an id goes out without that one, and one where nobody is held back without that.</summary>
    public static readonly string[] Headers = { "Name", "Role", "Company", "Photo", "Note", IdHeader, HoldHeader };

    /// <summary>The one word for an id: "Number", "No" and "Ref" are all in use for other things.</summary>
    private const string IdHeader = "Id";

    private const string HoldHeader = "Hold back";

    /// <summary>What may stand beside a number in a length of time or a time of day.</summary>
    private static readonly string[] TimeWords = { "ms", "s", "sec", "secs", "second", "seconds", "sek", "m", "min", "mins", "minute", "minutes", "h", "hr", "hrs", "am", "pm" };

    /// <summary>What that column may be called, by the letters alone.</summary>
    private static readonly string[] HoldHeaders = { "HOLDBACK", "HELDBACK", "HOLDBACKYESNO", "HELDBACKYESNO", "HOLDBACKFROMTHECONTACTSHEET" };
    private static readonly string[] Yes = { "yes", "y", "true", "1", "x" };
    private static readonly string[] No = { "no", "n", "false", "0" };

    private static readonly string[] NameHeaders = { "Name", "Full name", "Person", "Speaker", "Presenter", "Guest", "Who", "Headline" };
    private static readonly string[] FirstNameHeaders = { "First name", "First", "Given name", "Forename" };
    private static readonly string[] LastNameHeaders = { "Last name", "Last", "Surname", "Family name" };
    private static readonly string[] RoleHeaders = { "Role", "Title", "Job title", "Job", "Position", "Function", "Subtitle", "Line 2", "Second line" };
    private static readonly string[] CompanyHeaders = { "Company", "Organisation", "Organization", "Org", "Affiliation", "Employer", "From" };
    private static readonly string[] PhotoHeaders = { "Photo", "Headshot", "Picture", "Image", "Portrait", "File", "Photo file" };
    private static readonly string[] NoteHeaders = { "Note", "Notes", "Comment", "Comments", "Remarks", "Pronunciation" };

    /// <summary>
    /// Every row with a name becomes an entry (a First name and a Last name column are joined
    /// when there is no Name column); a row without one is noted and skipped. Nothing is
    /// resolved — a photo path is kept as written. A sheet whose ids cannot stand is refused whole, and so is one that holds
    /// somebody back in a word that is neither yes nor no, or in a column that may be the one for it and is not called so
    /// (<see cref="LowerThirdLibraryImport.Refusal"/>): read as no, or not at all, it would show who wins. Any other column that is not read is noted by its name.
    /// </summary>
    public static LowerThirdLibraryImport Import(TableData table)
    {
        var result = new LowerThirdLibraryImport();
        if (table.Headers.Count == 0)
        {
            result.Notes.Add("The file has no header row — the first row must name the columns (download the template).");
            return result;
        }
        var hasName = table.Column(NameHeaders) >= 0;
        var hasSplitName = table.Column(FirstNameHeaders) >= 0 || table.Column(LastNameHeaders) >= 0;
        if (!hasName && !hasSplitName)
        {
            result.Notes.Add("No Name column was found — the columns are read by their header names (download the template).");
            return result;
        }

        result.HasIds = table.Column(IdHeader) >= 0;
        var (holds, unknown) = HoldColumn(table);
        result.HasHolds = holds.Length > 0;
        var ids = new List<(int Row, string? Id)>();
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var rowNo = r + 2; // the header is row 1 in the sheet
            result.Rows++;
            var hold = holds.Length > 0 ? table.Get(r, holds) : "";
            var held = Yes.Contains(hold, StringComparer.OrdinalIgnoreCase);
            var saidNo = No.Contains(hold, StringComparer.OrdinalIgnoreCase);
            if (hold.Length > 0 && !held && !saidNo && unknown.Length == 0)
            {
                unknown = string.Create(CultureInfo.InvariantCulture, $"Row {rowNo} has {NameChecks.Quoted(hold)} under '{HoldHeader}', which is neither yes ({string.Join(", ", Yes)}) nor no ({string.Join(", ", No)}, or nothing). ")
                    + "Nothing was read: mend it, or take the column out.";
            }
            var name = hasName ? table.Get(r, NameHeaders) : "";
            if (name.Length == 0 && hasSplitName)
            {
                name = string.Join(' ', new[] { table.Get(r, FirstNameHeaders), table.Get(r, LastNameHeaders) }.Where(s => s.Length > 0));
            }
            if (name.Length == 0)
            {
                result.Notes.Add($"Row {rowNo}: no name — skipped.");
                continue;
            }
            var entry = new LowerThirdEntry
            {
                Name = name,
                Role = table.Get(r, RoleHeaders),
                Company = table.Get(r, CompanyHeaders),
                Photo = table.Get(r, PhotoHeaders),
                Note = table.Get(r, NoteHeaders),
                SheetId = table.Get(r, IdHeader),
                HoldBack = held,
            };
            result.Entries.Add(entry);
            if (saidNo) result.SaidNo.Add(entry);
            ids.Add((rowNo, entry.SheetId));
        }
        // of two columns for one thing, under two of its names or twice under one, a value is taken from the first alone
        var read = new[] { NameHeaders, FirstNameHeaders, LastNameHeaders, RoleHeaders, CompanyHeaders, PhotoHeaders, NoteHeaders, [IdHeader], [holds] }.Select(names => table.Column(names)).ToHashSet();
        var passed = table.Headers.Where((h, i) => h.Length > 0 && !read.Contains(i)).ToList();
        if (passed.Count > 0)
        {
            result.NotRead = $"{(passed.Count == 1 ? "Column" : "Columns")} not read: {string.Join(", ", passed.Select(NameChecks.Quoted))}.";
            result.Notes.Add(result.NotRead);
        }
        result.Refusal = PersonIds.Refusal(ids) is { Length: > 0 } refusal ? refusal : unknown;
        if (result.Refusal.Length > 0) result.Entries.Clear();
        return result;
    }

    /// <summary>
    /// The header of the column that says who is held back, or ""; and why the sheet is refused, or "". "Hold" alone is a word of a running order too: a column that
    /// begins with it is refused only for what it holds, and one with nothing in it, or with nothing but times ("8 s", "19:00"), says nothing of anybody.
    /// </summary>
    private static (string Header, string Refusal) HoldColumn(TableData table)
    {
        var found = "";
        for (var i = 0; i < table.Headers.Count; i++)
        {
            var header = table.Headers[i];
            var letters = string.Concat(header.Where(char.IsLetter)).ToUpperInvariant();
            if (HoldHeaders.Contains(letters, StringComparer.Ordinal))
            {
                if (found.Length > 0) return ("", $"Two columns say who is held back, {NameChecks.Quoted(found)} and {NameChecks.Quoted(header)}. Nothing was read: take one of them out.");
                found = header;
                continue;
            }
            var words = WordsOf(header);
            var perhaps = words is ["HOLD" or "HELD" or "ONHOLD", ..] or ["ON", "HOLD", ..];
            if (SaysHeldBack(words) || (perhaps && !AreTimes(table.Rows.Select(r => i < r.Count ? (r[i] ?? "").Trim() : ""))))
            {
                return ("", $"The column {NameChecks.Quoted(header)} may say who is held back, and that one is called '{HoldHeader}'. Nothing was read: call it that, with yes or no in it, or take it out.");
            }
        }
        return (found, "");
    }

    /// <summary>The words of a header, in capitals: they end where the letters do, and before a capital behind a small letter.</summary>
    private static List<string> WordsOf(string text)
    {
        var words = new List<string>();
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLetter(text[i])) continue;
            if (i == 0 || !char.IsLetter(text[i - 1]) || (char.IsUpper(text[i]) && char.IsLower(text[i - 1]))) words.Add("");
            words[^1] += char.ToUpperInvariant(text[i]);
        }
        return words;
    }

    /// <summary>What says of a column that it holds somebody back, wherever in its name it stands. By whole words: a microphone that is handheld, and a tax that is withheld at the source, hold nobody back.</summary>
    private static bool SaysHeldBack(List<string> words)
    {
        for (var i = 0; i < words.Count; i++)
        {
            var next = i + 1 < words.Count ? words[i + 1] : "";
            if (words[i] is "WITHHOLD" or "WITHHELD" or "CONTACTSHEET" || (words[i], next) is ("HOLD" or "HELD", "BACK") or ("CONTACT", "SHEET")) return true;
            if (Array.Exists(["HOLDBACK", "HELDBACK", "EMBARGO"], w => words[i].StartsWith(w, StringComparison.Ordinal))) return true;
        }
        return false;
    }

    /// <summary>Every cell that has anything in it is a number or a time, and they are not all the ones and noughts that say yes and no.</summary>
    private static bool AreTimes(IEnumerable<string> cells)
    {
        var said = cells.Where(c => c.Length > 0).ToList();
        return said.Count == 0 || (said.TrueForAll(IsTime) && said.Exists(c => Number(c) is not (0 or 1)));
    }

    /// <summary>The number a cell is: a workbook stores a time as a part of a day, a short one with an exponent.</summary>
    private static double? Number(string cell) => double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) && n >= 0 ? n : null;

    private static bool IsTime(string cell)
        => Number(cell) is not null || (cell.Any(char.IsAsciiDigit) && cell.All(c => char.IsAsciiDigit(c) || char.IsLetter(c) || c is '.' or ',' or ':' or '/' or '-' or ' ') && WordsOf(cell).TrueForAll(w => TimeWords.Contains(w, StringComparer.OrdinalIgnoreCase)));

    /// <summary>
    /// Imported entries into a library: an entry who is there already (<see cref="PeopleMatch"/>) updates that one
    /// (its id, and every cue that names it, stay; a field the list leaves empty keeps what it
    /// had), a new one is added at the end. Whoever is held back stays so until a row says no (<paramref name="saidNo"/>); of two
    /// rows of one person the one that holds them back counts. <paramref name="became"/> is given whoever each row is now.
    /// </summary>
    public static (int Added, int Updated) Merge(ICollection<LowerThirdEntry> into, IEnumerable<LowerThirdEntry> entries, IReadOnlySet<LowerThirdEntry>? saidNo = null, ICollection<LowerThirdEntry>? became = null)
    {
        var rows = entries.ToList();
        var match = PeopleMatch.Of(into.ToList(), rows, replacing: false);
        int added = 0, updated = 0;
        var held = new HashSet<LowerThirdEntry>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < rows.Count; i++)
        {
            var existing = match.PersonOf(i) ?? (match.FirstOf(i) < i ? rows[match.FirstOf(i)] : null);
            if (rows[i].HoldBack) held.Add(existing ?? rows[i]);
            became?.Add(existing ?? rows[i]);
            if (existing is null)
            {
                into.Add(rows[i]);
                added++;
                continue;
            }
            Update(existing, rows[i]);
            if (saidNo?.Contains(rows[i]) == true && !held.Contains(existing)) existing.HoldBack = false;
            updated++;
        }
        return (added, updated);
    }

    /// <summary>
    /// The sheet in place of the library. Everything about a person is what the sheet says; whoever was here before keeps the
    /// id the cues hold, and their sheet's id and their being held back when this sheet has no such column (<paramref name="hasIds"/>, <paramref name="hasHolds"/>).
    /// <c>Renumbered</c> is how many people the sheet gives another id than they had. <paramref name="became"/> is given whoever each row is now.
    /// </summary>
    internal static (int Added, int Updated, int Renumbered) Replace(ICollection<LowerThirdEntry> library, IReadOnlyList<LowerThirdEntry> rows, bool hasIds, bool hasHolds, ICollection<LowerThirdEntry>? became = null)
    {
        var match = PeopleMatch.Of(library.ToList(), rows, replacing: true);
        var now = new List<LowerThirdEntry>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            became?.Add(rows[match.FirstOf(i)]);
            if (match.FirstOf(i) < i)
            {
                Update(rows[match.FirstOf(i)], rows[i]);
                continue;
            }
            now.Add(rows[i]);
            if (match.PersonOf(i) is not { } was) continue;
            rows[i].Id = was.Id;
            rows[i].HereAtLoss = was.HereAtLoss;
            if (!hasIds) rows[i].SheetId = was.SheetId;
            if (!hasHolds) rows[i].HoldBack = was.HoldBack;
        }
        library.Clear();
        foreach (var e in now) library.Add(e);
        return (now.Count, rows.Count - now.Count, match.Renumbered);
    }

    /// <summary>
    /// Whoever has the mark of somebody held back is surely them. Of a name that is or was several people's (<paramref name="shared"/>) the number or the
    /// place they were found by may be a namesake's: there their role, company and picture have to be the same too. A name that had lost letters is
    /// theirs where the new one is surely that one spelt whole (<see cref="NameFit.Fits(LowerThirdEntry, LowerThirdEntry)"/>); the number alone may be somebody else's by now.
    /// </summary>
    internal static bool IsStill(LowerThirdEntry was, LowerThirdEntry now, IReadOnlySet<string> shared)
        => string.Equals(was.Name.Trim(), now.Name.Trim(), StringComparison.OrdinalIgnoreCase) ? !shared.Contains(was.Name.Trim()) || was.LooksLike(now)
            : NameFit.HoldsMarks(was.Name) && NameFit.Fits(was, now);

    /// <summary>What a sheet without the column leaves as it was.</summary>
    internal static string StayHeld(int people) => $"no '{HoldHeader}' column: {people.ToString(CultureInfo.InvariantCulture)} {(people == 1 ? "person stays" : "people stay")} held back";

    /// <summary>
    /// The rows of a sheet without the column, given the marks an import of it in place of <paramref name="library"/> leaves: it is that import, of copies. The rows
    /// stay as many as they are and where they are. A sheet that has nobody of the name of somebody who is held back there is refused, for nobody says whether a row is them under
    /// another name: not the number they had either, which is the next person's once a row is put in above.
    /// </summary>
    public static (IReadOnlyList<string> Notes, string Refusal) HoldAsIn(IReadOnlyCollection<LowerThirdEntry> library, IReadOnlyList<LowerThirdEntry> rows)
    {
        if (!library.Any(e => e.HoldBack) || rows.Count == 0) return ([], "");
        var show = new LowerThirdsConfig();
        foreach (var e in library) show.Entries.Add(e.Clone());
        var (gone, became) = new LowerThirdDesigner(show).Held(rows.Select(e => e.Clone()).ToList());
        if (gone > 0)
        {
            return ([], $"{ExportWords.Of(gone, "person", "people")} the show holds back {(gone == 1 ? "is" : "are")} not in it under the name the show has, and the contact sheet might show them under another. "
                + $"Give it a '{HoldHeader}' column that says who is held back");
        }
        for (var i = 0; i < rows.Count; i++) rows[i].HoldBack = became[i].HoldBack;
        var (shown, held) = (library.Count(e => e.HoldBack), rows.Count(e => e.HoldBack));
        return ([held == shown ? StayHeld(held) + ", as in the show"
            : $"no '{HoldHeader}' column: {ExportWords.Of(held, "person is", "people are")} held back, where the show holds back {ExportWords.Count(shown)}: each of them may be who is meant"], "");
    }

    private static void Update(LowerThirdEntry existing, LowerThirdEntry row)
    {
        existing.Name = row.Name;
        if (row.Role.Length > 0) existing.Role = row.Role;
        if (row.Company.Length > 0) existing.Company = row.Company;
        if (row.Photo.Length > 0) existing.Photo = row.Photo;
        if (row.Note.Length > 0) existing.Note = row.Note;
        if (row.SheetId is { } id) existing.SheetId = id;
        if (row.HoldBack) existing.HoldBack = true;
    }

    /// <summary>The columns and a few rows that show what the IMPORT reads.</summary>
    public static string Template()
    {
        var rows = new List<IEnumerable<string>>
        {
            Headers,
            new[] { "Jane Doe", "Chief Executive", "Acme Ltd", @"C:\show\headshots\jane.jpg", "Opens the day — pronounced DOH", "1042", "no" },
            new[] { "Sam Patel", "Head of Product", "", "", "No company: the brand kit's shows; no photo: the design's picture stays. Held back: not on a package's contact sheet", "1043", "yes" },
            new[] { "Doors open 19:00", "Tonight", "", "", "A line of information works the same way", "", "" },
        };
        return CsvTable.Write(rows);
    }

    /// <summary>The library as the same columns, ready for Excel, a printout, or a round trip. The Id column is there when anybody has one, and Hold back when anybody is.</summary>
    public static string Export(IEnumerable<LowerThirdEntry> entries)
    {
        var people = entries.ToList();
        var (ids, holds) = (people.Exists(e => e.SheetId is not null), people.Exists(e => e.HoldBack));
        IEnumerable<string> Row(params string[] cells) => cells.Where((_, i) => Headers[i] switch { IdHeader => ids, HoldHeader => holds, _ => true });
        var rows = new List<IEnumerable<string>> { Row(Headers) };
        foreach (var e in people)
        {
            rows.Add(Row(e.Name, e.Role, e.Company, e.Photo, e.Note, e.SheetId ?? "", e.HoldBack ? "yes" : ""));
        }
        return CsvTable.Write(rows);
    }
}
