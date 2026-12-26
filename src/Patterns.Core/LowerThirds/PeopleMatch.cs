namespace Patterns.Core.LowerThirds;

/// <summary>
/// Who each row of a people sheet is: the one rule an import that adds, one that replaces and the cues' names all go by.
/// <list type="bullet">
/// <item>An id somebody here has is that person, whatever the name, unless the sheet is numbered anew (<see cref="Anew"/>): then
/// an id says who somebody is only where the name says the same. Which it is may be wrong of a namesake, and an import says by
/// name whom that touches (<see cref="LowerThirdDesigner"/>).</item>
/// <item>A name tells who somebody is where it is one person's here and one person's in the sheet. Where either has it more than
/// once it tells nobody: the row is the only one here with its role and company too, when no other row has those, or it is nobody.</item>
/// <item>An id nobody has goes by the name to somebody with no id, who takes it. In a sheet that replaces the list, or is numbered
/// anew, a person who had another id takes the new one too. Otherwise the row is somebody new: a namesake with another id is
/// another person.</item>
/// <item>A row with no id goes by the name. Rows of one name with no id are one person, but where the name is several people's
/// here: there each has to be somebody by its other words.</item>
/// </list>
/// </summary>
internal sealed class PeopleMatch
{
    private readonly LowerThirdEntry?[] _person;
    private readonly int[] _first;

    private PeopleMatch(LowerThirdEntry?[] person, int[] first)
    {
        _person = person;
        _first = first;
    }

    /// <summary>The person of the list that a row is, or null for somebody new.</summary>
    public LowerThirdEntry? PersonOf(int row) => _person[row];

    /// <summary>The first row that is the same person: the row itself but for one written twice.</summary>
    public int FirstOf(int row) => _first[row];

    /// <summary>How many people took another id for their own.</summary>
    public int Renumbered { get; private init; }

    /// <summary>A row with no id and a name several people have here, that is none of them for certain; or null. As somebody new it would be one more of the name at every import.</summary>
    public LowerThirdEntry? Untold { get; private init; }

    /// <summary>
    /// The sheet's ids are no longer whose they were: a column that counts the rows gives each number to somebody else once a row
    /// is put in or taken out. It shows where the id of one person stands beside another name, and either their own name is on
    /// another row or that name is somebody's here who has an id too, or none and the name alone. A person renamed as a namesake
    /// of theirs comes in looks the same but for their other words (<see cref="IsRenamed"/>). A name with a mark in it is no
    /// witness, for the letters that were there may be anybody's.
    /// </summary>
    public bool Anew { get; private init; }

    /// <summary>
    /// Whoever the names found in a sheet that is numbered anew, while a new name with a word of theirs stands under their old
    /// number: it may be them all the same.
    /// </summary>
    public IReadOnlyCollection<LowerThirdEntry> Contested { get; private init; } = [];

    /// <summary>
    /// The row under somebody's number is them by another name, though a row has the name they had: it has their role and company,
    /// which are nobody else's here, the name is new and has a word of the old one, and no row with the old name has those words.
    /// Without that word it is more likely whoever has their job now.
    /// </summary>
    private static bool IsRenamed(LowerThirdEntry e, LowerThirdEntry row, IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows)
        => (e.Role.Trim().Length > 0 || e.Company.Trim().Length > 0) && e.HasWordsOf(row)
           && IsLike(e, row, was) && !was.Any(o => !ReferenceEquals(o, e) && e.HasWordsOf(o)) && !rows.Any(r => Agree(r, e) && e.HasWordsOf(r));

    /// <summary>The row's name is nobody's here and has a word of the person's.</summary>
    private static bool IsLike(LowerThirdEntry e, LowerThirdEntry row, IReadOnlyCollection<LowerThirdEntry> was)
        => row.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Intersect(e.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase).Any()
           && !was.Any(o => Agree(o, row));

    private static bool IsAnew(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows, LowerThirdEntry?[] held)
    {
        var moved = Enumerable.Range(0, rows.Count).Where(i => held[i] is { } e && !Agree(e, rows[i]) && !IsRenamed(e, rows[i], was, rows)).ToList();
        if (moved.Count == 0) return false;
        // a namesake under the number is no proof that it is theirs still: their other words have to be the same too
        var agreed = Enumerable.Range(0, rows.Count).Where(i => held[i] is { } e && Agree(e, rows[i]) && (e.HasWordsOf(rows[i]) || was.Count(o => Agree(o, e)) == 1)).ToHashSet();
        var sure = agreed.Select(i => held[i]!).ToHashSet(ReferenceEqualityComparer.Instance);
        var written = rows.Where((_, i) => !agreed.Contains(i)).Select(NameOf).Where(Whole).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (here, there) = (was.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase), rows.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase));
        bool Alone(LowerThirdEntry e) => !here[NameOf(e)].Skip(1).Any() && !there[NameOf(e)].Skip(1).Any();
        var numbered = was.Where(e => !sure.Contains(e) && (e.SheetId is not null || Alone(e))).Select(NameOf).Where(Whole).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return moved.Exists(i => written.Contains(NameOf(held[i]!)) || numbered.Contains(NameOf(rows[i])));
    }

    private static bool Agree(LowerThirdEntry a, LowerThirdEntry b) => string.Equals(NameOf(a), NameOf(b), StringComparison.OrdinalIgnoreCase);

    private static bool Whole(string name) => !NameFit.HoldsMarks(name);

    /// <summary>The person of the list each row is by its id, or null.</summary>
    public static LowerThirdEntry?[] ById(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows) => ById(was, rows, new Names(was, rows), out _);

    private static LowerThirdEntry?[] ById(IReadOnlyCollection<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows, Names names, out bool anew)
    {
        var held = Held(was, rows);
        anew = IsAnew(was, rows, held);
        if (!anew) return held;
        for (var i = 0; i < held.Length; i++)
        {
            // the number and the name may both be a namesake's
            if (names.IsShared(rows[i])) held[i] = names.First[i] == i ? names.Told(rows[i]) : null;
            else if (held[i] is { } e && !Agree(e, rows[i])) held[i] = null;
        }
        return held;
    }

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
        var names = new Names(was, rows);
        var person = ById(was, rows, names, out var anew);
        var taken = person.OfType<LowerThirdEntry>().ToHashSet(ReferenceEqualityComparer.Instance);
        LowerThirdEntry? untold = null;
        for (var i = 0; i < rows.Count; i++)
        {
            if (names.First[i] < i) person[i] = person[names.First[i]];
            if (names.First[i] < i || person[i] is not null) continue;
            var numbered = rows[i].SheetId is not null;
            if (names.Told(rows[i]) is not { } told || taken.Contains(told))
            {
                if (!numbered && names.Here(rows[i]) > 1) untold ??= rows[i];
                continue;
            }
            if (numbered && told.SheetId is not null && !replacing && !anew) continue;
            person[i] = told;
            taken.Add(told);
        }
        var held = anew ? Held(was, rows) : [];
        return new PeopleMatch(person, names.First)
        {
            Anew = anew,
            Contested = held.Where((e, i) => e is not null && !Agree(e, rows[i]) && IsLike(e, rows[i], was)).Select(e => e!).ToList(),
            Untold = untold,
            Renumbered = Enumerable.Range(0, rows.Count).Count(i => rows[i].SheetId is { } now && person[i] is { SheetId: { } had } && !PersonIds.Same(had, now)),
        };
    }

    private static string NameOf(LowerThirdEntry e) => e.Name.Trim();

    /// <summary>Who has which name, here and in the sheet, and whom a row's name tells.</summary>
    private sealed class Names
    {
        private readonly ILookup<string, LowerThirdEntry> _here, _written;

        public Names(IEnumerable<LowerThirdEntry> was, IReadOnlyList<LowerThirdEntry> rows)
        {
            _here = was.ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
            var firsts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            First = rows.Select((row, i) => row.SheetId is not null || firsts.TryAdd(OnePerson(row), i) ? i : firsts[OnePerson(row)]).ToArray();
            _written = rows.Where((_, i) => First[i] == i).ToLookup(NameOf, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>For each row the first that is the same person.</summary>
        public int[] First { get; }

        /// <summary>How many people here have a row's name. Two whom no id, role or company sets apart are one person written twice.</summary>
        public int Here(LowerThirdEntry row) => _here[NameOf(row)].DistinctBy(e => string.Join('\0', e.SheetId, e.Role.Trim(), e.Company.Trim()), StringComparer.OrdinalIgnoreCase).Count();

        public bool IsShared(LowerThirdEntry row) => Here(row) > 1 || _written[NameOf(row)].Skip(1).Any();

        /// <summary>The one person here whom a row's name is, or its name with its role and company where the name alone is several people's; else null.</summary>
        public LowerThirdEntry? Told(LowerThirdEntry row)
        {
            var here = _here[NameOf(row)];
            if (!IsShared(row)) return here.FirstOrDefault();
            return _written[NameOf(row)].Count(o => o.HasWordsOf(row)) == 1 && here.Count(o => o.HasWordsOf(row)) == 1 ? here.First(o => o.HasWordsOf(row)) : null;
        }

        /// <summary>What two rows with no id have in common when they are one person.</summary>
        private string OnePerson(LowerThirdEntry row) => Here(row) > 1 ? string.Join('\0', NameOf(row), row.Role.Trim(), row.Company.Trim()) : NameOf(row);
    }
}
