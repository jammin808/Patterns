using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Ndi;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.LowerThirds.Export;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>Which layout of a title each canvas draws: the canvas decides, never the output, the tile or the frame it is shown in.</summary>
[Collection("InputBus")]
public class LowerThirdShapeTests
{
    private static readonly SKSizeI Wide = new(1920, 1080);
    private static readonly SKSizeI Tall = new(1080, 1920);

    /// <summary>A red bar 800 by 100 at the foot's left; <paramref name="tall"/> puts one of 600 by 50 at the head's right on a tall canvas.</summary>
    private static LowerThirdDesign Bar(bool tall = true)
    {
        var d = new LowerThirdDesign { Name = "Bar", Width = 800, Height = 100, Anchor = Anchor9.BottomLeft, MarginX = 100, MarginY = 100, InMs = 400, OutMs = 400, HoldMs = 0 };
        var e = new LowerThirdElement { Name = "Bar", Kind = LowerThirdElementKind.Bar, W = 800, H = 100, Fill = LowerThirdFill.Solid, FillColor = "#FF0000" };
        LowerThirdMotions.Apply(e, d, LowerThirdMotion.Fade, LowerThirdMotion.Fade);
        d.Elements.Add(e);
        if (!tall) return d;
        var layout = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        layout.Anchor = Anchor9.TopRight;
        layout.MarginX = layout.MarginY = 40;
        var place = LowerThirdLayouts.OwnPlaceOf(layout, e)!;
        (place.X, place.Y, place.W, place.H) = (200, 25, 600, 50);
        return d;
    }

    private static readonly SKRect TallBar = SKRect.Create(1080 - 40 - 800 + 200, 40 + 25, 600, 50);

    /// <summary>The bar in the main layout as it has always been drawn: by the canvas's height alone.</summary>
    private static SKRect MainBar(SKSizeI canvas)
    {
        var s = canvas.Height / 1080f;
        return SKRect.Create(100 * s, canvas.Height - 200 * s, 800 * s, 100 * s);
    }

    /// <summary>A black show with one title on since second 1.</summary>
    private static ShowState Show(LowerThirdDesign d) => RenderTestHarness.State(s =>
    {
        s.Transition.Enabled = false;
        s.Overlays.Badge.Enabled = false;
        Black(s.Pattern);
        s.LowerThirds.Designs.Add(d);
        s.LowerThirds.Show(d, ShowClock.UtcAt(1));
    });

    private static void Black(PatternConfig p)
    {
        p.Kind = PatternKind.FlatField;
        p.FlatField.Color = "#000000";
        p.FlatField.ShowLabel = false;
        p.Canvas.FollowOutput = true;
    }

    private static SKRectI Red(SKBitmap bmp, int least = 100)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        var pixels = bmp.GetPixelSpan();
        for (var y = 0; y < bmp.Height; y++)
        {
            for (var x = 0; x < bmp.Width; x++)
            {
                var at = y * bmp.RowBytes + x * 4;
                if (pixels[at + 2] < least || pixels[at + 1] > 40) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
                top = Math.Min(top, y);
                bottom = y + 1;
            }
        }
        return right < 0 ? SKRectI.Empty : new SKRectI(left, top, right, bottom);
    }

    private static void At(SKRect expected, SKBitmap bmp, float slack = 1.01f)
    {
        var seen = Red(bmp);
        var on = SKRect.Intersect(expected, SKRect.Create(0, 0, bmp.Width, bmp.Height));
        Assert.True(Math.Abs(seen.Left - on.Left) <= slack && Math.Abs(seen.Top - on.Top) <= slack && Math.Abs(seen.Right - on.Right) <= slack && Math.Abs(seen.Bottom - on.Bottom) <= slack,
            $"expected {on}, drawn at {seen}");
    }

    // ---- a design with one layout ------------------------------------------------------------------

    private static readonly SKSizeI[] SixSizes = { Wide, new(1280, 720), new(3840, 1080), new(1080, 1080), new(1080, 1350), Tall };

    /// <summary>The sum every canvas was drawn by while a design had one layout.</summary>
    private static SKRect ByHeightAlone(LowerThirdDesign d, SKSizeI canvas)
    {
        var scale = (float)(canvas.Height / 1080.0 * d.ScalePct / 100.0);
        var (w, h, mx, my) = ((float)d.Width * scale, (float)d.Height * scale, (float)d.MarginX * scale, (float)d.MarginY * scale);
        var x = d.Anchor switch
        {
            Anchor9.TopLeft or Anchor9.MiddleLeft or Anchor9.BottomLeft => mx,
            Anchor9.TopRight or Anchor9.MiddleRight or Anchor9.BottomRight => canvas.Width - mx - w,
            _ => (canvas.Width - w) / 2f,
        };
        var y = d.Anchor switch
        {
            Anchor9.TopLeft or Anchor9.TopCenter or Anchor9.TopRight => my,
            Anchor9.BottomLeft or Anchor9.BottomCenter or Anchor9.BottomRight => canvas.Height - my - h,
            _ => (canvas.Height - h) / 2f,
        };
        return SKRect.Create(x, y, w, h);
    }

    [Fact]
    public void ADesignWithoutLayoutsSitsAndDrawsWhereItAlwaysDid()
    {
        foreach (var size in SixSizes)
        {
            using var bmp = RenderTestHarness.Render(Show(Bar(tall: false)), size.Width, size.Height, time: 3);
            At(MainBar(size), bmp);
            foreach (var name in LowerThirdPresets.Names)
            {
                var d = LowerThirdPresets.Create(name);
                var box = LowerThirdRenderer.BoxOf(d, size, out var scale);
                Assert.Equal((float)(size.Height / 1080.0 * d.ScalePct / 100.0), scale);
                Assert.Equal(ByHeightAlone(d, size), box);
            }
        }
    }

    [Fact]
    public void ALayoutForOneShapeMovesNoOther()
    {
        foreach (var size in SixSizes)
        {
            if (LowerThirdShapes.Of(size.Width, size.Height) == LowerThirdShape.Tall) continue;
            using var bmp = RenderTestHarness.Render(Show(Bar()), size.Width, size.Height, time: 3);
            At(MainBar(size), bmp);
        }
    }

    [Fact]
    public void AHoleInADesignsLayoutsIsDrawnAsWhatIsNotThere()
    {
        byte[] Drawn(Action<LowerThirdDesign> change)
        {
            var d = Bar();
            change(d);
            using var sink = new Sink(RenderTestHarness.Snap(Show(d)), Tall);
            using var picture = sink.Draw(3);
            Assert.False(Red(picture).IsEmpty);
            return picture.Bytes;
        }
        var main = Drawn(d => d.Layouts = null!);
        var placeless = Drawn(d => d.Layouts![0].Places.Clear());
        Assert.NotEqual(main, placeless);
        Assert.Equal(main, Drawn(d => d.Layouts = new ShowCollection<LowerThirdLayout> { null! }));
        Assert.Equal(placeless, Drawn(d => d.Layouts![0].Places = null!));
        Assert.Equal(placeless, Drawn(d => d.Layouts![0].Places = new ShowCollection<LowerThirdPlace> { null! }));
        var whole = Drawn(_ => { });
        Assert.NotEqual(placeless, whole);
        Assert.Equal(whole, Drawn(d => d.Layouts!.Insert(0, null!)));
        Assert.Equal(whole, Drawn(d => d.Layouts![0].Places.Insert(0, null!)));
    }

    // ---- one instant, two places -------------------------------------------------------------------

    [Fact]
    public void AWideAndATallScreenAreAtTheSameInstantEachInItsOwnPlace()
    {
        var state = Show(Bar());
        state.LowerThirds.Hide(ShowClock.UtcAt(5));
        foreach (var (time, lit) in new[] { (1.1, false), (1.2, false), (1.3, false), (1.4, true), (3.0, true), (5.1, false), (5.2, false), (5.3, false) })
        {
            using var wide = RenderTestHarness.Render(state, 1920, 1080, time: time);
            using var tall = RenderTestHarness.Render(state, 1080, 1920, time: time);
            var main = MainBar(Wide);
            var a = wide.GetPixel((int)main.MidX, (int)main.MidY);
            var b = tall.GetPixel((int)TallBar.MidX, (int)TallBar.MidY);
            Assert.Equal(a, b);
            Assert.True(lit ? a.Red == 255 : a.Red is > 10 and < 245, $"at {time}: {a}");
            if (time is 3.0) At(TallBar, tall);
            Assert.Equal(0, tall.GetPixel(300, (int)MainBar(Tall).MidY).Red);
        }
        using var gone = RenderTestHarness.Render(state, 1080, 1920, time: 5.5);
        Assert.Equal(SKRectI.Empty, Red(gone));
    }

    // ---- the canvas decides ------------------------------------------------------------------------

    [Fact]
    public void ASpanIsJudgedWholeAndNotByItsScreens()
    {
        // three upright screens side by side are one wide canvas, and each draws its slice of the wide one
        var row = new SKSizeI(3240, 1920);
        var main = MainBar(row);
        using (var first = RenderTestHarness.Render(Show(Bar()), 1080, 1920, time: 3, reference: row))
        {
            At(main, first);
        }
        using (var second = RenderTestHarness.Render(Show(Bar()), 1080, 1920, time: 3, reference: row, origin: new SKPointI(1080, 0)))
        {
            At(SKRect.Create(main.Left - 1080, main.Top, main.Width, main.Height), second);
        }

        // three level ones on top of each other are a tall one
        var stack = new SKSizeI(1920, 3240);
        var scale = 3240 / 1920f;                                                       // the smaller of 1920/1080 and 3240/1920
        using var top = RenderTestHarness.Render(Show(Bar()), 1920, 1080, time: 3, reference: stack);
        At(SKRect.Create(1920 - 840 * scale + 200 * scale, 65 * scale, 600 * scale, 50 * scale), top);
        using var bottom = RenderTestHarness.Render(Show(Bar()), 1920, 1080, time: 3, reference: stack, origin: new SKPointI(0, 2160));
        Assert.Equal(SKRectI.Empty, Red(bottom));
    }

    [Fact]
    public void ACanvasOfItsOwnSizeDecidesOverTheScreen()
    {
        var state = Show(Bar());
        state.Pattern.Canvas.FollowOutput = false;
        (state.Pattern.Canvas.Width, state.Pattern.Canvas.Height) = (1080, 1920);
        using var bmp = RenderTestHarness.Render(state, 1920, 1080, time: 3);
        var fit = 1080 / 1920f;
        var left = (1920 - 1080 * fit) / 2;
        At(SKRect.Create(left + TallBar.Left * fit, TallBar.Top * fit, TallBar.Width * fit, TallBar.Height * fit), bmp, 1.5f);
    }

    /// <summary>Two screens with pictures of their own, "w" level and "t" upright, and a program that is <paramref name="program"/>.</summary>
    private static ShowSnapshot TwoScreens(LowerThirdDesign d, Action<PatternConfig>? program = null, long version = 1)
    {
        var state = Show(d);
        var displays = new Dictionary<string, ScreenGeometry>(StringComparer.Ordinal) { ["w"] = new(1920, 1080, "Main"), ["t"] = new(1080, 1920, "Lobby") };
        foreach (var (id, x) in new[] { ("w", 0), ("t", 6000) })
        {
            state.Output.Placements.Add(new ScreenPlacement { ScreenId = id, X = x, Enabled = true, UseCustomPattern = true });
            var own = new OutputAssignment { ScreenId = id };
            Black(own.Pattern);
            state.Independent.Add(own);
        }
        program?.Invoke(state.Pattern);
        return new ShowSnapshot { State = state, Version = version, OutputsLive = true, Rig = RigGeometry.Build(state, displays) };
    }

    private static void Monitors(PatternConfig p, params string[] screens)
    {
        p.Kind = PatternKind.Multiview;
        p.Multiview.Layout = MultiviewLayout.Grid;
        p.Multiview.Columns = screens.Length;
        p.Multiview.ShowLabels = p.Multiview.ShowTally = false;
        foreach (var id in screens) p.Multiview.Tiles.Add(new MultiviewTileConfig { Source = MultiviewSource.Screen, ScreenId = id });
    }

    /// <summary>What a tall miniature shows: the red's place in it, by the height of its picture.</summary>
    private static void IsTheTallBar(SKRectI seen, float scale, string what)
    {
        Assert.True(Math.Abs(seen.Width - 600 * scale) <= 2 && Math.Abs(seen.Height - 50 * scale) <= 2, $"{what}: {seen} is not the tall bar at {scale}");
    }

    [Fact]
    public void AMonitorShowsWhatItsScreenShows()
    {
        var snap = TwoScreens(Bar(), p => Monitors(p, "t"));
        // drawn as a wall alone, without the title that goes over the wall itself
        using var sink = new SinkState();
        using var surface = SKSurface.Create(new SKImageInfo(1600, 900, SKColorType.Bgra8888, SKAlphaType.Premul));
        var ctx = Context(new SKSizeI(1600, 900), 3);
        var f = new PatternFrame { Snapshot = snap, Config = snap.State.Pattern, Ctx = ctx, Sink = sink, Canvas = new SKSizeI(1600, 900), Palette = Palette.Resolve(snap) };
        new PatternEngine().RenderMultiview(surface.Canvas, in f, sink, snap.State.Pattern.Multiview);
        using var bmp = Bitmap(surface);
        var seen = Red(bmp);
        IsTheTallBar(seen, seen.Width / 600f, "the tile");
        Assert.True(seen.MidY < 200, $"at the head of the tile: {seen}");
    }

    [Fact]
    public void ATitleOverAMultiviewGoesByTheScreenThatShowsIt()
    {
        foreach (var size in new[] { Wide, Tall })
        {
            using var bmp = RenderTestHarness.Render(TwoScreens(Bar(), p => Monitors(p, "ghost")), size.Width, size.Height, time: 3);
            At(size == Tall ? TallBar : MainBar(size), bmp);
        }
    }

    [Fact]
    public void AFeedOfTheProgramIsWideWhileTheTallScreensOwnFeedIsTallInItsBars()
    {
        var snap = TwoScreens(Bar());
        SKBitmap Feed(string source)
        {
            using var sink = new SinkState();
            using var surface = SKSurface.Create(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul));
            NdiFrame.Render(new PatternEngine(), snap, sink, surface.Canvas, Wide, source, SinkKind.Ndi, "feed", 0, 3);
            return Bitmap(surface);
        }
        using var program = Feed("");
        At(MainBar(Wide), program);
        using var own = Feed("t");
        var seen = Red(own);
        IsTheTallBar(seen, 1080 / 1920f, "the feed");
        Assert.True(seen.Top < 60 && seen.Left > (1920 - 607) / 2, $"inside the bars at the head: {seen}");
    }

    // ---- one sink, two shapes ----------------------------------------------------------------------

    [Fact]
    public void AWallWithAWideAndATallTileKeepsBothTitlesGoing()
    {
        var d = Bar();
        var tall = LowerThirdLayouts.For(d, LowerThirdShape.Tall)!;
        d.Elements[0].Fill = LowerThirdFill.Gradient;
        var dust = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Particles);
        (dust.X, dust.Y, dust.W, dust.H) = (0, 0, 800, 100);
        var there = LowerThirdLayouts.OwnPlaceOf(tall, dust)!;
        (there.X, there.Y, there.W, there.H) = (100, 0, 300, 90);

        using var wall = new Sink(TwoScreens(d, p => Monitors(p, "w", "t")), new SKSizeI(1600, 900));
        using var level = new Sink(TwoScreens(d), Wide, "w");
        using var upright = new Sink(TwoScreens(d), Tall, "t");
        for (var i = 0; i < 60; i++)
        {
            foreach (var sink in new[] { wall, level, upright }) sink.Draw(2 + i / 60.0);
        }
        var main = wall.State.LowerThirds;
        var other = wall.State.LowerThirdLayouts;
        Assert.Equal(1, main[d.Elements[0].Id].GradientsMade);
        Assert.Equal(1, other[new LowerThirdLayoutKey(d.Elements[0].Id, LowerThirdShape.Tall)].GradientsMade);

        // each field on the wall is where it is on the screen itself, sixty frames on and never begun again
        foreach (var (mine, alone) in new[] { (main[dust.Id].Sim!, level.State.LowerThirds[dust.Id].Sim!), (other[new LowerThirdLayoutKey(dust.Id, LowerThirdShape.Tall)].Sim!, upright.State.LowerThirdLayouts[new LowerThirdLayoutKey(dust.Id, LowerThirdShape.Tall)].Sim!) })
        {
            Assert.True(mine.StepsDone >= 100, $"{mine.StepsDone} steps");
            Assert.Equal(alone.StepsDone, mine.StepsDone);
            Assert.Equal(alone.PositionOf(3), mine.PositionOf(3));
        }
        Assert.Empty(level.State.LowerThirdLayouts);
        Assert.Empty(upright.State.LowerThirds);                                          // a tall canvas made nothing for the main one
    }

    [Fact]
    public void AnEditElsewhereInTheShowDropsNoLayoutsCacheAndOneTakenAwayDropsItsOwn()
    {
        var d = Bar();
        using var wall = new Sink(TwoScreens(d, p => Monitors(p, "w", "t")), new SKSizeI(1600, 900));
        wall.Draw(3);
        var key = new LowerThirdLayoutKey(d.Elements[0].Id, LowerThirdShape.Tall);
        var kept = wall.State.LowerThirdLayouts[key];
        var main = wall.State.LowerThirds[d.Elements[0].Id];                                // compared by identity alone: words about a cache that is gone would read freed pictures

        wall.Snapshot = TwoScreens(d, p => Monitors(p, "w", "t"), version: 2);              // the sweep runs before the first tile, which is the wide one
        wall.Draw(3.1);
        Assert.True(ReferenceEquals(kept, wall.State.LowerThirdLayouts[key]), "the tall layout's cache was dropped though the design still has the layout");
        Assert.True(ReferenceEquals(main, wall.State.LowerThirds[d.Elements[0].Id]), "the main layout's cache was dropped");

        LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall);
        wall.Snapshot = TwoScreens(d, p => Monitors(p, "w", "t"), version: 3);
        wall.Draw(3.2);
        Assert.Empty(wall.State.LowerThirdLayouts);
        Assert.True(ReferenceEquals(main, wall.State.LowerThirds[d.Elements[0].Id]), "the main layout's cache was dropped");
    }

    [Fact]
    public void ACanvasThatTurnsWhileATitleIsOnGoesOnFromTheSameInstant()
    {
        using var turning = new Sink(RenderTestHarness.Snap(Show(Bar())), Wide);
        using (var before = turning.Draw(1.2)) Assert.InRange((int)before.GetPixel(300, 930).Red, 30, 225);
        turning.Turn(Tall);
        using var after = turning.Draw(1.25);
        using var alone = RenderTestHarness.Render(Show(Bar()), 1080, 1920, time: 1.25);
        Assert.Equal(alone.Bytes, after.Bytes);
        turning.Turn(Wide);
        using var back = turning.Draw(3);
        At(MainBar(Wide), back);
    }

    [Fact]
    public void BothSidesOfACrossfadeAreDrawnInTheirOwnLayout()
    {
        ShowSnapshot On(int w, int h, long version)
        {
            var state = Show(Bar());
            state.Transition.Enabled = true;
            state.Transition.Kind = TransitionKind.Dissolve;
            state.Transition.DurationMs = 1000;
            state.Pattern.Canvas.FollowOutput = false;
            (state.Pattern.Canvas.Width, state.Pattern.Canvas.Height) = (w, h);
            return RenderTestHarness.Snap(state, version);
        }
        using var sink = new Sink(On(1920, 1080, 1), Wide);
        sink.Draw(3);
        sink.Snapshot = On(1080, 1920, 2);
        sink.Draw(3.1);                                                                    // the change arms here
        using var mid = sink.Draw(3.6);
        var fit = 1080 / 1920f;
        var main = MainBar(Wide);
        var old = mid.GetPixel((int)main.Left + 20, (int)main.MidY).Red;
        var tall = mid.GetPixel((int)((1920 - 1080 * fit) / 2 + TallBar.MidX * fit), (int)(TallBar.MidY * fit)).Red;
        Assert.InRange(old, 60, 200);
        Assert.InRange(tall, 60, 200);
        using var end = sink.Draw(4.5);
        Assert.True(end.GetPixel((int)main.Left + 20, (int)main.MidY).Red < 20);
    }

    [Fact]
    public void ACrossfadeBetweenADesignWithALayoutAndTheSameOneWithoutKeepsWhatBothDrawWith()
    {
        // One title on both sides, and one that is on one side alone: neither side throws away what the other draws with.
        ShowSnapshot On(bool tall, string colour, long version, LowerThirdDesign d)
        {
            var state = Show(d);
            state.Transition.Enabled = true;
            state.Transition.Kind = TransitionKind.Dissolve;
            state.Transition.DurationMs = 1000;
            state.Pattern.FlatField.Color = colour;
            Assert.Equal(tall, LowerThirdLayouts.For(d, LowerThirdShape.Tall) is not null);
            return RenderTestHarness.Snap(state, version);
        }
        var with = Bar();
        var without = with.Clone(newId: false);
        LowerThirdDesigner.RemoveLayout(without, LowerThirdShape.Tall);
        var other = Bar(tall: false);
        var key = new LowerThirdLayoutKey(with.Elements[0].Id, LowerThirdShape.Tall);

        using var sink = new Sink(On(false, "#000000", 1, without), Tall);
        sink.Draw(3).Dispose();
        var main = sink.State.LowerThirds[key.ElementId];
        sink.Snapshot = On(true, "#000020", 2, with);
        sink.Draw(3.1).Dispose();                                                          // the change arms here
        var made = sink.State.LowerThirdLayouts[key];
        foreach (var at in new[] { 3.3, 3.5, 3.7, 3.9 })
        {
            sink.Draw(at).Dispose();
            Assert.True(ReferenceEquals(made, sink.State.LowerThirdLayouts.GetValueOrDefault(key)), $"the tall layout's cache was made again at {at}");
            Assert.True(ReferenceEquals(main, sink.State.LowerThirds.GetValueOrDefault(key.ElementId)), $"the main layout's cache was made again at {at}");
        }
        sink.Draw(4.3).Dispose();
        Assert.Same(made, sink.State.LowerThirdLayouts[key]);

        sink.Snapshot = On(false, "#200000", 3, other);
        sink.Draw(5).Dispose();
        var arriving = sink.State.LowerThirds[other.Elements[0].Id];
        sink.Draw(5.4).Dispose();
        Assert.True(ReferenceEquals(arriving, sink.State.LowerThirds.GetValueOrDefault(other.Elements[0].Id)), "the arriving design's cache was made again");
        Assert.True(ReferenceEquals(made, sink.State.LowerThirdLayouts.GetValueOrDefault(key)), "the leaving design's cache was made again");
        sink.Draw(6.2).Dispose();                                                          // over: what only the old picture drew is let go
        Assert.Empty(sink.State.LowerThirdLayouts);
        Assert.Equal(new[] { other.Elements[0].Id }, sink.State.LowerThirds.Keys);
    }

    // ---- what it costs, and what fails -------------------------------------------------------------

    [Fact]
    public void ALayoutAddsNothingToWhatAHeldFrameAllocates()
    {
        ShowSnapshot Of(bool layout)
        {
            var d = LowerThirdPresets.Create("Corporate");
            d.PersonName = "Jane Doe";
            if (layout) LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!.ScalePct = 100;
            return RenderTestHarness.Snap(Show(d));
        }
        using var without = new Sink(Of(false), Tall);
        using var with = new Sink(Of(true), Tall);
        without.Held(10);
        with.Held(10);
        long expected = 0, actual = -1;
        for (var i = 0; i < 30 && expected != actual; i++)
        {
            expected = ThreadBytes.Allocating(() => without.Held(20));
            actual = ThreadBytes.Allocating(() => with.Held(20));
        }
        Assert.Equal(expected, actual);
        Assert.NotEmpty(with.State.LowerThirdLayouts);
    }

    [Fact]
    public void APieceThatDoesNotDrawInTheTallLayoutStopsTheExportAtThatSize()
    {
        var d = Bar();
        d.HoldMs = 1000;
        var request = new ExportRequest { Design = d, People = new[] { new LowerThirdEntry { Name = "Jane Doe" } }, Brand = new BrandKit(), Sizes = new[] { new ExportSize(1080, 1920) }, Folder = "out" };
        var plan = LowerThirdExport.Plan(request);
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        plan.People[0].Design.Elements.Add(new LowerThirdElement { Name = "Swirl", Kind = LowerThirdElementKind.Fractal, W = 100, H = 100, Fractal = null! });
        var ex = Assert.Throws<ExportDrawException>(() => LowerThirdExport.Draw(plan, new Nowhere(), null, null, CancellationToken.None));
        Assert.Equal("p0001: 'Swirl' could not be drawn", ex.Message);
    }

    private sealed class Nowhere : IExportFiles
    {
        public void Write(string path, ReadOnlySpan<byte> bytes) { }
    }

    // ---- the bench ---------------------------------------------------------------------------------

    private static RenderContext Context(SKSizeI size, double time, string? screenId = null) => new()
    {
        ViewportSize = size, ReferenceSize = size, Time = time, Now = new DateTime(2026, 8, 29, 12, 0, 0), UtcNow = RenderTestHarness.FixedUtcNow,
        Sink = SinkKind.Ndi, SinkIndex = 1, SinkLabel = "test", ScreenId = screenId,
    };

    private static SKBitmap Bitmap(SKSurface surface)
    {
        surface.Canvas.Flush();
        using var image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    /// <summary>One sink that goes on from frame to frame.</summary>
    private sealed class Sink : IDisposable
    {
        private readonly PatternEngine _engine = new();
        private readonly string? _screenId;
        private SKSizeI _size;
        private SKSurface _surface;

        public Sink(ShowSnapshot snap, SKSizeI size, string? screenId = null)
        {
            Snapshot = snap;
            _size = size;
            _screenId = screenId;
            _surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        }

        public SinkState State { get; } = new();

        public ShowSnapshot Snapshot { get; set; }

        public void Turn(SKSizeI size)
        {
            _size = size;
            _surface.Dispose();
            _surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        }

        public SKBitmap Draw(double time)
        {
            Frame(time);
            return Bitmap(_surface);
        }

        public void Held(int frames)
        {
            for (var i = 0; i < frames; i++) Frame(3);
        }

        private void Frame(double time)
        {
            var ctx = Context(_size, time, _screenId);
            _engine.Render(_surface.Canvas, Snapshot, in ctx, State);
        }

        public void Dispose()
        {
            State.Dispose();
            _surface.Dispose();
        }
    }
}
