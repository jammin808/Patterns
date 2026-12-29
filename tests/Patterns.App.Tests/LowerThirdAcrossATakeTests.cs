using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>A TAKE of a picture leaves the title the audience has as it stands: what EDIT SAFE copied from the air when it opened is no preview.</summary>
public class LowerThirdAcrossATakeTests
{
    /// <summary>'Headshot' and 'Neon', there and gone at once, Jane, Sam and Ann in the list, and a clip whose end the test says.</summary>
    private static (TestApp.Booted Desk, AudioFakes Fakes, StingerItemConfig Clip) Boot([System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerMemberName] string member = "")
    {
        var b = TestApp.Boot(callerFile: file, callerMember: member);
        var fakes = AudioFakes.Install(b);
        b.Vm.IsSandboxActive = false;
        b.Vm.State.Switcher.EditSafeByDefault = true;                                   // open again after every take, as the desk ships
        b.Vm.State.Transition.Enabled = false;
        b.Vm.State.Pattern.Kind = PatternKind.Grid;
        foreach (var preset in new[] { "Headshot", "Neon" })
        {
            var d = b.Vm.NewLowerThird(preset);
            (d.InMs, d.OutMs, d.Timed) = (0, 0, false);
        }
        foreach (var name in new[] { "Jane", "Sam", "Ann" }) b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name });
        var clip = new StingerItemConfig { Path = AudioFakes.TempFile(b, "sting.mp4", file, member), Name = "Sting" };
        b.Vm.State.Stingers.Items.Add(clip);
        Dispatcher.UIThread.RunJobs();
        return (b, fakes, clip);
    }

    private static void Do(TestApp.Booted b, string line)
    {
        Assert.StartsWith("OK", TestApp.Pump(new CommandRouter(b.Services).ExecuteAsync(ControlProtocol.Parse(line))), StringComparison.Ordinal);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The show as it stands, with another picture, kept as a look; the picture on the desk is as before.</summary>
    private static LookConfig Look(TestApp.Booted b, string name, PatternKind picture)
    {
        var was = b.Vm.State.Pattern.Kind;
        b.Vm.State.Pattern.Kind = picture;
        b.Vm.Show.NewLookName = name;
        b.Vm.Show.SaveLookCommand.Execute(null);
        b.Vm.State.Pattern.Kind = was;
        Dispatcher.UIThread.RunJobs();
        return b.Vm.State.LooksAndCues.Looks.Single(l => l.Name == name);
    }

    private static void EditSafe(TestApp.Booted b)
    {
        b.Vm.IsSandboxActive = true;
        Dispatcher.UIThread.RunJobs();
    }

    private static void TakeAnotherPicture(TestApp.Booted b)
    {
        b.Vm.State.Pattern.Kind = b.Vm.State.Pattern.Kind == PatternKind.Grid ? PatternKind.ColorBars : PatternKind.Grid;
        Dispatcher.UIThread.RunJobs();
        Assert.True(b.Services.Actions.Execute(ShowActionKind.Take, ActionOrigin.Desk).Ok);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(b.Vm.State.Pattern.Kind, b.Services.AirState.Pattern.Kind);
        Assert.True(b.Services.Sandbox.Active);
    }

    /// <summary>The title a list of titles shows now, and who is in it; "" with none.</summary>
    private static string Shown(LowerThirdsConfig lowers)
        => LowerThirdClock.IsLive(lowers, ShowClock.UtcNow) && lowers.Active is { } on ? $"{on.Name}, {on.PersonName}" : "";

    /// <summary>What changed on the air since EDIT SAFE opened stands after the next take, whichever way it changed.</summary>
    [AvaloniaTheory]
    [InlineData("LT OFF", "")]
    [InlineData("LT Neon WITH Sam", "Neon, Sam")]
    [InlineData("LT Headshot WITH Sam", "Headshot, Sam")]
    [InlineData("LT Headshot WITH Sam|LT Headshot WITH Ann", "Headshot, Ann")]
    [InlineData("LT Headshot WITH Sam|LT OFF", "")]
    [InlineData("LT Neon WITH Sam|LT OFF|LT Headshot WITH Ann", "Headshot, Ann")]
    public void TheAudiencesTitleStandsThroughATake(string lines, string after)
    {
        var (b, _, _) = Boot();
        try
        {
            Do(b, "LT Headshot WITH Jane");
            EditSafe(b);
            for (var round = 0; round < 2; round++)                                     // opened by hand, and open again after a take
            {
                foreach (var line in lines.Split('|')) Do(b, line);
                Assert.Equal(after, Shown(b.Services.AirState.LowerThirds));
                Assert.False(b.Services.LowerThirdInPreview());
                Assert.Contains(Shown(b.Vm.State.LowerThirds), new[] { "", after });    // no title the audience no longer has
                var since = b.Services.AirState.LowerThirds.ShownAtUtc;
                TakeAnotherPicture(b);
                Assert.Equal(after, Shown(b.Services.AirState.LowerThirds));
                if (after.Length > 0) Assert.Equal(since, b.Services.AirState.LowerThirds.ShownAtUtc);
                Do(b, "LT Headshot WITH Jane");
                TakeAnotherPicture(b);
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A sting that is the way to the next picture takes the preview by itself as its clip ends.</summary>
    [AvaloniaTheory]
    [InlineData("LT Neon WITH Sam", "Neon, Sam")]
    [InlineData("LT Headshot WITH Sam|LT OFF", "")]
    public void TheAudiencesTitleStandsThroughAStingThatTakes(string lines, string after)
    {
        var (b, fakes, clip) = Boot();
        try
        {
            (clip.Kind, clip.After) = (StingerKind.Sting, StingerAfter.Take);
            Do(b, "LT Headshot WITH Jane");
            EditSafe(b);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            Dispatcher.UIThread.RunJobs();
            Assert.True(b.Services.Actions.Execute(ShowActionKind.StingerFire, ActionOrigin.Desk, clip.Id).Ok);
            Dispatcher.UIThread.RunJobs();
            Assert.True(b.Services.Stingers.ClipActive);
            foreach (var line in lines.Split('|')) Do(b, line);
            fakes.Sources.Last(s => s.Wanted.Target == clip.Path).Ended = true;
            b.Services.Stingers.Poll();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(PatternKind.ColorBars, b.Services.AirState.Pattern.Kind);
            Assert.Equal(after, Shown(b.Services.AirState.LowerThirds));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>One publish carries an edit of the air and what the preview follows of it: the outputs read a look's own fade, wipe or cut by the version it was asked for.</summary>
    [AvaloniaTheory]
    [InlineData("2500")]
    [InlineData("wipe 800")]
    [InlineData("cut")]
    public void ALookKeepsItsOwnMoveWhileThePreviewFollowsTheAir(string move)
    {
        var (b, _, _) = Boot();
        try
        {
            var bars = Look(b, "Bars", PatternKind.ColorBars);
            b.Vm.State.Transition.Enabled = true;
            Do(b, "LT Headshot WITH Jane");
            EditSafe(b);
            var before = b.Services.Bus.Current.Version;
            Assert.True(b.Services.Actions.Execute(ShowActionKind.ApplyLook, ActionOrigin.Desk, bars.Id, move).Ok);
            var air = b.Services.Bus.Current;
            Assert.True(air.Version > before);
            Assert.Equal(("", ""), (Shown(air.State.LowerThirds), Shown(b.Vm.State.LowerThirds)));
            if (move == "cut") Assert.Equal(air.Version, air.CutAtVersion);
            else Assert.Equal(move == "2500" ? 2.5 : 0.8, air.FadeSecondsFor(air.Version));
            if (move == "wipe 800") Assert.Equal(TransitionKind.Wipe, air.TransitionKindFor(air.Version));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A look that is loaded into the preview brings the title it names, also when the air had that one up at the time and has another since. Taken off the air, it stays off.</summary>
    [AvaloniaTheory]
    [InlineData("LT Neon WITH Sam", "Headshot, Jane")]
    [InlineData("LT Neon WITH Sam|LT OFF", "Headshot, Jane")]
    [InlineData("LT OFF", "")]
    [InlineData("LT Neon WITH Sam|LT Headshot WITH Ann", "Headshot, Jane")]
    [InlineData("LT Headshot WITH Sam", "Headshot, Sam")]
    public void ALookInThePreviewKeepsItsTitle(string lines, string after)
    {
        var (b, _, _) = Boot();
        try
        {
            Do(b, "LT Headshot WITH Jane");
            var panel = Look(b, "Panel", PatternKind.ColorBars);
            EditSafe(b);
            Assert.True(b.Services.Actions.Execute(ShowActionKind.ApplyLookToPreview, ActionOrigin.Desk, panel.Id).Ok);
            foreach (var line in lines.Split('|')) Do(b, line);
            Assert.Equal(after, Shown(b.Vm.State.LowerThirds));
            var same = Shown(b.Services.AirState.LowerThirds) == after;                 // the design the look names is the one that is up: nothing arrives again
            Assert.Equal(!same, b.Services.LowerThirdInPreview());
            var since = b.Services.AirState.LowerThirds.ShownAtUtc;
            Assert.True(b.Services.Actions.Execute(ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(PatternKind.ColorBars, b.Services.AirState.Pattern.Kind);
            Assert.Equal(after, Shown(b.Services.AirState.LowerThirds));
            if (same) Assert.Equal(since, b.Services.AirState.LowerThirds.ShownAtUtc);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A title that was put in the preview is not the air's: it stays there whatever the air does, and the take brings it.</summary>
    [AvaloniaTheory]
    [InlineData("LT OFF")]
    [InlineData("LT Headshot WITH Ann")]
    public void ATitleThatIsInThePreviewGoesWithTheTake(string line)
    {
        var (b, _, _) = Boot();
        try
        {
            Do(b, "LT Headshot WITH Jane");
            EditSafe(b);
            Do(b, "LT PREVIEW Neon WITH Sam");
            Do(b, line);
            Assert.True(b.Services.LowerThirdInPreview());
            Assert.Equal("Neon, Sam", Shown(b.Vm.State.LowerThirds));
            TakeAnotherPicture(b);
            Assert.Equal("Neon, Sam", Shown(b.Services.AirState.LowerThirds));
        }
        finally
        {
            b.Dispose();
        }
    }
}
