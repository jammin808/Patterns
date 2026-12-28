using System.Buffers.Binary;
using System.Collections;
using System.Globalization;
using System.Reflection;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Tests;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// Two outputs with one fingerprint are the same pictures. Every property a show can hold is changed in turn: the fingerprint
/// moves, or the property is one of the few that are listed here and the pictures are drawn and found equal. A property that is
/// added to the model is in the walk without anybody writing it down, and makes the count of its type fail by its name.
/// </summary>
[Collection("InputBus")]
public sealed class LowerThirdFingerprintTests : IDisposable
{
    private static readonly ExportSize Wide = new(320, 180), Square = new(180, 180), Tall = new(108, 192);

    /// <summary>What no picture shows; the words a design holds of its own are a person's the moment it is drawn. Each is drawn before it is believed.</summary>
    private static readonly string[] Shown = { "IsOnAir", "OnAirText", "IsInPreview", "PreviewText" };

    private static readonly Dictionary<Type, (int Count, string[] Exempt)> Walked = new()
    {
        [typeof(LowerThirdDesign)] = (27, new[] { "Id", "Name", "Preset", "Origin", "IsDefault", "PersonName", "PersonRole", "Company" }.Concat(Shown).ToArray()),
        [typeof(LowerThirdElement)] = (46, new[] { "Id", "Name", "Covered" }),
        [typeof(LowerThirdKeyframe)] = (8, Array.Empty<string>()),
        [typeof(ParticleOptions)] = (19, Array.Empty<string>()),
        [typeof(FractalOptions)] = (14, Array.Empty<string>()),
        [typeof(LowerThirdLayout)] = (8, Array.Empty<string>()),
        [typeof(LowerThirdPlace)] = (8, Array.Empty<string>()),
        [typeof(BrandKit)] = (9, Array.Empty<string>()),
        [typeof(LowerThirdEntry)] = (14, new[] { "Id", "SheetId", "HereAtLoss", "HoldBack", "Note", "NameTrouble" }.Concat(Shown).ToArray()),
        [typeof(ExportRequest)] = (13, new[] { "Folder", "Name", "DesignPlace", "Chosen", "Library" }),
    };

    /// <summary>A change that stops the export makes no picture, so none is taken for another.</summary>
    private static readonly string[] Refused = { "FractalOptions.AudioSource" };

    private readonly TempFolder _dir = TempRun.Folder("lt-fingerprint-");
    private readonly PaintCache _paints = new();
    private readonly ExportFaces _faces;

    public LowerThirdFingerprintTests() => _faces = new ExportFaces(_paints);

    public void Dispose()
    {
        _paints.Dispose();
        _dir.Dispose();
    }

    // ---- the bench ---------------------------------------------------------------------------------------

    /// <summary>A picture whose file is as long whatever its colour.</summary>
    private string Picture(string name, byte shade)
    {
        const int side = 16, head = 54;
        var bytes = new byte[head + side * side * 4];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), head);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), side);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), side);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(28), 32);
        for (var i = head; i < bytes.Length; i++) bytes[i] = (i - head) % 4 == 3 ? (byte)255 : (byte)(shade + i % 7);
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static ShowCollection<LowerThirdKeyframe> Keys() => new()
    {
        new LowerThirdKeyframe { U = 0, X = -40, Y = 6, Opacity = 0.1, Scale = 0.7, Rotate = 4, Reveal = 0.4 },
        new LowerThirdKeyframe { U = 0.5, X = 10, Opacity = 0.8, Scale = 1.1, Reveal = 0.9 },
        new LowerThirdKeyframe { U = 1 },
    };

    private static LowerThirdElement Element(LowerThirdElementKind kind, string name, double x, double y, double w, double h) => new()
    {
        Kind = kind, Name = name, X = x, Y = y, W = w, H = h, In = Keys(), Out = Keys(), DelayMs = 40, Opacity = 0.9,
        Fill = LowerThirdFill.Gradient, FillColor = "#204060", FillColor2 = "#90A0B0", CornerPx = 6, BorderPx = 3, BorderColor = "#FFFFFF",
        ShadowPx = 5, ShadowColor = "#80000000", ShadowDx = 3, ShadowDy = 4, GlowPx = 6, GlowColor = "#40FF80", Chaser = true, ChaserColor = "#FFEE00", ChaserSpeed = 0.7, ChaserLengthPct = 30,
    };

    /// <summary>A design with every kind of element and a layout for each shape.</summary>
    private LowerThirdDesign Everything()
    {
        var d = new LowerThirdDesign { Name = "All", InMs = 200, OutMs = 200, HoldMs = 400, Timed = true, Width = 900, Height = 300, DateText = "24 December", TimeText = "19:30" };
        d.Elements.Add(Element(LowerThirdElementKind.Bar, "Plate", 0, 0, 900, 300));
        var name = Element(LowerThirdElementKind.Text, "Who", 200, 20, 380, 120);
        (name.TextKind, name.FontSizePx, name.LineBreaks, name.Shrink, name.TextColor) = (LowerThirdTextKind.Name, 70, 1, true, "#FFF0E0");
        d.Elements.Add(name);
        foreach (var (kind, y) in new[] { (LowerThirdTextKind.Role, 150.0), (LowerThirdTextKind.Company, 190.0), (LowerThirdTextKind.DateAndTime, 230.0) })
        {
            var line = Element(LowerThirdElementKind.Text, kind.ToString(), 200, y, 380, 38);
            (line.TextKind, line.FontSizePx, line.Fill, line.Chaser) = (kind, 28, LowerThirdFill.None, false);
            d.Elements.Add(line);
        }
        var face = Element(LowerThirdElementKind.Image, "Photo", 20, 20, 160, 160);
        face.Path = Picture("own.bmp", 90);
        d.Elements.Add(face);
        d.Elements.Add(Element(LowerThirdElementKind.Logo, "Mark", 600, 20, 100, 60));
        var still = Element(LowerThirdElementKind.Media, "Still", 720, 20, 100, 60);
        still.Path = Picture("still.bmp", 140);
        d.Elements.Add(still);
        var sparks = Element(LowerThirdElementKind.Particles, "Sparks", 600, 100, 140, 180);
        (sparks.Particles.Count, sparks.Particles.Shape, sparks.Particles.Wobble, sparks.Particles.RotationSpeed) = (60, ParticleShape.Logo, 0.3, 0.4);
        d.Elements.Add(sparks);
        d.Elements.Add(Element(LowerThirdElementKind.Fractal, "Swirl", 750, 100, 140, 180));
        d.Layouts = new ShowCollection<LowerThirdLayout>();
        foreach (var shape in LowerThirdShapes.Extra)
        {
            var layout = new LowerThirdLayout { Shape = shape, Width = 940, Height = 420, MarginX = 30, MarginY = 50, ScalePct = 90, Anchor = Anchor9.BottomCenter };
            foreach (var e in d.Elements) layout.Places.Add(new LowerThirdPlace { ElementId = e.Id, X = e.X + 10, Y = e.Y + 20, W = e.W, H = e.H, FontSizePx = e.FontSizePx * 1.1, Align = e.Align, LineBreaks = e.LineBreaks });
            d.Layouts.Add(layout);
        }
        return d;
    }

    private ExportRequest Ask(LowerThirdDesign design) => new()
    {
        Design = design,
        Brand = new BrandKit { CompanyName = "Acme", LogoPath = Picture("logo.bmp", 200) },
        People = new[]
        {
            new LowerThirdEntry { Name = "Alex Morgan", Role = "Head of Product", Company = "Acme", Photo = Picture("face.bmp", 60), Note = "stage left", SheetId = "7" },
            new LowerThirdEntry { Name = "Sam Patel", Role = "Guest", Photo = Picture("other.bmp", 30) },
        },
        Sizes = new[] { Wide, Square, Tall },
        Folder = _dir,
        Name = "Set",
        HoldMs = 400,
    };

    /// <summary>A plan with no word against what is only asked of the disk and of the model: a text that runs out of its box is a picture too.</summary>
    private ExportPlan Plan(ExportRequest request, Func<TextAsk, IReadOnlyCollection<string>?>? faces = null, string maker = "this one")
        => ExportPlan.Of(request, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), ExportPictures.SizeOf, (_, _, _, _) => new EdgeVerdict("", false)) { Faces = faces ?? _faces.Of, Maker = maker });

    private static string Refusals(ExportPlan plan) => string.Join("; ", plan.Refusals.Select(r => r.Words));

    private static string[] PrintsOf(ExportPlan plan, int person = 1) => plan.Outputs.Where(o => o.Person.Number == person).Select(o => o.Fingerprint).ToArray();

    /// <summary>The first person at every size on the way in, at rest and on the way out.</summary>
    private static List<string> Drawn(ExportPlan plan)
    {
        var seen = new List<string>();
        using var pictures = new ExportPictures(plan.Pictures);
        var show = new ShowSnapshot { State = new ShowState { Brand = plan.Brand }, Version = 1 };
        foreach (var size in plan.Sizes)
        {
            using var sink = new SinkState { Offline = pictures };
            using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            var canvas = new SKSizeI(size.Width, size.Height);
            foreach (var share in new[] { 0.15, 0.5, 0.9 })
            {
                var frame = plan.Still ? 0 : (long)(plan.Frames * share);
                var seconds = plan.SecondsOf(frame);
                var at = new RenderContext { ViewportSize = canvas, ReferenceSize = canvas, Time = seconds, Now = default, UtcNow = default, Frame = frame, Sink = SinkKind.Output, SinkLabel = "test" };
                var f = new PatternFrame { Snapshot = show, Config = show.State.Pattern, Ctx = at, Sink = sink, Canvas = canvas, Palette = Palette.Resolve(show) };
                surface.Canvas.Clear(SKColors.Transparent);
                LowerThirdRenderer.Render(surface.Canvas, in f, plan.People[0].Design, 0, null, seconds, plan.RunHoldMs);
                surface.Canvas.Flush();
                using var pixels = surface.PeekPixels();
                seen.Add(ExportHash.Of(pixels.GetPixelSpan()));
            }
        }
        Assert.Null(pictures.Missing);
        return seen;
    }

    // ---- the walk ----------------------------------------------------------------------------------------

    private static List<PropertyInfo> SettableOf(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();

    /// <summary>Another value for a property, by its type; false for one that holds things of its own, which are walked themselves. A type with no rule fails.</summary>
    private bool Change(object on, PropertyInfo property)
    {
        var was = property.GetValue(on);
        IEnumerable<object> others;
        switch (was)
        {
            case ParticleOptions or FractalOptions:
                return false;
            case IList list:
                Assert.True(list.Count > 0, $"{property.Name} has nothing in it to change");
                list.RemoveAt(list.Count - 1);
                return true;
            case bool b:
                others = new object[] { !b };
                break;
            case null when property.PropertyType == typeof(int?):
                others = new object[] { 1 };
                break;
            case null when property.PropertyType == typeof(TitleOrigin):
                others = new object[] { new TitleOrigin { Package = "Opening", Release = 2 } };
                break;
            case null when property.PropertyType == typeof(CoveredPicture):
                others = new object[] { new CoveredPicture("somebody.png", "crest.png") };     // left behind by a photograph that is not there any more
                break;
            case int n:
                others = new object[] { n + 7, n - 7, n + 1, n - 1 };
                break;
            case double x:
                others = new object[] { x * 0.75, x + 0.4, x - 0.4, x + 3 };
                break;
            case Enum e:
                others = Enum.GetValues(e.GetType()).Cast<object>().Where(v => !v.Equals(e));
                break;
            case string s when property.Name is "Path" or "LogoPath" or "Photo":
                others = new object[] { Picture("changed.bmp", 230) };
                break;
            case string s when property.Name.EndsWith("Color", StringComparison.Ordinal) || property.Name == "FillColor2":
                others = new object[] { "#13579B" };
                break;
            case string s when property.Name == "ColorsCsv":
                others = new object[] { "#13579B,#B97531" };
                break;
            case string s:
                others = new object[] { s + "x" };
                break;
            default:
                Assert.Fail($"{on.GetType().Name}.{property.Name} is of a type this test has no other value for: {property.PropertyType.Name}. Give it one");
                return false;
        }
        foreach (var other in others)
        {
            property.SetValue(on, other);
            if (!Equals(property.GetValue(on), was)) return true;
        }
        Assert.Fail($"{on.GetType().Name}.{property.Name} takes no other value than {was}");
        return false;
    }

    /// <summary>Where in a request of <see cref="Everything"/> a thing of a type is, that shows what the property is of.</summary>
    private static object At(ExportRequest ask, Type type, string property)
    {
        LowerThirdElement Of(LowerThirdElementKind kind) => ask.Design.Elements.First(e => e.Kind == kind);
        if (type == typeof(LowerThirdDesign)) return ask.Design;
        if (type == typeof(LowerThirdElement)) return Of(property == "Path" ? LowerThirdElementKind.Media : LowerThirdElementKind.Text);
        if (type == typeof(LowerThirdKeyframe)) return Of(LowerThirdElementKind.Text).In[1];
        if (type == typeof(ParticleOptions)) return Of(LowerThirdElementKind.Particles).Particles;
        if (type == typeof(FractalOptions)) return Of(LowerThirdElementKind.Fractal).Fractal;
        if (type == typeof(LowerThirdLayout)) return ask.Design.Layouts![1];
        if (type == typeof(LowerThirdPlace)) return ask.Design.Layouts![1].Places[1];
        if (type == typeof(BrandKit)) return ask.Brand;
        if (type == typeof(LowerThirdEntry)) return ask.People[0];
        throw new ArgumentOutOfRangeException(nameof(type));
    }

    private ExportRequest Changed(ExportRequest ask, string property)
    {
        var still = ask with { Still = true };
        return property switch
        {
            "Folder" => ask with { Folder = Path.Combine(_dir, "elsewhere") },
            "Name" => ask with { Name = "Another" },
            "DesignPlace" => ask with { DesignPlace = 5 },
            "Chosen" => ask with { Chosen = new[] { 1 } },
            "Library" => ask with { Library = new[] { new LowerThirdEntry { Name = "Robin Hart" } } },
            "Rate" => ask with { Rate = ExportRate.All.First(r => r != ask.Rate) },
            "Still" => still,
            "AtFrame" => still with { AtFrame = 3 },
            "HoldMs" => ask with { HoldMs = 500 },
            "Sizes" => ask with { Sizes = new ExportSize[] { new(322, 180), new(182, 182), new(110, 192) } },
            "Design" => ask with { Design = Without(ask.Design) },
            "Brand" => ask with { Brand = new BrandKit() },
            "People" => ask with { People = ask.People.Reverse().ToList() },
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "a request has a property this test has no other value for: give it one"),
        };
    }

    private static LowerThirdDesign Without(LowerThirdDesign design)
    {
        var other = design.Clone(newId: false);
        other.Elements.RemoveAt(0);
        return other;
    }

    public static TheoryData<string> Types()
    {
        var data = new TheoryData<string>();
        foreach (var type in Walked.Keys) data.Add(type.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void EveryPropertyMovesTheFingerprintOrIsListedAndMovesNoPicture(string name)
    {
        var (type, (count, exempt)) = Walked.Single(w => w.Key.Name == name);
        var properties = SettableOf(type);
        var wrong = new List<string>();
        foreach (var property in properties)
        {
            var ask = Ask(Everything());
            var before = Plan(ask.Copy());
            Assert.True(before.Ready, Refusals(before));
            if (type == typeof(ExportRequest)) ask = Changed(ask, property.Name);
            else
            {
                var at = At(ask, type, property.Name);
                var id = (at as LowerThirdElement)?.Id;
                if (!Change(at, property)) continue;
                // a place is an element's by its id: the two are given another together, as every copy of a design does
                if (property.Name == "Id" && at is LowerThirdElement e)
                {
                    foreach (var place in ask.Design.Layouts!.SelectMany(l => l.Places).Where(p => p.ElementId == id)) place.ElementId = e.Id;
                }
            }
            var after = Plan(ask.Copy());
            var called = $"{name}.{property.Name}";
            if (Refused.Contains(called))
            {
                Assert.False(after.Ready, called);
                Assert.All(after.Outputs, o => Assert.Equal("", o.Fingerprint));
                continue;
            }
            Assert.True(after.Ready, $"{called}: {Refusals(after)}");
            Assert.All(PrintsOf(before).Concat(PrintsOf(after)), print => Assert.True(ExportHash.Is(print), called));
            var same = PrintsOf(before).SequenceEqual(PrintsOf(after));
            if (exempt.Contains(property.Name))
            {
                if (!same) wrong.Add($"{called} is listed as nothing a picture shows, and moves the fingerprint");
                if (!Drawn(before).SequenceEqual(Drawn(after))) wrong.Add($"{called} is listed as nothing a picture shows, and moves the picture");
            }
            else if (same) wrong.Add($"{called} moves no fingerprint: another picture would be taken for this one");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(count == properties.Count, $"{name} has {properties.Count} properties that can be set, and this list says {count}: {string.Join(", ", properties.Select(p => p.Name))}");
    }

    public static TheoryData<string> Presets()
    {
        var data = new TheoryData<string>();
        foreach (var name in LowerThirdPresets.Names) data.Add(name);
        data.Add("");
        return data;
    }

    /// <summary>The other way round: where the fingerprints are the same, so are the pictures.</summary>
    [Theory]
    [MemberData(nameof(Presets))]
    public void WhereNoFingerprintMovesNoPictureDoes(string preset)
    {
        LowerThirdDesign Fresh()
        {
            if (preset.Length == 0) return Everything();
            var d = LowerThirdPresets.Create(preset);
            foreach (var e in d.Elements)
            {
                if (e.Kind == LowerThirdElementKind.Image) e.Path = Picture("own.bmp", 90);
                if (e.Kind == LowerThirdElementKind.Text && e.TextKind is LowerThirdTextKind.Date or LowerThirdTextKind.Time or LowerThirdTextKind.DateAndTime) (d.DateText, d.TimeText) = ("24 December", "19:30");
            }
            return d;
        }

        var before = Plan(Ask(Fresh()));
        Assert.True(before.Ready, Refusals(before));
        var drawn = Drawn(before);
        var prints = PrintsOf(before);
        Assert.Equal(prints, PrintsOf(Plan(Ask(Fresh()))));                                     // an id is another in each, and nothing else is
        var kinds = before.People[0].Design.Elements.Select((e, i) => (e.Kind, Place: i)).GroupBy(e => e.Kind).Select(g => g.First().Place).ToList();
        foreach (var place in kinds.Prepend(-1))
        {
            foreach (var property in SettableOf(place < 0 ? typeof(LowerThirdDesign) : typeof(LowerThirdElement)))
            {
                var ask = Ask(Fresh());
                if (property.GetValue(place < 0 ? ask.Design : ask.Design.Elements[place]) is null or IList { Count: 0 }) continue;
                if (!Change(place < 0 ? ask.Design : ask.Design.Elements[place], property)) continue;
                var after = Plan(ask);
                if (!after.Ready || !prints.SequenceEqual(PrintsOf(after))) continue;
                Assert.True(drawn.SequenceEqual(Drawn(after)), $"{preset}: {property.Name} of element {place} moves the picture and not the fingerprint");
            }
        }
    }

    // ---- what no model holds --------------------------------------------------------------------------------

    [Fact]
    public void AnotherFileUnderTheSamePathIsAnotherPicture()
    {
        var ask = Ask(Everything());
        var sizes = new ExportPictureSizes();
        var plan = LowerThirdExport.Plan(ask, sizes, look: true);
        Assert.True(plan.Ready, Refusals(plan));
        foreach (var (path, only) in new[] { (ask.People[0].Photo, true), (ask.Design.Elements.First(e => e.Kind == LowerThirdElementKind.Media).Path, false), (ask.Brand.LogoPath, false) })
        {
            var file = FileMark.Of(path);
            var was = File.ReadAllBytes(path);
            Picture(Path.GetFileName(path), 111);
            File.SetLastWriteTimeUtc(path, file.Written);
            Assert.Equal(file, FileMark.Of(path));                                              // as long as it was, and as old
            var after = LowerThirdExport.Plan(ask, sizes);
            Assert.All(PrintsOf(plan).Zip(PrintsOf(after)), p => Assert.NotEqual(p.First, p.Second));
            Assert.Equal(only, PrintsOf(plan, 2).SequenceEqual(PrintsOf(after, 2)));
            // a look goes by the length and the time, and says so: a run never does
            Assert.Equal(PrintsOf(plan), PrintsOf(LowerThirdExport.Plan(ask, sizes, look: true)));
            File.WriteAllBytes(path, was);
            File.SetLastWriteTimeUtc(path, file.Written);
        }
    }

    [Fact]
    public void AFontIsItsFileAndNotItsName()
    {
        var chinese = Typeface("NotoSansSC-Test.otf");
        string[] With(FontBook book, string name)
        {
            using var paints = new PaintCache(book);
            var ask = Ask(Everything());
            ask.Brand.FontFamily = "House";
            ask.People[0].Name = name;
            return PrintsOf(Plan(ask, new ExportFaces(paints).Of));
        }

        static FontBook Book(SKTypeface house, SKTypeface? borrowed = null) => new((family, _) => family == "House" ? house : null, (cp, _, _) => borrowed?.ContainsGlyph(cp) == true ? borrowed : null, () => Array.Empty<string>());

        // the same name, and another font behind it
        var one = With(Book(Typefaces.Regular), "Alex");
        Assert.Equal(one, With(Book(Typefaces.Regular), "Alex"));
        Assert.All(one.Zip(With(Book(chinese), "Alex")), p => Assert.NotEqual(p.First, p.Second));
        // another issue of the font, that calls itself the same
        var reissued = Reissued();
        Assert.Equal((Typefaces.Regular.FamilyName, Typefaces.Regular.FontWeight), (reissued.FamilyName, reissued.FontWeight));
        Assert.All(one.Zip(With(Book(reissued), "Alex")), p => Assert.NotEqual(p.First, p.Second));
        // a letter borrowed from the machine, and a machine that has not got the font any more
        var lent = With(Book(Typefaces.Regular, chinese), "王小明");
        Assert.Equal(lent, With(Book(Typefaces.Regular, chinese), "王小明"));
        Assert.All(lent.Zip(With(Book(Typefaces.Regular), "王小明")), p => Assert.NotEqual(p.First, p.Second));
    }

    [Fact]
    public void AnotherMakerIsAnotherSetAndNobodyToTellIsNoFingerprint()
    {
        var ask = Ask(Everything());
        var one = PrintsOf(Plan(ask));
        Assert.All(one.Zip(PrintsOf(Plan(ask, maker: "that one"))), p => Assert.NotEqual(p.First, p.Second));
        Assert.All(Plan(ask, maker: "").Outputs, o => Assert.Null(o.Parts));
        Assert.All(Plan(ask, _ => null).Outputs, o => Assert.Null(o.Parts));
        // the ids of the two modules of ours, of the two that draw, the runtime, the system with its build, the processor
        var here = ExportMaker.Here.Split('\n');
        Assert.Equal(7, here.Length);
        Assert.All(here, Assert.NotEmpty);
        Assert.Contains(typeof(ExportPlan).Module.ModuleVersionId.ToString("N"), here);
        Assert.Contains(typeof(LowerThirdExport).Module.ModuleVersionId.ToString("N"), here);
        Assert.Contains(Environment.OSVersion.ToString(), here);
        Assert.DoesNotContain(Environment.MachineName, ExportMaker.Here, StringComparison.OrdinalIgnoreCase);
    }

    // ---- the layouts, the place of the show, and who is told ----------------------------------------------------

    [Fact]
    public void ALayoutCountsWhereItIsDrawnAndNowhereElse()
    {
        bool[] Moved(Action<LowerThirdDesign> edit, bool layouts = true)
        {
            var ask = Ask(Everything());
            if (!layouts) ask.Design.Layouts = null;
            var before = PrintsOf(Plan(ask));
            edit(ask.Design);
            return before.Zip(PrintsOf(Plan(ask)), (a, b) => a != b).ToArray();
        }

        LowerThirdLayout Of(LowerThirdDesign d, LowerThirdShape shape) => LowerThirdLayouts.For(d, shape)!;
        // wide, square, tall
        Assert.Equal(new[] { false, false, true }, Moved(d => Of(d, LowerThirdShape.Tall).Width -= 20));
        Assert.Equal(new[] { false, false, true }, Moved(d => Of(d, LowerThirdShape.Tall).Places[2].X += 5));
        Assert.Equal(new[] { false, true, false }, Moved(d => Of(d, LowerThirdShape.Square).Places[1].LineBreaks = 2));
        Assert.Equal(new[] { true, false, false }, Moved(d => d.Width -= 20));
        Assert.Equal(new[] { true, false, false }, Moved(d => d.Elements[1].X += 5));
        // where a design has no layout for a shape its own numbers are drawn there too
        Assert.Equal(new[] { true, true, true }, Moved(d => d.Elements[1].X += 5, layouts: false));
        Assert.Equal(new[] { true, true, false }, Moved(d =>
        {
            Of(d, LowerThirdShape.Square).Places.RemoveAt(1);
            d.Elements[1].X += 5;
        }));
        // what is no number of a place is every layout's
        Assert.Equal(new[] { true, true, true }, Moved(d => d.Elements[1].TextColor = "#112233"));
    }

    [Fact]
    public void TheSameShowInAnotherFolderIsTheSamePictures()
    {
        var ask = Ask(Everything());
        var there = Path.Combine(_dir, "moved", "show");
        Directory.CreateDirectory(there);
        string Moved(string path)
        {
            var to = Path.Combine(there, Path.GetFileName(path));
            File.Copy(path, to, overwrite: true);
            File.SetLastWriteTimeUtc(to, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return to;
        }

        var other = ask.Copy() with { Folder = there };
        foreach (var e in other.Design.Elements.Where(e => e.Path.Length > 0)) e.Path = Moved(e.Path);
        foreach (var p in other.People) p.Photo = Moved(p.Photo);
        other.Brand.LogoPath = Moved(other.Brand.LogoPath);
        Assert.Equal(Plan(ask).Outputs.Select(o => (o.Folder, o.Fingerprint)), Plan(other).Outputs.Select(o => (o.Folder, o.Fingerprint)));
    }

    [Fact]
    public void WhoAPhotographGoesToIsInThePictures()
    {
        // an element's name shows nowhere, but the photograph goes to the image that is called one
        var design = Everything();
        var second = Element(LowerThirdElementKind.Image, "Backdrop", 300, 200, 90, 90);
        second.Path = Picture("backdrop.bmp", 20);
        design.Elements.Add(second);
        var ask = Ask(design);
        var before = Plan(ask.Copy());
        design.Elements.First(e => e.Name == "Photo").Name = "Left";
        second.Name = "Photo";
        var after = Plan(ask.Copy());
        Assert.NotEqual(Drawn(before), Drawn(after));
        Assert.All(PrintsOf(before).Zip(PrintsOf(after)), p => Assert.NotEqual(p.First, p.Second));
    }

    [Fact]
    public void TheDesignIsCountedOnceForEverybody()
    {
        var plan = Plan(Ask(Everything()));
        foreach (var person in plan.People)
        {
            foreach (var size in plan.Sizes)
            {
                // filled for one of them or for nobody, it is the same design: their words and their face are counted beside it
                Assert.Equal(Plan(Ask(person.Design) with { Name = "Filled" }).Outputs.First(o => o.Size == size).Parts!.Design, plan.Outputs.First(o => o.Size == size).Parts!.Design);
            }
        }
        Assert.Equal(3, plan.Outputs.Select(o => o.Parts!.Design).Distinct().Count());
        Assert.Equal(6, plan.Outputs.Select(o => o.Fingerprint).Distinct().Count());
        Assert.Equal(new[] { "id-7/320x180", "id-7/180x180", "id-7/108x192", "p0002/320x180", "p0002/180x180", "p0002/108x192" }, plan.Outputs.Select(o => o.Folder));
    }

    /// <summary>The bundled font with one byte more at its end: its names, its letters and its measures are the same.</summary>
    private static SKTypeface Reissued()
    {
        using var stream = Typefaces.Regular.OpenStream();
        var bytes = new byte[stream.Length + 1];
        Assert.Equal(bytes.Length - 1, stream.Read(bytes, bytes.Length - 1));
        using var data = SKData.CreateCopy(bytes);
        return SKTypeface.FromData(data);
    }

    private static SKTypeface Typeface(string name)
    {
        using var stream = typeof(LowerThirdFingerprintTests).Assembly.GetManifestResourceStream(name)!;
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data);
    }
}
