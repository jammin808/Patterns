using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>A design's layouts for square and tall canvases: which one a canvas draws, where its box sits, how it is made and how it is stored.</summary>
public class LowerThirdLayoutTests
{
    private static LowerThirdDesign Preset(string name = "Clean") => LowerThirdPresets.Create(name);

    private static string Stored()
    {
        using var stream = typeof(LowerThirdLayoutTests).Assembly.GetManifestResourceStream("TenLowerThirds.json")!;
        using var reader = new StreamReader(stream);
        return Lines(reader.ReadToEnd());
    }

    /// <summary>The indented JSON ends its lines as the system does, and a checkout may too.</summary>
    private static string Lines(string text) => text.ReplaceLineEndings("\n");

    // ---- the shape ------------------------------------------------------------------------------

    [Theory]
    [InlineData(1920, 1080, LowerThirdShape.Wide)]
    [InlineData(1024, 768, LowerThirdShape.Wide)]
    [InlineData(1280, 1024, LowerThirdShape.Wide)]        // 5:4 is the last wide one
    [InlineData(1279, 1024, LowerThirdShape.Square)]
    [InlineData(1200, 1000, LowerThirdShape.Square)]
    [InlineData(1080, 1080, LowerThirdShape.Square)]
    [InlineData(1000, 1200, LowerThirdShape.Square)]
    [InlineData(2160, 1920, LowerThirdShape.Square)]
    [InlineData(1024, 1279, LowerThirdShape.Square)]
    [InlineData(1080, 1350, LowerThirdShape.Tall)]        // 4:5 is the first tall one
    [InlineData(768, 1024, LowerThirdShape.Tall)]
    [InlineData(1080, 1920, LowerThirdShape.Tall)]
    [InlineData(int.MaxValue, 1, LowerThirdShape.Wide)]
    [InlineData(1, int.MaxValue, LowerThirdShape.Tall)]
    [InlineData(int.MaxValue, int.MaxValue, LowerThirdShape.Square)]
    [InlineData(0, 1080, LowerThirdShape.Wide)]
    [InlineData(1080, 0, LowerThirdShape.Wide)]
    [InlineData(-5, 1080, LowerThirdShape.Wide)]
    public void ACanvasHasOneShapeByWholeNumbers(int width, int height, LowerThirdShape shape)
        => Assert.Equal(shape, LowerThirdShapes.Of(width, height));

    [Fact]
    public void ACanvasTurnedOnItsSideChangesShapeBothWaysAlike()
    {
        for (var w = 100; w <= 2000; w += 7)
        {
            for (var h = 100; h <= 2000; h += 9)
            {
                var turned = LowerThirdShapes.Of(h, w);
                Assert.Equal(LowerThirdShapes.Of(w, h) switch { LowerThirdShape.Wide => LowerThirdShape.Tall, LowerThirdShape.Tall => LowerThirdShape.Wide, var same => same }, turned);
            }
        }
    }

    // ---- where the box sits -----------------------------------------------------------------------

    /// <summary>The sum the drawing side has always made for a design's own numbers.</summary>
    private static (float X, float Y, float W, float H, float Scale) ByHeightAlone(LowerThirdDesign d, int width, int height)
    {
        var scale = (float)(height / 1080.0 * d.ScalePct / 100.0);
        var w = (float)d.Width * scale;
        var h = (float)d.Height * scale;
        var mx = (float)d.MarginX * scale;
        var my = (float)d.MarginY * scale;
        var a = d.Anchor.ToString();
        var x = a.EndsWith("Left", StringComparison.Ordinal) ? mx : a.EndsWith("Right", StringComparison.Ordinal) ? width - mx - w : (width - w) / 2f;
        var y = a.StartsWith("Top", StringComparison.Ordinal) ? my : a.StartsWith("Bottom", StringComparison.Ordinal) ? height - my - h : (height - h) / 2f;
        return (x, y, w, h, scale);
    }

    private static readonly (int W, int H)[] Canvases =
    {
        (1920, 1080), (1280, 720), (3840, 2160), (5760, 1080), (1024, 768), (1080, 1920), (1080, 1350), (720, 1280), (1080, 1080), (2160, 1920), (333, 777), (3, 2),
    };

    [Fact]
    public void TheMainLayoutSitsWhereItAlwaysDidToTheBit()
    {
        foreach (var name in LowerThirdPresets.Names)
        {
            foreach (var anchor in Enum.GetValues<Anchor9>())
            {
                var d = Preset(name);
                d.Anchor = anchor;
                d.ScalePct = 87.3;
                d.MarginX = 41.7;
                foreach (var (w, h) in Canvases)
                {
                    var at = LowerThirdGeometry.BoxOf(d, w, h);
                    Assert.Equal(ByHeightAlone(d, w, h), (at.X, at.Y, at.Width, at.Height, at.Scale));
                }
            }
        }
    }

    [Fact]
    public void WhatFitsAShapesStageFitsEveryCanvasOfThatShapeAndIsNeverStretched()
    {
        var tried = 0;
        foreach (var shape in LowerThirdShapes.Extra)
        {
            var (stageW, stageH) = LowerThirdGeometry.StageOf(shape);
            Assert.Equal(shape, LowerThirdShapes.Of(stageW, stageH));
            foreach (var name in LowerThirdPresets.Names)
            {
                foreach (var anchor in Enum.GetValues<Anchor9>())
                {
                    var d = Preset(name);
                    d.Anchor = anchor;
                    var layout = LowerThirdDesigner.AddLayout(d, shape)!;
                    Inside(LowerThirdGeometry.BoxOf(d, layout, stageW, stageH), stageW, stageH);
                    for (var w = 40; w <= 4400; w += 173)
                    {
                        for (var h = 40; h <= 4400; h += 191)
                        {
                            if (LowerThirdShapes.Of(w, h) != shape) continue;
                            tried++;
                            var at = LowerThirdGeometry.BoxOf(d, w, h);
                            Inside(at, w, h);
                            Assert.Equal(layout.Width / layout.Height, at.Width / at.Height, 3);
                        }
                    }
                }
            }
        }
        Assert.True(tried > 10_000, $"{tried} canvases");

        static void Inside(LowerThirdBoxAt at, int w, int h)
        {
            var slack = 0.0005f * Math.Max(w, h);
            Assert.True(at.X >= -slack && at.Y >= -slack && at.X + at.Width <= w + slack && at.Y + at.Height <= h + slack, $"{at} on {w}x{h}");
        }
    }

    // ---- made, copied, taken away -------------------------------------------------------------------

    [Fact]
    public void AnAddedLayoutHasTheMainsNumbersAndAScaleThatFits()
    {
        var scales = LowerThirdPresets.Names.ToDictionary(n => n, n => LowerThirdDesigner.AddLayout(Preset(n), LowerThirdShape.Tall)!.ScalePct);
        Assert.Equal(93, scales["Corporate"]);                                    // 1100 wide and a margin of 60, on 1080
        Assert.All(scales.Where(s => s.Key != "Corporate"), s => Assert.Equal(100, s.Value));

        var d = Preset("Corporate");
        d.Elements[0].LineBreaks = 1;
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        Assert.Same(tall, LowerThirdLayouts.For(d, LowerThirdShape.Tall));
        Assert.Equal((d.Width, d.Height, d.Anchor, d.MarginX, d.MarginY), (tall.Width, tall.Height, tall.Anchor, tall.MarginX, tall.MarginY));
        Assert.Equal(d.Elements.Count, tall.Places.Count);
        foreach (var e in d.Elements) Assert.Equal(Numbers(e), Numbers(LowerThirdLayouts.OwnPlaceOf(tall, e)!));

        Assert.Null(LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall));       // it has one
        Assert.Null(LowerThirdDesigner.AddLayout(d, LowerThirdShape.Wide));       // that is the design itself
        Assert.Single(d.Layouts!);

        d.ScalePct = 50;                                                          // fits as it is: nobody's scale is raised
        Assert.Equal(50, LowerThirdDesigner.AddLayout(d, LowerThirdShape.Square)!.ScalePct);
    }

    private static (double, double, double, double, double, LowerThirdAlign, int) Numbers(ILowerThirdPlace p) => (p.X, p.Y, p.W, p.H, p.FontSizePx, p.Align, p.LineBreaks);

    [Fact]
    public void CopyFromTakesEveryNumberAndTheTwoPartAgain()
    {
        var d = Preset("Corporate");
        var name = d.Elements.First(e => e.TextKind == LowerThirdTextKind.Name);
        Assert.False(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Wide, LowerThirdShape.Tall));      // nothing to copy into
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        Assert.False(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Square, LowerThirdShape.Tall));    // nothing to copy from
        Assert.False(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Tall, LowerThirdShape.Tall));
        Assert.False(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Tall, LowerThirdShape.Wide));      // the main one is nobody's copy
        tall.Width = 700;
        tall.Anchor = Anchor9.TopCenter;
        LowerThirdLayouts.OwnPlaceOf(tall, name)!.X = 5;
        LowerThirdLayouts.OwnPlaceOf(tall, name)!.LineBreaks = 2;

        var square = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Square)!;
        Assert.True(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Tall, LowerThirdShape.Square));
        Assert.Equal((700.0, Anchor9.TopCenter), (square.Width, square.Anchor));
        Assert.Equal(Numbers(LowerThirdLayouts.OwnPlaceOf(tall, name)!), Numbers(LowerThirdLayouts.OwnPlaceOf(square, name)!));
        square.Width = 650;
        Assert.Equal(700, tall.Width);

        Assert.True(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Wide, LowerThirdShape.Tall));
        Assert.Equal((1100.0, Anchor9.BottomLeft, 93.0), (tall.Width, tall.Anchor, tall.ScalePct));
        Assert.Equal(Numbers(name), Numbers(LowerThirdLayouts.OwnPlaceOf(tall, name)!));
        Assert.Equal(d.Elements.Count, tall.Places.Count);

        // an element with no place in either: the copy gives it one, with the numbers it was drawn with
        tall.Places.Clear();
        Assert.True(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Wide, LowerThirdShape.Tall));
        Assert.Equal(d.Elements.Select(e => e.Id), tall.Places.Select(p => p.ElementId));
    }

    [Fact]
    public void ACopyOfADesignKeepsItsPlacesUnderTheNewIds()
    {
        var state = new ShowState();
        var designer = new LowerThirdDesigner(state.LowerThirds);
        var d = designer.New("Corporate");
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        for (var i = 0; i < d.Elements.Count; i++) tall.Places[i].X = 1000 + i;
        foreach (var copy in new[] { d.Clone(), designer.Duplicate(d), designer.Adopt(d, "file") })
        {
            var layout = LowerThirdLayouts.For(copy, LowerThirdShape.Tall)!;
            for (var i = 0; i < copy.Elements.Count; i++)
            {
                Assert.NotEqual(d.Elements[i].Id, copy.Elements[i].Id);
                Assert.Equal(1000 + i, LowerThirdLayouts.PlaceOf(layout, copy.Elements[i]).X);
            }
            Assert.All(layout.Places, p => Assert.DoesNotContain(d.Elements, e => e.Id == p.ElementId));
        }
        Assert.Equal(1000, LowerThirdLayouts.PlaceOf(tall, d.Elements[0]).X);     // and the first keeps its own
        Assert.Equal(d.Elements[0].Id, d.Clone(newId: false).Layouts![0].Places[0].ElementId);
    }

    [Fact]
    public void AnElementComesIntoEveryLayoutInsideItsBoxAndGoesOutOfThemAll()
    {
        var d = Preset();
        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        var square = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Square)!;
        tall.Width = 420;
        tall.Height = 50;
        var bar = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Bar);
        Assert.Equal((d.Width, d.Height), (bar.W, bar.H));
        var narrow = LowerThirdLayouts.OwnPlaceOf(tall, bar)!;
        Assert.Equal((0.0, 0.0, 420.0, 50.0), (narrow.X, narrow.Y, narrow.W, narrow.H));
        Assert.Equal(d.Width, LowerThirdLayouts.OwnPlaceOf(square, bar)!.W);
        LowerThirdDesigner.RemoveElement(d, bar);
        Assert.Null(LowerThirdLayouts.OwnPlaceOf(tall, bar));
        Assert.Null(LowerThirdLayouts.OwnPlaceOf(square, bar));
        Assert.Equal(d.Elements.Count, tall.Places.Count);
    }

    // ---- stored ---------------------------------------------------------------------------------------

    [Fact]
    public void AStoredShowWithoutLayoutsKeepsItsBytes()
    {
        var stored = Stored();
        var state = JsonUtil.Deserialize<ShowState>(stored)!;
        Assert.Equal(LowerThirdPresets.Names, state.LowerThirds.Designs.Select(d => d.Preset));
        Assert.Equal(stored, Lines(JsonUtil.Serialize(state)));

        // added and taken away again, it is the show it was
        foreach (var d in state.LowerThirds.Designs)
        {
            foreach (var shape in LowerThirdShapes.Extra) Assert.NotNull(LowerThirdDesigner.AddLayout(d, shape));
        }
        Assert.NotEqual(stored, Lines(JsonUtil.Serialize(state)));
        foreach (var d in state.LowerThirds.Designs)
        {
            foreach (var shape in LowerThirdShapes.Extra) Assert.True(LowerThirdDesigner.RemoveLayout(d, shape));
            Assert.Null(d.Layouts);
            Assert.False(LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall));
        }
        Assert.Equal(stored, Lines(JsonUtil.Serialize(state)));
    }

    [Fact]
    public void TheToolsReaderOpensAShowWithAndWithoutLayouts()
    {
        using var folder = TempRun.Folder("lt-layouts-");
        var file = Path.Combine(folder.Path, "show.json");
        File.WriteAllText(file, Stored());
        var show = ShowReader.Read(file, out var problem);
        Assert.Equal("", problem);
        Assert.All(show!.LowerThirds.Designs, d => Assert.Null(d.Layouts));

        LowerThirdDesigner.AddLayout(show.LowerThirds.Designs[0], LowerThirdShape.Tall)!.Width = 640;
        File.WriteAllText(file, JsonUtil.Serialize(show));
        var again = ShowReader.Read(file, out problem);
        Assert.Equal("", problem);
        Assert.Equal(640, LowerThirdLayouts.For(again!.LowerThirds.Designs[0], LowerThirdShape.Tall)!.Width);

        File.WriteAllText(file, File.ReadAllText(file).Replace("\"Places\": [", "\"Places\": [ null,", StringComparison.Ordinal));
        Assert.Null(ShowReader.Read(file, out problem));                          // a hole inside a layout is a hole in the show
        Assert.Contains("Layouts[0].Places[0]", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("null, {\"Shape\":\"Tall\",\"Width\":222,\"Places\":null}")]
    [InlineData("{\"Shape\":\"Tall\",\"Width\":222,\"Places\":[null]}")]
    public void AHoleInAFilesLayoutsIsALayoutOrAPlaceThatIsNotThere(string layouts)
    {
        LowerThirdDesign Read()
        {
            var json = JsonUtil.Serialize(Preset());
            return JsonUtil.Deserialize<LowerThirdDesign>(json[..json.LastIndexOf('}')] + ",\"Layouts\":[" + layouts + "]}")!;
        }
        var d = Read();
        var whole = layouts != "null";
        var tall = LowerThirdLayouts.On(d, 1080, 1920);
        Assert.Equal(whole ? 222 : null, tall?.Width);
        Assert.Equal(whole ? new[] { LowerThirdShape.Tall } : null, LowerThirdLayouts.ShapesOf(d));
        Assert.All(d.Elements, e => Assert.Same(e, LowerThirdLayouts.PlaceOf(tall, e)));                    // its own numbers

        var copy = d.Clone();
        Assert.Equal(tall?.Width, LowerThirdLayouts.On(copy, 1080, 1920)?.Width);

        // Every edit of the page goes on from there, and what it adds is found again.
        var added = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Bar);
        Assert.Equal(whole, tall is not null && LowerThirdLayouts.OwnPlaceOf(tall, added) is not null);
        Assert.NotNull(LowerThirdDesigner.RemoveElement(d, added));
        if (whole) Assert.True(LowerThirdDesigner.CopyLayout(d, LowerThirdShape.Wide, LowerThirdShape.Tall));
        else Assert.NotNull(LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall));
        var made = LowerThirdLayouts.For(d, LowerThirdShape.Tall)!;
        Assert.All(d.Elements, e => Assert.NotNull(LowerThirdLayouts.OwnPlaceOf(made, e)));
        Assert.True(LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall));
        Assert.Null(LowerThirdLayouts.ShapesOf(d));

        var straight = Read();
        if (whole) Assert.True(LowerThirdDesigner.CopyLayout(straight, LowerThirdShape.Wide, LowerThirdShape.Tall));   // before anything else gave it a list
    }

    [Fact]
    public void AFileMadeByHandMeansOneThingAndIsSavedAsItWas()
    {
        var d = Preset();
        var name = d.Elements.First(e => e.TextKind == LowerThirdTextKind.Name);
        var role = d.Elements.First(e => e.TextKind == LowerThirdTextKind.Role);
        d.Layouts = new ShowCollection<LowerThirdLayout>
        {
            new() { Shape = LowerThirdShape.Wide, Width = 111 },
            new() { Shape = LowerThirdShape.Tall, Width = 222, Places = { new() { ElementId = "nobody", X = 1 }, new() { ElementId = name.Id, X = 2 }, new() { ElementId = name.Id, X = 3 } } },
            new() { Shape = LowerThirdShape.Tall, Width = 333, Places = { new() { ElementId = role.Id, X = 4 } } },
        };
        var saved = JsonUtil.Serialize(d);
        var read = JsonUtil.Deserialize<LowerThirdDesign>(saved)!;
        Assert.Equal(saved, JsonUtil.Serialize(read));

        Assert.Null(LowerThirdLayouts.For(read, LowerThirdShape.Wide));                                     // the design is its wide layout
        Assert.Null(LowerThirdLayouts.On(read, 1920, 1080));
        Assert.Null(LowerThirdLayouts.On(read, 1080, 1080));
        var tall = LowerThirdLayouts.On(read, 1080, 1920)!;
        Assert.Equal(222, tall.Width);                                                                      // the first of the shape
        Assert.Equal(2, LowerThirdLayouts.PlaceOf(tall, read.Elements.First(e => e.Id == name.Id)).X);     // the first of the element
        var bare = read.Elements.First(e => e.Id == role.Id);
        Assert.Null(LowerThirdLayouts.OwnPlaceOf(tall, bare));
        Assert.Same(bare, LowerThirdLayouts.PlaceOf(tall, bare));                                           // none: its own numbers

        Assert.True(LowerThirdDesigner.RemoveLayout(read, LowerThirdShape.Tall));                           // both go, or the second would be drawn
        Assert.Null(LowerThirdLayouts.For(read, LowerThirdShape.Tall));
        Assert.Single(read.Layouts!);

        // a shape this build does not know reads as Wide, and a layout of Wide is not drawn
        var newer = JsonUtil.Deserialize<LowerThirdDesign>(saved.Replace("\"Tall\"", "\"Round\"", StringComparison.Ordinal))!;
        Assert.All(LowerThirdShapes.Extra, s => Assert.Null(LowerThirdLayouts.For(newer, s)));

        var empty = JsonUtil.Deserialize<LowerThirdDesign>("{\"Layouts\":[]}")!;
        Assert.Contains("\"Layouts\": []", JsonUtil.Serialize(empty), StringComparison.Ordinal);
        Assert.Null(LowerThirdLayouts.On(empty, 1080, 1920));
    }

    [Fact]
    public void TwoDesignsApartInALayoutAloneAreNotTheSame()
    {
        var d = Preset();
        var other = d.Clone(newId: false);
        Assert.True(LowerThirdsConfig.SameDesign(d, other));
        LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall);
        Assert.False(LowerThirdsConfig.SameDesign(d, other));
        other = d.Clone(newId: false);
        Assert.True(LowerThirdsConfig.SameDesign(d, other));
        other.Layouts![0].Places[0].Y++;
        Assert.False(LowerThirdsConfig.SameDesign(d, other));
    }

    // ---- published ---------------------------------------------------------------------------------------

    [Fact]
    public void EveryEditOfALayoutIsPublishedItsComingAndItsGoingToo()
    {
        var state = new ShowState();
        var d = new LowerThirdDesigner(state.LowerThirds).New("Clean");
        var bus = new SnapshotBus(state, () => 10);
        var changes = new ChangeTracker(state, () => { }, trackSections: true, onRuntimeOnlyChanged: () => { });
        bus.Publish(state, changes);
        LowerThirdDesign Air()
        {
            bus.Publish(state, changes);
            return bus.Current.State.LowerThirds.Designs[0];
        }

        d.Elements[0].LineBreaks = 2;
        Assert.Equal(2, Air().Elements[0].LineBreaks);
        d.Elements[0].LineBreaks = 0;                                             // left out of the JSON from here, and an edit all the same
        Assert.Equal(0, Air().Elements[0].LineBreaks);

        var tall = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        Assert.Single(Air().Layouts!);
        tall.Width = 500;                                                         // inside a layout added a moment ago
        Assert.Equal(500, Air().Layouts![0].Width);
        tall.Places[0].X = 17;
        tall.Places[0].LineBreaks = 1;
        var published = Air().Layouts![0];
        Assert.Equal((17.0, 1), (published.Places[0].X, published.Places[0].LineBreaks));

        Assert.Throws<InvalidOperationException>(() => published.Width = 1);
        Assert.Throws<InvalidOperationException>(() => published.Places[0].X = 1);
        Assert.Throws<InvalidOperationException>(() => published.Places.RemoveAt(0));
        Assert.Throws<InvalidOperationException>(() => bus.Current.State.LowerThirds.Designs[0].Layouts!.Clear());
        Assert.Throws<InvalidOperationException>(() => bus.Current.State.LowerThirds.Designs[0].Layouts = null);

        Assert.True(LowerThirdDesigner.RemoveLayout(d, LowerThirdShape.Tall));
        Assert.Null(Air().Layouts);
        d.Layouts = new ShowCollection<LowerThirdLayout>();                       // an empty list and none are two shows, and both are saved
        Assert.NotNull(Air().Layouts);
        d.Layouts = null;
        Assert.Null(Air().Layouts);
    }

    [Fact]
    public void APropertyWhoseWriteIsNotPublishedIsOneThatIsNeverSaved()
    {
        var types = new HashSet<Type>();
        void Walk(Type type)
        {
            if (type.IsGenericType) type = type.GetGenericArguments()[0];
            if (!typeof(Observable).IsAssignableFrom(type) || !types.Add(type)) return;
            foreach (var p in type.GetProperties()) Walk(p.PropertyType);
        }
        Walk(typeof(ShowState));
        Assert.Contains(typeof(LowerThirdPlace), types);

        var conditional = new List<string>();
        var written = 0;
        foreach (var type in types.Where(t => t.GetConstructor(Type.EmptyTypes) is not null))
        {
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(Settable))
            {
                foreach (var value in Others(p.PropertyType))
                {
                    var owner = Activator.CreateInstance(type)!;
                    var before = p.GetValue(owner);
                    var changes = 0;
                    _ = new ChangeTracker(owner, () => changes++, onRuntimeOnlyChanged: () => { });
                    p.SetValue(owner, value);
                    if (Equals(before, p.GetValue(owner))) continue;              // clamped to what it was, or not a value it takes: the next one
                    using var json = JsonDocument.Parse(JsonSerializer.Serialize(owner, type, JsonUtil.CloneOptions));
                    var saved = json.RootElement.TryGetProperty(p.Name, out _);
                    Assert.True(saved == !ShowProperty.IsRuntimeOnly(p), $"{type.Name}.{p.Name}: saved {saved}, runtime-only {ShowProperty.IsRuntimeOnly(p)}");
                    if (!saved) break;
                    Assert.True(changes > 0, $"{type.Name}.{p.Name} is saved, and a write to it publishes nothing");
                    changes = 0;
                    p.SetValue(owner, before);
                    Assert.True(changes > 0, $"{type.Name}.{p.Name} is saved, and putting it back publishes nothing");
                    using var back = JsonDocument.Parse(JsonSerializer.Serialize(owner, type, JsonUtil.CloneOptions));
                    if (!back.RootElement.TryGetProperty(p.Name, out _)) conditional.Add($"{type.Name}.{p.Name}");
                    written++;
                    break;
                }
            }
        }
        Assert.True(written > 500, $"{written} properties written");
        // The ones left out of the file while they hold nothing. A new one is here on purpose or it is a mistake.
        Assert.Equal(new[] { "LostPerson.HadNamesake", "LostPerson.Namesakes", "LostPerson.SheetId", "LowerThirdDesign.Layouts", "LowerThirdDesign.Origin", "LowerThirdElement.LineBreaks", "LowerThirdEntry.HereAtLoss", "LowerThirdEntry.HoldBack", "LowerThirdEntry.SheetId", "LowerThirdPlace.LineBreaks", "LowerThirdsConfig.Lost" }, conditional.Order(StringComparer.Ordinal));

        static bool Settable(PropertyInfo p)
            => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetSetMethod() is { } set
               && !set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));

        static IEnumerable<object> Others(Type type)
        {
            var plain = Nullable.GetUnderlyingType(type) ?? type;
            if (plain == typeof(string)) return new object[] { "#123456", "x7" };
            if (plain == typeof(bool)) return new object[] { true, false };
            if (plain == typeof(DateTime)) return new object[] { new DateTime(2031, 2, 3, 4, 5, 6, DateTimeKind.Utc) };
            if (plain == typeof(Guid)) return new object[] { new Guid("11111111-2222-3333-4444-555555555555") };
            if (plain == typeof(TimeSpan)) return new object[] { TimeSpan.FromSeconds(77) };
            if (plain.IsEnum) return Enum.GetValues(plain).Cast<object>();
            if (plain.IsPrimitive && plain != typeof(char)) return new[] { 1, 2, 0, 20, 100, 1000 }.Select(n => Convert.ChangeType(n, plain, System.Globalization.CultureInfo.InvariantCulture));
            if (type.GetConstructor(Type.EmptyTypes) is not null && !type.IsAbstract) return new[] { Activator.CreateInstance(type)! };
            return Array.Empty<object>();
        }
    }
}
