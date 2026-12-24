using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Patterns.App.ViewModels;
using Patterns.App.Views.Controls;
using Patterns.App.Views.Panels;
using Patterns.App.Views.Sections;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using SkiaSharp;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>The designer's stage in each shape of screen, the chips that choose it, the boxes and the drag that go to the layout it shows, and the design's right-click entries beside the buttons.</summary>
public class LowerThirdStageTests
{
    private static void Settle(Window window)
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static Window Page(MainViewModel vm, double width = 900)
    {
        var host = new Window { DataContext = vm, Width = width, Height = 900, Content = new LowerThirdsSection() };
        host.Show();
        Settle(host);
        return host;
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static void Press(Window window, Control on)
    {
        var at = on.TranslatePoint(new Point(on.Bounds.Width / 2, on.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static LowerThirdElement Person(LowerThirdDesign d) => d.Elements.First(e => e is { Kind: LowerThirdElementKind.Text, TextKind: LowerThirdTextKind.Name });

    [AvaloniaFact]
    public void TheStageIsTheShapesCanvasAndTheAirsOwnBox()
    {
        Assert.Equal((0.25f, 0f, 0f), LowerThirdPreview.Stage(480, 270));
        Assert.Equal((0.25f, 105f, 0f), LowerThirdPreview.Stage(480, 270, LowerThirdShape.Square));
        Assert.Equal((270 / 1920f, (480 - 1080 * (270 / 1920f)) / 2f, 0f), LowerThirdPreview.Stage(480, 270, LowerThirdShape.Tall));

        var d = LowerThirdPresets.Create("Broadcast");
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        var name = Person(d);
        LowerThirdLayouts.OwnPlaceOf(tall, name)!.Y += 40;
        foreach (var shape in new[] { LowerThirdShape.Wide, LowerThirdShape.Square, LowerThirdShape.Tall })
        {
            var (w, h) = LowerThirdGeometry.StageOf(shape);
            var (scale, left, top) = LowerThirdPreview.Stage(480, 270, shape);
            var at = LowerThirdGeometry.BoxOf(d, w, h);
            var place = LowerThirdLayouts.PlaceOf(LowerThirdLayouts.For(d, shape), name);
            var box = LowerThirdPreview.BoxOnStage(d, name, 480, 270, shape);
            Assert.Equal(left + (at.X + place.X * at.Scale) * scale, box.X, 2);
            Assert.Equal(top + (at.Y + place.Y * at.Scale) * scale, box.Y, 2);
            Assert.Equal(place.W * at.Scale * scale, box.Width, 2);
        }
        var inTall = LowerThirdPreview.BoxOnStage(d, name, 480, 270, LowerThirdShape.Tall).Center;
        Assert.Same(name, LowerThirdPreview.HitElement(d, inTall, 480, 270, LowerThirdShape.Tall));
        Assert.NotSame(name, LowerThirdPreview.HitElement(d, inTall, 480, 270));
    }

    [AvaloniaFact]
    public void ThePictureIsWhatTheShapesScreensDraw()
    {
        var state = new ShowState();
        var d = LowerThirdPresets.Create("Broadcast");
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        tall.Anchor = Anchor9.TopLeft;                                       // a place no other layout has it in
        state.LowerThirds.Designs.Add(d);

        // The rows of the control with letters on them, the safe frame's lines left out by the brightness.
        static (int First, int Last) Rows(ShowState state, LowerThirdDesign d, LowerThirdShape shape)
        {
            using var surface = SKSurface.Create(new SKImageInfo(480, 270));
            using var sink = new SinkState();
            LowerThirdPreview.RenderPreview(surface.Canvas, sink, state, d, d.InMs + 500, 480, 270, version: 1, shape);
            using var image = surface.Snapshot();
            using var pixels = SKBitmap.FromImage(image);
            var rows = Enumerable.Range(0, 270).Where(y => Enumerable.Range(0, 480).Any(x => pixels.GetPixel(x, y) is { Red: > 200, Green: > 200, Blue: > 200 })).ToList();
            return rows.Count == 0 ? (-1, -1) : (rows[0], rows[^1]);
        }

        var onWide = Rows(state, d, LowerThirdShape.Wide);
        var onTall = Rows(state, d, LowerThirdShape.Tall);
        Assert.True(onWide.First > 135, $"the wide stage has its title at the foot, not at {onWide}");
        Assert.True(onTall.Last is > 0 and < 135, $"the tall stage has the tall layout's title at the head, not at {onTall}");
        LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall);
        Assert.True(Rows(state, d, LowerThirdShape.Tall).First > 135, "with no tall layout its stage has the main one, at the foot");
    }

    [AvaloniaFact]
    public void ADragOnTheTallStageMovesTheTallPlaceAlone()
    {
        var d = LowerThirdPresets.Create("Corporate");
        var name = Person(d);
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        var place = LowerThirdLayouts.OwnPlaceOf(tall, name)!;
        var (x, y) = (name.X, name.Y);
        var from = (place.X, place.Y);

        LowerThirdPreview.DragBy(d, name, from, new Point(10, -5), 480, 270, LowerThirdShape.Tall);
        var k = 270 / 1920.0 * tall.ScalePct / 100;
        Assert.Equal((Math.Round(from.X + 10 / k), Math.Round(from.Y - 5 / k)), (place.X, place.Y));
        Assert.Equal((x, y), (name.X, name.Y));

        // No square layout: what is seen there is the main one's, and a drag would move the wide title.
        var before = JsonUtil.Serialize(d);
        LowerThirdPreview.DragBy(d, name, (x, y), new Point(10, -5), 480, 270, LowerThirdShape.Square);
        Assert.Equal(before, JsonUtil.Serialize(d));

        // A layout with no place for it: it is drawn with its main numbers, which are not this stage's to move.
        tall.Places.Remove(place);
        before = JsonUtil.Serialize(d);
        LowerThirdPreview.DragBy(d, name, (x, y), new Point(10, -5), 480, 270, LowerThirdShape.Tall);
        Assert.Equal(before, JsonUtil.Serialize(d));

        LowerThirdPreview.DragBy(d, name, (x, y), new Point(10, 0), 480, 270);
        Assert.Equal(x + 40, name.X);
    }

    [AvaloniaFact]
    public void TheChipsChangeTheStageAndNothingOfTheShow()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var one = vm.NewLowerThird("Broadcast");
            var two = vm.NewLowerThird("Corporate");
            LowerThirdDesigner.AddLayout(two, LowerThirdShape.Tall);
            var page = Page(vm);
            var stage = Named<LowerThirdPreview>(page, "DesignPreview");
            Settle(page);
            var (show, version) = (JsonUtil.Serialize(vm.State), b.Services.Bus.Current.Version);

            var (wide, square, tall) = (Named<Control>(page, "LayoutWide"), Named<Control>(page, "LayoutSquare"), Named<Control>(page, "LayoutTall"));
            static bool Down(Control chip) => ((Avalonia.Controls.Primitives.ToggleButton)chip).IsChecked == true;
            Assert.Equal((true, false, false), (Down(wide), Down(square), Down(tall)));
            Assert.Equal(("SQUARE · main", "TALL"), (vm.SquareChip, vm.TallChip));

            Press(page, tall);
            Assert.Equal(LowerThirdShape.Tall, stage.Shape);
            Assert.Equal((false, false, true), (Down(wide), Down(square), Down(tall)));
            Press(page, tall);                                                // the same chip again stays down
            Assert.Equal((false, false, true), (Down(wide), Down(square), Down(tall)));

            vm.SelectedLowerThird = one;                                      // another design: the chip stays, and says that this one has none
            Settle(page);
            Assert.Equal((LowerThirdShape.Tall, "TALL · main"), (stage.Shape, vm.TallChip));
            Assert.Equal("No tall layout: portrait screens draw this", vm.LacksLayoutWords);
            Assert.True(Named<Control>(page, "LacksLayout").IsEffectivelyVisible);
            Press(page, square);
            Assert.Equal((LowerThirdShape.Square, "No square layout: square screens draw this"), (stage.Shape, vm.LacksLayoutWords));
            Press(page, wide);
            Assert.False(Named<Control>(page, "LacksLayout").IsEffectivelyVisible);

            Assert.Equal(show, JsonUtil.Serialize(vm.State));
            Assert.Equal(version, b.Services.Bus.Current.Version);
            page.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheBoxesFollowTheChipTheDesignAndTheElement()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var d = vm.NewLowerThird("Corporate");
            var name = Person(d);
            vm.SelectedElement = name;
            Assert.Same(d, vm.SelectedBox);
            Assert.Same(name, vm.SelectedPlace);
            Assert.True(vm is { CanEditBox: true, CanEditPlace: true, HasLayouts: false });

            // The tall stage of a design with no tall layout: the main one's numbers, to be read alone.
            vm.LayoutShape = LowerThirdShape.Tall;
            Assert.Same(d, vm.SelectedBox);
            Assert.False(vm.CanEditBox);
            Assert.False(vm.CanEditPlace);
            Assert.Contains("52 % of the size it is now. Its scale is 93 %", vm.AddLayoutTip, StringComparison.Ordinal);
            Assert.Contains("unless EDIT SAFE is on", vm.AddLayoutTip, StringComparison.Ordinal);

            var panel = new Window { DataContext = vm, Width = 420, Height = 900, Content = new ElementSettingsPanel() };
            panel.Show();
            Settle(panel);
            Assert.False(Named<Control>(panel, "PlaceFields").IsEffectivelyEnabled);
            Assert.Equal(vm.LacksLayoutWords, Named<TextBlock>(panel, "PlaceLine").Text);

            vm.LayoutEditCommand.Execute("add");
            var tall = LowerThirdLayouts.For(d, LowerThirdShape.Tall)!;
            var place = LowerThirdLayouts.OwnPlaceOf(tall, name)!;
            Assert.Same(tall, vm.SelectedBox);
            Assert.Same(place, vm.SelectedPlace);
            Settle(panel);
            Assert.True(Named<Control>(panel, "PlaceFields").IsEffectivelyEnabled);
            Assert.False(Named<Control>(panel, "PlaceLine").IsEffectivelyVisible);
            var x = Named<Control>(panel, "PlaceFields").GetVisualDescendants().OfType<NumericUpDown>().First();
            x.Value = 77;
            Assert.Equal(77, place.X);
            Assert.NotEqual(77, name.X);
            Named<ComboBox>(panel, "PlaceLines").SelectedIndex = 2;
            Assert.Equal((2, 0), (place.LineBreaks, name.LineBreaks));

            var second = d.Elements.First(e => !ReferenceEquals(e, name));
            vm.SelectedElement = second;
            Assert.Same(LowerThirdLayouts.OwnPlaceOf(tall, second), vm.SelectedPlace);
            vm.LayoutShape = LowerThirdShape.Wide;
            Assert.Same(second, vm.SelectedPlace);
            Assert.Same(d, vm.SelectedBox);

            // An element with no place in the layout: its boxes are off and the reason is there; COPY FROM gives it one.
            vm.LayoutShape = LowerThirdShape.Tall;
            tall.Places.Remove(LowerThirdLayouts.OwnPlaceOf(tall, second)!);
            vm.SelectedElement = name;
            vm.SelectedElement = second;
            Assert.True(vm.CanEditBox);
            Assert.False(vm.CanEditPlace);
            Assert.Contains("no place in the tall layout", vm.PlaceWords, StringComparison.Ordinal);
            vm.LayoutEditCommand.Execute("copy");
            Assert.True(vm.CanEditPlace);
            Assert.Equal("", vm.PlaceWords);
            Assert.Equal(name.X, place.X);

            vm.LayoutEditCommand.Execute("remove");
            Assert.Null(d.Layouts);
            Assert.Same(d, vm.SelectedBox);
            Assert.True(vm.LacksLayout);
            panel.Close();
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AButtonAndItsMenuEntryMakeTheSameDesignAndAnEntryThatCannotBeDoneSaysWhy()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var byButton = vm.NewLowerThird("Corporate");
            var byMenu = vm.NewLowerThird("Corporate");
            string Of(LowerThirdDesign d)
            {
                var bare = d.Clone(newId: false);
                bare.Id = "one";
                bare.Name = "";
                for (var i = 0; i < bare.Elements.Count; i++)
                {
                    foreach (var p in (bare.Layouts ?? new ShowCollection<LowerThirdLayout>()).SelectMany(l => l.Places).Where(p => p.ElementId == bare.Elements[i].Id)) p.ElementId = $"{i}";
                    bare.Elements[i].Id = $"{i}";
                }
                return JsonUtil.Serialize(bare);
            }
            void Choose(string edit)
            {
                var menu = vm.MenuFor("lowerthird", byMenu)!;
                var entry = menu.Find(edit)!;
                Assert.True(entry.Entry.IsEnabled, $"{edit}: {entry.Entry.Because}");
                Assert.Equal("", entry.Entry.Wire);
                entry.ChooseCommand.Execute(null);
            }

            foreach (var shape in LowerThirdShapes.Extra)
            {
                Assert.False(vm.MenuFor("lowerthird", byMenu)!.Menu.Find(LayoutEdits.Of(LayoutEdits.Remove, shape))!.IsEnabled);
                foreach (var verb in new[] { LayoutEdits.Add, LayoutEdits.Copy, LayoutEdits.Remove, LayoutEdits.Add })
                {
                    foreach (var d in new[] { byButton, byMenu })
                    {
                        if (verb == LayoutEdits.Copy) LowerThirdLayouts.For(d, shape)!.Places[0].X = 5;
                    }
                    vm.SelectedLowerThird = byButton;
                    vm.LayoutShape = shape;
                    vm.LayoutEditCommand.Execute(verb);
                    Choose(LayoutEdits.Of(verb, shape));
                    Assert.Equal(Of(byButton), Of(byMenu));
                    Assert.Equal(verb != LayoutEdits.Remove, LowerThirdLayouts.For(byMenu, shape) is not null);
                }
                var add = vm.MenuFor("lowerthird", byMenu)!.Menu.Find(LayoutEdits.Of(LayoutEdits.Add, shape))!;
                Assert.Equal((false, $"It has a {LowerThirdShapes.Word(shape)} layout."), (add.IsEnabled, add.Because));
            }
            Assert.Contains("layouts: wide, square, tall", vm.MenuFor("lowerthird", byMenu)!.Subtitle, StringComparison.Ordinal);

            // Corporate is the one preset whose box does not fit a tall stage: its copy does.
            var tall = LowerThirdLayouts.For(byButton, LowerThirdShape.Tall)!;
            var box = LowerThirdGeometry.BoxOf(byButton, 1080, 1920);
            Assert.Equal(93, tall.ScalePct);
            Assert.True(box.X >= 0 && box.X + box.Width <= 1080, $"{box}");
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheAirMovesAtOnceOrWithUpdateOnAirAndRemoveIsAskedOnceWhileItIsOnAir()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            vm.IsSandboxActive = false;
            var d = vm.NewLowerThird("Broadcast");
            Assert.True(b.Services.Actions.Execute(ShowActionKind.LowerThirdShow, ActionOrigin.Desk, d.Id).Ok);
            LowerThirdLayout? OnAir()
            {
                Dispatcher.UIThread.RunJobs();
                return LowerThirdLayouts.For(b.Services.Bus.Current.State.LowerThirds.Find(d.Id)!, LowerThirdShape.Tall);
            }
            vm.LayoutShape = LowerThirdShape.Tall;
            vm.LayoutEditCommand.Execute("add");
            Assert.NotNull(OnAir());
            Assert.True(d.IsOnAir);

            vm.LayoutEditCommand.Execute("remove");
            Assert.NotNull(OnAir());
            Assert.Equal("ON AIR — REMOVE?", vm.RemoveLayoutText);
            Assert.Contains("on the screens too", vm.StatusMessage, StringComparison.Ordinal);
            vm.LayoutShape = LowerThirdShape.Wide;                            // looked away: the question is asked anew
            vm.LayoutShape = LowerThirdShape.Tall;
            Assert.Equal("REMOVE", vm.RemoveLayoutText);
            vm.LayoutEditCommand.Execute("remove");
            Assert.NotNull(OnAir());
            vm.LayoutEditCommand.Execute("remove");
            Assert.Null(OnAir());

            vm.IsSandboxActive = true;
            vm.LayoutEditCommand.Execute("add");
            Assert.NotNull(LowerThirdLayouts.For(d, LowerThirdShape.Tall));
            Assert.Null(OnAir());
            Assert.True(b.Services.Actions.Execute(ShowActionKind.LowerThirdUpdate, ActionOrigin.Desk).Ok);
            Assert.NotNull(OnAir());
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AtItsNarrowWidthThePageHoldsTheChipsAndTheStagesWords()
    {
        var b = TestApp.Boot();
        try
        {
            var vm = b.Vm;
            var d = vm.NewLowerThird("Broadcast");
            LowerThirdDesigner.AddLayout(d, LowerThirdShape.Square);
            LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall);
            var page = Page(vm, width: 420);
            foreach (var shape in new[] { LowerThirdShape.Tall, LowerThirdShape.Square, LowerThirdShape.Wide })
            {
                vm.LayoutShape = shape;
                Settle(page);
                foreach (var control in Named<WrapPanel>(page, "LayoutChips").Children.Where(c => c.IsVisible))
                {
                    var at = control.TranslatePoint(new Point(0, 0), page)!.Value;
                    Assert.True(at.X >= 0 && at.X + control.Bounds.Width <= 420, $"{control.Name} runs from {at.X:0} to {at.X + control.Bounds.Width:0}");
                }
            }
            vm.LayoutShape = LowerThirdShape.Tall;
            vm.LayoutEditCommand.Execute("remove");
            Settle(page);
            var add = Named<Control>(page, "LayoutAdd");
            var (left, right) = (add.TranslatePoint(new Point(0, 0), page)!.Value.X, add.TranslatePoint(new Point(add.Bounds.Width, 0), page)!.Value.X);
            Assert.True(add.IsEffectivelyVisible && left >= 0 && right <= 420, $"ADD runs from {left:0} to {right:0}");
            page.Close();
        }
        finally
        {
            b.Dispose();
        }
    }
}
