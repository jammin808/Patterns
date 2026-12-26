using System.Globalization;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>What one enabled output draws on: the words the wall has for it, and the size of its canvas, which for a wall is the whole span.</summary>
public readonly record struct ShapeCanvas(string Label, int Width, int Height)
{
    public LowerThirdShape Shape => LowerThirdShapes.Of(Width, Height);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Label} ({Width}x{Height})");
}

/// <summary>How one design sits on one canvas: which of its layouts it draws there, and how far its box runs past the side.</summary>
/// <param name="Own">The layout is the canvas's shape's own; a wide canvas draws the main one, which is its own.</param>
/// <param name="PastPx">The canvas's pixels the box runs past its left or its right side, 0 when it does not.</param>
public sealed record LayoutFinding(string DesignId, string Design, ShapeCanvas On, bool Own, int PastPx)
{
    public bool Past => PastPx > 0;

    /// <summary>The desk's sentence; "" when there is nothing to say: the canvas has its layout and the box is inside.</summary>
    public string Words
    {
        get
        {
            var past = string.Create(CultureInfo.InvariantCulture, $"{PastPx} px past the side");
            if (Own) return Past ? $"'{Design}' runs {past} on {On}." : "";
            return $"'{Design}' has no {LowerThirdShapes.Word(On.Shape)} layout: on {On} it draws the main one{(Past ? $", which runs {past}" : "")}.";
        }
    }

    private readonly string? _remedy;

    /// <summary>
    /// What the operator does about it, and nothing that would change nothing: a layout is added where the shape has none, and
    /// where the canvas draws its shape's own that one is edited. A wide canvas has the main one and can be given no other.
    /// </summary>
    public string Remedy
    {
        get => _remedy ?? (Own
            ? $"make the {LowerThirdShapes.Word(On.Shape)} layout narrower, or change its margin or its scale, on the Lower thirds page"
            : AddWords(On.Shape));
        init => _remedy = value;
    }

    /// <summary>How a design gets a layout for a shape.</summary>
    public static string AddWords(LowerThirdShape shape) => $"add a {LowerThirdShapes.Word(shape)} layout on the Lower thirds page";
}

/// <summary>
/// How the show's lower thirds sit on the outputs that are on: the designs the show uses as they are edited, and the design on
/// air as it is on air. They are one and the same while EDIT SAFE is off. Read from published copies; a design's name is in the
/// words and no person's is.
/// </summary>
public sealed record LayoutReport(IReadOnlyList<LayoutFinding> Show, IReadOnlyList<LayoutFinding> Air)
{
    /// <summary>How many sentences a row of the Super Check carries before it counts the rest.</summary>
    public const int Named = 3;

    public static readonly LayoutReport Empty = new(Array.Empty<LayoutFinding>(), Array.Empty<LayoutFinding>());

    /// <summary>Every sentence there is, those past the side first; the air's own is marked where the edited design has another.</summary>
    public IReadOnlyList<string> Sentences(bool pastAlone) => Said(pastAlone).Select(s => s.Words).ToList();

    /// <summary>What to do about those sentences, each once.</summary>
    public IReadOnlyList<string> Remedies(bool pastAlone) => Said(pastAlone).Select(s => s.Remedy).Distinct().ToList();

    private IEnumerable<(string Words, string Remedy)> Said(bool pastAlone)
    {
        var show = Of(Show, pastAlone);
        return Of(Air, pastAlone).Where(a => !show.Exists(s => s.Words == a.Words)).Select(a => ("on air: " + a.Words, a.Remedy)).Concat(show);
    }

    /// <summary>The first sentence of a design as it is edited, one past the side before any other; "" with none.</summary>
    public string For(string designId) => First(Show, designId);

    /// <summary>The first sentence of the design on air, as it is on air.</summary>
    public string OnAir(string designId) => First(Air, designId);

    /// <summary>What a cue's row says of a design it shows: where it runs past the side of an output that is on; "" when it does not.</summary>
    public string PastOf(string designId) => Show.FirstOrDefault(f => f.DesignId == designId && f.Past)?.Words ?? "";

    /// <summary>What a reply says after a design has gone to air, past the side of some output; "" when it is inside every one: "main layout on 1 tall output, past the side".</summary>
    public static string Reply(IEnumerable<LayoutFinding> found)
    {
        var shapes = found.Where(f => f.Past).GroupBy(f => (f.On.Shape, f.Own)).ToList();
        if (shapes.Count == 0) return "";
        return string.Join(", ", shapes.Select(g =>
            $"{(g.Key.Own && g.Key.Shape != LowerThirdShape.Wide ? LowerThirdShapes.Word(g.Key.Shape) : "main")} layout on {g.Count()} {LowerThirdShapes.Word(g.Key.Shape)} output{(g.Count() == 1 ? "" : "s")}")) + ", past the side";
    }

    private static List<(string Words, string Remedy)> Of(IReadOnlyList<LayoutFinding> found, bool pastAlone)
        => found.Where(f => f.Past || !pastAlone).OrderBy(f => f.Past ? 0 : 1).Select(f => (f.Words, f.Remedy)).Where(s => s.Words.Length > 0).ToList();

    private static string First(IReadOnlyList<LayoutFinding> found, string designId)
        => found.Where(f => f.DesignId == designId).OrderBy(f => f.Past ? 0 : 1).Select(f => f.Words).FirstOrDefault(w => w.Length > 0) ?? "";
}

/// <summary>Which layout of a design each canvas draws and whether its box is inside it: pure, from whole sizes, as the render side works it out.</summary>
public static class LowerThirdLayoutRead
{
    /// <summary>Every design on every canvas, a canvas once.</summary>
    public static IReadOnlyList<LayoutFinding> Read(IEnumerable<LowerThirdDesign> designs, IReadOnlyList<ShapeCanvas> canvases)
    {
        var found = new List<LayoutFinding>();
        var once = canvases.Distinct().ToList();
        foreach (var design in designs.DistinctBy(d => d.Id))
        {
            foreach (var on in once)
            {
                var layout = LowerThirdLayouts.On(design, on.Width, on.Height);
                found.Add(new LayoutFinding(design.Id, design.Name, on, layout is not null || on.Shape == LowerThirdShape.Wide, PastSide(design, layout, on)));
            }
        }
        return found;
    }

    /// <summary>
    /// The design on air on the air's canvases, each finding with what the desk can do about it from the design as it is
    /// edited now (null: it is not in the show any more). Where the edit has mended it, the edit is what goes on air.
    /// </summary>
    public static IReadOnlyList<LayoutFinding> ReadAir(LowerThirdDesign onAir, LowerThirdDesign? edited, IReadOnlyList<ShapeCanvas> canvases)
    {
        var air = Read(new[] { onAir }, canvases);
        if (edited is null || ReferenceEquals(edited, onAir)) return air;
        return air.Zip(Read(new[] { edited }, canvases), (a, e) => a with { Remedy = (a.Past ? e.Past : e.Words.Length > 0) ? e.Remedy : "put the edit on air with UPDATE ON AIR on the Lower thirds page" }).ToList();
    }

    /// <summary>
    /// How far the box runs past the left or the right side, in the canvas's pixels. What a layout does on the very stage it is
    /// made on was made so by eye, a bar that bleeds off both sides, and is not said of the canvases that show it alike.
    /// </summary>
    private static int PastSide(LowerThirdDesign design, LowerThirdLayout? layout, ShapeCanvas on)
    {
        var (width, height) = LowerThirdGeometry.StageOf(layout?.Shape ?? LowerThirdShape.Wide);
        var (box, made) = (LowerThirdGeometry.BoxOf(design, layout, on.Width, on.Height), LowerThirdGeometry.BoxOf(design, layout, width, height));
        var past = Past(box, on.Width);
        return past <= Past(made, width) * box.Scale / made.Scale + 0.5 ? 0 : (int)Math.Round(past);
    }

    private static double Past(LowerThirdBoxAt box, int width) => Math.Max(0, Math.Max(-box.X, (double)box.X + box.Width - width));

    /// <summary>The designs a show uses at this instant: its default, the one on or leaving, the one selected on the page, and every one a cue names.</summary>
    public static IReadOnlyList<LowerThirdDesign> InUse(ShowState state, string selectedId, DateTime utcNow)
    {
        var lowers = state.LowerThirds;
        var used = new HashSet<string>(StringComparer.Ordinal) { selectedId };
        if (lowers.DefaultDesign is { } star) used.Add(star.Id);
        if (lowers.Active is { } on && LowerThirdClock.IsLive(lowers, utcNow)) used.Add(on.Id);
        foreach (var (_, _, action) in CueStacks.AllActions(state))
        {
            if (action.Target.Length > 0 && ActionSpec.For(action.Kind).Target == TargetKind.LowerThird && lowers.Find(action.Target) is { } named) used.Add(named.Id);
        }
        return lowers.Designs.Where(d => used.Contains(d.Id)).ToList();
    }
}
