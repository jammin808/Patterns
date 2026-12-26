using Patterns.Core.LowerThirds;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// What an export changes in the set that is there, in lines to read before it does: what is true of everybody first, then
/// each person's own, then what is taken out, and the counts last. By folder, which is what is kept of it; with
/// <c>names</c> the person's name stands behind it, for the operator's eyes alone.
/// </summary>
public static class ExportList
{
    /// <summary>The reasons that are about the set, and not about somebody: said once when they are true of everybody.</summary>
    private static readonly ExportReason[] Wide = { ExportReason.Untold, ExportReason.Maker, ExportReason.Design, ExportReason.Brand, ExportReason.Font, ExportReason.Frames, ExportReason.Picture, ExportReason.Size };

    /// <summary>Why each output is made again and what is taken out; empty for a set that is new, and when nothing changes.</summary>
    public static IReadOnlyList<string> Why(ExportPlan plan, ExportChanges changes, bool names)
    {
        var lines = new List<string>();
        if (changes.IsNew) return lines;
        if (changes.Unhashed) lines.Add("the set is of an older Patterns and cannot tell whether a picture in it was retouched: all of it is replaced");
        var why = changes.Make.ToDictionary(c => c.Output.Folder, c => c.Why.ToList(), StringComparer.Ordinal);
        // whoever the set has nobody of says nothing of what changed for the others
        var here = plan.Outputs.Where(o => !(why.TryGetValue(o.Folder, out var of) && of.Exists(r => r is ExportReason.Person or ExportReason.Id))).ToList();
        foreach (var reason in plan.People.Count > 1 ? Wide : [])
        {
            var sizes = here.GroupBy(o => o.Size).Where(g => g.All(o => why.TryGetValue(o.Folder, out var of) && of.Contains(reason))).Select(g => g.Key).ToList();
            if (sizes.Count == 0) continue;
            foreach (var output in here.Where(o => sizes.Contains(o.Size))) why[output.Folder].Remove(reason);
            var at = string.Join(" and ", sizes);
            lines.Add("everybody: " + (reason == ExportReason.Size ? $"{at} is new to them" : Said(reason, wide: true) + (sizes.Count < plan.Sizes.Count ? " at " + at : "")));
        }
        foreach (var of in changes.Make.GroupBy(c => c.Output.Person.Folder))
        {
            var said = new List<string>();
            foreach (var reason in Enum.GetValues<ExportReason>())
            {
                var sizes = of.Where(c => why[c.Output.Folder].Contains(reason)).Select(c => c.Output.Size).ToList();
                if (sizes.Count == 0) continue;
                var at = string.Join(" and ", sizes);
                said.Add(reason == ExportReason.Size ? $"{at} is new to them" : Said(reason, wide: false) + (sizes.Count < plan.Sizes.Count ? " at " + at : ""));
            }
            if (said.Count == 0) continue;
            var person = of.First().Output.Person;
            lines.Add($"{person.Folder}{(names ? $" ({person.Name})" : "")}: {string.Join(", ", said)}");
        }
        var people = plan.People.Select(p => p.Folder).ToHashSet(StringComparer.Ordinal);
        lines.AddRange(changes.Gone.Select(g => g[..g.IndexOf('/', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).Where(p => !people.Contains(p)).Select(p => $"{p}: taken out"));
        lines.AddRange(changes.Gone.Where(g => people.Contains(g[..g.IndexOf('/', StringComparison.Ordinal)])).GroupBy(g => g[(g.IndexOf('/', StringComparison.Ordinal) + 1)..], StringComparer.Ordinal).Select(g => $"{g.Key}: taken out"));
        return lines;
    }

    /// <summary>"2 outputs to make (200 files), 6 kept, 1 taken out"; <paramref name="same"/> when the set is, as far as it says, the one asked for.</summary>
    public static string Counts(ExportPlan plan, ExportChanges changes, bool same)
    {
        if (same) return $"nothing changed: {ExportWords.Of(changes.Kept.Count, "output", "outputs")} kept";
        var make = $"{ExportWords.Of(changes.Make.Count, "output", "outputs")} to make ({ExportWords.Of(ToMake(plan, changes), "file", "files")})";
        return (changes.IsNew ? "a new set: " + make : $"{make}, {ExportWords.Count(changes.Kept.Count)} kept") + TakenOut(changes);
    }

    /// <summary>"1 output made again, 7 kept, 400 files", or what the set is when nothing of one before it is in it.</summary>
    public static string Made(ExportPlan plan, ExportChanges? changes)
        => changes is { Kept.Count: > 0 }
            ? $"{ExportWords.Of(changes.Make.Count, "output", "outputs")} made again, {ExportWords.Count(changes.Kept.Count)} kept{TakenOut(changes)}, {ExportWords.Of(plan.Files, "file", "files")}"
            : ExportWords.Set(plan);

    /// <summary>How many pictures are drawn.</summary>
    public static long ToMake(ExportPlan plan, ExportChanges? changes) => changes is null ? plan.Files : changes.Make.Count * plan.Frames;

    private static string TakenOut(ExportChanges changes) => changes.Gone.Count == 0 ? "" : $", {ExportWords.Count(changes.Gone.Count)} taken out";

    private static string Said(ExportReason reason, bool wide) => reason switch
    {
        ExportReason.Person => "new to the set",
        ExportReason.Id => "has an id now, and a folder of that name",
        ExportReason.Design => "the design changed",
        ExportReason.Words => "their words changed",
        ExportReason.Picture => wide ? "a picture changed" : "their picture changed",
        ExportReason.Brand => "the brand changed",
        ExportReason.Font => wide ? "a font changed" : "a font of theirs changed",
        ExportReason.Frames => "the rate or the hold changed",
        ExportReason.Maker => "another version of Patterns made the set",
        ExportReason.Untold => "the set does not say what it was made of",
        _ => "this size is new",
    };
}
