using System.Buffers.Binary;
using System.Text;
using Patterns.Core.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Package;
using Patterns.Rendering.Media;
using Patterns.Tests;
using SkiaSharp;
using Xunit;

namespace Patterns.Rendering.Tests;

/// <summary>A package has a photograph's pixels as the air opens them and nothing else of its file.</summary>
public sealed class PackagePicturesTests : IDisposable
{
    private const string Canary = "Quillfeather";

    /// <summary>The size, how many bits a channel has, the pixels, the end.</summary>
    private static readonly string[] PixelsAlone = ["IHDR", "sBIT", "IDAT", "IEND"];

    private readonly TempFolder _dir = TempRun.Folder("lt-package-pictures-");

    public void Dispose() => _dir.Dispose();

    private static Dictionary<string, FileMark> Planned(string path) => new(StringComparer.Ordinal) { [path] = FileMark.Of(path) };

    private string Saved(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>A picture of many colours, and with <paramref name="clear"/> every level of cover.</summary>
    private static byte[] Encoded(SKEncodedImageFormat format, bool clear)
    {
        using var bmp = new SKBitmap(new SKImageInfo(256, 256, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        for (var y = 0; y < 256; y++)
        {
            for (var x = 0; x < 256; x++) bmp.SetPixel(x, y, new SKColor((byte)x, (byte)(255 - x), (byte)(x * 7 + y), clear ? (byte)y : (byte)255));
        }
        using var data = bmp.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>What the air draws from.</summary>
    private static byte[] Pixels(string path)
    {
        var image = ImageCache.Get(path);
        Assert.NotNull(image);
        using var pixels = image.PeekPixels();
        Assert.Equal((SKColorType.Bgra8888, SKAlphaType.Premul), (pixels.ColorType, pixels.AlphaType));
        return pixels.GetPixelSpan().ToArray();
    }

    /// <summary>The kinds of a PNG file's parts, in their order.</summary>
    private static List<string> Chunks(ReadOnlySpan<byte> png)
    {
        var kinds = new List<string>();
        for (var at = 8; at < png.Length;)
        {
            kinds.Add(Encoding.ASCII.GetString(png.Slice(at + 4, 4)));
            at += 12 + BinaryPrimitives.ReadInt32BigEndian(png[at..]);
        }
        return kinds;
    }

    private static byte[] Segment(byte kind, byte[] holds)
    {
        var whole = new byte[holds.Length + 4];
        (whole[0], whole[1]) = (0xFF, kind);
        BinaryPrimitives.WriteUInt16BigEndian(whole.AsSpan(2), (ushort)(holds.Length + 2));
        holds.CopyTo(whole, 4);
        return whole;
    }

    /// <summary>
    /// What a telephone writes before a picture: who took it and that it is to be turned, where that was, and in the second part a small
    /// picture of its own. Written by hand, for the drawing library reads such words and writes none.
    /// </summary>
    private static byte[] Exif(byte[] preview)
    {
        var who = Encoding.ASCII.GetBytes(Canary + "\0");
        var tiff = new byte[8 + 2 + 3 * 12 + 4 + 2 + 2 * 12 + 4 + 2 + 2 * 12 + 4 + who.Length];
        void U16(int at, int n) => BinaryPrimitives.WriteUInt16BigEndian(tiff.AsSpan(at), (ushort)n);
        void U32(int at, int n) => BinaryPrimitives.WriteInt32BigEndian(tiff.AsSpan(at), n);
        void Field(int at, int tag, int type, int count, int value)
        {
            U16(at, tag);
            U16(at + 2, type);
            U32(at + 4, count);
            if (type == 3) U16(at + 8, value);
            else U32(at + 8, value);
        }
        const int second = 8 + 2 + 3 * 12 + 4, place = second + 2 + 2 * 12 + 4, words = place + 2 + 2 * 12 + 4;
        Encoding.ASCII.GetBytes("MM").CopyTo(tiff, 0);
        U16(2, 42);
        U32(4, 8);
        U16(8, 3);
        Field(10, 0x0112, 3, 1, 6);                       // turned a quarter
        Field(22, 0x013B, 2, who.Length, words);          // the artist
        Field(34, 0x8825, 4, 1, place);
        U32(46, second);
        U16(second, 2);
        Field(second + 2, 0x0201, 4, 1, tiff.Length);     // the small picture, and its length
        Field(second + 14, 0x0202, 4, 1, preview.Length);
        U16(place, 2);
        Field(place + 2, 0x0001, 2, 2, 0x4E000000);       // N
        Field(place + 14, 0x001D, 2, who.Length, words);
        who.CopyTo(tiff, words);
        return [.. Encoding.ASCII.GetBytes("Exif\0\0"), .. tiff, .. preview];
    }

    private static byte[] Photograph(byte[] jpeg, byte[] preview)
        => [.. jpeg.AsSpan(0, 2), .. Segment(0xE1, Exif(preview)), .. Segment(0xFE, Encoding.ASCII.GetBytes("comment " + Canary)), .. jpeg.AsSpan(2)];

    [Fact]
    public void APhotographGoesAlongAsItsPixelsAlone()
    {
        var preview = Encoded(SKEncodedImageFormat.Jpeg, clear: false);
        var path = Saved(Canary + ".jpg", Photograph(Encoded(SKEncodedImageFormat.Jpeg, clear: false), preview));
        using (var codec = SKCodec.Create(path)) Assert.Equal(SKEncodedOrigin.RightTop, codec.EncodedOrigin);         // the words before the picture are read as such
        var png = PackagePictures.Png(path, Planned(path));
        Assert.Equal(PixelsAlone, Chunks(png).Distinct());
        Assert.Equal(-1, png.AsSpan().IndexOf(Encoding.ASCII.GetBytes(Canary)));
        Assert.Equal(-1, png.AsSpan().IndexOf(preview.AsSpan(0, 64)));
        Assert.Equal(Pixels(path), Pixels(Saved("out.png", png)));
    }

    [Fact]
    public void ASoftEdgeIsTheAirsToTheLastLevel()
    {
        var path = Saved("soft.png", Encoded(SKEncodedImageFormat.Png, clear: true));
        var png = PackagePictures.Png(path, Planned(path));
        Assert.Equal(PixelsAlone, Chunks(png).Distinct());
        Assert.Equal(Pixels(path), Pixels(Saved("out.png", png)));
        Assert.Equal(png, PackagePictures.Png(path, Planned(path)));
    }

    [Fact]
    public void AnotherFileThanThePlansIsRefusedAndNotNamed()
    {
        var path = Saved(Canary + ".png", Encoded(SKEncodedImageFormat.Png, clear: false));
        var planned = Planned(path);
        File.WriteAllBytes(path, Encoded(SKEncodedImageFormat.Png, clear: true));
        Assert.Equal("a picture of the title is not the file it was when the package was begun", Assert.Throws<ExportDrawException>(() => PackagePictures.Png(path, planned)).Message);
        File.Delete(path);
        Assert.Equal("a picture of the title does not open any more", Assert.Throws<ExportDrawException>(() => PackagePictures.Png(path, planned)).Message);
    }
}
