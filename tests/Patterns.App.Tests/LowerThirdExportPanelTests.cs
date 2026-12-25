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
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>
/// The Lower thirds page's export: one panel behind the button and both right-click entries, the plan of what it asks for
/// now, START only when nothing stands against it, and the set it made.
/// </summary>
public sealed class LowerThirdExportPanelTests : IDisposable
{
    private readonly TempFolder _dir = TempRun.Folder("lt-panel-");

    public void Dispose() => _dir.Dispose();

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

    /// <summary>Two designs, the first timed and the second staying until hidden, and two people; the edits go straight on, so a publish has them.</summary>
    private TestApp.Booted Boot()
    {
        var b = TestApp.Boot();
        b.Vm.IsSandboxActive = false;
        var lowerThirds = b.Vm.State.LowerThirds;
        lowerThirds.Designs.Clear();
        lowerThirds.Entries.Clear();
        var clean = LowerThirdPresets.Create("Clean");
        clean.Timed = true;
        clean.HoldMs = 100;
        lowerThirds.Designs.Add(clean);
        var stays = LowerThirdPresets.Create("Clean");
        stays.Name = "Stays";
        stays.Timed = false;
        lowerThirds.Designs.Add(stays);
        lowerThirds.Entries.Add(new LowerThirdEntry { Name = "Alex Morgan", Role = "Head of Product" });
        lowerThirds.Entries.Add(new LowerThirdEntry { Name = "Sam Patel", Role = "Guest" });
        b.Vm.SelectedLowerThird = clean;
        b.Vm.ExportFiles.FolderText = Path.Combine(_dir, "out");
        b.Vm.ExportFiles.SizesText = "320x180";
        return b;
    }

    private static void Settled(LowerThirdExportPanel panel) => Until(() => panel.Counts != "Working it out…", "the plan");

    private static void Choose(DeskMenuVm menu, string id)
    {
        var entry = menu.Find(id)!;
        Assert.True(entry.IsEnabled, entry.Because);
        entry.ChooseCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void TheButtonAndBothMenusOpenOnePanelWithTheirChoiceInItAndStartNothing()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            var (designs, people) = (vm.State.LowerThirds.Designs, vm.State.LowerThirds.Entries);
            Assert.True(panel.IsOffered);
            Assert.False(panel.IsOpen);

            panel.ToggleCommand.Execute(null);
            Assert.True(panel.IsOpen);
            Assert.Equal(("", "'Clean' AS FILES"), (panel.PickedWho!.Id, panel.Title));
            Assert.Equal(new[] { "Everybody (2)", "p0001, Alex Morgan", "p0002, Sam Patel" }, panel.Who.Select(w => w.Label));
            Settled(panel);
            Assert.Equal("2 people, 320x180, " + Frames(designs[0]) + " frames at 50 a second: " + 2 * Frames(designs[0]) + " files", panel.Counts);
            panel.ToggleCommand.Execute(null);
            Assert.False(panel.IsOpen);

            // a design's entry: that design, and everybody
            vm.SelectPage(Shell.IndexOf("Pattern"));
            Choose(vm.MenuFor("lowerthird", designs[1])!, "lt.export");
            Assert.Equal("Lower thirds", Shell.Pages[vm.SelectedPageIndex].Header);
            Assert.True(panel.IsOpen);
            Assert.Same(designs[1], vm.SelectedLowerThird);
            Assert.Equal("", panel.PickedWho!.Id);
            Assert.True(panel.AsksHold);

            // a person's: that person alone, and the design the page has
            vm.SelectPage(Shell.IndexOf("Pattern"));
            Choose(vm.MenuFor("person", people[1])!, "person.export");
            Assert.Same(designs[1], vm.SelectedLowerThird);
            Assert.Same(people[1], vm.SelectedEntry);
            Assert.Equal(people[1].Id, panel.PickedWho!.Id);
            Settled(panel);
            Assert.StartsWith("1 person, 320x180, ", panel.Counts, StringComparison.Ordinal);

            // none of the three started one
            Assert.Equal(ExportPhase.None, b.Services.Exports.Status.Phase);
            Assert.False(Directory.Exists(Path.Combine(_dir, "out")));

            // a route the show no longer has is answered in words, and opens nothing
            panel.Close();
            var menu = vm.MenuFor("lowerthird", designs[1])!;
            designs.RemoveAt(1);
            Choose(menu, "lt.export");
            Assert.Equal("That lower third or person is no longer in the show.", vm.StatusMessage);
            Assert.False(panel.IsOpen);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>At 50 a second, with the part of a frame at the end a frame of its own.</summary>
    private static long Frames(LowerThirdDesign design) => (design.InMs + design.EffectiveHoldMs + design.OutMs + 19) / 20;

    [AvaloniaFact]
    public void WhatStandsAgainstItIsOnThePanelAndStartIsOffWhileItDoes()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            panel.Open(vm.State.LowerThirds.Designs[0], null);
            Assert.False(panel.CanStart);                                          // no plan yet
            Assert.Equal("Working it out…", panel.Counts);
            Settled(panel);
            Assert.True(panel.CanStart, string.Join(" · ", panel.Findings));
            Assert.True(panel.StartCommand.CanExecute(null));

            // words that are no size: said at once, and the plan of before is gone
            panel.SizesText = "wide";
            Assert.False(panel.StartCommand.CanExecute(null));
            Assert.StartsWith("a size is a width and a height", panel.Counts, StringComparison.Ordinal);
            Assert.Empty(panel.Findings);

            // a size the plan refuses
            panel.SizesText = "320x180, 20000x20000";
            Assert.False(panel.CanStart);
            Settled(panel);
            Assert.False(panel.StartCommand.CanExecute(null));
            Assert.Contains(panel.Findings, f => f.StartsWith("✕ ", StringComparison.Ordinal) && f.Contains("20000", StringComparison.Ordinal));
            panel.StartCommand.Execute(null);
            Assert.Equal(ExportPhase.None, b.Services.Exports.Status.Phase);

            // mended in the show, not on the panel: a publish asks again
            panel.SizesText = "320x180";
            Settled(panel);
            Assert.True(panel.CanStart);
            var photo = new LowerThirdEntry { Name = "Kim Lee", Role = "Guest", Photo = Path.Combine(_dir, "gone.png") };
            vm.State.LowerThirds.Entries.Add(photo);
            b.Services.Bus.Publish(vm.State);
            Until(() => panel.Who.Count == 4 && panel.Counts.StartsWith("3 people", StringComparison.Ordinal), "the third person");

            // the person chosen leaves the library: nobody else is exported in their place
            panel.PickedWho = panel.Who[3];
            Settled(panel);
            vm.State.LowerThirds.Entries.Remove(photo);
            b.Services.Bus.Publish(vm.State);
            Until(() => panel.Who.Count == 3, "the library");
            Assert.Null(panel.PickedWho);
            Assert.False(panel.CanStart);
            Assert.StartsWith("the person chosen is no longer in the library", panel.Counts, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AHoldIsAskedForOnlyWhereAFileNeedsOne()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            var designs = vm.State.LowerThirds.Designs;
            panel.Open(designs[0], null);
            Assert.False(panel.AsksHold);
            vm.SelectedLowerThird = designs[1];
            Assert.True(panel.AsksHold);
            Assert.Equal("5", panel.HoldText);
            Settled(panel);
            var frames = (designs[1].InMs + 5000 + designs[1].OutMs + 19) / 20;
            Assert.Contains($"{frames} frames at 50 a second", panel.Counts, StringComparison.Ordinal);
            panel.HoldText = "stay";
            Assert.Equal("a file has an end: give the hold in seconds, up to 600", panel.Counts);
            Assert.False(panel.CanStart);

            // a still has no end to ask for
            panel.Shape = 1;
            Assert.False(panel.AsksHold);
            Settled(panel);
            Assert.True(panel.CanStart, string.Join(" · ", panel.Findings));
            Assert.Contains("a still at ", panel.Counts, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void StartMakesTheSetThePanelSaidAndSaysWhoIsInWhichFolder()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            panel.Open(vm.State.LowerThirds.Designs[0], null);
            Settled(panel);
            var frames = Frames(vm.State.LowerThirds.Designs[0]);
            panel.StartCommand.Execute(null);
            Assert.True(panel.IsRunning);
            Assert.False(panel.IsAsking);
            Assert.False(panel.StartCommand.CanExecute(null));
            Until(() => !panel.IsRunning, "the end");

            Assert.True(panel.IsAsking);
            Assert.StartsWith("✓ ", panel.ResultWords, StringComparison.Ordinal);
            Assert.Equal(new[] { "p0001, Alex Morgan", "p0002, Sam Patel" }, panel.People.Select(p => p.Label));
            Assert.All(panel.People, p => Assert.Equal(frames, Directory.GetFiles(p.Folder, "*.png", SearchOption.AllDirectories).Length));
            Assert.DoesNotContain("Alex", vm.StatusMessage, StringComparison.Ordinal);
            Assert.DoesNotContain(_dir, vm.StatusMessage, StringComparison.Ordinal);
            Assert.Equal($"Lower thirds as files, Done: 2 people, 1 size, {2 * frames} files into 'Clean'", vm.StatusMessage);

            // and it can be asked again: the set there now is one it may replace
            Settled(panel);
            Assert.True(panel.CanStart, string.Join(" · ", panel.Findings));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WhatWillBeMadeAgainStandsOnThePanelBeforeStart()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            var people = vm.State.LowerThirds.Entries;
            void Export()
            {
                Assert.True(panel.CanStart, string.Join(" · ", panel.Findings));
                panel.StartCommand.Execute(null);
                Until(() => !panel.IsRunning, "the end");
                Assert.StartsWith("✓ ", panel.ResultWords, StringComparison.Ordinal);
                Settled(panel);
            }

            panel.Open(vm.State.LowerThirds.Designs[0], null);
            Settled(panel);
            var frames = Frames(vm.State.LowerThirds.Designs[0]);
            Assert.Equal("", panel.ChangesTitle);                                 // no set is there: nothing is made again
            Assert.Empty(panel.Changes);
            Export();

            // the same set asked for once more
            Assert.Equal("Nothing changed: START reads the set and writes nothing", panel.ChangesTitle);
            Assert.Equal(new[] { "nothing changed: 2 outputs kept" }, panel.Changes);
            Export();
            Assert.Equal($"Lower thirds as files, Unchanged: nothing changed in 'Clean': 2 outputs kept, {2 * frames} files, nothing written", vm.StatusMessage);

            people[1].Role = "Chair";
            b.Services.Bus.Publish(vm.State);
            Until(() => panel.ChangesTitle == "Will be made again", "the role");
            Assert.Equal(new[] { $"1 output to make ({frames} files), 1 kept", "p0002 (Sam Patel): their words changed" }, panel.Changes);
            Export();
            Assert.Equal($"Lower thirds as files, Done: 1 output made again, 1 kept, {2 * frames} files into 'Clean'", vm.StatusMessage);

            // more to say than there are rows for
            for (var n = 0; n < LowerThirdExportPanel.MostFindings + 2; n++) people.Add(new LowerThirdEntry { Name = $"Guest {n}", Role = "Guest" });
            b.Services.Bus.Publish(vm.State);
            Until(() => panel.Changes.Count > 1, "the guests");
            Assert.Equal(LowerThirdExportPanel.MostFindings + 2, panel.Changes.Count);
            Assert.Equal("… and 2 more", panel.Changes[^1]);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The desk's thread makes the rows in one turn, with every press and every line of the wire behind it: a long list costs it what a short one does.</summary>
    [AvaloniaFact]
    public void AThousandPeopleCostTheDeskTheRowsInViewAndNoMore()
    {
        const int people = 1000;
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            for (var i = vm.State.LowerThirds.Entries.Count; i < people; i++) vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = $"Guest {i + 1}", Role = "Guest" });
            var host = new Window { DataContext = vm, Width = 420, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            Settle();
            panel.SizesText = "64x36";
            panel.Shape = 1;
            panel.Open(vm.State.LowerThirds.Designs[0], null);
            Settled(panel);
            Assert.True(panel.CanStart, string.Join(" · ", panel.Findings));
            panel.StartCommand.Execute(null);
            Until(() => !panel.IsRunning, "the end");
            Settle();
            Assert.Equal(people, panel.People.Count);

            var list = host.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "ExportPeople");
            string[] Drawn() => list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.DataContext is ExportedPerson p && t.Text == p.Label).Select(t => t.Text!).ToArray();
            Assert.Contains("p0001, Alex Morgan", Drawn());
            Assert.InRange(Drawn().Length, 1, 40);

            // the rest are a scroll away
            var scroll = list.GetVisualAncestors().OfType<ScrollViewer>().First();
            scroll.BringIntoView();
            Settle();
            // a list that makes only what is in view learns its own height as it goes
            for (var i = 0; i < 4; i++)
            {
                scroll.Offset = new Vector(0, scroll.Extent.Height);
                Settle();
            }
            Assert.Contains($"p1000, Guest {people}", Drawn());
            Assert.InRange(Drawn().Length, 1, 40);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WhileTheShowIsLiveThePanelSaysSoAndIsAskedAgainAfterDisarm()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            panel.Open(vm.State.LowerThirds.Designs[0], null);
            Settled(panel);
            Assert.True(panel.CanStart);
            var sentence = LivePolicy.Refusal(LowerThirdExportService.LiveWords, armed: true, outputsLive: true);
            Assert.True(b.Services.Actions.Execute(ShowActionKind.OutputsOn, ActionOrigin.Desk).Ok);
            b.Services.CueStack.SetArmed(true, ActionOrigin.Desk);
            Until(() => b.Services.Exports.Live, "the show to be live");
            Assert.Equal(sentence, panel.Counts);
            Assert.False(panel.StartCommand.CanExecute(null));
            b.Services.CueStack.SetArmed(false, ActionOrigin.Desk);
            Until(() => panel.CanStart, "the plan after DISARM");
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ThePanelStandsInANarrowColumnAndComesIntoViewWhenItIsOpened()
    {
        var b = Boot();
        try
        {
            var (vm, panel) = (b.Vm, b.Vm.ExportFiles);
            for (var i = 0; i < 30; i++) vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = $"Guest number {i} with a long name to hold", Role = "Guest" });
            var host = new Window { DataContext = vm, Width = 360, Height = 900, Content = new LowerThirdsSection() };
            host.Show();
            Settle();
            T Named<T>(string name) where T : Control => host.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            var card = Named<Border>("ExportPanel");
            var scroll = Named<ScrollViewer>("PageScroll");
            Assert.True(Named<Button>("ExportFilesButton").IsEffectivelyVisible);
            Assert.False(card.IsEffectivelyVisible);

            scroll.Offset = new Vector(0, scroll.Extent.Height);
            Settle();
            Choose(vm.MenuFor("lowerthird", vm.State.LowerThirds.Designs[1])!, "lt.export");
            Settle();
            Assert.True(card.IsEffectivelyVisible);
            var top = card.TranslatePoint(new Point(0, 0), scroll)!.Value.Y;
            Assert.True(top < scroll.Viewport.Height && top + card.Bounds.Height > 0, $"the panel stands at {top:0} in a view of {scroll.Viewport.Height:0}");

            Settled(panel);
            Settle();
            Assert.True(Named<TextBox>("ExportHold").IsEffectivelyVisible);
            foreach (var control in card.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is TextBox or ComboBox or Button or TextBlock && c.IsEffectivelyVisible))
            {
                if (control.GetVisualAncestors().OfType<ScrollViewer>().First() != scroll) continue;    // inside a box, its own scroll holds it
                var at = control.TranslatePoint(new Point(0, 0), card)!.Value.X;
                Assert.True(at >= 0 && at + control.Bounds.Width <= card.Bounds.Width + 0.5, $"{control.GetType().Name} {control.Name} runs from {at:0} to {at + control.Bounds.Width:0} in a panel of {card.Bounds.Width:0}");
            }

            panel.Close();
            Settle();
            Assert.False(card.IsEffectivelyVisible);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }
}
