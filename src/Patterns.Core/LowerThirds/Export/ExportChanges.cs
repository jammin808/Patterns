using Patterns.Core.LowerThirds;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>Why an output is made and not kept: one for each part of what it is made of, and what else there is to find.</summary>
public enum ExportReason
{
    /// <summary>The set that is there has nobody of this folder.</summary>
    Person,
    /// <summary>They are in the set under a number, with the same words, and have an id now.</summary>
    Id,
    /// <summary>They are in the set, and not at this size.</summary>
    Size,
    Design,
    Words,
    Picture,
    Brand,
    Font,
    Frames,
    /// <summary>Another build of Patterns or another machine made it.</summary>
    Maker,
    /// <summary>The set does not say what it was made of, or nobody can say it of this one.</summary>
    Untold,
}

/// <summary>An output that is made, and every reason for it; none for one of a set that was not there.</summary>
public sealed record ExportChange(ExportOutput Output, IReadOnlyList<ExportReason> Why);

/// <summary>
/// What stands in the place of a set, seen without a lock: <paramref name="Against"/> is why the set would be refused it, or null,
/// <paramref name="Changes"/> what the plan changes there, null when it is refused or nobody could tell, and <paramref name="Same"/>
/// that the set is by its own words the one asked for. A look is true for the moment it was taken; the export takes its own.
/// </summary>
public sealed record ExportLook(string? Against, ExportChanges? Changes = null, bool Same = false);

/// <summary>
/// What a plan changes in the set that is there: the one comparison the desk's list, the tool's and the export itself go by.
/// An output is kept only when all it is made of is known on both sides and the same, and the files of it are the ones this plan
/// would make; anything less is made again.
/// </summary>
public sealed class ExportChanges
{
    private ExportChanges(bool isNew, IReadOnlyList<ExportChange> make, IReadOnlyList<ExportOutput> kept, IReadOnlyList<string> gone)
    {
        IsNew = isNew;
        Make = make;
        Kept = kept;
        Gone = gone;
    }

    /// <summary>There is no set in the place this one goes to.</summary>
    public bool IsNew { get; }

    /// <summary>The set that is there has no hash of its pictures, so nobody can tell whether one of them was retouched.</summary>
    public bool Unhashed { get; private init; }

    /// <summary>What is drawn, in the plan's order.</summary>
    public IReadOnlyList<ExportChange> Make { get; }

    /// <summary>What is taken over as it is, in the plan's order.</summary>
    public IReadOnlyList<ExportOutput> Kept { get; }

    /// <summary>What the files that are taken over come to.</summary>
    public long KeptBytes { get; private init; }

    /// <summary>The folders of the set that nobody asked for this time. A set is what was asked for, so they are not taken over.</summary>
    public IReadOnlyList<string> Gone { get; }

    /// <param name="plan">What is asked for.</param>
    /// <param name="record">What the set that is there says of itself, null when none is.</param>
    public static ExportChanges Of(ExportPlan plan, ExportRecord? record)
    {
        if (record is null) return new ExportChanges(true, plan.Outputs.Select(o => new ExportChange(o, [])).ToList(), [], []);
        var make = new List<ExportChange>();
        var kept = new List<ExportOutput>();
        var asked = plan.Outputs.Select(o => o.Folder).ToHashSet(StringComparer.Ordinal);
        var people = plan.People.Select(p => p.Folder).ToHashSet(StringComparer.Ordinal);
        var was = record.Files.Keys.Where(p => p.LastIndexOf('/') > 0).Select(p => p[..p.LastIndexOf('/')]).Distinct(StringComparer.Ordinal).ToList();
        var known = was.Select(PersonOf).ToHashSet(StringComparer.Ordinal);
        // of whoever had a number and is not asked for under it, by what is written on them
        var numbered = record.Outputs.Where(o => !o.Key.StartsWith(ExportNames.IdPrefix, StringComparison.Ordinal) && !people.Contains(PersonOf(o.Key)) && o.Value.Parts is not null)
            .Select(o => o.Value.Parts!.Person).ToHashSet(StringComparer.Ordinal);
        foreach (var output in plan.Outputs)
        {
            var why = Why(plan, output, record, known, numbered);
            if (why.Count == 0) kept.Add(output);
            else make.Add(new ExportChange(output, why));
        }
        return new ExportChanges(false, make, kept, was.Where(folder => !asked.Contains(folder)).ToList())
        {
            Unhashed = record.Outputs.Count == 0,
            KeptBytes = kept.Sum(o => record.Outputs[o.Folder].Pictures.Sum(p => p.Value)),
        };
    }

    private static List<ExportReason> Why(ExportPlan plan, ExportOutput output, ExportRecord record, HashSet<string> known, HashSet<string> numbered)
    {
        if (record.Outputs.Count == 0) return [ExportReason.Untold];
        if (!record.Outputs.TryGetValue(output.Folder, out var made))
        {
            if (known.Contains(output.Person.Folder)) return [ExportReason.Size];
            return [output.Person.Id is not null && output.Parts is { } of && numbered.Contains(of.Person) ? ExportReason.Id : ExportReason.Person];
        }
        if (output.Parts is not { } now || made.Parts is not { } then) return [ExportReason.Untold];
        var why = new List<ExportReason>();
        if (now.Design != then.Design) why.Add(ExportReason.Design);
        if (now.Person != then.Person) why.Add(ExportReason.Words);
        if (now.Pictures != then.Pictures) why.Add(ExportReason.Picture);
        if (now.Brand != then.Brand) why.Add(ExportReason.Brand);
        if (now.Fonts != then.Fonts) why.Add(ExportReason.Font);
        if (now.Frames != then.Frames) why.Add(ExportReason.Frames);
        if (now.Maker != then.Maker) why.Add(ExportReason.Maker);
        if (why.Count == 0 && (output.Fingerprint != made.Fingerprint || !plan.PicturesOf(output).SequenceEqual(made.Pictures.Select(p => p.Key), StringComparer.Ordinal))) why.Add(ExportReason.Untold);
        return why;
    }

    private static string PersonOf(string folder) => folder.IndexOf('/', StringComparison.Ordinal) is > 0 and var end ? folder[..end] : folder;
}
