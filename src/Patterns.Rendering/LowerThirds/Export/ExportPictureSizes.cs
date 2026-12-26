using Patterns.Core.LowerThirds.Export;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// The sizes of the pictures plans have opened and a hash of what is in them, by the file as it was: a plan made again because
/// a box was typed in does not open every photograph again. A file written since is opened again. One user at a time.
/// </summary>
public sealed class ExportPictureSizes
{
    private readonly Dictionary<string, (FileMark File, ExportSize? Size)> _known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (FileMark File, string Hash)> _contents = new(StringComparer.Ordinal);

    /// <summary>As <see cref="ExportPictures.SizeOf"/> has it.</summary>
    public ExportSize? Of(string path)
    {
        var file = FileMark.Of(path);
        if (_known.TryGetValue(path, out var known) && known.File == file) return known.Size;
        var size = ExportPictures.SizeOf(path);
        _known[path] = (file, size);
        return size;
    }

    /// <summary>As <see cref="ExportHash.OfFile"/> has it, unless a file of the same length and time was read before: good for a look, and never what a run goes by.</summary>
    public string ContentOf(string path)
    {
        var file = FileMark.Of(path);
        if (_contents.TryGetValue(path, out var known) && known.File == file) return known.Hash;
        var hash = ExportHash.OfFile(path);
        _contents[path] = (file, hash);
        return hash;
    }
}
