using Patterns.Core.LowerThirds;
using Patterns.Core.Media;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.Effects;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.Media;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A lower third drawn apart from the show is a function of its design and the instant: the same bytes in any order,
/// whatever a sting, the quality ladder, a live input or the air's picture cache is doing, and the air's own picture
/// for a title shown at nought and played from its first frame.
/// </summary>
[Collection("InputBus")]
public class LowerThirdOfflineTests
{
    private const double Fps = 50;

    /// <summary>A third of the reference height: the moving parts step in design pixels, so the size changes the cost and nothing asked here.</summary>
    private static readonly SKSizeI Canvas = new(640, 360);

    private static readonly int[] Asked = { 12, 60, 230, 300, 430 };

    public static TheoryData<string> Presets()
    {
        var data = new TheoryData<string>();
        foreach (var name in LowerThirdPresets.Names) data.Add(name);
        return data;
    }

    private sealed class Pictures(Dictionary<string, SKImage>? held = null) : IOfflinePictures
    {
        public List<string> Asked { get; } = new();

        public SKImage? PictureOf(string path)
        {
            Asked.Add(path);
            return held is not null && held.TryGetValue(path, out var img) ? img : null;
        }
    }

    /// <summary>One show, one sink and one surface, drawn at any frame asked.</summary>
    private sealed class Drawing : IDisposable
    {
        private readonly ShowSnapshot _snap;
        private readonly LowerThirdDesign _design;
        private readonly SinkKind _kind;
        private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(Canvas.Width, Canvas.Height, SKColorType.Bgra8888, SKAlphaType.Premul));

        public Drawing(LowerThirdDesign design, IOfflinePictures? offline, SinkKind kind = SinkKind.Output, string logo = "")
        {
            _design = design;
            _kind = kind;
            var state = new ShowState();
            state.LowerThirds.Designs.Add(design);
            state.Brand.LogoPath = logo;
            _snap = RenderTestHarness.Snap(state);
            Sink = new SinkState { Offline = offline };
        }

        public SinkState Sink { get; }

        public byte[] At(double seconds)
        {
            _surface.Canvas.Clear(SKColors.Transparent);
            var ctx = new RenderContext
            {
                ViewportSize = Canvas,
                ReferenceSize = Canvas,
                Time = seconds,
                Now = new DateTime(2026, 8, 29, 12, 0, 0),
                UtcNow = RenderTestHarness.FixedUtcNow,
                Sink = _kind,
                SinkLabel = "test",
            };
            var f = new PatternFrame { Snapshot = _snap, Config = _snap.State.Pattern, Ctx = ctx, Sink = Sink, Canvas = Canvas, Palette = Palette.Resolve(_snap) };
            LowerThirdRenderer.Render(_surface.Canvas, in f, _design, 0, null, seconds);
            _surface.Canvas.Flush();
            using var pixels = _surface.PeekPixels();
            return pixels.GetPixelSpan().ToArray();
        }

        public byte[] Frame(int n) => At(n / Fps);

        public void Dispose()
        {
            Sink.Dispose();
            _surface.Dispose();
        }
    }

    private static LowerThirdDesign Design(string preset)
    {
        var d = LowerThirdPresets.Create(preset);
        d.HoldMs = 8000;
        d.Timed = true;
        return d;
    }

    private static void Same(byte[] want, byte[] got, string what)
    {
        if (want.AsSpan().SequenceEqual(got)) return;
        var different = 0;
        var worst = 0;
        for (var i = 0; i < want.Length; i++)
        {
            var off = Math.Abs(want[i] - got[i]);
            if (off > 0) different++;
            worst = Math.Max(worst, off);
        }
        Assert.Fail($"{what}: {different} values differ, by up to {worst}");
    }

    private static bool Blank(byte[] pixels) => pixels.AsSpan().IndexOfAnyExcept((byte)0) < 0;

    [Theory]
    [MemberData(nameof(Presets))]
    public void AFrameIsTheSameInAnyOrderAndIsTheAirsPlayedFromTheFirst(string preset)
    {
        var design = Design(preset);
        var inOrder = new Dictionary<int, byte[]>();
        using (var air = new Drawing(design, null))
        using (var apart = new Drawing(design, new Pictures()))
        {
            for (var n = 0; n <= Asked[^1]; n++)
            {
                var want = air.Frame(n);
                Same(want, apart.Frame(n), $"{preset} frame {n} in order against the air");
                if (Asked.Contains(n)) inOrder[n] = want;
            }
        }
        Assert.All(inOrder.Values, p => Assert.False(Blank(p)));

        foreach (var n in Asked)
        {
            using var fresh = new Drawing(design, new Pictures());
            Same(inOrder[n], fresh.Frame(n), $"{preset} frame {n} asked first");
        }

        using var back = new Drawing(design, new Pictures());
        foreach (var n in Asked.Reverse())
        {
            Same(inOrder[n], back.Frame(n), $"{preset} frame {n} going backwards");
            Same(inOrder[n], back.Frame(n), $"{preset} frame {n} asked twice");
        }
    }

    [Fact]
    public void PartsThatComeInLateAreWhereTheirClockPutsThemHoweverTheFrameIsReached()
    {
        // The particles are first drawn after the design has been on for over five seconds.
        var design = Design("Sparks");
        design.InMs = 8000;
        design.Elements[0].DelayMs = 5500;
        var inOrder = new Dictionary<int, byte[]>();
        using (var played = new Drawing(design, new Pictures()))
        {
            for (var n = 0; n <= 600; n++)
            {
                var got = played.Frame(n);
                if (n is 300 or 400 or 600) inOrder[n] = got;
            }
        }
        foreach (var (n, want) in inOrder)
        {
            using var fresh = new Drawing(design, new Pictures());
            Same(want, fresh.Frame(n), $"frame {n}");
        }
    }

    [Fact]
    public void ALongWayInIsWalkedWholeAndNeverReanchored()
    {
        // Over a minute in one step: far past the distance at which a field on the air gives up its place.
        var design = Design("Sparks");
        design.HoldMs = 90_000;
        using var walked = new Drawing(design, new Pictures());
        for (var s = 0; s < 70; s++) walked.At(s);
        using var jumped = new Drawing(design, new Pictures());
        Same(walked.At(70), jumped.At(70), "seventy seconds in");
    }

    [Theory]
    [InlineData("Neon")]
    [InlineData("Sparks")]
    [InlineData("Fractal")]
    public void AStingAndTheLadderDoNotReachIt(string preset)
    {
        var design = Design(preset);
        using var quiet = new Drawing(design, new Pictures());
        var want = quiet.At(3.2);
        QualityLadder.Shared.Reset();
        EffectImpulses.Fire(PulsePreset.Explosion, 2.9, 1);
        QualityLadder.Shared.SetMode(QualityMode.Economy);
        try
        {
            using var air = new Drawing(design, null);
            Assert.False(want.AsSpan().SequenceEqual(air.At(3.2)), "the sting and the ladder move the air, or this proves nothing");
            using var fresh = new Drawing(design, new Pictures());
            Same(want, fresh.At(3.2), $"{preset} under a sting, on a fresh sink");
            Same(want, quiet.At(3.2), $"{preset} under a sting, on a sink that was drawing");
        }
        finally
        {
            EffectImpulses.Clear();
            QualityLadder.Shared.Reset();
        }
    }

    [Theory]
    [InlineData("Sparks")]
    [InlineData("Fractal")]
    public void TheLadderAloneDoesNotReachIt(string preset)
    {
        var design = Design(preset);
        // the ladder takes iterations from a fractal, and the preset's own kind has none
        foreach (var e in design.Elements.Where(e => e.Kind == LowerThirdElementKind.Fractal)) e.Fractal.Kind = FractalKind.Mandelbrot;
        using var quiet = new Drawing(design, new Pictures());
        var want = quiet.At(3.2);
        QualityLadder.Shared.Reset();
        QualityLadder.Shared.SetMode(QualityMode.Economy);
        try
        {
            using var air = new Drawing(design, null);
            Assert.False(want.AsSpan().SequenceEqual(air.At(3.2)), "the ladder moves the air, or this proves nothing");
            Same(want, quiet.At(3.2), preset);
        }
        finally
        {
            QualityLadder.Shared.Reset();
        }
    }

    [Fact]
    public void AFractalWithoutAShaderIsDrawnAtEveryInstantAskedAndHeldAtNone()
    {
        // The feeds' path rasters twenty-five pictures a second and shows each until the next is due.
        var design = Design("Fractal");
        var inOrder = new List<byte[]>();
        using (var played = new Drawing(design, new Pictures(), SinkKind.Ndi))
        {
            for (var n = 100; n < 106; n++) inOrder.Add(played.Frame(n));
        }
        for (var i = 0; i < inOrder.Count; i++)
        {
            using var fresh = new Drawing(design, new Pictures(), SinkKind.Ndi);
            Same(inOrder[i], fresh.Frame(100 + i), $"frame {100 + i}");
        }
    }

    [Fact]
    public void PicturesAreItsOwnAndTheAirsCacheIsNotTouched()
    {
        using var folder = TempRun.Folder("offline-pictures-");
        var photo = Picture(folder.Path, "photo.png", SKColors.OrangeRed);
        var logo = Picture(folder.Path, "logo.png", SKColors.SeaGreen);
        var still = Picture(folder.Path, "still.png", SKColors.SlateBlue);
        var design = Design("Sparks");
        design.Elements[0].Particles.Shape = ParticleShape.Logo;
        design.Elements[0].Particles.SizeMin = 8;
        design.Elements[0].Particles.SizeMax = 20;
        design.Elements.Add(new LowerThirdElement { Name = "Photo", Kind = LowerThirdElementKind.Image, X = 0, Y = 0, W = 100, H = 100, Path = photo });
        design.Elements.Add(new LowerThirdElement { Name = "Logo", Kind = LowerThirdElementKind.Logo, X = 110, Y = 0, W = 100, H = 100 });
        design.Elements.Add(new LowerThirdElement { Name = "Still", Kind = LowerThirdElementKind.Media, X = 220, Y = 0, W = 100, H = 100, Path = still });

        ImageCache.ClearForTests();
        try
        {
            using var photoImage = SKImage.FromEncodedData(photo);
            using var logoImage = SKImage.FromEncodedData(logo);
            using var stillImage = SKImage.FromEncodedData(still);
            var held = new Pictures(new Dictionary<string, SKImage> { [photo] = photoImage, [logo] = logoImage, [still] = stillImage });
            using var apart = new Drawing(design, held, logo: logo);
            var got = apart.At(3);
            Assert.Equal(0, ImageCache.Count);
            Assert.Contains(photo, held.Asked);
            Assert.Contains(still, held.Asked);
            Assert.True(held.Asked.Count(p => p == logo) >= 2, "the logo is asked for by its own element and by the field's sprite");

            using var air = new Drawing(design, null, logo: logo);
            Same(air.At(3), got, "against the air with the same pictures");
            Assert.Equal(3, ImageCache.Count);
        }
        finally
        {
            ImageCache.ClearForTests();
        }
    }

    /// <summary>A show that came from another machine finds its logo in its own media folder: the field on the air draws it as the logo's own element does.</summary>
    [Fact]
    public void TheAirsFieldDrawsALogoTheShowBroughtWithIt()
    {
        using var folder = TempRun.Folder("offline-moved-logo-");
        var logo = Picture(folder.Path, "logo.png", SKColors.SeaGreen);
        var design = Design("Sparks");
        foreach (var e in design.Elements) e.Enabled = e.Kind == LowerThirdElementKind.Particles;
        design.Elements[0].Particles.Shape = ParticleShape.Logo;
        design.Elements[0].Particles.SizeMin = 20;
        design.Elements[0].Particles.SizeMax = 40;
        var before = ShowFiles.MediaDirectory;
        ImageCache.ClearForTests();
        try
        {
            ShowFiles.MediaDirectory = folder.Path;
            using var there = new Drawing(design, null, logo: logo);
            using var moved = new Drawing(design, null, logo: "/another/machine/logo.png");
            using var none = new Drawing(design, null);
            var want = there.At(3);
            Assert.False(want.AsSpan().SequenceEqual(none.At(3)), "the logo's shape is another than the disc's, or this proves nothing");
            Same(want, moved.At(3), "a logo found in the show's media folder");
        }
        finally
        {
            ShowFiles.MediaDirectory = before;
            ImageCache.ClearForTests();
        }
    }

    [Fact]
    public void AFrameWaitingOnTheInputBusUnderTheDesignsPathIsNotDrawn()
    {
        const string Path = "/show/loop.png";
        var design = LowerThirdPresets.Blank();
        design.Elements.Add(new LowerThirdElement { Name = "Loop", Kind = LowerThirdElementKind.Media, W = 900, H = 200, Path = Path });
        using var picture = Solid(SKColors.SlateBlue);
        InputBus.Mount(InputKeys.Video(ShowFiles.Resolve(Path)), new SolidSource(SKColors.Red));
        try
        {
            using var air = new Drawing(design, null);
            Assert.Equal(SKColors.Red, Middle(air.At(3)));
            using var apart = new Drawing(design, new Pictures(new Dictionary<string, SKImage> { [Path] = picture }));
            Assert.Equal(SKColors.SlateBlue, Middle(apart.At(3)));
        }
        finally
        {
            InputBus.Clear();
        }
    }

    /// <summary>The colour in the middle of a blank design's one element.</summary>
    private static SKColor Middle(byte[] bgra)
    {
        var box = LowerThirdRenderer.BoxOf(LowerThirdPresets.Blank(), Canvas, out _);
        var at = ((int)box.MidY * Canvas.Width + (int)box.MidX) * 4;
        return new SKColor(bgra[at + 2], bgra[at + 1], bgra[at], bgra[at + 3]);
    }

    private static SKImage Solid(SKColor color)
    {
        using var bmp = new SKBitmap(new SKImageInfo(64, 64, SKColorType.Bgra8888, SKAlphaType.Premul));
        bmp.Erase(color);
        return SKImage.FromBitmap(bmp);
    }

    private static string Picture(string folder, string name, SKColor color)
    {
        using var image = Solid(color);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }
}
