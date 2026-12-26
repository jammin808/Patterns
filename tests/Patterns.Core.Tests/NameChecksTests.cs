using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>Which names will not draw or fit, said before doors: the walk over the show, the desk's words, the counts, and the cue and the Super Check that read them. The measuring is a stand-in.</summary>
public class NameChecksTests
{
    private static readonly Func<bool> Never = () => false;

    private static readonly DateTime Now = DateTime.UnixEpoch.AddHours(1);

    private static TextVerdict Good { get; } = new("", false, true, -10);

    private static (ShowState State, LowerThirdDesign Clean) Show(params string[] names)
    {
        var state = new ShowState();
        var clean = LowerThirdPresets.Create("Clean");
        state.LowerThirds.Designs.Add(clean);
        state.LowerThirds.DefaultDesignId = clean.Id;
        foreach (var name in names) state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name });
        return (state, clean);
    }

    private static NameReport Read(ShowState state, Func<TextAsk, TextVerdict> ask, ShowState? air = null, string selected = "")
        => NameChecks.Read(state, air ?? state, selected, Now, ask, Never)!;

    /// <summary>A probe that finds the trouble a name asks for by its own words.</summary>
    private static TextVerdict ByWords(TextAsk a) => a.Text switch
    {
        "王小明" => new TextVerdict("王小明", false, true, -10),
        "Torn" => new TextVerdict("", true, true, -10),
        "Alexandra" => new TextVerdict("", false, true, 83.6),
        _ => Good,
    };

    [Fact]
    public void ABuildThatCannotTellSaysNothing()
    {
        var (state, clean) = Show("王小明");
        Assert.Null(NameChecks.Read(state, state, "", Now, null, Never));
        Assert.Equal("", NameChecks.OfElement(clean, clean.Elements[^1], state.Brand, null));
        Assert.DoesNotContain(SuperCheck.Run(new CheckFacts()).Rows, r => r.Item == "Names");
        var cue = Cue(state, clean.Id, "王小明");
        Assert.DoesNotContain(CueValidator.Validate(state, CueStacks.Caller(state), new CueValidationContext { FileExists = _ => true }).Issues, i => i.CueId == cue.Id);
    }

    [Fact]
    public void EachTroubleIsSaidInTheDesksWords()
    {
        var (state, clean) = Show("王小明", "Torn", "Alexandra", "M\uFFFDller", "Jane Smith");
        var ids = state.LowerThirds.Entries.Select(e => e.Id).ToList();
        var report = Read(state, ByWords);
        Assert.Equal((5, 4), (report.Checked, report.InTrouble));
        Assert.Equal("Name '王小明' has letters no font on this machine draws: 王小明", report.For(clean.Id, ids[0]));
        Assert.Equal("Name 'Torn' could not be laid out on this machine", report.For(clean.Id, ids[1]));
        Assert.Equal("Name 'Alexandra' runs 84 px out of its box in 'Clean' at its smallest size", report.For(clean.Id, ids[2]));
        Assert.Equal("Name 'M\uFFFDller' lost letters before it reached this desk — save the sheet as Excel or CSV UTF-8 and import it again", report.For(clean.Id, ids[3]));
        Assert.Equal("", report.For(clean.Id, ids[4]));
        Assert.Equal(new[] { NameTrouble.NoGlyph, NameTrouble.NotLaidOut, NameTrouble.RunsOut, NameTrouble.LostLetters }, report.Findings.Select(f => f.Trouble));

        foreach (var e in clean.Elements) e.Shrink = false;
        Assert.Equal("Name 'Alexandra' runs 84 px out of its box in 'Clean' — Shrink to fit is off", Read(state, ByWords).For(clean.Id, ids[2]));
    }

    [Fact]
    public void ARoleAndACompanyAreNamedAsWhatTheyAre()
    {
        var (state, clean) = Show("Jane Smith");
        var jane = state.LowerThirds.Entries[0];
        jane.Role = "Role too long";
        jane.Company = "Company too long";
        clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Role).Uppercase = true;
        var company = clean.Elements.FirstOrDefault(e => e.TextKind == LowerThirdTextKind.Company);
        if (company is null) clean.Elements.Add(new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Company, W = 300 });
        var asked = new List<string>();
        var said = Read(state, a =>
        {
            asked.Add(a.Text);
            return a.Text.Contains("too long", StringComparison.OrdinalIgnoreCase) ? new TextVerdict("", false, true, 0.6) : Good;
        }).For(clean.Id, jane.Id);
        Assert.Contains("ROLE TOO LONG", asked);                                       // asked as it is drawn, said as it was typed
        Assert.Contains("Role 'Role too long' runs 1 px out of its box", said, StringComparison.Ordinal);
        Assert.Contains("; Company 'Company too long' runs 1 px", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("M\uFFFDller", true)]
    [InlineData("Dvo?ák", true)]
    [InlineData("Dvo??k", true)]
    [InlineData("?ukasz Nowak", true)]
    [InlineData("Anna ?wi?tek", true)]
    [InlineData("??? ??", true)]
    [InlineData("??", true)]
    [InlineData("What next???", false)]
    [InlineData("Who? What? Where?", false)]
    [InlineData("?", false)]
    [InlineData("? & answers", false)]
    [InlineData("Q? 12", false)]
    [InlineData("Zoë Łukasz", false)]
    [InlineData("", false)]
    // A whole word lost beside words that came through: marks alone with more after them, or after what leads on to a word.
    [InlineData("??? Wang Xiaoming", true)]
    [InlineData("Wang Xiaoming (???)", true)]
    [InlineData("Dr. ??????", true)]
    [InlineData("CEO, ????????", true)]
    [InlineData("??????, ???????", true)]
    [InlineData("???-???", true)]
    [InlineData("What next ???", false)]
    [InlineData("What? Really??? Yes", false)]
    [InlineData("Coming soon...???", false)]
    [InlineData("“What next”???", false)]
    // An address keeps its query; a role that is no address is read as any other.
    [InlineData("acme.com/watch?v=abc", false)]
    [InlineData("see https://acme.com/?page for more", false)]
    [InlineData("www.acme.com?ref", false)]
    [InlineData("acme.com/find?name", false)]
    [InlineData("Gr?nder/CEO", true)]
    [InlineData("CEO/Gr?nder", true)]
    [InlineData("Dr.M?ller/CEO", true)]
    // Read as losses, though each may be meant: the price of catching a lost first letter.
    [InlineData("?uestlove", true)]
    [InlineData("Why?Now", true)]
    public void LettersLostOnTheWayAreKnownByWhatIsLeft(string text, bool lost) => Assert.Equal(lost, NameChecks.LostLetters(text));

    [Theory]
    [InlineData("Modri? Luka", true)]
    [InlineData("Modri?, Luka", true)]
    [InlineData("Wang Xiaoming ???", true)]
    [InlineData("Luka Modri?", false)]                                                 // a question by its look: nothing tells the two apart
    [InlineData("Anna Lindqvist", false)]
    public void ANameIsNoQuestion(string name, bool lost)
    {
        Assert.Equal(lost, NameChecks.LostLetters(name, name: true));
        Assert.False(NameChecks.LostLetters(name));                                    // as a role or a line of text, each may be one
        var (state, clean) = Show(name);
        Assert.Equal(lost, Read(state, _ => Good).For(clean.Id, state.LowerThirds.Entries[0].Id).Contains("lost letters", StringComparison.Ordinal));
        clean.PersonName = name;
        Assert.Equal(lost, NameChecks.OfElement(clean, clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name), state.Brand, _ => Good).Contains("lost letters", StringComparison.Ordinal));
    }

    [Fact]
    public void TheBrandsCompanyIsNobodysAndIsSaidForEverybodyWhoShowsIt()
    {
        var state = new ShowState();
        var design = LowerThirdPresets.Create("Corporate");
        state.LowerThirds.Designs.Add(design);
        state.Brand.CompanyName = "House too long";
        foreach (var (name, company) in new[] { ("Anna", "Acme"), ("Ben", ""), ("Cara", "") }) state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = name, Company = company });
        var ids = state.LowerThirds.Entries.Select(e => e.Id).ToList();
        static TextVerdict Ask(TextAsk a) => a.Text.Equals("House too long", StringComparison.OrdinalIgnoreCase) ? Good with { OverPx = 184 } : Good;
        const string said = "Company 'House too long' runs 184 px out of its box in 'Corporate' at its smallest size";

        // Whoever was in the design last, the words are the brand kit's, and each person without a company shows them.
        foreach (var last in new[] { 0, 1 })
        {
            LowerThirdsConfig.Fill(design, state.LowerThirds.Entries[last]);
            var report = Read(state, Ask);
            var found = Assert.Single(report.Findings);
            Assert.Equal((said, "", "", design.Id), (found.Words, found.PersonId, found.Person, found.DesignId));
            Assert.Equal(1, report.InTrouble);
            Assert.Equal(("", said, said), (report.For(design.Id, ids[0]), report.For(design.Id, ids[1]), report.For(design.Id, ids[2])));
            Assert.Equal(last == 0 ? "" : said, report.For(design.Id, ""));
        }

        // Everybody has a company: the brand kit's is on no screen, and nothing is said of it.
        foreach (var e in state.LowerThirds.Entries) e.Company = "Acme";
        design.Company = "Acme";
        Assert.Empty(Read(state, Ask).Findings);
    }

    [Fact]
    public void LostLettersAreSaidOnceAndNothingMoreIsAskedOfThoseWords()
    {
        var (state, clean) = Show("Dvo?ák");
        var tag = LowerThirdPresets.Create("Tag");
        state.LowerThirds.Designs.Add(tag);
        var report = Read(state, a => a.Text.Contains('?', StringComparison.Ordinal) ? new TextVerdict("", false, true, 40) : Good, selected: tag.Id);
        var only = Assert.Single(report.Findings);
        Assert.Equal((NameTrouble.LostLetters, ""), (only.Trouble, only.DesignId));
        var id = state.LowerThirds.Entries[0].Id;
        Assert.Equal(only.Words, report.For(clean.Id, id));
        Assert.Equal(only.Words, report.For(tag.Id, id));
    }

    [Fact]
    public void EverybodyIsReadInTheDesignsTheShowUsesAndInNoOther()
    {
        var (state, _) = Show("Jane Smith");
        var designs = new Dictionary<string, LowerThirdDesign>();
        foreach (var (name, width) in new[] { ("Tag", 501.0), ("Neon", 502.0), ("Glass", 503.0), ("Corporate", 504.0) })
        {
            var d = LowerThirdPresets.Create(name);
            d.Elements.First(e => e.TextKind == LowerThirdTextKind.Name).W = width;
            designs[name] = d;
            state.LowerThirds.Designs.Add(d);
        }
        var cue = new RunCueConfig { Name = "Jane" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdPreview, Target = "tag", Value = "Jane Smith" });
        CueStacks.Caller(state).Cues.Add(cue);
        state.LowerThirds.Show(designs["Glass"], DateTime.UnixEpoch);
        var widths = new HashSet<double>();
        Read(state, a =>
        {
            if (a.Text.Equals("Jane Smith", StringComparison.OrdinalIgnoreCase)) widths.Add(a.WidthPx);
            return Good;
        }, selected: designs["Neon"].Id);
        Assert.Superset(new HashSet<double> { 501, 502, 503 }, widths);                // a cue's, the page's, the air's
        Assert.DoesNotContain(504, widths);
    }

    [Fact]
    public void ANameTypedStraightIntoADesignIsFound()
    {
        var (state, clean) = Show("Jane Smith");
        clean.PersonName = "王小明";
        var report = Read(state, ByWords);
        Assert.Equal((2, 1), (report.Checked, report.InTrouble));
        var found = Assert.Single(report.Findings);
        Assert.Equal(("", "王小明", clean.Id), (found.PersonId, found.Person, found.DesignId));
        Assert.Equal(found.Words, report.For(clean.Id, ""));

        // The same name in the library is that person's: one name, one line, and the design's own look-up still answers.
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "王小明", Role = clean.PersonRole });
        report = Read(state, ByWords);
        Assert.Equal((2, 1), (report.Checked, report.InTrouble));
        Assert.Single(report.Findings);
        Assert.Equal(found.Words, report.For(clean.Id, ""));
    }

    /// <summary>A design filled before the library was mended still holds the old word: the mended row is right, and the line is the design's, with what mends it there.</summary>
    [Fact]
    public void AWordOnlyTheDesignHoldsIsTheDesignsAndNotThePersonsWhoseNameItReads()
    {
        const string held = " It is in 'Clean', not in the library: type it again there, or select it and USE Anna Berg again";
        var (state, clean) = Show("Anna Berg", "Bo Ek");
        var anna = state.LowerThirds.Entries[0];
        anna.Role = "Dire??o de Arte";
        LowerThirdsConfig.Fill(clean, anna);
        var theirs = Assert.Single(Read(state, ByWords).Findings);                     // the same word in both is the person's, said once
        Assert.Equal(anna.Id, theirs.PersonId);
        Assert.EndsWith("save the sheet as Excel or CSV UTF-8 and import it again", theirs.Words, StringComparison.Ordinal);

        anna.Role = "Direção de Arte";
        var report = Read(state, ByWords);
        var found = Assert.Single(report.Findings);
        var role = clean.Elements.Single(e => e.TextKind == LowerThirdTextKind.Role);
        Assert.Equal(("", "", clean.Id, role.Id), (found.PersonId, found.Person, found.DesignId, found.ElementId));
        Assert.Equal("Role 'Dire??o de Arte' lost letters before it reached this desk." + held, found.Words);
        Assert.Equal(("", found.Words), (report.OfPerson(anna.Id), report.For(clean.Id, "")));
        Assert.Equal("", report.For(clean.Id, anna.Id));                               // a cue that shows Anna fills the design with the mended row
        Assert.Equal(found.Words, NameChecks.OfElement(clean, role, state.Brand, ByWords, state.LowerThirds.Entries));

        clean.PersonRole = "Alexandra";
        Assert.Equal("Role 'Alexandra' runs 84 px out of its box in 'Clean' at its smallest size." + held, Assert.Single(Read(state, ByWords).Findings).Words);
        LowerThirdsConfig.Fill(clean, anna);
        Assert.Empty(Read(state, ByWords).Findings);
    }

    [Fact]
    public void OfTwoPeopleWithOneNameTheWordIsTheirsWhoHaveIt()
    {
        var (state, clean) = Show("John Smith", "John Smith");
        var (chair, director) = (state.LowerThirds.Entries[0], state.LowerThirds.Entries[1]);
        (chair.Role, director.Role) = ("Chair", "Dire??o");
        LowerThirdsConfig.Fill(clean, director);
        var report = Read(state, ByWords);
        Assert.Equal("1 of 2 names needs a look", report.Value);
        Assert.Equal(director.Id, Assert.Single(report.Findings).PersonId);
        Assert.Equal("", report.OfPerson(chair.Id));
        Assert.NotEqual("", report.OfPerson(director.Id));
    }

    [Fact]
    public void TheWordsANewDesignOpensWithAreNobodys()
    {
        var (state, _) = Show();
        var report = Read(state, _ => new TextVerdict("", false, true, 50));
        Assert.Equal((0, 0), (report.Checked, report.InTrouble));
        Assert.Empty(report.Findings);
        Assert.DoesNotContain(SuperCheck.Run(new CheckFacts { Names = report }).Rows, r => r.Item == "Names");
    }

    [Fact]
    public void WhileTheTwoAreApartTheAirsOwnWordsAreReadToo()
    {
        var (air, onAir) = Show("Jane Smith");
        onAir.PersonName = "王小明";
        air.LowerThirds.Show(onAir, Now);
        var edited = JsonUtil.Clone(air);
        edited.LowerThirds.Designs[0].PersonName = "Jane Smith";
        var report = Read(edited, ByWords, air);
        Assert.Equal("On air: Name '王小明' has letters no font on this machine draws: 王小明", Assert.Single(report.Findings).Words);
        Assert.Equal("", report.For(onAir.Id, ""));                                    // a cue is checked against the edited show

        // A timed one that has left by itself is on air no more, though nobody hid it; one told to stay is.
        Assert.True(air.LowerThirds.IsShowing);
        Assert.Empty(NameChecks.Read(edited, air, "", Now.AddMinutes(1), ByWords, Never)!.Findings);
        air.LowerThirds.RunHoldMs = -1;
        Assert.Single(NameChecks.Read(edited, air, "", Now.AddMinutes(1), ByWords, Never)!.Findings);

        // The same words on both sides are said once, as the edited show's.
        edited.LowerThirds.Designs[0].PersonName = "王小明";
        Assert.StartsWith("Name '", Assert.Single(Read(edited, ByWords, air).Findings).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void AFontThatIsNotHereIsTheDesignsAndNamesNobody()
    {
        var (state, clean) = Show("Jane Smith", "Sam Patel");
        state.Brand.FontFamily = "Gotham";
        var report = Read(state, a => Good with { FamilyFound = a.Family != "Gotham" });
        Assert.Equal((2, 0), (report.Checked, report.InTrouble));
        var found = Assert.Single(report.Findings);
        Assert.Equal((NameTrouble.NoFont, "", ""), (found.Trouble, found.PersonId, found.Person));
        Assert.Equal("Font 'Gotham' is not on this machine: 'Clean' draws in the built-in Inter — install it, then start Patterns again", found.Words);
        Assert.Equal(found.Words, report.For(clean.Id, ""));
        Assert.Equal("", report.For(clean.Id, state.LowerThirds.Entries[0].Id));
        Assert.Equal("1 font is not on this machine", report.Value);
        Assert.Equal("1 font is not on this machine — the Lower thirds page names it", report.Brief);
    }

    [Fact]
    public void TheCountsAndTheirWords()
    {
        Assert.Equal("1 name draws and fits", Read(Show("A B").State, ByWords).Value);
        var good = Read(Show("A B", "C D").State, ByWords);
        Assert.Equal(("2 names draw and fit", "", ""), (good.Value, good.Note, good.Brief));

        var (state, _) = Show(Enumerable.Range(1, 193).Select(i => $"Person {i}").ToArray());
        foreach (var lost in new[] { "A?a", "B?b", "C?c", "D?d" }) state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = lost });
        foreach (var role in new[] { "one", "two" }) state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "王小明", Role = role });
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Alexandra" });
        var report = Read(state, ByWords);
        Assert.Equal((200, 7), (report.Checked, report.InTrouble));
        Assert.Equal("7 of 200 names need a look", report.Value);
        Assert.Equal("7 of 200 names need a look: 4 lost letters, 2 with no font here, 1 past its box — the Lower thirds page names them", report.Brief);
        Assert.StartsWith("FIX: Name 'A?a' lost letters", report.Note, StringComparison.Ordinal);
        Assert.EndsWith("import it again; and 3 more", report.Note, StringComparison.Ordinal);
        Assert.Equal(4, report.Note.Split("lost letters before").Length - 1);

        Assert.Equal("1 of 1 name needs a look", Read(Show("Torn").State, ByWords).Value);
    }

    [Fact]
    public void WhatIsKeptIsBoundedAndTheRestIsCounted()
    {
        var (state, clean) = Show(Enumerable.Range(1, 230).Select(i => $"Person {i}").ToArray());
        var report = Read(state, a => a.Text.StartsWith("Person", StringComparison.OrdinalIgnoreCase) ? new TextVerdict("", false, true, 9) : Good);
        Assert.Equal((NameReport.FindingsKept, 30, 230), (report.Findings.Count, report.More, report.InTrouble));
        Assert.EndsWith("; and 226 more", report.Note, StringComparison.Ordinal);
        Assert.Contains("Person 230", report.For(clean.Id, state.LowerThirds.Entries[^1].Id), StringComparison.Ordinal);   // the cue that names the last still says so
    }

    [Fact]
    public void ALongNameIsCutBetweenLettersAndTheMissingAreEightAtMost()
    {
        var accented = string.Concat(Enumerable.Repeat("e\u0301", 45));
        var (state, clean) = Show(accented);
        var said = Read(state, a => a.Text == accented ? new TextVerdict("一二三四五六七八九", false, true, 0) : Good).For(clean.Id, state.LowerThirds.Entries[0].Id);
        Assert.Contains("'" + string.Concat(Enumerable.Repeat("e\u0301", 40)) + "…'", said, StringComparison.Ordinal);
        Assert.EndsWith(": 一二三四五六七八…", said, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameWordsAreAskedOnce()
    {
        var (state, _) = Show("Jane Smith", "Jane Smith", "Jane Smith");
        var asked = 0;
        Read(state, a =>
        {
            if (a.Text == "Jane Smith") asked++;
            return Good;
        });
        Assert.Equal(1, asked);
    }

    [Fact]
    public void AnEditAsksOnlyOfWhatItChanged()
    {
        var (state, clean) = Show("Jane Smith", "Alexandra", "Torn");
        var kept = new NameAnswers();
        var asked = new List<string>();
        TextVerdict Ask(TextAsk a)
        {
            asked.Add(a.Text);
            return ByWords(a);
        }
        NameReport Again() => NameChecks.Read(state, state, "", Now, Ask, Never, kept)!;
        var first = Again();
        Assert.Contains("Jane Smith", asked);

        asked.Clear();
        var second = Again();
        Assert.Equal(new[] { "Torn" }, asked);                                         // the one that could not be laid out is tried again
        Assert.Equal((first.Note, first.Checked, first.InTrouble), (second.Note, second.Checked, second.InTrouble));

        asked.Clear();
        state.LowerThirds.Entries[0].Name = "Jane Smythe";
        Again();
        Assert.Equal(new[] { "Jane Smythe", "Torn" }, asked);

        // What a finished read did not use is dropped, so the answers are never more than the show's own texts.
        asked.Clear();
        state.LowerThirds.Entries[0].Name = "Jane Smith";
        Again();
        Assert.Contains("Jane Smith", asked);

        // Another width is another question.
        asked.Clear();
        clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name).W += 40;
        Again();
        Assert.Superset(new HashSet<string> { "Jane Smith", "Alexandra", "Torn" }, asked.ToHashSet());
    }

    [Fact]
    public void AReadGivenUpKeepsWhatIsKnownAndTheNextGoesOnFromThere()
    {
        var (state, _) = Show("Jane Smith", "Alexandra", "A B", "C D", "E F");
        var kept = new NameAnswers();
        var asked = new List<string>();
        TextVerdict Ask(TextAsk a)
        {
            asked.Add(a.Text);
            return Good;
        }

        // Given up three texts in, the next asks for the rest alone, and one after that for nothing.
        Assert.Null(NameChecks.Read(state, state, "", Now, Ask, () => asked.Count >= 3, kept));
        var first = asked.ToList();
        Assert.InRange(first.Count, 3, 4);
        asked.Clear();
        Assert.NotNull(NameChecks.Read(state, state, "", Now, Ask, Never, kept));
        Assert.NotEmpty(asked);
        Assert.Empty(asked.Intersect(first));
        asked.Clear();
        Assert.Null(NameChecks.Read(state, state, "", Now, Ask, () => true, kept));
        Assert.NotNull(NameChecks.Read(state, state, "", Now, Ask, Never, kept));
        Assert.Empty(asked);
    }

    [Fact]
    public void ATextTheProbeThrowsAtIsNamedAndTheOthersKeepTheirs()
    {
        var (state, clean) = Show("Alexandra", "Broken", "Jane Smith");
        var asked = 0;
        TextVerdict Ask(TextAsk a)
        {
            asked++;
            return a.Text == "Broken" ? throw new InvalidOperationException("the fonts are gone") : ByWords(a);
        }
        var kept = new NameAnswers();
        var report = NameChecks.Read(state, state, "", Now, Ask, Never, kept)!;
        Assert.Equal((3, 2), (report.Checked, report.InTrouble));
        Assert.Equal("Name 'Broken' could not be laid out on this machine", report.For(clean.Id, state.LowerThirds.Entries[1].Id));
        Assert.Contains("runs 84 px", report.For(clean.Id, state.LowerThirds.Entries[0].Id), StringComparison.Ordinal);
        Assert.Equal("the fonts are gone", report.Fault?.Message);
        clean.PersonName = "Broken";
        Assert.Equal("Name 'Broken' could not be laid out on this machine", NameChecks.OfElement(clean, clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name), state.Brand, Ask));
        asked = 0;
        NameChecks.Read(state, state, "", Now, Ask, Never, kept);
        Assert.Equal(1, asked);                                                        // tried again, and it alone
        Assert.Null(Read(state, ByWords).Fault);
    }

    [Fact]
    public void AReadTheShowHasOvertakenIsGivenUp()
    {
        var (state, _) = Show("A B", "C D", "E F");
        var asked = 0;
        Assert.Null(NameChecks.Read(state, state, "", Now, _ =>
        {
            asked++;
            return Good;
        }, () => asked > 0));
        Assert.InRange(asked, 1, 3);
    }

    [Fact]
    public void ThePageAsksOfOneElement()
    {
        var (state, clean) = Show();
        var name = clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name);
        clean.PersonName = "Alexandra";
        Assert.Equal("Name 'Alexandra' runs 84 px out of its box in 'Clean' at its smallest size", NameChecks.OfElement(clean, name, state.Brand, ByWords));
        var custom = new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Custom, Text = "Torn", FontFamily = "Gotham" };
        Assert.Equal("Text 'Torn' could not be laid out on this machine; Font 'Gotham' is not on this machine: 'Clean' draws in the built-in Inter — install it, then start Patterns again",
            NameChecks.OfElement(clean, custom, state.Brand, a => ByWords(a) with { FamilyFound = a.Family != "Gotham" }));
        Assert.Equal("", NameChecks.OfElement(clean, new LowerThirdElement { Kind = LowerThirdElementKind.Bar }, state.Brand, ByWords));
        Assert.Equal("", NameChecks.OfElement(clean, new LowerThirdElement { Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Date }, state.Brand, ByWords));
    }

    // ---- the readers ----------------------------------------------------------------------------

    private static RunCueConfig Cue(ShowState state, string target, string person, ShowActionKind kind = ShowActionKind.LowerThirdShow)
    {
        var cue = new RunCueConfig { Name = person + " on" };
        cue.Actions.Add(new CueActionConfig { Kind = kind, Target = target, Value = person });
        CueStacks.Caller(state).Cues.Add(cue);
        return cue;
    }

    [Fact]
    public void ACueSaysItSoftlyAndGoNeverAsks()
    {
        var (state, clean) = Show("王小明");
        var bad = Cue(state, clean.Id, "王小明");
        var report = Read(state, ByWords);
        var asked = 0;
        var ctx = new CueValidationContext
        {
            FileExists = _ => true,
            NameTrouble = (d, p) =>
            {
                asked++;
                return report.For(d, p);
            },
        };
        var checks = CueValidator.Validate(state, CueStacks.Caller(state), ctx);
        var issue = Assert.Single(checks.Issues, i => i.CueId == bad.Id);
        Assert.Equal((IssueSeverity.Soft, "action 1: Name '王小明' has letters no font on this machine draws: 王小明"), (issue.Severity, issue.Text));
        Assert.Equal(0, checks.BrokenCount);
        Assert.Null(checks.ReasonFor(bad.Id));
        Assert.Equal(1, asked);

        var go = CueValidator.ValidateOne(state, bad, ctx);
        Assert.Equal(1, asked);                                                        // GO's own check of the cue asks nothing of the names
        Assert.Empty(go.Issues);
    }

    [Fact]
    public void AMissingPhotoDoesNotHideAName()
    {
        var (state, clean) = Show("王小明");
        state.LowerThirds.Entries[0].Photo = @"C:\show\wang.jpg";
        var cue = Cue(state, "", "王小明");                                             // the default design
        var report = Read(state, ByWords);
        var checks = CueValidator.Validate(state, CueStacks.Caller(state), new CueValidationContext { FileExists = _ => false, NameTrouble = report.For });
        Assert.Contains("photo", checks.Warnings[cue.Id], StringComparison.Ordinal);
        Assert.Equal($"{checks.Warnings[cue.Id]}  action 1: {report.For(clean.Id, state.LowerThirds.Entries[0].Id)}", checks.SoftFor(cue.Id));
        Assert.Equal("", checks.SoftFor("no such cue"));
    }

    [Theory]
    [InlineData(ShowActionKind.LowerThirdShow, "")]
    [InlineData(ShowActionKind.LowerThirdPreview, "")]
    [InlineData(ShowActionKind.LowerThirdShowFor, "5")]
    [InlineData(ShowActionKind.LowerThirdHold, "5")]
    public void ACueThatNamesNobodyIsCheckedByTheDesignsOwnWords(ShowActionKind kind, string value)
    {
        var (state, clean) = Show();
        clean.PersonName = "王小明";
        var cue = Cue(state, clean.Id, value, kind);
        var checks = CueValidator.Validate(state, CueStacks.Caller(state), new CueValidationContext { FileExists = _ => true, NameTrouble = Read(state, ByWords).For });
        Assert.Equal("action 1: Name '王小明' has letters no font on this machine draws: 王小明", checks.SoftFor(cue.Id));
        Assert.Equal(0, checks.BrokenCount);
    }

    [Fact]
    public void TheSuperChecksRowNamesThemAndItsBriefDoesNot()
    {
        static CheckRow? Row(NameReport? names) => SuperCheck.Run(new CheckFacts { Names = names }).Rows.SingleOrDefault(r => r.Item == "Names");

        Assert.Null(Row(null));
        var green = Row(Read(Show("A B", "C D").State, ByWords))!;
        Assert.Equal(("SHOW", CheckLight.Green, "2 names draw and fit", "", ""), (green.Section, green.Light, green.Value, green.Note, green.Brief));

        var amber = Row(Read(Show("王小明", "Jane Smith").State, ByWords))!;
        Assert.Equal((CheckLight.Amber, "1 of 2 names needs a look"), (amber.Light, amber.Value));
        Assert.Equal("FIX: Name '王小明' has letters no font on this machine draws: 王小明", amber.Note);
        Assert.Equal("1 of 2 names needs a look: 1 with no font here — the Lower thirds page names it", amber.Brief);
        Assert.DoesNotContain("王小明", amber.Value + amber.Brief, StringComparison.Ordinal);
        Assert.Contains("王小明", SuperCheck.ToText(SuperCheck.Run(new CheckFacts { Names = Read(Show("王小明").State, ByWords) })), StringComparison.Ordinal);   // the file stays on this machine
    }

    [Fact]
    public void AReportTheShowHasLeftBehindIsNeverTheShowsGreen()
    {
        static CheckRow Row(NameReport? names, NameStanding standing)
            => Assert.Single(SuperCheck.Run(new CheckFacts { Names = names, NamesStanding = standing }).Rows, r => r.Item == "Names");

        var good = Read(Show("A B").State, ByWords);
        var bad = Read(Show("王小明").State, ByWords);
        Assert.Equal((CheckLight.Grey, "being read"), (Row(good, NameStanding.Reading).Light, Row(good, NameStanding.Reading).Value));
        Assert.Equal(CheckLight.Grey, Row(null, NameStanding.Reading).Light);
        var before = Row(bad, NameStanding.Reading);
        Assert.Equal((CheckLight.Amber, "at the last read: 1 of 1 name needs a look", bad.Note, "at the last read: " + bad.Brief), (before.Light, before.Value, before.Note, before.Brief));
        Assert.Equal((CheckLight.Grey, "could not be checked"), (Row(null, NameStanding.Failed).Light, Row(null, NameStanding.Failed).Value));
        Assert.Equal(CheckLight.Green, Row(good, NameStanding.Level).Light);
    }

    [Fact]
    public void AQuestionToTheAssistantCarriesTheCountAndNobodysName()
    {
        var report = Read(Show("王小明", "Alexandra").State, ByWords);
        var rows = SuperCheck.Run(new CheckFacts { Names = report }).Rows.Where(r => r.Light is CheckLight.Amber or CheckLight.Red).ToList();
        var graph = EyeGraph.Build(new EyeFacts
        {
            Health = CheckLight.Amber,
            Attention = rows.Select(EyeFacts.AttentionWords).ToList(),
            AttentionAsked = rows.Select(EyeFacts.AttentionBrief).ToList(),
        });
        var desk = graph.Find(EyeGraph.DeskId)!;
        Assert.Contains(desk.Words, w => w.Contains("王小明", StringComparison.Ordinal));  // the desk's own page names them
        var questions = EyeMenus.For(new DeskFacts { AssistantReady = true }, graph, desk).Flatten().Where(e => e.Scope == MenuScope.Ask).Select(e => e.Question).ToList();
        Assert.Equal(2, questions.Count);
        Assert.All(questions, q =>
        {
            Assert.Contains("Names: △ 2 of 2 names need a look: 1 with no font here, 1 past its box", q, StringComparison.Ordinal);
            Assert.DoesNotContain("王小明", q, StringComparison.Ordinal);
            Assert.DoesNotContain("Alexandra", q, StringComparison.Ordinal);
        });

        // Facts with nothing to hold back are asked as they are read, and a replay asks of the record, not of now.
        Assert.Equal(desk.Words, (desk with { AskedWords = desk.Words }).AskedWords);
        var plain = new EyeNode("x", EyeKind.Desk, EyePlane.Video, 1, "x", "", CheckLight.Green) { Words = new[] { "one" } };
        Assert.Equal(plain.Words, plain.AskedWords);
    }

    [Fact]
    public void ATimedDesignIsGoneWhenItsWayOutIsDone()
    {
        var (state, clean) = Show();
        var cfg = state.LowerThirds;
        Assert.Null(LowerThirdClock.GoneAt(cfg, Now));
        cfg.Show(clean, Now, 3000);
        var gone = Now.AddMilliseconds(clean.InMs + 3000 + clean.OutMs);
        void At(DateTime expected, DateTime? actual) => Assert.InRange(Math.Abs((actual!.Value - expected).TotalMilliseconds), 0, 1);
        At(gone, LowerThirdClock.GoneAt(cfg, Now));
        Assert.True(LowerThirdClock.IsLive(cfg, gone.AddMilliseconds(-20)));
        Assert.False(LowerThirdClock.IsLive(cfg, gone.AddMilliseconds(20)));
        Assert.Null(LowerThirdClock.GoneAt(cfg, gone.AddSeconds(1)));
        cfg.Hide(Now.AddSeconds(1));
        At(Now.AddMilliseconds(1000 + clean.OutMs), LowerThirdClock.GoneAt(cfg, Now.AddSeconds(1)));
        cfg.Show(clean, Now, -1);
        Assert.Null(LowerThirdClock.GoneAt(cfg, Now));
    }

    [Theory]
    [InlineData(LowerThirdTextKind.Name, "Jane")]
    [InlineData(LowerThirdTextKind.Role, "CEO")]
    [InlineData(LowerThirdTextKind.Company, "Acme")]
    [InlineData(LowerThirdTextKind.Custom, "")]
    public void AnElementsWordsAreOnePlaces(LowerThirdTextKind kind, string words)
    {
        Assert.Equal(words, LowerThirdWords.Of(kind, "Jane", "CEO", "Acme", "House"));
        Assert.Equal(kind == LowerThirdTextKind.Company ? "House" : words, LowerThirdWords.Of(kind, "Jane", "CEO", "", "House"));
    }

    [Fact]
    public void TheLayoutANameRunsOutInIsNamed()
    {
        var (state, clean) = Show("Alexandra");
        var name = clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name);
        var tall = LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall)!;
        var place = LowerThirdLayouts.OwnPlaceOf(tall, name)!;
        place.W = 200;
        TextVerdict Ask(TextAsk a) => a.WidthPx < 250 && a.Lines == 1 ? Good with { OverPx = 12 } : Good;
        const string said = "Name 'Alexandra' runs 12 px out of its box in the tall layout of 'Clean' at its smallest size";
        Assert.Equal(said, Read(state, Ask).For(clean.Id, state.LowerThirds.Entries[0].Id));
        Assert.Equal((1, 1), (Read(state, Ask).Checked, Read(state, Ask).InTrouble));    // a name, however many layouts it is read in
        clean.PersonName = "Alexandra";
        Assert.Equal(said, NameChecks.OfElement(clean, name, state.Brand, Ask, layout: tall));
        Assert.Equal("", NameChecks.OfElement(clean, name, state.Brand, Ask));
        place.LineBreaks = 1;
        Assert.Empty(Read(state, Ask).Findings);
        // both of them: each is named
        (name.W, place.LineBreaks) = (200, 0);
        Assert.Equal(new[] { "the main layout of 'Clean'", "the tall layout of 'Clean'" },
            Read(state, Ask).Findings.Select(f => f.Words.Split(" out of its box in ")[1].Replace(" at its smallest size", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void ABoxIsMeasuredByItsHeightOnlyForMoreThanOneLine()
    {
        var (state, clean) = Show("Anna");
        var name = clean.Elements.First(e => e.TextKind == LowerThirdTextKind.Name);
        TextAsk Asked()
        {
            TextAsk? last = null;
            NameChecks.OfElement(clean, name, state.Brand, a => { last = a; return Good; });
            return last!.Value;
        }
        Assert.Equal((0, 1), (Asked().HeightPx, Asked().Lines));
        name.LineBreaks = 2;
        Assert.Equal((name.H, 3), (Asked().HeightPx, Asked().Lines));
    }

    [Fact]
    public void LettersNoFontDrawsAreSaidOnceForAllTheLayouts()
    {
        var (state, clean) = Show("王小明", "Hans M?ller");
        LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall);
        LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Square);
        Assert.Equal(new[] { NameTrouble.NoGlyph, NameTrouble.LostLetters }, Read(state, ByWords).Findings.Select(f => f.Trouble));
    }
}
