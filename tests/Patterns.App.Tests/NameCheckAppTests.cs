using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Assistant;
using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>The desk reads every name off its own thread and each reader takes the answer: the cue's row, the Super Check, the assistant's brief in counts alone; and GO never waits for it.</summary>
public class NameCheckAppTests
{
    private static readonly TextVerdict Good = new("", false, true, -10);

    private static TextVerdict Fake(TextAsk a) => a.Text.StartsWith("Zz", StringComparison.OrdinalIgnoreCase) ? Good with { OverPx = 84 } : Good;

    private static void Until(Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < deadline, "waited 20 s for " + what);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    private static void Settle(AppServices s) => Until(() => s.Names.Settled, "the names to be read");

    private static LowerThirdDesign People(TestApp.Booted b, params string[] names)
    {
        b.Vm.IsSandboxActive = false;
        var clean = b.Vm.NewLowerThird("Clean");
        foreach (var name in names) b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name });
        return clean;
    }

    /// <summary>The desk's own probe, over real letters: carried scripts are good, a character nothing draws is named, and the row stays amber until it is mended.</summary>
    [AvaloniaFact]
    public void TheDesksOwnProbeReadsRealLetters()
    {
        var b = TestApp.Boot();
        try
        {
            const string nobodyDraws = "\uE4C7";                                       // a private character is not asked of another font
            People(b, "Anna Lindqvist", "محمد علي", "דוד כהן", "प्रिया क्षत्रिय", "สมชาย น้ำ", "Bo " + nobodyDraws);
            var s = b.Services;
            Until(() => s.Names.Settled && s.Names.Report is { Checked: 6 }, "the six names");
            var found = Assert.Single(s.Names.Report!.Findings);
            Assert.Equal(NameTrouble.NoGlyph, found.Trouble);
            Assert.Equal($"Name 'Bo {nobodyDraws}' has letters no font on this machine draws: {nobodyDraws}", found.Words);
            Assert.Equal((CheckLight.Amber, "1 of 6 names needs a look"), Row(s));

            b.Vm.State.LowerThirds.Entries[5].Name = "Bo";
            Until(() => s.Names.Settled && s.Names.Report is { InTrouble: 0, Checked: 6 }, "the mended name");
            Assert.Equal((CheckLight.Green, "6 names draw and fit"), Row(s));
        }
        finally
        {
            b.Dispose();
        }

        static (CheckLight, string) Row(AppServices s)
        {
            var row = SuperCheck.Run(s.Metrics.GatherFacts()).Rows.Single(r => r.Item == "Names");
            return (row.Light, row.Value);
        }
    }

    [AvaloniaFact]
    public void TwoHundredNamesAreReadAndTheThreeThatDoNotFitAreSaidEverywhereAndStopNoGo()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, Enumerable.Range(1, 197).Select(i => $"Person {i}").Concat(new[] { "Zza Alexandra", "Zzb Alexandra", "Zzc Alexandra" }).ToArray());
            var stack = CueStacks.Caller(vm.State);
            var cue = new RunCueConfig { Number = "01", Name = "First speaker" };
            cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = clean.Id, Value = vm.State.LowerThirds.Entries[197].Id });
            stack.Cues.Add(cue);
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 3, "the three names");
            Assert.Equal(200, s.Names.Report!.Checked);

            // The cue's row says so by itself, with no edit after the read; the cue is not broken.
            Until(() => vm.Cues.Rows.Any(r => ReferenceEquals(r.Cue, cue) && r.Warning.Contains("Zza Alexandra", StringComparison.Ordinal)), "the cue's row");
            Assert.Equal("", vm.Cues.Rows.First(r => ReferenceEquals(r.Cue, cue)).Problem);

            // The Super Check names them; the assistant's brief leaves the machine and counts them.
            var row = SuperCheck.Run(s.Metrics.GatherFacts()).Rows.Single(r => r.Item == "Names");
            Assert.Equal((CheckLight.Amber, "3 of 200 names need a look"), (row.Light, row.Value));
            Assert.Contains("Zzb Alexandra", row.Note, StringComparison.Ordinal);
            var attention = Assert.Single(s.DeskHealthWords().Attention, a => a.StartsWith("Names:", StringComparison.Ordinal));
            Assert.Equal("Names: 3 of 200 names need a look: 3 past their boxes — the Lower thirds page names them", attention);
            // So does a question asked from the Eye's desk, though the desk's own page names them.
            s.Eye.Refresh();
            var desk = s.Eye.Graph.Find(EyeGraph.DeskId)!;
            Assert.Contains(desk.Words, w => w.Contains("Zzb Alexandra", StringComparison.Ordinal));
            var questions = EyeMenus.For(new DeskFacts { AssistantReady = true }, s.Eye.Graph, desk).Flatten().Where(e => e.Scope == MenuScope.Ask).Select(e => e.Question).ToList();
            Assert.All(questions, q => Assert.DoesNotContain("Alexandra", q, StringComparison.Ordinal));
            Assert.Contains(questions, q => q.Contains("3 of 200 names need a look", StringComparison.Ordinal));
            var brief = ShowBrief.Summarise(vm.State, s.GatherFacts());
            Assert.Contains("3 of 200 names need a look", brief, StringComparison.Ordinal);
            Assert.DoesNotContain("Alexandra", brief, StringComparison.Ordinal);

            // GO shows the person all the same.
            s.CueStack.SetArmed(true, ActionOrigin.Desk);
            var go = s.Actions.Execute(ShowActionKind.CueGo, ActionOrigin.Desk);
            Assert.Equal(ActionStatus.Done, go.Status);
            Assert.Equal("Zza Alexandra", vm.State.LowerThirds.Active?.PersonName);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ReadersNeverMeasureAndOnlyWhatANameDependsOnIsReadAgain()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, "Zza Alexandra");
            var asked = 0;
            s.Names.Ask = a =>
            {
                Interlocked.Increment(ref asked);
                return Fake(a);
            };
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the name");
            var after = Volatile.Read(ref asked);
            Assert.True(after > 0);
            for (var i = 0; i < 3; i++)
            {
                s.Metrics.GatherFacts();
                s.DeskHealthWords();
                CueValidator.Validate(vm.State, CueStacks.Caller(vm.State), s.ValidationContext);
            }
            vm.State.Overlays.Message.Text = "Doors open";                             // no name depends on it
            Dispatcher.UIThread.RunJobs();
            Assert.True(s.Names.Settled);
            Assert.Equal(after, Volatile.Read(ref asked));

            clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name).W += 40;
            Until(() => Volatile.Read(ref asked) > after, "the design to be read again");
            Settle(s);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AnEditWhileAReadIsRunningWinsAndTheOvertakenReadIsNeverShown()
    {
        var b = TestApp.Boot();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, "Zz first");
            Settle(s);
            var seen = new List<string?>();
            s.Names.Changed += () => seen.Add(s.Names.Report?.Note);
            s.Names.Ask = a =>
            {
                if (a.Text == "Zz first")
                {
                    entered.Set();
                    release.Wait(TimeSpan.FromSeconds(20));
                }
                return Fake(a);
            };
            Until(() => entered.IsSet, "the first read to be under way");
            vm.State.LowerThirds.Entries[0].Name = "Zz second";
            Until(() => s.Names.Report is not null && !s.Names.Settled, "the edit to be heard");
            Thread.Sleep(NameCheckService.Settling + TimeSpan.FromMilliseconds(60));
            Dispatcher.UIThread.RunJobs();                                             // the second read is due while the first still runs
            release.Set();
            Until(() => s.Names.Settled && seen.Count > 0, "the last text");
            var only = Assert.Single(seen);                                            // the overtaken read raised nothing and took nothing away
            Assert.NotNull(only);
            Assert.DoesNotContain("Zz first", only, StringComparison.Ordinal);
            Assert.Contains("Zz second", only, StringComparison.Ordinal);
        }
        finally
        {
            release.Set();
            b.Dispose();
        }
    }

    /// <summary>What a name depends on besides the people: another design selected, the brand's font and a cue that names a design each bring their own answers in.</summary>
    [AvaloniaFact]
    public void TheSelectedDesignTheBrandAndACueAreReadWhenTheyMove()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, "Alexandra");
            vm.State.LowerThirds.DefaultDesignId = clean.Id;
            LowerThirdDesign Narrow(string preset, double width)
            {
                var d = LowerThirdPresets.Create(preset);
                foreach (var e in d.Elements.Where(e => e.TextKind == LowerThirdTextKind.Name)) e.W = width;
                vm.State.LowerThirds.Designs.Add(d);
                return d;
            }
            var (tag, neon) = (Narrow("Tag", 101), Narrow("Neon", 102));
            var asked = new System.Collections.Concurrent.ConcurrentQueue<TextAsk>();
            s.Names.Ask = a =>
            {
                asked.Enqueue(a);
                return a.WidthPx is 101 or 102 ? Good with { OverPx = 40 } : Good with { FamilyFound = a.Family != "Gotham" };
            };
            var id = vm.State.LowerThirds.Entries[0].Id;
            Until(() => s.Names.Settled && s.Names.Report is not null, "the first read");
            Assert.Equal(("", ""), (s.Names.Report!.For(tag.Id, id), s.Names.Report.For(neon.Id, id)));

            vm.SelectedLowerThird = tag;
            Until(() => s.Names.Settled && s.Names.Report!.For(tag.Id, id).Length > 0, "the selected design");
            Assert.Equal("", s.Names.Report!.For(neon.Id, id));

            var cue = new RunCueConfig { Number = "01", Name = "Speaker" };
            cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = neon.Id, Value = id });
            CueStacks.Caller(vm.State).Cues.Add(cue);
            Until(() => s.Names.Settled && s.Names.Report!.For(neon.Id, id).Length > 0, "the cue's design");

            vm.State.Brand.FontFamily = "Gotham";
            Until(() => s.Names.Settled && s.Names.Report!.For(clean.Id, "").StartsWith("Font 'Gotham'", StringComparison.Ordinal), "the brand's font");

            // One name edited: the read asks of that name and of nobody else.
            vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Jane Smith" });
            Until(() => s.Names.Settled && s.Names.Report!.Checked == 2, "both names");
            asked.Clear();
            vm.State.LowerThirds.Entries[1].Name = "Jane Smythe";
            Until(() => s.Names.Settled && !asked.IsEmpty, "the edited name");
            Assert.All(asked, a => Assert.Equal("Jane Smythe", a.Text, ignoreCase: true));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void UntilAnEditHasBeenReadTheOldAnswerIsNotTheShows()
    {
        var b = TestApp.Boot();
        using var release = new ManualResetEventSlim();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, "Anna");
            CheckRow Row() => SuperCheck.Run(s.Metrics.GatherFacts()).Rows.Single(r => r.Item == "Names");
            s.Names.Late = TimeSpan.FromMilliseconds(50);
            s.Names.Ask = a =>
            {
                if (a.Text.StartsWith("Zz", StringComparison.OrdinalIgnoreCase)) release.Wait(TimeSpan.FromSeconds(60));
                return Fake(a);
            };
            Until(() => s.Names.Settled && s.Names.Report?.Checked == 1, "the first name");
            Assert.Equal((CheckLight.Green, NameStanding.Level), (Row().Light, s.Names.Standing));

            vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Zz one" });
            Until(() => s.Names.Standing == NameStanding.Reading, "the edit to be heard");
            Assert.Equal((CheckLight.Grey, "being read"), (Row().Light, Row().Value));
            Assert.Contains(s.DeskHealthWords().Health, w => w.Contains("names are being read", StringComparison.Ordinal));
            var log = Path.Combine(b.Dir, "patterns.log");
            Until(() => File.ReadAllText(log).Contains("the read has not come back", StringComparison.Ordinal), "the log to say the read hangs");
            Assert.Equal(CheckLight.Grey, Row().Light);

            release.Set();
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the read to come back");
            Assert.Equal((CheckLight.Amber, "1 of 2 names needs a look"), (Row().Light, Row().Value));
            Assert.DoesNotContain(s.DeskHealthWords().Health, w => w.Contains("names are being read", StringComparison.Ordinal));
        }
        finally
        {
            release.Set();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AProbeThatFailsNamesTheTextsItFailedAtAndRecovers()
    {
        var b = TestApp.Boot();
        try
        {
            var s = b.Services;
            People(b, "Zz one");
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the name");
            s.Names.Ask = _ => throw new InvalidOperationException("the fonts are gone");
            Until(() => s.Names.Settled && s.Names.Report?.Fault is not null, "the failed read");
            var row = SuperCheck.Run(s.Metrics.GatherFacts()).Rows.Single(r => r.Item == "Names");
            Assert.Equal((CheckLight.Amber, "FIX: Name 'Zz one' could not be laid out on this machine"), (row.Light, row.Note));
            Assert.Contains("the fonts are gone", File.ReadAllText(Path.Combine(b.Dir, "patterns.log")), StringComparison.Ordinal);
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the name again");
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WhileEditSafeIsOpenTheAirsNameIsReadBesideTheEdit()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            clean.PersonName = "Zz on air";
            Assert.True(s.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, clean.Id), ActionOrigin.Desk).Ok);
            s.Names.Ask = Fake;
            vm.IsSandboxActive = true;
            clean.PersonName = "Anna";
            Until(() => s.Names.Settled && s.Names.Report is { Findings: [{ } only] } && only.Words.StartsWith("On air: Name 'Zz on air'", StringComparison.Ordinal), "the air's name");
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ATimedNameThatHasLeftByItselfIsNoLongerSaidToBeOnAir()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            clean.PersonName = "Zz on air";
            (clean.InMs, clean.OutMs) = (0, 0);
            s.Names.Ask = Fake;
            Assert.True(s.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShowFor, clean.Id, "3"), ActionOrigin.Desk).Ok);
            vm.IsSandboxActive = true;
            clean.PersonName = "Anna";
            Until(() => s.Names.Settled && s.Names.Report is { Findings.Count: 1 }, "the air's name");
            Assert.StartsWith("On air: ", s.Names.Report!.Findings[0].Words, StringComparison.Ordinal);
            Until(() => s.Names.Settled && s.Names.Report is { Findings.Count: 0 }, "the name to be let go of once it has left");
            Assert.True(s.AirState.LowerThirds.IsShowing);                             // nobody hid it and nothing was edited: its time was up
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AClosedDeskReadsNothingMore()
    {
        var b = TestApp.Boot();
        AppServices s;
        var asked = 0;
        try
        {
            s = b.Services;
            People(b, "Zz one");
            Settle(s);
            s.Names.Ask = a =>
            {
                Interlocked.Increment(ref asked);
                return Fake(a);
            };
        }
        finally
        {
            b.Dispose();
        }
        Assert.True(s.Names.Settled);                                                  // the read asked for a moment before is dropped with the desk
        s.Names.SelectedDesignId = "another";
        Thread.Sleep(NameCheckService.Settling + TimeSpan.FromMilliseconds(60));
        Dispatcher.UIThread.RunJobs();
        Assert.True(s.Names.Settled);
        Assert.Equal(0, Volatile.Read(ref asked));
    }
}
