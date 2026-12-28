using System.Buffers.Binary;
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

    /// <summary>
    /// As <see cref="SizeOf(string)"/> has it, of a stranger's PNG that was read, and null too for one that holds more than its pixels: a text packed into
    /// a kilobyte opens to megabytes each time the file does, whatever the picture's size, and a file may have thousands. What is written here has none.
    /// </summary>
    /// <param name="file">All of the file.</param>
    /// <param name="most">The most pixels that are opened.</param>
    public static ExportSize? SizeOf(ReadOnlyMemory<byte> file, long most = ExportLimits.PicturePixels)
    {
        if (!IsOnlyPixels(file.Span)) return null;
        using var data = SKData.CreateCopy(file.Span);
        using var codec = SKCodec.Create(data);
        var size = HeaderOf(codec);
        if (size is not { } known || known.Pixels > most) return size;
        using var picture = ImageCache.Decode(data);
        return picture is null ? null : size;
    }

    private const int PngMark = 8, ChunkHead = 8, ChunkEnd = 4;

    /// <summary>Each chunk of the PNG is one the pixels need, up to its end and with nothing behind that.</summary>
    private static bool IsOnlyPixels(ReadOnlySpan<byte> png)
    {
        for (var at = PngMark; png.Length - at >= ChunkHead + ChunkEnd;)
        {
            var kind = png.Slice(at + 4, 4);
            if (!kind.SequenceEqual("IHDR"u8) && !kind.SequenceEqual("PLTE"u8) && !kind.SequenceEqual("tRNS"u8) && !kind.SequenceEqual("sBIT"u8) && !kind.SequenceEqual("IDAT"u8) && !kind.SequenceEqual("IEND"u8)) return false;
            var next = at + (long)ChunkHead + BinaryPrimitives.ReadUInt32BigEndian(png[at..]) + ChunkEnd;
            if (kind.SequenceEqual("IEND"u8)) return next == png.Length;
            if (next > png.Length) return false;
            at = (int)next;
        }
        return false;
    }

    private static ExportSize? HeaderOf(SKCodec? codec) => codec is null ? null : new ExportSize(codec.Info.Width, codec.Info.Height);
}
