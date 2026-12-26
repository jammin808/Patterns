using System.Globalization;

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

    internal static bool TryTime(string words, out DateTime at)
        => DateTime.TryParseExact(words, Clock, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out at);
}
