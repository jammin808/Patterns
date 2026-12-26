using System.Globalization;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What the desk and the tool both say of a check, in one place.</summary>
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
        ApprovalStanding.Unproved => "not approved: an approval of this list is there, and the files were not found as listed",
        ApprovalStanding.ForAnother => "not approved: the approval that is there is for another package",
        ApprovalStanding.Unreadable => $"not approved: '{PackageManifest.Approval}' cannot be read. Delete that file by hand to approve again",
        _ => "",
    };
}
