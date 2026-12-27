using Patterns.Core.LowerThirds.Export;
using Patterns.Rendering.Media;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// The pictures one person's title is made of, each opened once as the air opens it, held by whoever draws and let go with
/// them. A picture that is not the file the plan opened is said and not drawn on: a set is of one moment. The air's own cache opens a file under the lock every output reads through, so an export never asks it.
/// </summary>
public sealed class ExportPictures(IReadOnlyDictionary<string, FileMark> planned) : IOfflinePictures, IDisposable
{
    private readonly Dictionary<string, SKImage?> _held = new(StringComparer.Ordinal);

    /// <summary>A file that was asked for and did not open, or null. What was drawn since has a hole in it.</summary>
    public string? Missing { get; private set; }

    /// <summary>A file that opened and is another than the plan's by its length or its time, or null.</summary>
    public string? Changed { get; private set; }

    public SKImage? PictureOf(string path)
    {
        if (path.Length == 0) return null;
        if (_held.TryGetValue(path, out var known)) return known;
        var picture = ImageCache.Decode(path);
        if (picture is null) Missing ??= path;
        // looked at once it is open: a file that is still the plan's now is the one that was opened
        else if (!planned.TryGetValue(path, out var mark) || FileMark.Of(path) != mark) Changed ??= path;
        return _held[path] = picture;
    }

    public void Dispose()
    {
        foreach (var picture in _held.Values) picture?.Dispose();
        _held.Clear();
    }

    /// <summary>
    /// The size of the picture in a file, or null when it does not open whole: a file cut short has a good header, and its
    /// last pixels are found missing by opening it as the drawing will. One larger than any export opens is refused for its
    /// size, and no pixel of it is read.
    /// </summary>
    public static ExportSize? SizeOf(string path)
    {
        using var codec = SKCodec.Create(path);
        var size = HeaderOf(codec);
        if (size is not { Pixels: <= ExportLimits.PicturePixels }) return size;
        using var picture = ImageCache.Decode(path);
        return picture is null ? null : size;
    }

    /// <summary>As <see cref="SizeOf(string)"/> has it, of a file that was read.</summary>
    public static ExportSize? SizeOf(ReadOnlyMemory<byte> file)
    {
        using var data = SKData.CreateCopy(file.Span);
        using var codec = SKCodec.Create(data);
        var size = HeaderOf(codec);
        if (size is not { Pixels: <= ExportLimits.PicturePixels }) return size;
        using var picture = ImageCache.Decode(data);
        return picture is null ? null : size;
    }

    private static ExportSize? HeaderOf(SKCodec? codec) => codec is null ? null : new ExportSize(codec.Info.Width, codec.Info.Height);
}
