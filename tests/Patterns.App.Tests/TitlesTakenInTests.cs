using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Sections;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Rendering.LowerThirds.Package;
using Patterns.Tests;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace Patterns.App.Tests;

/// <summary>TAKE THE TITLES IN, pressed on a desk: what the list said is what is done, nothing of it goes on air, and a press that ends early leaves the show and its folder as they were.</summary>
public sealed class TitlesTakenInTests : IDisposable
{
    private const string Canary = "Zanzibarcanary";

    private readonly TempFolder _dir = TempRun.Folder("lt-taken-");

    public void Dispose() => _dir.Dispose();

    private readonly ITestOutputHelper _out;

    public TitlesTakenInTests(ITestOutputHelper output) => _out = output;

    private static void Until(Func<bool> done, string what, Action<TimeSpan, long>? turn = null)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), "waited a minute for " + what);
            var (began, had) = (clock.Elapsed, GC.GetAllocatedBytesForCurrentThread());
            Dispatcher.UIThread.RunJobs();
            turn?.Invoke(clock.Elapsed - began, GC.GetAllocatedBytesForCurrentThread() - had);
            Thread.Sleep(5);
        }
    }

    /// <summary>A whole package of one person, met by their id, and one who is new, with one picture for both: a title with a photograph is made for nobody without one.</summary>
    private string Package(List<LowerThirdEntry>? crowd = null)
    {
        RenderingModule.Register();                                      // as every desk does: a plan asks the drawing side about each name
        var photo = Path.Combine(_dir, Canary + ".png");
        using (var surface = SKSurface.Create(new SKImageInfo(80, 80)))
        {
            surface.Canvas.Clear(SKColors.Teal);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(photo, data.ToArray());
        }
        var design = LowerThirdPresets.Create(crowd is null ? "Headshot" : "Clean");
        (design.Name, design.Timed, design.InMs, design.HoldMs, design.OutMs) = ("Opening", true, 100, 200, 100);
        List<LowerThirdEntry> people = crowd ?? [new() { Name = $"Kim {Canary}", Role = "Chair", SheetId = "42", Photo = photo }, new() { Name = "Sam Patel", Role = "Guest", SheetId = "7", Photo = photo }];
        var plan = LowerThirdExport.Plan(new ExportRequest { Design = design, Brand = new BrandKit(), People = people, Sizes = [crowd is null ? new ExportSize(160, 90) : new ExportSize(64, 36)], Still = crowd is not null, Folder = Path.Combine(_dir, "sets") });
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var set = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        var package = TitlePackage.Plan(new PackageRequest { Set = set.Folder, Design = design, Brand = new BrandKit(), People = people, Folder = Path.Combine(_dir, "packages") });
        Assert.True(package.Ready, string.Join("; ", package.Refusals.Select(r => r.Words)));
        return TitlePackage.Run(package, null, null, CancellationToken.None).Folder;
    }

    private static TestApp.Booted Boot()
    {
        var b = TestApp.Boot();
        b.Vm.IsSandboxActive = false;
        var lowers = b.Vm.State.LowerThirds;
        lowers.Designs.Clear();
        lowers.Entries.Clear();
        lowers.Designs.Add(LowerThirdPresets.Create("Clean"));
        lowers.DefaultDesignId = lowers.Designs[0].Id;
        lowers.Entries.Add(new LowerThirdEntry { Name = "Kim Lee", Role = "Host", Company = "Acme", SheetId = "42" });
        return b;
    }

    private static TitlePackagePanel Checked(TestApp.Booted b, string package)
    {
        var panel = b.Vm.ExportFiles.Package;
        panel.LookedText = package;
        panel.CheckCommand.Execute(null);
        Until(() => !panel.IsRunning && panel.CanLook, "the check");
        Assert.StartsWith("✓ valid", panel.CheckWords, StringComparison.Ordinal);
        return panel;
    }

    private static string[] Media(TestApp.Booted b) => Directory.Exists(b.Services.Store.MediaDirectory) ? Directory.GetFiles(b.Services.Store.MediaDirectory, "title-*") : [];

    private static void Ended(TitlePackagePanel panel) => Until(() => !panel.IsRunning && panel.CanLook, "the end of it");

    [AvaloniaFact]
    public void ThePressDoesWhatTheListSaidAndNothingGoesOnAir()
    {
        var package = Package();
        var b = Boot();
        try
        {
            var lowers = b.Vm.State.LowerThirds;
            // somebody is on the air by the words they have now, and EDIT SAFE is open over it
            b.Vm.SelectedLowerThird = lowers.Designs[0];
            Assert.True(b.Services.Actions.Execute(ShowActionKind.LowerThirdShow, ActionOrigin.Desk, "", lowers.Entries[0].Id).Ok);
            var shown = b.Services.AirState.LowerThirds.Active!.PersonName;
            Assert.Equal("Kim Lee", shown);
            b.Vm.IsSandboxActive = true;
            lowers = b.Vm.State.LowerThirds;
            var (star, brand) = (lowers.DefaultDesignId, JsonUtil.Serialize(b.Vm.State.Brand));

            var panel = Checked(b, package);
            Assert.Equal("Its title joins this show as 'Opening'. 1 person is new, 1 changed:", panel.TakeWords);
            Assert.Equal(2, panel.TakeChanges.Count);
            Assert.StartsWith($"'Kim Lee': 'Kim Lee' → 'Kim {Canary}', role 'Host' → 'Chair', photograph nothing → 'title-", panel.TakeChanges[0], StringComparison.Ordinal);
            Assert.Equal("new: 'Sam Patel, Guest'", panel.TakeChanges[1]);
            Assert.Equal((1, 1), (lowers.Designs.Count, lowers.Entries.Count));
            Assert.Empty(Media(b));

            Assert.True(panel.TakeCommand.CanExecute(null));
            panel.TakeCommand.Execute(null);
            Ended(panel);
            Assert.Equal("✓ 'Opening' is in this show, with 1 new person and 1 changed: what you change here is not in the package. Export and package again for the player.", panel.TakeResult);
            Assert.Equal((2, 2, star), (lowers.Designs.Count, lowers.Entries.Count, lowers.DefaultDesignId));
            Assert.Equal(($"Kim {Canary}", "Chair", "Acme"), (lowers.Entries[0].Name, lowers.Entries[0].Role, lowers.Entries[0].Company));
            Assert.Equal(Media(b).Single(), lowers.Entries[0].Photo);
            Assert.Equal(brand, JsonUtil.Serialize(b.Vm.State.Brand));
            Assert.True(b.Vm.IsSandboxActive);
            Assert.Equal((shown, 1), (b.Services.AirState.LowerThirds.Active!.PersonName, b.Services.AirState.LowerThirds.Designs.Count));
            // the list is of another press by now
            Assert.Equal("Its title is here already, as 'Opening', and stays as it is. 0 people are new, 0 changed:", panel.TakeWords);
            Assert.Equal("nobody in the list changes", Assert.Single(panel.TakeChanges));

            var row = b.Services.Kernel.Journal.Tail(500).Last(e => e.Kind == "PackageTake");
            Assert.Equal(("desk", "Opening-r001", "Done"), (row.Origin, row.Target, row.Outcome));
            Assert.Equal($"taken in, 1 person new, 1 changed, 1 picture copied, {panel.Digits}", row.Message);
            Assert.Equal($"Lower thirds as a package, Opening-r001: {row.Message}", b.Vm.StatusMessage);
            Assert.DoesNotContain(b.Services.Kernel.Journal.Tail(500).Where(e => e.Kind.StartsWith("Package", StringComparison.Ordinal)), e => e.ToString().Contains(Canary, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(File.ReadAllLines(Path.Combine(b.Services.Store.BaseDirectory, "patterns.log")), l => l.Contains(Canary, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A press that finds all of it here says so and does nothing; one that finds a picture gone puts it back; and a title that was edited is said, and another comes beside it.</summary>
    [AvaloniaFact]
    public void TakenTwiceItIsOneTitleAndSaidSo()
    {
        var package = Package();
        var b = Boot();
        try
        {
            var lowers = b.Vm.State.LowerThirds;
            var panel = Checked(b, package);
            void Take()
            {
                panel.TakeCommand.Execute(null);
                Ended(panel);
            }
            Take();
            var origin = lowers.Designs[1].Origin!;
            Assert.Equal(("Opening", 1, b.Services.Packages.Status.Check!.Hash), (origin.Package, origin.Release, origin.Hash));
            var before = JsonUtil.Serialize(b.Vm.State);
            Take();
            Assert.Equal("✕ Not taken in: all of it is here already, its title as 'Opening'", panel.TakeResult);
            Assert.Equal(before, JsonUtil.Serialize(b.Vm.State));
            Assert.Equal("Refused", b.Services.Kernel.Journal.Tail(100).Last(e => e.Kind == "PackageTake").Outcome);

            File.Delete(Media(b).Single());
            Take();
            Assert.Equal("✓ 'Opening' is in this show, with 0 new people and 0 changed: what you change here is not in the package. Export and package again for the player.", panel.TakeResult);
            Assert.Equal($"taken in, its title was here, 0 people new, 0 changed, 1 picture copied, {panel.Digits}", b.Services.Kernel.Journal.Tail(100).Last(e => e.Kind == "PackageTake").Message);
            Assert.Single(Media(b));
            Assert.Equal(2, lowers.Designs.Count);

            lowers.Designs[1].Width += 1;
            panel.CheckCommand.Execute(null);
            Ended(panel);
            Assert.StartsWith("Its title joins this show as 'Opening 2'. ", panel.TakeWords, StringComparison.Ordinal);
            Assert.Contains("△ 'Opening' is of this package too and was changed here since: it stays as it is, and the package's comes beside it", panel.TakeNotes);
            Take();
            Assert.StartsWith("✓ 'Opening 2' is in this show", panel.TakeResult, StringComparison.Ordinal);
            Assert.Equal(origin with { Taken = "" }, lowers.Designs[2].Origin! with { Taken = "" });
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AShowThatMovedOnIsLeftAsItIsAndSaidAgain()
    {
        var package = Package();
        var b = Boot();
        try
        {
            var panel = Checked(b, package);
            b.Vm.State.LowerThirds.Entries[0].Role = "Founder";
            var before = JsonUtil.Serialize(b.Vm.State.LowerThirds);
            panel.TakeCommand.Execute(null);
            Ended(panel);
            Assert.Equal("✕ Not taken in: the show changed since this was worked out: read it again", panel.TakeResult);
            Assert.Equal(before, JsonUtil.Serialize(b.Vm.State.LowerThirds));
            Assert.Empty(Media(b));
            Assert.Contains("role 'Founder' → 'Chair'", panel.TakeChanges[0], StringComparison.Ordinal);

            // a package that is not as listed, or was only looked at, offers nothing
            panel.QuickCommand.Execute(null);
            Ended(panel);
            Assert.Equal((false, false, ""), (panel.HasTitles, panel.CanTake, panel.TakeWords));
            File.AppendAllText(Path.Combine(package, "read-me.txt"), "x");
            panel.CheckCommand.Execute(null);
            Ended(panel);
            Assert.StartsWith("✕ differs", panel.CheckWords, StringComparison.Ordinal);
            Assert.Equal((false, false), (panel.HasTitles, panel.CanTake));
            Assert.Equal("check the package first, every byte of it", b.Services.Packages.Take(b.Services.Store.MediaDirectory, () => throw new InvalidOperationException(), []));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>
    /// A package of a thousand people: the page draws the lines in view and no more, and no turn of the desk's thread is long.
    /// </summary>
    [AvaloniaFact]
    public void AThousandPeopleDoNotHoldTheDesk()
    {
        const int people = 1000;
        var package = Package(Enumerable.Range(1, people).Select(i => new LowerThirdEntry { Name = $"Guest {i}", Role = $"Role {i}" }).ToList());
        var b = Boot();
        try
        {
            b.Vm.State.LowerThirds.Entries.Clear();
            for (var i = people; i > 0; i--) b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = $"Guest {i}", Role = "Host", Company = "Acme" });
            var host = new Window { DataContext = b.Vm, Width = 420, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var panel = b.Vm.ExportFiles.Package;
            b.Vm.ExportFiles.Open(b.Vm.State.LowerThirds.Designs[0], null);
            Dispatcher.UIThread.RunJobs();
            var longest = TimeSpan.Zero;
            panel.LookedText = package;
            panel.CheckCommand.Execute(null);
            Until(() => !panel.IsRunning && panel.CanLook, "the check", (turn, _) =>
            {
                if (turn > longest) longest = turn;
            });
            _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the longest turn of the desk's thread: {longest.TotalMilliseconds:0} ms"));
            Assert.Equal($"Its title joins this show as 'Opening'. 0 people are new, {people} changed:", panel.TakeWords);
            Assert.Equal(people, panel.TakeChanges.Count);
            Assert.InRange(longest.TotalMilliseconds, 0, 1000);

            var list = host.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "PackageTakeChanges");
            string[] Drawn() => list.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text!).ToArray();
            Assert.Contains($"'Guest {people}': role 'Host' → 'Role {people}'", Drawn()[0], StringComparison.Ordinal);
            Assert.InRange(Drawn().Length, 1, 40);

            longest = TimeSpan.Zero;
            panel.TakeCommand.Execute(null);
            Until(() => !panel.IsRunning && panel.CanLook, "the press", (turn, _) =>
            {
                if (turn > longest) longest = turn;
            });
            _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the longest turn with the press in it: {longest.TotalMilliseconds:0} ms"));
            Assert.StartsWith("✓ 'Opening' is in this show", panel.TakeResult, StringComparison.Ordinal);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>What taking a package would do is worked out on the export's thread. The desk's makes the copy of the show it is worked out on, and what that thread allocates shows that it does no more.</summary>
    [AvaloniaFact]
    public void TheDesksThreadCopiesTheShowAndComparesNothing()
    {
        static List<LowerThirdEntry> People(string role) => Enumerable.Range(1, 400).Select(i => new LowerThirdEntry { Name = $"Guest {i}", Role = role }).ToList();
        static long Allocated(Action of)
        {
            var had = GC.GetAllocatedBytesForCurrentThread();
            of();
            return GC.GetAllocatedBytesForCurrentThread() - had;
        }
        var package = Package(People("Speaker"));
        UiThread.Capture();
        Directory.CreateDirectory(Path.Combine(_dir, "desk"));
        var journal = new ShowLog(Path.Combine(_dir, "desk"));
        using var exports = new LowerThirdExportService(journal, true, () => false);
        var show = new TitlesShow(new LowerThirdsConfig { Entries = [.. People("Host")] }, new BrandKit(), [], []);
        var media = Path.Combine(_dir, "media");
        var packages = new TitlePackageService(exports, journal) { Into = (() => show, media) };

        var most = 0L;
        Assert.Null(packages.Check(package, whole: true, []));
        Until(() => !packages.Status.Running && !exports.Busy, "the check", (_, made) => most = Math.Max(most, made));
        Assert.Equal(400, packages.Status.Taking!.Changes.Count);

        TitlesTaking? here = null;
        var whole = Allocated(() => here = TitlesTaking.Of(packages.Status.Titles!, TitlePictures.Places(packages.Status.Titles!, media), show));
        var copy = Allocated(() => Assert.Equal(400, show.Copy().Lowers.Entries.Count));
        Assert.Equal(here!.Changes, packages.Status.Taking.Changes);
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"most in one turn {most}, a copy {copy}, all of it {whole} bytes"));
        Assert.True(whole > copy * 3 / 2, $"a copy takes {copy} bytes and all of it {whole}: this tells nothing");
        Assert.InRange(most, 1, (copy + whole) / 2);
    }

    /// <summary>The service with no desk round it: the show goes live between the press and the edit, and the desk closes there.</summary>
    [AvaloniaFact]
    public void TheEditWaitsForTheShowAndIsNeverBegunByADeskThatCloses()
    {
        var package = Package();
        UiThread.Capture();
        var live = false;
        Directory.CreateDirectory(Path.Combine(_dir, "desk"));
        var journal = new ShowLog(Path.Combine(_dir, "desk"));
        var exports = new LowerThirdExportService(journal, true, () => live);
        var packages = new TitlePackageService(exports, journal);
        var media = Path.Combine(_dir, "media");
        var pictures = () => Directory.Exists(media) ? Directory.GetFiles(media).Length : 0;
        void Live(bool now)
        {
            live = now;
            exports.Follow();
        }
        Assert.Null(packages.Check(package, whole: true, []));
        Until(() => !packages.Status.Running && !exports.Busy, "the check");
        var said = TitlesTaking.Of(packages.Status.Titles!, TitlePictures.Places(packages.Status.Titles!, media), new TitlesShow(new LowerThirdsConfig(), new BrandKit(), [], []));

        var pressed = 0;
        Assert.Null(packages.Take(media, () =>
        {
            pressed++;
            return said;
        }, []));
        // this thread is the desk's, and it does nothing until the pictures are there: the edit is asked for by then, or soon
        var clock = Stopwatch.StartNew();
        while (pictures() == 0 && clock.Elapsed < TimeSpan.FromSeconds(30)) Thread.Sleep(5);
        Assert.Equal(1, pictures());
        Live(true);
        clock.Restart();
        Until(() => clock.ElapsedMilliseconds > 300, "a while");
        Assert.Equal((0, true), (pressed, packages.Status.Waiting));
        Assert.Equal("a package's titles are being taken in: wait for it, or stop it", packages.Take(media, () => said, []));
        Live(false);
        Until(() => !packages.Status.Running && !exports.Busy, "the end of it");
        Assert.Equal((1, 1), (pressed, pictures()));
        Assert.Same(said, packages.Status.Taken);
        Live(true);
        Assert.Equal(LivePolicy.Refusal(TitlePackageService.LiveWords, true, true), packages.Take(media, () => said, []));
        Live(false);

        // the show goes live as the titles go in: they are in, the page says so, and what another press would do is left for another check
        packages.Into = (() => new TitlesShow(new LowerThirdsConfig(), new BrandKit(), [], []), media);
        Assert.Null(packages.Take(media, () =>
        {
            Live(true);
            return said;
        }, []));
        Until(() => !packages.Status.Running && !exports.Busy, "the end of it in a live show");
        Assert.Same(said, packages.Status.Taken);
        Assert.Equal((null, "Done"), (packages.Status.Taking, journal.Tail(100)[^1].Outcome));
        Live(false);
        packages.Into = null;

        // an edit that is refused takes its pictures away with it
        Directory.Delete(media, recursive: true);
        Assert.Null(packages.Take(media, () => throw new InvalidOperationException("no"), []));
        Until(() => !packages.Status.Running && !exports.Busy, "the refusal");
        Assert.Null(packages.Status.Taken);
        Assert.Equal((0, "it ended on something it does not know: InvalidOperationException"), (pictures(), packages.Status.TakeTrouble));

        // and a desk that closes while the edit waits for it
        Assert.Null(packages.Take(media, () =>
        {
            pressed++;
            return said;
        }, []));
        clock.Restart();
        while (pictures() == 0 && clock.Elapsed < TimeSpan.FromSeconds(30)) Thread.Sleep(5);
        exports.Dispose();
        Assert.True(exports.Idle);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((1, 0), (pressed, pictures()));
        var last = journal.Tail(100)[^1];
        Assert.Equal(("PackageTake", "Cancelled"), (last.Kind, last.Outcome));
    }
}
