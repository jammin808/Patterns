using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The proof's own parts that need no browser: the data its graphic draws is the Clean design as Patterns draws it, and the
/// manifest has what the OGraf specification asks for. The run itself is by hand (tools/ograf-proof/README.md).
/// </summary>
public class OgrafProofTests
{
    private const string Rewrite = "PATTERNS_WRITE_OGRAF_PROOF";

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Key(double U, double X, double Opacity, string Ease);

    private sealed record Part(string Kind, double X, double Y, double W, double H, double CornerPx, string Color, double DelayMs, IReadOnlyList<Key> In, IReadOnlyList<Key> Out)
    {
        public string? Text { get; init; }
        public bool Bold { get; init; }
        public double FontSizePx { get; init; }
        public double LineX { get; init; }
        public double Baseline { get; init; }
        public string? Outline { get; init; }

        /// <summary>How much further right the last letter stands where each letter's width is a whole number of pixels, as in the kept data; 0 on a machine that makes them so.</summary>
        [JsonIgnore]
        public double WholePx { get; init; }
    }

    private sealed record Data(double Width, double Height, long InMs, long HoldMs, long OutMs, IReadOnlyList<Part> Elements);

    private static string Folder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Patterns.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tools", "ograf-proof");
    }

    /// <summary>
    /// The design as the export draws it for one person, in the words the graphic reads. Without <paramref name="hinted"/> the letters are
    /// read as a machine reads them that fits no letter to the pixels and gives each its own width: Windows, at these sizes.
    /// </summary>
    private static Data Clean(bool hinted = true)
    {
        var design = LowerThirdPresets.Create("Clean");
        design.PersonName = "Alex Morgan";
        design.PersonRole = "Chief Example Officer";
        design.Timed = true;
        design.HoldMs = 8000;
        var state = new ShowState();
        using var sink = new SinkState();
        var frame = Frame(state, sink);
        using var paints = new PaintCache();
        string Hex(string value)
        {
            var c = LowerThirdRenderer.ColorOf(in frame, value, SKColors.Red);
            Assert.Equal(255, c.Alpha);
            return $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        }
        static IReadOnlyList<Key> Keys(IEnumerable<LowerThirdKeyframe> keys) => keys.Select(k =>
        {
            // the graphic knows a slide and a fade, and nothing else
            Assert.Equal((0d, 1d, 0d, 1d), (k.Y, k.Scale, k.Rotate, k.Reveal));
            return new Key(k.U, k.X, k.Opacity, k.Ease.ToString());
        }).ToList();
        var parts = new List<Part>();
        foreach (var e in design.Elements)
        {
            Assert.Equal((0d, 0d, false, 1d), (e.GlowPx, e.BorderPx, e.Chaser, e.Opacity));
            if (e.ShadowPx > 0) Assert.Equal(0, LowerThirdRenderer.ColorOf(in frame, e.ShadowColor, SKColors.Red).Alpha);       // a shadow of no opacity is none
            if (e.Kind == LowerThirdElementKind.Bar)
            {
                Assert.Equal(LowerThirdFill.Solid, e.Fill);
                parts.Add(new Part("Bar", e.X, e.Y, e.W, e.H, e.CornerPx, Hex(e.FillColor), e.DelayMs, Keys(e.In), Keys(e.Out)));
                continue;
            }
            Assert.Equal((LowerThirdElementKind.Text, LowerThirdAlign.Left, false), (e.Kind, e.Align, e.Uppercase));
            var text = e.TextKind == LowerThirdTextKind.Name ? design.PersonName : design.PersonRole;
            var font = paints.FontFor(state.Brand.FontFamily, e.Bold);
            font.Size = (float)e.FontSizePx;
            if (!hinted) (font.Hinting, font.LinearMetrics) = (SKFontHinting.None, true);
            var x = e.X + Math.Min(e.W * 0.1, e.FontSizePx * 0.35);
            var baseline = e.Y + e.H / 2 - (font.Metrics.Ascent + font.Metrics.Descent) / 2;
            using var outline = font.GetTextPath(text, SKPoint.Empty);
            var stands = outline.Bounds;
            stands.Offset((float)x + 60, (float)baseline + 1080 - 60 - (float)design.Height);
            if (hinted) Near(stands, Drawn(design, e));                  // where Patterns itself puts them
            parts.Add(new Part("Text", e.X, e.Y, e.W, e.H, 0, Hex(e.TextColor), e.DelayMs, Keys(e.In), Keys(e.Out))
            {
                Text = text, Bold = e.Bold, FontSizePx = e.FontSizePx, LineX = Math.Round(x, 3), Baseline = Math.Round(baseline, 3), Outline = outline.ToSvgPathData(),
                WholePx = font.GetGlyphWidths(text)[..^1].Sum(w => Math.Round(w) - w),
            });
        }
        return new Data(design.Width, design.Height, design.InMs, design.EffectiveHoldMs, design.OutMs, parts);
    }

    private static PatternFrame Frame(ShowState state, SinkState sink)
    {
        var (snapshot, size) = (new ShowSnapshot { State = state, Version = 1 }, new SKSizeI(1920, 1080));
        var ctx = new RenderContext { ViewportSize = size, ReferenceSize = size, Time = 3, Now = new DateTime(2026, 1, 1), UtcNow = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), Sink = SinkKind.Output, SinkLabel = "x" };
        return new PatternFrame { Snapshot = snapshot, Config = new PatternConfig(), Ctx = ctx, Sink = sink, Canvas = size, Palette = Palette.Resolve(snapshot) };
    }

    /// <summary>The box of everything the renderer draws of one element, on the hold.</summary>
    private static SKRect Drawn(LowerThirdDesign design, LowerThirdElement element)
    {
        var alone = design.Clone();
        alone.Elements.Clear();
        alone.Elements.Add(element.Clone());
        var state = new ShowState();
        state.LowerThirds.Designs.Add(alone);
        using var sink = new SinkState();
        using var bitmap = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            var frame = Frame(state, sink);
            LowerThirdRenderer.Render(canvas, in frame, alone, 0, null, 3);
        }
        var box = SKRectI.Empty;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 0) box = box.IsEmpty ? SKRectI.Create(x, y, 1, 1) : SKRectI.Union(box, SKRectI.Create(x, y, 1, 1));
            }
        }
        return box;
    }

    /// <summary>A pixel for the edge of the raster, and half of one because a line of letters is drawn with its baseline on a whole pixel.</summary>
    private static void Near(SKRect a, SKRect b)
    {
        foreach (var (p, q) in new[] { (a.Left, b.Left), (a.Top, b.Top), (a.Right, b.Right), (a.Bottom, b.Bottom) }) Assert.Equal(p, q, 1.5f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheGraphicDrawsTheDesignAsPatternsHasIt(bool hinted)
    {
        var file = Path.Combine(Folder(), "clean.data.json");
        var now = Clean(hinted);
        if (hinted && Environment.GetEnvironmentVariable(Rewrite) == "1") File.WriteAllText(file, JsonSerializer.Serialize(now, Written).ReplaceLineEndings("\n") + "\n");
        var kept = JsonSerializer.Deserialize<Data>(File.ReadAllText(file))!;
        static string Numbers(Data d) => JsonSerializer.Serialize(d with { Elements = d.Elements.Select(e => e with { Outline = null, LineX = 0, Baseline = 0 }).ToList() }, Written);
        Assert.Equal(Numbers(now), Numbers(kept));
        foreach (var (a, b) in now.Elements.Zip(kept.Elements).Where(p => p.First.Kind == "Text"))
        {
            // letters come from the machine's own font reader: two machines give each the same shape to within a part of a pixel, and one
            // makes every letter's width a whole number of pixels where the other leaves it, so a line of them ends elsewhere
            Assert.Equal(a.LineX, b.LineX, 0.5);
            Assert.Equal(a.Baseline, b.Baseline, 0.5);
            using var x = SKPath.ParseSvgPathData(a.Outline);
            using var y = SKPath.ParseSvgPathData(b.Outline);
            foreach (var (p, q) in new[] { (x.Bounds.Left, y.Bounds.Left), (x.Bounds.Top, y.Bounds.Top), (x.Bounds.Right + (float)a.WholePx, y.Bounds.Right), (x.Bounds.Bottom, y.Bounds.Bottom) }) Assert.Equal(p, q, 0.5f);
        }
    }

    [Fact]
    public void TheManifestHasWhatTheSpecificationRequiresAndNothingItForbids()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder(), "clean.ograf.json")));
        var root = doc.RootElement;
        Assert.Equal("https://ograf.ebu.io/v1/specification/json-schemas/graphics/schema.json", root.GetProperty("$schema").GetString());
        foreach (var words in new[] { "id", "name", "main" }) Assert.NotEqual("", root.GetProperty(words).GetString());
        Assert.False(root.GetProperty("supportsRealTime").GetBoolean());
        Assert.True(root.GetProperty("supportsNonRealTime").GetBoolean());
        Assert.True(File.Exists(Path.Combine(Folder(), root.GetProperty("main").GetString()!)));
        Assert.True(File.Exists(Path.Combine(Folder(), root.GetProperty("v_patterns_data").GetString()!)));
        // a field of one's own is allowed only under v_
        var known = new[] { "$schema", "id", "name", "version", "description", "main", "stepCount", "supportsRealTime", "supportsNonRealTime" };
        Assert.DoesNotContain(root.EnumerateObject().Select(p => p.Name), n => !known.Contains(n, StringComparer.Ordinal) && !n.StartsWith("v_", StringComparison.Ordinal));
    }

    [Fact]
    public void TheGraphicKeepsItsInterfaceAndItsOrderWithNoBrowser()
    {
        // a machine with no Node still has the other two; the build machines have it for the module
        Process? node;
        try
        {
            node = Process.Start(new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, ArgumentList = { Path.Combine(Folder(), "step.mjs"), "--self-check" } });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.Ordinal), "the build machine has no node to run the self-check with");
            return;
        }
        using (node)
        {
            var said = node!.StandardOutput.ReadToEnd();
            Assert.True(node.WaitForExit(TimeSpan.FromMinutes(1)));
            Assert.True(node.ExitCode == 0, said);
            Assert.Equal("OK the graphic keeps its interface and its order", said.Trim());
        }
    }
}
