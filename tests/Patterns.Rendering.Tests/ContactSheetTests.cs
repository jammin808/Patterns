using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Rendering.LowerThirds.Package;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The contact sheet shows the files of the package and no other picture, in the set's order, and of whoever is held back nothing but
/// that there is somebody.
/// </summary>
public sealed class ContactSheetTests
{
    private static readonly HashSet<string> Nobody = new(StringComparer.Ordinal);
    private static readonly ExportSize Wide = new(64, 36);
    private static readonly ExportSize Square = new(36, 36);
    private static readonly PackageHold Hold = new(2, 4);

    /// <summary>The files of a package in memory: what was asked for, and the pages.</summary>
    private sealed class Pack : IExportFiles
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = new();

        public List<string> Pages { get; } = new();

        public byte[] File(string path)
        {
            Asked.Add(path);
            return Files[path];
        }

        public void Write(string path, ReadOnlySpan<byte> bytes)
        {
            Pages.Add(path);
            Files[path] = bytes.ToArray();
        }

        public SKBitmap Page(int n) => SKBitmap.Decode(Files[Pages[n]]);
    }

    private static PackageMedia Media(IEnumerable<string> people, params ExportSize[] sizes)
        => new(Still: false, new ExportRate(50, 1), 6, Hold, people.SelectMany(p => sizes.Select(s => new PackageOutput(p, s))).ToList());

    private static byte[] Filled(ExportSize size, SKColor color, Action<SKCanvas>? also = null)
    {
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(color);
        also?.Invoke(surface.Canvas);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A colour of its own for each cell, none of them near the page's or another's.</summary>
    private static SKColor Of(int n) => new((byte)(n * 37 % 200), (byte)(200 - n * 53 % 200), (byte)(n * 91 % 150));

    /// <summary>A package whose every picture of the hold is one colour, by its place in the set; the other frames are not there to be asked for.</summary>
    private static Pack Packed(PackageMedia media)
    {
        var pack = new Pack();
        for (var i = 0; i < media.Outputs.Count; i++) pack.Files[media.PictureOf(media.Outputs[i], 2)] = Filled(media.Outputs[i].Size, Of(i));
        return pack;
    }

    private static PackageSheet Sheet(PackageMedia media, Pack pack, IReadOnlySet<string>? heldBack = null) => ContactSheet.Write(media, heldBack ?? Nobody, "clean", 3, pack.File, pack);

    private static SKColor Middle(SKBitmap page, int cell, ExportSize size)
    {
        var place = ContactSheet.PlaceOf(cell, size);
        return page.GetPixel(place.MidX, place.MidY);
    }

    /// <summary>The words at the foot of a page, as pixels, without the page's number.</summary>
    private static byte[] Foot(SKBitmap page)
    {
        using var strip = new SKBitmap(1600, 60);
        Assert.True(page.ExtractSubset(strip, SKRectI.Create(0, page.Height - 60, 1600, 60)));
        using var copy = strip.Copy();
        return copy.Bytes;
    }

    [Fact]
    public void EveryPersonAtEverySizeIsACellInTheSetsOrder()
    {
        var media = Media(["id-7", "p0002", "p0003"], Wide, Square);
        var pack = Packed(media);
        var sheet = Sheet(media, pack);
        Assert.Equal(("sheet/sheet-001.png", 3, 0), (Assert.Single(sheet.Pages), sheet.Shown, sheet.HeldBack));
        Assert.Equal(sheet.Pages, pack.Pages);
        using var page = pack.Page(0);
        Assert.Equal(ContactSheet.Width, page.Width);
        for (var i = 0; i < 6; i++) Assert.Equal(Of(i), Middle(page, i, media.Outputs[i].Size));
        // the first that stands still, and no other
        Assert.Equal(media.Outputs.Select(o => media.PictureOf(o, 2)), pack.Asked);
        Assert.Equal("media/id-7/64x36/id-7_64x36_00002.png", pack.Asked[0]);
    }

    [Fact]
    public void AStillAndAHoldTooShortForAFrameHaveAPictureToo()
    {
        var one = new PackageOutput("p0001", Wide);
        PackageMedia With(PackageHold? hold) => new(hold is null, hold is null ? null : new ExportRate(50, 1), hold is null ? 1 : 6, hold, [one]);
        Assert.Equal([2, 3, 0, 5, 0], new[] { new PackageHold(2, 4), new PackageHold(null, 4), new PackageHold(null, 0), new PackageHold(null, null), null }.Select(h => PackageSheets.FrameOf(With(h))));
        Assert.Equal(5, PackageSheets.FrameOf(With(new PackageHold(0, 1)) with { Hold = null }));
        var still = With(null);
        var pack = new Pack { Files = { ["media/p0001/64x36/p0001_64x36.png"] = Filled(Wide, Of(1)) } };
        Sheet(still, pack);
        using var page = pack.Page(0);
        Assert.Equal(Of(1), Middle(page, 0, Wide));
    }

    /// <summary>Red is the held back person's alone: no pixel of any page is near it, and their picture is not even opened.</summary>
    [Fact]
    public void NothingOfWhoeverIsHeldBackIsOnAnyPage()
    {
        var media = Media(["p0001", "id-winner", "p0003"], Wide, Square);
        var pack = Packed(media);
        foreach (var o in media.Outputs.Where(o => o.Person == "id-winner")) pack.Files[media.PictureOf(o, 2)] = Filled(o.Size, new SKColor(255, 0, 0));
        var sheet = Sheet(media, pack, new HashSet<string> { "id-winner" });
        Assert.Equal((2, 1), (sheet.Shown, sheet.HeldBack));
        Assert.DoesNotContain(pack.Asked, p => p.Contains("winner", StringComparison.Ordinal));
        using var page = pack.Page(0);
        Assert.DoesNotContain(page.Pixels, c => c.Red > 150 && c.Green < 100 && c.Blue < 100);
        Assert.Equal([Of(0), Of(1), Of(4), Of(5)], new[] { Wide, Square, Wide, Square }.Select((size, i) => Middle(page, i, size)));

        // and the words do not say who: with another one held back they are the same, with nobody they are others
        var other = Packed(media);
        Sheet(media, other, new HashSet<string> { "p0003" });
        using var others = other.Page(0);
        Assert.Equal(Foot(page), Foot(others));
        var all = Packed(media);
        Sheet(media, all);
        using var everybody = all.Page(0);
        Assert.NotEqual(Foot(page), Foot(everybody));
    }

    [Fact]
    public void TwentyFiveCellsAreTwoPagesAndEachCountsWhoIsNotThere()
    {
        var media = Media(Enumerable.Range(1, 26).Select(n => $"p{n:0000}"), Wide);
        var pack = Packed(media);
        var sheet = Sheet(media, pack, new HashSet<string> { "p0001" });
        Assert.Equal(["sheet/sheet-001.png", "sheet/sheet-002.png"], sheet.Pages);
        Assert.Equal((25, 1), (sheet.Shown, sheet.HeldBack));
        using var first = pack.Page(0);
        using var second = pack.Page(1);
        Assert.Equal(Of(24), Middle(first, 23, Wide));
        Assert.Equal(Of(25), Middle(second, 0, Wide));
        Assert.True(second.Height < first.Height / 3);
        Assert.Equal(Foot(first), Foot(second));
        // a whole page is one page
        Assert.Equal(["sheet/sheet-001.png"], Sheet(media, Packed(media), new HashSet<string> { "p0001", "p0002" }).Pages);
    }

    [Fact]
    public void WhenEverybodyIsHeldBackOnePageSaysSo()
    {
        var media = Media(["p0001", "p0002"], Wide);
        var pack = Packed(media);
        var sheet = Sheet(media, pack, new HashSet<string> { "p0001", "p0002" });
        Assert.Equal(("sheet/sheet-001.png", 0, 2), (Assert.Single(sheet.Pages), sheet.Shown, sheet.HeldBack));
        Assert.Empty(pack.Asked);
        using var page = pack.Page(0);
        Assert.True(page.Pixels.Distinct().Take(3).Count() > 2);       // words
        Assert.DoesNotContain(ContactSheet.Grey, page.Pixels);         // and no cell
    }

    [Fact]
    public void ASquareAndATallTitleKeepTheirShape()
    {
        ExportSize[] sizes = [new(3072, 3072), new(1080, 1920), new(1920, 1080)];
        var media = Media(["p0001"], sizes);
        var pack = Packed(media);
        Sheet(media, pack);
        using var page = pack.Page(0);
        for (var i = 0; i < sizes.Length; i++)
        {
            var place = ContactSheet.PlaceOf(i, sizes[i]);
            Assert.InRange((double)place.Width / place.Height, sizes[i].Width / (double)sizes[i].Height * 0.99, sizes[i].Width / (double)sizes[i].Height * 1.01);
            foreach (var (x, y) in new[] { (place.Left + 1, place.Top + 1), (place.Right - 2, place.Bottom - 2) }) Assert.Equal(Of(i), page.GetPixel(x, y));
            Assert.NotEqual(Of(i), page.GetPixel(place.Left - 2, place.MidY));
            Assert.NotEqual(Of(i), page.GetPixel(place.Right + 1, place.MidY));
        }
    }

    /// <summary>White that ends in nothing: a file has black under its clear pixels, and scaled with that black it would have a dark rim.</summary>
    [Fact]
    public void ASoftEdgeIsScaledWithNoDarkRim()
    {
        var size = new ExportSize(1920, 1080);
        var media = Media(["p0001"], size);
        // each second row white, so every pixel of the sheet is half white; on the right a white block with an edge
        var pack = new Pack
        {
            Files =
            {
                [media.PictureOf(media.Outputs[0], 2)] = Filled(size, SKColors.Transparent, canvas =>
                {
                    using var white = new SKPaint { Color = SKColors.White };
                    for (var y = 0; y < size.Height; y += 2) canvas.DrawRect(0, y, 900, 1, white);
                    canvas.DrawRect(1201, 0, 401, size.Height, white);
                }),
            },
        };
        Sheet(media, pack);
        using var page = pack.Page(0);
        var place = ContactSheet.PlaceOf(0, size);
        var half = page.GetPixel(place.Left + place.Width / 4, place.MidY);
        Assert.InRange(half.Red, 185, 197);                      // (255 + 128) / 2
        for (var x = place.Left; x < place.Right; x++) Assert.True(page.GetPixel(x, place.MidY).Red >= ContactSheet.Grey.Red - 1, $"{x} is {page.GetPixel(x, place.MidY)}");
        Assert.Equal(ContactSheet.Grey, page.GetPixel(place.Right - 5, place.MidY));
    }

    /// <summary>What is looked at is what plays: a picture somebody retouched in the package is on the sheet as it now is.</summary>
    [Fact]
    public void TheCellIsTheFilesOwnPicture()
    {
        var media = Media(["p0001"], Wide);
        var pack = Packed(media);
        Sheet(media, pack);
        var before = pack.Files[pack.Pages[0]];
        pack.Files[media.PictureOf(media.Outputs[0], 2)] = Filled(Wide, new SKColor(10, 20, 200));
        Sheet(media, pack);
        Assert.NotEqual(before, pack.Files[pack.Pages[1]]);
        using var page = pack.Page(1);
        Assert.Equal(new SKColor(10, 20, 200), Middle(page, 0, Wide));
        // the same package twice is the same page
        Sheet(media, pack);
        Assert.Equal(pack.Files[pack.Pages[1]], pack.Files[pack.Pages[2]]);
    }

    [Fact]
    public void APictureThatIsCutShortOrOfAnotherSizeStopsIt()
    {
        var media = Media(["p0001"], Wide);
        var path = media.PictureOf(media.Outputs[0], 2);
        var pack = Packed(media);
        pack.Files[path] = pack.Files[path][..^40];
        Assert.Equal("a picture of p0001 at 64x36 does not open whole", Assert.Throws<ExportDrawException>(() => Sheet(media, pack)).Message);
        pack.Files[path] = Filled(Square, Of(1));
        Assert.Equal("a picture of p0001 at 64x36 is no picture of that size", Assert.Throws<ExportDrawException>(() => Sheet(media, pack)).Message);
        pack.Files[path] = [1, 2, 3];
        Assert.Throws<ExportDrawException>(() => Sheet(media, pack));
        Assert.Empty(pack.Pages);
    }

    [Fact]
    public void ItCanBeHeldAndStoppedBeforeEachPicture()
    {
        var media = Media(["p0001", "p0002", "p0003"], Wide);
        var pack = Packed(media);
        var asked = 0;
        Assert.Throws<OperationCanceledException>(() => ContactSheet.Write(media, Nobody, "clean", 3, pack.File, pack, () =>
        {
            if (++asked == 3) throw new OperationCanceledException();
        }));
        Assert.Equal(2, pack.Asked.Count);
        Assert.Empty(pack.Pages);
    }
}
