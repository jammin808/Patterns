using System.Globalization;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// Where nothing may be made: in a package, which is never changed once it has its name, and for a package in a set too, which one more file
/// makes somebody else's. Every folder above is looked at, by where it really is and not by the way that was typed.
/// </summary>
public static class PackagePlace
{
    /// <summary>More folders than any path has, with links that lead to each other among them.</summary>
    private const int Steps = 512;

    /// <summary>Why a set or anything else cannot be made in this folder; null when no package is above it.</summary>
    public static string? InAPackage(string folder)
        => Holding(folder, PackageManifest.Name, PackageManifest.Begin) is { } at ? $"'{Path.GetFileName(at)}' is a package, and nothing in a package is ever changed: choose a folder outside it" : null;

    /// <summary>Why a package cannot be made in this folder; null when neither a package nor a set is above it.</summary>
    public static string? Against(string folder) => InAPackage(folder)
        ?? (Holding(folder, ExportMarker.Name, ExportMarker.Begin) is { } at ? $"'{Path.GetFileName(at)}' is a set of titles, and a package in it would be taken for a part of it: choose a folder outside it" : null);

    /// <summary>The folder, or the nearest above it, that one of these files is in.</summary>
    private static string? Holding(string folder, params string[] files)
    {
        var at = folder;
        for (var n = 0; n < Steps && !string.IsNullOrEmpty(at); n++)
        {
            if (Array.Exists(files, f => File.Exists(Path.Combine(at, f)))) return at;
            var link = Directory.Exists(at) ? new DirectoryInfo(at).ResolveLinkTarget(returnFinalTarget: true) : null;
            at = Path.GetDirectoryName(link?.FullName ?? at);
        }
        return null;
    }

    /// <summary>"Clean-r003".</summary>
    public static string NameOf(string set, int release) => string.Create(CultureInfo.InvariantCulture, $"{set}-r{release:000}");

    /// <summary>
    /// The releases of a set that are in a folder, by their number, each with what is there under it. Without regard to case: "Clean-r001" and
    /// "clean-r001" are one folder on Windows and two elsewhere. A larger number than a release has, a date after an r, is no release.
    /// </summary>
    public static SortedDictionary<int, string> Releases(string folder, string set)
    {
        var found = new SortedDictionary<int, string>();
        if (!Directory.Exists(folder)) return found;
        var head = set + "-r";
        foreach (var at in new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(i => i.Name).Where(n => n.StartsWith(head, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            var number = at[head.Length..];
            if (number.Length > 0 && number.All(char.IsAsciiDigit) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var release) && release is >= 1 and <= PackageLimits.Releases) found.TryAdd(release, at);
        }
        return found;
    }

    /// <summary>The release after all that are there; null where there is none.</summary>
    public static int? Next(SortedDictionary<int, string> there) => there.Count == 0 ? 1 : there.Keys.Max() is < PackageLimits.Releases and var last ? last + 1 : null;

    /// <summary>What stops a release that is not named when there is none after all that are there.</summary>
    public static string Last(SortedDictionary<int, string> there)
        => $"'{there[PackageLimits.Releases]}' is there, and no release has a larger number: name one that is free, or choose another folder";

    /// <summary>Why this release cannot be made, or null: one that is there is never replaced.</summary>
    public static string? Taken(SortedDictionary<int, string> there, int release)
        => there.TryGetValue(release, out var at)
            ? string.Create(CultureInfo.InvariantCulture, $"release {release} is there already, in '{at}', and a release is never replaced: ") + (Next(there) is { } next ? string.Create(CultureInfo.InvariantCulture, $"the next is {next}") : Last(there)) : null;
}
