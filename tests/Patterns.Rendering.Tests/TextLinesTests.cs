using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.LowerThirds.Export;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>A text on more than one line: where it breaks, how large it is drawn, and that nobody is told another answer than the air's.</summary>
[Collection("InputBus")]
public class TextLinesTests
{
    private const string Hebrew = "דוד כהן", Arabic = "محمد علي";

    /// <summary>The words a line holds, without the mark that sets which way it reads.</summary>
    private static string Bare(string line) => line.TrimStart('\u200E', '\u200F');

    /// <summary>The same numbers on every run and every machine.</summary>
    private sealed class Numbers(uint seed)
    {
        private uint _state = seed;

        public int Below(int most)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return (int)(_state % (uint)most);
        }
    }

    private static readonly string[] Words =
    {
        "Anna", "Lindqvist", "of", "the", "Dr\u00A0Example", "Product", "&", "Engineering,", "Müller-Lüdenscheidt", "i", "2026", "WWW", "…", "café", Arabic.Split(' ')[0], Hebrew.Split(' ')[1], "प्रिया",
    };

    private static string TextOf(Numbers numbers, int words, int kinds) => string.Join(' ', Enumerable.Range(0, words).Select(_ => Words[numbers.Below(kinds)]));

    // ---- where it breaks ---------------------------------------------------------------------------

    [Fact]
    public void EveryWordOfATextIsOnSomeLine()
    {
        using var pc = new PaintCache();
        var numbers = new Numbers(20260729);
        var counts = new int[4];
        for (var i = 0; i < 1000; i++)
        {
            var text = TextOf(numbers, 1 + numbers.Below(12), Words.Length);
            pc.FontBold.Size = 20 + numbers.Below(60);
            var broken = pc.Broken(text, pc.FontBold, 60 + numbers.Below(900), 20 + numbers.Below(300), 2 + numbers.Below(2), numbers.Below(2) == 0);
            Assert.Equal(text, string.Join(' ', broken.Lines.Select(Bare)));
            counts[broken.Lines.Count]++;
        }
        Assert.All(counts[1..], n => Assert.True(n > 50, string.Join(", ", counts)));      // every count is among them
    }

    /// <summary>All the ways to stand a text on up to three lines, each weighed as the drawing would have it: none is drawn larger than the one chosen.</summary>
    [Fact]
    public void NoBreakIsDrawnLargerThanTheOneChosen()
    {
        using var pc = new PaintCache();
        var numbers = new Numbers(7);
        var font = pc.FontBold;
        for (var i = 0; i < 400; i++)
        {
            var words = TextOf(numbers, 2 + numbers.Below(7), 14).Split(' ');
            var (size, width, height) = (30 + numbers.Below(50), 80f + numbers.Below(700), 30f + numbers.Below(260));
            font.Size = size;
            var step = font.Metrics.Descent - font.Metrics.Ascent + font.Metrics.Leading;
            var most = 0f;
            for (var a = 1; a <= words.Length; a++)
            {
                for (var b = a; b <= words.Length; b++)
                {
                    var lines = new[] { words[..a], words[a..b], words[b..] }.Where(l => l.Length > 0).Select(l => font.MeasureText(string.Join(' ', l))).ToList();
                    var drawn = Math.Min(size, size * width / lines.Max());
                    if (lines.Count > 1) drawn = Math.Min(drawn, size * height / (lines.Count * step));
                    most = Math.Max(most, Math.Max(drawn, size * TextFit.Floor));
                }
            }
            Assert.Equal(most, pc.Broken(string.Join(' ', words), font, width, height, 3, shrink: true).Size, 0.02f);
        }
    }

    [Fact]
    public void ALineIsBrokenAtAnOrdinarySpaceAndNowhereElse()
    {
        using var pc = new PaintCache();
        pc.FontBold.Size = 60;
        string[] Of(string text, float width = 200) => pc.Broken(text, pc.FontBold, width, 1000, 3, shrink: true).Lines.Select(Bare).ToArray();
        Assert.Equal(new[] { "Dr\u00A0Example\u00A0Smith" }, Of("Dr\u00A0Example\u00A0Smith"));
        Assert.Equal(new[] { "Dr\u00A0Example", "Smith" }, Of("Dr\u00A0Example Smith"));
        Assert.Equal(new[] { "Head\u202Fof\u2007Product" }, Of("Head\u202Fof\u2007Product"));   // the two other spaces that hold together
        Assert.Equal(new[] { "Müller-Lüdenscheidt" }, Of("Müller-Lüdenscheidt"));
        Assert.Equal(new[] { "Anna", "Maria", "Berg" }, Of("  Anna  Maria Berg "));
        Assert.Equal(new[] { "a \u0301b", "c" }, Of("a \u0301b c", 40));                 // the mark's letter is the space it stands on
    }

    [Fact]
    public void ALineStartingWithALatinWordReadsTheWayItsTextDoes()
    {
        using var pc = new PaintCache();
        var font = pc.FontBold;
        font.Size = 60;
        var text = $"{Hebrew} Acme GmbH {Hebrew}";
        var broken = pc.Broken(text, font, pc.WidthOf(text, font) * 0.55f, 1000, 2, shrink: true);
        Assert.Equal(new[] { $"{Hebrew} Acme", $"GmbH {Hebrew}" }, broken.Lines.Select(Bare));
        Assert.All(broken.Lines, line => Assert.Equal(1, Bidi.DirectionOf(line)));
        Assert.StartsWith("\u200F", broken.Lines[1], StringComparison.Ordinal);
        // a text read from the left keeps its way on a line that starts in Hebrew
        text = $"Acme GmbH {Hebrew} and more";
        broken = pc.Broken(text, font, pc.WidthOf(text, font) * 0.6f, 1000, 2, shrink: true);
        Assert.All(broken.Lines, line => Assert.Equal(0, Bidi.DirectionOf(line)));
        Assert.Equal(2, broken.Lines.Count);
    }

    // ---- how large ---------------------------------------------------------------------------------

    [Fact]
    public void OneLineIsFittedAsItAlwaysWasAndATextThatFitsOnOneStaysOnIt()
    {
        using var pc = new PaintCache();
        foreach (var text in new[] { "Jane Doe", "Alexandra Wolfeschlegel von Hohenstein", $"Dr. {Arabic}" })
        {
            foreach (var width in new[] { 120f, 400, 1500 })
            {
                var font = pc.FontBold;
                font.Size = 58;
                var pad = MathF.Min(width * 0.1f, 58 * 0.35f);
                var line = pc.Line(text, font);
                var size = line.Width > width - 2 * pad ? MathF.Max(58 * 0.4f, 58 * (width - 2 * pad) / line.Width) : 58;
                font.Size = size;
                line = pc.Line(text, font);
                Assert.Equal(new FitResult(line, size, pad, line.Width + pad - width), TextFit.Of(pc, text, font, 58, width, true, LowerThirdAlign.Left, 20, 1));
                if (width > 1000) Assert.Equal(new FitResult(line, size, pad, line.Width + pad - width), TextFit.Of(pc, text, font, 58, width, true, LowerThirdAlign.Left, 20, 3));
            }
        }
    }

    [Fact]
    public void MoreLinesThanTheBoxIsHighAreDrawnSmaller()
    {
        using var pc = new PaintCache();
        const string text = "Vice President of Global Product Engineering and Operations";
        FitResult Fit(float height) => TextFit.Of(pc, text, pc.FontBold, 60, 420, true, LowerThirdAlign.Left, height, 3);
        var roomy = Fit(1000);
        var low = Fit(110);
        Assert.Equal(3, roomy.Count);
        Assert.True(low.Size < roomy.Size);
        Assert.True(low.Count * low.Step <= 110.01f, $"{low.Count} lines of {low.Step}");
        Assert.True(low.Size > TextFit.Of(pc, text, pc.FontBold, 60, 420, true, LowerThirdAlign.Left, 110, 1).Size);
        Assert.True(roomy.OverPx <= 0 && low.OverPx <= 0);
    }

    [Fact]
    public void ATextThatMayNotShrinkTakesTheFewestLinesThatFit()
    {
        using var pc = new PaintCache();
        var font = pc.FontBold;
        font.Size = 40;
        const string text = "Vice President Global Product Engineering";
        var wide = pc.WidthOf(text, font);
        (int Lines, float Size) Fit(float width, float height)
        {
            font.Size = 40;
            var b = pc.Broken(text, font, width, height, 3, shrink: false);
            return (b.Lines.Count, b.Size);
        }
        Assert.Equal((1, 40f), Fit(wide + 1, 10));
        Assert.Equal((2, 40f), Fit(wide * 0.7f, 500));
        Assert.Equal((3, 40f), Fit(wide * 0.4f, 500));
        Assert.Equal((3, 40f), Fit(20, 500));                                           // none fits: the shortest longest line
        Assert.Equal((2, 40f), Fit(wide * 0.7f, 10));                                   // too low for either: no more lines than the width asks for
    }

    // ---- the air, the check and the export ---------------------------------------------------------

    /// <summary>A design of one white text in a box of its own, on two lines when asked.</summary>
    private static LowerThirdDesign Title(string words, int breaks, double width = 500, double height = 160, LowerThirdAlign align = LowerThirdAlign.Left)
    {
        var d = new LowerThirdDesign { Name = "Title", Width = width, Height = height, Anchor = Anchor9.TopLeft, MarginX = 100, MarginY = 100, HoldMs = 1000 };
        d.Elements.Add(new LowerThirdElement
        {
            Name = "Words", Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Custom, Text = words, W = width, H = height, FontSizePx = 60, Bold = true, Align = align,
            LineBreaks = breaks, TextColor = "#FF0000",
        });
        LowerThirdMotions.Apply(d.Elements[0], d, LowerThirdMotion.None, LowerThirdMotion.None);
        return d;
    }

    private static ExportRequest Export(LowerThirdDesign d, params ExportSize[] sizes) => new()
    {
        Design = d, People = new[] { new LowerThirdEntry { Name = "Alexandra Wolfeschlegel", Role = "Host" } }, Brand = new BrandKit(), Sizes = sizes, Folder = "out",
    };

    private static SKBitmap Air(LowerThirdDesign d, int width = 1920, int height = 1080)
    {
        var state = RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.FlatField;
            s.Pattern.FlatField.Color = "#000000";
            s.Pattern.FlatField.ShowLabel = false;
            s.Overlays.Badge.Enabled = false;
            s.LowerThirds.Designs.Add(d);
            s.LowerThirds.Show(d, ShowClock.UtcAt(1));
        });
        return RenderTestHarness.Render(state, width, height, time: 1.9);
    }

    private static SKRectI Ink(SKBitmap bmp)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        var pixels = bmp.GetPixelSpan();
        for (var y = 0; y < bmp.Height; y++)
        {
            for (var x = 0; x < bmp.Width; x++)
            {
                if (pixels[y * bmp.RowBytes + x * 4 + 2] < 40) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
                top = Math.Min(top, y);
                bottom = y + 1;
            }
        }
        Assert.True(right >= 0, "nothing was drawn");
        return new SKRectI(left, top, right, bottom);
    }

    [Theory]
    [InlineData(LowerThirdAlign.Left)]
    [InlineData(LowerThirdAlign.Center)]
    [InlineData(LowerThirdAlign.Right)]
    public void TheAirDrawsEveryLineRoundTheMiddleOfItsBox(LowerThirdAlign align)
    {
        const string words = "Head of Harbour Hire";
        using var one = Air(Title(words, 0, align: align));
        using var two = Air(Title(words, 1, align: align));
        var (single, block) = (Ink(one), Ink(two));
        Assert.True(block.Height > single.Height * 1.8, $"{single} and {block}");
        Assert.InRange((block.Top + block.Bottom) / 2f, 180 - 8, 180 + 8);
        Assert.True(block.Top >= 100 && block.Bottom <= 260 && block.Left >= 100 && block.Right <= 600, block.ToString());
        if (align == LowerThirdAlign.Center) Assert.InRange((block.Left + block.Right) / 2f, 350 - 4, 350 + 4);

        // the very pixels of the two lines drawn by hand
        using var pc = new PaintCache();
        using var hand = new SKBitmap(new SKImageInfo(1920, 1080, two.ColorType, two.AlphaType));
        using (var c = new SKCanvas(hand))
        {
            c.Clear(SKColors.Black);
            c.Translate(100, 100);
            var fit = TextFit.Of(pc, words, pc.FontBold, 60, 500, true, align, 160, 2);
            var m = pc.FontBold.Metrics;
            var first = 80 - (m.Ascent + m.Descent) / 2 - fit.Step / 2;
            var (x, side) = align switch { LowerThirdAlign.Center => (250f, SKTextAlign.Center), LowerThirdAlign.Right => (500 - fit.PadX, SKTextAlign.Right), _ => (fit.PadX, SKTextAlign.Left) };
            pc.DrawLine(c, fit.Line, x, first, side, pc.Text(SKColors.Red));
            pc.DrawLine(c, fit.Second!, x, first + fit.Step, side, pc.Text(SKColors.Red));
        }
        Assert.Equal(Ink(hand), block);
    }

    [Fact]
    public void TheCheckAndTheExportAnswerForTheLinesTheAirDraws()
    {
        const string words = "Chief Officer for Everything Between the Mountains and the Sea";
        var (one, two) = (Title(words, 0, width: 400), Title(words, 2, width: 400));
        string Said(LowerThirdDesign d) => NameChecks.OfElement(d, d.Elements[0], new BrandKit(), TextProbe.Ask);
        Assert.EndsWith(" px out of its box in 'Title' at its smallest size", Said(one), StringComparison.Ordinal);
        Assert.Equal("", Said(two));

        using var pc = new PaintCache();
        var fit = TextFit.Of(pc, words, pc.FontBold, 60, 400, true, LowerThirdAlign.Left, 160, 3);
        Assert.Equal(fit.OverPx, TextFitProbe.Ask(new TextAsk(words, "", true, 60, 400, true, LowerThirdAlign.Left, 160, 3)).OverPx);

        // the box at the picture's right edge: one line leaves it, three do not
        foreach (var d in new[] { one, two }) (d.Anchor, d.MarginX) = (Anchor9.TopRight, 0);
        static bool PastTheRight(LowerThirdDesign d) => LowerThirdExport.Plan(Export(d, new ExportSize(1920, 1080))).Refusals
            .Any(r => r.Matter == ExportMatter.Edge && r.Words.EndsWith("its letters run past the right edge of the picture", StringComparison.Ordinal));
        Assert.True(PastTheRight(one));
        Assert.False(PastTheRight(two));
        two.MarginX = -80;
        Assert.True(PastTheRight(two));                                                  // any line of them, not the first alone
        using var air = Air(two);
        Assert.Equal(1920, Ink(air).Right);
    }

    [Fact]
    public void WhatNoFontDrawsIsSaidOnceForAllTheLines()
    {
        using var bare = new PaintCache(new FontBook((_, _) => null, (_, _, _) => null, () => Array.Empty<string>()));
        var said = TextFitProbe.Fit(bare, true, new TextAsk("Anna 王 Berg 王小", "", true, 60, 150, true, LowerThirdAlign.Left, 400, 3));
        Assert.Equal(("王小", false), (said.Missing, said.Failed));
    }

    [Fact]
    public void ABlockThatStandsStillAllocatesNothing()
    {
        using var pc = new PaintCache();
        using var bmp = new SKBitmap(600, 200);
        using var c = new SKCanvas(bmp);
        var placed = 0f;
        void Frame()
        {
            var fit = TextFit.Of(pc, Held, pc.FontBold, 60, 500, true, LowerThirdAlign.Left, 160, 3);
            for (var i = 0; i < fit.Count; i++)
            {
                pc.DrawLine(c, fit[i], fit.PadX, 60 + i * fit.Step, SKTextAlign.Left, pc.Text(SKColors.White));
                placed += fit[i].Width;
            }
        }
        for (var i = 0; i < 5; i++) Frame();
        Assert.Equal(0, ThreadBytes.Allocating(Frame));
        Assert.True(placed > 0);
    }

    private const string Held = Arabic + " Head of Harbour Hire";

    // ---- the checks of each layout -----------------------------------------------------------------

    [Fact]
    public void ANameTooLongForTheTallLayoutStopsAnExportAtThatSizeAndNoOther()
    {
        var d = LowerThirdPresets.Create("Clean");
        var layout = LowerThirdDesigner.AddLayout(d, LowerThirdShape.Tall)!;
        var name = d.Elements.First(e => e.Kind == LowerThirdElementKind.Text && e.TextKind == LowerThirdTextKind.Name);
        LowerThirdLayouts.OwnPlaceOf(layout, name)!.W = 60;
        ExportPlan Plan(params ExportSize[] sizes) => LowerThirdExport.Plan(Export(d, sizes));
        ExportSize wide = new(1920, 1080), tall = new(1080, 1920);
        Assert.DoesNotContain(Plan(wide).Refusals, r => r.Matter == ExportMatter.Words);
        foreach (var plan in new[] { Plan(tall), Plan(wide, tall) })
        {
            var words = Assert.Single(plan.Refusals, r => r.Matter == ExportMatter.Words).Words;
            Assert.StartsWith($"Alexandra Wolfeschlegel (p0001), '{name.Name}': at 1080x1920: Name 'Alexandra Wolfeschlegel' runs ", words, StringComparison.Ordinal);
            Assert.EndsWith(" px out of its box in the tall layout of 'Clean' at its smallest size", words, StringComparison.Ordinal);
        }
    }
}
