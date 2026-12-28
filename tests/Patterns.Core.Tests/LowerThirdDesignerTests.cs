using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>The lower-thirds designer's editing logic, with no desk in it.</summary>
public class LowerThirdDesignerTests
{
    private static (ShowState State, LowerThirdDesigner Designer) Fresh()
    {
        var state = new ShowState();
        return (state, new LowerThirdDesigner(state.LowerThirds));
    }

    [Fact]
    public void DesignsAreNamedSoTheyNeverCollideAndTheFirstIsTheDefault()
    {
        var (state, designer) = Fresh();
        var clean = designer.New("Clean");
        var again = designer.New("Clean");
        var blank = designer.New("Blank");
        Assert.NotEqual(clean.Name, again.Name);
        Assert.EndsWith(" 2", again.Name);
        Assert.Empty(blank.Elements);
        Assert.Equal(clean.Id, state.LowerThirds.DefaultDesignId);                // the first design is the default (★)

        var copy = designer.Duplicate(clean);
        Assert.NotEqual(clean.Id, copy.Id);
        Assert.Equal(clean.Elements.Count, copy.Elements.Count);
        Assert.Equal(4, state.LowerThirds.Designs.Count);

        var loaded = new LowerThirdDesign { Name = "" };
        var adopted = designer.Adopt(loaded, "from-file");
        Assert.Equal("from-file", adopted.Name);
        Assert.NotSame(loaded, adopted);
    }

    /// <summary>Whatever names one of the two, by its id, its name or its number, brings the other, and once more puts back every byte, wherever the two are in the list.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(0, 4)]
    [InlineData(3, 1)]
    [InlineData(4, 3)]
    public void TwoReleasesExchangeWhatTheyAreCalledByAndOnceMorePutsItBack(int one, int other)
    {
        var (state, designer) = Fresh();
        for (var i = 0; i < 5; i++) designer.New("Clean").Width = 900 + i;
        var lowers = state.LowerThirds;
        var (a, b) = (lowers.Designs[one], lowers.Designs[other]);
        lowers.DefaultDesignId = a.Id;
        string[][] Names() => lowers.Designs.Select(d => new[] { d.Id, d.Name }).ToArray();
        var (names, before) = (Names(), JsonUtil.Serialize(state));

        designer.Exchange(a, b, lowers, DateTime.UnixEpoch);
        Assert.Equal(names, Names());
        var widths = Enumerable.Range(900, 5).ToArray();
        (widths[one], widths[other]) = (widths[other], widths[one]);
        Assert.Equal(widths, lowers.Designs.Select(d => (int)d.Width));
        Assert.Same(b, lowers.DefaultDesign);

        designer.Exchange(b, a, lowers, DateTime.UnixEpoch);
        Assert.Equal(before, JsonUtil.Serialize(state));
    }

    /// <summary>Who a title shows is not of its release: the one that takes its place shows them, their face as well. A picture that is nobody's stays with its design.</summary>
    [Theory]
    [InlineData("Photo")]
    [InlineData("Sponsor logo")]
    public void WhoeverATitleShowsIsShownByTheOneThatTakesItsPlace(string picture)
    {
        var (state, designer) = Fresh();
        var kim = new LowerThirdEntry { Name = "Kim Lee", Role = "Chair", Company = "Acme", Photo = "/show/kim.png" };
        var alex = new LowerThirdEntry { Name = "Alex Stone", Photo = "/show/alex.png" };
        var lowers = state.LowerThirds;
        lowers.Entries.Add(kim);
        lowers.Entries.Add(alex);
        LowerThirdDesign Title(string own)
        {
            var d = designer.New("Headshot");
            (d.PersonName, d.PersonRole, d.Company) = ("", "", "");
            var e = LowerThirdsConfig.PhotoElement(d)!;
            (e.Name, e.Path) = (picture, own);
            return d;
        }
        var (a, b) = (Title("/one.png"), Title("/two.png"));
        (string, string, string, string) Shown(LowerThirdDesign d) => (d.PersonName, d.PersonRole, d.Company, LowerThirdsConfig.PhotoElement(d)!.Path);

        void Pressed(params (string, string, string, string)[] after)
        {
            var before = JsonUtil.Serialize(state);
            designer.Exchange(a, b, lowers, DateTime.UnixEpoch);
            Assert.Equal(after, new[] { Shown(a), Shown(b) });
            designer.Exchange(b, a, lowers, DateTime.UnixEpoch);
            Assert.Equal(before, JsonUtil.Serialize(state));
        }
        Pressed(("", "", "", "/one.png"), ("", "", "", "/two.png"));
        LowerThirdsConfig.Fill(a, kim);
        Pressed(("", "", "", "/two.png"), ("Kim Lee", "Chair", "Acme", "/show/kim.png"));
        LowerThirdsConfig.Fill(b, alex);                                     // tried in the release that is to come
        Pressed(("Alex Stone", "", "", "/show/alex.png"), ("Kim Lee", "Chair", "Acme", "/show/kim.png"));
    }

    /// <summary>A title that left with its hold stays gone, in the show and in the copy the audience's pictures are drawn from, whatever comes under its id; and the copy has both titles then.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATitleThatLeftByItselfIsNotBroughtBackByTheOneThatTakesItsPlace(bool sandboxed)
    {
        var (state, designer) = Fresh();
        var (a, neon) = (designer.New("Clean"), designer.New("Neon"));
        (a.Timed, a.HoldMs) = (true, 1000);
        var shown = new DateTime(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc);
        state.LowerThirds.Show(a, shown);
        var air = sandboxed ? JsonUtil.Clone(state).LowerThirds : state.LowerThirds;
        var b = designer.New("Clean");
        b.Timed = false;                                                 // it would stay until it is hidden
        var (idA, idB, now) = (a.Id, b.Id, shown.AddMinutes(1));

        designer.Exchange(a, b, air, now);
        foreach (var lowers in new[] { state.LowerThirds, air })
        {
            Assert.Equal((LowerThirdPhase.Gone, false, idB), (LowerThirdDesigner.Phase(lowers, now).Phase, lowers.IsShowing, lowers.ActiveId));
            Assert.Equal((false, true), (lowers.Find(idA)!.Timed, lowers.Find(idB)!.Timed));
            Assert.Equal((3, neon.Name), (lowers.Designs.Count, lowers.Designs[1].Name));
        }
        Assert.Equal(sandboxed, air.Find(idA) != b);

        // the run of another title is no business of theirs
        air.Show(air.Find(neon.Id)!, now);
        designer.Exchange(b, a, air, now);
        Assert.Equal((neon.Id, true), (air.ActiveId, air.IsShowing));
    }

    /// <summary>A design that was drawn here has no release, and a show of such keeps its bytes. A copy is a title of its own, whatever it was copied from.</summary>
    [Fact]
    public void AReleaseIsSavedWithItsDesignAndIsOfNoCopyOfIt()
    {
        var show = new ShowState();
        var design = new LowerThirdDesigner(show.LowerThirds).New("Clean");
        var old = JsonUtil.Serialize(show);
        Assert.DoesNotContain("Origin", old, StringComparison.Ordinal);
        Assert.Null(JsonUtil.Deserialize<ShowState>(old)!.LowerThirds.Find(design.Id)!.Origin);
        Assert.Equal(old, JsonUtil.Serialize(JsonUtil.Deserialize<ShowState>(old)));

        var origin = new TitleOrigin { Package = "Opening", Release = 3, Hash = "sha256:ab", Taken = "cd" };
        design.Origin = origin;
        var back = JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show))!.LowerThirds;
        design = back.Find(design.Id)!;
        Assert.Equal(origin, design.Origin);
        Assert.Equal(origin, design.Clone(newId: false).Origin);
        var designer = new LowerThirdDesigner(back);
        Assert.Null(designer.Duplicate(design).Origin);
        Assert.Null(designer.Adopt(design, "Title").Origin);
        // a file somebody wrote by hand
        Assert.Equal(new TitleOrigin { Release = 2 }, JsonUtil.Deserialize<LowerThirdDesign>("""{"Origin":{"Package":null,"Release":2,"Hash":null,"Taken":null}}""")!.Origin);
    }

    [Fact]
    public void RemovingADesignHidesItMovesTheDefaultAndNamesTheNeighbour()
    {
        var (state, designer) = Fresh();
        var a = designer.New("Clean");
        var b = designer.New("Clean");
        var c = designer.New("Clean");
        var now = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);
        state.LowerThirds.Show(a, now);
        Assert.True(state.LowerThirds.IsShowing);

        var next = designer.Remove(a, now.AddSeconds(2));
        Assert.Same(b, next);                                                     // the neighbour that takes its place
        Assert.Equal(b.Id, state.LowerThirds.DefaultDesignId);                    // the default moved to the first that remains
        Assert.False(state.LowerThirds.IsShowing || state.LowerThirds.HiddenAtUtc is null);
        Assert.Same(b, designer.Remove(c, now));                                  // the last one: its neighbour before it
        Assert.Null(designer.Remove(b, now));
        Assert.Equal("", state.LowerThirds.DefaultDesignId);
    }

    [Fact]
    public void ElementsComeInAtTheDesignsSizeMoveAndTakeTheirKeysAndColours()
    {
        var (_, designer) = Fresh();
        var d = designer.New("Blank");
        d.Width = 1200;
        d.Height = 300;
        var bar = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Bar);
        var text = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Text);
        var image = LowerThirdDesigner.AddElement(d, LowerThirdElementKind.Image);
        Assert.Equal((1200.0, 300.0), (bar.W, bar.H));                             // a bar fills the design
        Assert.Equal(LowerThirdFill.Solid, bar.Fill);
        Assert.Equal((600.0, 80.0), (text.W, text.H));
        Assert.Equal("Text", text.Text);
        Assert.Equal((200.0, 200.0), (image.W, image.H));
        Assert.NotEmpty(text.In);                                                  // a plain fade both ways
        Assert.NotEmpty(text.Out);

        Assert.True(LowerThirdDesigner.MoveElement(d, image, -1));
        Assert.Equal(new[] { bar, image, text }, d.Elements);
        Assert.False(LowerThirdDesigner.MoveElement(d, bar, -1));                 // already first
        Assert.Same(text, LowerThirdDesigner.RemoveElement(d, image));            // the neighbour after it takes the selection

        var keys = text.In.Count;
        LowerThirdDesigner.AddKey(text, isIn: true);
        Assert.Equal(keys + 1, text.In.Count);
        Assert.True(LowerThirdDesigner.RemoveKey(text, text.In[^1], isIn: true));
        Assert.Equal(keys, text.In.Count);

        Assert.True(LowerThirdDesigner.SetColorWord(text, "TextColor:primary"));
        Assert.Equal("primary", text.TextColor);
        Assert.False(LowerThirdDesigner.SetColorWord(text, "NoSuchField:primary"));
        Assert.False(LowerThirdDesigner.SetColorWord(text, "primary"));

        d.InMs = 400;
        d.HoldMs = 0;
        d.OutMs = 600;
        Assert.Equal(400 + LowerThirdDesigner.WaitingHoldMs + 600, LowerThirdDesigner.PreviewLength(d));
        Assert.Equal(1000, LowerThirdDesigner.PreviewLength(null));
        var at = LowerThirdDesigner.ApplyMotion(d, text, LowerThirdMotion.Fade, isIn: false);
        Assert.Equal(400 + LowerThirdDesigner.WaitingHoldMs + 300, at);           // the preview scrubs to the middle of the way out
        Assert.Equal(200, LowerThirdDesigner.ApplyMotion(d, text, LowerThirdMotion.Fade, isIn: true));

        LowerThirdDesigner.PlaceFile(image, Path.Combine("shows", "logo.png"));
        Assert.Equal("logo", image.Name);                                          // named after the file while it had the kind's own name
        image.Name = "Sponsor";
        LowerThirdDesigner.PlaceFile(image, Path.Combine("shows", "other.png"));
        Assert.Equal("Sponsor", image.Name);                                       // a typed name is the operator's
        Assert.Contains("not there", LowerThirdDesigner.FileTrouble(image));
        Assert.Equal("", LowerThirdDesigner.FileTrouble(text));
        Assert.Equal("", LowerThirdDesigner.FileTrouble(null));
    }

    [Fact]
    public void PeopleAreKeptImportedAndExportedWithoutADesk()
    {
        var (state, designer) = Fresh();
        var ada = designer.NewEntry("Ada");
        var ada2 = designer.NewEntry("Ada");
        Assert.Equal("Ada 2", ada2.Name);
        Assert.True(designer.RemoveEntry(ada2, out var next));
        Assert.Same(ada, next);
        Assert.False(designer.RemoveEntry(ada2, out _));                          // already gone

        var dir = TempRun.Folder("patterns-designer-").Path;
        try
        {
            var csv = Path.Combine(dir, "people.csv");
            File.WriteAllText(csv, "Name,Role,Company\nGrace,Engineer,Acme\nAda,Mathematician,Analytical\n");
            var import = designer.ImportPeople(csv, append: false);
            Assert.True(import.Ok);
            Assert.True(import.Replaced);
            Assert.Contains("2 added", import.Words);
            Assert.Equal(2, state.LowerThirds.Entries.Count);
            Assert.Contains(state.LowerThirds.Entries, e => e.Name == "Grace" && e.Role == "Engineer");

            File.WriteAllText(csv, "Name,Role\nAda,Countess\n");
            var appended = designer.ImportPeople(csv, append: true);
            Assert.True(appended.Ok);
            Assert.False(appended.Replaced);
            Assert.Contains("1 updated", appended.Words);
            Assert.Equal(2, state.LowerThirds.Entries.Count);                      // a name already there is updated, never doubled

            var missing = designer.ImportPeople(Path.Combine(dir, "nope.csv"), append: false);
            Assert.False(missing.Ok);
            Assert.Contains("Could not read", missing.Words);

            var exported = designer.ExportPeopleCsv();
            Assert.Contains("Grace", exported);
            Assert.Contains("Countess", exported);
        }
        finally
        {
            TempRun.Remove(dir);
        }
    }

    [Fact]
    public void AReplacedPeopleListKeepsTheIdOfEveryoneStillInItAndTheirCuesStand()
    {
        var state = SettingsStore.Fresh();
        var designer = new LowerThirdDesigner(state.LowerThirds);
        var clean = designer.New("Clean");
        var stack = CueStacks.Caller(state);
        var dir = TempRun.Folder("patterns-designer-").Path;
        try
        {
            var csv = Path.Combine(dir, "people.csv");
            File.WriteAllText(csv, "Name,Role,Company\nGrace,Engineer,Acme\nAda,Mathematician,Analytical\n");
            Assert.True(designer.ImportPeople(csv, append: false).Replaced);
            var grace = state.LowerThirds.Entries[0].Id;
            var ada = state.LowerThirds.Entries[1].Id;
            var graceOn = CueFor(stack, clean, grace);
            var adaOn = CueFor(stack, clean, ada);

            // The same sheet again: the same people.
            var again = designer.ImportPeople(csv, append: false);
            Assert.True(again.Replaced);
            Assert.Contains("2 added, 0 updated", again.Words);
            Assert.Equal(new[] { grace, ada }, state.LowerThirds.Entries.Select(e => e.Id));
            Assert.Equal(0, Broken(state, stack).BrokenCount);

            // Another order, another case, a space round the name: the same person, and only the id is carried — the sheet has the rest.
            File.WriteAllText(csv, "Name,Role\n ada ,Countess\nGrace,Admiral\n");
            Assert.True(designer.ImportPeople(csv, append: false).Replaced);
            var countess = state.LowerThirds.Entries[0];
            Assert.Equal((ada, "Countess", ""), (countess.Id, countess.Role, countess.Company));
            Assert.Equal(grace, state.LowerThirds.Entries[1].Id);
            Assert.Equal(0, Broken(state, stack).BrokenCount);

            // Someone taken off the sheet is gone: their cue is broken, and nobody else has their id.
            File.WriteAllText(csv, "Name,Role\nGrace,Admiral\nEdsger,Guest\n");
            Assert.True(designer.ImportPeople(csv, append: false).Replaced);
            Assert.DoesNotContain(state.LowerThirds.Entries, e => e.Id == ada);
            var report = Broken(state, stack);
            Assert.Contains(report.Issues, p => p.CueId == adaOn.Id && p.Severity == IssueSeverity.Hard);
            Assert.DoesNotContain(report.Issues, p => p.CueId == graceOn.Id);
        }
        finally
        {
            TempRun.Remove(dir);
        }
    }

    [Fact]
    public void AnIdIsGivenOnceHoweverOftenANameIsWritten()
    {
        var (state, designer) = Fresh();
        var entries = state.LowerThirds.Entries;
        entries.Add(new LowerThirdEntry { Name = "Ada" });
        entries.Add(new LowerThirdEntry { Name = "ADA" });
        entries.Add(new LowerThirdEntry { Name = "Grace" });
        var first = entries[0].Id;
        var dir = TempRun.Folder("patterns-designer-").Path;
        try
        {
            var csv = Path.Combine(dir, "people.csv");
            File.WriteAllText(csv, "Name,Role\nAda,Mathematician\nada,Countess\nGrace,Engineer\nNew,Guest\n");
            Assert.True(designer.ImportPeople(csv, append: false).Ok);
            Assert.Equal(new[] { "ada", "Grace", "New" }, entries.Select(e => e.Name));
            Assert.Equal(first, entries[0].Id);
            Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct().Count());
        }
        finally
        {
            TempRun.Remove(dir);
        }
    }

    private static RunCueConfig CueFor(CueStackConfig stack, LowerThirdDesign design, string person)
    {
        var cue = new RunCueConfig { Name = "On" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = design.Id, Value = person });
        stack.Cues.Add(cue);
        return cue;
    }

    private static CueValidationReport Broken(ShowState state, CueStackConfig stack)
        => CueValidator.Validate(state, stack, new CueValidationContext { FileExists = _ => true });
}
