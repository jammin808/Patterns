using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// An export is decided whole before a frame is drawn: how many frames, at which instants, under which names, and every
/// thing that is wrong with it. The answers only a drawing side has are made up here.
/// </summary>
public sealed class LowerThirdExportPlanTests : IDisposable
{
    private const string Canary = "Quillfeather";

    private readonly TempFolder _dir = TempRun.Folder("lt-export-plan-");

    public void Dispose() => _dir.Dispose();

    private static readonly TextVerdict Fine = new("", Failed: false, FamilyFound: true, OverPx: 0);

    /// <summary>Every text draws, every file of a "picture" name opens as one, and nothing leaves the edge.</summary>
    private static ExportProbes Probes(Func<TextAsk, TextVerdict>? text = null, Func<string, ExportSize?>? picture = null,
        Func<LowerThirdDesign, LowerThirdElement, BrandKit, ExportSize, EdgeVerdict>? edge = null)
        => new(text ?? (_ => Fine), picture ?? (p => p.EndsWith(".png", StringComparison.Ordinal) ? new ExportSize(400, 400) : null), edge ?? ((_, _, _, _) => new EdgeVerdict("", false)));

    private static LowerThirdDesign Design(params LowerThirdElement[] elements)
    {
        var d = new LowerThirdDesign { Name = "Clean", InMs = 400, HoldMs = 1200, OutMs = 400 };
        foreach (var e in elements.Length > 0 ? elements : new[] { NameElement() }) d.Elements.Add(e);
        return d;
    }

    private static LowerThirdElement NameElement() => new() { Name = "Name", Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Name };

    private static LowerThirdElement Of(LowerThirdElementKind kind, string name = "Thing") => new() { Name = name, Kind = kind };

    private static LowerThirdEntry Person(string name, string photo = "", string role = "Speaker", string company = "Acme") => new() { Name = name, Role = role, Company = company, Photo = photo };

    private ExportRequest Ask(LowerThirdDesign? design = null, params LowerThirdEntry[] people) => new()
    {
        Design = design ?? Design(),
        Brand = new BrandKit(),
        People = people.Length > 0 ? people : new[] { Person("Alex Morgan"), Person("Sam Patel") },
        Folder = Path.Combine(_dir, "out"),
    };

    private string File(string name)
    {
        var path = Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, name);
        return path;
    }

    private static ExportFinding One(IEnumerable<ExportFinding> findings, ExportMatter matter) => Assert.Single(findings, f => f.Matter == matter);

    // ---- the frames --------------------------------------------------------------------------------

    [Fact]
    public void TheCountIsTheOneWholeNumbersGiveAtEveryRate()
    {
        foreach (var rate in ExportRate.All)
        {
            for (var ms = 1L; ms <= 640_000; ms = ms < 4000 ? ms + 7 : ms * 21 / 20 + 1)
            {
                var exact = BigInteger.Divide(new BigInteger(ms) * rate.Num + new BigInteger(1000) * rate.Den - 1, new BigInteger(1000) * rate.Den);
                Assert.Equal(exact, FrameClock.CountOf(ms, rate));
            }
        }
        Assert.Equal(38_400, FrameClock.CountOf(640_000, new ExportRate(60, 1)));
    }

    [Fact]
    public void SixSecondsAtTwentyFourIsAHundredAndFortyFourFrames()
    {
        var clock = new FrameClock(new LowerThirdDesign { InMs = 400, OutMs = 600 }, 5000, new ExportRate(24, 1));
        Assert.Equal(144, clock.Count);
    }

    [Fact]
    public void TwoSecondsAtFiftyIsAHundredFrames()
    {
        var plan = ExportPlan.Of(Ask(), Probes());
        Assert.True(plan.Ready);
        Assert.Equal(100, plan.Frames);
        Assert.Equal(200, plan.Files);
        Assert.Equal(20, plan.Clock.FirstHold);
        Assert.Equal(80, plan.Clock.FirstOut);
        Assert.Equal(0, plan.SecondsOf(0));
        Assert.Equal(1.98, plan.SecondsOf(99));
    }

    public static TheoryData<int, int, int> Lengths => new()
    {
        { 400, 5000, 600 }, { 660, 3240, 1420 }, { 0, 1, 0 }, { 0, 5000, 0 }, { 1, 1, 1 }, { 600, 10, 500 }, { 333, 777, 1111 }, { 20_000, 600_000, 20_000 }, { 700, 1300, 0 },
        { 100, 120, 60 }, { 300, 7500, 500 },              // seconds in doubles give one frame too many: 0.28 s at 25 and 50, 8.3 s at 30 and 60
    };

    /// <summary>
    /// The frames that open the hold and the way out are those the drawing itself is at in its hold and on its way out, and
    /// no frame stands at the end or past it. At 660, 3240 and 1420 ms and 30 a second whole numbers say another frame.
    /// </summary>
    [Theory]
    [MemberData(nameof(Lengths))]
    public void TheListedFramesAreTheOnesTheClockDraws(int inMs, int holdMs, int outMs)
    {
        var design = new LowerThirdDesign { InMs = inMs, OutMs = outMs };
        foreach (var rate in ExportRate.All)
        {
            var clock = new FrameClock(design, holdMs, rate);
            long? hold = null, leave = null;
            for (var n = 0L; n < clock.Count; n++)
            {
                Assert.True((BigInteger)n * rate.Den * 1000 < (BigInteger)clock.TotalMs!.Value * rate.Num);
                var phase = LowerThirdClock.Evaluate(design, 0, null, (double)(n * rate.Den) / rate.Num, holdMs).Phase;
                if (phase == LowerThirdPhase.Hold) hold ??= n;
                if (phase == LowerThirdPhase.Out) leave ??= n;
            }
            Assert.True((BigInteger)clock.Count * rate.Den * 1000 >= (BigInteger)clock.TotalMs!.Value * rate.Num);
            Assert.Equal(hold, clock.FirstHold);
            Assert.Equal(leave, clock.FirstOut);
        }
    }

    [Fact]
    public void ADesignThatStaysHasNoLengthUntilOneIsGiven()
    {
        var design = Design();
        design.Timed = false;
        var refused = ExportPlan.Of(Ask(design), Probes());
        Assert.Contains("'Clean' stays until it is hidden", One(refused.Refusals, ExportMatter.Request).Words, StringComparison.Ordinal);

        var given = ExportPlan.Of(Ask(design) with { HoldMs = 1200 }, Probes());
        Assert.True(given.Ready);
        Assert.Equal(100, given.Frames);

        // a still needs none, and is a second after the way in
        var still = ExportPlan.Of(Ask(design) with { Still = true }, Probes());
        Assert.True(still.Ready);
        Assert.Equal(1, still.Frames);
        Assert.Equal(1.4, still.SecondsOf(0));
        Assert.Equal(LowerThirdPhase.Hold, LowerThirdClock.Evaluate(design, 0, null, still.SecondsOf(0), still.RunHoldMs).Phase);
    }

    [Fact]
    public void AStillIsInTheMiddleOfAShortHoldOrAtTheFrameAskedFor()
    {
        Assert.Equal(1.0, ExportPlan.Of(Ask() with { Still = true }, Probes()).SecondsOf(0));
        Assert.Equal(0.5, ExportPlan.Of(Ask() with { Still = true, AtFrame = 25 }, Probes()).SecondsOf(0));
        Assert.True(ExportPlan.Of(Ask() with { Still = true, AtFrame = 99 }, Probes()).Ready);
        var past = ExportPlan.Of(Ask() with { Still = true, AtFrame = 100 }, Probes());
        Assert.Contains("its frames are 0 to 99", One(past.Refusals, ExportMatter.Request).Words, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("8", 8000)]
    [InlineData("7.5", 7500)]
    [InlineData("8 s", 8000)]
    [InlineData("600", 600_000)]
    [InlineData("STAY", 0)]
    [InlineData("hold", 0)]
    [InlineData("MANUAL", 0)]
    [InlineData("0", 0)]
    [InlineData("601", 0)]
    [InlineData("-1", 0)]
    [InlineData("", 0)]
    public void AHoldIsSecondsAndNeverForEver(string words, int ms)
    {
        Assert.Equal(ms > 0, ExportRequest.TryHold(words, out var read, out var problem));
        Assert.Equal(ms, read);
        Assert.Equal(ms == 0, problem.Length > 0);
    }

    [Fact]
    public void ADecimalRateIsRefusedWithItsFraction()
    {
        foreach (var rate in ExportRate.All)
        {
            Assert.True(ExportRate.TryParse(rate.ToString(), out var read, out _));
            Assert.Equal(rate, read);
        }
        foreach (var (typed, fraction) in new[] { ("29.97", "30000/1001"), ("59.94", "60000/1001"), ("23.976", "24000/1001") })
        {
            Assert.False(ExportRate.TryParse(typed, out _, out var problem));
            Assert.Contains(fraction, problem, StringComparison.Ordinal);
        }
        Assert.False(ExportRate.TryParse("48", out _, out _));
        Assert.Single(ExportPlan.Of(Ask() with { Rate = default }, Probes()).Refusals);
    }

    // ---- the names ----------------------------------------------------------------------------------

    [Theory]
    [InlineData("Clean", "Clean")]
    [InlineData("a/b:c*d?e", "a_b_c_d_e")]
    [InlineData("tab\there", "tab_here")]
    [InlineData("dots...", "dots")]
    [InlineData("  spaced  ", "spaced")]
    [InlineData(". .", "lower-third")]
    [InlineData("", "lower-third")]
    [InlineData(null, "lower-third")]
    [InlineData(".hidden", "_.hidden")]
    [InlineData("CON", "_CON")]
    [InlineData("con", "_con")]
    [InlineData("Con.txt", "_Con.txt")]
    [InlineData("NUL .x", "_NUL .x")]
    [InlineData("PRN", "_PRN")]
    [InlineData("AUX", "_AUX")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("CONOUT$", "_CONOUT$")]
    [InlineData("COM0", "_COM0")]
    [InlineData("LPT\u00B9", "_LPT\u00B9")]
    [InlineData("COM\u00B3.log", "_COM\u00B3.log")]
    [InlineData("COMB", "COMB")]
    [InlineData("CONTACT", "CONTACT")]
    [InlineData("e\u0301", "\u00E9")]
    [InlineData("turned\u202Egnp", "turned_gnp")]
    public void ANameIsOneAFolderCanHave(string? name, string safe) => Assert.Equal(safe, ExportNames.Safe(name));

    [Fact]
    public void EveryNumberedDeviceIsAvoided()
    {
        foreach (var port in new[] { "COM", "LPT" })
        {
            foreach (var digit in "0123456789\u00B9\u00B2\u00B3")
            {
                Assert.Equal("_" + port + digit, ExportNames.Safe(port + digit));
                Assert.Equal("_" + port + digit + ".tar", ExportNames.Safe(port + digit + ".tar"));
            }
        }
    }

    [Fact]
    public void ALongNameIsCutAndNeverInAPair()
    {
        Assert.Equal("half_", ExportNames.Safe("half" + (char)0xD83D));
        Assert.Equal("_half", ExportNames.Safe((char)0xDE00 + "half"));
        var cut = ExportNames.Safe(new string('a', 63) + "\U0001F600tail");
        Assert.Equal(new string('a', 63), cut);
        Assert.Equal(64, ExportNames.Safe(new string('a', 62) + "\U0001F600tail").Length);
        Assert.Equal(64, ExportNames.Safe("CON." + new string('a', 80)).Length);
        Assert.Equal("_CON", ExportNames.Safe("CON" + new string(' ', 80) + "x"));
        Assert.Equal(new string('a', 59) + " 0007", ExportNames.ForSome(new string('a', 80), new[] { 7 }));
    }

    [Fact]
    public void AFormulaIsMadeTextInTheSetsListAndNotInTheDesksOwnSheet()
    {
        var plan = ExportPlan.Of(Ask(null, Person("=cmd|' /C calc'!A0", role: "+1", company: "-1"), Person("Sam, \"Sammy\" Patel", role: "@home", company: "\tAcme")), Probes());
        var sheet = CsvTable.Parse(plan.PeopleSheet());
        Assert.Equal(new[] { "Number", "Name", "Role", "Company" }, sheet.Headers);
        Assert.Equal(new[] { "p0001", "'=cmd|' /C calc'!A0", "'+1", "'-1" }, sheet.Rows[0]);
        Assert.Equal("Sam, \"Sammy\" Patel", sheet.Rows[1][1]);
        Assert.Equal("'@home", sheet.Rows[1][2]);
        Assert.StartsWith("'", sheet.Rows[1][3], StringComparison.Ordinal);
        Assert.Contains("=1+1", LowerThirdLibrary.Export(new[] { Person("=1+1") }), StringComparison.Ordinal);
        Assert.DoesNotContain("'=1+1", LowerThirdLibrary.Export(new[] { Person("=1+1") }), StringComparison.Ordinal);
    }

    /// <summary>A person is a number in every path of the set, whatever they are called and whatever the design is called after.</summary>
    [Fact]
    public void NoPathHoldsAPersonsName()
    {
        var design = Design();
        design.Name = $"{Canary} strap";
        var plan = ExportPlan.Of(Ask(design, Person($"Ada {Canary}"), Person(Canary)) with { DesignPlace = 3, Sizes = new ExportSize[] { new(1920, 1080), new(3072, 3072) } }, Probes());
        Assert.True(plan.Ready);
        Assert.Equal("lower-third 3", plan.SetName);
        Assert.Contains("holds a person's name", One(plan.Notes, ExportMatter.SetName).Words, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, One(plan.Notes, ExportMatter.SetName).Listed, StringComparison.Ordinal);
        var paths = plan.People.SelectMany(p => plan.Sizes.Select(s => plan.PictureOf(p, s, 7))).Append(plan.SetFolder).ToList();
        Assert.All(paths, p => Assert.DoesNotContain(Canary, p, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("p0002/3072x3072/p0002_3072x3072_00007.png", paths[3]);

        var still = ExportPlan.Of(Ask(null, Person(Canary)) with { Still = true }, Probes());
        Assert.Equal("p0001/1920x1080/p0001_1920x1080.png", still.PictureOf(still.People[0], still.Sizes[0], 0));
    }

    [Fact]
    public void ASetIsCalledAfterItsDesignUnlessThatIsAPerson()
    {
        Assert.Equal("Clean", ExportPlan.Of(Ask(), Probes()).SetName);

        // in the show's own library, though not in the sheet this export reads; and with another accent
        var design = Design();
        design.Name = "JOSÉ MARTÍN";
        Assert.Equal("lower-third 1", ExportPlan.Of(Ask(design) with { Library = new[] { Person("Jose Martin") } }, Probes()).SetName);

        // typed by hand it stays, and the operator is told
        var typed = ExportPlan.Of(Ask() with { Name = "Alex Morgan 2" }, Probes());
        Assert.Equal("Alex Morgan 2", typed.SetName);
        One(typed.Notes, ExportMatter.SetName);
    }

    /// <summary>A name is the same name however it is written into a design's: spaced, joined, turned round, with a title or an initial.</summary>
    [Theory]
    [InlineData("alex  morgan", "Alex Morgan", true)]
    [InlineData("Alex_Morgan", "Alex Morgan", true)]
    [InlineData("AlexMorgan", "Alex Morgan", true)]
    [InlineData("MorganAlex title", "Alex Morgan", true)]
    [InlineData("Morgan, Alex", "Alex Morgan", true)]
    [InlineData("ALEX-MORGAN title", "Alex Morgan", true)]
    [InlineData("Alex\u200BMorgan", "Alex\u00A0Morgan", true)]
    [InlineData("Alex Morgan title", "Alex J. Morgan", true)]
    [InlineData("Zoe Ray", "Zoe  Ray", true)]
    [InlineData("Zoe Ray", "Ray, Zoe", true)]
    [InlineData("Zoe Ray", "Dr Zoe Ray", true)]
    [InlineData("ZOËRAY", "Dr Zoe Ray", true)]
    [InlineData("Zoe Ray title", "Dr Zoe Ray", true)]
    [InlineData("Ray", "Zoe Ray", true)]
    [InlineData("bold-o'neil", "O\u2019Neil", true)]
    [InlineData("Søren", "Soren", true)]
    [InlineData("李明 title", "李 明", true)]
    [InlineData("Clean", "Ann McLean", false)]
    [InlineData("Clean", "A A", false)]
    [InlineData("Lower third", "Al B", false)]
    [InlineData("A", "A Bell", false)]
    [InlineData("Blue \u2605", "\u2605", true)]
    [InlineData("Blue", "\u2605", false)]
    [InlineData("Rose title", "Rose Quartz", false)]          // one word of a longer name beside another is a colour as often as a person
    public void ANameIsKnownHoweverItIsWritten(string design, string person, bool held)
    {
        Assert.Equal(held, ExportNames.Holds(design, person));
        var titled = Design();
        titled.Name = design;
        var plan = ExportPlan.Of(Ask(titled, Person(person)), Probes());
        Assert.Equal(held ? "lower-third 1" : ExportNames.Safe(design), plan.SetName);
        Assert.Equal(held ? 1 : 0, plan.Notes.Count(n => n.Matter == ExportMatter.SetName));
    }

    /// <summary>A long name of the same few letters is read in one go, not in every order.</summary>
    [Fact]
    public void ANameOfManyShortWordsIsReadAtOnce()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(ExportNames.Holds(new string('a', 200) + "b", string.Join(' ', Enumerable.Repeat("aa", 60)) + " z"));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
    }

    /// <summary>A set of some never replaces the set of all, nor the set of some others: the files of whoever is not in it would be gone.</summary>
    [Fact]
    public void SomePeopleOutOfAListHaveASetOfTheirOwn()
    {
        var people = Enumerable.Range(1, 60).Select(i => Person("P" + i.ToString(CultureInfo.InvariantCulture))).ToArray();
        string Named(params int[] chosen) => ExportPlan.Of(Ask(null, people) with { Chosen = chosen }, Probes()).SetName;
        Assert.Equal("Clean 0001-0002", Named(1, 2));
        Assert.Equal("Clean 0001-0002", Named(2, 1, 2));
        Assert.Equal("Clean 0001,0004-0006", Named(1, 4, 5, 6));
        Assert.Equal("Clean", Named(Enumerable.Range(1, 60).ToArray()));

        var odd = Enumerable.Range(0, 20).Select(i => 2 * i + 1).ToArray();
        var others = odd.Select(n => n == 5 ? 6 : n).ToArray();
        Assert.Matches("^Clean 0001-0039 [0-9a-f]{8}$", Named(odd));
        Assert.Matches("^Clean 0001-0039 [0-9a-f]{8}$", Named(others));
        Assert.NotEqual(Named(odd), Named(others));
        Assert.Equal(Named(odd), Named(odd.Reverse().ToArray()));

        // a name typed is the operator's word, and is used as it is
        Assert.Equal("Mine", ExportPlan.Of(Ask(null, people) with { Chosen = new[] { 1, 2 }, Name = "Mine" }, Probes()).SetName);
    }

    private static LowerThirdEntry Known(string? id, string name) => new() { Name = name, Role = "Speaker", SheetId = id };

    [Fact]
    public void AnIdIsTheFolderAndTheNameOfEveryFileInItAndStaysWhenSomebodyComesInAbove()
    {
        var people = new[] { Known("1042", "Alex Morgan"), Known(null, "Sam Patel"), Known("p0002", "Jo Bloggs") };
        var plan = ExportPlan.Of(Ask(null, people), Probes());
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        Assert.Equal(new[] { "id-1042", "p0002", "id-p0002" }, plan.People.Select(p => p.Folder));
        Assert.Equal("id-1042/1920x1080/id-1042_1920x1080_00012.png", plan.PictureOf(plan.People[0], plan.Sizes[0], 12));
        Assert.All(plan.People, p => Assert.True(ExportNames.IsPicture(plan.PictureOf(p, plan.Sizes[0], 7))));
        Assert.All(plan.People, p => Assert.True(ExportNames.IsFolderOfASet(p.Folder)));

        var later = ExportPlan.Of(Ask(null, people.Prepend(Known("0007", "Somebody New")).ToArray()), Probes());
        Assert.Equal(new[] { "id-0007", "id-1042", "p0003", "id-p0002" }, later.People.Select(p => p.Folder));
    }

    /// <summary>What these take may be removed from what a crash left: exactly the two forms, and nothing that begins or ends as one does.</summary>
    [Theory]
    [InlineData("id-1042", true)]
    [InlineData("id-a_B-9", true)]
    [InlineData("p0001", true)]
    [InlineData("id-", false)]
    [InlineData("id--x", false)]
    [InlineData("id-10 42", false)]
    [InlineData("id-1042\n", false)]
    [InlineData("my id-1042", false)]
    [InlineData("id-1042.old", false)]
    [InlineData("ID-1042", false)]
    [InlineData("p00011", false)]
    [InlineData("id-\u0661", false)]
    [InlineData("id-12345678901234567890123456789012345678901", false)]
    public void AFolderIsAPersonsOrItIsNotOurs(string name, bool ours)
    {
        Assert.Equal(ours, ExportNames.IsFolderOfASet(name));
        Assert.Equal(ours, ExportNames.IsFolderOfASet(name + "/32x18"));
        Assert.Equal(ours, ExportNames.IsPicture($"{name}/32x18/{name}_32x18_00000.png"));
    }

    [Fact]
    public void SomePeopleWithIdsAreInTheSetsNameByThem()
    {
        var people = Enumerable.Range(1, 60).Select(i => Known((1000 + i).ToString(CultureInfo.InvariantCulture), "P" + i.ToString(CultureInfo.InvariantCulture))).ToArray();
        string Named(LowerThirdEntry[] list, params int[] chosen) => ExportPlan.Of(Ask(null, list) with { Chosen = chosen }, Probes()).SetName;
        Assert.Equal("Clean 1001,1002", Named(people, 2, 1));
        Assert.Equal("Clean", Named(people, Enumerable.Range(1, 60).ToArray()));
        Assert.Matches("^Clean 1001-1010 [0-9a-f]{8}$", Named(people, Enumerable.Range(1, 10).ToArray()));

        // where somebody has none, what reads as a number is one: an id that does is written as its folder is
        people[9].SheetId = null;
        Assert.Equal("Clean id-1001,0010", Named(people, 1, 10));
        people[0].SheetId = "0010";
        Assert.NotEqual(Named(people, 1), Named(people, 10));

        people[1].SheetId = new string('x', 40);
        people[2].SheetId = new string('x', 39) + "y";
        Assert.Matches("^Clean x{9} [0-9a-f]{8}$", Named(people, 2));
        Assert.NotEqual(Named(people, 2), Named(people, 3));
        Assert.True(ExportNames.ForSome(new string('a', 80), new[] { 2, 3 }, people).Length <= 80);
    }

    [Fact]
    public void AnIdNoFolderCanHaveAndOneTwoPeopleHaveAreRefusedAndOneThatHoldsTheirNameIsNoted()
    {
        var bad = ExportPlan.Of(Ask(null, Known("../../up", "Alex Morgan"), Known("7", "Sam Patel")), Probes());
        var said = One(bad.Refusals, ExportMatter.Id);
        Assert.Equal(1, said.Person);
        Assert.Contains("their id is '../../up', and an id is 1 to 40", said.Words, StringComparison.Ordinal);
        Assert.DoesNotContain(bad.People, p => p.Folder.Contains("..", StringComparison.Ordinal));

        var people = new[] { Known("a7", "Alex Morgan"), Known("A7", "Sam Patel"), Known("9", "Jo Bloggs") };
        var twice = ExportPlan.Of(Ask(null, people), Probes());
        Assert.Equal(new[] { 1, 2 }, twice.Refusals.Where(r => r.Matter == ExportMatter.Id).Select(r => r.Person));
        Assert.Contains("'Sam Patel' has the same id", twice.Refusals[0].Words, StringComparison.Ordinal);
        Assert.Contains(ExportPlan.Of(Ask(null, people) with { Chosen = new[] { 2 } }, Probes()).Refusals, r => r.Matter == ExportMatter.Id);
        Assert.True(ExportPlan.Of(Ask(null, people) with { Chosen = new[] { 3 } }, Probes()).Ready);

        var named = ExportPlan.Of(Ask(null, Known("quillfeather-1", Canary), Known("7", "Sam Patel")), Probes());
        Assert.True(named.Ready);
        var note = One(named.Notes, ExportMatter.Id);
        Assert.Equal(1, note.Person);
        Assert.DoesNotContain(Canary, note.Listed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A name, a number and an id are one person's, or the words are nobody's.</summary>
    [Fact]
    public void OnePersonIsAskedForByNameNumberOrId()
    {
        var people = new[] { Known("1042", "Alex Morgan"), Known("p7", "Sam Patel"), Known("2", "Jo Bloggs"), Known("4", "1042"), Known(null, "Kim Lee") };
        Assert.Equal(2, ExportRequest.NumberOf(people, "sam patel", out _));
        Assert.Equal(2, ExportRequest.NumberOf(people, "P7", out _));
        Assert.Equal(2, ExportRequest.NumberOf(people, "id-p7", out _));
        Assert.Equal(1, ExportRequest.NumberOf(people, "1", out _));
        Assert.Equal(4, ExportRequest.NumberOf(people, "4", out _));               // their number and their id
        Assert.Equal(3, ExportRequest.NumberOf(people, "id-2", out _));
        Assert.Equal(5, ExportRequest.NumberOf(people, "5", out _));

        Assert.Null(ExportRequest.NumberOf(people, "2", out var problem));
        Assert.Equal("that is the id of 'Jo Bloggs' (id-2) and the number of 'Sam Patel' (id-p7): give another of the name, the number and the id, or the id as 'id-…'", problem);
        Assert.Null(ExportRequest.NumberOf(people, "1042", out problem));
        Assert.Contains("the name of '1042' (id-4)", problem, StringComparison.Ordinal);
        Assert.Contains("the id of 'Alex Morgan' (id-1042)", problem, StringComparison.Ordinal);
        Assert.Null(ExportRequest.NumberOf(people, "id-9", out problem));
        Assert.Equal("nobody has that name, number or id: there are 5 people", problem);
    }

    [Fact]
    public void OnePersonAloneNeverLandsOnTheWholeSet()
    {
        var plan = ExportPlan.Of(Ask() with { Chosen = new[] { 2 } }, Probes());
        Assert.Equal("Clean 0002", plan.SetName);
        Assert.Equal("p0002", Assert.Single(plan.People).Folder);
        Assert.Equal("Sam Patel", plan.People[0].Name);
    }

    [Fact]
    public void APathWindowsCannotOpenIsRefusedWithItsLength()
    {
        // the set "Clean" and one still or frame inside it: /Clean/p0001/1920x1080/p0001_1920x1080_00000.png
        const int Inside = 48;
        var room = ExportNames.LongestPath - Inside - ((string)_dir).Length - 1;
        var folder = Path.Combine(_dir, new string('f', room));
        var fits = ExportPlan.Of(Ask() with { Folder = folder }, Probes());
        Assert.True(fits.Ready);
        Assert.Equal(259, Path.Combine(fits.SetFolder, fits.PictureOf(fits.People[0], fits.Sizes[0], 0)).Length);
        var over = ExportPlan.Of(Ask() with { Folder = folder + "f" }, Probes());
        Assert.Contains("260 characters", One(over.Refusals, ExportMatter.Path).Words, StringComparison.Ordinal);

        // the longest folder of all is what counts, and not the first person's
        var id = "123456";
        var longer = ExportPlan.Of(Ask(null, Person("Alex Morgan"), Known(id, "Sam Patel")) with { Folder = folder }, Probes());
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"{259 + 2 * ("id-123456".Length - "p0001".Length)} characters"), One(longer.Refusals, ExportMatter.Path).Words, StringComparison.Ordinal);
    }

    // ---- who and which ---------------------------------------------------------------------------------

    [Fact]
    public void ANameTwoPeopleShareIsRefusedWithTheirNumbers()
    {
        var people = new[] { Person("Alex Morgan"), Person("Sam Patel"), Person("alex morgan ") };
        Assert.Null(ExportRequest.NumberOf(people, "Alex Morgan", out var problem));
        Assert.Contains("1, 3", problem, StringComparison.Ordinal);
        Assert.Equal(2, ExportRequest.NumberOf(people, "sam patel", out _));
        Assert.Equal(3, ExportRequest.NumberOf(people, "3", out _));
        Assert.Null(ExportRequest.NumberOf(people, "4", out _));
        Assert.Null(ExportRequest.NumberOf(people, "", out _));

        var designs = new[] { new LowerThirdDesign { Name = "Clean" }, new LowerThirdDesign { Name = "clean" }, new LowerThirdDesign { Name = "Neon" } };
        Assert.Null(ExportRequest.PlaceOf(designs, "Clean", out problem));
        Assert.Contains("1, 2", problem, StringComparison.Ordinal);
        Assert.Equal(3, ExportRequest.PlaceOf(designs, "neon", out _));
        Assert.Equal(2, ExportRequest.PlaceOf(designs, designs[1].Id, out _));
        Assert.Equal(1, ExportRequest.PlaceOf(designs, "1", out _));
        Assert.Null(ExportRequest.PlaceOf(designs, "Nothing", out _));
    }

    [Fact]
    public void EachPersonIsInTheDesignAsItWasAndNotInTheLastPersonsCopy()
    {
        var own = File("placeholder.png");
        var alexs = File("a.png");
        var picture = Of(LowerThirdElementKind.Image, "Photo");
        picture.Path = own;
        var design = Design(NameElement(), picture);
        var plan = ExportPlan.Of(Ask(design, Person("Alex Morgan", alexs), Person("Sam Patel")), Probes());
        Assert.True(plan.Ready);
        Assert.Equal(alexs, plan.People[0].Design.Elements[1].Path);
        Assert.Equal(own, plan.People[1].Design.Elements[1].Path);
        Assert.Equal("Sam Patel", plan.People[1].Design.PersonName);
        var note = One(plan.Notes, ExportMatter.Placeholder);
        Assert.Equal(2, note.Person);
        Assert.Contains("Sam Patel (p0002), 'Photo'", note.Words, StringComparison.Ordinal);

        // nothing edited after the plan is in it
        design.Elements[1].Path = "";
        design.Name = "Another";
        Assert.Equal(own, plan.People[1].Design.Elements[1].Path);
        Assert.Equal("Jane Doe", design.PersonName);
    }

    // ---- refused by name --------------------------------------------------------------------------------

    /// <summary>A kind added to the model stops this test until somebody says what an export makes of it.</summary>
    [Fact]
    public void EveryKindOfElementIsDecided()
    {
        foreach (var kind in Enum.GetValues<LowerThirdElementKind>())
        {
            var e = Of(kind);
            if (kind is LowerThirdElementKind.Image or LowerThirdElementKind.Media) e.Path = File("still.png");
            var plan = ExportPlan.Of(Ask(Design(e)), Probes());
            Assert.True(plan.Ready, $"{kind}: {string.Join("; ", plan.Refusals.Select(r => r.Words))}");
        }
    }

    [Theory]
    [InlineData(LowerThirdTextKind.Date, "", "", "today's date,")]
    [InlineData(LowerThirdTextKind.Date, "24 December", "", null)]
    [InlineData(LowerThirdTextKind.Time, "", "", "the time of day")]
    [InlineData(LowerThirdTextKind.Time, "", "19:00", null)]
    [InlineData(LowerThirdTextKind.DateAndTime, "", "", "today's date and the time of day")]
    [InlineData(LowerThirdTextKind.DateAndTime, "24 December", "", "the time of day")]
    [InlineData(LowerThirdTextKind.DateAndTime, "", "19:00", "today's date,")]
    [InlineData(LowerThirdTextKind.DateAndTime, "24 December", "19:00", null)]
    public void ALiveDateOrTimeIsRefused(LowerThirdTextKind kind, string date, string time, string? said)
    {
        var e = new LowerThirdElement { Name = "Clock", Kind = LowerThirdElementKind.Text, TextKind = kind };
        var design = Design(e);
        design.DateText = date;
        design.TimeText = time;
        var plan = ExportPlan.Of(Ask(design), Probes());
        if (said is null)
        {
            Assert.True(plan.Ready);
            return;
        }
        var refusal = One(plan.Refusals, ExportMatter.Live);
        Assert.Contains("'Clock' shows " + said, refusal.Words, StringComparison.Ordinal);

        // switched off, nobody sees it and nobody is refused for it
        e.Enabled = false;
        design.Elements.Add(NameElement());
        Assert.True(ExportPlan.Of(Ask(design), Probes()).Ready);
    }

    [Fact]
    public void AClipAndASoundAreRefused()
    {
        var clip = Of(LowerThirdElementKind.Media, "B-roll");
        clip.Path = File("loop.mp4");
        var fractal = Of(LowerThirdElementKind.Fractal, "Swirl");
        fractal.Fractal.AudioSource = AudioSourceKind.External;
        var plan = ExportPlan.Of(Ask(Design(clip, fractal)), Probes());
        Assert.Collection(plan.Refusals,
            r => Assert.Contains("'B-roll' plays a clip", r.Words, StringComparison.Ordinal),
            r => Assert.Contains("'Swirl' moves with the sound", r.Words, StringComparison.Ordinal));
        Assert.All(plan.Refusals, r => Assert.Equal(ExportMatter.Live, r.Matter));
    }

    [Fact]
    public void WordsThatCannotBeDrawnAreRefusedForEachPersonInTheDesksOwnWords()
    {
        TextVerdict Ask1(TextAsk ask) => ask.Text switch
        {
            "Zażółć" => new TextVerdict("ż", false, true, 0),
            "Far Too Long" => new TextVerdict("", false, true, 40),
            _ => Fine,
        };
        var off = NameElement();
        off.Name = "Old name";
        off.Enabled = false;
        var plan = ExportPlan.Of(Ask(Design(NameElement(), off), Person("Zażółć"), Person("Sam Patel"), Person("Far Too Long"), Person("Luka Modri? Jr")), Probes(Ask1));
        Assert.Equal(new[] { 1, 3, 4 }, plan.Refusals.Select(r => r.Person));
        Assert.All(plan.Refusals, r => Assert.Equal(ExportMatter.Words, r.Matter));
        Assert.StartsWith("Zażółć (p0001), 'Name': Name 'Zażółć' has letters no font on this machine draws: ż", plan.Refusals[0].Words, StringComparison.Ordinal);
        Assert.Contains("40 px out of its box", plan.Refusals[1].Words, StringComparison.Ordinal);
        Assert.Contains("lost letters", plan.Refusals[2].Words, StringComparison.Ordinal);
    }

    [Fact]
    public void WithNobodyToAskAboutTheNamesNothingIsExported()
    {
        var plan = ExportPlan.Of(Ask(), Probes() with { Text = null });
        Assert.Contains("nothing here can tell", One(plan.Refusals, ExportMatter.Request).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void LettersPastTheEdgeAreRefusedAndABoxPastItIsNoted()
    {
        EdgeVerdict Edge(LowerThirdDesign d, LowerThirdElement e, BrandKit b, ExportSize s)
            => s.Width >= 1920 ? default : e.Kind == LowerThirdElementKind.Bar ? new EdgeVerdict("", true) : d.PersonName == "Alex Morgan" ? new EdgeVerdict("right", true) : new EdgeVerdict("", false);
        var plan = ExportPlan.Of(Ask(Design(Of(LowerThirdElementKind.Bar, "Panel"), NameElement())) with { Sizes = new ExportSize[] { new(1920, 1080), new(1080, 1920) } },
            Probes(edge: (d, e, b, s) => Edge(d, e, b, s) is { LettersPast: null } ? new EdgeVerdict("", false) : Edge(d, e, b, s)));
        var refusal = One(plan.Refusals, ExportMatter.Edge);
        Assert.Contains("Alex Morgan (p0001), 'Name': at 1080x1920 its letters run past the right edge", refusal.Words, StringComparison.Ordinal);
        // said once, not once a person: it is the design's
        Assert.Contains("'Panel': at 1080x1920", One(plan.Notes, ExportMatter.Box).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void APictureThatIsNotThereIsRefusedByItsElementAndAPhotoByItsPersonAndNotItsPath()
    {
        var photo = Of(LowerThirdElementKind.Image, "Photo");
        photo.Path = File("own.png");
        var none = Of(LowerThirdElementKind.Media, "Badge");
        var text = Of(LowerThirdElementKind.Image, "Flag");
        text.Path = File("flag.txt");
        var plan = ExportPlan.Of(Ask(Design(photo, none, text), Person("Alex Morgan", Path.Combine(_dir, Canary + ".png")), Person("Sam Patel", File("s.png"))), Probes());
        Assert.Equal(new[]
        {
            "'Badge' has no picture chosen",
            "'Flag': its picture 'flag.txt' does not open as a picture",
            "Alex Morgan (p0001), 'Photo': their photo is not there",
        }, plan.Refusals.Select(r => r.Words));
        Assert.DoesNotContain(plan.Refusals, r => r.Words.Contains(Canary, StringComparison.Ordinal));
    }

    [Fact]
    public void SomebodyElsesFaceIsRefused()
    {
        var alexs = File("a.png");
        var photo = Of(LowerThirdElementKind.Image, "Photo");
        photo.Path = alexs;                                   // chosen by hand for the design's own picture
        var plan = ExportPlan.Of(Ask(Design(photo, NameElement()), Person("Alex Morgan", alexs), Person("Sam Patel")), Probes());
        var refusal = One(plan.Refusals, ExportMatter.Photo);
        Assert.Equal(2, refusal.Person);
        Assert.Contains("Sam Patel (p0002), 'Photo': they have no photo, and the design holds somebody else's", refusal.Words, StringComparison.Ordinal);

        // the face may be of somebody in the show who is not in the sheet; or this person's own, which their sheet leaves out
        var library = new[] { Person("Alex Morgan", alexs) };
        One(ExportPlan.Of(Ask(Design(photo, NameElement()), Person("Sam Patel")) with { Library = library }, Probes()).Refusals, ExportMatter.Photo);
        var hers = ExportPlan.Of(Ask(Design(photo, NameElement()), Person("alex morgan")) with { Library = library }, Probes());
        Assert.True(hers.Ready);
        One(hers.Notes, ExportMatter.Placeholder);

        // a namesake in the same sheet is another person
        One(ExportPlan.Of(Ask(Design(photo, NameElement()), Person("Alex Morgan", alexs), Person("Alex Morgan")), Probes()).Refusals, ExportMatter.Photo);
    }

    /// <summary>Somebody was put into the title before the export: whoever has no photograph is drawn with the design's own picture, and with none there is nothing to draw.</summary>
    [Fact]
    public void WhoeverWasInTheTitleBeforeTheExportIsInNobodyElsesPictures()
    {
        var alex = Person("Alex Morgan", File("a.png"));
        var photo = Of(LowerThirdElementKind.Image, "Photo");
        photo.Path = File("own.png");
        var design = Design(photo, NameElement());
        ExportPlan Planned() => ExportPlan.Of(Ask(design, alex, Person("Sam Patel")) with { Library = [alex] }, Probes() with { Faces = _ => ["face"], Content = p => p, Maker = "test" });
        string[] Prints(ExportPlan plan) => plan.Outputs.Select(o => o.Fingerprint).ToArray();
        var before = Prints(Planned());
        Assert.All(before, Assert.NotEmpty);

        LowerThirdsConfig.Fill(design, alex);
        var plan = Planned();
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        Assert.Equal([alex.Photo, Path.Combine(_dir, "own.png")], plan.People.Select(p => LowerThirdsConfig.PhotoElement(p.Design)!.Path));
        Assert.Equal(before, Prints(plan));                                         // and nobody's pictures are made again for it
        One(plan.Notes, ExportMatter.Placeholder);

        LowerThirdsConfig.Fill(design, Person("Sam Patel"));
        photo.Path = "";
        LowerThirdsConfig.Fill(design, alex);
        Assert.Contains("Sam Patel (p0002), 'Photo' has no picture chosen", One(Planned().Refusals, ExportMatter.Picture).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void ALogoThatIsSetAndMissingIsRefusedAndOneThatIsNotSetIsNoted()
    {
        var sparks = Of(LowerThirdElementKind.Particles, "Sparks");
        sparks.Particles.Shape = ParticleShape.Logo;
        sparks.Particles.Glow = false;
        var design = Design(Of(LowerThirdElementKind.Logo, "Logo"), sparks);
        var unset = ExportPlan.Of(Ask(design), Probes());
        Assert.True(unset.Ready);
        Assert.Equal(2, unset.Notes.Count(n => n.Matter == ExportMatter.Logo));

        var missing = ExportPlan.Of(Ask(design) with { Brand = new BrandKit { LogoPath = Path.Combine(_dir, "gone.png") } }, Probes());
        Assert.Equal(2, missing.Refusals.Count(n => n.Matter == ExportMatter.Logo));

        var there = File("logo.png");
        var set = ExportPlan.Of(Ask(design) with { Brand = new BrandKit { LogoPath = there } }, Probes());
        Assert.True(set.Ready);
        Assert.Empty(set.Notes);
        Assert.Equal(there, set.Brand.LogoPath);
    }

    [Fact]
    public void LightThatAddsIsNotedAndNotRefused()
    {
        var sparks = Of(LowerThirdElementKind.Particles, "Sparks");
        sparks.Particles.Glow = true;
        var plan = ExportPlan.Of(Ask(Design(sparks)), Probes());
        Assert.True(plan.Ready);
        var note = One(plan.Notes, ExportMatter.Light);
        Assert.StartsWith("'Sparks': its light adds on the wall and covers in a file", note.Words, StringComparison.Ordinal);
        Assert.StartsWith("element 1: its light adds", note.Listed, StringComparison.Ordinal);
    }

    [Fact]
    public void NobodyAndNothingAreRefused()
    {
        var nobody = ExportPlan.Of(Ask() with { People = Array.Empty<LowerThirdEntry>() }, Probes());
        Assert.Contains("nobody to export", One(nobody.Refusals, ExportMatter.Request).Words, StringComparison.Ordinal);

        var off = NameElement();
        off.Enabled = false;
        var nothing = ExportPlan.Of(Ask(Design(off)), Probes());
        Assert.Contains("no element that is on", One(nothing.Refusals, ExportMatter.Request).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryRefusalIsSaidAndNotOnlyTheFirst()
    {
        var design = Design(new LowerThirdElement { Name = "Clock", TextKind = LowerThirdTextKind.Time }, Of(LowerThirdElementKind.Image, "Flag"), Of(LowerThirdElementKind.Image, "Photo"));
        design.Timed = false;
        var plan = ExportPlan.Of(Ask(design) with { Sizes = new ExportSize[] { new(8, 8) } }, Probes());
        Assert.Equal(new[] { ExportMatter.Limit, ExportMatter.Request, ExportMatter.Live, ExportMatter.Picture, ExportMatter.Picture, ExportMatter.Picture }, plan.Refusals.Select(r => r.Matter));
    }

    // ---- the limits ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(16, 16, true)]
    [InlineData(15, 16, false)]
    [InlineData(8192, 16, true)]
    [InlineData(8193, 16, false)]
    [InlineData(7680, 4320, true)]
    [InlineData(8192, 4320, false)]
    [InlineData(0, 0, false)]
    [InlineData(-1, 1080, false)]
    public void ASizeIsWithinItsBounds(int w, int h, bool ready) => Assert.Equal(ready, ExportPlan.Of(Ask() with { Sizes = new ExportSize[] { new(w, h) } }, Probes()).Ready);

    [Fact]
    public void TheCountsHaveBounds()
    {
        var sizes = Enumerable.Range(0, 9).Select(i => new ExportSize(100 + i, 100)).ToList();
        Assert.True(ExportPlan.Of(Ask() with { Sizes = sizes.Take(8).ToList() }, Probes()).Ready);
        One(ExportPlan.Of(Ask() with { Sizes = sizes }, Probes()).Refusals, ExportMatter.Limit);
        Assert.Single(ExportPlan.Of(Ask() with { Sizes = new ExportSize[] { new(100, 100), new(100, 100) } }, Probes()).Sizes);

        var crowd = Enumerable.Range(1, 10_000).Select(i => Person("P" + i.ToString(CultureInfo.InvariantCulture))).ToList();
        One(ExportPlan.Of(Ask() with { People = crowd, Chosen = new[] { 1 } }, Probes()).Refusals, ExportMatter.Limit);

        // 100 frames x 100 people x 100 is more than a million only with a long hold
        var many = Ask() with { People = crowd.Take(27).ToList(), Rate = new ExportRate(60, 1), HoldMs = 600_000 };
        Assert.True(ExportPlan.Of(many, Probes()).Ready);
        Assert.Contains("one export makes at most 1000000", One(ExportPlan.Of(many with { People = crowd.Take(28).ToList() }, Probes()).Refusals, ExportMatter.Limit).Words, StringComparison.Ordinal);

        One(ExportPlan.Of(Ask() with { HoldMs = 600_001 }, Probes()).Refusals, ExportMatter.Limit);
    }

    [Fact]
    public void OnePersonsPicturesHaveABoundTogether()
    {
        var a = Of(LowerThirdElementKind.Image, "Photo");
        a.Path = File("big.png");
        var b = Of(LowerThirdElementKind.Media, "Still");
        b.Path = File("other.png");
        var c = Of(LowerThirdElementKind.Image, "Again");
        c.Path = a.Path;
        ExportPlan With(int side) => ExportPlan.Of(Ask(Design(a, b, c), Person("Alex Morgan")), Probes(picture: _ => new ExportSize(side, 10_000)));
        Assert.True(With(10_000).Ready);                    // the file two elements share is opened once
        Assert.Contains("200 megapixels together", One(With(10_001).Refusals, ExportMatter.Limit).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void ADiskWithoutTheRoomIsRefused()
    {
        var plan = ExportPlan.Of(Ask(), Probes());
        var estimate = new ExportEstimate(4_000_000_000, 60);
        Assert.True(plan.With(estimate, 7_000_000_000).Ready);
        Assert.True(plan.With(estimate, null).Ready);
        var full = plan.With(estimate, 6_999_999_999);
        Assert.Contains("about 4000 MB of files do not fit", One(full.Refusals, ExportMatter.Disk).Words, StringComparison.Ordinal);
        Assert.Equal(estimate, full.Estimate);
    }

    // ---- somebody's show ------------------------------------------------------------------------------------

    /// <summary>The desk moves a show it cannot read aside and takes the one before it. A tool reads somebody else's folder: it says so, and nothing in the folder moves.</summary>
    [Theory]
    [InlineData("{ \"SchemaVersion\": 11, \"Name\": ")]
    [InlineData("[1, 2]")]
    [InlineData("{ \"title\": \"not a show\" }")]
    [InlineData("")]
    public void AShowThatDoesNotReadIsRefusedAndItsFolderIsAsItWas(string text)
    {
        var show = Path.Combine(_dir, "show.json");
        System.IO.File.WriteAllText(show, text);
        System.IO.File.WriteAllText(show + ".bak", JsonUtil.Serialize(SettingsStore.Fresh()));
        Dictionary<string, string> Listing() => Directory.EnumerateFileSystemEntries(_dir, "*", SearchOption.AllDirectories).ToDictionary(p => p, System.IO.File.ReadAllText);
        var before = Listing();
        Assert.Null(ShowReader.Read(show, out var problem));
        Assert.Contains("'show.json'", problem, StringComparison.Ordinal);
        Assert.Equal(before, Listing());
    }

    [Fact]
    public void AShowIsReadWhileTheDeskHoldsItAndIsNeverWritten()
    {
        var show = Path.Combine(_dir, "show.json");
        var state = SettingsStore.Fresh();
        state.LowerThirds.Designs.Add(Design());
        System.IO.File.WriteAllText(show, JsonUtil.Serialize(state));
        var bytes = System.IO.File.ReadAllBytes(show);
        using (new FileStream(show, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var read = ShowReader.Read(show, out var problem);
            Assert.Equal("", problem);
            Assert.Equal("Clean", Assert.Single(read!.LowerThirds.Designs).Name);
        }
        Assert.Equal(bytes, System.IO.File.ReadAllBytes(show));
        Assert.Equal(new[] { show }, Directory.GetFileSystemEntries(_dir));

        Assert.Null(ShowReader.Read(Path.Combine(_dir, "gone.json"), out var gone));
        Assert.Equal("'gone.json' is not there", gone);

        state.SchemaVersion = ShowState.CurrentSchemaVersion + 1;
        System.IO.File.WriteAllText(show, JsonUtil.Serialize(state));
        Assert.Null(ShowReader.Read(show, out var newer));
        Assert.Contains("newer Patterns", newer, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every place in the part of a show an export reads, set to null in turn: a section, a list or a row is refused by its
    /// place, a text is an empty one, and what does open is planned. Nothing is thrown.
    /// </summary>
    [Fact]
    public void ANullAnywhereInAShowIsRefusedByItsPlaceOrReadAsNothing()
    {
        var state = SettingsStore.Fresh();
        foreach (var preset in new[] { "Clean", "Sparks", "Fractal", "Headshot" })
        {
            var design = LowerThirdPresets.Create(preset);
            foreach (var e in design.Elements) e.In.Add(new LowerThirdKeyframe { U = 1 });
            foreach (var e in design.Elements) e.Out.Add(new LowerThirdKeyframe { U = 1 });
            state.LowerThirds.Designs.Add(design);
        }
        state.LowerThirds.Entries.Add(Person("Alex Morgan"));
        var root = JsonNode.Parse(JsonUtil.Serialize(state))!;
        var show = Path.Combine(_dir, "show.json");
        var tried = new HashSet<string>();
        var refused = new List<string>();

        void Try(string at, Action<JsonNode?> put, JsonNode? was)
        {
            put(null);
            System.IO.File.WriteAllText(show, root.ToJsonString());
            put(was);
            var read = ShowReader.Read(show, out var problem);
            if (read is null)
            {
                Assert.Equal($"'show.json' cannot be read as a show", problem.Split(':')[0]);
                refused.Add(problem);
                return;
            }
            Assert.False(was is JsonObject or JsonArray, $"{at} is null and was let by");
            foreach (var design in read.LowerThirds.Designs) Assert.NotNull(ExportPlan.Of(Ask(design) with { People = read.LowerThirds.Entries, Brand = read.Brand }, Probes()).PeopleSheet());
        }

        // each place once by its shape: the second row of a list is as the first
        void Walk(JsonNode? node, string at)
        {
            if (node is JsonObject o)
            {
                foreach (var (name, value) in o.ToList())
                {
                    var here = $"{at}.{name}";
                    if (tried.Add(here)) Try(here, v => o[name] = v, value);
                    Walk(value, here);
                }
            }
            else if (node is JsonArray a)
            {
                for (var i = 0; i < a.Count; i++)
                {
                    var (at0, was) = (i, a[i]);
                    if (tried.Add(at + "[]")) Try(at + "[]", v => a[at0] = v, was);
                    Walk(a[i], at + "[]");
                }
            }
        }

        foreach (var section in new[] { "Brand", "LowerThirds" })
        {
            Try(section, v => root[section] = v, root[section]);
            Walk(root[section], section);
        }
        Assert.True(tried.Count > 100, $"only {tried.Count} places were tried");
        foreach (var said in new[] { "Brand", "LowerThirds", "LowerThirds.Designs", "LowerThirds.Designs[0]", "LowerThirds.Entries", "LowerThirds.Entries[0]", "LowerThirds.Designs[0].Elements", "LowerThirds.Designs[0].Elements[0]", "LowerThirds.Designs[0].Elements[0].In", "LowerThirds.Designs[0].Elements[0].Out[0]", "LowerThirds.Designs[0].Elements[0].Particles" })
        {
            Assert.Contains($"'show.json' cannot be read as a show: {said} in it is null", refused);
        }

        // a section the export does not read, and the desk's upgrade does
        root["Pattern"] = null;
        System.IO.File.WriteAllText(show, root.ToJsonString());
        Assert.Null(ShowReader.Read(show, out var other));
        Assert.Equal("'show.json' cannot be read as a show", other);
    }

    [Fact]
    public void ASheetOfPeopleReadsAsTheDesksImportDoes()
    {
        var sheet = Path.Combine(_dir, "people.csv");
        System.IO.File.WriteAllText(sheet, "\uFEFFName,Role\r\nAlex Morgan,Host\r\n,Nobody\r\nSam Patel,Guest\r\n");
        var people = ShowReader.People(sheet, out var notes, out var problem);
        Assert.Equal("", problem);
        Assert.Equal(new[] { "Alex Morgan", "Sam Patel" }, people!.Select(p => p.Name));
        Assert.Single(notes);

        System.IO.File.WriteAllText(sheet, "Colour\r\nred\r\n");
        Assert.Null(ShowReader.People(sheet, out _, out var none));
        Assert.Contains("nobody in it", none, StringComparison.Ordinal);
        Assert.Null(ShowReader.People(Path.Combine(_dir, "gone.xlsx"), out _, out _));

        // a sheet whose ids cannot stand is no list of anybody
        System.IO.File.WriteAllText(sheet, "Id,Name\r\n7,Alex Morgan\r\n8,Sam Patel\r\n7,Jo Bloggs\r\n");
        Assert.Null(ShowReader.People(sheet, out _, out var twice));
        Assert.Equal("'people.csv' is not read: Rows 2 and 4 have the same id '7'. Nothing was read: give each person their own, or take the Id column out.", twice);
        System.IO.File.WriteAllText(sheet, "ID,Name\r\n 7 ,Alex Morgan\r\n,Sam Patel\r\n");
        Assert.Equal(new string?[] { "7", null }, ShowReader.People(sheet, out _, out _)!.Select(p => p.SheetId));
    }
}
