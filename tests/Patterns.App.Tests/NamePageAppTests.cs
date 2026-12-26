using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.App.Views.Controls;
using Patterns.App.Views.Panels;
using Patterns.App.Views.Sections;
using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>Where a name is mended, the desk says which: the Lower thirds page's band and the person's row, the element's own line at the keystroke, every menu that lists a person, and STATE.</summary>
public class NamePageAppTests
{
    private static readonly TextVerdict Good = new("", false, true, -10);

    private static TextVerdict Fake(TextAsk a) => a.Text.StartsWith("Zz", StringComparison.OrdinalIgnoreCase) ? Good with { OverPx = 84 } : Good with { FamilyFound = a.Family != "Gotham" };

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

    private static LowerThirdDesign People(TestApp.Booted b, params string[] names)
    {
        b.Vm.IsSandboxActive = false;
        var clean = b.Vm.NewLowerThird("Clean");
        foreach (var name in names) b.Vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name });
        return clean;
    }

    private static Window Page(MainViewModel vm)
    {
        var host = new Window { DataContext = vm, Width = 360, Height = 900, Content = new LowerThirdsSection() };
        host.Show();
        Settle();
        return host;
    }

    /// <summary>A probe whose reads wait at the gate; the desk's own thread never does.</summary>
    private static Func<TextAsk, TextVerdict> Gated(ManualResetEventSlim gate)
    {
        var desk = Environment.CurrentManagedThreadId;
        return a =>
        {
            if (Environment.CurrentManagedThreadId != desk) gate.Wait(TimeSpan.FromSeconds(60));
            return Fake(a);
        };
    }

    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static T Named<T>(Window host, string name) where T : Control => host.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<Button> Lines(Window host) => host.GetVisualDescendants().OfType<Button>().Where(x => x.Classes.Contains("nameLine")).ToList();

    /// <summary>What a press runs: the button's own command with its own line, as the page bound them.</summary>
    private static void Press(Button button) => button.Command!.Execute(button.CommandParameter);

    [AvaloniaFact]
    public void ThePageSaysWhichNamesNeedALookAndALineGoesToThePerson()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, Enumerable.Range(1, 11).Select(i => $"Zz {i}").Append("Anna").ToArray());
            var entries = vm.State.LowerThirds.Entries;
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 11, "the eleven names");
            var host = Page(vm);
            Assert.True(Named<Border>(host, "NamesBand").IsEffectivelyVisible);
            Assert.Equal("△", Named<TextBlock>(host, "NamesMark").Text);
            Assert.Same(LightBrushes.For(CheckLight.Amber), Named<TextBlock>(host, "NamesMark").Foreground);
            Assert.Equal("11 of 12 names need a look before doors", Named<TextBlock>(host, "NamesWords").Text);
            Assert.Equal(8, Lines(host).Count);
            Assert.Equal("and 3 more", Named<TextBlock>(host, "NamesMore").Text);
            Assert.True(Named<TextBlock>(host, "NamesMore").IsEffectivelyVisible);

            // The person's own row carries the shape and the words; Anna's has no second line.
            var words = $"Name 'Zz 1' runs 84 px out of its box in '{clean.Name}' at its smallest size";
            Assert.Equal(words, entries[0].NameTrouble);
            Assert.Equal("", entries[11].NameTrouble);
            var row = host.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("nameTrouble") && ReferenceEquals(t.DataContext, entries[0]));
            Assert.Equal("△ " + words, row.Text);
            Assert.True(row.IsEffectivelyVisible);

            Press(Lines(host)[3]);
            Assert.Same(entries[3], vm.SelectedEntry);
            Assert.StartsWith("Name 'Zz 4' runs 84 px", vm.StatusMessage, StringComparison.Ordinal);
            // The line's right-click menu is the row's.
            Assert.Equal(new[] { "person", entries[3].Id }, new[] { vm.MenuFor("person", vm.NameLines[3])!.Menu.Kind, vm.MenuFor("person", vm.NameLines[3])!.Menu.Subject });
            Assert.Equal(vm.MenuFor("person", entries[3])!.Menu.Subtitle, vm.MenuFor("person", vm.NameLines[3])!.Menu.Subtitle);

            // Someone taken out of the library since the read: nobody else is selected in their place.
            var gone = vm.NameLines[1];
            entries.RemoveAt(1);
            vm.NameLineCommand.Execute(gone);
            Assert.Equal("Zz 4", vm.SelectedEntry?.Name);
            Assert.Equal("'Zz 2' is no longer in the library.", vm.StatusMessage);
            Assert.Null(vm.MenuFor("person", gone));

            // Mended: the green says how many and where.
            foreach (var e in entries) e.Name = e.Name.Replace("Zz", "Jo", StringComparison.Ordinal);
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 0, "the mended names");
            Settle();
            Assert.Equal(("✓", "11 names draw and fit on this machine"), (Named<TextBlock>(host, "NamesMark").Text, Named<TextBlock>(host, "NamesWords").Text));
            Assert.Empty(Lines(host));
            Assert.False(Named<TextBlock>(host, "NamesMore").IsEffectivelyVisible);
            Assert.All(entries, e => Assert.Equal("", e.NameTrouble));
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ALineThatIsNobodysGoesToTheDesignAndItsElementOrSaysWhyNot()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            var role = clean.Elements.Single(e => e.TextKind == LowerThirdTextKind.Role);
            role.FontFamily = "Gotham";
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && vm.NameLines.Count == 1, "the font");
            Assert.Equal("1 font is not on this machine", vm.NamesWords);
            var other = vm.NewLowerThird("Tag");
            Assert.Same(other, vm.SelectedLowerThird);
            vm.NameLineCommand.Execute(vm.NameLines[0]);
            Assert.Same(clean, vm.SelectedLowerThird);
            Assert.Same(role, vm.SelectedElement);
            Assert.StartsWith("Font 'Gotham' is not on this machine", vm.StatusMessage, StringComparison.Ordinal);
            Assert.Null(vm.MenuFor("person", vm.NameLines[0]));

            // On air with the edit apart: the line is of the audience's copy, and the edited design is what there is to mend.
            role.FontFamily = "";
            clean.PersonName = "Zz on air";
            Assert.True(s.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, clean.Id), ActionOrigin.Desk).Ok);
            vm.IsSandboxActive = true;
            clean.PersonName = "Anna";
            Until(() => s.Names.Settled && vm.NameLines is [{ OnAir: true }], "the air's name");
            vm.SelectedLowerThird = other;
            var line = vm.NameLines[0];
            vm.NameLineCommand.Execute(line);
            Assert.Same(clean, vm.SelectedLowerThird);
            Assert.StartsWith("On air: Name 'Zz on air'", vm.StatusMessage, StringComparison.Ordinal);
            Assert.EndsWith("This is the edited design; UPDATE ON AIR carries it to the audience.", vm.StatusMessage, StringComparison.Ordinal);

            // Somebody's own word that only the audience's copy still draws badly goes there too: their row has nothing left to mend.
            vm.SelectedLowerThird = other;
            vm.NameLineCommand.Execute(line with { PersonId = "a person", Person = "Zz on air" });
            Assert.Same(clean, vm.SelectedLowerThird);
            Assert.EndsWith("UPDATE ON AIR carries it to the audience.", vm.StatusMessage, StringComparison.Ordinal);

            // Deleted from the edited show while it is on air: there is nothing to select, and the strip says so.
            vm.SelectedLowerThird = other;
            vm.State.LowerThirds.Designs.Remove(clean);
            vm.NameLineCommand.Execute(line);
            Assert.Same(other, vm.SelectedLowerThird);
            Assert.Equal($"'{clean.Name}' is on air and no longer in the edited show: there is nothing to select. HIDE takes it off.", vm.StatusMessage);
            vm.NameLineCommand.Execute(line with { OnAir = false });
            Assert.Equal($"'{clean.Name}' is no longer in the show.", vm.StatusMessage);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void WhileAReadRunsThePageAndStateClaimNothing()
    {
        var b = TestApp.Boot();
        using var gate = new ManualResetEventSlim(true);
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, "Anna");
            var router = new CommandRouter(s);
            string Standing() => Names(router).GetProperty("standing").GetString()!;
            s.Names.Ask = Gated(gate);                                                 // a read that has begun by the look has not come back either
            Until(() => s.Names.Settled && s.Names.Report?.Checked == 1, "the first name");
            Assert.Equal(("✓", "1 name draws and fits on this machine", "level"), (vm.NamesMark, vm.NamesWords, Standing()));

            // From the edit itself, before the read has begun: the green goes with the show it was of.
            gate.Reset();
            vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Zz one" });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(("○", "The names are being read"), (vm.NamesMark, vm.NamesWords));
            Assert.Equal(("reading", vm.NamesWords), (Standing(), Names(router).GetProperty("words").GetString()));
            gate.Set();
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the read to come back");
            Assert.Equal(("△", "1 of 2 names needs a look before doors"), (vm.NamesMark, vm.NamesWords));

            var (lines, first) = (vm.NameLines, vm.State.LowerThirds.Entries[0]);
            gate.Reset();
            first.Name = "Anna Lindqvist";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(("△", "at the last read: 1 of 2 names needs a look"), (vm.NamesMark, vm.NamesWords));
            gate.Set();
            Until(() => s.Names.Settled, "the next read");
            Assert.Same(lines, vm.NameLines);                                          // the same finding again: the lines are not drawn anew
        }
        finally
        {
            gate.Set();
            b.Dispose();
        }
    }

    /// <summary>The page is typed on while it is read: the box under the hand stays where it is, on a clean list and on one with a finding, at the widths the page is given.</summary>
    [AvaloniaFact]
    public void AReadMovesNothingUnderATypingHand()
    {
        var b = TestApp.Boot();
        using var gate = new ManualResetEventSlim(true);
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, Enumerable.Range(1, 200).Select(i => $"Person {i}").ToArray());
            var entries = vm.State.LowerThirds.Entries;
            vm.SelectedEntry = entries[3];
            s.Names.Ask = Gated(gate);
            Until(() => s.Names.Settled && s.Names.Report?.Checked == 200, "the names");
            var host = Page(vm);
            var box = host.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == entries[3].Name);
            var band = Named<Border>(host, "NamesBand");
            (double Box, double Band) At()
            {
                Settle();
                return (box.TranslatePoint(new Point(0, 0), host)!.Value.Y, band.Bounds.Height);
            }
            foreach (var found in new[] { false, true })
            {
                if (found) foreach (var i in Enumerable.Range(20, 27)) entries[i].Name = $"Zz {i}";
                foreach (var width in new[] { 360, 420, 450, 640 })
                {
                    host.Width = width;
                    vm.IsSandboxActive = true;                                         // EDIT SAFE was open at the desk's last second and has just been closed
                    vm.PollNow();
                    vm.IsSandboxActive = false;
                    Until(() => s.Names.Settled && s.Names.Report?.InTrouble == (found ? 27 : 0), "the read");
                    var before = At();
                    var words = vm.NamesWords;
                    gate.Reset();
                    box.Text += "a";
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal(NameStanding.Reading, s.Names.Standing);
                    Assert.NotEqual(words, vm.NamesWords);
                    vm.PollNow();                                                      // the desk's second falls here as well as anywhere
                    Assert.Equal((width, before), (width, At()));
                    gate.Set();
                    Until(() => s.Names.Settled, "the key's read");
                    Assert.Equal(words, vm.NamesWords);
                    Assert.Equal((width, before), (width, At()));
                }
            }
            host.Close();
        }
        finally
        {
            gate.Set();
            b.Dispose();
        }
    }

    /// <summary>The page's own lines say how EDIT SAFE stands from the start's first publish, before any tick, and as it opens and closes, whoever opened it: a line that turned at the next tick would move the page a second later.</summary>
    [AvaloniaFact]
    public void ThePagesLinesTurnWithEditSafe()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            const string off = "EDIT SAFE is off";
            const string open = "Nothing in the preview — PVW a design";
            Assert.False(vm.IsSandboxActive);
            Assert.StartsWith(off, vm.LowerThirdPreviewText, StringComparison.Ordinal);
            vm.IsSandboxActive = true;
            Assert.StartsWith(open, vm.LowerThirdPreviewText, StringComparison.Ordinal);
            vm.IsSandboxActive = false;
            Assert.StartsWith(off, vm.LowerThirdPreviewText, StringComparison.Ordinal);
            s.Sandbox.Enter();
            Assert.StartsWith(open, vm.LowerThirdPreviewText, StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>What does come above the box while it is typed into — the finding the typing itself made, a lower third somebody else put on air — is taken up by the scroll: the box stays under the hand.</summary>
    [AvaloniaFact]
    public void WhatComesAboveTheBoxBeingTypedIntoLeavesItWhereItIs()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, Enumerable.Range(1, 12).Select(i => $"Person {i}").ToArray());
            clean.PersonName = "Aleksandra Konstantinopoulou-Christodoulopoulou";
            var entries = vm.State.LowerThirds.Entries;
            vm.SelectedEntry = entries[3];
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 0, "the names");
            var host = Page(vm);
            var scroll = Named<ScrollViewer>(host, "PageScroll");
            var band = Named<Border>(host, "NamesBand");
            var box = host.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == entries[3].Name);
            Assert.True(box.Focus());
            Settle();
            double At() => box.TranslatePoint(new Point(0, 0), host)!.Value.Y;
            var (at, height, offset) = (At(), band.Bounds.Height, scroll.Offset.Y);
            Assert.True(offset > 0, "the page is scrolled to the box");

            box.Text = "Zz " + box.Text;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the finding");
            Settle();
            Assert.True(band.Bounds.Height > height, "the finding has a line above the box");
            Assert.Equal(at, At());

            var status = host.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == vm.LowerThirdStatus);
            var line = status.Bounds.Height;
            Assert.True(s.Actions.Execute(new ShowAction(ShowActionKind.LowerThirdShow, clean.Id), ActionOrigin.Desk).Ok);
            Settle();
            Assert.True(status.Bounds.Height > line, "the line of what is on air wraps");
            Assert.Equal(at, At());
            Assert.True(scroll.Offset.Y > offset, "the scroll took it up");
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A desk window tall enough to show the box with the page at its top: the scroll has nothing to hold by there, and the box stays under the hand all the same, as the finding comes and as it goes.</summary>
    [AvaloniaFact]
    public void AtTheTopOfThePageTheBoxBeingTypedIntoStaysWhereItIsToo()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, "Anna", "Bea");
            var entry = vm.State.LowerThirds.Entries[0];
            vm.SelectedEntry = entry;
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 0, "the names");
            var host = Page(vm);
            host.Height = 1700;
            Settle();
            var scroll = Named<ScrollViewer>(host, "PageScroll");
            var band = Named<Border>(host, "NamesBand");
            var box = host.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == entry.Name);
            Assert.True(box.Focus());
            Settle();
            scroll.Offset = default;
            Settle();
            double At() => box.TranslatePoint(new Point(0, 0), scroll)!.Value.Y;
            var (at, height) = (At(), band.Bounds.Height);
            Assert.InRange(at, 0, scroll.Viewport.Height - box.Bounds.Height);
            Assert.Equal(0, scroll.Offset.Y);

            var name = box.Text;
            box.Text = "Zz " + name;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the finding");
            Settle();
            Assert.True(band.Bounds.Height > height, "the finding has a line above the box");
            Assert.Equal(at, At());
            Assert.True(scroll.Offset.Y > 0, "the scroll took it up");

            box.Text = name;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 0, "the finding gone");
            Settle();
            Assert.Equal((at, 0.0), (At(), scroll.Offset.Y));

            // Out of view the box holds nothing: what comes above it moves nothing a person sees, and the page stays at its top.
            host.Height = 700;
            Settle();
            scroll.Offset = default;
            Settle();
            Assert.True(At() > scroll.Viewport.Height, "the box is below the view");
            box.Text = "Zz " + name;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the finding again");
            Settle();
            Assert.Equal(0, scroll.Offset.Y);

            // Left, the box is let go: in view and at the page's top again, what comes above it moves the box and never the page.
            host.Height = 1700;
            box.Text = name;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 0, "the finding gone again");
            Settle();
            Assert.Equal((at, 0.0), (At(), scroll.Offset.Y));
            Assert.True(host.GetVisualDescendants().OfType<Button>().First(x => x.IsEffectivelyVisible && x.IsEffectivelyEnabled).Focus());
            Assert.False(box.IsFocused);
            entry.Name = "Zz " + name;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 1, "the finding for nobody's hand");
            Settle();
            Assert.True(At() > at, "the box went down with the page");
            Assert.Equal(0, scroll.Offset.Y);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A popup of the page is not on the page: its box's focus is heard by the page's scroll, which holds nothing for it and lets go of the box it held.</summary>
    [AvaloniaFact]
    public void ABoxInAPopupOfThePageIsNotHeld()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            People(b, "Anna");
            vm.SelectedEntry = vm.State.LowerThirds.Entries[0];
            var host = Page(vm);
            var scroll = Named<ScrollViewer>(host, "PageScroll");
            var apart = new TextBox { Width = 80 };
            var popup = new Popup { Child = apart, PlacementTarget = scroll };
            var above = new Border { Height = 10 };
            ((Panel)scroll.Content!).Children.Insert(0, above);
            ((Panel)scroll.Content!).Children.Add(popup);
            host.Height = 1700;
            var held = host.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == "Anna");
            Assert.True(held.Focus());
            Settle();
            scroll.Offset = default;
            popup.IsOpen = true;
            Settle();
            Assert.False(scroll.IsVisualAncestorOf(apart));
            Assert.True(apart.Focus());
            Settle();
            Assert.True(apart.IsFocused);
            var at = held.TranslatePoint(default, scroll)!.Value.Y;
            Assert.InRange(at, 0, scroll.Viewport.Height);
            above.Height = 40;
            Settle();
            Assert.Equal((at + 30, 0.0), (held.TranslatePoint(default, scroll)!.Value.Y, scroll.Offset.Y));   // the box on the page is held no more
            popup.IsOpen = false;
            Settle();
            Assert.True(held.Focus());
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The Remote and Nodes pages' lines that name the wire, the show network and OSC turn with their switches, before any tick: on both pages boxes are typed into below them.</summary>
    [AvaloniaFact]
    public void TheRemoteAndNodesPagesLinesTurnWithTheRemotesSwitch()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            vm.PollNow();
            Assert.True(vm.State.Control.Enabled);
            var identity = new List<string>();
            var network = vm.ShowBusLine;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(vm.NodesIdentity)) identity.Add(vm.NodesIdentity);
                if (e.PropertyName == nameof(vm.ShowBusLine)) network = vm.ShowBusLine;
            };
            var ports = TestPorts.Distinct(2);
            (vm.State.Control.TcpPort, vm.State.Control.HttpPort) = (ports[0], ports[1]);
            foreach (var on in new[] { false, true })
            {
                identity.Clear();
                vm.State.Control.Enabled = on;
                Assert.False(s.Control.StartFailed, s.Control.Status);
                Assert.Equal(on, vm.TlsText.Contains($"the wire on port {ports[0]} too", StringComparison.Ordinal));
                Assert.Equal(on, vm.RemoteStatus != "Remote control off.");
                Assert.Equal(on, Assert.Single(identity).Contains($"pages on port {ports[1]}", StringComparison.Ordinal));
                Assert.Equal(on, !network.StartsWith("Not listening on the show network", StringComparison.Ordinal));   // as the page was told
                TheTickAddsNothing();
            }
            var osc = TestPorts.DistinctUdp(1)[0];
            vm.State.Control.OscPort = osc;
            foreach (var on in new[] { true, false, true })
            {
                vm.State.Control.OscEnabled = on;
                Assert.Equal(on, vm.OscStatus.StartsWith($"OSC in on port {osc}", StringComparison.Ordinal));
                TheTickAddsNothing();
            }

            void TheTickAddsNothing()
            {
                var said = (vm.TlsText, vm.RemoteStatus, vm.OscStatus, network);
                vm.PollNow();
                Assert.Equal(said, (vm.TlsText, vm.RemoteStatus, vm.OscStatus, vm.ShowBusLine));
            }
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>The sheet mended and read in again after USE: the person's row is right and says nothing; the line is the design's, goes there, and USE clears it.</summary>
    [AvaloniaFact]
    public void AMendedSheetClearsThePersonAndTheOldWordIsTheDesigns()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            s.Names.Ask = Fake;
            var (torn, mended) = (Path.Combine(b.Dir, "torn.csv"), Path.Combine(b.Dir, "mended.csv"));
            File.WriteAllText(torn, "Name,Role\nAnna Berg,Dire??o de Arte\nBo Ek,Chair\n");
            File.WriteAllText(mended, "Name,Role\nAnna Berg,Direção de Arte\nBo Ek,Chair\n");
            var entries = vm.State.LowerThirds.Entries;
            vm.ImportPeopleFrom(torn, append: false);
            vm.UseEntry(entries[0]);
            Until(() => s.Names.Settled && entries[0].NameTrouble.Length > 0, "the torn role");
            Assert.Equal(entries[0].Id, Assert.Single(vm.NameLines).PersonId);

            vm.ImportPeopleFrom(mended, append: false);
            Until(() => s.Names.Settled && vm.NameLines is [{ PersonId: "" }], "the design's own role");
            Assert.All(entries, e => Assert.Equal("", e.NameTrouble));
            Assert.Equal("Direção de Arte", vm.MenuFor("person", entries[0])!.Menu.Subtitle);
            vm.NewLowerThird("Tag");
            vm.SelectedEntry = entries[1];
            vm.NameLineCommand.Execute(vm.NameLines[0]);
            Assert.Same(clean, vm.SelectedLowerThird);
            Assert.Equal(LowerThirdTextKind.Role, vm.SelectedElement?.TextKind);
            Assert.Same(entries[1], vm.SelectedEntry);
            Assert.EndsWith("It is in 'Clean', not in the library: type it again there, or select it and USE Anna Berg again", vm.StatusMessage, StringComparison.Ordinal);
            Assert.Equal(vm.StatusMessage, vm.ElementNameTrouble);                     // the element's own line says the same mend

            vm.UseEntry(entries[0]);
            Until(() => s.Names.Settled && vm.NameLines.Count == 0, "the design filled again");
            Assert.Equal(("✓", ""), (vm.NamesMark, vm.ElementNameTrouble));
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>What is said while a read runs is the last read's in the menus too, and nothing found in a show that has gone is said of the one that replaced it.</summary>
    [AvaloniaFact]
    public void WhileAReadRunsTheMenusSayWhoseWordsTheyAreAndAnotherShowStartsBlank()
    {
        var b = TestApp.Boot();
        using var gate = new ManualResetEventSlim(true);
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, "Zz one", "Zz two");
            var entries = vm.State.LowerThirds.Entries;
            s.Names.Ask = Gated(gate);
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 2, "the two names");
            var router = new CommandRouter(s);
            string Subtitle()
            {
                using var menu = JsonDocument.Parse(TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("MENU PERSON 1")))["OK ".Length..]);
                return menu.RootElement.GetProperty("subtitle").GetString()!;
            }
            var trouble = entries[0].NameTrouble;
            Assert.Equal(trouble, Subtitle());
            gate.Reset();
            entries[0].Name = "Anna";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(NameStanding.Reading, s.Names.Standing);
            Assert.Equal("at the last read: " + trouble, Subtitle());
            Assert.Equal(Subtitle(), vm.MenuFor("person", entries[0])!.Menu.Subtitle);
            Assert.StartsWith("at the last read: ", vm.MenuFor("lowerthird", clean)!.Menu.Find("lt.air.with:" + entries[1].Id)!.Detail, StringComparison.Ordinal);
            Assert.StartsWith("at the last read: ", vm.NamesWords, StringComparison.Ordinal);

            // Another show, while that read still hangs: its people are being read, and the last one's are nowhere.
            var fresh = new ShowState();
            fresh.LowerThirds.Designs.Add(LowerThirdPresets.Create("Clean"));
            fresh.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "New Person" });
            var path = Path.Combine(b.Dir, "another.json");
            File.WriteAllText(path, JsonUtil.Serialize(fresh));
            TestApp.Pump(vm.LoadShowFromAsync(path));
            Assert.Equal(("○", "The names are being read"), (vm.NamesMark, vm.NamesWords));
            Assert.Empty(vm.NameLines);
            Assert.Equal((0, "reading"), (Names(router).GetProperty("rows").GetArrayLength(), Names(router).GetProperty("standing").GetString()));
            gate.Set();
            Until(() => s.Names.Settled, "the new show's names");
            Assert.Equal(("✓", "1 name draws and fits on this machine"), (vm.NamesMark, vm.NamesWords));
        }
        finally
        {
            gate.Set();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheElementsOwnLineIsLevelWithTheKeystroke()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            s.Names.Ask = Fake;
            var name = clean.Elements.Single(e => e.TextKind == LowerThirdTextKind.Name);
            vm.SelectedElement = name;
            Assert.Equal("", vm.ElementNameTrouble);
            var raised = 0;
            vm.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(vm.ElementNameTrouble) ? 1 : 0;

            // Nothing is waited for: the answer is there when the setter returns.
            clean.PersonName = "Zz Alexandra";
            Assert.Equal($"Name 'Zz Alexandra' runs 84 px out of its box in '{clean.Name}' at its smallest size", vm.ElementNameTrouble);
            Assert.Equal(1, raised);
            name.Shrink = false;
            Assert.EndsWith("Shrink to fit is off", vm.ElementNameTrouble, StringComparison.Ordinal);
            name.FontFamily = "Gotham";
            name.Shrink = true;
            clean.PersonName = "Anna";
            Assert.StartsWith("Font 'Gotham' is not on this machine", vm.ElementNameTrouble, StringComparison.Ordinal);
            name.FontFamily = "";
            Assert.Equal("", vm.ElementNameTrouble);

            // The brand kit's font and company, a text of its own, and another element selected.
            vm.State.Brand.FontFamily = "Gotham";
            Assert.StartsWith("Font 'Gotham'", vm.ElementNameTrouble, StringComparison.Ordinal);
            vm.State.Brand.FontFamily = "";
            name.TextKind = LowerThirdTextKind.Company;
            Assert.Equal("", vm.ElementNameTrouble);
            vm.State.Brand.CompanyName = "Zz Holdings";
            Assert.StartsWith("Company 'Zz Holdings' runs 84 px", vm.ElementNameTrouble, StringComparison.Ordinal);
            name.TextKind = LowerThirdTextKind.Custom;
            name.Text = "Zz doors";
            Assert.StartsWith("Text 'Zz doors' runs 84 px", vm.ElementNameTrouble, StringComparison.Ordinal);
            name.Kind = LowerThirdElementKind.Bar;
            Assert.Equal("", vm.ElementNameTrouble);
            name.Kind = LowerThirdElementKind.Text;
            Assert.StartsWith("Text 'Zz doors'", vm.ElementNameTrouble, StringComparison.Ordinal);

            var host = new Window { DataContext = vm, Width = 360, Height = 900, Content = new ElementSettingsPanel() };
            host.Show();
            Settle();
            var line = Named<TextBlock>(host, "ElementNameLine");
            Assert.True(line.IsEffectivelyVisible);
            Assert.Equal("△ " + vm.ElementNameTrouble, line.Text);
            vm.SelectedElement = clean.Elements.First(e => !ReferenceEquals(e, name) && e.Kind == LowerThirdElementKind.Text);
            Assert.Equal("", vm.ElementNameTrouble);
            host.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>Everything the element's answer depends on asks again, and nothing else does: the property names are the model's own.</summary>
    [AvaloniaFact]
    public void EveryPropertyThatMovesTheAnswerAsksAgain()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b);
            var name = clean.Elements.Single(e => e.TextKind == LowerThirdTextKind.Name);
            vm.SelectedElement = name;
            Until(() => s.Names.Settled, "the names to be read");
            var asked = 0;
            var desk = Environment.CurrentManagedThreadId;
            s.Names.Ask = a =>
            {
                if (Environment.CurrentManagedThreadId == desk) asked++;
                return Good;
            };
            void Asks(Action edit, string what)
            {
                var before = asked;
                edit();
                Assert.True(asked == before + 1, $"{what}: asked {asked - before} times");
            }
            Asks(() => name.Text = "x", "Text");
            Asks(() => name.TextKind = LowerThirdTextKind.Role, "TextKind");
            Asks(() => name.FontFamily = "Gotham", "FontFamily");
            Asks(() => name.Bold = !name.Bold, "Bold");
            Asks(() => name.Uppercase = !name.Uppercase, "Uppercase");
            Asks(() => name.FontSizePx += 2, "FontSizePx");
            Asks(() => name.W += 10, "W");
            Asks(() => name.Shrink = !name.Shrink, "Shrink");
            Asks(() => name.Align = LowerThirdAlign.Right, "Align");
            Asks(() => clean.PersonName = "Anna", "PersonName");
            Asks(() => clean.PersonRole = "Chair", "PersonRole");
            Asks(() => clean.Company = "Acme", "Company");
            Asks(() => clean.DateText = "Friday", "DateText");
            Asks(() => clean.TimeText = "Noon", "TimeText");
            Asks(() => clean.Name = "Renamed", "Name");
            Asks(() => vm.State.Brand.FontFamily = "Futura", "the brand's font");
            Asks(() => vm.State.Brand.CompanyName = "Acme Ltd", "the brand's company");
            var settled = asked;
            name.X += 5;
            name.TextColor = "#FFFFFF";
            clean.InMs += 10;
            Assert.Equal(settled, asked);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void EveryMenuThatListsThePersonSaysItOnTheDeskAndOnTheWire()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, "Zz Alexandra", "Anna");
            var (zz, anna) = (vm.State.LowerThirds.Entries[0], vm.State.LowerThirds.Entries[1]);
            zz.Role = "Chair";
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && zz.NameTrouble.Length > 0, "the name");
            var words = zz.NameTrouble + " · Chair";

            Assert.Equal(words, vm.MenuFor("person", zz)!.Menu.Subtitle);
            Assert.Equal(words, vm.MenuFor("lowerthird", clean)!.Menu.Find("lt.air.with:" + zz.Id)!.Detail);
            var router = new CommandRouter(s);
            string Wire(string line) => TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse(line)));
            using var person = JsonDocument.Parse(Wire("MENU PERSON 1")["OK ".Length..]);
            Assert.Equal(words, person.RootElement.GetProperty("subtitle").GetString());
            using var other = JsonDocument.Parse(Wire("MENU PERSON 2")["OK ".Length..]);
            Assert.Equal("", other.RootElement.GetProperty("subtitle").GetString());
            using var page = JsonDocument.Parse(Wire("MENU PAGE Lower thirds")["OK ".Length..]);
            var listed = page.RootElement.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Single(e => e.GetProperty("id").GetString() == "person:" + zz.Id);
            Assert.Equal(words, listed.GetProperty("detail").GetString());
            Assert.Equal("", anna.NameTrouble);
        }
        finally
        {
            b.Dispose();
        }
    }

    private static JsonElement Names(CommandRouter router)
    {
        using var state = JsonDocument.Parse(router.StateJson());
        return state.RootElement.GetProperty("names").Clone();
    }

    [AvaloniaFact]
    public void StateEndsWithTheNamesAndTheRestOfItIsAsItWas()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            var clean = People(b, "Anna", "Zz Alexandra");
            clean.Elements.Single(e => e.TextKind == LowerThirdTextKind.Role).FontFamily = "Gotham";
            vm.State.LowerThirds.Entries[0].Role = "Chair";
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.Findings.Count == 2, "the name and the font");
            var router = new CommandRouter(s);
            var json = router.StateJson();
            using (var whole = JsonDocument.Parse(json))
            {
                Assert.Equal(new[] { "control", "names" }, whole.RootElement.EnumerateObject().Select(p => p.Name).TakeLast(2));
                Assert.Equal(new[] { "checked", "trouble", "standing", "words", "rows" }, whole.RootElement.GetProperty("names").EnumerateObject().Select(p => p.Name));
            }
            var names = Names(router);
            Assert.Equal((2, 1, "level"), (names.GetProperty("checked").GetInt32(), names.GetProperty("trouble").GetInt32(), names.GetProperty("standing").GetString()));
            Assert.Equal("1 of 2 names needs a look before doors", names.GetProperty("words").GetString());
            var rows = names.GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("n").GetInt32(), r.GetProperty("name").GetString(), r.GetProperty("why").GetString(), r.GetProperty("words").GetString())).ToList();
            Assert.Contains((2, "Zz Alexandra", "RunsOut", vm.State.LowerThirds.Entries[1].NameTrouble), rows);
            Assert.Contains(rows, r => r.Item1 == 0 && r.Item2 == clean.Name && r.Item3 == "NoFont");
            Assert.Contains("\"people\":[{\"n\":1,\"name\":\"Anna\",\"role\":\"Chair\",\"word\":\"Anna\"},{\"n\":2,\"name\":\"Zz Alexandra\",\"role\":\"\",\"word\":\"Zz Alexandra\"}]", json, StringComparison.Ordinal);

            // A person whose name is blank is themselves by number and nobody by name: never the design.
            vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Role = "Zz role" });
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 2, "the role of nobody named");
            Assert.Contains((3, ""), Names(router).GetProperty("rows").EnumerateArray().Select(r => (r.GetProperty("n").GetInt32(), r.GetProperty("name").GetString())));
            vm.State.LowerThirds.Entries.RemoveAt(2);

            // However many are in trouble, the rows are bounded and the count is not.
            for (var i = 0; i < 60; i++) vm.State.LowerThirds.Entries.Add(new LowerThirdEntry { Name = $"Zz {i}" });
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 61, "sixty more");
            names = Names(router);
            Assert.Equal((61, CommandRouter.NameRowsSent), (names.GetProperty("trouble").GetInt32(), names.GetProperty("rows").GetArrayLength()));
            Assert.Equal("61 of 62 names need a look before doors", names.GetProperty("words").GetString());
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A finished read writes two hundred rows: nothing is published or saved for it, the remotes hear of it, and a row whose words stay as they were is not drawn again.</summary>
    [AvaloniaFact]
    public void AFinishedReadMovesOnlyTheRowsItChangedAndPublishesNothing()
    {
        var b = TestApp.Boot();
        try
        {
            var (vm, s) = (b.Vm, b.Services);
            People(b, Enumerable.Range(1, 200).Select(i => i % 4 == 0 ? $"Zz {i}" : $"Person {i}").ToArray());
            var entries = vm.State.LowerThirds.Entries;
            s.Names.Ask = Fake;
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 50, "the fifty names");
            Dispatcher.UIThread.RunJobs();
            var rows = new List<string>();
            foreach (var entry in entries) entry.PropertyChanged += (_, e) => rows.Add($"{entry.Name}.{e.PropertyName}");
            // Of the lower thirds' own section: what else the desk publishes or says meanwhile is not the names'.
            var (published, reads, moved) = (0, 0, 0);
            s.Bus.SectionsPublished += (_, dirty) => published += dirty is null || dirty.Contains(nameof(ShowState.LowerThirds)) ? 1 : 0;
            s.Names.Changed += () => reads++;
            s.RuntimeChanged += () => moved++;

            s.Names.SelectedDesignId = "another";                                      // a read with no edit behind it
            Until(() => s.Names.Settled, "the read");
            Assert.Empty(rows);
            Assert.Equal((0, 1), (published, reads));
            Assert.True(moved >= 1, "the remotes hear that the read has finished");

            entries[0].Name = "Zz again";
            Until(() => s.Names.Settled && s.Names.Report?.InTrouble == 51, "the edited name");
            Assert.Equal(new[] { "Zz again.Name", "Zz again.NameTrouble" }, rows);
            Assert.Equal(1, published);                                                // the edit's own
            Assert.All(s.Bus.Current.State.LowerThirds.Entries, e => Assert.Equal("", e.NameTrouble));
            Assert.DoesNotContain("out of its box", JsonSerializer.Serialize(vm.State), StringComparison.Ordinal);
        }
        finally
        {
            b.Dispose();
        }
    }
}
