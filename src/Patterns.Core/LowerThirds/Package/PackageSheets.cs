using System.Globalization;
using System.Text;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// Which picture of whom is where on the contact sheet, and what stands under it all. The sheet is the one part of a package that is made to
/// be shown round: whoever is held back is on it in no way but in the count.
/// </summary>
public static class PackageSheets
{
    public const string Folder = "sheet";

    /// <summary>The pictures of one page.</summary>
    public const int Cells = 24;

    public static string PageOf(int number) => string.Create(CultureInfo.InvariantCulture, $"{Folder}/sheet-{number:000}.png");

    /// <summary>The outputs on each page, in the set's order; one page with nothing on it when everybody is held back.</summary>
    /// <param name="media">What the package plays.</param>
    /// <param name="heldBack">The set's words for whoever is held back.</param>
    public static IReadOnlyList<IReadOnlyList<PackageOutput>> Pages(PackageMedia media, IReadOnlySet<string> heldBack)
    {
        var pages = media.Outputs.Where(o => !heldBack.Contains(o.Person)).Chunk(Cells).ToList();
        return pages.Count > 0 ? pages : [[]];
    }

    /// <summary>The people of a set who are held back, by the set's words for them. A person's number is their place in the list that was asked for, which has people who are not in the set.</summary>
    public static IReadOnlySet<string> HeldBack(ExportPlan plan, ExportRequest asked)
        => plan.People.Where(p => asked.People[p.Number - 1].HoldBack).Select(p => p.Folder).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The frame a cell shows: the first that stands still. A hold too short for a frame of its own has none, and then it is the last before the way
    /// out, where the title is as whole as it gets, or the last there is.
    /// </summary>
    public static int FrameOf(PackageMedia media) => media.Hold switch
    {
        { First: { } first } => first,
        { Out: { } leaves } => Math.Max(0, leaves - 1),
        _ => media.Frames - 1,
    };

    /// <summary>What a page says of itself: which package, and that somebody is not on it. Who is for the desk to say, to whoever approves.</summary>
    public static string Foot(string called, int release, int heldBack) => string.Create(CultureInfo.InvariantCulture, $"{called}, release {release}.")
        + (heldBack == 0 ? "" : $" {ExportWords.Of(heldBack, "person is", "people are")} held back and not shown here.");
}

/// <summary>What stands in a package for somebody who has neither Patterns nor PlayMap.</summary>
public static class PackageReadMe
{
    public const string Name = "read-me.txt";

    /// <summary>In plain words, with nobody's name in them and no path of anybody's computer.</summary>
    public static byte[] Of(PackageMedia media, string called, int release)
    {
        var plays = media.Rate is { } rate
            ? $"          They play at {rate} frames a second, {ExportWords.Of(media.Frames, "frame", "frames")} a title, numbered from 00000."
            : "          Each title is one still picture.";
        string[] lines =
        [
            string.Create(CultureInfo.InvariantCulture, $"Titles for the screen: {called}, release {release}"),
            "",
            "CONFIDENTIAL. The names and the faces of real people are in here, of those held back from",
            "the contact sheet too. Only the folder 'sheet' is made to be shown round.",
            "",
            $"{PackageMedia.Folder}     The titles: one folder a person, in it one a size, in it PNG pictures.",
            plays,
            "          What is clear in them is clear: 8 bits a channel, straight alpha, sRGB.",
            $"{PackageSheets.Folder}     The contact sheet: how each title looks while it stands.",
            "desk      The same titles for another Patterns, to put on a screen live.",
            "",
            "Fonts are named in the list of this package and not included.",
            $"The list is '{PackageManifest.Name}'. It knows every file by its content: one that is changed, added",
            "or taken away breaks the approval. Do not edit anything here: ask for the next release.",
        ];
        return Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n");
    }
}
