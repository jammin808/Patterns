using System.Globalization;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What a package may be at the most. More is refused before a copy of it begins.</summary>
public static class PackageLimits
{
    public const int Files = 250_000;

    /// <summary>The longest manifest, in bytes.</summary>
    public const int Manifest = 128 * 1024 * 1024;

    /// <summary>The longest titles, in bytes.</summary>
    public const int Titles = 16 * 1024 * 1024;

    /// <summary>The largest picture of the titles, in bytes.</summary>
    public const int TitlePicture = 256 * 1024 * 1024;

    /// <summary>How deep a manifest's objects and lists go.</summary>
    public const int Depth = 8;

    /// <summary>The largest whole number every reader of JSON has exactly: 2^53 - 1.</summary>
    public const long Number = 9_007_199_254_740_991;

    public const int Releases = 99_999;

    /// <summary>Five digits is what the pictures' names hold: with six their order by name is no longer their order in time.</summary>
    public const int Frames = 99_999;

    /// <summary>The longest text that is not a path, in UTF-16 units.</summary>
    public const int Text = 1_000;

    /// <summary>The most notes, and the most faces.</summary>
    public const int Rows = 10_000;

    /// <summary>The most fields one object has, those this Patterns does not know with them.</summary>
    public const int Fields = 10_000;

    /// <summary>The most unknown fields a reading names.</summary>
    public const int Unknown = 20;

    internal const int Bits = 8;

    /// <summary>The one form a picture has in this version, and what each word is of. Clear pixels are black.</summary>
    internal static readonly (string Field, string Value)[] Picture = { ("format", "png"), ("alpha", "straight"), ("clear", "black"), ("colour", "srgb"), ("scan", "progressive") };

    internal static readonly string FilesWords = string.Create(CultureInfo.InvariantCulture, $"more than {Files} files: package fewer people or sizes");
}
