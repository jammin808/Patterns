using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>The one rule that fits a name to its box: the size the air draws at, and the same answer to whoever asks whether it fits.</summary>
public class TextFitTests
{
    private static readonly string Long = string.Concat(Enumerable.Repeat("Alexandra Wolfeschlegel ", 4)).Trim()[..78];

    public static TheoryData<string> Presets => new(LowerThirdPresets.Names);

    [Theory]
    [MemberData(nameof(Presets))]
    public void ANameFarTooLongIsNamedAtTheSizeTheAirStopsAt(string preset)
    {
        var design = LowerThirdPresets.Create(preset);
        design.PersonName = Long;
        using var pc = new PaintCache();
        foreach (var e in design.Elements.Where(e => e.Kind == LowerThirdElementKind.Text && e.TextKind == LowerThirdTextKind.Name))
        {
            var text = e.Uppercase ? Long.ToUpperInvariant() : Long;
            var font = pc.FontFor("", e.Bold);
            var fit = TextFit.Of(pc, text, font, (float)e.FontSizePx, (float)e.W, e.Shrink, e.Align);
            Assert.True(e.Shrink);
            Assert.Equal((float)e.FontSizePx * 0.4f, fit.Size);                        // the floor: it stops there and the words run on
            Assert.Equal(fit.Size, font.Size);
            Assert.InRange(MathF.Abs(fit.Line.Width - font.MeasureText(text)), 0, 0.5f);
            var over = e.Align == LowerThirdAlign.Center ? fit.Line.Width - (float)e.W : fit.Line.Width + fit.PadX - (float)e.W;
            Assert.Equal(over, fit.OverPx);
            Assert.StartsWith("Name 'Alexandra Wolfeschlegel ", NameChecks.OfElement(design, e, new BrandKit(), TextProbe.Ask), StringComparison.Ordinal);
            Assert.EndsWith($" px out of its box in '{preset}' at its smallest size", NameChecks.OfElement(design, e, new BrandKit(), TextProbe.Ask), StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void WhatADesignOpensWithFits(string preset)
    {
        var design = LowerThirdPresets.Create(preset);
        foreach (var e in design.Elements) Assert.Equal("", NameChecks.OfElement(design, e, new BrandKit(), TextProbe.Ask));
    }

    [Fact]
    public void ANameThatFitsIsDrawnAtItsSizeAndOneATouchTooWideAtTheSizeThatFits()
    {
        using var pc = new PaintCache();
        var font = pc.FontFor("", false);
        font.Size = 40;
        var width = pc.Line("Anna Lindqvist", font).Width;
        const float padding = 40 * 0.35f;
        var roomy = TextFit.Of(pc, "Anna Lindqvist", font, 40, width + 2 * padding + 1, true, LowerThirdAlign.Left);
        Assert.Equal((40f, padding), (roomy.Size, roomy.PadX));
        var box = width * 0.8f + 2 * padding;
        var tight = TextFit.Of(pc, "Anna Lindqvist", font, 40, box, true, LowerThirdAlign.Left);
        Assert.Equal(40 * (box - 2 * padding) / width, tight.Size, 3);
        Assert.Equal(padding, tight.PadX);                                             // the room at the sides is the asked size's, shrunk or not
        Assert.True(tight.OverPx < 0);
        Assert.Equal(40, TextFit.Of(pc, "Anna Lindqvist", font, 40, box, false, LowerThirdAlign.Left).Size);
    }

    [Theory]
    [InlineData(LowerThirdAlign.Left)]
    [InlineData(LowerThirdAlign.Center)]
    [InlineData(LowerThirdAlign.Right)]
    public void ThePaddingMayBeUsedAndHalfAPixelIsNotAFault(LowerThirdAlign align)
    {
        using var pc = new PaintCache();
        var font = pc.FontFor("", true);
        font.Size = 50;
        var width = pc.Line("Alexandra", font).Width;
        const float padding = 50 * 0.35f;
        var edge = align == LowerThirdAlign.Center ? width : width + padding;          // the box the words just fill
        string Said(float box)
        {
            var e = new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Name, FontSizePx = 50, W = box, Bold = true, Shrink = false, Align = align };
            return NameChecks.OfElement(new LowerThirdDesign { Name = "Test", PersonName = "Alexandra" }, e, new BrandKit(), TextProbe.Ask);
        }
        Assert.Equal("", Said(edge + 5));
        Assert.Equal("", Said(edge - 0.4f));
        Assert.Equal("Name 'Alexandra' runs 1 px out of its box in 'Test' — Shrink to fit is off", Said(edge - 0.6f));
    }

    [Fact]
    public void AFamilyThatIsNotHereIsSaidAndTheBuiltInIsAlwaysHere()
    {
        var ask = new TextAsk("Anna", "No Such Family 4711", true, 40, 600, true, LowerThirdAlign.Left);
        Assert.False(TextFitProbe.Ask(ask).FamilyFound);
        Assert.Equal(new TextVerdict("", false, true, TextFitProbe.Ask(ask).OverPx), TextFitProbe.Ask(ask with { Family = "" }));
    }

    /// <summary>Real letters through the real probe: what the carried fonts draw is good on any machine, and is measured as it is laid out.</summary>
    [Theory]
    [InlineData("محمد علي")]
    [InlineData("דוד כהן")]
    [InlineData("प्रिया क्षत्रिय")]
    [InlineData("สมชาย น้ำ")]
    [InlineData("Dr. محمد (Acme GmbH)")]
    public void ANameInACarriedScriptDrawsAndIsMeasuredAsItIsLaidOut(string name)
    {
        var ask = new TextAsk(name, "", true, 60, 900, true, LowerThirdAlign.Left);
        var said = TextFitProbe.Ask(ask);
        Assert.Equal(("", false, true), (said.Missing, said.Failed, said.FamilyFound));
        using var pc = new PaintCache();
        pc.FontBold.Size = 60;
        var line = pc.Line(name, pc.FontBold);
        Assert.True(line.Shaped);
        Assert.Equal(line.Width + 60 * 0.35f - 900, said.OverPx);
        Assert.True(said.OverPx < 0);
        Assert.True(TextFitProbe.Ask(ask with { WidthPx = 60 }).OverPx > 0.5);
    }

    /// <summary>The desk's words for a letter with no font and for a layout that fell over, from a machine of the test's own.</summary>
    [Fact]
    public void ANameWithNoFontAndOneThatIsNotLaidOutAreSaidInTheDesksWords()
    {
        using var bare = new PaintCache(new FontBook((_, _) => null, (_, _, _) => null, () => Array.Empty<string>()));
        using var broken = new PaintCache(new FontBook((_, _) => null, (_, _, _) => throw new InvalidOperationException("the font manager fell over")));
        string Said(PaintCache machine, string name)
        {
            var design = LowerThirdPresets.Create("Clean");
            design.PersonName = name;
            var element = design.Elements.First(e => e.Kind == LowerThirdElementKind.Text && e.TextKind == LowerThirdTextKind.Name);
            return NameChecks.OfElement(design, element, new BrandKit(), a => TextFitProbe.Fit(machine, true, a));
        }

        Assert.Equal("Name '王小明' has letters no font on this machine draws: 王小明", Said(bare, "王小明"));
        Assert.Equal("Name 'Anna 王' has letters no font on this machine draws: 王", Said(bare, "Anna 王"));
        Assert.Equal("", Said(bare, "محمد علي"));
        Assert.Equal("Name '王小明' could not be laid out on this machine", Said(broken, "王小明"));
        Assert.Equal("", Said(broken, "محمد علي"));
        Assert.Equal("", Said(broken, "Anna Lindqvist"));
    }

    /// <summary>The size the check answers for is the size the air draws at, in a shaped script too.</summary>
    [Fact]
    public void ALongArabicNameStopsAtTheFloorAndIsNamed()
    {
        var name = string.Join(' ', Enumerable.Repeat("محمد علي الكبير", 6));
        var design = LowerThirdPresets.Create("Clean");
        design.PersonName = name;
        var e = design.Elements.First(e => e.Kind == LowerThirdElementKind.Text && e.TextKind == LowerThirdTextKind.Name);
        using var pc = new PaintCache();
        var fit = TextFit.Of(pc, name, pc.FontFor("", e.Bold), (float)e.FontSizePx, (float)e.W, e.Shrink, e.Align);
        Assert.Equal((float)e.FontSizePx * TextFit.Floor, fit.Size);
        Assert.True(fit.Line.Shaped);
        Assert.EndsWith(" px out of its box in 'Clean' at its smallest size", NameChecks.OfElement(design, e, new BrandKit(), TextProbe.Ask), StringComparison.Ordinal);
    }

    [Fact]
    public void ManyMayAskAtOnce()
    {
        var alone = TextFitProbe.Ask(Asked(3));
        var failed = 0;
        Parallel.For(0, 400, i =>
        {
            if (TextFitProbe.Ask(Asked(i % 40)) is not { Missing: "", Failed: false, FamilyFound: true }) Interlocked.Increment(ref failed);
        });
        Assert.Equal(0, failed);
        Assert.Equal(alone, TextFitProbe.Ask(Asked(3)));

        static TextAsk Asked(int i) => new($"Person number {i}", "", i % 2 == 0, 30 + i, 300, true, LowerThirdAlign.Left);
    }
}
