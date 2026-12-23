using System.Text.RegularExpressions;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Tests;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The words anybody may write — a name, a message, a label — are drawn by one helper, as a line the
/// sink keeps. The picture is the one the canvas draws from the string itself, to the last pixel, and
/// a line that stands still adds nothing to a frame.
/// </summary>
public class LatinTextFenceTests
{
    private const int W = 1500, H = 260;

    private static readonly string[] Texts =
    {
        "Anna Lindqvist", "AVATAR To. fi ffl", "0123456789 11:47:10", "Zoë Łukasz Çağrı", "Nguyễn Văn Đức", "Žižek Dvořák",
        "Мария Иванова", "Ελένη Παπαδοπούλου", "-> 3x4 (A) 10:30 +", new('a', 78), " x ",
    };

    private static readonly float[] Sizes = { 16, 24.4f, 37.5f, 54, 61, 90, 140 };

    private static readonly SKTextAlign[] Aligns = { SKTextAlign.Left, SKTextAlign.Center, SKTextAlign.Right };

    public static TheoryData<string> Looks => new() { "plain", "shadow", "glow", "alpha", "scaled", "rotated" };

    [Theory]
    [MemberData(nameof(Looks))]
    public void ALineIsThePictureTheStringDraws(string look)
    {
        using var pc = new PaintCache();
        using var paint = PaintFor(look);
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var asString = SKSurface.Create(info);
        using var asLine = SKSurface.Create(info);
        var differing = 0;
        var lit = 0;
        var compared = 0;
        var first = "";
        foreach (var text in Texts)
        {
            foreach (var font in new[] { pc.FontRegular, pc.FontBold })
            {
                foreach (var size in Sizes)
                {
                    font.Size = size;
                    foreach (var align in Aligns)
                    {
                        // A place between two pixels, so the glyphs' sub-pixel positions are held too.
                        var x = align switch { SKTextAlign.Center => W * 0.5f + 0.3f, SKTextAlign.Right => W - 60.6f, _ => 60.3f };
                        const float y = H * 0.6f + 0.2f;
                        Prepare(asString.Canvas, look);
                        asString.Canvas.DrawText(text, x, y, align, font, paint);
                        asString.Canvas.Restore();
                        Prepare(asLine.Canvas, look);
                        pc.DrawLine(asLine.Canvas, pc.Line(text, font), x, y, align, paint);
                        asLine.Canvas.Restore();

                        var (off, on) = Differing(asString, asLine);
                        compared++;
                        if (on) lit++;
                        if (off > 0 && first.Length == 0) first = $"\"{text}\" at {size} {align} {look}: {off} pixels";
                        differing += off;
                    }
                }
            }
        }
        Assert.Equal("", first);
        Assert.Equal(0, differing);
        Assert.Equal(Texts.Length * 2 * Sizes.Length * Aligns.Length, compared);
        Assert.Equal(compared, lit);
    }

    private static SKPaint PaintFor(string look)
    {
        var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0xF0, 0xE0, 0x40) };
        switch (look)
        {
            case "shadow":
                paint.Color = new SKColor(0, 0, 0, 0xA0);
                paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4);
                break;
            case "glow":
                paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8);
                break;
            case "alpha":
                paint.Color = paint.Color.WithAlpha(120);
                break;
        }
        return paint;
    }

    private static void Prepare(SKCanvas c, string look)
    {
        c.Clear(new SKColor(0x20, 0x40, 0x60));
        c.Save();
        if (look == "scaled") c.Scale(0.7f, 0.7f, W / 2f, H / 2f);
        if (look == "rotated") c.RotateDegrees(7, W / 2f, H / 2f);
    }

    /// <summary>The pixels the two pictures differ in, and whether the first has anything on its ground.</summary>
    private static (int Differing, bool Lit) Differing(SKSurface a, SKSurface b)
    {
        using var pa = a.PeekPixels();
        using var pb = b.PeekPixels();
        var first = pa.GetPixelSpan<uint>();
        var second = pb.GetPixelSpan<uint>();
        var lit = first.IndexOfAnyExcept(first[0]) >= 0;
        if (first.SequenceEqual(second)) return (0, lit);
        var differing = 0;
        for (var i = 0; i < first.Length; i++)
        {
            if (first[i] != second[i]) differing++;
        }
        return (differing, lit);
    }

    [Fact]
    public void ALineDrawnUnderManyScalesIsStillThePictureTheStringDraws()
    {
        using var pc = new PaintCache();
        using var paint = PaintFor("plain");
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var asString = SKSurface.Create(info);
        using var asLine = SKSurface.Create(info);
        var font = pc.FontBold;
        font.Size = 90;
        // In past the size it rests at, back to it, a turn, and out: what a title that pops and spins does.
        foreach (var (scale, turn) in new[] { (0.2f, 0f), (1f, 0f), (4.5f, 0f), (1f, 0f), (1f, 7f), (4.5f, 7f), (1f, 0f), (0.2f, 0f) })
        {
            foreach (var surface in new[] { asString, asLine })
            {
                var c = surface.Canvas;
                c.Clear(new SKColor(0x20, 0x40, 0x60));
                c.Save();
                c.Scale(scale, scale, W / 2f, H / 2f);
                c.RotateDegrees(turn, W / 2f, H / 2f);
                if (ReferenceEquals(surface, asString)) c.DrawText("Anna Žižek", W / 2f, H * 0.6f, SKTextAlign.Center, font, paint);
                else pc.DrawLine(c, pc.Line("Anna Žižek", font), W / 2f, H * 0.6f, SKTextAlign.Center, paint);
                c.Restore();
            }
            Assert.Equal((0, true), Differing(asString, asLine));
        }
    }

    /// <summary>
    /// A GPU canvas keeps what it built for a blob and may draw it again at another size, which no
    /// raster surface shows; so the blob itself is held: one scale and turn each.
    /// </summary>
    [Fact]
    public void ABlobIsDrawnUnderOneScaleAndTurnOnly()
    {
        using var pc = new PaintCache();
        using var paint = PaintFor("plain");
        using var surface = SKSurface.Create(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        var font = pc.FontBold;
        font.Size = 90;
        var line = pc.Line("Anna Žižek", font);
        var box = line.Blob.Bounds;

        SKTextBlob Drawn(float scale, float turn, float x)
        {
            c.Save();
            c.Translate(x, 0);
            c.Scale(scale);
            c.RotateDegrees(turn);
            pc.DrawLine(c, line, 0, H / 2f, SKTextAlign.Left, paint);
            c.Restore();
            return line.Blob;
        }

        var resting = Drawn(1, 0, 0);
        Assert.Same(resting, Drawn(1, 0, 0));
        Assert.Same(resting, Drawn(1, 0, 40.3f));

        // The size the shared font is left at by whoever drew last is not the line's.
        font.Size = 12;
        var larger = Drawn(1.02f, 0, 0);
        Assert.NotSame(resting, larger);
        Assert.Equal(12, font.Size);
        Assert.Equal(box, larger.Bounds);
        Assert.Same(larger, Drawn(1.02f, 0, 7));
        Assert.Equal(IntPtr.Zero, resting.Handle);

        var turned = Drawn(1.02f, 7, 0);
        Assert.NotSame(larger, turned);
        Assert.NotSame(turned, Drawn(1, 0, 0));
        font.Size = 90;
        Assert.Same(line, pc.Line("Anna Žižek", font));
    }

    [Fact]
    public void AnEmptyTextIsALineOfNoWidth()
    {
        using var pc = new PaintCache();
        Assert.Equal(0, pc.Line("", pc.FontRegular).Width);
        Assert.True(pc.Line(" ", pc.FontRegular).Width > 0);
        Assert.False(pc.Line("Anna", pc.FontRegular).Shaped);
        Assert.Equal("", pc.Line("Anna", pc.FontRegular).Missing);
        Assert.False(pc.Line("Anna", pc.FontRegular).Failed);
    }

    [Fact]
    public void AHeldTitleAddsNoBytes()
    {
        SameBytes(Title("", "", ""), Title("Anna Lindqvist", "Head of Research", "Northern Lights AB"));
    }

    [Fact]
    public void AStillMessageAddsNoBytes()
    {
        SameBytes(RenderTestHarness.State(), Message("Please take your seats, the evening begins in the main hall", scroll: false));
    }

    [Fact]
    public void ATickerCostsAFrameItsPlacesAndNoWordsHoweverLongItIs()
    {
        // Where the copies stand is worked out every frame, by one enumeration that costs the same for any text.
        static void Places()
        {
            for (var i = 0; i < Measured; i++)
            {
                foreach (var x in TickerMath.CopyPositions(100, 2000, 400, 1920)) Assert.True(x < 1920);
            }
        }
        Places();
        Assert.True(ThreadBytes.Allocating(Places) > 0);
        SameBytes(RenderTestHarness.State(), Message(Words(40), scroll: true), Places);
        SameBytes(RenderTestHarness.State(), Message(Words(4000), scroll: true), Places);
    }

    [Fact]
    public void ACountdownsLabelAddsNoBytes()
    {
        static ShowState Countdown(string label) => RenderTestHarness.State(s =>
        {
            s.Countdown.Enabled = true;
            s.Countdown.TargetTime = "19:00";
            s.Countdown.Label = label;
        });
        SameBytes(Countdown(""), Countdown("Doors open in the main hall"));
    }

    [Fact]
    public void AWallMapWithALabelOnEveryTileKeepsThemAll()
    {
        const int across = 20, down = 10;
        Assert.True(across * down < PaintCache.LinesKept);
        static ShowState Wall(Func<int, string> label) => RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.LedWall;
            s.Pattern.LedWall.UseCustomMap = true;
            for (var i = 0; i < across * down; i++)
            {
                s.Pattern.LedWall.CustomTiles.Add(new LedTileConfig { X = i % across * 96, Y = i / across * 108, Width = 96, Height = 108, Label = label(i) });
            }
        });
        // One label two hundred times is one line; two hundred different ones cost a held frame no more.
        SameBytes(Wall(_ => "Left 100"), Wall(i => $"Left {100 + i}"));
    }

    private static string Words(int length) => string.Concat(Enumerable.Repeat("Doors 19:00  ", length / 13 + 1))[..length].TrimEnd() + ".";

    private static ShowState Title(string name, string role, string company)
    {
        var state = RenderTestHarness.State();
        state.Brand.CompanyName = "";
        var d = new LowerThirdDesign { Name = "Held", Width = 1200, Height = 300, InMs = 0, OutMs = 0, PersonName = name, PersonRole = role, Company = company };
        d.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, X = 0, Y = 0, W = 1200, H = 120, FontSizePx = 90, Bold = true });
        d.Elements.Add(new LowerThirdElement { Name = "Role", TextKind = LowerThirdTextKind.Role, X = 0, Y = 120, W = 1200, H = 80, FontSizePx = 48, Uppercase = true, ShadowPx = 4 });
        d.Elements.Add(new LowerThirdElement { Name = "Company", TextKind = LowerThirdTextKind.Company, X = 0, Y = 200, W = 1200, H = 80, FontSizePx = 48, GlowPx = 8 });
        state.LowerThirds.Designs.Add(d);
        state.LowerThirds.Show(d, ShowClock.UtcAt(1));
        return state;
    }

    private static ShowState Message(string text, bool scroll) => RenderTestHarness.State(s =>
    {
        s.Overlays.Message.Enabled = true;
        s.Overlays.Message.Text = text;
        s.Overlays.Message.Scroll = scroll;
    });

    private const int Measured = 20;

    private const int Readings = 30;

    /// <summary>
    /// Twenty held frames of the second show allocate what twenty of the first do, and
    /// <paramref name="besides"/> where the second is known to cost that. The two are read one after the
    /// other until a pair agrees: the runtime compiles its own methods again when it likes, which moves
    /// one reading of a pair by some bytes a frame and then moves the other the same way. Words that
    /// cost a frame something cost it in every pair.
    /// </summary>
    private static void SameBytes(ShowState first, ShowState second, Action? besides = null)
    {
        using var a = new HeldShow(first);
        using var b = new HeldShow(second);
        long expected = 0, actual = -1;
        for (var i = 0; i < Readings && expected != actual; i++)
        {
            expected = a.Bytes() + (besides is null ? 0 : ThreadBytes.Allocating(besides));
            actual = b.Bytes();
        }
        Assert.Equal(expected, actual);
    }

    /// <summary>One show standing still on one sink with its caches warm.</summary>
    private sealed class HeldShow : IDisposable
    {
        private readonly PatternEngine _engine = new();
        private readonly SinkState _sink = new();
        private readonly ShowSnapshot _snap;
        private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul));

        public HeldShow(ShowState state)
        {
            _snap = new ShowSnapshot { State = state, Version = 1, Ticker = TickerLine.From(state.Overlays.Message.ScrollPxPerSec) };
            Frames(10);
        }

        public long Bytes() => ThreadBytes.Allocating(() => Frames(Measured));

        private void Frames(int n)
        {
            var ctx = new RenderContext
            {
                ViewportSize = new SKSizeI(1920, 1080), ReferenceSize = new SKSizeI(1920, 1080), Time = 3,
                Now = new DateTime(2026, 8, 29, 12, 0, 0), UtcNow = RenderTestHarness.FixedUtcNow, Sink = SinkKind.Output, SinkIndex = 1, SinkLabel = "test",
            };
            for (var i = 0; i < n; i++) _engine.Render(_surface.Canvas, _snap, in ctx, _sink);
        }

        public void Dispose()
        {
            _surface.Dispose();
            _sink.Dispose();
        }
    }

    [Fact]
    public void ALineInHandSurvivesTheNextTableOfNewOnes()
    {
        using var pc = new PaintCache();
        var font = pc.FontRegular;
        font.Size = 40;
        for (var i = 0; i < PaintCache.LinesKept / 2 + 5; i++) pc.Line($"before {i}", font);
        var held = pc.Line("Anna Lindqvist", font);
        for (var i = 0; i < PaintCache.LinesKept; i++) pc.Line($"after {i}", font);
        Assert.NotEqual(IntPtr.Zero, held.Blob.Handle);
        Assert.Same(held, pc.Line("Anna Lindqvist", font));

        // One asked for every so often is never let go, however many come and go beside it.
        for (var i = 0; i < 8 * PaintCache.LinesKept; i++)
        {
            pc.Line($"passing {i}", font);
            if (i % (PaintCache.LinesKept / 2) == 0) Assert.Same(held, pc.Line("Anna Lindqvist", font));
        }

        // One nobody asks for again is.
        for (var i = 0; i < 3 * PaintCache.LinesKept; i++) pc.Line($"later {i}", font);
        Assert.Equal(IntPtr.Zero, held.Blob.Handle);
    }

    [Fact]
    public void TheTablesAreBounded()
    {
        using var pc = new PaintCache();
        var letters = new[] { "A", "B" };
        var word = pc.SpacedWord(letters, pc.FontBold, 3);
        for (var i = 0; i < 5 * PaintCache.LinesKept; i++) pc.Line($"text {i}", pc.FontRegular);
        Assert.InRange(pc.BlobCount, PaintCache.LinesKept + 1, 2 * PaintCache.LinesKept + 1);
        // The lines turn over without the spaced word, which has a table of its own.
        Assert.Same(word.Blob, pc.SpacedWord(letters, pc.FontBold, 3).Blob);

        var first = pc.FontFor("No Such Family 0", bold: false);
        for (var i = 0; i < 100; i++) pc.FontFor($"No Such Family {i}", bold: false);
        Assert.InRange(pc.FamilyCount, PaintCache.FamiliesKept, 2 * PaintCache.FamiliesKept);
        Assert.Equal(IntPtr.Zero, first.Handle);
        // Its typeface is everybody's: the same face still draws for the one that asks next.
        Assert.True(pc.Line("Anna", pc.FontFor("No Such Family 0", bold: false)).Width > 0);
    }

    [Fact]
    public void LongTextsAreKeptByTheFewAndTurnNoShortLineOver()
    {
        using var pc = new PaintCache();
        var font = pc.FontRegular;
        var name = pc.Line("Anna Lindqvist", font);
        string Feed(int i) => $"{i} " + new string('n', PaintCache.LongText);
        var first = pc.Line(Feed(0), font);
        for (var i = 1; i <= PaintCache.LongLinesKept; i++) pc.Line(Feed(i), font);
        Assert.NotEqual(IntPtr.Zero, first.Blob.Handle);
        for (var i = 0; i < 128; i++) pc.Line(Feed(1000 + i), font);
        Assert.InRange(pc.BlobCount, PaintCache.LongLinesKept + 1, 2 * PaintCache.LongLinesKept + 1);
        Assert.Equal(IntPtr.Zero, first.Blob.Handle);
        Assert.Same(name, pc.Line("Anna Lindqvist", font));
        var held = pc.Line(Feed(5000), font);
        Assert.Same(held, pc.Line(Feed(5000), font));
    }

    /// <summary>
    /// Everything that hands a canvas words past the sink's kept lines, file by file, as the words each
    /// passes. All of it is the app's own: digits, constants, and dates and times in the invariant
    /// culture. A line added here says that nobody outside the app writes those words; anybody's go to
    /// the helper, with the paint cache.
    /// </summary>
    private static readonly string[] PastTheHelper =
    {
        "BasicPatterns.cs: $\"{label} {pct * 100:0}%\"",
        "BasicPatterns.cs: label",
        "BlendPattern.cs: $\"P{n}\"",
        "BlendPattern.cs: $\"P{n}\"",
        "BlendPattern.cs: label",
        "BlendPattern.cs: label",
        "DrawUtil.cs: canvas s",
        "DrawUtil.cs: canvas s",
        "DrawUtil.cs: canvas text",
        "DrawUtil.cs: canvas text",
        "IArcadeGame.cs: canvas s",
        "MotionPatterns.cs: \"alternating every frame — a steady grey means dropped frames\"",
        "MotionPatterns.cs: $\"frame {f.Ctx.Frame}\"",
        "MotionPatterns.cs: $\"{f.Ctx.MeasuredFps:0.0} fps\"",
        "OverlayRenderer.cs: canvas wordBlob",
        "OverlayRenderer.cs: canvas wordBlob",
        "OverlayRenderer.cs: credit",
        "OverlayRenderer.cs: ctx.SinkIndex.ToString(CultureInfo.InvariantCulture)",
        "OverlayRenderer.cs: date",
        "OverlayRenderer.cs: figure",
        "OverlayRenderer.cs: mark.Figure",
        "OverlayRenderer.cs: mark.Label",
        "PaintCache.cs: canvas line.BlobUnder(c.TotalMatrix)",
        "PatternEngine.cs: \"REVIEW · PREVIEW\"",
        "PatternEngine.cs: \"The rest of the show keeps running.\"",
        "PatternEngine.cs: $\"{f.Config.Kind} pattern error\"",
        "PatternEngine.cs: f.Ctx.Now.ToString(\"HH:mm:ss\", CultureInfo.InvariantCulture)",
        "PatternEngine.cs: f.Ctx.Now.ToString(\"ddd d MMM\", CultureInfo.InvariantCulture)",
        "PatternsMark.cs: canvas letter",
        "RampPattern.cs: $\"{size}px  The quick brown fox 0123456789\"",
        "RampPattern.cs: pct.ToString(CultureInfo.InvariantCulture)",
        "RampPattern.cs: pct.ToString(CultureInfo.InvariantCulture)",
        "RampPattern.cs: v.ToString(CultureInfo.InvariantCulture)",
        "TestCardPattern.cs: \"SCALED — 1:1 AND GAMMA READ ONLY AT NATIVE SIZE\"",
        "TestCardPattern.cs: Label(v)",
        "TestCardPattern.cs: StepLabels[i]",
        "TestCardPattern.cs: text",
        "WallPatterns.cs: $\"{ew}×{eh}\"",
        "WallPatterns.cs: $\"{t.Width}×{t.Height}\"",
        "WallPatterns.cs: label",
        "WallPatterns.cs: label",
        "WallPatterns.cs: num.ToString(CultureInfo.InvariantCulture)",
        "WallPatterns.cs: num.ToString(CultureInfo.InvariantCulture)",
        "WallPatterns.cs: words",
        "WallPatterns.cs: words",
    };

    [Fact]
    public void OnlyTheAppsOwnWordsAreDrawnPastTheHelper()
    {
        var src = Path.Combine(Root(), "src");
        var files = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(src, f).Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin"))
            .ToList();
        Assert.True(files.Count(f => f.Contains("Patterns.Rendering", StringComparison.Ordinal)) > 40, $"{files.Count} files read");
        var found = new List<string>();
        var kept = 0;
        foreach (var file in files)
        {
            var code = File.ReadAllText(file);
            var name = Path.GetFileName(file);
            foreach (var args in Calls(code, @"\b(?:TextCentered|TextLeft)\("))
            {
                // The one with the paint cache has it as its second of seven.
                if (args[0].StartsWith("SKCanvas ", StringComparison.Ordinal)) continue;
                if (args.Count == 7) kept++;
                else found.Add($"{name}: {args[1]}");
            }
            // The desk's own controls draw on the desk, not on an output.
            var relative = Path.GetRelativePath(src, file);
            if (!relative.StartsWith("Patterns.Rendering", StringComparison.Ordinal) && !relative.StartsWith("Patterns.Arcade", StringComparison.Ordinal)) continue;
            foreach (var args in Calls(code, @"\.(?:DrawText|DrawPositionedText|DrawTextOnPath|DrawShapedText|GetTextPath)\(")) found.Add($"{name}: canvas {args[0]}");
        }
        Assert.True(kept > 20, $"{kept} draws through the helper");
        Assert.Equal(PastTheHelper.Order(StringComparer.Ordinal), found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheFenceReadsACallsWords()
    {
        const string code = """
            c.DrawText($"{a(1, 2)}, {b}", x, y, font, paint);
            DrawUtil.TextCentered(c, Name(f, "a, (b"), 0,
                1, font, pc.Text(ink));
            """;
        Assert.Equal(new[] { "$\"{a(1, 2)}, {b}\"", "x", "y", "font", "paint" }, Assert.Single(Calls(code, @"\.DrawText\(")));
        var call = Assert.Single(Calls(code, @"\bTextCentered\("));
        Assert.Equal(6, call.Count);
        Assert.Equal("Name(f, \"a, (b\")", call[1]);
    }

    /// <summary>The arguments of every call the pattern opens, split at the commas that are the call's own.</summary>
    private static IEnumerable<List<string>> Calls(string code, string opening)
    {
        foreach (var open in Regex.Matches(code, opening, RegexOptions.CultureInvariant).Select(m => m.Index + m.Length))
        {
            var args = new List<string>();
            var depth = 0;
            var quoted = false;
            var from = open;
            for (var i = open; i < code.Length; i++)
            {
                var ch = code[i];
                if (ch == '"' && code[i - 1] != '\\') quoted = !quoted;
                if (quoted) continue;
                if (ch is '(' or '[' or '{') depth++;
                if (ch is ')' or ']' or '}') depth--;
                if (depth >= 0 && (ch != ',' || depth > 0)) continue;
                args.Add(code[from..i].Trim());
                from = i + 1;
                if (depth < 0) break;
            }
            yield return args;
        }
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Patterns.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("no Patterns.sln above " + AppContext.BaseDirectory);
    }
}
