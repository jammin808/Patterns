using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Package;
using Patterns.Rendering.Media;
using Patterns.Tests;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace Patterns.Core.Tests;

/// <summary>
/// A file is the air's own picture: the renderer's surface comes back from it exactly, it lies over any ground as the
/// title would have been drawn there, and over black it is what the whole engine draws. What cannot be drawn whole stops
/// the export by its name.
/// </summary>
[Collection("InputBus")]
public sealed class LowerThirdExportTests : IDisposable
{
    private static readonly ExportSize Small = new(960, 540);
    private static readonly ExportSize Square = new(3072, 3072);

    private readonly ITestOutputHelper _out;
    private readonly TempFolder _dir = TempRun.Folder("lt-export-");

    public LowerThirdExportTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => _dir.Dispose();

    public static TheoryData<string> Presets()
    {
        var data = new TheoryData<string>();
        foreach (var name in LowerThirdPresets.Names) data.Add(name);
        return data;
    }

    /// <summary>The files of a run, held in memory in the order they were written.</summary>
    private sealed class Held : IExportFiles
    {
        public List<string> Names { get; } = new();
        public Dictionary<string, byte[]> Files { get; } = new();

        public void Write(string path, ReadOnlySpan<byte> bytes)
        {
            Names.Add(path);
            Files.Add(path, bytes.ToArray());
        }
    }

    /// <summary>Counts and lets go: what the drawing itself costs.</summary>
    private sealed class Counted : IExportFiles
    {
        public long Files { get; private set; }

        public void Write(string path, ReadOnlySpan<byte> bytes) => Files++;
    }

    /// <summary>A preset with a hold short enough to draw whole and every moving part in it.</summary>
    private static LowerThirdDesign Design(string preset, bool glow = true)
    {
        var d = LowerThirdPresets.Create(preset);
        d.HoldMs = 1200;
        d.Timed = true;
        foreach (var e in d.Elements) e.Particles.Glow &= glow;
        return d;
    }

    private static LowerThirdEntry Person(string name, string photo = "", string role = "Head of Product") => new() { Name = name, Role = role, Company = "Acme", Photo = photo };

    private ExportRequest Ask(LowerThirdDesign design, params LowerThirdEntry[] people) => new()
    {
        Design = design,
        Brand = new BrandKit(),
        People = people.Length > 0 ? people : new[] { Person("Alex Morgan") },
        Sizes = new[] { Small },
        Folder = _dir,
    };

    /// <summary>The plan as the core makes it, with no word against it: the drawing is what is looked at here.</summary>
    private static ExportPlan Planned(ExportRequest request)
    {
        var plan = ExportPlan.Of(request, new ExportProbes(TextProbe.Ask, ExportPictures.SizeOf, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        return plan;
    }

    private static Held Drawn(ExportPlan plan)
    {
        var held = new Held();
        LowerThirdExport.Draw(plan, held, null, null, CancellationToken.None);
        return held;
    }

    /// <summary>Two presets no export takes as they open: the headshot has no picture chosen, and the stamp's date and time move.</summary>
    private LowerThirdDesign Ready(string preset, bool glow = true)
    {
        var d = Design(preset, glow);
        foreach (var e in d.Elements.Where(e => e.Kind == LowerThirdElementKind.Image)) e.Path = Photo("soft.png");
        foreach (var e in d.Elements.Where(e => e.Kind == LowerThirdElementKind.Text && e.TextKind is LowerThirdTextKind.Date or LowerThirdTextKind.Time or LowerThirdTextKind.DateAndTime))
        {
            e.TextKind = LowerThirdTextKind.Custom;
            e.Text = "24 December";
        }
        return d;
    }

    /// <summary>A round face with a soft edge: every alpha from nothing to whole.</summary>
    private string Photo(string name, uint inner = 0xFFE0B090, int side = 300)
    {
        var path = Path.Combine(_dir, name);
        if (File.Exists(path)) return path;
        using var surface = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        using var shader = SKShader.CreateRadialGradient(new SKPoint(side / 2f, side / 2f), side / 2f, new[] { new SKColor(inner), new SKColor(inner).WithAlpha(0) }, new[] { 0.5f, 1f }, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        surface.Canvas.DrawPaint(paint);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    /// <summary>The design drawn straight onto a ground by the renderer itself, in the product's byte order.</summary>
    private static byte[] Straight(ExportPlan plan, ExportPerson person, ExportSize size, double seconds, SKColor ground)
    {
        using var pictures = new ExportPictures(plan.Pictures);
        using var sink = new SinkState { Offline = pictures };
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(ground);
        var show = new ShowSnapshot { State = new ShowState { Brand = plan.Brand }, Version = 1 };
        var canvas = new SKSizeI(size.Width, size.Height);
        var at = new RenderContext { ViewportSize = canvas, ReferenceSize = canvas, Time = seconds, Now = default, UtcNow = default, Sink = SinkKind.Output, SinkLabel = "test" };
        var f = new PatternFrame { Snapshot = show, Config = show.State.Pattern, Ctx = at, Sink = sink, Canvas = canvas, Palette = Palette.Resolve(show) };
        LowerThirdRenderer.Render(surface.Canvas, in f, person.Design, 0, null, seconds, plan.RunHoldMs);
        surface.Canvas.Flush();
        using var pixels = surface.PeekPixels();
        return pixels.GetPixelSpan().ToArray();
    }

    private static byte[] Decoded(byte[] png, SKAlphaType alpha)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, alpha);
        var bytes = new byte[info.BytesSize];
        unsafe
        {
            fixed (byte* p = bytes) Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, (IntPtr)p));
        }
        return bytes;
    }

    private static (int Different, int Worst) Compared(byte[] want, byte[] got, int channels = 4)
    {
        Assert.Equal(want.Length, got.Length);
        int different = 0, worst = 0;
        for (var i = 0; i < want.Length; i++)
        {
            if (i % 4 >= channels) continue;
            var off = Math.Abs(want[i] - got[i]);
            if (off > 0) different++;
            worst = Math.Max(worst, off);
        }
        return (different, worst);
    }

    /// <summary>The file over a ground as a player lays it there: each colour by its own alpha, in the values as they are.</summary>
    private static byte[] LaidOver(byte[] straight, SKColor ground)
    {
        var over = new byte[straight.Length];
        for (var i = 0; i < straight.Length; i += 4)
        {
            double a = straight[i + 3] / 255.0;
            over[i] = (byte)Math.Round(straight[i] * a + ground.Blue * (1 - a));
            over[i + 1] = (byte)Math.Round(straight[i + 1] * a + ground.Green * (1 - a));
            over[i + 2] = (byte)Math.Round(straight[i + 2] * a + ground.Red * (1 - a));
            over[i + 3] = 255;
        }
        return over;
    }

    private static readonly long[] Looked = { 6, 25, 40, 80, 100 };

    // ---- the file is the picture ---------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Presets))]
    public void AFileReadsBackAsTheSurfaceItWasMadeFrom(string preset)
    {
        var plan = Planned(Ask(Ready(preset)));
        var files = Drawn(plan).Files;
        Assert.Equal(plan.Files, files.Count);
        foreach (var n in Looked.Where(n => n < plan.Frames))
        {
            var want = Straight(plan, plan.People[0], Small, plan.SecondsOf(n), SKColors.Transparent);
            Assert.True(n == 0 || want.AsSpan().IndexOfAnyExcept((byte)0) >= 0, $"{preset} frame {n} is empty, or this proves nothing");
            var (different, worst) = Compared(want, Decoded(files[plan.PictureOf(plan.People[0], Small, n)], SKAlphaType.Premul));
            Assert.True(different == 0, $"{preset} frame {n}: {different} values differ, by up to {worst}");
        }
    }

    /// <summary>
    /// The bound is the rounding of one alpha division and one blend, three levels. Glowing particles add their light, which
    /// no file with an alpha can hold: they are looked at with the glow off here, and beside this with it on.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void AFileLaidOverAGroundIsTheTitleDrawnOnIt(string preset)
    {
        var plan = Planned(Ask(Ready(preset, glow: false)));
        foreach (var n in Looked.Where(n => n < plan.Frames))
        {
            var still = Planned(Ask(Ready(preset, glow: false)) with { Still = true, AtFrame = (int)n });
            var straight = Decoded(Assert.Single(Drawn(still).Files).Value, SKAlphaType.Unpremul);
            foreach (var ground in new[] { SKColors.Black, SKColors.White, new SKColor(0x00, 0x78, 0xFF) })
            {
                var (_, worst) = Compared(Straight(plan, plan.People[0], Small, plan.SecondsOf(n), ground), LaidOver(straight, ground), channels: 3);
                Assert.True(worst <= 3, $"{preset} frame {n} over {ground}: {worst} levels off");
            }
        }
    }

    [Fact]
    public void LightThatAddsIsRightOverBlackAndNotOverWhite()
    {
        var plan = Planned(Ask(Ready("Sparks")) with { Still = true });
        Assert.Contains(plan.Notes, n => n.Matter == ExportMatter.Light);
        var straight = Decoded(Assert.Single(Drawn(plan).Files).Value, SKAlphaType.Unpremul);
        int Off(SKColor ground) => Compared(Straight(plan, plan.People[0], Small, plan.StillAt, ground), LaidOver(straight, ground), channels: 3).Worst;
        Assert.True(Off(SKColors.Black) <= 3);
        Assert.True(Off(SKColors.White) > 50);
    }

    /// <summary>
    /// The whole engine, as an output runs it, with the title shown at nought over a black flat field. A premultiplied
    /// picture over black is its own colours, so the export's surface and the output's are the same values.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void OverBlackItIsWhatAnOutputDraws(string preset) => IsWhatAnOutputDraws(Ready(preset), new BrandKit());

    /// <summary>A show that came from another machine: its logo is not where it was and is in the show's media folder.</summary>
    [Fact]
    public void ALogoFoundInTheShowsMediaFolderIsWhatAnOutputDraws()
    {
        var design = Ready("Sparks");
        var field = design.Elements.Single(e => e.Kind == LowerThirdElementKind.Particles);
        field.Particles.Shape = ParticleShape.Logo;
        field.Particles.SizeMin = 20;
        field.Particles.SizeMax = 40;
        design.Elements.Add(new LowerThirdElement { Name = "Logo", Kind = LowerThirdElementKind.Logo, W = 100, H = 100 });
        var before = ShowFiles.MediaDirectory;
        Photo("logo.png");
        try
        {
            ShowFiles.MediaDirectory = _dir;
            IsWhatAnOutputDraws(design, new BrandKit { LogoPath = "/another/machine/logo.png" });
        }
        finally
        {
            ShowFiles.MediaDirectory = before;
            ImageCache.ClearForTests();
        }
    }

    private void IsWhatAnOutputDraws(LowerThirdDesign design, BrandKit brand)
    {
        var plan = Planned(Ask(design) with { Brand = brand });
        var files = Drawn(plan).Files;
        var state = RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.FlatField;
            s.Pattern.FlatField.Color = "#000000";
            s.Pattern.FlatField.ShowLabel = false;
            s.Overlays.Badge.Enabled = false;
            s.Brand.LogoPath = brand.LogoPath;
        });
        LowerThirdsConfig.Fill(design, Person("Alex Morgan"));
        state.LowerThirds.Designs.Add(design);
        state.LowerThirds.Show(design, ShowClock.UtcAt(0));
        var shown = LowerThirdClock.Instants(state.LowerThirds)!.Value.ShownAt;
        Assert.Equal(0, shown);
        foreach (var n in Looked.Where(n => n < plan.Frames))
        {
            using var air = RenderTestHarness.Render(state, Small.Width, Small.Height, time: plan.SecondsOf(n), frame: n);
            var (different, worst) = Compared(air.Bytes, Decoded(files[plan.PictureOf(plan.People[0], Small, n)], SKAlphaType.Premul), channels: 3);
            Assert.True(different == 0, $"{design.Name} frame {n}: {different} values differ, by up to {worst}");
        }
    }

    /// <summary>
    /// The live title and the pictures of one package are one title: taken into another show and drawn there by the engine, as an output runs
    /// it, over any ground, it is the package's picture of the hold laid over that ground, to the same three levels. A package holds
    /// for the machine it was made on, so it is made here.
    /// </summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void TakenIntoAnotherShowItIsThePackagesHoldPictureOverEveryGround(string preset)
    {
        var (design, kim) = (Ready(preset, glow: false), Person("Kim Lee", Photo("kim.png", 0xFF3060C0)));
        design.HoldMs = 200;
        var plan = LowerThirdExport.Plan(Ask(design, kim) with { Folder = Path.Combine(_dir, "sets") });
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var set = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        Assert.True(set.Outcome == ExportOutcome.Done, set.Words);
        var packed = TitlePackage.Plan(new PackageRequest { Set = set.Folder, Design = design, Brand = new BrandKit(), People = [kim], Folder = Path.Combine(_dir, "packages") });
        Assert.True(packed.Ready, string.Join("; ", packed.Refusals.Select(r => r.Words)));
        var package = TitlePackage.Run(packed, null, null, CancellationToken.None).Folder;
        var check = PackageCheck.Whole(package);
        Assert.Equal(PackageState.Valid, check.State);
        var media = check.Manifest!.Media;
        var hold = media.Hold!.First!.Value;
        var straight = Decoded(File.ReadAllBytes(Path.Combine(package, media.PictureOf(Assert.Single(media.Outputs), hold))), SKAlphaType.Unpremul);
        Assert.True(straight.AsSpan().IndexOfAnyExcept((byte)0) >= 0, $"{preset}: the hold is empty, or this proves nothing");

        var (titles, why) = PackageTitlesFile.Open(package, check.Manifest, check.Hash);
        Assert.True(titles is not null, why);
        var folder = Path.Combine(_dir, "media");
        Assert.Equal("", TitlePackage.Pictures(package, titles!, folder).Trouble);
        var places = TitlePictures.Places(titles!, folder);
        foreach (var ground in new[] { "#000000", "#FFFFFF", "#0078FF" })
        {
            var show = RenderTestHarness.State(s =>
            {
                s.Pattern.Kind = PatternKind.FlatField;
                s.Pattern.FlatField.Color = ground;
                s.Pattern.FlatField.ShowLabel = false;
                s.Overlays.Badge.Enabled = false;
            });
            var into = new TitlesShow(show.LowerThirds, show.Brand, [], []);
            Assert.Equal("", TitlesTaking.Run(titles!, places, into, TitlesTaking.Of(titles!, places, into)).Refusal);
            var taken = Assert.Single(show.LowerThirds.Designs);
            LowerThirdsConfig.Fill(taken, Assert.Single(show.LowerThirds.Entries));
            show.LowerThirds.Show(taken, ShowClock.UtcAt(0));
            using var air = RenderTestHarness.Render(show, Small.Width, Small.Height, time: plan.SecondsOf(hold), frame: hold);
            var (_, worst) = Compared(air.Bytes, LaidOver(straight, SKColor.Parse(ground)), channels: 3);
            Assert.True(worst <= 3, $"{preset} over {ground}: {worst} levels off");
        }
    }

    [Fact]
    public void AFileIsEightBitsStraightWithNoColourProfile()
    {
        var png = Assert.Single(Drawn(Planned(Ask(Ready("Clean")) with { Still = true })).Files).Value;
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        var chunks = new List<string>();
        for (var at = 8; at < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at, 4));
            var name = Encoding.ASCII.GetString(png, at + 4, 4);
            if (chunks.Count == 0 || chunks[^1] != name) chunks.Add(name);
            if (name == "IHDR")
            {
                Assert.Equal(Small.Width, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at + 8, 4)));
                Assert.Equal(Small.Height, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at + 12, 4)));
                Assert.Equal(8, png[at + 16]);
                Assert.Equal(6, png[at + 17]);              // red, green, blue and alpha
            }
            at += 12 + length;
        }
        Assert.Equal("IHDR", chunks[0]);
        Assert.Equal("IEND", chunks[^1]);
        Assert.DoesNotContain(chunks, c => c is "iCCP" or "sRGB" or "gAMA" or "cHRM");
    }

    /// <summary>Letters smoothed for one screen's stripes would carry that screen's colours to every other.</summary>
    [Fact]
    public void WhiteLettersHaveNoColourAtTheirEdges()
    {
        var design = new LowerThirdDesign { InMs = 0, OutMs = 0, HoldMs = 1000 };
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, X = 20, Y = 20, W = 900, H = 120, FontSizePx = 80, TextColor = "#FFFFFF" });
        var pixels = Decoded(Assert.Single(Drawn(Planned(Ask(design) with { Still = true })).Files).Value, SKAlphaType.Premul);
        var ink = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] == 0) continue;
            ink++;
            Assert.True(pixels[i] == pixels[i + 1] && pixels[i + 1] == pixels[i + 2], "a coloured pixel on the edge of a white letter");
            Assert.Equal(pixels[i + 3], pixels[i]);
        }
        Assert.True(ink > 1000);
    }

    // ---- one person after another ----------------------------------------------------------------------

    /// <summary>Two people's titles have elements of the same ids: nothing kept for the one is on the other.</summary>
    [Fact]
    public void EachPersonIsAsTheyWouldBeAlone()
    {
        var people = new[] { Person("Alex Morgan", Photo("a.png", 0xFFFF0000)), Person("Sam Patel", Photo("b.png", 0xFF0000FF), "Guest") };
        var design = Ready("Headshot");
        // moving parts too: a field and a run of light go on from where they were
        foreach (var e in Design("Sparks").Elements.Where(e => e.Kind == LowerThirdElementKind.Particles)) design.Elements.Add(e);
        var both = Drawn(Planned(Ask(design, people) with { Sizes = new ExportSize[] { new(480, 270), Small } }));
        foreach (var number in new[] { 1, 2 })
        {
            var alone = Drawn(Planned(Ask(design, people) with { Sizes = new ExportSize[] { new(480, 270), Small }, Chosen = new[] { number } }));
            Assert.All(alone.Files, f => Assert.True(f.Value.AsSpan().SequenceEqual(both.Files[f.Key]), $"{f.Key} is another picture beside the other person"));
        }
        Assert.NotEqual(both.Files["p0001/960x540/p0001_960x540_00040.png"], both.Files["p0002/960x540/p0002_960x540_00040.png"]);
    }

    [Fact]
    public void ThePlansOrderIsPersonThenSizeThenFrame()
    {
        var design = Design("Clean");
        design.HoldMs = 20;
        design.InMs = 20;
        design.OutMs = 0;
        var plan = Planned(Ask(design, Person("Alex Morgan"), Person("Sam Patel")) with { Sizes = new ExportSize[] { new(64, 36), new(32, 18) } });
        var said = new List<ExportProgress>();
        var held = new Held();
        LowerThirdExport.Draw(plan, held, new Told(said), null, CancellationToken.None);
        Assert.Equal(new[]
        {
            "p0001/64x36/p0001_64x36_00000.png", "p0001/64x36/p0001_64x36_00001.png", "p0001/32x18/p0001_32x18_00000.png", "p0001/32x18/p0001_32x18_00001.png",
            "p0002/64x36/p0002_64x36_00000.png", "p0002/64x36/p0002_64x36_00001.png", "p0002/32x18/p0002_32x18_00000.png", "p0002/32x18/p0002_32x18_00001.png",
        }, held.Names);
        Assert.Equal(new ExportProgress(8, 8, held.Files.Values.Sum(f => (long)f.Length)), said[^1]);
    }

    private sealed class Told(List<ExportProgress> said) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => said.Add(value);
    }

    // ---- the edge of the picture --------------------------------------------------------------------------

    /// <summary>A design is scaled by the height alone: 1100 of its pixels are wider than a square, though not all the letters in them are.</summary>
    [Fact]
    public void LettersPastTheEdgeAreRefusedAndABoxPastItIsNoted()
    {
        var design = new LowerThirdDesign { Width = 1100, Height = 200, InMs = 0, OutMs = 0, HoldMs = 1000, MarginX = 60 };
        design.Elements.Add(new LowerThirdElement { Name = "Panel", Kind = LowerThirdElementKind.Bar, W = 1100, H = 200, Fill = LowerThirdFill.Solid });
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, X = 20, Y = 20, W = 1060, H = 100, FontSizePx = 60 });
        var square = new ExportSize(1080, 1080);
        var inside = LowerThirdExport.Plan(Ask(design, Person("Sam Patel")) with { Sizes = new[] { square }, Still = true });
        Assert.True(inside.Ready, string.Join("; ", inside.Refusals.Select(r => r.Words)));
        Assert.Contains("'Panel': at 1080x1080", Assert.Single(inside.Notes, n => n.Matter == ExportMatter.Box).Words, StringComparison.Ordinal);

        design.Elements[1].Align = LowerThirdAlign.Right;
        var cut = LowerThirdExport.Plan(Ask(design, Person("Sam Patel")) with { Sizes = new[] { square, Small }, Still = true });
        Assert.Equal("Sam Patel (p0001), 'Name': at 1080x1080 its letters run past the right edge of the picture: add a square layout on the Lower thirds page", Assert.Single(cut.Refusals).Words);
    }

    [Fact]
    public void EachSideOfThePictureIsLookedAtAndTheLettersAreWhereTheyRest()
    {
        string Side(double x, double y, Action<LowerThirdElement>? also = null)
        {
            var design = new LowerThirdDesign { Width = 400, Height = 100, Anchor = Anchor9.TopLeft, MarginX = 0, MarginY = 0, InMs = 100, HoldMs = 1000, OutMs = 0 };
            var e = new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, X = x, Y = y, W = 400, H = 100, FontSizePx = 60 };
            also?.Invoke(e);
            design.Elements.Add(e);
            var plan = LowerThirdExport.Plan(Ask(design, Person("HH")) with { Still = true });
            return plan.Ready ? "" : Assert.Single(plan.Refusals).Words.Split(" past the ")[1];
        }
        Assert.Equal("", Side(100, 100));
        Assert.Equal("left edge of the picture", Side(-60, 100));
        Assert.Equal("right edge of the picture", Side(1880, 100));
        Assert.Equal("top edge of the picture", Side(100, -50));
        Assert.Equal("bottom edge of the picture", Side(100, 1030));
        // capitals have nothing under their line: the empty part of the box may be past the edge
        Assert.Equal("", Side(100, 1005));
        // where a way in starts is not where it rests; where it ends is
        Assert.Equal("", Side(100, 100, e => LowerThirdMotions.Apply(e, LowerThirdMotion.SlideLeft, true, 4000)));
        Assert.Equal("right edge of the picture", Side(100, 100, e => e.In.Add(new LowerThirdKeyframe { U = 1, X = 1800 })));
    }

    [Fact]
    public void TheDesksOwnWordsRefuseANameNoFontDraws()
    {
        var plan = LowerThirdExport.Plan(Ask(Ready("Clean"), Person("Alex \U000F0000 Morgan")));
        Assert.Contains("has letters no font on this machine draws", Assert.Single(plan.Refusals).Words, StringComparison.Ordinal);
        Assert.Null(plan.Estimate);
    }

    // ---- what stops it --------------------------------------------------------------------------------------

    [Fact]
    public void APieceThatDoesNotDrawStopsTheExportByItsName()
    {
        var plan = Planned(Ask(Ready("Clean")));
        plan.People[0].Design.Elements.Add(new LowerThirdElement { Name = "Swirl", Kind = LowerThirdElementKind.Fractal, W = 100, H = 100, Fractal = null! });
        var held = new Held();
        var ex = Assert.Throws<ExportDrawException>(() => LowerThirdExport.Draw(plan, held, null, null, CancellationToken.None));
        Assert.Equal("p0001: 'Swirl' could not be drawn", ex.Message);
        Assert.True(held.Files.Count <= 1);                 // nothing is written after it, and the one before is a frame it was not in yet
    }

    [Fact]
    public void APictureThatStopsOpeningStopsTheExport()
    {
        var photo = Photo("a.png");
        var plan = Planned(Ask(Ready("Headshot"), Person("Alex Morgan", photo)));
        File.WriteAllBytes(photo, File.ReadAllBytes(photo)[..200]);
        var ex = Assert.Throws<ExportDrawException>(() => Drawn(plan));
        var element = LowerThirdsConfig.PhotoElement(plan.People[0].Design)!.Name;
        Assert.Equal($"p0001: the picture of '{element}' does not open any more", ex.Message);
        Assert.DoesNotContain("a.png", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Pictures are read as each person is drawn. One replaced since the plan is another set's: the export ends by its element's name, whoever is drawn first.</summary>
    [Fact]
    public void APictureReplacedSinceThePlanStopsTheExport()
    {
        var (first, second) = (Photo("a.png"), Photo("b.png"));
        var plan = Planned(Ask(Ready("Headshot"), Person("Alex Morgan", first), Person("Sam Patel", second)));
        File.Copy(Photo("c.png", 0xFF2040FF, 280), second, overwrite: true);
        var held = new Held();
        var ex = Assert.Throws<ExportDrawException>(() => LowerThirdExport.Draw(plan, held, null, null, CancellationToken.None));
        var element = LowerThirdsConfig.PhotoElement(plan.People[1].Design)!.Name;
        Assert.Equal($"p0002: the picture of '{element}' is not the file it was when the export began", ex.Message);
        Assert.All(held.Names.Skip((int)plan.Frames), n => Assert.StartsWith("p0002/", n, StringComparison.Ordinal));
        Assert.True(held.Files.Count >= plan.Frames);                  // the person before them was whole

        // written again with the same picture in it is another file too: what is in one is not read to tell
        File.SetLastWriteTimeUtc(first, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Throws<ExportDrawException>(() => Drawn(plan));
    }

    /// <summary>A header is whole in a file whose pixels are not: whoever's it is, and however far down the list, it is found before the start.</summary>
    [Fact]
    public void APhotoCutShortIsRefusedInThePlanWhoeversItIs()
    {
        var good = Photo("a.png");
        var cut = Path.Combine(_dir, "b.jpg");
        using (var picture = SKImage.FromEncodedData(good))
        using (var data = picture.Encode(SKEncodedImageFormat.Jpeg, 90))
        {
            var bytes = data.ToArray();
            File.WriteAllBytes(cut, bytes[..(bytes.Length / 2)]);
        }
        using (var codec = SKCodec.Create(cut)) Assert.Equal(300, codec.Info.Width);
        var design = Ready("Headshot");
        var element = LowerThirdsConfig.PhotoElement(design)!.Name;
        var plan = LowerThirdExport.Plan(Ask(design, Person("Alex Morgan", good), Person("Sam Patel", cut)));
        Assert.Equal($"Sam Patel (p0002), '{element}': their photo does not open as a picture", Assert.Single(plan.Refusals).Words);
    }

    /// <summary>A picture past every bound is refused for its size, from its header alone: this one's pixels are not there to be read.</summary>
    [Fact]
    public void APictureTooLargeToOpenIsMeasuredAndNotOpened()
    {
        var bmp = new byte[4096];
        "BM"u8.CopyTo(bmp);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), 54 + 3 * 20_000 * 20_000);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 20_000);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), 20_000);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        var path = Path.Combine(_dir, "wall.bmp");
        File.WriteAllBytes(path, bmp);
        Assert.Equal(new ExportSize(20_000, 20_000), ExportPictures.SizeOf(path));
        var plan = LowerThirdExport.Plan(Ask(Ready("Headshot"), Person("Alex Morgan", path)));
        Assert.Contains("400 megapixels together", Assert.Single(plan.Refusals).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void AStopIsTakenWithinOneFrame()
    {
        var plan = Planned(Ask(Ready("Clean")));
        using var stop = new CancellationTokenSource();
        var held = new Held();
        var asked = 0;
        Assert.Throws<OperationCanceledException>(() => LowerThirdExport.Draw(plan, held, null, _ =>
        {
            if (++asked == 4) stop.Cancel();
        }, stop.Token));
        Assert.Equal(3, held.Files.Count);
    }

    /// <summary>An export that waits for the show keeps its place and touches nothing.</summary>
    [Fact]
    public void WhileItIsHeldNothingIsDrawnOrWritten()
    {
        var plan = Planned(Ask(Ready("Clean")));
        var held = new Counted();
        using var waiting = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        using var stop = new CancellationTokenSource();
        var asked = 0;
        Exception? ended = null;
        var thread = new Thread(() => ended = Record.Exception(() => LowerThirdExport.Draw(plan, held, null, token =>
        {
            if (++asked != 6) return;
            waiting.Set();
            go.Wait(token);
        }, stop.Token)));
        thread.Start();
        Assert.True(waiting.Wait(TimeSpan.FromSeconds(60)));
        Assert.Equal(5, held.Files);
        Thread.Sleep(100);
        Assert.Equal(5, held.Files);
        go.Set();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)));
        Assert.Null(ended);
        Assert.Equal(plan.Files, held.Files);
    }

    // ---- what it costs ----------------------------------------------------------------------------------------

    /// <summary>The surface and the buffer are kept from frame to frame: what is left is a few small objects.</summary>
    [Theory]
    [InlineData("Clean")]
    [InlineData("Neon")]
    [InlineData("Sparks")]
    public void AFrameAllocatesNextToNothing(string preset)
    {
        const long Bound = 16 * 1024;
        long Of(int holdMs)
        {
            var plan = Planned(Ask(Ready(preset)) with { HoldMs = holdMs, Sizes = new ExportSize[] { new(320, 180) } });
            LowerThirdExport.Draw(plan, new Counted(), null, null, CancellationToken.None);
            return ThreadBytes.Allocating(() => LowerThirdExport.Draw(plan, new Counted(), null, null, CancellationToken.None));
        }
        var perFrame = (Of(3000) - Of(1000)) / 100;
        _out.WriteLine($"{preset}: {perFrame} bytes a frame");
        Assert.True(perFrame < Bound, $"{preset}: {perFrame} bytes a frame");
    }

    [Fact]
    public void ThePlanSaysAboutWhatItNeeds()
    {
        var plan = LowerThirdExport.Plan(Ask(Ready("Clean"), Person("Alex Morgan"), Person("Sam Patel")));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var real = Drawn(plan).Files.Values.Sum(f => (long)f.Length);
        _out.WriteLine($"about {plan.Estimate!.Value.Bytes} bytes said, {real} made");
        Assert.InRange(plan.Estimate!.Value.Bytes, real / 2, real * 2);
        Assert.True(plan.Estimate!.Value.Seconds > 0);
    }

    /// <summary>The numbers the encoder was chosen by, printed and held to nothing: the time is the machine's.</summary>
    [Fact]
    public void TheEncoderKeepsEveryPixelAtTheLargerSize()
    {
        foreach (var size in new[] { new ExportSize(1920, 1080), Square })
        {
            var plan = Planned(Ask(Ready("Clean")) with { Sizes = new[] { size }, Still = true });
            var clock = Stopwatch.StartNew();
            var file = Assert.Single(Drawn(plan).Files).Value;
            _out.WriteLine($"{size}: {file.Length} bytes, {clock.ElapsedMilliseconds} ms drawn and packed");
            var want = Straight(plan, plan.People[0], size, plan.StillAt, SKColors.Transparent);
            Assert.Equal(0, Compared(want, Decoded(file, SKAlphaType.Premul)).Different);
        }
    }

    // ---- a plan that is watched ---------------------------------------------------------------------

    /// <summary>A plan opens files and draws pictures to tell what it needs: whoever holds it back or stops it does so at each of them.</summary>
    [Fact]
    public void APlanAsksBeforeEachPieceOfItsWorkAndAStopEndsIt()
    {
        var request = Ask(Ready("Headshot"), Person("Alex Morgan"), Person("Sam Patel"));
        var steps = 0;
        Assert.True(LowerThirdExport.Plan(request, null, () => steps++).Ready);
        Assert.True(steps >= 6, $"{steps} steps");                         // two texts each, a photograph, an edge and a picture drawn for the estimate, at the least
        for (var last = 1; last <= steps; last++)
        {
            var left = last;
            ExportPlan? made = null;
            Assert.True(Record.Exception(() => made = LowerThirdExport.Plan(request, null, () =>
            {
                if (--left <= 0) throw new OperationCanceledException();
            })) is OperationCanceledException, $"a stop at step {last} of {steps} was not one: {left} left, {made?.Refusals.Count} refusals, {made?.Estimate}");
        }
    }

    [Fact]
    public void ASizeIsRememberedForTheFileAsItWas()
    {
        var file = Path.Combine(_dir, "photo.png");
        void Write(int side)
        {
            using var bitmap = new SKBitmap(side, side);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(file, data.ToArray());
        }
        var sizes = new ExportPictureSizes();
        Assert.Null(sizes.Of(file));
        Write(40);
        Assert.Equal(new ExportSize(40, 40), sizes.Of(file));
        Write(80);
        File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new ExportSize(80, 80), sizes.Of(file));
        // the same file by its length and time is not opened again
        var length = (int)new FileInfo(file).Length;
        File.WriteAllBytes(file, new byte[length]);
        File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new ExportSize(80, 80), sizes.Of(file));
        File.Delete(file);
        Assert.Null(sizes.Of(file));
    }
}
