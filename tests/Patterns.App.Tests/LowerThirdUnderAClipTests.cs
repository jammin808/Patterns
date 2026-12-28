using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>A clip covers the picture and never the title: whatever became of the title while the clip had the screens is what stands when it ends.</summary>
public class LowerThirdUnderAClipTests
{
    /// <summary>'Clean' and 'Neon', a grid on the programme and a clip to fire; the clip's decoder is a fake whose end the test says.</summary>
    private static (TestApp.Booted Desk, AudioFakes Fakes, StingerItemConfig Clip) Boot(bool editSafe, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerMemberName] string member = "")
    {
        var b = TestApp.Boot(callerFile: file, callerMember: member);
        var fakes = AudioFakes.Install(b);
        b.Vm.IsSandboxActive = false;
        b.Vm.State.Transition.Enabled = false;
        b.Vm.State.Pattern.Kind = PatternKind.Grid;
        foreach (var preset in new[] { "Clean", "Neon" })
        {
            var d = b.Vm.NewLowerThird(preset);
            (d.InMs, d.OutMs, d.Timed) = (0, 0, false);
        }
        var clip = new StingerItemConfig { Path = AudioFakes.TempFile(b, "sting.mp4", file, member), Name = "Sting" };
        b.Vm.State.Stingers.Items.Add(clip);
        b.Vm.IsSandboxActive = editSafe;
        Dispatcher.UIThread.RunJobs();
        return (b, fakes, clip);
    }

    private static void Do(TestApp.Booted b, string line)
    {
        Assert.StartsWith("OK", TestApp.Pump(new CommandRouter(b.Services).ExecuteAsync(ControlProtocol.Parse(line))), StringComparison.Ordinal);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Fire(TestApp.Booted b, StingerItemConfig clip)
    {
        Assert.True(b.Services.Actions.Execute(ShowActionKind.StingerFire, ActionOrigin.Desk, clip.Id).Ok);
        Dispatcher.UIThread.RunJobs();
        Assert.True(b.Services.Stingers.ClipActive);
    }

    private static void End(TestApp.Booted b, AudioFakes fakes, StingerItemConfig clip)
    {
        fakes.Sources.Last(s => s.Wanted.Target == clip.Path).Ended = true;
        b.Services.Stingers.Poll();
        Dispatcher.UIThread.RunJobs();
        Assert.False(b.Services.Stingers.OwnsScreens);
        Assert.Equal(PatternKind.Grid, b.Services.AirState.Pattern.Kind);
    }

    /// <summary>The title the audience sees now, by name; "" with none.</summary>
    private static string OnAir(TestApp.Booted b)
        => b.Services.AirState.LowerThirds is var air && LowerThirdClock.IsLive(air, ShowClock.UtcNow) ? air.Active!.Name : "";

    [AvaloniaTheory]
    [InlineData("wire", false)]
    [InlineData("wire", true)]
    [InlineData("desk", false)]
    [InlineData("desk", true)]
    [InlineData("cue", false)]
    [InlineData("cue", true)]
    [InlineData("stop all", false)]
    [InlineData("stop all", true)]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    public void ATitleTakenOffStaysOff(string who, bool editSafe)
    {
        var (b, fakes, clip) = Boot(editSafe);
        try
        {
            Do(b, "LT Clean");
            Fire(b, clip);
            Assert.Equal("Clean", OnAir(b));
            switch (who)
            {
                case "desk":
                    b.Vm.HideLowerThird();
                    break;
                case "cue":
                    var cue = new RunCueConfig { Number = "1", Name = "Off", Actions = { new CueActionConfig { Kind = ShowActionKind.LowerThirdHide } } };
                    CueStacks.Caller(b.Vm.State).Cues.Add(cue);
                    Assert.True(b.Services.Actions.Execute(new ShowAction(ShowActionKind.CueFire, cue.Id), ActionOrigin.Desk).Ok);
                    break;
                default:
                    Do(b, "LT OFF");
                    break;
            }
            Assert.Equal("", OnAir(b));
            Assert.True(b.Services.Stingers.ClipActive);

            if (who.StartsWith("stop", StringComparison.Ordinal))
            {
                Assert.True(b.Services.Actions.Execute(who == "stop all" ? ShowActionKind.StopAll : ShowActionKind.StingerStop, ActionOrigin.Desk).Ok);
                Assert.Equal(PatternKind.Grid, b.Services.AirState.Pattern.Kind);
            }
            else End(b, fakes, clip);
            Assert.Equal("", OnAir(b));
            Assert.False(b.Services.AirState.LowerThirds.IsShowing);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATitleWhoseHoldRanOutBeforeTheClipAndWasTakenOffStaysOff(bool editSafe)
    {
        var (b, fakes, clip) = Boot(editSafe);
        try
        {
            b.Services.EditAir(air => air.LowerThirds.Show(air.LowerThirds.Designs[0], ShowClock.UtcNow.AddMinutes(-1), runHoldMs: 1000));
            Assert.Equal("", OnAir(b));
            Fire(b, clip);
            Do(b, "LT OFF");
            End(b, fakes, clip);
            Assert.Equal("", OnAir(b));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>One that is up, one that came on during the clip and one that took another's place each keep the instant they came on at: nobody sees them arrive twice.</summary>
    [AvaloniaTheory]
    [InlineData("LT Clean", "", "Clean", false)]
    [InlineData("LT Clean", "", "Clean", true)]
    [InlineData("", "LT Neon", "Neon", false)]
    [InlineData("", "LT Neon", "Neon", true)]
    [InlineData("LT Clean", "LT Neon", "Neon", false)]
    [InlineData("LT Clean", "LT Neon", "Neon", true)]
    public void ATitleThatIsUpWhenTheClipEndsStaysAsItIs(string before, string during, string after, bool editSafe)
    {
        var (b, fakes, clip) = Boot(editSafe);
        try
        {
            if (before.Length > 0) Do(b, before);
            Fire(b, clip);
            if (during.Length > 0) Do(b, during);
            Assert.Equal(after, OnAir(b));
            var since = b.Services.AirState.LowerThirds.ShownAtUtc;
            End(b, fakes, clip);
            Assert.Equal(after, OnAir(b));
            Assert.Equal(since, b.Services.AirState.LowerThirds.ShownAtUtc);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The cue a sting runs at its end brings a title and no picture: the picture before the clip comes back, and the cue's title is not taken for the clip's.</summary>
    [AvaloniaFact]
    public void TheTitleOfTheCueAfterTheClipStands()
    {
        var (b, fakes, clip) = Boot(false);
        try
        {
            var cue = new RunCueConfig { Number = "1", Name = "Winner", Actions = { new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = b.Vm.State.LowerThirds.Designs[1].Id } } };
            CueStacks.Caller(b.Vm.State).Cues.Add(cue);
            (clip.Kind, clip.After, clip.AfterTarget) = (StingerKind.Sting, StingerAfter.Custom, cue.Id);
            Fire(b, clip);
            End(b, fakes, clip);
            Assert.Equal("Neon", OnAir(b));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>STOP over a clip nothing owns puts the last picture back; the title is the room's as it stands there too.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATitleTakenOffStaysOffWhenAClipNobodyOwnsIsStopped(bool editSafe)
    {
        var (b, fakes, clip) = Boot(editSafe);
        try
        {
            Do(b, "LT Clean");
            Fire(b, clip);
            End(b, fakes, clip);
            Do(b, "LT OFF");
            b.Services.EditAir(air =>
            {
                air.Pattern.Kind = PatternKind.Media;
                air.Pattern.Media.Source = MediaSource.Video;
                air.Pattern.Media.VideoPath = clip.Path;
            });
            Dispatcher.UIThread.RunJobs();
            Assert.True(b.Services.Actions.Execute(ShowActionKind.StingerStop, ActionOrigin.Desk).Ok);
            Assert.Contains("previous content back", b.Services.Stingers.Status, StringComparison.Ordinal);
            Assert.Equal(PatternKind.Grid, b.Services.AirState.Pattern.Kind);
            Assert.Equal("", OnAir(b));
        }
        finally
        {
            b.Dispose();
        }
    }
}
