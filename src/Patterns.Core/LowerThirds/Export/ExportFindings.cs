namespace Patterns.Core.LowerThirds.Export;

/// <summary>Why an export is refused, or what the operator reads before it starts.</summary>
public enum ExportMatter
{
    /// <summary>Nobody, no size, a hold missing: the request itself.</summary>
    Request,
    /// <summary>Past one of <see cref="ExportLimits"/>.</summary>
    Limit,
    /// <summary>A path longer than Windows opens.</summary>
    Path,
    /// <summary>What the element shows is the machine's at that moment, and no file can hold it.</summary>
    Live,
    /// <summary>A kind of element nobody has decided an export of.</summary>
    Unknown,
    /// <summary>Words that are lost, cannot be drawn or do not fit.</summary>
    Words,
    /// <summary>Letters past the picture's edge.</summary>
    Edge,
    /// <summary>A box, a bar or a picture past the picture's edge; the letters are inside.</summary>
    Box,
    /// <summary>A picture not chosen, not there or not a picture.</summary>
    Picture,
    /// <summary>The design holds another person's photograph.</summary>
    Photo,
    /// <summary>The design's own picture stands where the person has none.</summary>
    Placeholder,
    /// <summary>The brand kit's logo.</summary>
    Logo,
    /// <summary>Light that adds on the wall and covers in a file.</summary>
    Light,
    /// <summary>A person's name in the set's name, or left out of it.</summary>
    SetName,
    /// <summary>Not enough room on the disk.</summary>
    Disk,
    /// <summary>A title that did not draw whole when it was tried.</summary>
    Draw,
    /// <summary>What is already where the set would go.</summary>
    Place,
    /// <summary>A person's id: one no folder can have, one another has too, or one that holds their name.</summary>
    Id,
    /// <summary>A size drawn in the main layout, for the design has none of that shape.</summary>
    Layout,
    /// <summary>Something of this desk that is no part of the title and would travel, or stays behind.</summary>
    Private,
}

/// <summary>
/// One thing found before a frame is drawn. <paramref name="Person"/> is their number, 0 when it is nobody's.
/// <paramref name="Words"/> are the operator's and may name anybody; <paramref name="Listed"/> are the same thing for the
/// set's own list, which names no person, no design and no file.
/// </summary>
public sealed record ExportFinding(ExportMatter Matter, int Person, string Element, string Words, string Listed = "");

/// <summary>The bounds of one export, all said before it starts.</summary>
public static class ExportLimits
{
    public const int SmallestSide = 16;
    public const int LargestSide = 8192;

    /// <summary>7680x4320: one surface of 133 MB.</summary>
    public const long LargestPixels = 33_177_600;

    public const int Sizes = 8;

    /// <summary>A person's number has four digits.</summary>
    public const int People = 9_999;

    public const long Files = 1_000_000;

    /// <summary>The pictures one person's title is made of, decoded whole: 200 megapixels are 800 MB.</summary>
    public const long PicturePixels = 200_000_000;

    /// <summary>What an export leaves on the disk: the show saves to it too.</summary>
    public const long SpareBytes = 2_000_000_000;

    /// <summary>The room an export asks for over what it is thought to need.</summary>
    public static long Room(long estimatedBytes) => estimatedBytes + estimatedBytes / 4 + SpareBytes;
}

/// <summary>What is past the edge of a picture once the design has come to rest: the side the letters leave by ("" for none), and whether anything else of the element does.</summary>
public readonly record struct EdgeVerdict(string LettersPast, bool BoxPast);

/// <summary>What the plan has to ask of a drawing side. Without <paramref name="Text"/> nothing is known of a name, and the plan is refused.</summary>
/// <param name="Text">How a text would be drawn.</param>
/// <param name="Picture">The size of the picture in this file; null when it does not open as one, whole.</param>
/// <param name="Edge">What of this element of a filled design is past the edge of a picture of this size.</param>
public sealed record ExportProbes(
    Func<TextAsk, TextVerdict>? Text,
    Func<string, ExportSize?> Picture,
    Func<LowerThirdDesign, LowerThirdElement, Model.BrandKit, ExportSize, EdgeVerdict> Edge)
{
    /// <summary>The faces a text is set in, borrowed ones too, each by all that is in it; null for a text one of whose faces cannot be read.</summary>
    public Func<TextAsk, IReadOnlyCollection<string>?>? Faces { get; init; }

    /// <summary>All of the drawing side and the machine that a picture hangs on and no show holds. Without it or <see cref="Faces"/> no output is said to be the same as another.</summary>
    public string Maker { get; init; } = "";

    /// <summary>A hash of all that is in a file, "" for one that does not open.</summary>
    public Func<string, string> Content { get; init; } = ExportHash.OfFile;
}
