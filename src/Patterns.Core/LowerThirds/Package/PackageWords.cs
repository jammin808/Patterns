using System.Globalization;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// What the desk and the tool both say of a package, in one place. <see cref="Made"/>, <see cref="Checked"/>, <see cref="Approved"/> and the
/// two targets are what is kept in the journal and the log: they name no person, nobody who approved and no path.
/// </summary>
public static class PackageWords
{
    /// <summary>The state in one line, with what stands beside it, and never more than was looked at.</summary>
    public static string Of(PackageChecked c)
    {
        var files = c.Manifest is { } m ? ExportWords.Of(m.Files.Count, "file", "files") : "";
        var state = c.State switch
        {
            PackageState.Valid => $"valid: {files}, every byte read and as listed, and nothing else there",
            PackageState.Complete => $"complete: {files} with the names and sizes listed. No picture was opened",
            PackageState.Unfinished => "unfinished: it is still being written, or its list has not arrived",
            PackageState.Differs => $"differs: {ExportWords.Of(c.Found, "thing is", "things are")} not as listed",
            PackageState.Refused => $"refused: {c.Refusal?.Words}",
            PackageState.Unread => $"not read: the disk did not give {c.Unread}",
            _ => "stopped before the end",
        };
        return state + (c.Unknown.Count == 0 ? "" : $" — not known here, and passed over: {string.Join(", ", c.Unknown)}")
            + (c.OfASystem.Count == 0 ? "" : $" — left there by a system, and no difference: {string.Join(", ", c.OfASystem)}");
    }

    /// <summary>Each finding named, and how many more there are.</summary>
    public static IReadOnlyList<string> Findings(PackageChecked c)
        => [.. c.Findings.Select(f => $"{f.Path}: {f.Words}"), .. c.Found > c.Findings.Count ? new[] { $"{ExportWords.Count(c.Found - c.Findings.Count)} more" } : []];

    /// <summary>What stands of an approval; "" where nobody looked.</summary>
    public static string OfApproval(PackageChecked c) => c.Standing switch
    {
        ApprovalStanding.None => "not approved",
        ApprovalStanding.Approved => string.Create(CultureInfo.InvariantCulture, $"approved by {c.Approval!.By}, {c.Approval.At:yyyy-MM-dd HH:mm} UTC"),
        ApprovalStanding.Unproved when c.State == PackageState.Complete => "an approval is there; the bytes were not checked",
        ApprovalStanding.Unproved when c.State == PackageState.Differs => "not approved: an approval of this list is there, and the files were not found as listed",
        ApprovalStanding.Unproved => "not approved: an approval of this list is there, and the files were not all read",
        ApprovalStanding.ForAnother => "not approved: the approval that is there is for another package",
        ApprovalStanding.Unreadable => $"not approved: '{PackageManifest.Approval}' cannot be read. Delete that file by hand to approve again",
        _ => "",
    };

    // ---- what is kept --------------------------------------------------------------------------------------------

    private const string OfAPerson = "a package named after a person", Nameless = "a package";

    /// <summary>"Clean-r003" of a package that is being made. Until the set was read nobody knows whose names are in its own.</summary>
    public static string Target(PackagePlan? plan) => plan?.Title is not { } title ? Nameless : title.NamesSomebody ? OfAPerson : plan.Name;

    /// <summary>The same of one that was checked. The name in a list that is refused is nobody's word, and one that holds the name of somebody of this show is not kept.</summary>
    public static string Target(PackageChecked c, IEnumerable<string> people)
        => c.Manifest is not { } m ? Nameless : people.Any(p => ExportNames.Holds(m.Called, p)) ? OfAPerson : PackagePlace.NameOf(m.Called, m.Release);

    /// <summary>How the making of a package ended.</summary>
    public static string Made(PackagePlan? plan, PackageResult result) => result.Outcome switch
    {
        ExportOutcome.Done => $"made, {Count(result.Check?.Manifest)}, {ExportPlan.Megabytes(result.Bytes)} MB, {PackageManifest.Short(result.Hash)}",
        ExportOutcome.Refused when plan is { Ready: false } => $"nothing is made: {ExportWords.Of(plan.Refusals.Count, "thing", "things")} to mend ({string.Join(", ", plan.Refusals.Select(r => r.Matter).Distinct())})",
        ExportOutcome.Refused => "nothing is made: the set or its place was not as it was planned",
        ExportOutcome.Cancelled => "stopped, and nothing is made",
        _ => $"nothing is made: {result.Why}",
    };

    /// <summary>What a check came to, and whether somebody approved it.</summary>
    public static string Checked(PackageChecked c)
    {
        var state = c.State switch
        {
            PackageState.Valid => $"valid, {Count(c.Manifest)}, every byte read",
            PackageState.Complete => $"complete, {Count(c.Manifest)} by name and size, no byte read",
            PackageState.Unfinished => "unfinished",
            PackageState.Differs => $"differs in {ExportWords.Of(c.Found, "thing", "things")}",
            PackageState.Refused => $"refused, {c.Refusal?.Code}",
            PackageState.Unread => "not read: the disk did not answer",
            _ => "stopped",
        };
        var approval = c.State is PackageState.Valid or PackageState.Complete ? c.Standing switch
        {
            ApprovalStanding.Approved => ", approved",
            ApprovalStanding.Unproved => ", an approval is there",
            _ => ", not approved",
        } : "";
        return state + approval + (c.Hash.Length > 0 ? $", {PackageManifest.Short(c.Hash)}" : "");
    }

    /// <summary>An approval that was given.</summary>
    public static string Approved(PackageChecked c) => $"approved, {Count(c.Manifest)}, {PackageManifest.Short(c.Hash)}";

    private static string Count(PackageManifest? m)
        => m is null ? "" : $"{ExportWords.Of(m.Sheet.Shown + m.Sheet.HeldBack, "person", "people")}, {ExportWords.Of(m.Files.Count, "file", "files")}";
}
