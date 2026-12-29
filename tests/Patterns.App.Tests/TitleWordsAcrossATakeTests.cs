using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>
/// The title that is on the air keeps its words and its photograph until that title is taken, or taken off. It is taken when the preview shows it as a run
/// of its own and the preview is taken; what was typed on the page, or tried in the preview and taken off again, goes with no take of a picture.
/// </summary>
public class TitleWordsAcrossATakeTests
{
    /// <summary>The ways the preview can stand beside a title the audience has.</summary>
    public enum Preview
    {
        Untouched, NothingInIt, Typed, TypedLine, TriedAndTakenOff, HoldRunOut, AnotherPhotograph, NoPhotograph, PersonRenamed,
        OwnWithOtherWords, OwnWithTheSameWords, OwnOfAnotherDesign, AnotherDesignTakenOff,
    }

    /// <summary>What moves the preview to the air, or closes it.</summary>
    public enum Press { Take, Cut, TakeWithOneScreenKept, TakeByACue, OneTile, OneTileSend, CloseEditSafe }

    private static readonly Press[] Presses = Enum.GetValues<Press>();

    /// <summary>What the audience has of a title, as the published snapshot draws it.</summary>
    internal sealed record Seen(string Title, string Person, string Role, string Company, string Line, string Photo, DateTime? Since)
    {
        public static Seen Of(LowerThirdsConfig lowers)
        {
            if (!LowerThirdClock.IsLive(lowers, ShowClock.UtcNow) || lowers.Active is not { } on) return new("", "", "", "", "", "", null);
            return new(on.Name, on.PersonName, on.PersonRole, on.Company, on.Elements.FirstOrDefault(e => e.TextKind == LowerThirdTextKind.Custom && e.Kind == LowerThirdElementKind.Text)?.Text ?? "",
                Path.GetFileName(LowerThirdsConfig.PhotoElement(on)?.Path ?? ""), lowers.ShownAtUtc);
        }
    }

    internal static Seen OnAir(TestApp.Booted b) => Seen.Of(b.Services.Bus.Current.State.LowerThirds);

    /// <summary>Three screens on the grid, <c>Headshot</c> with a line of its own and <c>Neon</c>, there and gone at once and up until hidden; Jane and Ann with a photograph, Sam without.</summary>
    internal static TestApp.Booted Boot([System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerMemberName] string member = "")
    {
        var b = TestApp.Boot(callerFile: file, callerMember: member);
        var screens = new List<ScreenInfo>
        {
            new("a", "Left", new PixelRect(0, 0, 1920, 1080), 1.0, true, 0),
            new("b", "Right", new PixelRect(3000, 0, 1920, 1080), 1.0, false, 1),
            new("c", "Lobby", new PixelRect(6000, 0, 1920, 1080), 1.0, false, 2),
        };
        b.Services.Screens.All.Clear();
        foreach (var s in screens) b.Services.Screens.All.Add(s);
        b.Vm.State.Output.Placements.Clear();
        b.Vm.ReconcilePlacements(screens);
        foreach (var p in b.Vm.State.Output.Placements) p.Enabled = true;
        b.Vm.RebuildSwitcherTiles(screens);
        b.Vm.IsSandboxActive = false;
        b.Vm.State.Switcher.EditSafeByDefault = true;                                   // open again after every take, as the desk ships
        b.Vm.State.Transition.Enabled = false;
        b.Vm.State.Pattern.Kind = PatternKind.Grid;
        foreach (var preset in new[] { "Neon", "Headshot" })
        {
            var d = b.Vm.NewLowerThird(preset);                                         // the last one stays selected: the page is on it
            (d.InMs, d.OutMs, d.Timed) = (0, 0, false);
        }
        Title(b).Elements.Add(new LowerThirdElement { Name = "Line", Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Custom, Text = "Keynote" });
        foreach (var (name, role, photo) in new[] { ("Jane", "Chair", "jane.png"), ("Ann", "Speaker", "ann.png"), ("Sam", "Host", "") })
        {
            b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name, Role = role, Company = name + " Ltd", Photo = photo.Length > 0 ? Path.Combine(b.Dir, photo) : "" });
        }
        Dispatcher.UIThread.RunJobs();
        return b;
    }

    internal static readonly Seen Jane = new("Headshot", "Jane", "Chair", "Jane Ltd", "Keynote", "jane.png", null);
    internal static readonly Seen Ann = new("Headshot", "Ann", "Speaker", "Ann Ltd", "Keynote", "ann.png", null);

    /// <summary>The page's copy of the title that is on the air.</summary>
    internal static LowerThirdDesign Title(TestApp.Booted b) => b.Vm.State.LowerThirds.Find("Headshot")!;

    internal static void Do(TestApp.Booted b, string line)
    {
        Assert.StartsWith("OK", TestApp.Pump(new CommandRouter(b.Services).ExecuteAsync(ControlProtocol.Parse(line))), StringComparison.Ordinal);
        Dispatcher.UIThread.RunJobs();
    }

    internal static ActionResult Run(TestApp.Booted b, ShowActionKind kind, ActionOrigin origin, string target = "")
    {
        var result = b.Services.Actions.Execute(kind, origin, target);
        Dispatcher.UIThread.RunJobs();
        return result;
    }

    /// <summary>Jane on every screen, EDIT SAFE open over her, and the page as it was before anybody typed.</summary>
    internal static void JaneOnAir(TestApp.Booted b)
    {
        b.Vm.IsSandboxActive = false;
        b.Services.Arming.ArmAll();
        foreach (var e in b.Vm.State.LowerThirds.Entries.Where(e => e.Name == "Janet")) e.Name = "Jane";
        Do(b, "LT Headshot WITH Jane");
        Title(b).Elements.Single(e => e.Name == "Line").Text = "Keynote";
        b.Vm.IsSandboxActive = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Jane, OnAir(b) with { Since = null });
    }

    internal static void Prepare(TestApp.Booted b, Preview preview)
    {
        var page = Title(b);
        var lowers = b.Vm.State.LowerThirds;
        switch (preview)
        {
            case Preview.Untouched:
                break;
            case Preview.NothingInIt:
                b.Services.BulkEdit(() => lowers.ShownAtUtc = null);
                page.PersonName = "Ann";
                break;
            case Preview.Typed:
                (page.PersonName, page.PersonRole, page.Company) = ("Ann", "Speaker", "Ann Ltd");
                break;
            case Preview.TypedLine:
                page.Elements.Single(e => e.Name == "Line").Text = "Panel";
                break;
            case Preview.TriedAndTakenOff:
                Do(b, "LT PREVIEW Headshot WITH Ann");
                Do(b, "LT PREVIEW OFF");
                break;
            case Preview.HoldRunOut:
                Do(b, "LT PREVIEW Headshot WITH Ann");
                b.Services.BulkEdit(() => (lowers.RunHoldMs, lowers.ShownAtUtc) = (1, ShowClock.UtcNow.AddMinutes(-1)));
                break;
            case Preview.AnotherPhotograph:
                LowerThirdsConfig.PhotoElement(page)!.Path = Path.Combine(b.Dir, "other.png");
                break;
            case Preview.NoPhotograph:
                Do(b, "LT PREVIEW Headshot WITH Sam");
                Do(b, "LT PREVIEW OFF");
                break;
            case Preview.PersonRenamed:
                lowers.Entries.Single(e => e.Name == "Jane").Name = "Janet";
                break;
            case Preview.OwnWithOtherWords:
                Do(b, "LT PREVIEW Headshot WITH Ann");
                break;
            case Preview.OwnWithTheSameWords:
                Do(b, "LT PREVIEW Headshot WITH Jane");
                break;
            case Preview.OwnOfAnotherDesign:
                Do(b, "LT PREVIEW Neon WITH Sam");
                break;
            case Preview.AnotherDesignTakenOff:
                Do(b, "LT PREVIEW Neon WITH Sam");
                Do(b, "LT PREVIEW OFF");
                page.PersonName = "Ann";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(preview));
        }
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Jane, OnAir(b) with { Since = null });                              // nothing of it reaches the audience by itself
    }

    /// <summary>What a take of the whole preview puts up: the preview's own title, else the one that is up, as it is.</summary>
    private static Seen? Taken(Preview preview) => preview switch
    {
        Preview.OwnWithOtherWords => Ann,
        Preview.OwnWithTheSameWords => Jane,
        Preview.OwnOfAnotherDesign => new("Neon", "Sam", "Host", "Sam Ltd", "", "", null),
        _ => null,
    };

    public static TheoryData<Preview> Previews() => new(Enum.GetValues<Preview>());

    /// <summary>The whole table: every way the preview can stand, and every press that moves it or closes it, with another picture in the preview.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Previews))]
    public void ATitleKeepsItsWordsUntilThatTitleIsTaken(Preview preview)
    {
        var b = Boot();
        try
        {
            foreach (var press in Presses)
            {
                JaneOnAir(b);
                Prepare(b, preview);
                b.Vm.State.Pattern.Kind = b.Vm.State.Pattern.Kind == PatternKind.Grid ? PatternKind.ColorBars : PatternKind.Grid;
                Dispatcher.UIThread.RunJobs();
                var before = OnAir(b);
                var picture = b.Vm.State.Pattern.Kind;
                ActionResult? result = null;
                switch (press)
                {
                    case Press.Take:
                        result = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
                        break;
                    case Press.Cut:
                        result = Run(b, ShowActionKind.Cut, ActionOrigin.Desk);
                        break;
                    case Press.TakeWithOneScreenKept:
                        b.Services.Arming.Set("c", false);
                        result = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
                        break;
                    case Press.TakeByACue:
                        result = Run(b, ShowActionKind.Take, new ActionOrigin(OriginKind.Cue, "Q3"));
                        break;
                    case Press.OneTile:
                        result = Run(b, ShowActionKind.ScreenTake, ActionOrigin.Desk, "b");
                        break;
                    case Press.OneTileSend:
                        b.Services.Sandbox.SendToTargets(new[] { "b" });
                        break;
                    default:
                        b.Vm.IsSandboxActive = false;
                        break;
                }
                Dispatcher.UIThread.RunJobs();
                if (result is not null) Assert.True(result.Ok, $"{press}: {result.Message}");
                if (press != Press.CloseEditSafe) Assert.Equal(picture, b.Services.Bus.Current.PatternFor("b").Kind);
                var whole = press is Press.Take or Press.Cut or Press.TakeWithOneScreenKept or Press.TakeByACue;
                var after = OnAir(b);
                if (whole && Taken(preview) is { } taken)
                {
                    Assert.True(taken == after with { Since = null }, $"{preview}, {press}: {after}");
                    Assert.True(after.Since > before.Since, $"{preview}, {press}: it did not arrive");
                }
                else
                {
                    Assert.True(before == after, $"{preview}, {press}: {before} became {after}");
                }
                Assert.Equal(b.Services.AirState.LowerThirds.Active!.PersonName, after.Person);
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The words of the take say that the title kept its own and whose were not taken, and the page has the air's again, so nothing calls the other person up later.</summary>
    [AvaloniaTheory]
    [InlineData(Preview.Typed)]
    [InlineData(Preview.TriedAndTakenOff)]
    public void TheTakeSaysWhoWasNotTaken(Preview preview)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Prepare(b, preview);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            var take = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
            Assert.True(take.Ok, take.Message);
            Assert.Contains("'Headshot' keeps its words on air — Jane: 'Ann' was not in the preview as a title and was not taken", take.Message, StringComparison.Ordinal);
            var page = Title(b);
            Assert.Equal(("Jane", "Chair", "Jane Ltd", "jane.png"), (page.PersonName, page.PersonRole, page.Company, Path.GetFileName(LowerThirdsConfig.PhotoElement(page)!.Path)));
            Assert.False(b.Services.LowerThirdAirEdited());

            b.Vm.State.Pattern.Kind = PatternKind.Grid;
            Assert.DoesNotContain("Lower third", Run(b, ShowActionKind.Take, ActionOrigin.Desk).Message, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The design's own look is no word: its boxes, colours and type are the show's one design, so they go on with a take of the picture and as EDIT SAFE closes, and the title keeps who is in it.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLookOfTheDesignGoesOnAndTheWordsStay(bool taken)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            var page = Title(b);
            page.Elements.Single(e => e.Name == "Panel").FillColor = "#FF112233";
            page.PersonName = "Ann";
            var before = OnAir(b);
            TakeOrClose(b, taken);
            Assert.Equal(before, OnAir(b));
            Assert.Equal("#FF112233", b.Services.Bus.Current.State.LowerThirds.Active!.Elements.Single(e => e.Name == "Panel").FillColor);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A person whose photograph covers the design's own picture, tried and taken off: the next one without a photograph has the design's own, as it is on the page now.</summary>
    [AvaloniaFact]
    public void ThePhotographStaysOverTheDesignsOwnPicture()
    {
        var b = Boot();
        try
        {
            LowerThirdsConfig.PhotoElement(Title(b))!.Path = Path.Combine(b.Dir, "crest.png");
            JaneOnAir(b);
            Prepare(b, Preview.TriedAndTakenOff);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Assert.Equal("jane.png", OnAir(b).Photo);
            Do(b, "LT Headshot WITH Sam");
            Assert.Equal(("Sam", "crest.png"), (OnAir(b).Person, OnAir(b).Photo));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Another picture in the preview, and the wall's TAKE or the closing of EDIT SAFE.</summary>
    private static void TakeOrClose(TestApp.Booted b, bool taken)
    {
        b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
        if (taken) Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
        else b.Vm.IsSandboxActive = false;
        Dispatcher.UIThread.RunJobs();
    }

    private static void CameOnAgo(TestApp.Booted b, int seconds) => b.Services.EditAir(air => air.LowerThirds.ShownAtUtc = ShowClock.UtcNow.AddSeconds(-seconds));

    /// <summary>The moment in its life is the audience's too: a hold, or a way in, changed on the page neither takes the title off nor has it arrive a second time.</summary>
    [AvaloniaTheory]
    [InlineData(true, true, 0)]
    [InlineData(true, false, 20_000)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 20_000)]
    public void TimesChangedOnThePageLeaveTheRunAsItIs(bool taken, bool timed, int inMs)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);                                                                // up until hidden, for eight seconds now
            CameOnAgo(b, 8);
            (Title(b).Timed, Title(b).HoldMs, Title(b).InMs) = (timed, 1000, inMs);
            var before = OnAir(b);
            TakeOrClose(b, taken);
            Assert.Equal(before, OnAir(b));
            var air = b.Services.Bus.Current.State.LowerThirds;
            Assert.Equal(LowerThirdPhase.Hold, LowerThirdDesigner.Phase(air, ShowClock.UtcNow).Phase);
            Assert.Null(LowerThirdClock.LeavesIn(air, ShowClock.UtcNow));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A title that has left by itself is not brought back by the page's copy of it leaving more slowly, under whatever name was typed there since.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneThatHasLeftStaysGone(bool taken)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Do(b, "LT Headshot FOR 30");
            CameOnAgo(b, 31);
            (Title(b).PersonName, Title(b).OutMs) = ("Ann", 20_000);
            Assert.Equal("", OnAir(b).Title);
            TakeOrClose(b, taken);
            Assert.Equal("", OnAir(b).Title);
            Assert.Equal("Ann", Title(b).PersonName);                                    // nothing on the air to give the page its words back
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A sting that is the way to the next picture takes the preview as its clip ends, and a word typed while it plays stays behind.</summary>
    [AvaloniaFact]
    public void TheTakeAtAStingsEndLeavesTheWordsToo()
    {
        var b = Boot();
        try
        {
            var fakes = AudioFakes.Install(b);
            b.Vm.State.Stingers.Items.Add(new StingerItemConfig { Kind = StingerKind.Sting, Path = AudioFakes.TempFile(b, "whoosh.mp4"), Name = "Whoosh" });
            JaneOnAir(b);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            var before = OnAir(b);
            Do(b, "TAKE NEXT STING Whoosh");
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Status is ActionStatus.Requested);
            Assert.True(b.Services.Stingers.ClipActive, b.Vm.StatusMessage);
            Title(b).PersonName = "Ann";
            fakes.Sources[^1].Ended = true;
            b.Services.Stingers.Poll();
            Dispatcher.UIThread.RunJobs();
            Assert.False(b.Services.Stingers.ClipActive);
            Assert.Equal(PatternKind.ColorBars, b.Services.AirState.Pattern.Kind);
            Assert.Equal(before, OnAir(b));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A desk that comes back with a record of the air, and a show file that was saved with another name typed: the first take leaves the audience the recorded one.</summary>
    [AvaloniaFact]
    public void TheRecordedAirKeepsItsTitleThroughTheFirstTake()
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            var record = JsonUtil.Clone(b.Services.AirState);
            Prepare(b, Preview.TriedAndTakenOff);
            Assert.True(b.Services.Sandbox.RestoreProgram(record));
            var before = OnAir(b);
            Assert.Equal("Jane", before.Person);
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            Assert.Equal(before, OnAir(b));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The title that is up is held by the design's own times after a take as before it, so a hold given to it then counts for it.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHoldGivenAfterwardsRetimesTheTitleThatIsUp(bool taken)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            CameOnAgo(b, 2);
            (Title(b).Timed, Title(b).HoldMs) = (true, 7000);
            TakeOrClose(b, taken);
            Assert.Null(LowerThirdClock.LeavesIn(b.Services.Bus.Current.State.LowerThirds, ShowClock.UtcNow));
            Do(b, "LT Headshot HOLD 60");
            Assert.InRange(LowerThirdClock.LeavesIn(b.Services.Bus.Current.State.LowerThirds, ShowClock.UtcNow) ?? -1, 30, 60);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Times changed on the page wait as words do: they are not taken with a picture, the reply says so, and the page has the air's again.</summary>
    [AvaloniaFact]
    public void TimesThatWereNotTakenAreSaid()
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            var page = Title(b);
            (page.Timed, page.HoldMs, page.InMs, page.OutMs) = (true, 7000, 3000, 900);
            Assert.False(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);             // alone they are nothing to take, and stay on the page
            Assert.Equal((true, 7000, 3000, 900), (page.Timed, page.HoldMs, page.InMs, page.OutMs));
            b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            var take = Run(b, ShowActionKind.Take, ActionOrigin.Desk);
            Assert.True(take.Ok, take.Message);
            Assert.Contains("'Headshot' keeps its words on air — Jane: what the page has was not in the preview as a title and was not taken; the page has the air's words and times again.", take.Message, StringComparison.Ordinal);
            page = Title(b);
            Assert.Equal((false, 0, 0), (page.Timed, page.InMs, page.OutMs));
            Assert.False(b.Services.LowerThirdAirEdited());
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A file put into the photograph's place by hand and not taken is no picture of the design: the next person without a photograph has none.</summary>
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void APhotographThatWasNotTakenIsNobodysAfterwards(bool taken)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Prepare(b, Preview.AnotherPhotograph);
            TakeOrClose(b, taken);
            Assert.Equal("jane.png", OnAir(b).Photo);
            Assert.Equal("", LowerThirdsConfig.PhotoElement(Title(b))!.OwnPicture());
            Do(b, "LT Headshot WITH Sam");
            Assert.Equal(("Sam", ""), (OnAir(b).Person, OnAir(b).Photo));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A message to the stage is sent to the air alone, and the show that a take or the closing of EDIT SAFE makes the air has it as well.</summary>
    [AvaloniaTheory]
    [InlineData(Press.Take, true)]
    [InlineData(Press.Take, false)]
    [InlineData(Press.CloseEditSafe, false)]
    public void TheSpeakersMessageStaysThrough(Press press, bool titleAlone)
    {
        var b = Boot();
        try
        {
            JaneOnAir(b);
            Do(b, "STAGE MESSAGE Wrap up");
            Do(b, "STAGE FLASH");
            var until = b.Services.AirState.Stage.FlashUntilUtc;
            Assert.NotNull(until);
            if (titleAlone) Do(b, "LT PREVIEW Headshot WITH Ann");
            else b.Vm.State.Pattern.Kind = PatternKind.ColorBars;
            if (press == Press.Take) Assert.True(Run(b, ShowActionKind.Take, ActionOrigin.Desk).Ok);
            else b.Vm.IsSandboxActive = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Wrap up", Assert.Single(b.Services.AirState.Stage.Messages).Text);
            Assert.Equal("Wrap up", Assert.Single(b.Services.Bus.Current.State.Stage.Messages).Text);
            Assert.Equal(until, b.Services.AirState.Stage.FlashUntilUtc);
        }
        finally
        {
            b.Dispose();
        }
    }
}
