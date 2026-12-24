using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Assistant;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>Who on the desk is told that a lower third runs past the side of a screen: the page, the replies, STATE, the Super Check and through it the Eye and the assistant, and the cues; and no person's name in any of them.</summary>
public class LowerThirdReadersTests
{
    private const string Canary = "Zq Canary Person";

    /// <summary>A level screen, 1, and an upright one, 2, both on.</summary>
    private static void Rig(TestApp.Booted b)
    {
        var fakes = new List<ScreenInfo>
        {
            new("w", "Main", new Avalonia.PixelRect(0, 0, 1920, 1080), 1.0, true, 0),
            new("t", "Lobby", new Avalonia.PixelRect(4400, 0, 1080, 1920), 1.0, false, 1),
        };
        b.Services.Screens.All.Clear();
        foreach (var s in fakes) b.Services.Screens.All.Add(s);
        b.Vm.State.Output.Placements.Clear();
        b.Vm.ReconcilePlacements(fakes);
        foreach (var p in b.Vm.State.Output.Placements)
        {
            (p.X, p.Y) = p.ScreenId == "w" ? (0, 0) : (6000, 0);
            p.Enabled = true;
        }
        Dispatcher.UIThread.RunJobs();
    }

    private static ScreenPlacement Upright(TestApp.Booted b) => b.Vm.State.Output.Placements.First(p => p.ScreenId == "t");

    private static CheckRow? Row(TestApp.Booted b) => b.Services.AttentionRows().SingleOrDefault(r => r.Item == "Layouts");

    private static string Do(TestApp.Booted b, ShowActionKind kind, string target = "", string value = "")
    {
        var said = b.Services.Actions.Execute(new ShowAction(kind, target, value), ActionOrigin.Desk);
        Dispatcher.UIThread.RunJobs();
        Assert.True(said.Ok, said.Message);
        return said.Message;
    }

    [AvaloniaFact]
    public void TheUprightScreenIsSaidEverywhereUntilTheLayoutIsAdded()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var clean = vm.NewLowerThird("Clean");
            var router = new CommandRouter(b.Services);
            Assert.Equal($"Lower third 'Clean' on.", Do(b, ShowActionKind.LowerThirdShow, clean.Id));          // nothing upright: today's words
            Do(b, ShowActionKind.LowerThirdHide);
            Assert.Contains("\"lowerThirdNote\":\"\"", router.StateJson(), StringComparison.Ordinal);

            Rig(b);
            var words = vm.LowerThirdLayoutNote;
            Assert.StartsWith("'Clean' has no tall layout: on 2 · ", words, StringComparison.Ordinal);
            Assert.EndsWith("(1080x1920) it draws the main one, which runs 733 px past the side.", words, StringComparison.Ordinal);
            var row = Row(b)!;
            Assert.Equal(CheckLight.Amber, row.Light);
            Assert.StartsWith(words, row.Note, StringComparison.Ordinal);
            Assert.Contains(b.Services.GatherFacts().Attention, a => a.Contains(words, StringComparison.Ordinal));
            Assert.Equal(words, b.Services.ValidationContext.LayoutTrouble!(clean.Id));

            Assert.Equal("Lower third 'Clean' on — main layout on 1 tall output, past the side.", Do(b, ShowActionKind.LowerThirdShow, clean.Id));
            var state = router.StateJson();
            Assert.Contains("\"lowerThirds\":[{\"n\":1,\"name\":\"Clean\"}]", state, StringComparison.Ordinal);
            using (var json = System.Text.Json.JsonDocument.Parse(state))
            {
                Assert.Equal(words, json.RootElement.GetProperty("lowerThirdNote").GetString());
                var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToList();
                Assert.Equal("lowerThirdHoldMs", names[names.IndexOf("lowerThirdNote") - 1]);
            }
            Assert.Equal("Lower third 'Clean' on for 5 s — it leaves by itself — main layout on 1 tall output, past the side.", Do(b, ShowActionKind.LowerThirdShowFor, clean.Id, "5"));
            Assert.Contains("Lower thirds on the screens: " + words, ShowBrief.Summarise(vm.State, b.Services.GatherFacts()), StringComparison.Ordinal);

            // A screen that is off is nobody's audience.
            Upright(b).Enabled = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("", vm.LowerThirdLayoutNote);
            Assert.Null(Row(b));
            Upright(b).Enabled = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(words, vm.LowerThirdLayoutNote);

            // The button beside the sentence mends it, with no restart.
            vm.LayoutShape = LowerThirdShape.Tall;
            vm.LayoutEditCommand.Execute("add");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("", vm.LowerThirdLayoutNote);
            Assert.Null(Row(b));
            Assert.Contains("\"lowerThirds\":[{\"n\":1,\"name\":\"Clean\",\"layouts\":[\"tall\"]}]", router.StateJson(), StringComparison.Ordinal);
            Assert.Contains("\"lowerThirdNote\":\"\"", router.StateJson(), StringComparison.Ordinal);
            Assert.Equal("Lower third 'Clean' on.", Do(b, ShowActionKind.LowerThirdShow, clean.Id));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WithEditSafeOnTheNoteIsTheAirsAndTheTakeSaysWhatItPutOn()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            Rig(b);
            var clean = vm.NewLowerThird("Clean");
            Do(b, ShowActionKind.LowerThirdShow, clean.Id);
            vm.IsSandboxActive = true;
            Dispatcher.UIThread.RunJobs();
            LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall);
            Dispatcher.UIThread.RunJobs();

            // The edit has its layout, the audience has not.
            var router = new CommandRouter(b.Services);
            Assert.Equal("", vm.LowerThirdLayoutNote);
            Assert.Contains("733 px past the side", System.Text.Json.JsonDocument.Parse(router.StateJson()).RootElement.GetProperty("lowerThirdNote").GetString(), StringComparison.Ordinal);
            Assert.StartsWith("on air: 'Clean'", Row(b)!.Note, StringComparison.Ordinal);
            Assert.EndsWith(" FIX: put the edit on air with UPDATE ON AIR on the Lower thirds page.", Row(b)!.Note, StringComparison.Ordinal);
            Assert.Equal("Lower third 'Clean' updated on air.", Do(b, ShowActionKind.LowerThirdUpdate));
            Assert.Contains("\"lowerThirdNote\":\"\"", router.StateJson(), StringComparison.Ordinal);
            Assert.Null(Row(b));

            LowerThirdDesigner.RemoveLayout(clean, LowerThirdShape.Tall);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("\"lowerThirdNote\":\"\"", router.StateJson(), StringComparison.Ordinal);          // the edit alone lost it
            Assert.Equal("Lower third 'Clean' updated on air — main layout on 1 tall output, past the side.", Do(b, ShowActionKind.LowerThirdUpdate));
            Do(b, ShowActionKind.LowerThirdPreview, clean.Id);
            Assert.Equal("Lower third 'Clean' taken to air — Jane Doe — main layout on 1 tall output, past the side.", Do(b, ShowActionKind.LowerThirdTake));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ATitleThatHasLeftByItselfIsNobodysTrouble()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            Rig(b);
            var star = vm.NewLowerThird("Clean");
            LowerThirdDesigner.AddLayout(star, LowerThirdShape.Tall);
            var clean = vm.NewLowerThird("Clean");
            vm.IsSandboxActive = true;
            Dispatcher.UIThread.RunJobs();
            Do(b, ShowActionKind.LowerThirdShowFor, clean.Id, "1");
            vm.SelectedLowerThird = star;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("on air: ", Row(b)!.Note, StringComparison.Ordinal);
            Assert.NotEmpty(b.Services.GatherFacts().LowerThirdLayouts);

            // Nothing is edited and nothing published: the clock alone takes it off.
            var version = b.Services.Bus.Current.Version;
            var until = DateTime.UtcNow.AddSeconds(20);
            while (LowerThirdClock.IsLive(b.Services.AirState.LowerThirds, ShowClock.UtcNow) && DateTime.UtcNow < until) Thread.Sleep(50);
            Assert.Equal(version, b.Services.Bus.Current.Version);
            Assert.True(b.Services.AirState.LowerThirds.IsShowing);
            Assert.Contains("\"lowerThirdNote\":\"\"", new CommandRouter(b.Services).StateJson(), StringComparison.Ordinal);
            Assert.NotEqual(CheckLight.Amber, Row(b)?.Light);
            Assert.Empty(b.Services.GatherFacts().LowerThirdLayouts);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>What the output windows open is what is read: each canvas once, at the size the screens on it lay their picture out on.</summary>
    [Theory]
    [InlineData("wide, tall", "0")]
    [InlineData("wide, tall", "1")]
    [InlineData("wide, tall", "")]
    [InlineData("tall, tall, tall", "2")]
    [InlineData("tall, tall, tall", "1")]
    [InlineData("tall, tall, tall", "0")]
    [InlineData("tall, tall, tall", "0, 1")]
    [InlineData("tall, tall, tall", "", true)]
    [InlineData("tall, tall, tall", "2", true)]
    public void TheCanvasesReadAreThoseTheOutputWindowsOpen(string shapes, string off, bool masks = false)
    {
        var state = new ShowState();
        state.Ndi.Senders.Clear();
        state.Pattern.Canvas.FollowOutput = true;
        var screens = new List<ScreenInfo>();
        var x = 0;
        foreach (var shape in shapes.Split(", "))
        {
            var id = "s" + screens.Count;
            var (w, h) = shape == "wide" ? (1920, 1080) : (1080, 1920);
            screens.Add(new ScreenInfo(id, id, new Avalonia.PixelRect(x, 0, w, h), 1.0, false, screens.Count));
            state.Output.Placements.Add(new ScreenPlacement { ScreenId = id, X = x, Enabled = !off.Split(", ").Contains(screens.Count - 1 + ""), BlendMaskPath = masks ? "mask.png" : "" });
            x += masks ? w - 100 : w;
        }
        state.Output.CanvasNames.Add(new CanvasNameConfig { MemberKey = "s0+s1", SeamGapX = 40 });
        var rig = RigGeometry.Build(state, screens.ToDictionary(s => s.Id, s => new ScreenGeometry(s.Bounds.Width, s.Bounds.Height, s.Label)));
        var read = Patterns.Rendering.ShapeCanvases.Of(new ShowSnapshot { State = state, Version = 1, Rig = rig });

        var open = OutputWindowManager.BuildViewports(state.Output.Placements, screens, canvases: state.Output.CanvasNames)
            .GroupBy(v => v.Viewport.ScreenId)
            .Select(g => g.First().Viewport).Select(v => v.ReferenceSize.IsEmpty ? (v.RasterRegion.Width, v.RasterRegion.Height) : (v.ReferenceSize.Width, v.ReferenceSize.Height));
        Assert.Equal(open.Order(), read.Select(c => (c.Width, c.Height)).Order());
        Assert.NotEmpty(read);
    }

    [AvaloniaFact]
    public void NoPersonIsNamedInAnyOfThem()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            Rig(b);
            var clean = vm.NewLowerThird("Clean");
            vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = Canary, Role = "Zq Canary Role" });
            Do(b, ShowActionKind.LowerThirdShow, clean.Id, "1");
            var report = b.Services.Layouts.Report;
            var said = report.Sentences(pastAlone: false)
                .Append(vm.LowerThirdLayoutNote).Append(Row(b)!.ToString()).Append(report.OnAir(clean.Id)).Append(report.PastOf(clean.Id))
                .Concat(b.Services.GatherFacts().LowerThirdLayouts).ToList();
            Assert.Contains("733 px", report.OnAir(clean.Id), StringComparison.Ordinal);
            Assert.All(said, w => Assert.DoesNotContain("Canary", w, StringComparison.Ordinal));
        }
        finally
        {
            b.Dispose();
        }
    }
}
