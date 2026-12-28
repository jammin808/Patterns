using System.Globalization;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Rendering.LowerThirds.Export;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Package;

/// <summary>
/// The pages somebody looks at to say yes: a cell for each person at each size with the title as it stands, read from the very files of the
/// package and drawn from nothing else. What is approved is then what plays. Whoever is held back is on no page, and every page counts them.
/// </summary>
public static class ContactSheet
{
    public const int Width = 1920;

    private const int Columns = 4;
    private const int Margin = 24;
    private const int CellWidth = (Width - Margin * (Columns + 1)) / Columns;

    /// <summary>The shape of most pictures: one of another shape is as large as it can be in the same box.</summary>
    private const int CellHeight = CellWidth * 9 / 16;
    private const int Label = 36;
    private const int Foot = 64;

    private static readonly SKColor Page = new(0x20, 0x22, 0x26);

    /// <summary>Neither the white letters nor a dark plate is lost on it.</summary>
    public static readonly SKColor Grey = new(0x80, 0x80, 0x80);

    private static readonly SKColor Words = new(0xF0, 0xF0, 0xF0);

    /// <summary>Every page, one after the other, and what the manifest says of them.</summary>
    /// <param name="media">What the package plays.</param>
    /// <param name="heldBack">The set's words for whoever is held back.</param>
    /// <param name="called">The set's name.</param>
    /// <param name="release">The package's release.</param>
    /// <param name="file">A file of the package by its path in it, as it lies on the disk.</param>
    /// <param name="into">Where the pages go.</param>
    /// <param name="beforePicture">Called before each picture is read, and may hold it there or stop it by throwing.</param>
    public static PackageSheet Write(PackageMedia media, IReadOnlySet<string> heldBack, string called, int release, Func<string, byte[]> file, IExportFiles into, Action? beforePicture = null)
    {
        var pages = PackageSheets.Pages(media, heldBack);
        var everybody = media.Outputs.Select(o => o.Person).Distinct().ToList();
        var away = everybody.Count(heldBack.Contains);
        using var paints = new PaintCache();
        for (var n = 0; n < pages.Count; n++)
        {
            var foot = PackageSheets.Foot(called, release, away);
            into.Write(PackageSheets.PageOf(n + 1), Drawn(paints, media, pages[n], foot, pages.Count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $"Page {n + 1} of {pages.Count}"), file, beforePicture));
        }
        return new PackageSheet(Enumerable.Range(1, pages.Count).Select(PackageSheets.PageOf).ToList(), everybody.Count - away, away);
    }

    /// <summary>Where the picture of a cell is on its page, from the cell's place and the picture's own shape.</summary>
    public static SKRectI PlaceOf(int cell, ExportSize size)
    {
        var box = SKRect.Create(Margin + cell % Columns * (CellWidth + Margin), Margin + cell / Columns * (CellHeight + Label + Margin), CellWidth, CellHeight);
        return SKRectI.Round(box.AspectFit(new SKSize(size.Width, size.Height)));
    }

    private static byte[] Drawn(PaintCache paints, PackageMedia media, IReadOnlyList<PackageOutput> cells, string foot, string page, Func<string, byte[]> file, Action? beforePicture)
    {
        var rows = Math.Max(1, (cells.Count + Columns - 1) / Columns);
        var height = Margin + rows * (CellHeight + Label + Margin) + Foot;
        using var surface = SKSurface.Create(new SKImageInfo(Width, height, SKColorType.Bgra8888, SKAlphaType.Premul)) ?? throw new ExportDrawException("there is not the memory for a contact sheet");
        var canvas = surface.Canvas;
        canvas.Clear(Page);
        for (var i = 0; i < cells.Count; i++)
        {
            beforePicture?.Invoke();
            var place = PlaceOf(i, cells[i].Size);
            canvas.DrawRect(place, paints.Fill(Grey));
            using (var picture = Opened(file(media.PictureOf(cells[i], PackageSheets.FrameOf(media))), cells[i]))
            {
                // averaged over all it covers and with the colour already times its cover: a clear pixel is black, and has no say
                canvas.DrawImage(picture, place, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
            var box = PlaceOf(i, new ExportSize(16, 9));
            Text(paints, canvas, $"{cells[i].Person}   {cells[i].Size}", box.Left, box.Bottom + 26, 20, SKTextAlign.Left, CellWidth);
        }
        var baseline = height - 26f;
        Text(paints, canvas, foot, Margin, baseline, 24, SKTextAlign.Left, Width - 2 * Margin - 220);
        if (page.Length > 0) Text(paints, canvas, page, Width - Margin, baseline, 24, SKTextAlign.Right, 200);
        canvas.Flush();
        using var image = surface.Snapshot();
        return ExportCanvas.Png(image);
    }

    private static void Text(PaintCache paints, SKCanvas canvas, string words, float x, float baseline, float size, SKTextAlign align, float width)
    {
        var font = paints.FontFor("", bold: false);
        font.Size = size;
        var over = paints.WidthOf(words, font);
        if (over > width) font.Size = size * width / over;
        paints.DrawLine(canvas, paints.Line(words, font), x, baseline, align, paints.Text(Words));
    }

    /// <summary>A picture of the package, premultiplied as every surface has it, and of the size its folder says.</summary>
    private static SKImage Opened(byte[] png, PackageOutput of)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data);
        if (codec is null || (codec.Info.Width, codec.Info.Height) != (of.Size.Width, of.Size.Height)) throw new ExportDrawException($"a picture of {of.Person} at {of.Size} is no picture of that size");
        using var pixels = new SKBitmap(new SKImageInfo(of.Size.Width, of.Size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success) throw new ExportDrawException($"a picture of {of.Person} at {of.Size} does not open whole");
        pixels.SetImmutable();
        return SKImage.FromBitmap(pixels);
    }
}
