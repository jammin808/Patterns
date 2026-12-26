using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>The canvases the desk's reading of the layouts is made from: every output that is on, as its own sink lays its picture out, and beside the box the renderer gives.</summary>
public class ShapeCanvasesTests
{
    private static readonly Dictionary<string, ScreenGeometry> Displays = new(StringComparer.Ordinal)
    {
        ["w"] = new(1920, 1080, "Main"),
        ["t"] = new(1080, 1920, "Lobby"),
        ["w2"] = new(1920, 1080, "Side"),
    };

    private static ShowSnapshot Show(Action<ShowState>? set = null)
    {
        var state = new ShowState();
        state.Ndi.Senders.Clear();
        state.Pattern.Canvas.FollowOutput = true;
        foreach (var (id, x) in new[] { ("w", 0), ("t", 6000) }) state.Output.Placements.Add(new ScreenPlacement { ScreenId = id, X = x, Enabled = true });
        set?.Invoke(state);
        return new ShowSnapshot { State = state, Version = 1, Rig = RigGeometry.Build(state, Displays) };
    }

    private static string Words(ShowSnapshot show) => string.Join(" | ", ShapeCanvases.Of(show));

    [Fact]
    public void EveryOutputThatIsOnCountsByItsCanvasAndOneThatIsOffDoesNot()
    {
        Assert.Equal("1 · Main (1920x1080) | 2 · Lobby (1080x1920)", Words(Show()));
        Assert.Equal("1 · Main (1920x1080)", Words(Show(s => s.Output.Placements[1].Enabled = false)));
        Assert.Equal("", Words(Show(s => s.Output.Placements.Clear())));
    }

    [Fact]
    public void AWallIsOneCanvasOfItsWholeSpan()
    {
        var wall = Show(s =>
        {
            s.Output.Placements[1].X = 1920;
            s.Output.Placements[1].Y = 0;
        });
        var on = Assert.Single(ShapeCanvases.Of(wall));
        Assert.Equal((3000, 1920, LowerThirdShape.Wide), (on.Width, on.Height, on.Shape));
    }

    [Fact]
    public void AWallWithAMemberOffIsWhatIsLeftOfItAndSaysItsScreens()
    {
        ShowSnapshot Wall(string off) => Show(s =>
        {
            s.Output.Placements[1].X = 1920;
            if (off.Length > 0) s.Output.Placements.First(p => p.ScreenId == off).Enabled = false;
        });
        Assert.Equal("A · Canvas A (3000x1920)", Words(Wall("")));
        Assert.Equal("2 · Lobby (1080x1920)", Words(Wall("w")));                       // numbered as on the wall
        Assert.Equal("1 · Main (1920x1080)", Words(Wall("t")));
        var clean = LowerThirdPresets.Create("Clean");
        Assert.Equal(733, Assert.Single(LowerThirdLayoutRead.Read(new[] { clean }, ShapeCanvases.Of(Wall("w")))).PastPx);

        // A planned neighbour has no window: the screen that is there is open by itself, and the wall is what the two will make.
        var planned = Show(s =>
        {
            s.Output.Placements[1].X = 1920;
            (s.Output.Placements[0].Planned, s.Output.Placements[0].PlannedWidth, s.Output.Placements[0].PlannedHeight) = (true, 1920, 1080);
        });
        Assert.Equal("2 · Lobby (1080x1920) | A · Canvas A (3000x1920)", Words(planned));
    }

    /// <summary>A pattern of a size of its own is laid out with the dead strips the wall has when it is drawn: what is left of a wall has none there.</summary>
    [Fact]
    public void WhatIsLeftOfAWallHasTheGapsItIsDrawnWith()
    {
        ShowSnapshot Wall(bool whole) => Show(s =>
        {
            s.Output.Placements[1].X = 1920;
            s.Output.Placements.Add(new ScreenPlacement { ScreenId = "w2", X = 3000, Enabled = whole });
            foreach (var key in new[] { "t+w", "t+w+w2" }) s.Output.CanvasNames.Add(new CanvasNameConfig { MemberKey = key, SeamGapX = 40 });
            s.Pattern.Kind = PatternKind.LedWall;
            (s.Pattern.LedWall.DefineByCanvas, s.Pattern.LedWall.CanvasWidth, s.Pattern.LedWall.CanvasHeight) = (true, whole ? 4920 : 3000, 1920);
        });
        foreach (var whole in new[] { true, false })
        {
            var show = Wall(whole);
            var target = whole ? "t+w+w2" : "t+w";
            var on = Assert.Single(ShapeCanvases.Of(show));
            var drawn = CanvasResolver.Resolve(show.State.Pattern, default, show.Rig.GapsOf(target));
            Assert.Equal((drawn.Width, drawn.Height), (on.Width, on.Height));
            Assert.Equal(whole ? 5000 : 3000, on.Width);
        }
    }

    [Fact]
    public void TheCanvasOfThePictureDecidesAndNotTheScreens()
    {
        // The tall screen shows a wide picture of a size of its own: its title is laid out on that.
        var fixedSize = Show(s =>
        {
            s.Pattern.Canvas.FollowOutput = false;
            s.Pattern.Canvas.Width = 1920;
            s.Pattern.Canvas.Height = 1080;
        });
        Assert.All(ShapeCanvases.Of(fixedSize), c => Assert.Equal(LowerThirdShape.Wide, c.Shape));

        // A screen with the multiview draws the title over it, on that screen's own canvas.
        var monitors = Show(s => s.Pattern.Kind = PatternKind.Multiview);
        Assert.Equal("1 · Main (1920x1080) | 2 · Lobby (1080x1920)", Words(monitors));
    }

    [Fact]
    public void AFeedOfTheProgramCountsByItsFrame()
    {
        var show = Show(s =>
        {
            s.Ndi.Senders.Add(new NdiSenderConfig { Name = "Upright", Width = 1080, Height = 1920, Enabled = true, SourceScreenId = "" });
            s.Ndi.Senders.Add(new NdiSenderConfig { Name = "Off", Width = 1080, Height = 1920, Enabled = false, SourceScreenId = "" });
            s.Ndi.Senders.Add(new NdiSenderConfig { Name = "Mirror", Width = 1080, Height = 1920, Enabled = true, SourceScreenId = "w" });
        });
        Assert.Equal("NDI Upright (1080x1920)", ShapeCanvases.Of(show).Select(c => c.ToString()).Single(c => c.StartsWith("NDI", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Clean")]
    [InlineData("Corporate")]
    [InlineData("Broadcast")]
    public void ThePixelsSaidAreTheRenderersBox(string preset)
    {
        var design = LowerThirdPresets.Create(preset);
        var show = Show(s => s.LowerThirds.Designs.Add(design));
        foreach (var found in LowerThirdLayoutRead.Read(new[] { design }, ShapeCanvases.Of(show)))
        {
            var box = LowerThirdRenderer.BoxOf(design, new SKSizeI(found.On.Width, found.On.Height), out _);
            Assert.Equal((int)Math.Round(Math.Max(0, Math.Max(-box.Left, box.Right - found.On.Width))), found.PastPx);
        }
    }
}
