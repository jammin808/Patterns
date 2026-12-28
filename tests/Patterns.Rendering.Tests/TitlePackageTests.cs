using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Package;
using Patterns.Rendering.Media;
using Patterns.Tests;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace Patterns.Core.Tests;

/// <summary>
/// A set that was drawn and the show it was drawn of, as one folder to hand on: the pictures as they are, the title live beside them, the fonts
/// by name, and of the desk it was made on nothing.
/// </summary>
[Collection("InputBus")]
public sealed class TitlePackageTests : IDisposable
{
    private const string Canary = "Quillfeather";

    private readonly ITestOutputHelper _out;
    private readonly TempFolder _dir = TempRun.Folder("lt-package-");

    public TitlePackageTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => _dir.Dispose();

    private static string Words(IEnumerable<ExportFinding> findings) => string.Join("; ", findings.Select(f => f.Words));

    private string Photo(string name, SKColor color)
    {
        var path = Path.Combine(_dir, name);
        using var surface = SKSurface.Create(new SKImageInfo(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(color);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    /// <summary>The show's title drawn into its set, with the marks of a desk in every place that is nobody's business.</summary>
    private (PackageRequest Request, string Set) Exported(params ExportSize[] sizes)
    {
        var design = LowerThirdPresets.Create("Headshot");
        (design.Name, design.Timed, design.HoldMs) = ("Opening", true, 200);
        (design.PersonName, design.PersonRole) = ($"{Canary} sample", $"{Canary} sample role");
        // a picture that is placed is called after its file, and that is often a person
        foreach (var e in design.Elements) e.Name = $"{Canary} {e.Name}";
        design.Elements.Add(new LowerThirdElement { Name = $"{Canary} light", Kind = LowerThirdElementKind.Particles, W = 60, H = 60, Particles = { Glow = true, Count = 3 } });
        List<LowerThirdEntry> people =
        [
            new() { Name = "Kim Lee", Role = "Chair", SheetId = "42", Photo = Photo($"{Canary}-kim.png", new SKColor(40, 90, 200)), Note = $"{Canary} is late" },
            new() { Name = "Ivy Lee", Role = "Winner", Photo = Photo($"{Canary}-ivy.png", new SKColor(250, 0, 0)), HoldBack = true, Note = $"{Canary} wins" },
        ];
        var asked = new ExportRequest { Design = design, Brand = new BrandKit(), People = people, Sizes = sizes, Folder = Path.Combine(_dir, "sets") };
        var plan = LowerThirdExport.Plan(asked);
        Assert.True(plan.Ready, Words(plan.Refusals));
        var made = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        Assert.True(made.Outcome == ExportOutcome.Done, made.Words);
        return (new PackageRequest { Set = made.Folder, Design = design, Brand = asked.Brand, People = people, Folder = Path.Combine(_dir, "packages") }, made.Folder);
    }

    private static string HashOf(PackageManifest manifest) => PackageManifest.HashOf(manifest.Write().Bytes);

    private PackageManifest Packaged(PackageRequest request)
    {
        var plan = TitlePackage.Plan(request);
        Assert.True(plan.Ready, Words(plan.Refusals));
        var clock = Stopwatch.StartNew();
        var made = TitlePackage.Run(plan, null, null, CancellationToken.None);
        Assert.True(made.Outcome == ExportOutcome.Done, made.Words);
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{made.Words} in {clock.Elapsed.TotalSeconds:0.00} s"));
        var check = PackageCheck.Whole(made.Folder);
        Assert.Equal((PackageState.Valid, made.Hash), (check.State, check.Hash));
        return check.Manifest!;
    }

    [Fact]
    public void ADrawnSetIsHandedOnWithItsTitleAndNothingOfTheDesk()
    {
        var (request, set) = Exported(new ExportSize(320, 180));
        var manifest = Packaged(request);
        var package = Path.Combine(request.Folder, "Opening-r001");

        // the faces the words were drawn with, ours by what is in them
        Assert.NotEmpty(manifest.Fonts);
        Assert.All(manifest.Fonts, f => Assert.Equal(("Inter", "patterns", "OFL-1.1"), (f.Family.Split(' ')[0], f.From, f.Licence)));
        Assert.Contains(manifest.Fonts, f => f.Style == "SemiBold");
        // what the operator was told when it was drawn, with no element named
        Assert.Contains(manifest.Notes, n => n.Contains("light adds on the wall", StringComparison.Ordinal));
        Assert.Equal((1, 1), (manifest.Sheet.Shown, manifest.Sheet.HeldBack));

        // each file as text, whatever it is: the words of a desk are only where the title itself carries them
        foreach (var e in ExportDisk.Walk(package).Where(e => !e.IsFolder))
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(ExportDisk.Below(package, e.Path)));
            Assert.DoesNotContain(Canary, e.Path, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_dir.ToString()!, text, StringComparison.OrdinalIgnoreCase);
            if (e.Path != PackageManifest.TitlesFile) Assert.DoesNotContain(Canary, text, StringComparison.OrdinalIgnoreCase);
            else Assert.Equal(request.Design.Elements.Count(e => e.Kind is not (LowerThirdElementKind.Image or LowerThirdElementKind.Media)), text.Split(Canary).Length - 1);
        }
        // the winner's red is in their pictures, and on no page
        using var page = SKBitmap.Decode(Path.Combine(package, "sheet", "sheet-001.png"));
        Assert.DoesNotContain(page.Pixels, c => c.Red > 150 && c.Green < 100 && c.Blue < 100);
        Assert.Contains(page.Pixels, c => c.Blue > 150 && c.Red < 100);
        Assert.Equal(["desk/pictures/0001.png", "desk/pictures/0002.png"], manifest.Files.Select(f => f.Path).Where(p => p.StartsWith("desk/pictures/", StringComparison.Ordinal)));
        // the desk's own plan of an export that would take the place of these pictures says why it cannot
        var into = LowerThirdExport.Plan(new ExportRequest { Design = request.Design, Brand = request.Brand, People = request.People, Sizes = [new ExportSize(320, 180)], Folder = package, Name = "media" });
        Assert.Equal("'Opening-r001' is a package, and nothing in a package is ever changed: choose a folder outside it", into.There!.Against);
        Assert.Null(LowerThirdExport.Plan(new ExportRequest { Design = request.Design, Brand = request.Brand, People = request.People, Sizes = [new ExportSize(320, 180)], Folder = Path.GetDirectoryName(set)! }).There!.Against);
    }

    /// <summary>The title moved in the show, or somebody's photograph was replaced, after the set was drawn.</summary>
    [Fact]
    public void ATitleThatMovedSinceIsRefusedAndSoIsAPhotographThatWasReplaced()
    {
        var (request, _) = Exported(new ExportSize(320, 180));
        var name = request.Design.Elements.First(e => e is { Kind: LowerThirdElementKind.Text, TextKind: LowerThirdTextKind.Name });
        name.X += 2;
        Assert.Contains("the design changed", Words(TitlePackage.Plan(request).Refusals), StringComparison.Ordinal);
        name.X -= 2;
        var plan = TitlePackage.Plan(request);
        Assert.True(plan.Ready, Words(plan.Refusals));
        var photo = request.People[0].Photo;
        var bytes = File.ReadAllBytes(photo);
        Photo(Path.GetFileName(photo), new SKColor(1, 2, 3));
        Assert.Contains("id-42: their picture changed", Words(TitlePackage.Plan(request).Refusals), StringComparison.Ordinal);
        // and between the plan and the run
        var made = TitlePackage.Run(plan, null, null, CancellationToken.None);
        Assert.Equal((ExportOutcome.Failed, "a picture of the title is not the file it was when the package was begun: no package is made"), (made.Outcome, made.Words));
        Assert.Empty(Directory.GetFileSystemEntries(request.Folder));
        File.WriteAllBytes(photo, bytes);
        Packaged(request);
    }

    /// <summary>How long a late change takes to hand on, to be read in the test's output: the pictures of two people, copied, drawn from and read back.</summary>
    [Fact]
    public void ASetOfFullPicturesIsPackagedInSeconds()
    {
        var (request, _) = Exported(new ExportSize(1920, 1080));
        var manifest = Packaged(request);
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{manifest.Files.Count} files, {manifest.Files.Sum(f => f.Size) / 1e6:0.0} MB"));
        Assert.Equal((1920, 1080), (manifest.Media.Outputs[0].Size.Width, manifest.Media.Outputs[0].Size.Height));
    }

    private static void Chunk(Stream png, string name, byte[] holds)
    {
        byte[] all = [.. Encoding.ASCII.GetBytes(name), .. holds];
        var crc = uint.MaxValue;
        foreach (var b in all)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320u);
        }
        var word = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, holds.Length);
        png.Write(word);
        png.Write(all);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
        png.Write(word);
    }

    /// <summary>A white picture of one bit a pixel: some thirty kilobytes that open to a gigabyte at 16,000 a side.</summary>
    private static byte[] OneBit(int side)
    {
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, side);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), side);
        head[8] = 1;
        using var rows = new MemoryStream();
        using (var packed = new ZLibStream(rows, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[1 + (side + 7) / 8];
            row.AsSpan(1).Fill(0xFF);
            for (var y = 0; y < side; y++) packed.Write(row);
        }
        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", head);
        Chunk(png, "IDAT", rows.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>The same picture with packed texts before its end, each of so many letters.</summary>
    private static byte[] WithTexts(byte[] png, int texts, int letters)
    {
        const int end = 12;
        using var text = new MemoryStream();
        text.Write("note\0\0"u8);
        using (var packed = new ZLibStream(text, CompressionLevel.Optimal, leaveOpen: true)) packed.Write(new byte[letters].Select(_ => (byte)'a').ToArray());
        using var with = new MemoryStream();
        with.Write(png.AsSpan(0, png.Length - end));
        for (var i = 0; i < texts; i++) Chunk(with, "zTXt", text.ToArray());
        with.Write(png.AsSpan(png.Length - end));
        return with.ToArray();
    }

    /// <summary>
    /// What a title opens is kept from one frame to the next: a title whose pictures would put each other out of the cache is refused with the numbers, by
    /// what this machine keeps, and the second frame of one that is taken opens no file.
    /// </summary>
    [Fact]
    public void ATitleThatIsTakenIsDrawnFromWhatIsKept()
    {
        var budget = ImageCache.BudgetBytes;
        ImageCache.ClearForTests();
        try
        {
            string Large(string name, int side)
            {
                var path = Path.Combine(_dir, name);
                using var pixels = new SKBitmap(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
                pixels.Erase(name.Length % 2 == 0 ? SKColors.Teal : SKColors.Maroon);
                using var data = pixels.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(path, data.ToArray());
                return path;
            }
            const int side = 1500;
            var design = LowerThirdPresets.Create("Headshot");
            (design.Name, design.Timed, design.InMs, design.HoldMs, design.OutMs) = ("Opening", true, 0, 200, 0);
            foreach (var name in new[] { "one.png", "two2.png" }) design.Elements.Add(new LowerThirdElement { Name = name, Kind = LowerThirdElementKind.Image, W = 40, H = 40, Path = Large(name, side) });
            var asked = new ExportRequest { Design = design, Brand = new BrandKit(), People = [new() { Name = "Kim Lee", Photo = Photo("kim.png", SKColors.Navy) }], Sizes = [new ExportSize(160, 90)], Still = true, Folder = Path.Combine(_dir, "sets") };
            var plan = LowerThirdExport.Plan(asked);
            Assert.True(plan.Ready, Words(plan.Refusals));
            var set = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
            var manifest = Packaged(new PackageRequest { Set = set.Folder, Design = design, Brand = asked.Brand, People = asked.People, Folder = Path.Combine(_dir, "packages") });
            var package = Path.Combine(_dir, "packages", "Opening-r001");
            var titles = PackageTitlesFile.Open(package, manifest, HashOf(manifest)).Titles!;
            const long both = 2L * side * side * 4 + 200 * 200 * 4;

            ImageCache.BudgetBytes = both - 4;
            var no = TitlePackage.Pictures(package, titles, Path.Combine(_dir, "media"));
            Assert.Equal("one title of it opens 5 megapixels, and this machine keeps at most 4 of a title for the air: ask whoever made it for smaller pictures", no.Trouble);
            Assert.False(Directory.Exists(Path.Combine(_dir, "media")));
            ImageCache.BudgetBytes = both;
            Assert.Equal("", TitlePackage.Pictures(package, titles, Path.Combine(_dir, "media")).Trouble);

            var there = TitlePictures.Places(titles, Path.Combine(_dir, "media")).Values.Distinct().ToList();
            Assert.Equal(3, there.Count);
            foreach (var path in there) Assert.NotNull(ImageCache.Get(path));
            var held = ImageCache.HeldIds();
            foreach (var path in there) Assert.NotNull(ImageCache.Get(path));
            Assert.Equal(0, ImageCache.CountNotIn(held));
        }
        finally
        {
            ImageCache.BudgetBytes = budget;
            ImageCache.ClearForTests();
        }
    }

    /// <summary>
    /// A list may name any bytes a picture. What would open to more than a title ever opens, or not open to its last row, is refused by its name while
    /// the package's own thread has it: the thread that draws would open it under the lock every output reads its pictures through.
    /// </summary>
    [Fact]
    public void AStrangersPictureIsOpenedBeforeItIsTaken()
    {
        var (request, _) = Exported(new ExportSize(320, 180));
        var manifest = Packaged(request);
        var package = Path.Combine(request.Folder, "Opening-r001");
        var media = Path.Combine(_dir, "media");
        const string at = "desk/pictures/0002.png";
        var good = File.ReadAllBytes(Path.Combine(package, at));
        string Said(byte[] bytes)
        {
            File.WriteAllBytes(Path.Combine(package, at), bytes);
            var listed = manifest with { Files = manifest.Files.Select(f => f.Path == at ? new PackageFile(at, bytes.Length, PackageManifest.HashOf(bytes)) : f).ToList() };
            var (titles, why) = PackageTitlesFile.Open(package, listed, HashOf(listed));
            Assert.True(titles is not null, why);
            return TitlePackage.Pictures(package, titles!, media).Trouble;
        }
        // texts that open to four gigabytes each time the file does, in some four megabytes; and one of a few letters, which says the same of the file
        var none = $"'{at}' is no picture, or holds more than its pixels";
        Assert.Equal(none, Said(WithTexts(good, 1, 8)));
        Assert.Equal(none, Said(WithTexts(good, 300, 15_000_000)));
        Assert.Equal(none, Said([.. good, .. "and more"u8]));

        var large = OneBit(16_000);
        Assert.InRange(large.Length, 1, 100_000);
        Assert.StartsWith($"'{at}' is 16000x16000, 256 megapixels, and this machine keeps at most ", Said(large), StringComparison.Ordinal);
        Assert.Equal(none, Said([.. good.AsSpan(0, 8), .. "and no more of it"u8]));
        Assert.Equal(none, Said(good[..(good.Length / 2)]));
        Assert.False(Directory.Exists(media));
        Assert.Equal("", Said(OneBit(100)));
        Assert.Equal("", Said(good));
    }

    /// <summary>The title that another show takes in, drawn there by the same brand kit on the same machine, is the package's picture bit for bit.</summary>
    [Fact]
    public void TakenIntoAnotherShowItDrawsThePackagesPictures()
    {
        var (request, _) = Exported(new ExportSize(320, 180));
        var manifest = Packaged(request);
        var package = Path.Combine(request.Folder, "Opening-r001");
        var (titles, why) = PackageTitlesFile.Open(package, manifest, HashOf(manifest));
        Assert.True(titles is not null, why);
        Assert.Empty(TitlePackage.NotHere(manifest.Fonts));
        var other = new PackageFont("Nowhere Sans", "Bold", PackageManifest.HashOf(ExportHash.Of("not here")), Ours: false);
        Assert.Equal([other], TitlePackage.NotHere([.. manifest.Fonts, other]));

        var show = new ShowState();
        show.LowerThirds.Designs.Clear();
        show.LowerThirds.Entries.Clear();
        var media = Path.Combine(_dir, "media");
        Assert.Equal("", TitlePackage.Pictures(package, titles!, media).Trouble);
        var into = new TitlesShow(show.LowerThirds, show.Brand, [], []);
        var places = TitlePictures.Places(titles!, media);
        Assert.Equal("", TitlesTaking.Run(titles!, places, into, TitlesTaking.Of(titles!, places, into)).Refusal);
        // nothing of the first desk is asked for any more
        foreach (var p in request.People) File.Delete(p.Photo);
        var plan = LowerThirdExport.Plan(new ExportRequest { Design = show.LowerThirds.Designs[0], Brand = show.Brand, People = show.LowerThirds.Entries, Sizes = [new ExportSize(320, 180)], Folder = Path.Combine(_dir, "again") });
        Assert.True(plan.Ready, Words(plan.Refusals));
        var made = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        Assert.True(made.Outcome == ExportOutcome.Done, made.Words);
        var pictures = manifest.Files.Select(f => f.Path).Where(p => p.StartsWith("media/", StringComparison.Ordinal) && p.EndsWith(".png", StringComparison.Ordinal)).ToList();
        Assert.Equal(2 * manifest.Media.Frames, pictures.Count);
        foreach (var path in pictures)
        {
            using var was = SKBitmap.Decode(Path.Combine(package, path));
            using var now = SKBitmap.Decode(Path.Combine(made.Folder, path["media/".Length..]));
            Assert.True(was.Bytes.AsSpan().SequenceEqual(now.Bytes), path);
        }
    }
}
