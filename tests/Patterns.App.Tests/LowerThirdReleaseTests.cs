using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Controls;
using Patterns.App.Views.Sections;
using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using SkiaSharp;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>Another release of a title's package in its place, pressed on a desk: whatever names the title brings the other one, nothing on a screen moves, and the same press puts it back.</summary>
public class LowerThirdReleaseTests
{
    /// <summary>'Clean' (release 1, the default) first, 'Neon' that was drawn here, 'Clean 2' (release 2) last; each is there and gone at once.</summary>
    private static (TestApp.Booted Desk, LowerThirdDesign One, LowerThirdDesign Two) Boot()
    {
        var b = TestApp.Boot();
        b.Vm.IsSandboxActive = false;
        b.Vm.State.Transition.Enabled = false;
        LowerThirdDesign Title(string preset, int release)
        {
            var d = b.Vm.NewLowerThird(preset);
            (d.InMs, d.OutMs, d.Timed) = (0, 0, false);
            if (release > 0) d.Origin = new TitleOrigin { Package = "Clean", Release = release, Hash = "sha256:" + release };
            return d;
        }
        var one = Title("Clean", 1);
        Title("Neon", 0);
        var two = Title("Clean", 2);
        LowerThirdsConfig.Fill(one, new LowerThirdEntry { Name = "Kim Lee" });
        LowerThirdsConfig.Fill(two, new LowerThirdEntry { Name = "Alex Stone" });       // tried in it before the press
        b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Kim Lee" });
        Dispatcher.UIThread.RunJobs();
        return (b, one, two);
    }

    /// <summary>The entry chosen in the title's right-click menu, and what the desk says to it.</summary>
    private static string Press(TestApp.Booted b, LowerThirdDesign on, LowerThirdDesign other)
    {
        var menu = b.Vm.MenuFor("lowerthird", on)!;
        menu.Find($"{DeskMenus.ReleaseEdit}:{other.Id}")!.ChooseCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return menu.LastWords;
    }

    private static void Do(TestApp.Booted b, string line)
    {
        Assert.StartsWith("OK", TestApp.Pump(new CommandRouter(b.Services).ExecuteAsync(ControlProtocol.Parse(line))), StringComparison.Ordinal);
        Dispatcher.UIThread.RunJobs();
    }

    private static RunCueConfig Cue(string design)
    {
        var cue = new RunCueConfig { Name = "Title" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = design });
        return cue;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EverythingThatNamesTheTitleBringsTheOtherReleaseAndTheSamePressIsItsWayBack(bool editSafe)
    {
        var (b, one, two) = Boot();
        try
        {
            var (vm, services) = (b.Vm, b.Services);
            Do(b, "LT Clean");
            vm.Show.NewLookName = "Titled";
            vm.Show.SaveLookCommand.Execute(null);
            Do(b, "LT OFF");
            vm.IsSandboxActive = editSafe;
            Dispatcher.UIThread.RunJobs();
            var cues = new[] { Cue(one.Id), Cue("clean"), Cue("1") };
            foreach (var cue in cues) CueStacks.Caller(vm.State).Cues.Add(cue);

            void Brings(int release)
            {
                var ways = cues.Select(c => (Action)(() => Assert.Equal("", services.Actions.FireCue(c, ActionOrigin.Desk) is { Ok: false } refused ? refused.Message : "")))
                    .Append(() => Do(b, "LOOK Titled")).Append(() => Do(b, "LT Clean")).Append(() => Do(b, "LT 1")).Append(() => Do(b, "PERSON Kim Lee")).ToList();
                for (var i = 0; i < ways.Count; i++)
                {
                    ways[i]();
                    var air = services.Bus.Current.State.LowerThirds;
                    Assert.True(air.IsShowing && (air.Active!.Origin?.Release, air.Active.PersonName) == (release, "Kim Lee"), $"way {i}: {air.IsShowing}, {air.Active?.Origin}, {air.Active?.PersonName}");
                    Do(b, "LT OFF");
                }
                vm.RefreshTallies();
            }
            Brings(1);
            vm.State.LowerThirds.ShownAtUtc = null;                              // what a press lets go of: a run that is over
            var before = JsonUtil.Serialize(vm.State);
            Assert.Equal("'Clean' is release 2 of 'Clean' now, and 'Clean 2' is release 1 of 'Clean': the same press puts it back."
                + (editSafe ? " EDIT SAFE is open: it counts from the next time a cue brings the title in." : ""), Press(b, one, two));
            Assert.NotEqual(before, JsonUtil.Serialize(vm.State));
            Assert.Equal(new[] { "Clean", "Neon", "Clean 2" }, vm.State.LowerThirds.Designs.Select(d => d.Name));

            Press(b, two, one);
            Assert.Equal(before, JsonUtil.Serialize(vm.State));
            Press(b, one, two);
            Brings(2);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The title of the pair that was up last left with its hold; the other one would stay until it is hidden, and so would the first as it was edited since.</summary>
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ThePublishedAirIsThePictureItWas(bool editSafe, bool edited)
    {
        var (b, one, two) = Boot();
        try
        {
            var (vm, services) = (b.Vm, b.Services);
            vm.State.Transition.Enabled = true;
            vm.State.Pattern.Kind = PatternKind.Grid;
            vm.IsSandboxActive = editSafe;
            Dispatcher.UIThread.RunJobs();
            var engine = new PatternEngine();
            using var sink = new SinkState();
            byte[] Frame()
            {
                using var surface = SKSurface.Create(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul));
                var ctx = new RenderContext
                {
                    ViewportSize = new SKSizeI(320, 180),
                    ReferenceSize = new SKSizeI(320, 180),
                    Time = ShowClock.SecondsAt(ShowClock.UtcNow),
                    Now = DateTime.UnixEpoch,
                    UtcNow = ShowClock.UtcNow,
                    Frame = 1,
                    Sink = SinkKind.Output,
                    SinkLabel = "test",
                };
                engine.Render(surface.Canvas, services.Bus.Current, in ctx, sink);
                using var image = surface.Snapshot();
                using var pixels = SKBitmap.FromImage(image);
                return pixels.Bytes;
            }
            var bare = Frame();
            Do(b, "LT Clean");
            Assert.NotEqual(bare, Frame());
            Do(b, "LT OFF");
            (one.Timed, one.HoldMs) = (true, 600);
            Do(b, "LT Clean");
            var until = DateTime.UtcNow.AddSeconds(20);
            while (LowerThirdClock.IsLive(services.AirState.LowerThirds, ShowClock.UtcNow) && DateTime.UtcNow < until) Thread.Sleep(50);
            Assert.True(services.Bus.Current.State.LowerThirds.IsShowing);          // nothing told it to leave
            Assert.Equal(bare, Frame());
            if (edited) (one.Timed, one.OutMs) = (false, 60_000);

            Press(b, one, two);
            Assert.Equal(2, vm.State.LowerThirds.Designs[0].Origin!.Release);
            Assert.Equal(bare, Frame());
            Assert.Null(sink.TransitionFrom);
            Press(b, two, one);
            Assert.Equal(bare, Frame());
            vm.IsSandboxActive = !editSafe;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(bare, Frame());
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WhateverIsOnAScreenOfTheTwoRefusesItUntilItIsOff()
    {
        var (b, one, two) = Boot();
        try
        {
            var vm = b.Vm;
            void Refused(string words, Action off)
            {
                var file = JsonUtil.Serialize(vm.State);
                foreach (var (on, other) in new[] { (one, two), (two, one) })
                {
                    Assert.Equal(words, vm.PutInPlaceOf(on, other.Id));
                    var entry = vm.MenuFor("lowerthird", on)!.Find(DeskMenus.ReleaseEdit)!;
                    Assert.Contains("take it off first", entry.IsEnabled ? entry.Children.Single().Because : entry.Because, StringComparison.Ordinal);
                }
                Assert.Equal(file, JsonUtil.Serialize(vm.State));
                off();
                Dispatcher.UIThread.RunJobs();
            }
            var stale = vm.MenuFor("lowerthird", one)!;
            Do(b, "LT Clean 2");
            stale.Find($"{DeskMenus.ReleaseEdit}:{two.Id}")!.ChooseCommand.Execute(null);        // a menu from before it went on
            Assert.Equal(("'Clean 2' is on air: take it off first.", 1), (stale.LastWords, vm.State.LowerThirds.Designs[0].Origin!.Release));
            Refused("'Clean 2' is on air: take it off first.", () => two.OutMs = 60_000);
            Do(b, "LT OFF");
            Refused("'Clean 2' is on air: take it off first.", () => two.OutMs = 0);            // leaving
            one.InMs = 60_000;
            Do(b, "LT Clean");
            Refused("'Clean' is on air: take it off first.", () => one.InMs = 0);               // arriving
            Do(b, "LT OFF");

            vm.IsSandboxActive = true;
            Dispatcher.UIThread.RunJobs();
            Do(b, "LT Clean");
            Refused("'Clean' is on air: take it off first.", () => Do(b, "LT OFF"));
            Do(b, "LT PVW Clean 2");
            Refused("'Clean 2' is in the preview: take it off first.", () => vm.ClearLowerThirdPreview());
            Assert.StartsWith("'Clean' is release 2", vm.PutInPlaceOf(one, two.Id), StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>An entry of a menu from before a press names the title that is in its own place by now.</summary>
    [AvaloniaFact]
    public void ATitleIsNotPutInItsOwnPlace()
    {
        var (b, one, two) = Boot();
        try
        {
            var stale = b.Vm.MenuFor("lowerthird", one)!.Find($"{DeskMenus.ReleaseEdit}:{two.Id}")!;
            stale.ChooseCommand.Execute(null);
            b.Vm.NewLowerThird("Neon");
            var file = JsonUtil.Serialize(b.Vm.State);
            Assert.Equal("The title or its other release is not in the show any more.", b.Vm.PutInPlaceOf(one, one.Id));
            Assert.Equal(file, JsonUtil.Serialize(b.Vm.State));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A crash under a clip comes back to the title that was up before it, by its id, and not to one that had left by itself: the other release under that id would come up unasked.</summary>
    [AvaloniaFact]
    public void WhileAClipIsOnTheTwoStayWhereTheyAre()
    {
        var (b, one, two) = Boot();
        try
        {
            var (vm, services) = (b.Vm, b.Services);
            AudioFakes.Install(b);
            var clip = new StingerItemConfig { Path = AudioFakes.TempFile(b, "sting.mp4"), Name = "Sting" };
            vm.State.Stingers.Items.Add(clip);
            Do(b, "LT Clean FOR 1");
            var until = DateTime.UtcNow.AddSeconds(20);
            while (LowerThirdClock.IsLive(services.AirState.LowerThirds, ShowClock.UtcNow) && DateTime.UtcNow < until) Thread.Sleep(50);

            Assert.True(services.Actions.Execute(ShowActionKind.StingerFire, ActionOrigin.Desk, clip.Id).Ok);
            Assert.Equal("A clip is on, and what it covers comes back when it ends: press again then.", Press(b, one, two));
            Assert.Same(one, vm.State.LowerThirds.Designs[0]);
            Assert.True(services.Actions.Execute(ShowActionKind.StingerStop, ActionOrigin.Desk).Ok);
            Assert.False(services.Stingers.OwnsScreens);
            Assert.False(LowerThirdClock.IsLive(services.AirState.LowerThirds, ShowClock.UtcNow));
            Assert.StartsWith("'Clean' is release 2", Press(b, one, two), StringComparison.Ordinal);
            Assert.False(LowerThirdClock.IsLive(services.AirState.LowerThirds, ShowClock.UtcNow));
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ThePageHasTheMenusEntryAndStaysOnTheTitleThatWasPressed()
    {
        var (b, one, two) = Boot();
        Window? window = null;
        try
        {
            var vm = b.Vm;
            var (idOne, idTwo) = (one.Id, two.Id);
            vm.SelectedLowerThird = vm.State.LowerThirds.Designs[1];
            window = new Window { DataContext = vm, Width = 900, Height = 2000, Content = new LowerThirdsSection() };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var button = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "OtherRelease");
            var list = window.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, vm.State.LowerThirds.Designs));
            Assert.False(button.IsVisible);                                      // it was drawn here

            vm.SelectedLowerThird = one;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((true, "RELEASE 1: ANOTHER IN ITS PLACE ▸"), (button.IsVisible, button.Content));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var flyout = Menus.FlyoutOf(button)!;
            var menu = Assert.IsType<DeskMenuVm>(Assert.IsType<DeskMenuControl>(flyout.Content).DataContext);
            Assert.True(flyout.IsOpen);
            var same = vm.MenuFor("lowerthird", one)!.Find(DeskMenus.ReleaseEdit)!.Entry;
            Assert.Equal((same.Text, same.Detail), (menu.Open!.Text, menu.Open.Detail));
            Assert.Equal(same.Children, menu.OpenChildren.Select(c => c.Entry));

            Assert.Single(menu.OpenChildren).ChooseCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(flyout.IsOpen);
            Assert.Same(two, vm.SelectedLowerThird);
            Assert.Same(two, list.SelectedItem);
            Assert.Equal((idOne, "Clean"), (two.Id, two.Name));
            Assert.Contains(vm.SelectedElement, two.Elements);
            Assert.Equal("RELEASE 2: ANOTHER IN ITS PLACE ▸", button.Content);

            // from the other title's row, with this one selected
            Press(b, one, two);
            Assert.Same(one, vm.SelectedLowerThird);
            Assert.Same(one, list.SelectedItem);
            Assert.Equal((idOne, idTwo), (one.Id, two.Id));
        }
        finally
        {
            window?.Close();
            b.Dispose();
        }
    }
}
