using System.Buffers.Binary;
using System.Globalization;
using Patterns.Rendering;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A line laid out in any script: the glyphs and their places against a written record, the plain draw kept for every text it
/// already drew right, and what the line says of itself when a letter has no font or the layout fails. The fonts are the ones
/// that travel with the app and, for Chinese, a test font handed in as the machine's answer, so every machine reads the same.
/// </summary>
/// <remarks>
/// Assets/NotoSansSC-Test.otf is Noto Sans SC Regular 2.004 cut to 王小明中文名字李雷张伟欧阳 by fontTools 4.69.1:
/// <c>pyftsubset NotoSansSC-Regular.otf --text=王小明中文名字李雷张伟欧阳 --name-IDs='*' --notdef-outline</c>, from notofonts/noto-cjk
/// Sans/SubsetOTF/SC (SHA-256 of the source faa6c9df652116dde789d351359f3d7e5d2285a2b2a1f04a2d7244df706d5ea9). Its licence
/// file is beside it, and it does not ship.
/// </remarks>
public class LineShaperTests
{
    private static readonly SKTypeface Chinese = Load("NotoSansSC-Test.otf");

    private static SKTypeface Load(string name)
    {
        using var stream = typeof(LineShaperTests).Assembly.GetManifestResourceStream(name)!;
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data);
    }

    /// <summary>A machine with no family of any name and one Chinese font.</summary>
    private static FontBook Book() => new((_, _) => null, (cp, _, _) => Chinese.ContainsGlyph(cp) ? Chinese : null, () => Array.Empty<string>());

    /// <summary>A machine with nothing but what travels with the app.</summary>
    private static FontBook BareBook() => new((_, _) => null, (_, _, _) => null, () => Array.Empty<string>());

    private static SKFont FontOf(SKTypeface face, float size = 61) => new(face, size) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };

    // ---- the record -----------------------------------------------------------

    private static readonly string[] Lines =
    {
        "محمد علي", "דוד כהן 12", "प्रिया क्षत्रिय", "สมชาย น้ำ", "王小明", "Dr. محمد (Acme GmbH) 2026",
    };

    /// <summary>A layout in words: a line per run, from left to right, and each glyph as its id, its cluster, its advance and its offsets in ems.</summary>
    private static List<string> Record()
    {
        var words = new List<string>();
        foreach (var asked in new[] { Typefaces.Regular, Typefaces.SemiBold })
            foreach (var line in Lines)
            {
                var layout = LineShaper.Lay(line, asked, Book());
                Assert.False(layout.Failed, line);
                Assert.Equal("", layout.Missing);
                words.Add(string.Create(CultureInfo.InvariantCulture, $"= {asked.FontWeight} {line}"));
                foreach (var run in layout.Runs)
                {
                    // A font manager may name a heavy face as a family of its own, and the files spell that name two ways.
                    var family = run.Face.FamilyName.Replace(" SemiBold", "", StringComparison.Ordinal).Replace(" SemBd", "", StringComparison.Ordinal).Replace(' ', '-');
                    var glyphs = run.Glyphs.Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Id} {g.Cluster} {g.AdvanceEm:0.0000} {g.XEm:0.0000} {g.YEm:0.0000}"));
                    words.Add(string.Create(CultureInfo.InvariantCulture, $"{family} {run.Face.FontWeight} {(run.RightToLeft ? "right-to-left" : "left-to-right")} {(run.AsDrawn ? "as-drawn" : "shaped")} | {string.Join(" | ", glyphs)}"));
                }
            }
        return words;
    }

    private static bool Same(string expected, string actual)
    {
        var a = expected.Split(' ');
        var b = actual.Split(' ');
        return a.Length == b.Length && a.Zip(b).All(pair => pair.First == pair.Second
            || (double.TryParse(pair.First, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(pair.Second, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && pair.First.Contains('.') && Math.Abs(x - y) <= 0.001));
    }

    [Fact]
    public void FiveScriptsAndAMixedLineAreLaidOutAsWritten()
    {
        using var stream = typeof(LineShaperTests).Assembly.GetManifestResourceStream("LaidLines.txt")!;
        using var reader = new StreamReader(stream);
        var written = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').ToList();
        var laid = Record();
        Assert.True(written.Count == laid.Count && written.Zip(laid).All(p => Same(p.First, p.Second)), "The layouts now read:\n" + string.Join("\n", laid));
    }

    [Fact]
    public void LettersJoinAndConjunctsForm()
    {
        var arabic = Assert.Single(LineShaper.Lay("محمد", Typefaces.SemiBold, Book()).Runs);
        Assert.True(arabic.RightToLeft);
        Assert.Equal(4, arabic.Glyphs.Count);
        Assert.Equal(new[] { 3, 2, 1, 0 }, arabic.Glyphs.Select(g => g.Cluster));                 // the last letter stands leftmost
        Assert.All(arabic.Glyphs, g => Assert.NotEqual(arabic.Face.GetGlyph("محمد"[g.Cluster]), g.Id));

        var hindi = Assert.Single(LineShaper.Lay("प्रिया", Typefaces.SemiBold, Book()).Runs);
        Assert.False(hindi.RightToLeft);
        Assert.Equal(4, hindi.Glyphs.Count);
    }

    // ---- the plain draw kept --------------------------------------------------

    [Theory]
    [InlineData("Anna Lindqvist")]
    [InlineData("Zoë Łukasz Çağrı")]
    [InlineData("Nguyễn Văn Đức")]
    [InlineData("Мария Иванова")]
    [InlineData("Ελένη Παπαδοπούλου")]
    [InlineData("-> 3x4 (A) 10:30 +")]
    [InlineData(" x ")]
    [InlineData("")]
    public void ATextTheFontDrawsRightIsLeftAlone(string text)
    {
        var refuses = new FontBook((_, _) => throw new InvalidOperationException("asked"), (_, _, _) => throw new InvalidOperationException("asked"), () => throw new InvalidOperationException("asked"));
        var layout = LineShaper.Lay(text, Typefaces.SemiBold, refuses);
        Assert.Same(text, layout.Text);
        Assert.Empty(layout.Runs);
        Assert.False(layout.Failed);
        using var font = FontOf(Typefaces.SemiBold);
        using var line = LineShaper.Build(layout, font);
        Assert.False(line.Shaped);
        Assert.Equal(font.MeasureText(text), line.Width);
        Assert.Equal("", line.Missing);
    }

    [Theory]
    [InlineData("Zoe\u0308 Nguye\u0302\u0303n", "Zoë Nguyễn")]                                     // accents typed as marks of their own
    [InlineData("Anna\u200B Lindqvist", "Anna Lindqvist")]
    [InlineData("\u200EAnna\u00AD Lind\uFE0Fqvist\u200D", "Anna Lindqvist")]
    [InlineData("Anna\tLindqvist\n", "Anna Lindqvist ")]
    public void ATextThatIsPlainOnceCleanedDrawsAsTheCleanOne(string typed, string clean)
    {
        var layout = LineShaper.Lay(typed, Typefaces.SemiBold, Book());
        Assert.Equal(clean, layout.Text);
        Assert.Empty(layout.Runs);
        using var font = FontOf(Typefaces.SemiBold);
        using var line = LineShaper.Build(layout, font);
        Assert.Equal(font.MeasureText(clean), line.Width);
        using var drawn = Picture(canvas => canvas.DrawText(line.Blob, 20.3f, 90, White));
        using var asked = Picture(canvas => canvas.DrawText(clean, 20.3f, 90, SKTextAlign.Left, font, White));
        Assert.True(drawn.GetPixelSpan().SequenceEqual(asked.GetPixelSpan()), $"'{typed}' and '{clean}' are two pictures");
    }

    [Fact]
    public void AFeedLongerThanTheShaperTakesDrawsAsItStands()
    {
        var feed = string.Concat(Enumerable.Repeat("محمد ", LineShaper.LongestShaped / 5 + 1));
        Assert.True(feed.Length > LineShaper.LongestShaped);
        var layout = LineShaper.Lay(feed, Typefaces.Regular, Book());
        Assert.Same(feed, layout.Text);
        Assert.Empty(layout.Runs);
        Assert.False(layout.Failed);
        Assert.NotEmpty(LineShaper.Lay(feed[..LineShaper.LongestShaped], Typefaces.Regular, Book()).Runs);
    }

    [Theory]
    [InlineData("محمد ", "11:47:10")]
    [InlineData("สมชาย ", "11:47:10")]
    [InlineData("प्रिया ", "10:30 - 11:17")]
    [InlineData("สมชาย ", "2017")]
    [InlineData("王小明", " 11:47:10")]
    [InlineData("محمد ", "Anna 1\u20442")]                                                          // the shaper would make a fraction of it
    [InlineData("प्रिया ", "1\u20442")]
    [InlineData("محمد ", "\u200EAVATAR To. ffi")]
    public void WhatTheAskedFontDrawsStandsAsItDoesAlone(string lead, string text)
    {
        foreach (var asked in new[] { Typefaces.Regular, Typefaces.SemiBold })
        {
            var alone = PlainText.WithoutSilent(text);
            var glyphs = LineShaper.Lay(lead + text, asked, Book()).Runs.Where(r => ReferenceEquals(r.Face, asked)).SelectMany(r =>
            {
                Assert.True(r.AsDrawn);
                return r.Glyphs;
            }).ToArray();
            Assert.Equal(asked.GetGlyphs(alone), glyphs.Select(g => g.Id));
            using var font = new SKFont(asked, asked.UnitsPerEm) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };
            Assert.Equal(font.MeasureText(alone) / asked.UnitsPerEm, glyphs.Sum(g => g.AdvanceEm), 3);
        }
    }

    // ---- what a line says of itself -------------------------------------------

    [Theory]
    [InlineData('\u200B')]
    [InlineData('\u200D')]
    [InlineData('\u200E')]
    [InlineData('\uFE0F')]
    [InlineData('\u3164')]                                                                         // from here on the shaper hides none of them itself
    [InlineData('\u115F')]
    [InlineData('\uFFA0')]
    [InlineData('\uFFF9')]
    public void ACharacterWithNoPictureIsNeverMissing(char silent)
    {
        foreach (var line in new[] { $"An{silent}na", $"مح{silent}مد", $"प्रि{silent}या", $"Dr. {silent}محمد" })
        {
            var layout = LineShaper.Lay(line, Typefaces.SemiBold, BareBook());
            Assert.Equal("", layout.Missing);
            Assert.DoesNotContain(layout.Runs.SelectMany(r => r.Glyphs), g => g.Id == 0);            // and no box stands in its place
        }
    }

    [Theory]
    [InlineData("王小明", "王小明")]
    [InlineData("王小明 (王明)", "王小明")]                                                          // each letter once
    [InlineData("محمد 王", "王")]
    [InlineData("\u200F\u064B\u0301", "\u064B\u0301")]                                            // the shaper counts the marks to the silent character before them
    public void ALetterNoFontDrawsIsNamed(string text, string missing)
    {
        var layout = LineShaper.Lay(text, Typefaces.SemiBold, BareBook());
        Assert.Equal(missing, layout.Missing);
        Assert.False(layout.Failed);
        using var font = FontOf(Typefaces.SemiBold);
        using var line = LineShaper.Build(layout, font);
        Assert.Equal(missing, line.Missing);
        Assert.True(line.Shaped);
        Assert.True(line.Width > 0);
    }

    [Fact]
    public void AThrowingFontManagerIsAFailureTheLineSaysAndStillDraws()
    {
        var broken = new FontBook((_, _) => null, (_, _, _) => throw new InvalidOperationException("the font manager fell over"));
        var layout = LineShaper.Lay("Anna 王小明", Typefaces.SemiBold, broken);
        Assert.True(layout.Failed);
        Assert.Empty(layout.Runs);
        using var font = FontOf(Typefaces.SemiBold);
        using var line = LineShaper.Build(layout, font);
        Assert.True(line.Failed);
        Assert.Equal(font.MeasureText("Anna 王小明"), line.Width);
        Assert.False(LineShaper.Lay("Anna محمد", Typefaces.SemiBold, broken).Failed);              // the carried fonts need no manager
    }

    [Fact]
    public void HalfAPairNeverBlanksALineThatIsDrawnPlainly()
    {
        var broken = new FontBook((_, _) => null, (_, _, _) => throw new InvalidOperationException("the font manager fell over"));
        using var font = FontOf(Typefaces.SemiBold);
        foreach (var text in new[] { "Anna 王\uD800", new string('a', LineShaper.LongestShaped) + "\uD800" })
        {
            var layout = LineShaper.Lay(text, Typefaces.SemiBold, broken);
            Assert.Empty(layout.Runs);
            using var line = LineShaper.Build(layout, font);
            Assert.True(line.Width >= font.MeasureText(text[..^1]), $"{text.Length} characters are {line.Width} wide");
        }
    }

    [Fact]
    public void AMarkNoTextMayHoldDoesNotStopTheLayout()
    {
        var layout = LineShaper.Lay("محمد\uFFFE", Typefaces.SemiBold, BareBook());
        Assert.False(layout.Failed);
        Assert.Equal(LineShaper.Lay("محمد", Typefaces.SemiBold, BareBook()).Runs[0].Glyphs.Select(g => g.Id), layout.Runs.Single(r => r.RightToLeft && r.Glyphs.Count == 4).Glyphs.Select(g => g.Id));
    }

    // ---- which font -----------------------------------------------------------

    [Fact]
    public void ABorrowedFontKeepsItsStopsAndGivesBackDigitsAndBrackets()
    {
        var layout = LineShaper.Lay("प्रिया, शर्मा (Acme) 20", Typefaces.SemiBold, BareBook());
        string FaceOver(int unit) => layout.Runs.Single(r => r.Glyphs.Any(g => g.Cluster == unit)).Face.FamilyName;
        Assert.StartsWith("Noto Sans Devanagari", FaceOver(layout.Text.IndexOf(',')), StringComparison.Ordinal);
        Assert.StartsWith("Noto Sans Devanagari", FaceOver(layout.Text.IndexOf(' ')), StringComparison.Ordinal);
        Assert.StartsWith("Inter", FaceOver(layout.Text.IndexOf('(')), StringComparison.Ordinal);
        Assert.StartsWith("Inter", FaceOver(layout.Text.IndexOf(')')), StringComparison.Ordinal);
        Assert.StartsWith("Inter", FaceOver(layout.Text.IndexOf('2')), StringComparison.Ordinal);
        layout = LineShaper.Lay("\"प्रिया\" शर्मा", Typefaces.SemiBold, BareBook());
        Assert.StartsWith("Inter", FaceOver(0), StringComparison.Ordinal);
        Assert.StartsWith("Inter", FaceOver(layout.Text.LastIndexOf('"')), StringComparison.Ordinal);   // both halves of a pair by one hand
    }

    [Fact]
    public void ABrandFontWithoutALetterBorrowsTheBuiltInOneFirst()
    {
        var layout = LineShaper.Lay("Łukasz 10 王", Chinese, BareBook());
        Assert.Equal("", layout.Missing);
        Assert.Same(Chinese, layout.Runs[^1].Face);
        Assert.All(layout.Runs.SkipLast(1), r => Assert.Same(Typefaces.Regular, r.Face));
        Assert.StartsWith("Noto Sans Arabic", LineShaper.Lay("محمد", Chinese, BareBook()).Runs[0].Face.FamilyName, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\uFA19", "\uFA19")]                                                               // no font has either form: the one typed is named
    [InlineData("\uF9E1", "")]                                                                     // 李 in its other form, which only the unified one can stand in for
    public void AnotherFormOfACharacterStaysAsTypedAndTheUnifiedOneStandsInForItLast(string typed, string missing)
    {
        var asked = new List<int>();
        var book = new FontBook((_, _) => null, (cp, _, _) => { asked.Add(cp); return Chinese.ContainsGlyph(cp) ? Chinese : null; }, () => Array.Empty<string>());
        var layout = LineShaper.Lay(typed + "王", Typefaces.SemiBold, book);
        Assert.Equal(typed + "王", layout.Text);
        Assert.Equal(missing, layout.Missing);
        var unified = char.ConvertToUtf32(typed.Normalize(), 0);
        Assert.Contains(typed[0], asked);                                                          // the machine is asked for the form typed
        Assert.DoesNotContain(unified, asked.TakeWhile(cp => cp != typed[0]));                     // and before the other
        if (missing.Length == 0) Assert.Equal(Chinese.GetGlyph(unified), layout.Runs[0].Glyphs[0].Id);
    }

    [Fact]
    public void AHeavyLineTakesTheHeavyCarriedFace()
    {
        Assert.Equal(400, LineShaper.Lay("محمد", Typefaces.Regular, BareBook()).Runs[0].Face.FontWeight);
        Assert.Equal(600, LineShaper.Lay("محمد", Typefaces.SemiBold, BareBook()).Runs[0].Face.FontWeight);
    }

    [Theory]
    [InlineData("王小明", "Microsoft YaHei UI", 0x4E2D, "zh-Hans")]
    [InlineData("山田たろう", "Yu Gothic UI", 0x4E2D, "ja")]                                       // Han beside kana is Japanese
    [InlineData("たろう", "Yu Gothic UI", 0x3042, "ja")]
    [InlineData("김민준", "Malgun Gothic", 0xAC00, "ko")]
    [InlineData("ঢাকা", null, 0x995, null)]                                                       // Windows' families by name are for the scripts too large to carry
    public void TheMachinesFontIsAskedByNameThenByTheScriptsLetter(string text, string? family, int letter, string? language)
    {
        var names = new List<string>();
        var letters = new List<(int, string?)>();
        var book = new FontBook((name, _) => { names.Add(name); return Chinese; }, (cp, _, spoken) => { letters.Add((cp, spoken)); return null; });
        var layout = LineShaper.Lay(text, Typefaces.SemiBold, book);
        Assert.Equal(family, names.FirstOrDefault());
        Assert.Equal((letter, language), letters[0]);
        Assert.NotEqual("", layout.Missing);                                                       // an answer under another name is a substitute, and does not count
        var asks = names.Count + letters.Count;
        LineShaper.Lay(text, Typefaces.SemiBold, book);
        Assert.Equal(asks, names.Count + letters.Count);                                           // no answer is an answer, and is kept
    }

    [Theory]
    [InlineData("\uF8FF")]                                                                         // private: another font's is another picture
    [InlineData("\u0378")]                                                                         // unassigned: a font that draws it draws its number
    public void ACharacterOfNoScriptIsNotAskedOfTheMachine(string text)
    {
        var asked = 0;
        var book = new FontBook((_, _) => null, (_, _, _) => { asked++; return Chinese; });
        Assert.Equal(text, LineShaper.Lay(text, Typefaces.SemiBold, book).Missing);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void AFamilyIsHereOnlyUnderItsOwnName()
    {
        var asks = 0;
        var book = new FontBook((name, _) => { asks++; return name == "Gone" ? null : Chinese; }, families: () => new[] { "Listed Another Way" });
        Assert.True(book.Has(""));                                                                 // the built-in face
        Assert.True(book.Has(Chinese.FamilyName.ToUpperInvariant()));
        Assert.True(book.Has("listed another way"));
        Assert.False(book.Has("Gotham"));                                                          // answered with a substitute
        Assert.False(book.Has("Gone"));
        Assert.Equal(4, asks);
        Assert.False(book.Has("Gotham"));
        Assert.Equal(4, asks);
    }

    [Fact]
    public void TheBuiltInFaceIsHereByItsOwnNameAndAManagerThatThrowsHasNothing()
    {
        var bare = new FontBook((_, _) => null, families: () => Array.Empty<string>());
        Assert.True(bare.Has("Inter"));                                                            // drawn in the font asked for, carried
        Assert.True(bare.Has("inter"));
        Assert.Equal("Inter", bare.Family("Inter", bold: false).FamilyName);
        Assert.False(bare.Has("Inter Tight"));
        var substitutes = new FontBook((_, _) => Chinese, families: () => Array.Empty<string>());
        Assert.False(substitutes.Has("Inter"));                                                    // the air draws the substitute then
        var asks = 0;
        var broken = new FontBook((_, _) => { asks++; throw new InvalidOperationException("fell over"); });
        Assert.False(broken.Has("Gotham"));
        Assert.True(broken.Has("Inter"));
        Assert.False(broken.Has("Gotham"));
        Assert.Equal(3, asks);
    }

    [Fact]
    public void AFamilyTheMachineDoesNotAnswerIsTheBuiltInFace()
    {
        var asks = 0;
        var book = new FontBook((name, _) => { asks++; return name switch { "Broken" => throw new InvalidOperationException("fell over"), "Gone" => null, _ => Chinese }; });
        Assert.Same(Typefaces.Regular, book.Family("", bold: false));
        Assert.Same(Typefaces.SemiBold, book.Family(" ", bold: true));
        Assert.Equal(0, asks);
        Assert.Same(Typefaces.SemiBold, book.Family("Gone", bold: true));
        Assert.Same(Typefaces.Regular, book.Family("Broken", bold: false));
        Assert.Same(Chinese, book.Family("Brand", bold: false));
        Assert.Same(Chinese, book.Family("Brand", bold: false));
        Assert.Equal(3, asks);
        for (var i = 0; i < 300; i++) Assert.Same(Chinese, book.Family(string.Create(CultureInfo.InvariantCulture, $"Family {i}"), bold: false));
        Assert.Same(Chinese, book.Family("Brand", bold: false));                                   // the table was emptied on the way: asked once more, and the same
        Assert.Equal(304, asks);
    }

    [Fact]
    public void AWarmedBookHasAskedForEveryScriptAlready()
    {
        var asks = 0;
        var book = new FontBook((_, _) => { asks++; return null; }, (cp, _, _) => { asks++; return Chinese.ContainsGlyph(cp) ? Chinese : null; });
        book.Warm();
        var warmed = asks;
        Assert.True(warmed > 0);
        // The machine's own families come in weights the built-in faces do not have; a bold one is 700.
        foreach (var asked in new[] { Typefaces.Regular, Typefaces.SemiBold, Weighing(300), Weighing(500), Weighing(700), Weighing(900) })
            foreach (var line in new[] { "محمد علي", "王小明", "김민준", "たろう" }) Assert.False(LineShaper.Lay(line, asked, book).Failed);
        Assert.Equal(warmed, asks);
    }

    /// <summary>The machine's fonts failing costs their own lines alone: every other is asked for, the carried faces before any of them, and the failures are told at the end.</summary>
    [Fact]
    public void AWarmUpWhoseMachineFailsStillAsksForEverything()
    {
        var names = new List<string>();
        var book = new FontBook((name, _) => { names.Add(name); throw new InvalidOperationException(name); }, (cp, _, _) => Chinese.ContainsGlyph(cp) ? Chinese : null);
        var told = Assert.Throws<AggregateException>(book.Warm);
        Assert.Equal(new[] { "Malgun Gothic", "Microsoft JhengHei UI", "Microsoft YaHei", "Microsoft YaHei UI", "Yu Gothic", "Yu Gothic UI" }, names.Distinct().Order(StringComparer.Ordinal));
        Assert.True(told.InnerExceptions.Count >= 12);                                             // each name in both weights
    }

    /// <summary>The built-in face as a font of another weight: the same file with that weight in its OS/2 table.</summary>
    private static SKTypeface Weighing(ushort weight)
    {
        var assembly = typeof(Typefaces).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Inter-Regular.ttf", StringComparison.Ordinal)))!;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(4)); i++)
        {
            var entry = file.AsSpan(12 + i * 16, 16);
            if (!entry[..4].SequenceEqual("OS/2"u8)) continue;
            BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan((int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]) + 4), weight);
        }
        using var data = SKData.CreateCopy(file);
        var face = SKTypeface.FromData(data);
        Assert.Equal(weight, face.FontWeight);
        return face;
    }

    /// <summary>A new font on the air waits for the characters of its line and not for all it may hold.</summary>
    [Fact]
    public void APlainLineReadsThePagesOfItsOwnLettersOnly()
    {
        var fresh = Weighing(700);
        var tables = FaceTables.Of(fresh);
        Assert.Equal(0, tables.PagesRead);
        Assert.Empty(LineShaper.Lay("Anna Lindqvist", fresh, BareBook()).Runs);
        Assert.Equal(1, tables.PagesRead);
        Assert.Empty(LineShaper.Lay("Anna Žižek — Мария", fresh, BareBook()).Runs);
        Assert.Equal(4, tables.PagesRead);                                                         // the first two, the punctuation's and the Cyrillic one
        for (var c = 0; c < 0x10000; c++)
            Assert.Equal(PlainText.InPlainSet(c) && Typefaces.Regular.GetGlyph(c) != 0, tables.IsSimple(((char)c).ToString()));
        Assert.Equal(256, tables.PagesRead);
    }

    // ---- the characters -------------------------------------------------------

    [Fact]
    public void TheTextIsCleanedOfWhatNoFontDraws()
    {
        const string plain = "Anna Lindqvist";
        Assert.Same(plain, PlainText.Clean(plain));
        Assert.Same(plain, PlainText.WithoutSilent(plain));
        Assert.Equal("a\uFFFDb", PlainText.Clean("a\uD800b"));                                     // half a pair, which normalising would throw on
        Assert.Equal("\uFFFD\u00EB", PlainText.Clean("\uDC00e\u0308"));
        Assert.Equal("محمد\uFFFD", PlainText.Clean("محمد\uFFFE"));                                 // a byte order mark read backwards, which it throws on too
        Assert.Equal("\u00EB\uFA19\u8C37\U0002F800\u00EB", PlainText.Clean("e\u0308\uFA19\u8C37\U0002F800e\u0308"));   // a name keeps the form it was typed in
        Assert.Equal("a b c d e", PlainText.Clean("a\tb\nc\u0085d\u2028e"));
        Assert.Equal("👍ab", PlainText.WithoutSilent("👍\uFE0Fa\u200Bb\U000E0041"));
    }

    [Fact]
    public void ThePlainSetHoldsNoMarkJoinerControlOrRightToLeftLetter()
    {
        foreach (var plain in new[] { ' ', '~', 0xA0, 'ë', 'Ł', 'Я', 'Ω', 'ễ', 0x20AC, 0x3042, 0x4E2D, 0xAC00, 0xFF21 }) Assert.True(PlainText.InPlainSet(plain), plain.ToString("X4", CultureInfo.InvariantCulture));
        foreach (var other in new[] { 0x1F, 0x7F, 0xAD, 0x301, 0x5D0, 0x628, 0x915, 0xE01, 0x200B, 0x200E, 0x202B, 0x2066, 0x3099, 0xD800, 0xE000, 0xFE0F, 0xFFFD, 0x1F600 }) Assert.False(PlainText.InPlainSet(other), other.ToString("X4", CultureInfo.InvariantCulture));
        for (var c = 0; c < 0x10000; c++)
        {
            if (!PlainText.InPlainSet(c)) continue;
            if (c != 0x3164) Assert.False(PlainText.IsSilent(c), c.ToString("X4", CultureInfo.InvariantCulture));   // the Hangul filler: a blank as wide as a letter where a font has it
            Assert.False(CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse, c.ToString("X4", CultureInfo.InvariantCulture));
        }
        Assert.False(PlainText.IsSilent(0x600));                                                   // the Arabic number sign shares the joiners' category, and draws
        Assert.True(PlainText.IsSilent(0x200D));
    }

    private static readonly SKPaint White = new() { IsAntialias = true, Color = SKColors.White };

    private static SKBitmap Picture(Action<SKCanvas> draw)
    {
        var bitmap = new SKBitmap(700, 130, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        draw(canvas);
        return bitmap;
    }
}
