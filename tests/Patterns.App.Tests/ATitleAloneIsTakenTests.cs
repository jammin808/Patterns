using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;
using static Patterns.App.Tests.TitleWordsAcrossATakeTests;

namespace Patterns.App.Tests;

/// <summary>
/// A preview that differs from the air by its title alone is something to take: the wall's TAKE and CUT put that title on, with the words the preview shows. One
/// whose title is word for word the air's, and nothing else different, is nothing to take.
/// </summary>
public class ATitleAloneIsTakenTests
{
    private static readonly string[] Every = { "a", "b", "c" };

    private static bool WouldChange(TestApp.Booted b) => b.Services.Sandbox.WouldChange(Every, Array.Empty<string>());

    /// <summary>Refused as nothing to take: no send, no take spent, the preview and the air as they were.</summary>
    private static ActionResult Refused(TestApp.Booted b)
    {
        Assert.False(WouldChange(b));
        var before = OnAir(b);
        var run = b.Vm.State.LowerThirds.ShownAtUtc;
        Do(b, "TAKE NEXT dip 800");
        var last = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
        Assert.False(last.Ok);
        Assert.StartsWith("Nothing to take", last.Message, StringComparison.Ordinal);
        Assert.Contains("the air is already the preview", last.Message, StringComparison.Ordinal);
        Assert.False(Run(b, ShowActionKind.Cut, ActionOrigin.Desk).Ok);
        Assert.NotNull(b.Services.NextTake.Pending);
        Assert.Equal(before, OnAir(b));
        Assert.Equal(run, b.Vm.State.LowerThirds.ShownAtUtc);
        return last;
    }

    /// <summary>Nothing on the air and a title in the preview: each way of taking the wall puts it on, the pictures staying as they are.</summary>
    [AvaloniaTheory]
    [InlineData(ShowActionKind.Take, false, false)]
    [InlineData(ShowActionKind.Cut, false, false)]
    [InlineData(ShowActionKind.Take, true, false)]
    [InlineData(ShowActionKind.Take, false, true)]
    public void ATitleWithNothingElseDifferentGoesOn(ShowActionKind kind, bool oneScreenKept, bool byACue)
    {
        var b = Boot();
        try
        {
            b.Vm.IsSandboxActive = true;
            Assert.False(WouldChange(b));
            Do(b, "LT PREVIEW Headshot WITH Ann");
            Assert.Equal("", OnAir(b).Title);
            Assert.True(WouldChange(b));
            if (oneScreenKept) b.Services.Arming.Set("c", false);

            var take = Run(b, kind, byACue ? new ActionOrigin(OriginKind.Cue, "Q3") : ActionOrigin.Desk);

            Assert.True(take.Ok, take.Message);
            Assert.Equal(ActionEffect.Changed, take.Effect);
            Assert.Equal(Ann, OnAir(b) with { Since = null });
            Assert.Contains("Lower third 'Headshot' on — Ann.", take.Message, StringComparison.Ordinal);
            var row = b.Services.Journal.Tail(5).Last(e => e.Kind == kind.ToString());
            Assert.Equal(("Done", "Changed", take.Message), (row.Outcome, row.Effect, row.Message));
            Assert.Equal(take.Visibility.ToString(), row.Visibility);
            Assert.True(b.Services.Sandbox.Active);                                     // EDIT SAFE is open again, over what is now on the air
            Assert.False(b.Services.LowerThirdInPreview());
            Refused(b);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A title is up: another person in it, or another design, is something to take; the same words over again are not, until a picture is with them.</summary>
    [AvaloniaTheory]
    [InlineData(Preview.OwnWithOtherWords, "Headshot", "Ann")]
    [InlineData(Preview.OwnOfAnotherDesign, "Neon", "Sam")]
    [InlineData(Preview.OwnWithTheSameWords, "", "")]
    [InlineData(Preview.Untouched, "", "")]
    [InlineData(Preview.PersonRenamed, "", "")]
    public void OverATitleThatIsUp(Preview preview, string title, string person)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Prepare(b, preview);
            if (title.Length == 0)
            {
                Assert.DoesNotContain("Lower third", Refused(b).Message, StringComparison.Ordinal);
                return;
            }
            Assert.True(WouldChange(b));
            var before = OnAir(b);
            var take = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
            Assert.True(take.Ok, take.Message);
            Assert.Equal((title, person), (OnAir(b).Title, OnAir(b).Person));
            Assert.True(OnAir(b).Since > before.Since);
            Assert.Contains($"Lower third '{title}' on — {person}.", take.Message, StringComparison.Ordinal);
            Refused(b);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Another name that is only on the page is nothing to take, and the refusal says where it is and what takes it.</summary>
    [AvaloniaTheory]
    [InlineData(Preview.Typed)]
    [InlineData(Preview.TriedAndTakenOff)]
    public void WordsOnThePageAloneAreNothingToTake(Preview preview)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Prepare(b, preview);
            Assert.Contains("'Headshot' keeps its words on air — Jane: 'Ann' is only on the page. Show it in the preview (PVW) to take it", Refused(b).Message, StringComparison.Ordinal);
            Assert.Equal("Ann", Title(b).PersonName);                                   // what was typed is still there to be taken
            Do(b, "LT PREVIEW Headshot");
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Assert.Equal("Ann", OnAir(b).Person);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The look of the design that is up, and a design taken out of the show, are the preview's: a take of them alone changes the title on the air and says so.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDesignOfTheTitleThatIsUpIsTakenAlone(bool deleted)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            var before = OnAir(b);
            var page = Title(b);
            if (deleted) b.Services.BulkEdit(() => b.Vm.State.LowerThirds.Designs.Remove(page));
            else page.Elements.Single(e => e.Name == "Panel").FillColor = "#FF112233";
            Assert.True(WouldChange(b));
            Assert.Equal(before, OnAir(b));

            var take = Run(b, ShowActionKind.Take, ActionOrigin.Desk);

            Assert.True(take.Ok, take.Message);
            if (deleted)
            {
                Assert.Equal("", OnAir(b).Title);
                Assert.Contains("'Headshot' is off", take.Message, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(before, OnAir(b));
                Assert.Equal("#FF112233", b.Services.Bus.Current.State.LowerThirds.Active!.Elements.Single(e => e.Name == "Panel").FillColor);
                Assert.Contains("'Headshot' has the preview's look", take.Message, StringComparison.Ordinal);
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A part of the rig takes pictures: a title in the preview stays there, and the reply says what puts it on.</summary>
    [AvaloniaTheory]
    [InlineData(ShowActionKind.ScreenTake, "b")]
    [InlineData(ShowActionKind.Take, "SCREEN 2")]
    public void OnePartOfTheRigLeavesTheTitleInThePreview(ShowActionKind kind, string target)
    {
        var b = Boot();
        try
        {
            b.Vm.IsSandboxActive = true;
            Do(b, "LT PREVIEW Headshot WITH Ann");
            foreach (var expected in new[] { true, false })                             // the first lights OWN, the second has nothing to do
            {
                var said = Run(b, kind, ActionOrigin.Desk, target);
                Assert.Equal(expected, said.Ok);
                Assert.Contains("'Headshot' stays in the preview", said.Message, StringComparison.Ordinal);
                Assert.Equal("", OnAir(b).Title);
                Assert.True(b.Services.LowerThirdInPreview());
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>What becomes of a title in the preview while the clip of a sting plays that a TAKE goes under.</summary>
    public enum UnderTheClip { StaysUp, LeavesByItself, TakenOff, LeavesAndIsTypedOver }

    /// <summary>A TAKE under a sting promises the preview it was pressed on: its title goes on as the clip ends, also when its own hold ran out in between. One that was taken off, or typed over after it had left, does not.</summary>
    [AvaloniaTheory]
    [InlineData(UnderTheClip.StaysUp, false, "Ann")]
    [InlineData(UnderTheClip.LeavesByItself, false, "Ann")]
    [InlineData(UnderTheClip.LeavesByItself, true, "Ann")]
    [InlineData(UnderTheClip.TakenOff, true, "Jane")]
    [InlineData(UnderTheClip.LeavesAndIsTypedOver, true, "Jane")]
    public void TheTitleOfAPressUnderAStingIsTheOneItWasPressedOn(UnderTheClip clip, bool withPicture, string person)
    {
        var b = Boot();
        try
        {
            var fakes = AudioFakes.Install(b);
            b.Vm.State.Stingers.Items.Add(new StingerItemConfig { Kind = StingerKind.Sting, Path = AudioFakes.TempFile(b, "whoosh.mp4"), Name = "Whoosh" });
            JaneOnAir(b);
            Prepare(b, Preview.OwnWithOtherWords);
            if (withPicture) b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            Do(b, "TAKE NEXT STING Whoosh");
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Status is ActionStatus.Requested);
            Assert.True(b.Services.Stingers.ClipActive, b.Vm.StatusMessage);
            Assert.Equal("Jane", b.Services.AirState.LowerThirds.Active!.PersonName);
            if (clip == UnderTheClip.TakenOff) Do(b, "LT PREVIEW OFF");
            else if (clip != UnderTheClip.StaysUp)
            {
                (Title(b).Timed, Title(b).HoldMs) = (true, 1);
                Thread.Sleep(20);
                Assert.False(LowerThirdClock.IsLive(b.Vm.State.LowerThirds, ShowClock.UtcNow));
                if (clip == UnderTheClip.LeavesAndIsTypedOver) Title(b).PersonName = "Bob";
            }
            fakes.Sources[^1].Ended = true;
            b.Services.Stingers.Poll();
            Dispatcher.UIThread.RunJobs();
            Assert.False(b.Services.Stingers.ClipActive);
            Assert.Equal(person, b.Services.Bus.Current.State.LowerThirds.Active!.PersonName);
            var landed = b.Services.Journal.Tail(10).Last(e => e.Kind == nameof(ShowActionKind.Take));
            Assert.Equal(person == "Ann", landed.Message.Contains("Lower third 'Headshot' on — Ann.", StringComparison.Ordinal));
            Assert.Equal(clip == UnderTheClip.LeavesAndIsTypedOver, landed.Message.Contains("'Bob' was not in the preview as a title", StringComparison.Ordinal));
        }
        finally
        {
            b.Dispose();
        }
    }

    private static LookConfig SaveLook(TestApp.Booted b, string name)
    {
        b.Vm.Show.NewLookName = name;
        b.Vm.Show.SaveLookCommand.Execute(null);
        return LookService.Find(b.Vm.State, name)!;
    }

    /// <summary>A title that goes on alone changes no picture: the look on the air is still the one that is on, and LOOK BACK still goes to the one before it.</summary>
    [AvaloniaFact]
    public void TheLookOnTheAirIsStillTheLook()
    {
        var b = Boot();
        try
        {
            var (first, walk) = (SaveLook(b, "First"), SaveLook(b, "Walk"));
            Assert.True(Run(b, ShowActionKind.ApplyLook, ActionOrigin.Desk, first.Id).Ok);
            Assert.True(Run(b, ShowActionKind.ApplyLook, ActionOrigin.Desk, walk.Id).Ok);
            b.Vm.IsSandboxActive = true;
            Do(b, "LT PREVIEW Headshot WITH Ann");
            var before = (b.Services.AirLookId, b.Services.PreviousAirLookId, b.Services.AirLabel);
            Assert.Equal((walk.Id, first.Id, "Walk"), before);
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Assert.Equal("Ann", OnAir(b).Person);
            Assert.Equal(before, (b.Services.AirLookId, b.Services.PreviousAirLookId, b.Services.AirLabel));

            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;                            // a picture does, as ever
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Assert.Equal(("", walk.Id), (b.Services.AirLookId, b.Services.PreviousAirLookId));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A cue's TAKE is never refused, and with the title that is up in the preview over again and nothing else it leaves the audience's as it is.</summary>
    [AvaloniaFact]
    public void ACueThatTakesTheSameTitleDoesNotHaveItArriveAgain()
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Prepare(b, Preview.OwnWithTheSameWords);
            var before = OnAir(b);
            var take = Run(b, ShowActionKind.Take, new ActionOrigin(OriginKind.Cue, "Q3"));
            Assert.True(take.Ok, take.Message);
            Assert.Equal(before, OnAir(b));
            Assert.DoesNotContain("Lower third", take.Message, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A title that had left the preview by itself is not taken, and the refusal and the reply say that it had.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATitleThatLeftThePreviewByItselfIsSaid(bool jane)
    {
        var b = Boot();
        try
        {
            if (jane) JaneOnAir(b);
            else b.Vm.IsSandboxActive = true;
            Do(b, "LT PREVIEW Headshot WITH Ann");
            b.Services.BulkEdit(() => (b.Vm.State.LowerThirds.RunHoldMs, b.Vm.State.LowerThirds.ShownAtUtc) = (1, ShowClock.UtcNow.AddMinutes(-1)));
            var before = OnAir(b);
            Assert.Contains("Lower third 'Headshot' had left the preview by itself", Refused(b).Message, StringComparison.Ordinal);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            var take = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
            Assert.True(take.Ok, take.Message);
            Assert.Contains("Lower third 'Headshot' had left the preview by itself", take.Message, StringComparison.Ordinal);
            Assert.Equal(before, OnAir(b));
            b.Vm.State.Pattern.Kind = PatternKind.Grid;
            Assert.DoesNotContain("Lower third", Run(b, ShowActionKind.Take, ActionOrigin.Desk).Message, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>UPDATE is offered while it would be taken: a title on its way out has none.</summary>
    [AvaloniaFact]
    public void TheRefusalOffersNoUpdateOfATitleThatIsLeaving()
    {
        var b = Boot();
        try
        {
            foreach (var d in b.Vm.State.LowerThirds.Designs) d.OutMs = 20_000;
            JaneOnAir(b);
            Prepare(b, Preview.Typed);
            Assert.Contains("UPDATE puts", Refused(b).Message, StringComparison.Ordinal);
            Do(b, "LT OFF");
            var said = Refused(b).Message;
            Assert.Contains("'Ann' is only on the page", said, StringComparison.Ordinal);
            Assert.DoesNotContain("UPDATE", said, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }
}
