using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What stands beside a package that says somebody approved it.</summary>
public enum ApprovalStanding
{
    /// <summary>Nothing.</summary>
    None,
    /// <summary>It names this package, and every byte of the package was just read and is as listed.</summary>
    Approved,
    /// <summary>It names this package, whose files were not all read, or are not as listed: it approves nothing that was seen here.</summary>
    Unproved,
    /// <summary>It names a manifest of other bytes.</summary>
    ForAnother,
    /// <summary>A file of that name that is no whole approval.</summary>
    Unreadable,
}

/// <summary>What became of an approval: the check with it in it, or null and why not. The words may say what a disk said, and are for the desk alone.</summary>
public sealed record PackageApproved(PackageChecked? Check, string Why);

/// <summary>
/// Somebody's name for these exact files: the hash of the manifest, who, and when. A note and not a signature: it does not prove
/// who wrote it. It lies beside the manifest, so that approving a package leaves the package's bytes as they are.
/// </summary>
public sealed record PackageApproval(string Package, string By, DateTime At)
{
    /// <summary>The longest approval there is, in bytes.</summary>
    public const int Longest = 4096;

    /// <summary>The longest name in one, in UTF-16 units.</summary>
    public const int LongestName = 80;

    internal const string Kind = "patterns package approval";

    /// <summary>The one form of its time: UTC, whole seconds.</summary>
    internal const string Clock = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>What an approval's bytes say; null where they are no whole one. Never throws for what is in them.</summary>
    public static PackageApproval? Read(ReadOnlySpan<byte> bytes) => new PackageManifestReader().Approval(bytes);

    /// <summary>
    /// Writes somebody's name beside a package, once. <paramref name="seen"/> is a check that read every byte of this folder; the manifest is
    /// read again here, and the approval is refused when it is another by now, or when a name or a size no longer agrees. An approval that is
    /// there is never written over. Never throws for what a disk can do.
    /// </summary>
    public static PackageApproved Give(string folder, PackageChecked? seen, string? by, DateTime utcNow, ExportDisk? disk = null)
    {
        disk ??= ExportDisk.Real;
        if (Trouble(by) is { } trouble) return new(null, trouble);
        if (seen is not { State: PackageState.Valid }) return new(null, "not approved: check the package first, every byte of it");
        var now = PackageCheck.Quick(folder, disk);
        if (now.State == PackageState.Unread) return new(null, $"not approved: the disk did not give {now.Unread}");
        if (now.Hash != seen.Hash) return new(null, "not approved: it is another package than the one that was checked. Check it again");
        if (now.State != PackageState.Complete) return new(null, "not approved: its files are not as listed any more. Check it again");
        if (now.Standing != ApprovalStanding.None) return new(null, Taken(now));
        var approval = new PackageApproval(now.Hash, by!.Trim(), new DateTime(utcNow.Ticks - utcNow.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc));
        var path = Path.Combine(folder, PackageManifest.Approval);
        try
        {
            disk.Write(path, approval.Written());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // somebody's approval that came between the look and the write is theirs; what this one left half written says nothing and is no approval
            var left = PackageCheck.Quick(folder, disk);
            if (left.Standing is ApprovalStanding.Unproved or ApprovalStanding.ForAnother) return new(null, Taken(left));
            var why = ex is UnauthorizedAccessException ? "nothing may be written in this folder" : ExportDisk.IsFull((IOException)ex) ? "the disk is full" : "the disk did not take the file";
            return new(null, $"not approved: {why}" + (left.Standing == ApprovalStanding.Unreadable ? $". Delete '{PackageManifest.Approval}' by hand to approve again" : ""));
        }
        return new(seen with { Standing = ApprovalStanding.Approved, Approval = approval }, "");
    }

    /// <summary>Why this is no name to approve with, or null.</summary>
    public static string? Trouble(string? by)
    {
        var name = by?.Trim() ?? "";
        if (name.Length == 0) return "type your name to approve";
        if (name.Length > LongestName) return string.Create(CultureInfo.InvariantCulture, $"a name here is at most {LongestName} characters");
        return name.Any(c => char.IsControl(c) || ExportNames.Turns(c)) || name.EnumerateRunes().Any(r => r == System.Text.Rune.ReplacementChar) ? "the name has a mark in it that cannot be shown" : null;
    }

    private static string Taken(PackageChecked c) => c.Standing switch
    {
        ApprovalStanding.Unreadable => PackageWords.OfApproval(c),
        ApprovalStanding.ForAnother => $"not approved: an approval of another package is there, and none is written over. Delete '{PackageManifest.Approval}' by hand to approve again",
        _ => "it has an approval already, and none is written over",
    };

    private byte[] Written()
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("kind", Kind);
            json.WriteNumber("version", 1);
            json.WriteString("package", Package);
            json.WriteString("by", By);
            json.WriteString("at", At.ToString(Clock, CultureInfo.InvariantCulture));
            json.WriteEndObject();
        }
        bytes.WriteByte((byte)'\n');
        return bytes.ToArray();
    }

    internal static bool TryTime(string words, out DateTime at)
        => DateTime.TryParseExact(words, Clock, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);
}
