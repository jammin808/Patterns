using System.Text;
using Patterns.Arcade;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Play;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Tests;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// Words in any script on the air: a name, a message, a label and a nickname are drawn as the line is laid out, on the first frame
/// they are on; a joined line shows no join under any paint; and one that stands still adds nothing to a frame.
/// </summary>
public class ScriptTextTests
{
    private const int W = 1920, H = 1080;
    private const string Arabic = "محمد علي", Hindi = "प्रिया क्षत्रिय", Mixed = "Dr. محمد (Acme) 26";

    private static readonly SKImageInfo Frame = new(W, H, SKColorType.Bgra8888, SKAlphaType.Premul);

    // ---- on the air -----------------------------------------------------------

    /// <summary>The picture with this line drawn over it by the layout alone: no cache, no helper, nothing the air goes through.</summary>
    private static SKBitmap With(SKBitmap ground, string text, bool bold, float size, float x, Func<SKFontMetrics, float> baseline, SKTextAlign align, SKColor colour)
    {
        var bitmap = ground.Copy();
        using var canvas = new SKCanvas(bitmap);
        var face = bold ? Typefaces.SemiBold : Typefaces.Regular;
        using var font = new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        var layout = LineShaper.Lay(text, face, FontBook.Shared);
        Assert.NotEmpty(layout.Runs);
        Assert.Equal("", layout.Missing);
        using var line = LineShaper.Build(layout, font);
        using var paint = new SKPaint { IsAntialias = true, Color = colour };
        var left = align switch { SKTextAlign.Center => x - line.Width * 0.5f, SKTextAlign.Right => x - line.Width, _ => x };
        canvas.DrawText(line.Blob, left, baseline(font.Metrics), paint);
        return bitmap;
    }

    private static Func<SKFontMetrics, float> Middle(float y) => m => y - (m.Ascent + m.Descent) / 2;

    private static int Differing(SKBitmap a, SKBitmap b)
    {
        var first = a.GetPixelSpan();
        var second = b.GetPixelSpan();
        Assert.Equal(first.Length, second.Length);
        var differing = 0;
        for (var i = 0; i < first.Length; i += 4)
            if (!first.Slice(i, 4).SequenceEqual(second.Slice(i, 4))) differing++;
        return differing;
    }

    private static void IsLaidOut(SKBitmap ground, SKBitmap air, SKBitmap laid)
    {
        Assert.True(Differing(ground, laid) > 200, "the line is not in the picture it is held to");
        Assert.Equal(0, Differing(laid, air));
    }

    private static ShowState Named(string name, Action<LowerThirdElement>? change = null)
    {
        var state = RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.FlatField;
            s.Pattern.FlatField.ShowLabel = false;
            s.Overlays.Badge.Enabled = false;
        });
        var d = new LowerThirdDesign { Name = "Held", Width = 1200, Height = 200, InMs = 0, OutMs = 0, PersonName = name, Anchor = Anchor9.Center };
        var e = new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, X = 0, Y = 0, W = 1200, H = 200, FontSizePx = 90, Bold = true, Align = LowerThirdAlign.Center, TextColor = "#FFEE40" };
        change?.Invoke(e);
        d.Elements.Add(e);
        state.LowerThirds.Designs.Add(d);
        state.LowerThirds.Show(d, ShowClock.UtcAt(1));
        return state;
    }

    [Theory]
    [InlineData(Arabic)]
    [InlineData("דוד כהן 12")]
    [InlineData(Hindi)]
    [InlineData("สมชาย น้ำ")]
    [InlineData(Mixed)]
    public void ANameIsLaidOutOnTheFirstFrameItIsOn(string name)
    {
        using var ground = RenderTestHarness.Render(Named(""), W, H, time: 3);
        using var air = RenderTestHarness.Render(Named(name), W, H, time: 3);
        using var laid = With(ground, name, bold: true, 90, W / 2f, Middle(H / 2f), SKTextAlign.Center, new SKColor(0xFF, 0xEE, 0x40));
        IsLaidOut(ground, air, laid);
    }

    private static ShowState Message(string text, bool scroll) => RenderTestHarness.State(s =>
    {
        s.Pattern.Kind = PatternKind.FlatField;
        s.Pattern.FlatField.ShowLabel = false;
        s.Overlays.Badge.Enabled = false;
        var m = s.Overlays.Message;
        m.Enabled = true;
        m.Text = text;
        m.Scroll = scroll;
        m.ScrollPxPerSec = 133;
        m.Background = MessageBackground.None;
        m.Anchor = Anchor9.Center;
        m.SizePct = 6;
        m.TextColor = "#FFEE40";
    });

    [Fact]
    public void AStillMessageIsLaidOutOnItsFirstFrame()
    {
        using var ground = RenderTestHarness.Render(Message(" ", scroll: false), W, H);
        using var air = RenderTestHarness.Render(Message(Mixed, scroll: false), W, H);
        using var laid = With(ground, Mixed, bold: true, H * 0.06f, W / 2f, Middle(H / 2f), SKTextAlign.Center, new SKColor(0xFF, 0xEE, 0x40));
        IsLaidOut(ground, air, laid);
    }

    [Fact]
    public void EveryCopyOfATickerIsLaidOut()
    {
        const float size = H * 0.06f;
        const double time = 7.3;
        var state = Message(Arabic, scroll: true);
        using var ground = RenderTestHarness.Render(Message(" ", scroll: false), W, H, time);
        using var air = RenderTestHarness.Render(state, W, H, time);
        using var font = new SKFont(Typefaces.SemiBold, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        using var line = LineShaper.Build(LineShaper.Lay(Arabic, Typefaces.SemiBold, FontBook.Shared), font);
        var distance = TickerLine.From(state.Overlays.Message.ScrollPxPerSec).DistanceAt(time);
        var laid = ground.Copy();
        var copies = 0;
        foreach (var x in TickerMath.CopyPositions(distance, TickerMath.Period(line.Width, W), line.Width, W))
        {
            var next = With(laid, Arabic, bold: true, size, x, Middle(H / 2f), SKTextAlign.Left, new SKColor(0xFF, 0xEE, 0x40));
            laid.Dispose();
            laid = next;
            copies++;
        }
        using (laid)
        {
            Assert.True(copies > 0);
            IsLaidOut(ground, air, laid);
        }
    }

    [Fact]
    public void ACountdownsLabelAndItsEndMessageAreLaidOut()
    {
        static ShowState Countdown(string label, string end) => RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.FlatField;
            s.Pattern.FlatField.ShowLabel = false;
            s.Overlays.Badge.Enabled = false;
            var c = s.Countdown;
            c.Enabled = true;
            c.Anchor = Anchor9.Center;
            c.SizePct = 20;
            c.ShowProgressBar = false;
            c.TargetKind = CountdownTargetKind.Duration;
            c.DurationMinutes = 5;
            c.ArmedAtUtc = RenderTestHarness.FixedUtcNow.AddMinutes(end.Length > 0 ? -10 : -1);
            c.EndBehavior = CountdownEndBehavior.Message;
            c.EndMessage = end;
            c.Label = label;
        });
        const float size = H * 0.2f, labelSize = size * 0.24f, row = labelSize * 1.7f;
        var top = (H - (size * 1.6f + row)) / 2 + size * 0.3f;                                       // the box is centred: its padding, the label's row, the figures
        var accent = Palette.Resolve(new ShowSnapshot { State = Countdown("-", ""), Version = 1 }).Accent;

        using var ground = RenderTestHarness.Render(Countdown("-", ""), W, H);
        using var air = RenderTestHarness.Render(Countdown(Arabic, ""), W, H);
        using var clear = ground.Copy();
        using (var canvas = new SKCanvas(clear))
        using (var chip = new SKPaint { Color = clear.GetPixel(W / 2, (int)top - 4), BlendMode = SKBlendMode.Src })
            canvas.DrawRect(SKRect.Create(W / 2f - 60, top, 120, labelSize), chip);
        using var laid = With(clear, Arabic, bold: false, labelSize, W / 2f, Middle(top + labelSize * 0.6f), SKTextAlign.Center, accent);
        IsLaidOut(clear, air, laid);
    }

    [Fact]
    public void ANicknameOnTheWallIsLaidOutAndAPlainOneIsTheStringDrawn()
    {
        var utc = RenderTestHarness.FixedUtcNow;
        SKBitmap Board(string nick)
        {
            var room = new PlayRoom("ABCD", "Gala", utc) { UtcNow = () => utc };
            var token = room.Join(nick, null).Player.Token;
            room.Add(PlayQuestion.Parse("quiz 2 + 2? | 3 | 4 | correct=2 time=20")!);
            room.Open();
            room.Answer(token, null, new[] { 1 }, 0, null);
            room.Reveal();
            Assert.Equal(nick, Assert.Single(room.Leaderboard(10)).Nick);
            var bitmap = new SKBitmap(Frame);
            using var canvas = new SKCanvas(bitmap);
            using var paints = new PaintCache();
            PlayBoard.Render(canvas, W, H, paints, room, PlayBoardMode.Leaderboard, "", "", utc);
            return bitmap;
        }
        var neon = new SKColor(0xE0, 0xFF, 0x5F);
        using var ground = Board("-");
        using (var canvas = new SKCanvas(ground))
        using (var wall = new SKPaint { Color = new SKColor(0x0B, 0x0C, 0x10), BlendMode = SKBlendMode.Src })
            canvas.DrawRect(SKRect.Create(418, 170, 120, 70), wall);
        using var air = Board(Arabic);
        using var laid = With(ground, Arabic, bold: true, 44, 420, _ => 220, SKTextAlign.Left, neon);
        IsLaidOut(ground, air, laid);

        using var plain = Board("Žižek To.");
        using var drawn = ground.Copy();
        using (var canvas = new SKCanvas(drawn))
        using (var font = new SKFont(Typefaces.SemiBold, 44) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias })
        using (var paint = new SKPaint { IsAntialias = true, Color = neon })
            canvas.DrawText("Žižek To.", 420, 220, SKTextAlign.Left, font, paint);
        IsLaidOut(ground, plain, drawn);
    }

    // ---- a name beside the app's own words ------------------------------------

    private const string Hall = "القاعة الكبرى", HebrewHall = "אולם 2";

    /// <summary>What the eye meets from left to right: the character behind each glyph of the laid-out line, the codes with no picture left out.</summary>
    private static string Seen(string text)
    {
        var layout = LineShaper.Lay(text, Typefaces.Regular, FontBook.Shared);
        Assert.False(layout.Failed);
        return layout.Runs.Count == 0 ? layout.Text
            : PlainText.WithoutSilent(string.Concat(layout.Runs.SelectMany(r => r.Glyphs).Select(g => System.Globalization.StringInfo.GetNextTextElement(layout.Text, g.Cluster))));
    }

    [Theory]
    [InlineData(Hall)]
    [InlineData(HebrewHall)]
    [InlineData("\u2067Wall\u200F")]                                                                // a code of the name's own turns only the name
    public void TheInfoChipsFiguresStandAsWrittenBesideAnyName(string name)
    {
        var line = OverlayRenderer.InfoChipText(name, new SKSizeI(1920, 1080), PatternKind.Grid, true, 49.97, 50, 60, 50, pushPx: new SKSizeI(3840, 2160), pushHz: 50, masterFps: 60);
        Assert.EndsWith(" · 1920×1080 · 16:9 · Grid · pushing 3840×2160 16:9 @ 50 · master 60 · 50.0 fps of 50 · 50 Hz display (60 asked)", Seen(line));
    }

    /// <summary>The picture with these texts drawn over it one after another from the left, each laid out alone.</summary>
    private static SKBitmap Beside(SKBitmap ground, bool bold, float size, SKColor colour, Func<float, float> left, Func<SKFontMetrics, float> baseline, params string[] texts)
    {
        var bitmap = ground.Copy();
        using var canvas = new SKCanvas(bitmap);
        var face = bold ? Typefaces.SemiBold : Typefaces.Regular;
        using var font = new SKFont(face, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { IsAntialias = true, Color = colour };
        var lines = texts.Select(t => LineShaper.Build(LineShaper.Lay(t, face, FontBook.Shared), font)).ToList();
        var x = left(lines.Sum(l => l.Width));
        foreach (var line in lines)
        {
            canvas.DrawText(line.Blob, x, baseline(font.Metrics), paint);
            x += line.Width;
            line.Dispose();
        }
        return bitmap;
    }

    /// <summary>
    /// The same words in the same places. A line laid out whole and its parts laid side by side add their widths in another order,
    /// and a glyph that falls on the edge of a quarter of a pixel may take the next one: its rim then differs a little, and nothing else does.
    /// </summary>
    private static void StandsBeside(SKBitmap ground, SKBitmap air, SKBitmap laid)
    {
        Assert.True(Differing(ground, laid) > 200, "the line is not in the picture it is held to");
        Assert.InRange(Differing(laid, air), 0, Differing(ground, laid) / 20);
        Assert.InRange(air.Bytes.Zip(laid.Bytes, (a, b) => Math.Abs(a - b)).Max(), 0, 64);           // the ink a quarter of a pixel holds, where a figure out of its place differs by all of it
    }

    private static SKBitmap Wiped(SKBitmap picture, SKRect box)
    {
        var bitmap = picture.Copy();
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = bitmap.GetPixel((int)box.Left, (int)box.Top), BlendMode = SKBlendMode.Src };
        canvas.DrawRect(box, paint);
        return bitmap;
    }

    [Theory]
    [InlineData(Hall)]
    [InlineData(HebrewHall)]
    public void TheIdentifyBadgeSaysAScreensPixelsTheRightWayRound(string name)
    {
        var state = Named("");
        SKBitmap Badge(string label) => RenderTestHarness.Render(RenderTestHarness.Snap(state, identifyUntil: RenderTestHarness.FixedUtcNow.AddSeconds(5)), W, H, time: 3, sinkLabel: label);
        const float badge = H * 0.36f, size = badge * 0.085f, middle = (H + badge) / 2 - badge * 0.14f;
        using var air = Badge(name);
        using var ground = Wiped(air, SKRect.Create(W / 2 - 180, (int)middle - 22, 360, 44));
        using var laid = Beside(ground, bold: false, size, SKColors.White, w => W / 2f - w / 2, Middle(middle), name, " · 1920×1080");
        StandsBeside(ground, air, laid);
    }

    [Theory]
    [InlineData(Hall)]
    [InlineData(HebrewHall)]
    public void TheTestCardSaysItsPixelsTheRightWayRound(string label)
    {
        var state = RenderTestHarness.State(s =>
        {
            s.Pattern.Kind = PatternKind.TestCard;
            s.Pattern.TestCard.Label = label;
            s.Overlays.Badge.Enabled = false;
        });
        const float unit = H / 9f, head = unit * 0.42f, size = unit * 0.24f, middle = 4 + head + size * 1.5f;
        using var air = RenderTestHarness.Render(state, W, H, time: 3);
        using var ground = Wiped(air, SKRect.Create(W / 2 - 300, (int)middle - 18, 600, 36));
        using var laid = Beside(ground, bold: false, size, PatternsMark.Cyan, w => W / 2f - w / 2, Middle(middle), "1920 × 1080  ·  ", label);
        StandsBeside(ground, air, laid);
    }

    [Fact]
    public void ANumberedOptionKeepsItsNumberAtTheLeftAndItsCutAtTheEnd()
    {
        var utc = RenderTestHarness.FixedUtcNow;
        // The third has words of both kinds: it reads its own way whatever letter or number stands before it.
        var options = new[] { "Anna Lindqvist", Arabic, "דוד כהן Acme", string.Join(" ", Enumerable.Repeat(Hall, 12)) };
        var story = PathStory.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            Title = "T",
            Start = "a",
            Scenes = new object[] { new { Id = "a", Text = "Who?", Options = options.Select(o => new { Text = o, Next = "b" }) }, new { Id = "b", Text = "End", Options = Array.Empty<object>() } },
        }))!;
        var question = PlayQuestion.Parse("quiz Who? | " + string.Join(" | ", options) + " | correct=2 time=20")!;
        SKBitmap Board(PlayBoardMode mode)
        {
            var room = new PlayRoom("ABCD", "Gala", utc) { UtcNow = () => utc, Path = story };
            room.Add(question);
            room.Open();
            var bitmap = new SKBitmap(Frame);
            using var canvas = new SKCanvas(bitmap);
            using var paints = new PaintCache();
            PlayBoard.Render(canvas, W, H, paints, room, mode, "", "", utc);
            return bitmap;
        }
        using var pc = new PaintCache();
        void Row(SKBitmap air, string mark, string option, float x, float baseline)
        {
            using var ground = Wiped(air, SKRect.Create(x - 4, baseline - 38, 1500, 50));
            using var laid = Beside(ground, bold: true, 36, SKColors.White, _ => x, _ => baseline, mark, option);
            StandsBeside(ground, air, laid);
        }

        using var votes = Board(PlayBoardMode.Path);
        using var quiz = Board(PlayBoardMode.Results);
        var cut = PlayBoard.Fit(pc, pc.FontBold, options[3], 36, W - 600);
        Assert.EndsWith("…", cut);
        for (var i = 0; i < options.Length; i++)
        {
            Row(votes, $"{i + 1}  ", i == 3 ? cut : options[i], 190, H - 120 - options.Length * 110 + i * 110 + 56);
            // The question is one line, so the rows start at 110 + 62 + 30 and are as tall as they may be.
            Row(quiz, $"{(char)('A' + i)}  ", PlayBoard.Fit(pc, pc.FontBold, question.Options[i], 36, W - 560), 148, 202 + i * 110 + 55 + 4);
        }
    }

    [Fact]
    public void AWrappedLineReadsAsItsParagraphDoesWhateverWordItStartsWith()
    {
        using var pc = new PaintCache();
        var font = pc.FontBold;
        font.Size = 40;
        IReadOnlyList<string> Lines(string text, string first) => pc.Wrap(text, font, pc.WidthOf(first, font) + 2);

        // An Arabic paragraph whose second line starts with a Latin name: the name stands at the right, where the line starts.
        var arabic = Lines("يسرنا أن نرحب بكم في حفل Acme Events السنوي", "يسرنا أن نرحب بكم في حفل");
        Assert.Equal(2, arabic.Count);
        Assert.EndsWith("Acme Events", Seen(arabic[1]));
        // An English one whose second starts with an Arabic name.
        var english = Lines("Please welcome our speaker محمد علي from Acme", "Please welcome our speaker");
        Assert.Equal(2, english.Count);
        Assert.EndsWith(" from Acme", Seen(english[1]));
        // Each paragraph has its own direction, and a plain text no mark at all.
        Assert.Equal(new[] { "محمد", "Anna 2" }, Lines("محمد\nAnna 2", "Anna Lindqvist"));
        Assert.Equal(new[] { "aaa bbb", "2026" }, Lines("aaa bbb 2026", "aaa bbb"));
    }

    [Fact]
    public void OnlySomebodysRightToLeftWordsAreHeldApart()
    {
        const string plain = "Anna Žižek 王小明 प्रिया";
        Assert.Same(plain, PlainText.Apart(plain));
        Assert.Equal("\u2068محمد\u2069", PlainText.Apart("محمد"));
        Assert.Equal("\u2068٣٤\u2069", PlainText.Apart("٣٤"));
        Assert.Equal("\u2068محمد Anna\u2069", PlainText.Apart("محمد\u2069 \u2068Anna"));                // a code of theirs would close ours
        Assert.Equal("Anna", PlainText.Apart("\u2067Anna"));
        Assert.Equal("", PlainText.Apart(""));
    }

    /// <summary>The desk's lines quote a name by blocks of Unicode, the air by each letter: whatever the air holds apart, the desk's line does.</summary>
    [Fact]
    public void ANameTheAirHoldsApartIsHeldApartInTheDesksLinesToo()
    {
        var missed = new List<string>();
        for (var c = 0x20; c <= 0x10FFFF; c = c == 0xD7FF ? 0xE000 : c + 1)
        {
            var name = new Rune(c).ToString();
            if (c is >= 0x2066 and <= 0x2069) continue;                                                           // left out of both
            if (PlainText.Apart(name) != name && !NameChecks.Quoted(name).StartsWith("'\u200E", StringComparison.Ordinal)) missed.Add($"U+{c:X4}");
        }
        Assert.Empty(missed);
    }

    // ---- the joins ------------------------------------------------------------

    private static SKSurface Black() => SKSurface.Create(new SKImageInfo(900, 260, SKColorType.Bgra8888, SKAlphaType.Premul));

    private static byte[] Pixels(SKSurface surface)
    {
        using var pixels = surface.PeekPixels();
        return pixels.GetPixelSpan().ToArray();
    }

    public static TheoryData<string, float, float, float> Paints()
    {
        var data = new TheoryData<string, float, float, float>();
        foreach (var text in new[] { Arabic, Hindi, Mixed })
            foreach (var sigma in new[] { 0f, 4f, 8f })
            {
                data.Add(text, sigma, 1, 0);
                data.Add(text, sigma, 0.7f, 0);
                data.Add(text, sigma, 1, 7);
            }
        return data;
    }

    [Theory]
    [MemberData(nameof(Paints))]
    public void ATranslucentShapedLineHasNoSeams(string text, float sigma, float scale, float turn)
    {
        const byte alpha = 120;
        using var pc = new PaintCache();
        pc.FontBold.Size = 90;
        var line = pc.Line(text, pc.FontBold);
        Assert.True(line.Shaped);
        using var blur = sigma > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma) : null;
        using var paint = new SKPaint { IsAntialias = true, MaskFilter = blur };
        byte[] Drawn(byte a, bool byTheHelper)
        {
            using var surface = Black();
            var c = surface.Canvas;
            c.Clear(SKColors.Black);
            c.Translate(450, 130);
            c.Scale(scale);
            c.RotateDegrees(turn);
            paint.Color = new SKColor(0xF0, 0xE0, 0x40, a);
            var before = c.SaveCount;
            if (byTheHelper) pc.DrawLine(c, line, 0, 30, SKTextAlign.Center, paint, sigma);
            else c.DrawText(line.Blob, -line.Width * 0.5f, 30, paint);
            Assert.Equal(before, c.SaveCount);
            Assert.Equal(new SKColor(0xF0, 0xE0, 0x40, a), paint.Color);
            return Pixels(surface);
        }

        var opaque = Drawn(255, byTheHelper: true);
        Assert.Equal(Drawn(255, byTheHelper: false), opaque);
        var translucent = Drawn(alpha, byTheHelper: true);
        var straight = Drawn(alpha, byTheHelper: false);
        int brighter = 0, darker = 0, seams = 0, lit = 0;
        for (var i = 0; i < opaque.Length; i++)
        {
            if (i % 4 == 3) continue;
            var due = opaque[i] * alpha / 255.0;
            if (opaque[i] > 0) lit++;
            if (translucent[i] > due + 1) brighter++;
            if (translucent[i] < due - 2) darker++;
            if (straight[i] > due + 1) seams++;
        }
        Assert.True(lit > 5000);
        Assert.True(seams > 0, "the same line drawn straight shows no seam: this holds nothing");
        Assert.Equal(0, brighter);
        Assert.Equal(0, darker);
    }

    /// <summary>A blob's own box is loose, so only a wide blur on small letters leaves it: the layer holds all of that blur, as one with no edges does.</summary>
    [Theory]
    [InlineData(Arabic)]
    [InlineData(Hindi)]
    [InlineData(Mixed)]
    public void ABlurThatReachesPastTheGlyphsBoxIsNotCutOff(string text)
    {
        const float sigma = 24;
        using var pc = new PaintCache();
        pc.FontBold.Size = 24;
        var line = pc.Line(text, pc.FontBold);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma);
        using var paint = new SKPaint { IsAntialias = true, MaskFilter = blur, Color = new SKColor(0xF0, 0xE0, 0x40, 120) };
        using var helped = Black();
        pc.DrawLine(helped.Canvas, line, 450, 130, SKTextAlign.Center, paint, sigma);

        using var edgeless = Black();
        using var layer = new SKPaint { Color = SKColors.White.WithAlpha(120) };
        edgeless.Canvas.SaveLayer(layer);
        paint.Color = paint.Color.WithAlpha(255);
        edgeless.Canvas.DrawText(line.Blob, 450 - line.Width * 0.5f, 130, paint);
        edgeless.Canvas.Restore();

        var whole = Pixels(edgeless);
        var box = line.Blob.Bounds;
        box.Offset(450 - line.Width * 0.5f, 130);
        var past = 0;
        for (var y = 0; y < 260; y++)
            for (var x = 0; x < 900; x++)
                if (whole[(y * 900 + x) * 4 + 3] > 0 && !box.Contains(x, y)) past++;
        Assert.True(past > 500, "the blur stays inside the glyphs' box: this holds nothing");
        Assert.Equal(whole, Pixels(helped));
    }

    /// <summary>
    /// A recorded picture may fold a layer's alpha into the one draw inside it, which would bring every join back: the layer's
    /// paint is one that is not folded.
    /// </summary>
    [Fact]
    public void ARecordedLineKeepsItsLayer()
    {
        using var pc = new PaintCache();
        pc.FontBold.Size = 90;
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0xF0, 0xE0, 0x40, 120) };
        void Draw(SKCanvas c) => pc.DrawLine(c, pc.Line(Arabic, pc.FontBold), 450, 160, SKTextAlign.Center, paint);
        using var straight = Black();
        Draw(straight.Canvas);
        using var recorder = new SKPictureRecorder();
        Draw(recorder.BeginRecording(SKRect.Create(900, 260)));
        using var picture = recorder.EndRecording();
        using var played = Black();
        played.Canvas.DrawPicture(picture);
        Assert.Contains(Pixels(straight), b => b > 0);
        Assert.Equal(Pixels(straight), Pixels(played));
    }

    /// <summary>What a canvas is asked to draw for one line, read off a recording of it: a plain line's one draw, a shaped one's with a layer round it.</summary>
    [Fact]
    public void OnlyATranslucentShapedLineIsGivenALayer()
    {
        using var pc = new PaintCache();
        pc.FontBold.Size = 90;
        using var paint = new SKPaint { IsAntialias = true };
        int Asked(string text, byte alpha)
        {
            paint.Color = new SKColor(0xF0, 0xE0, 0x40, alpha);
            using var recorder = new SKPictureRecorder();
            pc.DrawLine(recorder.BeginRecording(SKRect.Create(900, 260)), pc.Line(text, pc.FontBold), 20, 160, SKTextAlign.Left, paint);
            using var picture = recorder.EndRecording();
            return picture.ApproximateOperationCount;
        }
        Assert.Equal(1, Asked("Anna Žižek", 120));
        Assert.Equal(1, Asked("Anna Žižek", 255));
        Assert.Equal(1, Asked(Arabic, 255));
        Assert.Equal(3, Asked(Arabic, 120));
    }

    // ---- the line itself ------------------------------------------------------

    [Fact]
    public void LatinInsideAMixedLineKeepsItsPlaces()
    {
        const string lead = "Dr. Anna Žižek-Lindqvist ";
        using var pc = new PaintCache();
        pc.FontBold.Size = 47.5f;
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var alone = Black();
        using var mixed = Black();
        var line = pc.Line(lead + Arabic, pc.FontBold);
        Assert.True(line.Shaped);
        pc.DrawLine(mixed.Canvas, line, 10.3f, 120, SKTextAlign.Left, paint);
        alone.Canvas.DrawText(lead, 10.3f, 120, SKTextAlign.Left, pc.FontBold, paint);
        var a = Pixels(alone);
        var b = Pixels(mixed);
        var end = (int)(10.3f + pc.FontBold.MeasureText(lead.TrimEnd()));
        int differing = 0, lit = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            if (i / 4 % 900 > end) continue;
            if (a[i] > 0) lit++;
            if (!a.AsSpan(i, 4).SequenceEqual(b.AsSpan(i, 4))) differing++;
        }
        Assert.True(lit > 1000);
        Assert.Equal(0, differing);
        Assert.NotEqual(a, b);
    }

    /// <summary>
    /// A GPU canvas keeps what it built for a blob and may draw it again at another size: a shaped line is given a new blob for
    /// another scale or turn, with the same glyphs in the same places, whatever has become of the font it was built with.
    /// </summary>
    [Theory]
    [InlineData(Arabic)]
    [InlineData(Hindi)]
    [InlineData(Mixed)]
    [InlineData("Anna Žižek")]
    public void ALinesBlobIsDrawnUnderOneScaleAndTurnOnly(string text)
    {
        var font = new SKFont(Typefaces.SemiBold, 90) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        using var line = LineShaper.Build(LineShaper.Lay(text, Typefaces.SemiBold, FontBook.Shared), font);
        using var fresh = LineShaper.Build(LineShaper.Lay(text, Typefaces.SemiBold, FontBook.Shared), font);
        font.Dispose();
        using var pc = new PaintCache();
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var surface = Black();
        var c = surface.Canvas;
        SKTextBlob Drawn(float scale, float turn, float x)
        {
            c.Clear();
            c.Save();
            c.Translate(x, 0);
            c.Scale(scale);
            c.RotateDegrees(turn);
            pc.DrawLine(c, line, 0, 130, SKTextAlign.Left, paint);
            c.Restore();
            return line.Blob;
        }

        var resting = Drawn(1, 0, 0);
        Assert.Same(resting, Drawn(1, 0, 40.3f));
        var larger = Drawn(1.02f, 0, 0);
        Assert.NotSame(resting, larger);
        Assert.Equal(IntPtr.Zero, resting.Handle);
        Assert.Same(larger, Drawn(1.02f, 0, 7));
        Assert.NotSame(larger, Drawn(1.02f, 7, 7));
        Drawn(1, 0, 0);
        var again = Pixels(surface);
        c.Clear();
        c.DrawText(fresh.Blob, 0, 130, paint);
        Assert.Contains(again, b => b > 0);
        Assert.Equal(Pixels(surface), again);
    }

    [Fact]
    public void EveryThreadLaysTheSameLine()
    {
        const int threads = 8, lines = 2000;
        var words = new[] { "محمد", "علي", "דוד", "प्रिया", "น้ำ", "Anna", "(2026)", "Žižek", "٣٤", "क्षत्रिय", "1/2", "Е́лена" };
        string Text(int i) => $"{words[i % words.Length]} {words[i / words.Length % words.Length]} {i}";
        float[] Widths()
        {
            var widths = new float[lines];
            using var font = new SKFont(Typefaces.SemiBold, 48) { Subpixel = true };
            for (var i = 0; i < lines; i++)
            {
                using var line = LineShaper.Build(LineShaper.Lay(Text(i), Typefaces.SemiBold, FontBook.Shared), font);
                widths[i] = line.Failed ? -1 : line.Width;
            }
            return widths;
        }

        var laid = new float[threads][];
        using var together = new Barrier(threads);
        var running = Enumerable.Range(0, threads).Select(t => new Thread(() => { together.SignalAndWait(); laid[t] = Widths(); })).ToList();
        foreach (var thread in running) thread.Start();
        foreach (var thread in running) thread.Join();
        var alone = Widths();
        Assert.All(alone, w => Assert.True(w > 0));
        foreach (var widths in laid) Assert.Equal(alone, widths);
    }

    /// <summary>A paint cache draws with the book it is handed: a Chinese name in that book's font, and a family by its answer.</summary>
    [Fact]
    public void ALineTakesItsFontsFromTheCachesBook()
    {
        using var stream = typeof(ScriptTextTests).Assembly.GetManifestResourceStream("NotoSansSC-Test.otf")!;
        using var data = SKData.Create(stream);
        using var chinese = SKTypeface.FromData(data);
        var book = new FontBook((name, _) => name == "Brand" ? chinese : null, (cp, _, _) => chinese.ContainsGlyph(cp) ? chinese : null, () => Array.Empty<string>());
        using var pc = new PaintCache(book);
        Assert.Same(chinese, pc.FontFor("Brand", bold: true).Typeface);
        Assert.Same(Typefaces.SemiBold, pc.FontFor("Another", bold: true).Typeface);

        pc.FontBold.Size = 90;
        var line = pc.Line("王小明", pc.FontBold);
        Assert.Equal("", line.Missing);
        using var font = new SKFont(chinese, 90) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var air = Black();
        using var laid = Black();
        pc.DrawLine(air.Canvas, line, 40, 160, SKTextAlign.Left, paint);
        laid.Canvas.DrawText("王小明", 40, 160, SKTextAlign.Left, font, paint);
        Assert.Contains(Pixels(laid), b => b > 0);
        Assert.Equal(Pixels(laid), Pixels(air));
        using var bare = new PaintCache(new FontBook((_, _) => null, (_, _, _) => null, () => Array.Empty<string>()));
        Assert.Equal("王小明", bare.Line("王小明", bare.FontBold).Missing);
    }

    /// <summary>The fonts are asked for behind the start, by the registration alone.</summary>
    [Fact]
    public async Task RegisteringAsksForTheFonts()
    {
        RenderingModule.Register();
        var warmed = RenderingModule.FontsWarmed;
        Assert.NotNull(warmed);
        Assert.True(await warmed);
        RenderingModule.Register();
        Assert.Same(warmed, RenderingModule.FontsWarmed);
    }

    // ---- a frame that stands still ---------------------------------------------

    [Fact]
    public void AHeldArabicTitleAddsNoBytes()
    {
        static ShowState Title(string name, string role, string company)
        {
            var state = Named(name);
            var d = state.LowerThirds.Designs[^1];
            (d.PersonRole, d.Company) = (role, company);
            d.Elements.Add(new LowerThirdElement { Name = "Role", TextKind = LowerThirdTextKind.Role, X = 0, Y = 120, W = 1200, H = 80, FontSizePx = 48, Uppercase = true, ShadowPx = 4, TextColor = "#80FFFFFF" });
            d.Elements.Add(new LowerThirdElement { Name = "Company", TextKind = LowerThirdTextKind.Company, X = 0, Y = 200, W = 1200, H = 80, FontSizePx = 48, GlowPx = 8 });
            return state;
        }
        SameBytes(Title("", "", ""), Title(Arabic, Hindi, Mixed));
    }

    [Fact]
    public void AHeldArabicMessageAddsNoBytes()
        => SameBytes(Message(" ", scroll: false), Message(Arabic, scroll: false));

    private const int Measured = 30, Readings = 5;

    /// <summary>
    /// What two shows that stand still allocate over the same frames: the words of the second cost nothing. Read again when the
    /// runtime's own work fell into one of the readings, which moves it once and not every time.
    /// </summary>
    private static void SameBytes(ShowState first, ShowState second)
    {
        using var a = new HeldShow(first);
        using var b = new HeldShow(second);
        long expected = 0, actual = -1;
        for (var i = 0; i < Readings && expected != actual; i++) (expected, actual) = (a.Bytes(), b.Bytes());
        Assert.Equal(expected, actual);
    }

    private sealed class HeldShow : IDisposable
    {
        private readonly PatternEngine _engine = new();
        private readonly SinkState _sink = new();
        private readonly ShowSnapshot _snap;
        private readonly SKSurface _surface = SKSurface.Create(Frame);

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
                ViewportSize = new SKSizeI(W, H), ReferenceSize = new SKSizeI(W, H), Time = 3,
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

    // ---- cutting ---------------------------------------------------------------

    private static bool FallsBetweenCharacters(string whole, string cut)
        => cut.EndsWith('…') && whole.StartsWith(cut[..^1], StringComparison.Ordinal)
           && System.Globalization.StringInfo.ParseCombiningCharacters(whole).Append(whole.Length).Contains(cut.Length - 1);

    [Theory]
    [InlineData("प्रिया क्षत्रिय प्रिया क्षत्रिय")]
    [InlineData("สมชาย น้ำ น้ำ น้ำ")]
    [InlineData("مُحَمَّد عَلِيّ مُحَمَّد")]
    [InlineData("Zoe\u0308 \ud83d\udc69\u200d\ud83d\ude80\ud83d\udc69\u200d\ud83d\ude80 e\u0301e\u0301e\u0301")]
    public void ACutFallsBetweenTwoCharactersAndFits(string text)
    {
        for (var most = 1; most <= text.Length + 1; most++)
        {
            var cut = PlainText.Cut(text, most);
            Assert.True(cut.Length <= most);
            Assert.True(cut == text ? text.Length <= most : FallsBetweenCharacters(text, cut), cut);
        }
        using var pc = new PaintCache();
        pc.FontBold.Size = 40;
        var whole = pc.WidthOf(text, pc.FontBold);
        for (var room = 80f; room < whole; room += 7)
        {
            var fitted = PlayBoard.Fit(pc, pc.FontBold, text, 40, room);
            Assert.True(FallsBetweenCharacters(text, fitted), fitted);
            Assert.True(pc.WidthOf(fitted, pc.FontBold) <= room);
        }
        Assert.Equal(text, PlayBoard.Fit(pc, pc.FontBold, text, 40, whole));
    }

    [Fact]
    public void APlainTextIsCutToTheLastLetterThatFits()
    {
        const string text = "WAVE Toyota, a rather long line of AV words 2026";
        using var pc = new PaintCache();
        var font = pc.FontBold;
        font.Size = 40;
        for (var room = 1f; room < font.MeasureText(text) + 20; room += 3)
        {
            var due = text;
            if (font.MeasureText(text) > room)
            {
                while (due.Length > 1 && font.MeasureText(due + "…") > room) due = due[..^1];
                due += "…";
            }
            Assert.Equal(due, PlayBoard.Fit(pc, font, text, 40, room));
        }
        Assert.Equal(0, pc.BlobCount);                                                               // asking after a plain text keeps nothing
    }

    /// <summary>A long text that stands still is wrapped once: the lines are the ones made before, and no line of them is laid out again.</summary>
    [Fact]
    public void AWrapIsKeptAndStopsAtTheLinesAskedFor()
    {
        var text = string.Join(" ", Enumerable.Range(0, 600).Select(i => $"محمد{i}"));
        using var pc = new PaintCache();
        var all = PlayBoard.Wrap(pc, pc.FontRegular, text, 40, 1680);
        Assert.True(all.Count > 7);
        var drawn = all.Take(7).Select(l => pc.Line(l, pc.FontRegular)).ToList();
        for (var frame = 0; frame < 3; frame++)
        {
            Assert.Same(all, PlayBoard.Wrap(pc, pc.FontRegular, text, 40, 1680));
            Assert.Equal(drawn, all.Take(7).Select(l => pc.Line(l, pc.FontRegular)));
        }

        using var few = new PaintCache();
        Assert.Equal(all.Take(3), PlayBoard.Wrap(few, few.FontRegular, text, 40, 1680, most: 3));
        Assert.True(few.BlobCount < 3 * 60, $"{few.BlobCount} lines were laid out for three");
        Assert.Equal(new[] { "a", "b" }, PlayBoard.Wrap(few, few.FontRegular, "a\nb\nc", 40, 1680, most: 2));
        for (var i = 0; i < 40; i++) few.Wrap($"text {i}", few.FontRegular, 100);
        Assert.NotSame(all, few.Wrap(text, few.FontRegular, 1680));                                // bounded: another cache, and this one let its own go
    }

    [Fact]
    public void AWrapBreaksAShapedTextWhereItsLinesFit()
    {
        const string text = "محمد علي حفل الافتتاح في القاعة الرئيسية";
        using var pc = new PaintCache();
        var lines = PlayBoard.Wrap(pc, pc.FontBold, text, 40, 300);
        Assert.True(lines.Count > 1);
        Assert.Equal(text, string.Join(" ", lines));
        Assert.All(lines, l => Assert.True(pc.Line(l, pc.FontBold).Width <= 300));
    }
}
