using System.Globalization;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// What the desk and the tool both say of an export, in one place. <see cref="Row"/> and <see cref="Target"/> are what is
/// kept of one in the journal and the log: they name no person and no path, and take nothing from <see cref="ExportResult.Words"/>,
/// which may hold both.
/// </summary>
public static class ExportWords
{
    private const string OfAPerson = "a set named after a person";

    public static string Count(long n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>"1 file", "2 files".</summary>
    public static string Of(long n, string one, string many) => $"{Count(n)} {(n == 1 ? one : many)}";

    public static string Seconds(double ms, string format = "0.###") => (ms / 1000).ToString(format, CultureInfo.InvariantCulture) + " s";

    /// <summary>"2 people, 2 sizes, 400 files".</summary>
    public static string Set(ExportPlan plan) => $"{Of(plan.People.Count, "person", "people")}, {Of(plan.Sizes.Count, "size", "sizes")}, {Of(plan.Files, "file", "files")}";

    /// <summary>"2 people, 1920x1080 and 3072x3072, 100 frames at 50 a second: 400 files".</summary>
    public static string Counts(ExportPlan plan)
    {
        var frames = plan.Still ? $"a still at {Seconds(plan.StillAt * 1000)}" : $"{Of(plan.Frames, "frame", "frames")} at {plan.Rate} a second";
        return $"{Of(plan.People.Count, "person", "people")}, {string.Join(" and ", plan.Sizes)}, {frames}: {Of(plan.Files, "file", "files")}";
    }

    /// <summary>"about 12 MB, about 22 s"; "" while nothing has been drawn to tell by.</summary>
    public static string Needs(ExportPlan plan)
        => plan.Estimate is { } estimate ? $"about {ExportPlan.Megabytes(estimate.Bytes)} MB, about {Seconds(Math.Max(1000, estimate.Seconds * 1000), "0")}" : "";

    /// <summary>"nothing is exported: 2 things to mend".</summary>
    public static string ToMend(ExportPlan plan) => $"nothing is exported: {Of(plan.Refusals.Count, "thing", "things")} to mend";

    /// <summary>The time something still takes: seconds up to a minute and a half, then whole minutes.</summary>
    public static string Left(TimeSpan left)
        => left.TotalSeconds < 90
            ? $"about {Seconds(Math.Max(1, Math.Ceiling(left.TotalSeconds)) * 1000, "0")} left"
            : $"about {Count((long)Math.Ceiling(left.TotalMinutes))} min left";

    /// <summary>The journal's target: the set's name, unless that holds a person's. "" when it ended before it had one.</summary>
    public static string Target(ExportPlan? plan) => plan is null ? "" : plan.NamesSomebody ? OfAPerson : plan.SetName;

    /// <summary>How an export ended, for the journal and the log. <paramref name="done"/> is how many pictures were written.</summary>
    public static string Row(ExportPlan? plan, ExportResult result, long done)
    {
        if (plan is null) return result.Outcome == ExportOutcome.Cancelled ? "stopped before a picture was drawn" : $"ended before a picture was drawn: {result.Why}";
        if (!plan.Ready) return $"{ToMend(plan)}: {string.Join(", ", plan.Refusals.Select(r => r.Matter).Distinct())}";
        var into = plan.NamesSomebody ? OfAPerson : $"'{plan.SetName}'";
        var set = $"{(result.Outcome is ExportOutcome.Done or ExportOutcome.Kept ? ExportList.Made(plan, result.Changes) : Set(plan))} into {into}";
        return result.Outcome switch
        {
            ExportOutcome.Done => set,
            ExportOutcome.Unchanged => $"nothing changed in {into}: {Of(plan.Outputs.Count, "output", "outputs")} kept, {Of(plan.Files, "file", "files")}, nothing written",
            ExportOutcome.Kept => $"{set}: its place was taken, and the finished set is beside it under another name",
            ExportOutcome.Cancelled => $"{set}: stopped after {Of(done, "file", "files")}",
            ExportOutcome.Refused => $"{set}: refused its place",
            _ => $"{set}: failed after {Of(done, "file", "files")}: {result.Why}",
        };
    }
}
