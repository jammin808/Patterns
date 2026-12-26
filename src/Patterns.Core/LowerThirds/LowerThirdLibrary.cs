using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>What an import made of a people sheet: the entries, and the notes an operator should read.</summary>
public sealed class LowerThirdLibraryImport
{
    public List<LowerThirdEntry> Entries { get; } = new();

    /// <summary>"Row 4: no name — skipped."</summary>
    public List<string> Notes { get; } = new();

    public int Rows { get; set; }

    /// <summary>The sheet has an Id column. In one without it nobody's id is said to be gone.</summary>
    public bool HasIds { get; set; }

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
    /// <summary>The columns, the Id last: a library where nobody has one goes out without it.</summary>
    public static readonly string[] Headers = { "Name", "Role", "Company", "Photo", "Note", IdHeader };

    /// <summary>The one word for an id: "Number", "No" and "Ref" are all in use for other things.</summary>
    private const string IdHeader = "Id";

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
    /// resolved — a photo path is kept as written. A sheet whose ids cannot stand is refused whole
    /// (<see cref="LowerThirdLibraryImport.Refusal"/>).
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
        var ids = new List<(int Row, string? Id)>();
        for (var r = 0; r < table.Rows.Count; r++)
        {
            var rowNo = r + 2; // the header is row 1 in the sheet
            result.Rows++;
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
            };
            result.Entries.Add(entry);
            ids.Add((rowNo, entry.SheetId));
        }
        result.Refusal = PersonIds.Refusal(ids);
        if (result.Refusal.Length > 0) result.Entries.Clear();
        return result;
    }

    /// <summary>
    /// Imported entries into a library: an entry who is there already (<see cref="PeopleMatch"/>) updates that one
    /// (its id, and every cue that names it, stay; a field the list leaves empty keeps what it
    /// had), a new one is added at the end.
    /// </summary>
    public static (int Added, int Updated) Merge(ICollection<LowerThirdEntry> into, IEnumerable<LowerThirdEntry> entries)
    {
        var rows = entries.ToList();
        var match = PeopleMatch.Of(into.ToList(), rows, replacing: false);
        int added = 0, updated = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var existing = match.PersonOf(i) ?? (match.FirstOf(i) < i ? rows[match.FirstOf(i)] : null);
            if (existing is null)
            {
                into.Add(rows[i]);
                added++;
                continue;
            }
            Update(existing, rows[i]);
            updated++;
        }
        return (added, updated);
    }

    /// <summary>
    /// The sheet in place of the library. Everything about a person is what the sheet says; whoever was here before keeps the
    /// id the cues hold, and their sheet's id when this sheet has no such column (<paramref name="hasIds"/>).
    /// <c>Renumbered</c> is how many people the sheet gives another id than they had.
    /// </summary>
    internal static (int Added, int Updated, int Renumbered) Replace(ICollection<LowerThirdEntry> library, IReadOnlyList<LowerThirdEntry> rows, bool hasIds)
    {
        var match = PeopleMatch.Of(library.ToList(), rows, replacing: true);
        var now = new List<LowerThirdEntry>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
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
        }
        library.Clear();
        foreach (var e in now) library.Add(e);
        return (now.Count, rows.Count - now.Count, match.Renumbered);
    }

    private static void Update(LowerThirdEntry existing, LowerThirdEntry row)
    {
        existing.Name = row.Name;
        if (row.Role.Length > 0) existing.Role = row.Role;
        if (row.Company.Length > 0) existing.Company = row.Company;
        if (row.Photo.Length > 0) existing.Photo = row.Photo;
        if (row.Note.Length > 0) existing.Note = row.Note;
        if (row.SheetId is { } id) existing.SheetId = id;
    }

    /// <summary>The columns and a few rows that show what the IMPORT reads.</summary>
    public static string Template()
    {
        var rows = new List<IEnumerable<string>>
        {
            Headers,
            new[] { "Jane Doe", "Chief Executive", "Acme Ltd", @"C:\show\headshots\jane.jpg", "Opens the day — pronounced DOH", "1042" },
            new[] { "Sam Patel", "Head of Product", "", "", "No company: the brand kit's shows; no photo: the design's picture stays", "1043" },
            new[] { "Doors open 19:00", "Tonight", "", "", "A line of information works the same way", "" },
        };
        return CsvTable.Write(rows);
    }

    /// <summary>The library as the same columns, ready for Excel, a printout, or a round trip. The Id column is there when anybody has one.</summary>
    public static string Export(IEnumerable<LowerThirdEntry> entries)
    {
        var people = entries.ToList();
        var columns = people.Exists(e => e.SheetId is not null) ? Headers.Length : Headers.Length - 1;
        var rows = new List<IEnumerable<string>> { Headers.Take(columns) };
        foreach (var e in people)
        {
            rows.Add(new[] { e.Name, e.Role, e.Company, e.Photo, e.Note, e.SheetId ?? "" }.Take(columns));
        }
        return CsvTable.Write(rows);
    }
}
