using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>What the page that mends the names says of them, and what each person's row and menu says: the report's own words, never a clean show while one is not known to be.</summary>
public class NameBandTests
{
    private static readonly DateTime Now = DateTime.UnixEpoch.AddHours(1);

    private static TextVerdict Good { get; } = new("", false, true, -10);

    private static TextVerdict Fake(TextAsk a) => a.Text.StartsWith("Zz", StringComparison.OrdinalIgnoreCase) ? Good with { OverPx = 84 } : Good;

    private static (ShowState State, LowerThirdDesign Clean) Show(IEnumerable<string> names)
    {
        var state = new ShowState();
        var clean = LowerThirdPresets.Create("Clean");
        state.LowerThirds.Designs.Add(clean);
        state.LowerThirds.DefaultDesignId = clean.Id;
        foreach (var name in names) state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name });
        return (state, clean);
    }

    private static NameReport Read(ShowState state, Func<TextAsk, TextVerdict>? ask = null, ShowState? air = null)
        => NameChecks.Read(state, air ?? state, "", Now, ask ?? Fake, () => false)!;

    private static IEnumerable<string> TwoHundred(int bad)
        => Enumerable.Range(1, bad).Select(i => $"Zz {i}").Concat(Enumerable.Range(1, 200 - bad).Select(i => $"Person {i}"));

    [Fact]
    public void ACleanShowIsSaidInWordsAndAShape()
    {
        var band = NameBand.Of(Read(Show(TwoHundred(0)).State), NameStanding.Level, people: true);
        Assert.Equal((CheckLight.Green, "✓", "200 names draw and fit on this machine", ""), (band.Light, band.Mark, band.Words, band.More));
        Assert.Empty(band.Lines);
        Assert.Equal("1 name draws and fits on this machine", NameBand.Of(Read(Show(new[] { "Anna" }).State), NameStanding.Level, people: true).Words);
    }

    [Fact]
    public void WhatIsWrongIsCountedAndTheFirstEightHaveALineEach()
    {
        var seven = NameBand.Of(Read(Show(TwoHundred(7)).State), NameStanding.Level, people: true);
        Assert.Equal((CheckLight.Amber, "△", "7 of 200 names need a look before doors", ""), (seven.Light, seven.Mark, seven.Words, seven.More));
        Assert.Equal(Enumerable.Range(1, 7).Select(i => $"Zz {i}"), seven.Lines.Select(f => f.Person));

        var eleven = NameBand.Of(Read(Show(TwoHundred(11)).State), NameStanding.Level, people: true);
        Assert.Equal((NameBand.LinesShown, "and 3 more"), (eleven.Lines.Count, eleven.More));

        // The findings past those the report keeps are counted too.
        var all = Read(Show(Enumerable.Range(1, 230).Select(i => $"Zz {i}")).State);
        Assert.Equal(30, all.More);
        Assert.Equal("and 222 more", NameBand.Of(all, NameStanding.Level, people: true).More);
    }

    [Fact]
    public void AFontThatIsNotHereIsSaidWithoutBlamingAName()
    {
        var (state, _) = Show(new[] { "Anna" });
        state.Brand.FontFamily = "Gotham";
        var band = NameBand.Of(Read(state, a => Good with { FamilyFound = a.Family != "Gotham" }), NameStanding.Level, people: true);
        Assert.Equal((CheckLight.Amber, "1 font is not on this machine"), (band.Light, band.Words));
        Assert.Equal("", Assert.Single(band.Lines).PersonId);
    }

    /// <summary>The band and the Super Check's row are two readers of one report: in every standing they show the same light, and the band's words hold the row's.</summary>
    [Fact]
    public void TheBandFollowsTheSuperChecksRowInEveryStanding()
    {
        var good = Read(Show(new[] { "Anna" }).State);
        var bad = Read(Show(new[] { "Anna", "Zz" }).State);
        var nobody = Read(new ShowState());
        foreach (var report in new[] { good, bad, nobody, null })
        {
            foreach (var standing in Enum.GetValues<NameStanding>())
            {
                if (standing == NameStanding.Failed && report is not null) continue;      // a failed read leaves no report
                var row = SuperCheck.Run(new CheckFacts { Names = report, NamesStanding = standing }).Rows.SingleOrDefault(r => r.Item == "Names");
                var band = NameBand.Of(report, standing, people: true);
                Assert.Equal(row is null, band.Words.Length == 0);
                if (row is null) continue;
                Assert.Equal(row.Light, band.Light);
                Assert.Contains(row.Value, band.Words, StringComparison.Ordinal);
                Assert.True(band.Light != CheckLight.Green || standing == NameStanding.Level);
            }
        }
    }

    [Fact]
    public void WhileAReadRunsOrHasFailedNothingIsClaimed()
    {
        var good = Read(Show(new[] { "Anna" }).State);
        var bad = Read(Show(new[] { "Zz" }).State);
        var reading = NameBand.Of(good, NameStanding.Reading, people: true);
        Assert.Equal((CheckLight.Grey, "○", "The names are being read"), (reading.Light, reading.Mark, reading.Words));
        Assert.Equal(reading.Words, NameBand.Of(null, NameStanding.Reading, people: true).Words);
        var before = NameBand.Of(bad, NameStanding.Reading, people: true);
        Assert.Equal((CheckLight.Amber, "at the last read: 1 of 1 name needs a look"), (before.Light, before.Words));
        Assert.Single(before.Lines);                                                   // the lines stay to be pressed
        var failed = NameBand.Of(null, NameStanding.Failed, people: true);
        Assert.Equal((CheckLight.Grey, "The names could not be checked — whether each draws and fits is not known; the log says why, and an edit to a lower third tries again"), (failed.Light, failed.Words));

        // Nobody in the library and nothing found before: an edit to a design puts no band on the page and takes none away.
        Assert.Equal("", NameBand.Of(null, NameStanding.Reading, people: false).Words);
        Assert.Equal("", NameBand.Of(Read(new ShowState()), NameStanding.Reading, people: false).Words);
        Assert.NotEqual("", NameBand.Of(good, NameStanding.Reading, people: false).Words);
        Assert.Equal("", NameBand.None.Mark);

        Assert.Equal(new[] { "level", "reading", "failed", "none", "reading" }, new[]
        {
            NameBand.StandingWord(good, NameStanding.Level), NameBand.StandingWord(good, NameStanding.Reading), NameBand.StandingWord(null, NameStanding.Failed),
            NameBand.StandingWord(null, NameStanding.Level), NameBand.StandingWord(null, NameStanding.Reading),
        });
    }

    [Fact]
    public void APersonsRowSaysWhatIsWrongWithThemInEveryDesignRead()
    {
        var (state, clean) = Show(Enumerable.Range(1, 230).Select(i => $"Zz {i}").Append("Anna"));
        var (first, last, anna) = (state.LowerThirds.Entries[0], state.LowerThirds.Entries[229], state.LowerThirds.Entries[230]);
        var report = Read(state);
        Assert.Equal("Name 'Zz 1' runs 84 px out of its box in 'Clean' at its smallest size", report.OfPerson(first.Id));
        Assert.StartsWith("Name 'Zz 230' runs", report.OfPerson(last.Id), StringComparison.Ordinal);     // past the findings kept: still said on their row
        Assert.Equal(("", ""), (report.OfPerson(anna.Id), report.OfPerson("nobody")));

        // Another design a cue names, a role and a company beside the name: two are said and the rest counted.
        var tag = LowerThirdPresets.Create("Tag");
        state.LowerThirds.Designs.Add(tag);
        var cue = new RunCueConfig { Number = "01", Name = "Speaker" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = tag.Id, Value = first.Id });
        CueStacks.Caller(state).Cues.Add(cue);
        first.Role = "Zz role";
        report = Read(state);
        Assert.StartsWith("Name 'Zz 1' runs 84 px out of its box in 'Clean' at its smallest size; Role 'Zz role' runs", report.OfPerson(first.Id), StringComparison.Ordinal);
        Assert.Matches("; and [1-9] more$", report.OfPerson(first.Id));

        // The brand kit's company is nobody's: said once on the page, on no person's row.
        state.Brand.CompanyName = "Zz Holdings";
        clean.Elements.Add(new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Company, W = 300 });
        report = Read(state);
        Assert.Contains(report.Findings, f => f.Words.Contains("Zz Holdings", StringComparison.Ordinal) && f.PersonId.Length == 0);
        Assert.Equal("", report.OfPerson(anna.Id));
    }

    /// <summary>What the audience's copy alone says is marked as the air's: on the person's row when it is their own word, the design's when their row says another.</summary>
    [Fact]
    public void WhatOnlyTheAudiencesCopySaysIsMarkedAsTheAirs()
    {
        var (edited, clean) = Show(new[] { "Anna" });
        var anna = edited.LowerThirds.Entries[0];
        var air = JsonUtil.Clone(edited);
        var showing = air.LowerThirds.Designs[0];
        showing.PersonName = "Anna";
        showing.PersonRole = "Zz role";
        air.LowerThirds.Show(showing, Now);
        var report = Read(edited, air: air);
        var said = Assert.Single(report.Findings);
        Assert.Equal((true, "", clean.Id), (said.OnAir, said.PersonId, said.DesignId));
        Assert.Equal("On air: Role 'Zz role' runs 84 px out of its box in 'Clean' at its smallest size", said.Words);
        Assert.Equal(("", ""), (report.OfPerson(anna.Id), report.For(clean.Id, "")));  // a cue shows the edited design, which says nothing of the kind

        // Her own name in a box the edit has since made wide enough.
        showing.PersonRole = "";
        showing.Elements.Single(e => e.TextKind == LowerThirdTextKind.Name).W = 77;
        report = Read(edited, a => a.WidthPx is > 76 and < 78 ? Good with { OverPx = 84 } : Good, air);
        said = Assert.Single(report.Findings);
        Assert.Equal((true, anna.Id), (said.OnAir, said.PersonId));
        Assert.StartsWith("On air: Name 'Anna'", report.OfPerson(anna.Id), StringComparison.Ordinal);
        Assert.Equal("", report.For(clean.Id, anna.Id));
    }

    /// <summary>The words of a read the show has moved past are the last read's in a menu as they are on the band and in STATE.</summary>
    [Fact]
    public void AMenuSaysWhichReadItsWordsAreOf()
    {
        var jane = new LowerThirdEntry { Name = "Jane Doe", NameTrouble = "runs out" };
        Assert.Equal("runs out", MenuPerson.Of(jane, NameStanding.Level).Trouble);
        Assert.Equal("at the last read: runs out", MenuPerson.Of(jane, NameStanding.Reading).Trouble);
        Assert.Equal("", MenuPerson.Of(new LowerThirdEntry { Name = "Sam" }, NameStanding.Reading).Trouble);
    }

    /// <summary>A line a menu shows for a person names that person: of two of one name each by their own word, on the desk's menus and on a deck's.</summary>
    [Fact]
    public void AMenusLineNamesTheOneItIsOf()
    {
        var lib = new LowerThirdsConfig();
        foreach (var id in new[] { "7", "8" }) lib.Entries.Add(new LowerThirdEntry { Name = "Alex Morgan", SheetId = id });
        lib.Entries.Add(new LowerThirdEntry { Name = "Sam" });
        var people = lib.Entries.Select(e => MenuPerson.Of(e, NameStanding.Level, lib.WordFor(e))).ToArray();
        var second = lib.Entries[1].Id;
        Assert.Equal(new[] { lib.Entries[0].Id, second, "Sam" }, people.Select(p => p.Word));
        Assert.Equal(new[] { "Alex Morgan", "Alex Morgan", "Sam" }, people.Select(p => p.Name));
        var d = new DeskFacts { Designs = new[] { new MenuDesign("D1", "Neon", true, false, false) }, People = people };
        Assert.Equal("PERSON " + second, DeskMenus.Person(d, people[1]).Find("person.air")!.Wire);
        Assert.Equal("LT PVW Neon WITH " + second, DeskMenus.Person(d, people[1]).Find("person.preview.with:D1")!.Wire);
        Assert.Equal("LT Neon WITH " + second, DeskMenus.LowerThird(d, d.Designs[0]).Find("lt.air.with:" + people[1].Id)!.Wire);
        var onDeck = DeskMenus.Page(d, new PageFacts("Lower thirds")).Find("person:" + people[1].Id)!;
        Assert.Equal(("PERSON " + second, "PERSON " + second, second), (onDeck.Wire, onDeck.Menu, onDeck.Action!.Value.Value));
    }

    [Fact]
    public void EveryMenuThatListsAPersonSaysWhatIsWrongFirstAndNoQuestionCarriesIt()
    {
        const string trouble = "Name 'Jane Doe' runs 84 px out of its box in 'Neon' at its smallest size";
        var (jane, sam) = (new MenuPerson("P1", "Jane Doe", "CEO — Acme", trouble), new MenuPerson("P2", "Sam", "", trouble));
        var d = new DeskFacts { AssistantReady = true, Designs = new[] { new MenuDesign("D1", "Neon", true, false, false) }, People = new[] { jane, sam } };

        Assert.Equal(trouble + " · CEO — Acme", DeskMenus.Person(d, jane).Subtitle);
        Assert.Equal(trouble, DeskMenus.Person(d, sam).Subtitle);
        Assert.Equal("CEO — Acme", DeskMenus.Person(d, jane with { Trouble = "" }).Subtitle);
        var design = DeskMenus.LowerThird(d, d.Designs[0]);
        foreach (var id in new[] { "lt.preview.with:P1", "lt.air.with:P1" }) Assert.Equal(trouble + " · CEO — Acme", design.Find(id)!.Detail);
        var page = DeskMenus.Page(d, new PageFacts("Lower thirds"));
        Assert.Equal(trouble + " · CEO — Acme", page.Find("person:P1")!.Detail);
        Assert.Equal(trouble + " · On air now, in the show's default design", page.Find("person:P2")!.Detail);

        var asks = new[] { DeskMenus.Person(d, jane), design, page }.SelectMany(m => m.Flatten()).Where(e => e.Scope == MenuScope.Ask).ToList();
        Assert.NotEmpty(asks);
        Assert.All(asks, e => Assert.DoesNotContain("84 px", e.Question, StringComparison.Ordinal));
    }

    /// <summary>The words on a person's row are the desk's chrome: writing them moves no section of the show, and no copy or file carries them.</summary>
    [Fact]
    public void ThePersonsWordsAreNeverTheShows()
    {
        var (state, _) = Show(new[] { "Jane Doe" });
        var (published, chrome) = (0, 0);
        var watch = new ChangeTracker(state, () => published++, trackSections: true, onRuntimeOnlyChanged: () => chrome++);
        watch.TakeDirty();
        var version = watch.Version;
        var jane = state.LowerThirds.Entries[0];
        var raised = new List<string?>();
        jane.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        jane.NameTrouble = "runs out";
        jane.NameTrouble = "runs out";                                                 // the same words again are no change
        Assert.Equal((0, 1), (published, chrome));
        Assert.Equal(version, watch.Version);
        Assert.Empty(watch.TakeDirty()!);
        Assert.Equal(new[] { nameof(LowerThirdEntry.NameTrouble) }, raised);
        Assert.Equal("", jane.Clone().NameTrouble);
        Assert.DoesNotContain("runs out", System.Text.Json.JsonSerializer.Serialize(state.LowerThirds), StringComparison.Ordinal);
    }
}
