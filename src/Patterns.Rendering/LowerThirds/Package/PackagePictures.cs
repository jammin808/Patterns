using Patterns.Core.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Export;

namespace Patterns.Rendering.LowerThirds.Package;

/// <summary>
/// The pictures of a package's titles: the pixels of a file as the air opens it, in a PNG that holds nothing but them. Where and when a
/// photograph was taken, with what, by whom, and the small preview of what it was before it was cropped stay in the file it came from.
/// </summary>
public static class PackagePictures
{
    /// <summary>One file's picture. The file is held to what the plan opened: another one there now is somebody else's face.</summary>
    /// <param name="path">A file the plan's titles show.</param>
    /// <param name="planned">The plan's own look at its pictures.</param>
    public static byte[] Png(string path, IReadOnlyDictionary<string, FileMark> planned)
    {
        using var held = new ExportPictures(planned);
        var picture = held.PictureOf(path);
        if (picture is null) throw new ExportDrawException("a picture of the title does not open any more");
        if (held.Changed is not null) throw new ExportDrawException("a picture of the title is not the file it was when the package was begun");
        return ExportCanvas.Png(picture);
    }
}
