namespace Patterns.Core.LowerThirds;

/// <summary>
/// Who each row of a people sheet is: the one rule an import that adds, one that replaces and the cues' names all go by.
/// <list type="bullet">
/// <item>An id somebody here has is that person, whatever the name, unless the sheet is numbered anew (<see cref="Anew"/>): then
/// an id says who somebody is only where the name says the same, and a namesake is whoever has the same role and company.</item>
/// <item>An id nobody has goes by the name to somebody with no id, who takes it. In a sheet that replaces the list, or is numbered
/// anew, a person who had another id takes the new one too, when nobody else has the name on either side.
/// Otherwise the row is somebody new: a namesake with another id is another person.</item>
/// <item>A row with no id goes by the name.</item>
/// </list>
/// Nobody is two rows, but for rows of one name with no id on either: those are one person.
/// </summary>
internal sealed class PeopleMatch
{
    private readonly LowerThirdEntry?[] _person;
    private readonly int[] _first;

    private PeopleMatch(int rows)
    {
        _person = new LowerThirdEntry?[rows];
        _first = Enumerable.Range(0, rows).ToArray();
    }

    /// <summary>The person of the list that a row is, or null for somebody new.</summary>
    public LowerThirdEntry? PersonOf(int row) => _person[row];

    /// <summary>The first row that is the same person: the row itself but for a name written twice.</summary>
    public int FirstOf(int row) => _first[row];

    /// <summary>How many people took another id for their own.</summary>
    public int Renumbered { get; private set; }

    /// <summary>
    /// The sheet's ids are no longer whose they were: a column that counts the rows gives each number to somebody else once a row
    /// is put in or taken out. It shows where the id of one person stands beside another name, and either their own name is on
    /// another row or that name is somebody's here who has an id too. A person renamed as a namesake of theirs comes in looks the
    /// same, and is treated the same: a cue goes on showing the name it was made with, or is picked again. A name with a mark in
    /// it is no witness, for the letters that were there may be anybody's.
    /// </summary>
    public bool Anew { get; private init; }

    private static bool IsAnew(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows, LowerThirdEntry?[] held)
    {
        var moved = Enumerable.Range(0, rows.Count).Where(i => held[i] is { } e && !Agree(e, rows[i])).ToList();
        if (moved.Count == 0) return false;
        // a namesake under the number is no proof that it is theirs still: their other words have to be the same too
        var agreed = Enumerable.Range(0, rows.Count).Where(i => held[i] is { } e && Agree(e, rows[i]) && (SameWords(e, rows[i]) || was.Count(o => Agree(o, e)) == 1)).ToHashSet();
        var sure = agreed.Select(i => held[i]!).ToHashSet(ReferenceEqualityComparer.Instance);
        var written = rows.Where((_, i) => !agreed.Contains(i)).Select(NameOf).Where(Whole).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var numbered = was.Where(e => e.SheetId is not null && !sure.Contains(e)).Select(NameOf).Where(Whole).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return moved.Exists(i => written.Contains(NameOf(held[i]!)) || numbered.Contains(NameOf(rows[i])));
    }

    private static bool Agree(LowerThirdEntry a, LowerThirdEntry b) => string.Equals(NameOf(a), NameOf(b), StringComparison.OrdinalIgnoreCase);

    private static bool Whole(string name) => !NameFit.HoldsMarks(name);

    /// <summary>The person of the list each row is by its id, or null.</summary>
    public static LowerThirdEntry?[] ById(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows) => ById(was, rows, out _);

    private static LowerThirdEntry?[] ById(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows, out bool anew)
    {
        var held = Held(was, rows);
        anew = IsAnew(was, rows, held);
        if (!anew) return held;
        var named = was.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
        var written = rows.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < held.Length; i++)
        {
            var (row, same, others) = (rows[i], named[NameOf(rows[i])], written[NameOf(rows[i])]);
            if (same.Take(2).Count() < 2 && others.Take(2).Count() < 2)
            {
                if (held[i] is { } e && !Agree(e, row)) held[i] = null;
                continue;
            }
            // the number and the name may both be a namesake's: only the rest of the words tells them apart, or nothing does
            held[i] = others.Count(o => SameWords(o, row)) == 1 && same.Count(o => SameWords(o, row)) == 1 ? same.First(o => SameWords(o, row)) : null;
        }
        return held;
    }

    private static bool SameWords(LowerThirdEntry a, LowerThirdEntry b)
        => string.Equals(a.Role.Trim(), b.Role.Trim(), StringComparison.OrdinalIgnoreCase) && string.Equals(a.Company.Trim(), b.Company.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whoever would stay in a list that is added to with an id the sheet gives to somebody else, or null.</summary>
    public LowerThirdEntry? LeftWithAnothersId(IEnumerable<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows)
    {
        if (!Anew) return null;
        var given = rows.Where(r => r.SheetId is not null).Select(r => r.SheetId!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var numbered = Enumerable.Range(0, rows.Count).Where(i => rows[i].SheetId is not null).Select(PersonOf).OfType<LowerThirdEntry>().ToHashSet(ReferenceEqualityComparer.Instance);
        return was.FirstOrDefault(e => e.SheetId is { } id && given.Contains(id) && !numbered.Contains(e));
    }

    private static LowerThirdEntry?[] Held(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows)
    {
        var ids = new Dictionary<string, LowerThirdEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in was)
        {
            if (e.SheetId is { } id) ids.TryAdd(id, e);
        }
        return rows.Select(row => row.SheetId is { } id && ids.Remove(id, out var e) ? e : null).ToArray();
    }

    public static PeopleMatch Of(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows, bool replacing)
    {
        var byId = ById(was, rows, out var anew);
        var match = new PeopleMatch(rows.Count) { Anew = anew };
        byId.CopyTo(match._person, 0);
        var taken = match._person.OfType<LowerThirdEntry>().ToHashSet(ReferenceEqualityComparer.Instance);
        var named = was.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
        var written = rows.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].SheetId is null || match._person[i] is not null) continue;
            var same = named[NameOf(rows[i])];
            var person = same.FirstOrDefault(e => e.SheetId is null && !taken.Contains(e));
            if (person is null && (replacing || anew) && same.Take(2).Count() == 1 && written[NameOf(rows[i])].Take(2).Count() == 1 && !taken.Contains(same.First()))
            {
                person = same.First();
            }
            if (person is null) continue;
            match._person[i] = person;
            taken.Add(person);
        }

        var firsts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].SheetId is not null) continue;
            if (!firsts.TryAdd(NameOf(rows[i]), i))
            {
                match._first[i] = firsts[NameOf(rows[i])];
                match._person[i] = match._person[match._first[i]];
                continue;
            }
            var person = named[NameOf(rows[i])].FirstOrDefault(e => !taken.Contains(e));
            if (person is null) continue;
            match._person[i] = person;
            taken.Add(person);
        }
        match.Renumbered = Enumerable.Range(0, rows.Count).Count(i => rows[i].SheetId is { } now && match._person[i] is { SheetId: { } had } && !PersonIds.Same(had, now));
        return match;
    }

    private static string NameOf(LowerThirdEntry e) => e.Name.Trim();
}
