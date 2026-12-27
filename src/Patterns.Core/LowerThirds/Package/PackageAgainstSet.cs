using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// The manifest beside the list the set has of itself. A program plays by the one and a person reads the other, so a package in which
/// they differ, in how it plays, in who is in it or in a single file, is refused whole: nobody can say which of them is right.
/// </summary>
internal static class PackageAgainstSet
{
    public static readonly PackageRefusal NoList = Other("media.list", "it is no list this version of a package may have");

    private static PackageRefusal Other(string at, string words) => PackageRefusal.Of(PackageRefusal.Disagrees, at, 0, words);

    /// <param name="list">The bytes of the set's own list, found to be those the manifest names.</param>
    public static PackageRefusal? Trouble(PackageManifest manifest, ReadOnlyMemory<byte> list, CancellationToken stop)
    {
        if (ExportMarker.Told(list, PackageLimits.ListTokens(manifest.Files.Count), stop) is not { } set) return NoList;
        var media = manifest.Media;
        const string another = "the set's own list says another";
        if (media.Still != set.Still) return Other("media.as", another);
        // a still's list says the rate its moment was counted in, which plays nothing
        if (media.Rate is { } rate && rate.ToString() != set.Rate) return Other("media.rate", another);
        if (media.Frames != set.Frames) return Other("media.frames", another);
        if ((media.Hold?.First, media.Hold?.Out) != (set.FirstHold, set.FirstOut)) return Other("media.hold", another);
        if (!media.Outputs.Select(o => o.Size.ToString()).Distinct().SequenceEqual(set.Sizes)) return Other("media.outputs", "the set's own list has other sizes, or in another order");
        if (!media.Outputs.Select(o => o.Person).Distinct().SequenceEqual(set.People)) return Other("media.outputs", "the set's own list has other people, or in another order");
        if (media.Outputs.Count != set.Record.Outputs.Count || media.Outputs.Any(o => !set.Record.Outputs.ContainsKey($"{o.Person}/{o.Size}"))) return Other("media.outputs", "the set's own list has others");

        var below = PackageMedia.Folder + "/";
        var ours = manifest.Files.Where(f => f.Path.StartsWith(below, StringComparison.Ordinal) && f.Path != PackageMedia.List).ToList();
        return ours.Count == set.Record.Files.Count && ours.All(f => set.Record.Files.TryGetValue(f.Path[below.Length..], out var size) && size == f.Size)
            ? null : Other("files", $"those in '{below}' are not those of the set's own list, by name and size");
    }
}
