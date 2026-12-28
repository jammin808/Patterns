using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Sections;
using Patterns.Assistant;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Tests;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>
/// The desk's packages: made of the set the export's panel names, checked and approved there by a person and by nobody else, on the export's
/// thread and by its rules, and told of in rows that name nobody.
/// </summary>
public sealed class TitlePackagePanelTests : IDisposable
{
    private const string Canary = "Zanzibarcanary";

    private readonly TempFolder _dir = TempRun.Folder("lt-pack-desk-");

    public void Dispose() => _dir.Dispose();

    /// <summary>A folder nobody's row may name.</summary>
    private string Private(string name) => Path.Combine(_dir, Canary, name);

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

    private static void Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static void Show(ShowState state, int frames = 30)
    {
        var clean = LowerThirdPresets.Create("Clean");
        clean.Timed = true;
        clean.InMs = clean.OutMs = 200;
        clean.HoldMs = frames * 20 - clean.InMs - clean.OutMs;
        state.LowerThirds.Designs.Clear();
        state.LowerThirds.Entries.Clear();
        state.LowerThirds.Designs.Add(clean);
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = $"Alex {Canary}", Role = "Head of Product", SheetId = "42" });
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Sam Patel", Role = "Guest", SheetId = "7", HoldBack = true });
    }

    private TestApp.Booted Boot()
    {
        var b = TestApp.Boot();
        b.Vm.IsSandboxActive = false;
        Show(b.Vm.State);
        b.Vm.SelectedLowerThird = b.Vm.State.LowerThirds.Designs[0];
        b.Vm.ExportFiles.FolderText = Private("sets");
        b.Vm.ExportFiles.SizesText = "160x90";
        b.Vm.ExportFiles.Package.FolderText = Private("packages");
        return b;
    }

    /// <summary>The panel open and its set made, with MAKE on.</summary>
    private static TitlePackagePanel Exported(TestApp.Booted b)
    {
        var panel = b.Vm.ExportFiles;
        panel.Open(b.Vm.State.LowerThirds.Designs[0], null);
        Until(() => panel.CanStart, "the export's plan");
        panel.StartCommand.Execute(null);
        Until(() => panel.ResultWords.Length > 0, "the set");
        Assert.StartsWith("✓", panel.ResultWords, StringComparison.Ordinal);
        Ready(panel.Package);
        return panel.Package;
    }

    private static void Ready(TitlePackagePanel package)
    {
        var clock = Stopwatch.StartNew();
        while (!package.CanMake && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.True(package.CanMake, package.Counts + " " + string.Join(" · ", package.Findings));
    }

    private static List<ShowLogEntry> Rows(ShowLog journal) => journal.Tail(500).Where(e => e.Kind.StartsWith("Package", StringComparison.Ordinal)).ToList();

    private static void Ended(TitlePackagePanel package) => Until(() => !package.IsRunning && package.CanLook, "the end of it");

    // ---- making ----------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void MakeIsOffWithItsReasonUntilTheSetThePageNamesIsThereAndTheShows()
    {
        var b = Boot();
        try
        {
            var (panel, package) = (b.Vm.ExportFiles, b.Vm.ExportFiles.Package);
            Assert.False(package.CanMake);
            panel.Open(b.Vm.State.LowerThirds.Designs[0], null);
            Assert.Equal("Working it out…", package.Counts);
            Until(() => panel.CanStart, "the export's plan");
            Assert.Equal("A package is made of a finished set, and 'Clean' is not there yet: START makes it", package.Counts);
            Assert.False(package.MakeCommand.CanExecute(null));

            panel.StartCommand.Execute(null);
            Assert.Equal("an export is under way: wait for it, or cancel it", package.Counts);
            Assert.False(package.CanMake);
            Until(() => panel.ResultWords.Length > 0, "the set");
            Ready(package);
            Assert.StartsWith("'Clean-r001': 2 people, ", package.Counts, StringComparison.Ordinal);
            Assert.True(package.MakeCommand.CanExecute(null));

            package.ReleaseText = "two";
            Assert.False(package.CanMake);
            Assert.StartsWith("a release is a number from 1 to ", package.Counts, StringComparison.Ordinal);
            package.ReleaseText = "12";
            Ready(package);
            Assert.StartsWith("'Clean-r012': ", package.Counts, StringComparison.Ordinal);
            package.FolderText = " ";
            Assert.Equal("no folder is given to make the package in", package.Counts);
            package.FolderText = Path.Combine(Private("sets"), "Clean");                // a package in the set it is made of
            Until(() => package.Counts.StartsWith("No package: ", StringComparison.Ordinal), "the refusal");
            Assert.False(package.CanMake);
            Assert.Contains(package.Findings, f => f.StartsWith("✕ 'Clean' is a set of titles", StringComparison.Ordinal));
            package.FolderText = Private("packages");
            package.ReleaseText = "";
            Ready(package);

            // the show moves on: the set is not its title any more
            b.Vm.State.LowerThirds.Entries[1].Role = "Chair";
            b.Services.Bus.Publish(b.Vm.State);
            Until(() => package.Counts == "No package: 1 thing to mend", "the changed role");
            Assert.Contains("Export it again first", Assert.Single(package.Findings), StringComparison.Ordinal);
            Assert.False(package.MakeCommand.CanExecute(null));
            package.MakeCommand.Execute(null);
            Assert.Equal(PackageWork.None, b.Services.Packages.Status.Work);
            b.Vm.State.LowerThirds.Entries[1].Role = "Guest";
            b.Services.Bus.Publish(b.Vm.State);
            Ready(package);

            // and while the show is live
            Assert.True(b.Services.Actions.Execute(ShowActionKind.OutputsOn, ActionOrigin.Desk).Ok);
            b.Services.CueStack.SetArmed(true, ActionOrigin.Desk);
            Until(() => b.Services.Exports.Live, "the show to be live");
            Assert.Equal(LivePolicy.Refusal(TitlePackageService.LiveWords, armed: true, outputsLive: true), package.Counts);
            Assert.False(package.CanMake);
            Assert.False(package.CanLook);
            b.Services.CueStack.SetArmed(false, ActionOrigin.Desk);
            Ready(package);
            Assert.False(Directory.Exists(Private("packages")));
            Assert.Empty(Rows(b.Services.Kernel.Journal));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Made, checked and approved: the row, the log's line and the status say the same, and none of them who, by whom or where.</summary>
    [AvaloniaFact]
    public void EachThingIsSaidOnceInOneWayAndNamesNobody()
    {
        var b = Boot();
        try
        {
            var package = Exported(b);
            var journal = b.Services.Kernel.Journal;
            var said = new List<string>();
            void Said(string kind, string outcome, string words)
            {
                var row = Rows(journal)[^1];
                Assert.Equal((kind, "desk", "Clean-r001", outcome), (row.Kind, row.Origin, row.Target, row.Outcome));
                Assert.Equal(words, row.Message);
                Assert.Equal($"Lower thirds as a package, Clean-r001: {words}", b.Vm.StatusMessage);
                said.Add(b.Vm.StatusMessage);
                Assert.Equal(said.Count, Rows(journal).Count);
            }

            package.MakeCommand.Execute(null);
            Assert.True(package.IsRunning);
            Assert.False(package.IsAsking);
            Assert.False(package.CanLook);
            Ended(package);
            var at = Path.Combine(Private("packages"), "Clean-r001");
            var whole = PackageCheck.Whole(at);
            var digits = PackageManifest.Short(whole.Hash);
            var count = whole.Manifest!.Files.Count;
            Assert.StartsWith("✓ 'Clean-r001' is made: ", package.ResultWords, StringComparison.Ordinal);
            var bytes = whole.Bytes + new FileInfo(Path.Combine(at, PackageManifest.Name)).Length;
            Said("PackageMake", "Done", $"made, 2 people, {count} files, {ExportPlan.Megabytes(bytes)} MB, {digits}");

            // it was read back whole, and is the one that is looked at: its digits, who is held back, and no name
            Assert.Equal((at, digits, "not approved", true, ""), (package.LookedText, package.Digits, package.ApprovalWords, package.AsksName, package.ByText));
            Assert.StartsWith($"✓ valid: {count} files", package.CheckWords, StringComparison.Ordinal);
            Assert.StartsWith("id-7 is held back from the contact sheet: look at it yourself", package.HeldBack, StringComparison.Ordinal);

            package.CheckCommand.Execute(null);
            Ended(package);
            Said("PackageCheck", "Valid", $"valid, 2 people, {count} files, every byte read, not approved, {digits}");
            Assert.Equal(("", "1 person is held back from the contact sheet: look for whoever is in 'media' and not on it"), (package.ResultWords, package.HeldBack));

            package.ByText = $"Nora {Canary}";
            package.ApproveCommand.Execute(null);
            Ended(package);
            Said("PackageApprove", "Approved", $"approved, 2 people, {count} files, {digits}");
            Assert.StartsWith($"approved by Nora {Canary}, ", package.ApprovalWords, StringComparison.Ordinal);
            Assert.Equal(ApprovalStanding.Approved, PackageCheck.Whole(at).Standing);

            package.QuickCommand.Execute(null);
            Ended(package);
            Said("PackageCheck", "Complete", $"complete, 2 people, {count} files by name and size, no byte read, an approval is there, {digits}");

            // the next one is the next release, and nothing of the first is its own
            Ready(package);
            Assert.StartsWith("'Clean-r002': ", package.Counts, StringComparison.Ordinal);
            package.MakeCommand.Execute(null);
            Ended(package);
            Assert.Equal(("not approved", ""), (package.ApprovalWords, package.ByText));
            Assert.NotEqual(digits, package.Digits);

            var log = File.ReadAllLines(Path.Combine(b.Services.Store.BaseDirectory, "patterns.log"));
            foreach (var line in said) Assert.Single(log, l => l.EndsWith(line + ".", StringComparison.Ordinal));
            Assert.DoesNotContain(log, l => l.Contains(Canary, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(journal.Tail(500), e => e.ToString().Contains(Canary, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            b.Dispose();
        }
    }

    // ---- approving ---------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public void ApproveIsOnlyForTheFolderThatWasReadWholeWithANameTypedForIt()
    {
        var b = Boot();
        try
        {
            var package = Exported(b);
            package.MakeCommand.Execute(null);
            Ended(package);
            var first = package.LookedText;
            var other = Private("stick");
            Copy(first, other);
            var approval = Path.Combine(other, PackageManifest.Approval);

            Assert.False(package.CanApprove);
            Assert.Equal("type your name to approve", package.ApproveWhy);
            package.ByText = "A. Producer";
            Assert.True(package.CanApprove);

            // another folder: not checked, and nobody's name on it
            package.LookedText = other;
            Assert.Equal(("", "", false, false), (package.ByText, package.CheckWords, package.AsksName, package.CanApprove));
            package.ByText = "A. Producer";
            Assert.False(package.CanApprove);
            Assert.False(package.ApproveCommand.CanExecute(null));
            package.LookedText = first;                                            // and back: it is looked at again first
            Assert.Equal("", package.CheckWords);

            package.LookedText = other;
            package.QuickCommand.Execute(null);
            Ended(package);
            package.ByText = "A. Producer";
            Assert.StartsWith("△ complete", package.CheckWords, StringComparison.Ordinal);
            Assert.False(package.CanApprove);
            Assert.Equal("To approve it, CHECK it: a quick look reads no picture.", package.ApproveWhy);
            Assert.Equal("check the package first, every byte of it", b.Services.Packages.Approve("A. Producer", []));

            package.CheckCommand.Execute(null);
            Ended(package);
            Assert.Equal("", package.ByText);                                      // typed each time
            package.ByText = "A. Producer";
            Assert.True(package.CanApprove);

            // the list became another one between the check and the press
            var manifest = Path.Combine(other, PackageManifest.Name);
            var bytes = File.ReadAllBytes(manifest);
            File.WriteAllBytes(manifest, [.. bytes, (byte)'\n']);
            package.ApproveCommand.Execute(null);
            Ended(package);
            Assert.False(File.Exists(approval));
            Assert.Equal("not approved: it is another package than the one that was checked. Check it again", package.ApproveWhy);
            Assert.Equal(("", false), (package.CheckWords, package.CanApprove));
            Assert.Equal(("PackageApprove", "Refused", "not approved"), (Rows(b.Services.Kernel.Journal)[^1].Kind, Rows(b.Services.Kernel.Journal)[^1].Outcome, Rows(b.Services.Kernel.Journal)[^1].Message));
            File.WriteAllBytes(manifest, bytes);

            // somebody else approved the same files meanwhile: theirs stays
            package.CheckCommand.Execute(null);
            Ended(package);
            Assert.NotNull(PackageApproval.Give(other, PackageCheck.Whole(other), "Somebody Else", () => DateTime.UtcNow).Check);
            var theirs = File.ReadAllBytes(approval);
            package.ByText = "A. Producer";
            package.ApproveCommand.Execute(null);
            Ended(package);
            Assert.Equal("it has an approval already, and none is written over", package.ApproveWhy);
            Assert.Equal(theirs, File.ReadAllBytes(approval));
            package.CheckCommand.Execute(null);
            Ended(package);
            Assert.StartsWith("approved by Somebody Else, ", package.ApprovalWords, StringComparison.Ordinal);
            Assert.False(package.AsksName);

            // one byte of one picture: named, and approved no more
            var picture = Directory.GetFiles(Path.Combine(other, "media"), "*.png", SearchOption.AllDirectories)[0];
            var pixels = File.ReadAllBytes(picture);
            pixels[^1] ^= 1;
            File.WriteAllBytes(picture, pixels);
            package.CheckCommand.Execute(null);
            Ended(package);
            Assert.StartsWith("✕ differs: 1 thing is not as listed", package.CheckWords, StringComparison.Ordinal);
            Assert.StartsWith(Path.GetRelativePath(other, picture).Replace('\\', '/') + ": ", Assert.Single(package.CheckFindings), StringComparison.Ordinal);
            Assert.StartsWith("not approved", package.ApprovalWords, StringComparison.Ordinal);
            Assert.False(package.AsksName);
        }
        finally
        {
            b.Dispose();
        }
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var into = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            File.Copy(file, into);
        }
    }

    // ---- the thread, and the show ----------------------------------------------------------------------------------

    /// <summary>The two services with no desk round them: this thread is the one they tell.</summary>
    private static (LowerThirdExportService Exports, TitlePackageService Packages) Alone(ShowLog journal, bool desk, Func<bool> isLive)
    {
        UiThread.Capture();
        RenderingModule.Register();                                      // as every desk does: a plan asks the drawing side about each name
        var exports = new LowerThirdExportService(journal, desk, isLive);
        return (exports, new TitlePackageService(exports, journal));
    }

    private ShowLog Journal()
    {
        Directory.CreateDirectory(Private("desk"));
        return new ShowLog(Private("desk"));
    }

    private PackageRequest Set(LowerThirdExportService exports, ShowState state)
    {
        Assert.Null(exports.Start(new ExportRequest
        {
            Design = state.LowerThirds.Designs[0],
            Brand = state.Brand,
            People = state.LowerThirds.Entries,
            Sizes = new[] { new ExportSize(160, 90) },
            Folder = Private("sets"),
        }));
        Until(() => !exports.Status.Running, "the set");
        Assert.True(exports.Status.Result!.Outcome == ExportOutcome.Done, exports.Status.Result.Words + " " + string.Join(" · ", exports.Looked?.Refusals.Select(r => r.Words) ?? []));
        return new PackageRequest { Set = exports.Status.Result.Folder, Design = state.LowerThirds.Designs[0], Brand = state.Brand, People = state.LowerThirds.Entries, Folder = Private("packages") };
    }

    private int FilesOf(string folder) => Directory.Exists(Private(folder)) ? Directory.EnumerateFiles(Private(folder), "*", SearchOption.AllDirectories).Count() : 0;

    [AvaloniaFact]
    public void AllOfItHoldsWhileTheShowIsLiveAndGoesOnAfterIt()
    {
        var state = new ShowState();
        Show(state);
        var (live, journal) = (false, Journal());
        var (exports, packages) = Alone(journal, desk: true, () => live);
        using (exports)
        {
            var request = Set(exports, state);
            void Live(bool now)
            {
                live = now;
                exports.Follow();
            }

            // the show goes live after the press was allowed and before the first step: the worker is told of it before there is any work
            void Held(Func<string?> press, Func<bool> asBefore, string words)
            {
                Live(true);
                live = false;
                Assert.Null(press());
                live = true;
                Until(() => packages.Status.Waiting, "the wait");
                var clock = Stopwatch.StartNew();
                Until(() => clock.ElapsedMilliseconds > 250, "a while");
                Assert.True(packages.Status.Waiting);
                Assert.True(asBefore(), words);
                Assert.Contains("wait for it, or stop it", packages.Check(Private("packages"), true, []), StringComparison.Ordinal);
                Live(false);
                Until(() => !packages.Status.Running && !exports.Busy, "the end of it");
            }

            Held(() => packages.Make(request), () => !Directory.Exists(Path.Combine(Private("packages"), "Clean-r001")), "a package was made in a live show");
            Assert.Equal(ExportOutcome.Done, packages.Status.Result!.Outcome);
            var at = packages.Status.Folder;
            Held(() => packages.Check(at, whole: true, []), () => packages.Status.Check is null, "a check ended in a live show");
            Assert.Equal(PackageState.Valid, packages.Status.Check!.State);
            Held(() => packages.Approve("A. Producer", []), () => !File.Exists(Path.Combine(at, PackageManifest.Approval)), "an approval was written in a live show");
            Assert.Equal(ApprovalStanding.Approved, packages.Status.Check!.Standing);

            Live(true);
            var refusal = LivePolicy.Refusal(TitlePackageService.LiveWords, armed: true, outputsLive: true);
            Assert.Equal((refusal, refusal, refusal), (packages.Make(request), packages.Check(at, false, []), packages.Approve("A. Producer", [])));
            packages.Ask(request);
            Assert.False(packages.Looking);
            Assert.Equal(3, Rows(journal).Count);
        }
    }

    [AvaloniaFact]
    public void OneThingAtATimeAndNothingOfItOnTheDesksThread()
    {
        var state = new ShowState();
        Show(state, 200);
        var journal = Journal();
        var (exports, packages) = Alone(journal, desk: true, () => false);
        using (exports)
        {
            var request = Set(exports, state);
            Assert.Null(packages.Make(request));
            Assert.Equal("a package is being made: wait for it, or stop it", packages.Make(request));
            Assert.Equal("a package is being made: wait for it, or stop it", exports.Refusal());
            Assert.Equal(PackageWork.Making, packages.Status.Work);
            // this is the desk's thread, and it does nothing until the package is there
            void Without(int rows, string what)
            {
                var clock = Stopwatch.StartNew();
                while (Rows(journal).Count < rows && clock.Elapsed < TimeSpan.FromSeconds(60)) Thread.Sleep(5);
                Assert.True(Rows(journal).Count == rows, what + " waited for the desk's thread");
                Assert.True(packages.Status.Running, what + " was done before the press came back");
                Until(() => !packages.Status.Running && !exports.Busy, "the end of it");
            }
            Without(1, "the making");
            var at = packages.Status.Folder;
            Assert.Null(packages.Check(at, whole: true, []));
            Without(2, "the check");
            Assert.Null(packages.Approve("A. Producer", []));
            Without(3, "the approval");
            Assert.Equal(ApprovalStanding.Approved, packages.Status.Check!.Standing);

            // an approval that is stopped found nothing: what was checked can be approved by the next press
            File.Delete(Path.Combine(at, PackageManifest.Approval));
            Assert.Null(packages.Check(at, whole: true, []));
            Until(() => !packages.Status.Running && !exports.Busy, "the check without it");
            Assert.Null(packages.Approve("A. Producer", []));
            packages.Cancel();
            Until(() => !packages.Status.Running && !exports.Busy, "the stopped approval");
            Assert.Equal((PackageState.Valid, "not approved: it was stopped", false), (packages.Status.Check!.State, packages.Status.Trouble, File.Exists(Path.Combine(at, PackageManifest.Approval))));
            Assert.Null(packages.Approve("A. Producer", []));
            Until(() => !packages.Status.Running && !exports.Busy, "the next press");
            Assert.Equal(ApprovalStanding.Approved, packages.Status.Check!.Standing);

            // stopped: nothing of the next one is left, and it can be asked for again
            Assert.Null(packages.Make(request));
            packages.Cancel();
            Assert.True(packages.Status.Stopping);
            Until(() => !packages.Status.Running && !exports.Busy, "the stop");
            Assert.Equal(ExportOutcome.Cancelled, packages.Status.Result!.Outcome);
            Assert.Equal(["Clean-r001"], Directory.GetFileSystemEntries(Private("packages")).Select(Path.GetFileName));
            Assert.Null(packages.Check(at, whole: true, []));
            packages.Cancel();
            Until(() => !packages.Status.Running && !exports.Busy, "the other stop");
            Assert.Equal(PackageState.Stopped, packages.Status.Check!.State);
        }

        var (node, onNode) = Alone(journal, desk: false, () => false);
        using (node)
        {
            Assert.Equal(("only the desk exports", "only the desk exports"), (onNode.Make(new PackageRequest { Set = _dir, Folder = _dir, Design = state.LowerThirds.Designs[0], Brand = state.Brand, People = [] }), onNode.Check(_dir, true, [])));
            Assert.True(node.Idle);
        }
    }

    [AvaloniaFact]
    public void ADeskThatClosesInTheMiddleLeavesNothingAndItsRow()
    {
        var state = new ShowState();
        Show(state, 200);
        var (live, journal) = (false, Journal());
        var (exports, packages) = Alone(journal, desk: true, () => live);
        var request = Set(exports, state);
        // on a busy machine this thread may come back after the last file: that package is taken away, and it is made again
        for (var tries = 0; tries < 20 && !packages.Status.Waiting; tries++)
        {
            live = false;
            exports.Follow();
            if (Directory.Exists(Private("packages"))) Directory.Delete(Private("packages"), recursive: true);
            Assert.Null(packages.Make(request));
            Until(() => packages.Status.Step is { Done: > 0 } || !packages.Status.Running, "the first files");
            live = true;
            exports.Follow();
            Until(() => packages.Status.Waiting || (!packages.Status.Running && !exports.Busy), "the wait");
        }
        Assert.True(packages.Status.Waiting, "it was made before the show was live");
        Assert.NotEqual(0, FilesOf("packages"));
        exports.Dispose();
        Assert.True(exports.Idle);
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(Private("packages")), e => !e.EndsWith(".lock", StringComparison.Ordinal));
        Assert.Equal(("PackageMake", "Cancelled", "stopped, and nothing is made"), (Rows(journal)[^1].Kind, Rows(journal)[^1].Outcome, Rows(journal)[^1].Message));
        Assert.Equal("the desk is closing", packages.Make(request));
    }

    // ---- the page, and every other door ------------------------------------------------------------------------------

    [AvaloniaFact]
    public void ThePartStandsInANarrowColumnWithEverythingInIt()
    {
        var b = Boot();
        try
        {
            var package = Exported(b);
            var host = new Window { DataContext = b.Vm, Width = 360, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            package.MakeCommand.Execute(null);
            Ended(package);
            Ready(package);
            package.ByText = "A. Producer";
            Settle();
            var card = host.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "PackagePart");
            var scroll = host.GetVisualDescendants().OfType<ScrollViewer>().Single(c => c.Name == "PageScroll");
            T Named<T>(string name) where T : Control => card.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            foreach (var name in new[] { "PackageMake", "PackageCheck", "PackageQuick", "PackageSheet", "PackageApprove" }) Assert.True(Named<Button>(name).IsEffectivelyVisible, name);
            foreach (var name in new[] { "PackageRelease", "PackageFolder", "PackageLooked", "PackageBy" }) Assert.True(Named<TextBox>(name).IsEffectivelyVisible, name);
            Assert.True(Named<Button>("PackageApprove").IsEffectivelyEnabled);
            Assert.Equal(TitlePackagePanel.Note, Named<TextBlock>("PackageNote").Text);
            Assert.Equal("Your name for these exact files. It is a note, not a signature.", TitlePackagePanel.Note);
            Assert.Contains("only its contact sheet is for showing round", Named<TextBlock>("PackageConfidential").Text, StringComparison.Ordinal);
            foreach (var control in card.GetVisualDescendants().OfType<Control>().Where(c => c is TextBox or Button or TextBlock && c.IsEffectivelyVisible))
            {
                if (!control.IsEffectivelyVisible || control.GetVisualAncestors().OfType<ScrollViewer>().First() != scroll) continue;    // inside a box, its own scroll holds it
                var at = control.TranslatePoint(new Point(0, 0), card)!.Value.X;
                Assert.True(at >= 0 && at + control.Bounds.Width <= card.Bounds.Width + 0.5, $"{control.GetType().Name} {control.Name} runs from {at:0} to {at + control.Bounds.Width:0} in a part of {card.Bounds.Width:0}");
            }
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Making is work and approving is a person's: neither has a verb, a deck key or a kind the assistant may propose.</summary>
    [AvaloniaFact]
    public void NoVerbNoKeyAndNoProposalReachesAPackage()
    {
        static bool Speaks(string words) => words.Contains("package", StringComparison.OrdinalIgnoreCase) || words.Contains("contact sheet", StringComparison.OrdinalIgnoreCase) || words.Contains("approval", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Enum.GetNames<ShowActionKind>(), Speaks);
        Assert.DoesNotContain(Enum.GetNames<TargetKind>(), Speaks);
        Assert.DoesNotContain(ActionSpec.CueKinds.Select(k => k.ToString()), Speaks);
        Assert.DoesNotContain(AssistantProposal.Kinds, Speaks);
        var lines = Path.Combine(ModuleRulesTests.RepoRoot()!, "integrations", "companion-module-patterns", "test", "lines.txt");
        Assert.DoesNotContain(File.ReadLines(lines), Speaks);

        var b = Boot();
        try
        {
            var package = Exported(b);
            package.MakeCommand.Execute(null);
            Ended(package);
            var rows = Rows(b.Services.Kernel.Journal).Count;
            foreach (var line in new[] { "PACKAGE", "PACKAGE MAKE Clean", "PACKAGE APPROVE A. Producer", "LOWERTHIRD PACKAGE", "LOWERTHIRD PACKAGE APPROVE A. Producer", "APPROVE" })
            {
                var reply = TestApp.Pump(new CommandRouter(b.Services).ExecuteAsync(ControlProtocol.Parse(line)));
                Assert.True(reply.StartsWith("ERR", StringComparison.Ordinal), $"{line}: {reply}");
            }
            Assert.Equal(rows, Rows(b.Services.Kernel.Journal).Count);
            Assert.False(File.Exists(Path.Combine(package.LookedText, PackageManifest.Approval)));
        }
        finally
        {
            b.Dispose();
        }
    }
}
