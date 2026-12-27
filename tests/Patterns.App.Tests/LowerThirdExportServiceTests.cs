using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Tests;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>
/// The desk's export: the tool's own files, off the desk's thread, of the show as it was at START, held while the show is
/// live, ended with the desk, and told of in one row that names nobody.
/// </summary>
public sealed class LowerThirdExportServiceTests : IDisposable
{
    private const string Canary = "Zanzibarcanary";

    private readonly TempFolder _dir = TempRun.Folder("lt-desk-");

    public void Dispose() => _dir.Dispose();

    private string Out(string name = "out") => Path.Combine(_dir, name);

    /// <summary>Waits with the desk's thread at work, as a desk's is.</summary>
    private static void Until(Func<bool> done, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "waited a minute for " + what);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    /// <summary>A design of so many frames at 50 a second, in the show with two people.</summary>
    private static LowerThirdDesign Show(ShowState state, int frames)
    {
        var clean = LowerThirdPresets.Create("Clean");
        clean.Timed = true;
        clean.InMs = clean.OutMs = 200;
        clean.HoldMs = frames * 20 - clean.InMs - clean.OutMs;
        state.LowerThirds.Designs.Clear();
        state.LowerThirds.Entries.Clear();
        state.LowerThirds.Designs.Add(clean);
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Alex Morgan", Role = "Head of Product", Company = "Acme" });
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Sam Patel", Role = "Guest" });
        return clean;
    }

    private static ExportRequest Request(ShowState state, string folder, int width = 640, int height = 360) => new()
    {
        Design = state.LowerThirds.Designs[0],
        Brand = state.Brand,
        People = state.LowerThirds.Entries,
        Sizes = new[] { new ExportSize(width, height) },
        Folder = folder,
    };

    private static Dictionary<string, byte[]> Files(string folder)
        => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllBytes, StringComparer.Ordinal);

    private static void Same(string expected, string actual)
    {
        var (a, b) = (Files(expected), Files(actual));
        Assert.Equal(a.Keys.Order(StringComparer.Ordinal), b.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, bytes) in a) Assert.True(bytes.AsSpan().SequenceEqual(b[name]), name + " differs");
    }

    private static List<ShowLogEntry> Rows(ShowLog journal) => journal.Tail(500).Where(e => e.Kind == "LowerThirdExport").ToList();

    /// <summary>An export with no desk around it: this thread is the one it tells, as it is for a desk that is built here.</summary>
    private static LowerThirdExportService Alone(ShowLog journal, bool desk, Func<bool> isLive)
    {
        UiThread.Capture();
        RenderingModule.Register();                                      // as every desk does: a plan asks the drawing side about each name
        return new LowerThirdExportService(journal, desk, isLive);
    }

    private ShowLog Journal()
    {
        Directory.CreateDirectory(Out("desk"));
        return new ShowLog(Out("desk"));
    }

    // ---- the files -------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void TheFilesAreTheToolsAndNoneIsDrawnOnTheDesksThread()
    {
        var b = TestApp.Boot();
        try
        {
            b.Vm.IsSandboxActive = false;
            Show(b.Vm.State, 50);
            var show = Path.Combine(_dir, "opening.json");
            File.WriteAllText(show, JsonUtil.Serialize(b.Vm.State));
            var dll = typeof(LowerThirdExportServiceTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "PatternsLowerThirds").Value!;
            var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } named && File.Exists(named) ? named : "dotnet";
            var start = new ProcessStartInfo(host) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            foreach (var word in new[] { dll, "export", "--show", show, "--design", "1", "--out", Out("tool"), "--size", "640x360", "--size", "720x720" }) start.ArgumentList.Add(word);
            using (var tool = Process.Start(start)!)
            {
                var said = tool.StandardOutput.ReadToEnd();
                Assert.True(tool.WaitForExit(TimeSpan.FromMinutes(2)));
                Assert.True(tool.ExitCode == 0, said);
            }

            var exports = b.Services.Exports;
            Assert.Null(exports.Start(Request(b.Vm.State, Out("desk")) with { Sizes = new[] { new ExportSize(640, 360), new ExportSize(720, 720) } }));
            Assert.True(exports.Status.Running);
            // this is the desk's thread, and until the set is whole nothing is run on it
            var clock = Stopwatch.StartNew();
            while (!Directory.Exists(Path.Combine(Out("desk"), "Clean")) && clock.Elapsed < TimeSpan.FromSeconds(60)) Thread.Sleep(10);
            Assert.True(Directory.Exists(Path.Combine(Out("desk"), "Clean")), "no set was made while the desk's thread was held");
            Until(() => !exports.Status.Running, "the end of it");

            Assert.Equal(ExportOutcome.Done, exports.Status.Result!.Outcome);
            Assert.Equal(200, exports.Status.Done);
            Same(Path.Combine(Out("tool"), "Clean"), Path.Combine(Out("desk"), "Clean"));
            var row = Assert.Single(Rows(b.Services.Kernel.Journal));
            Assert.Equal(("desk", "Clean", "Done", "2 people, 2 sizes, 200 files into 'Clean'"), (row.Origin, row.Target, row.Outcome, row.Message));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A list the test edits while a thread that is not the desk's waits to read it.</summary>
    private sealed class Held(IReadOnlyList<LowerThirdEntry> people, ManualResetEventSlim edited) : IReadOnlyList<LowerThirdEntry>
    {
        private readonly int _desk = Environment.CurrentManagedThreadId;

        private IReadOnlyList<LowerThirdEntry> People
        {
            get
            {
                if (Environment.CurrentManagedThreadId != _desk) edited.Wait(TimeSpan.FromSeconds(30));
                return people;
            }
        }

        public LowerThirdEntry this[int index] => People[index];

        public int Count => People.Count;

        public IEnumerator<LowerThirdEntry> GetEnumerator() => People.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [AvaloniaFact]
    public void AnEditAfterStartReachesNoFile()
    {
        var state = new ShowState();
        Show(state, 40);
        using var exports = Alone(Journal(), desk: true, () => false);
        using var edited = new ManualResetEventSlim();
        Assert.Null(exports.Start(Request(state, Out()) with { People = new Held(state.LowerThirds.Entries, edited) }));
        state.LowerThirds.Entries[0].Name = "Somebody Else";
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "One More" });
        state.LowerThirds.Designs[0].Name = "Renamed";
        state.Brand.AccentColor = "#FF00FF00";
        edited.Set();
        Until(() => !exports.Status.Running, "the end of it");
        Assert.Equal("2 people, 1 size, 80 files into 'Clean'", exports.Status.Result!.Words);
        var sheet = File.ReadAllText(Path.Combine(Out(), "Clean", ExportMarker.People));
        Assert.Contains("p0001,Alex Morgan,Head of Product,Acme", sheet, StringComparison.Ordinal);
        Assert.DoesNotContain("Somebody", sheet, StringComparison.Ordinal);
    }

    // ---- one at a time, and never into a show --------------------------------------------------------------

    [AvaloniaFact]
    public void ASecondStartIsRefusedAndSoIsOneOnANode()
    {
        var state = new ShowState();
        Show(state, 100);
        var journal = Journal();
        using var exports = Alone(journal, desk: true, () => false);
        Assert.Null(exports.Start(Request(state, Out())));
        Assert.Equal("an export is under way: wait for it, or cancel it", exports.Start(Request(state, Out("other"))));
        exports.Cancel();
        Assert.Equal(ExportPhase.Stopping, exports.Status.Phase);
        Until(() => !exports.Status.Running, "the end of it");
        Assert.Equal(ExportOutcome.Cancelled, exports.Status.Result!.Outcome);
        Assert.False(Directory.Exists(Out("other")));
        Assert.Single(Rows(journal));
        Assert.Null(exports.Start(Request(state, Out("other"))));               // and once it has ended another starts

        using var node = Alone(journal, desk: false, () => false);
        Assert.Equal("only the desk exports", node.Start(Request(state, Out("node"))));
        Assert.True(node.Idle);
    }

    private static int Pictures(string folder) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories).Count() : 0;

    [AvaloniaFact]
    public void ALiveShowRefusesStartAndHoldsWhatIsUnderWayUntilDisarm()
    {
        var b = TestApp.Boot();
        try
        {
            b.Vm.IsSandboxActive = false;
            Show(b.Vm.State, 150);
            CueStacks.Caller(b.Vm.State).Cues.Add(new RunCueConfig { Number = "01", Name = "Walk-in" });
            var exports = b.Services.Exports;

            // the outputs up and nothing armed: the operator's afternoon, and an export runs in it
            Assert.True(b.Services.Actions.Execute(ShowActionKind.OutputsOn, ActionOrigin.Desk).Ok);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(exports.Start(Request(b.Vm.State, Out("held"))));
            Until(() => exports.Status.Done > 0, "the first pictures");

            b.Services.CueStack.SetArmed(true, ActionOrigin.Desk);
            Until(() => exports.Status.Phase == ExportPhase.Waiting, "the wait");
            var before = Pictures(Out("held"));
            Assert.InRange(before, 1, 299);
            var held = Stopwatch.StartNew();
            Until(() => held.ElapsedMilliseconds > 400, "a while");
            Assert.Equal(before, Pictures(Out("held")));
            Assert.Equal(ExportPhase.Waiting, exports.Status.Phase);

            b.Services.CueStack.SetArmed(false, ActionOrigin.Desk);
            Until(() => !exports.Status.Running, "the end of it");
            Assert.Equal(ExportOutcome.Done, exports.Status.Result!.Outcome);
            Assert.Null(exports.Start(Request(b.Vm.State, Out("straight"))));
            Until(() => !exports.Status.Running, "the end of the other");
            Same(Path.Combine(Out("straight"), "Clean"), Path.Combine(Out("held"), "Clean"));

            b.Services.CueStack.SetArmed(true, ActionOrigin.Desk);
            var refused = exports.Start(Request(b.Vm.State, Out("live")));
            Assert.Equal(LivePolicy.Refusal(LowerThirdExportService.LiveWords, true, true), refused);
            Assert.False(Directory.Exists(Out("live")));
            Assert.Equal(2, Rows(b.Services.Kernel.Journal).Count);              // a refused START is no export

            // and the outputs going dark lifts it as DISARM does
            Assert.True(b.Services.Actions.Execute(ShowActionKind.OutputsOff, ActionOrigin.Desk).Ok);
            Dispatcher.UIThread.RunJobs();
            Assert.False(exports.Live);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AWaitingExportIsCancelledWithoutWaitingForTheShow()
    {
        var state = new ShowState();
        Show(state, 100);
        var live = false;
        var journal = Journal();
        using var exports = Alone(journal, desk: true, () => live);
        Assert.Null(exports.Start(Request(state, Out())));
        live = true;
        exports.Follow();
        Until(() => exports.Status.Phase == ExportPhase.Waiting, "the wait");
        exports.Cancel();
        Until(() => !exports.Status.Running, "the end of it");
        Assert.Equal(ExportOutcome.Cancelled, exports.Status.Result!.Outcome);
        Assert.Equal(0, Pictures(Out()));
        Assert.Single(Rows(journal));
    }

    /// <summary>An export that has nothing to draw reads the set all the same, and a live show has the disk to itself: it waits, with its list on the desk.</summary>
    [AvaloniaFact]
    public void AShowThatGoesLiveHoldsWhatIsReadAndCopiedToo()
    {
        var state = new ShowState();
        Show(state, 1000);
        var live = false;
        using var exports = Alone(Journal(), desk: true, () => live);
        var request = Request(state, Out(), 32, 18);
        Assert.Null(exports.Start(request));
        Until(() => !exports.Status.Running, "the first set");
        Assert.Equal(ExportOutcome.Done, exports.Status.Result!.Outcome);
        Assert.Equal(2000, exports.Status.ToMake);

        // reading a set may be over before anybody goes live, and such an export wrote nothing: it is asked for again until one is caught
        for (var i = 0; i < 50 && exports.Status.Phase != ExportPhase.Waiting; i++)
        {
            live = false;
            exports.Follow();
            Assert.Null(exports.Start(request));
            Until(() => !exports.Status.Running || exports.Status.Changes is not null, "the list");
            live = exports.Status.Running;
            exports.Follow();
            Until(() => !exports.Status.Running || exports.Status.Phase == ExportPhase.Waiting, "the wait");
        }
        Assert.Equal(ExportPhase.Waiting, exports.Status.Phase);
        Assert.Equal((2, 0, 0L, null), (exports.Status.Changes!.Kept.Count, exports.Status.Changes.Make.Count, exports.Status.ToMake, exports.Status.Left));
        exports.Cancel();
        Until(() => !exports.Status.Running, "the end of it");
        Assert.Equal(ExportOutcome.Cancelled, exports.Status.Result!.Outcome);
        Assert.Equal(2000, Pictures(Out()));
    }

    /// <summary>What is made again is what the bar and the time left count, and the row says how much that was and of whom not.</summary>
    [AvaloniaFact]
    public void WhatIsMadeAgainIsWhatIsCounted()
    {
        var state = new ShowState();
        Show(state, 40);
        var journal = Journal();
        using var exports = Alone(journal, desk: true, () => false);
        Assert.Null(exports.Start(Request(state, Out())));
        Until(() => !exports.Status.Running, "the first set");
        state.LowerThirds.Entries[0].Role = Canary;
        exports.Ask(Request(state, Out()));
        Until(() => !exports.Looking, "the look");
        Assert.Equal(40, exports.Looked!.Estimate!.Value.Files);
        var look = exports.Looked.There!.Changes!;

        Assert.Null(exports.Start(Request(state, Out())));
        Until(() => !exports.Status.Running, "the end of it");
        Assert.Equal((40L, 40L), (exports.Status.Done, exports.Status.ToMake));
        Assert.Equal(ExportList.Why(exports.Looked ?? exports.Status.Plan!, look, names: true), ExportList.Why(exports.Status.Plan!, exports.Status.Changes!, names: true));
        var row = Rows(journal)[^1];
        Assert.Equal(("Done", "1 output made again, 1 kept, 80 files into 'Clean'"), (row.Outcome, row.Message));
    }

    // ---- the desk closes ----------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void ClosingTheDeskPartWayLeavesNoThreadNoTimerAndNoFile()
    {
        var timers = DeskTimers.RunningIds();
        var b = TestApp.Boot(dir: Out("home"));
        var exports = b.Services.Exports;
        try
        {
            b.Vm.IsSandboxActive = false;
            Show(b.Vm.State, 1000);
            Assert.Null(exports.Start(Request(b.Vm.State, Out())));
            Until(() => exports.Status.Done > 0, "the first pictures");
        }
        finally
        {
            b.Dispose();
        }
        Assert.True(exports.Idle);
        Assert.Contains(b.Services.ShutdownReport, s => s is { Step: "exports", Outcome: "ran" });
        Assert.Equal(0, DeskTimers.RunningNotIn(timers));
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(Out()), e => !e.EndsWith(".lock", StringComparison.Ordinal));
        var row = Assert.Single(Rows(new ShowLog(Out("home"))));
        Assert.Equal("Cancelled", row.Outcome);
        Assert.StartsWith("2 people, 1 size, 2000 files into 'Clean': stopped after ", row.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void ADeskThatClosesOnAWaitDoesNotWait()
    {
        var state = new ShowState();
        Show(state, 100);
        var live = false;
        var exports = Alone(Journal(), desk: true, () => live);
        Assert.Null(exports.Start(Request(state, Out())));
        live = true;
        exports.Follow();
        Until(() => exports.Status.Phase == ExportPhase.Waiting, "the wait");
        var clock = Stopwatch.StartNew();
        exports.Dispose();
        Assert.True(clock.Elapsed < LowerThirdExportService.CloseWait, $"it took {clock.Elapsed}");
        Assert.True(exports.Idle);
        Assert.Equal("the desk is closing", exports.Start(Request(state, Out())));
    }

    // ---- what is kept of it -------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void EveryEndHasOneRowAndNoRowOrLogLineNamesAPersonOrAPath()
    {
        var b = TestApp.Boot();
        try
        {
            b.Vm.IsSandboxActive = false;
            var design = Show(b.Vm.State, 40);
            var person = b.Vm.State.LowerThirds.Entries[0];
            person.Name = $"Alex {Canary}";
            var exports = b.Services.Exports;
            var journal = b.Services.Kernel.Journal;
            var folder = Out(Canary);

            ShowLogEntry Ended(ExportRequest request, ExportOutcome outcome)
            {
                var before = Rows(journal).Count;
                Assert.Null(exports.Start(request));
                Until(() => !exports.Status.Running, "the end of it");
                Assert.Equal(outcome, exports.Status.Result!.Outcome);
                var rows = Rows(journal);
                Assert.Equal(before + 1, rows.Count);
                Assert.Equal(outcome.ToString(), rows[^1].Outcome);
                return rows[^1];
            }

            Assert.Equal("2 people, 1 size, 80 files into 'Clean'", Ended(Request(b.Vm.State, folder), ExportOutcome.Done).Message);

            var named = Ended(Request(b.Vm.State, folder) with { Name = $"For Alex {Canary}" }, ExportOutcome.Done);
            Assert.Equal(("a set named after a person", "2 people, 1 size, 80 files into a set named after a person"), (named.Target, named.Message));

            var file = Path.Combine(_dir, Canary + ".txt");
            File.WriteAllText(file, "not a folder");
            Ended(Request(b.Vm.State, file), ExportOutcome.Failed);

            File.WriteAllText(Path.Combine(folder, "Clean", Canary + ".txt"), "somebody's");
            Assert.EndsWith("refused its place", Ended(Request(b.Vm.State, folder), ExportOutcome.Refused).Message, StringComparison.Ordinal);

            design.Elements.Add(new LowerThirdElement { Kind = LowerThirdElementKind.Image, Name = "Photo", Path = Path.Combine(folder, "gone.png") });
            person.Photo = Path.Combine(folder, "gone.png");
            Assert.StartsWith("nothing is exported: ", Ended(Request(b.Vm.State, folder), ExportOutcome.Refused).Message, StringComparison.Ordinal);

            Assert.Equal(5, Rows(journal).Count);
            Assert.DoesNotContain(Canary, string.Join('\n', Rows(journal)), StringComparison.OrdinalIgnoreCase);
            var log = File.ReadAllLines(Path.Combine(b.Services.Store.BaseDirectory, "patterns.log")).Where(l => l.Contains("Lower thirds as files", StringComparison.Ordinal)).ToList();
            Assert.Equal(5, log.Count);
            Assert.DoesNotContain(Canary, string.Join('\n', log), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            b.Dispose();
        }
    }

    // ---- the page's plans ------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void ThePageGetsThePlanItAskedForLastAndNoneWhileTheShowIsLive()
    {
        var state = new ShowState();
        Show(state, 50);
        var live = false;
        using var exports = Alone(Journal(), desk: true, () => live);
        for (var width = 320; width <= 640; width += 64) exports.Ask(Request(state, Out(), width));
        Assert.True(exports.Looking);
        Assert.Null(exports.Looked);
        Until(() => !exports.Looking, "the plan");
        Assert.Equal("640x360", Assert.Single(exports.Looked!.Sizes).ToString());
        Assert.NotNull(exports.Looked.Estimate);
        Assert.False(Directory.Exists(Out()));

        // what stands in the set's place is in it
        Directory.CreateDirectory(Path.Combine(Out(), "Clean"));
        File.WriteAllText(Path.Combine(Out(), "Clean", "notes.txt"), "somebody's");
        exports.Ask(Request(state, Out()));
        Until(() => !exports.Looking, "the plan");
        Assert.Equal(ExportMatter.Place, Assert.Single(exports.Looked!.Refusals).Matter);

        live = true;
        exports.Follow();
        exports.Ask(Request(state, Out()));
        Assert.False(exports.Looking);
        Assert.Null(exports.Looked);
        Until(() => exports.Idle, "the thread to end");
    }
}
