using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>Who is told that a lower third draws the wrong layout, or runs past the side: the sentence, the Super Check's row, a cue's soft word and an export's note.</summary>
public class LowerThirdLayoutReadTests
{
    private static readonly ShapeCanvas Lobby = new("3 · Lobby", 1080, 1920);
    private static readonly ShapeCanvas Main = new("1 · Main", 1920, 1080);

    private static readonly DateTime At = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static LayoutReport Report(LowerThirdDesign design, params ShapeCanvas[] canvases)
        => new(LowerThirdLayoutRead.Read(new[] { design }, canvases), Array.Empty<LayoutFinding>());

    [Fact]
    public void TheSentenceNamesTheScreenItsSizeAndThePixels()
    {
        var clean = LowerThirdPresets.Create("Clean");
        var report = Report(clean, Main, Lobby);
        const string past = "'Clean' has no tall layout: on 3 · Lobby (1080x1920) it draws the main one, which runs 733 px past the side.";
        Assert.Equal(past, report.For(clean.Id));
        Assert.Equal(past, report.PastOf(clean.Id));
        Assert.Equal(new[] { past }, report.Sentences(pastAlone: false));
        Assert.Equal("", report.For("no such design"));

        // Where the main one fits there is a note and nothing amber.
        clean.ScalePct = 50;
        var fits = Report(clean, Main, Lobby);
        Assert.Equal("'Clean' has no tall layout: on 3 · Lobby (1080x1920) it draws the main one.", fits.For(clean.Id));
        Assert.Equal("", fits.PastOf(clean.Id));
        Assert.Empty(fits.Sentences(pastAlone: true));

        // With the layout there is nothing to say; made too wide by hand, it is named as its own.
        var tall = LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall)!;
        Assert.Equal("", Report(clean, Main, Lobby).For(clean.Id));
        tall.Width = 1200;                                                       // a bar off both sides, as its maker saw it on the stage
        tall.ScalePct = 100;
        var own = new ShapeCanvas("3 · Lobby", 1000, 2400);
        Assert.Equal("", Report(clean, Lobby).PastOf(clean.Id));                 // on the stage it was made on it was made so
        Assert.Equal(LowerThirdLayouts.On(clean, own.Width, own.Height), tall);
        Assert.Equal("", Report(clean, own).PastOf(clean.Id));                   // and no further past on a canvas that shows it alike
    }

    [Fact]
    public void AReplyCountsTheOutputsPastTheSideAndIsEmptyWhenAllFits()
    {
        var clean = LowerThirdPresets.Create("Clean");
        string Reply(params ShapeCanvas[] on) => LayoutReport.Reply(LowerThirdLayoutRead.Read(new[] { clean }, on));
        Assert.Equal("", Reply(Main));
        Assert.Equal("", Reply());
        Assert.Equal("main layout on 1 tall output, past the side", Reply(Main, Lobby));
        clean.Width = 1200;                                                      // wider than a square and inside a wide screen
        Assert.Equal("main layout on 2 tall outputs, main layout on 1 square output, past the side", Reply(Lobby, new("4 · Bar", 1080, 1920), new("5 · Cube", 1080, 1080)));
        LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall);
        Assert.Equal("", Reply(Main, Lobby));
    }

    [Fact]
    public void OnlyADesignTheShowUsesIsReadAndAWallOnce()
    {
        var state = new ShowState();
        LowerThirdDesign Add(string preset)
        {
            var d = LowerThirdPresets.Create(preset);
            d.Id = preset;
            state.LowerThirds.Designs.Add(d);
            return d;
        }
        var (star, cued, on, picked, nobody) = (Add("Clean"), Add("Broadcast"), Add("Glass"), Add("Neon"), Add("Corporate"));
        state.LowerThirds.DefaultDesignId = star.Id;
        var cue = new RunCueConfig { Name = "Name on" };
        cue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = cued.Id });
        CueStacks.Caller(state).Cues.Add(cue);
        Assert.Equal(new[] { star, cued }, LowerThirdLayoutRead.InUse(state, "", At));
        state.LowerThirds.Show(on, At, 1000);
        Assert.Equal(new[] { star, cued, on, picked }, LowerThirdLayoutRead.InUse(state, picked.Id, At));
        Assert.DoesNotContain(nobody, LowerThirdLayoutRead.InUse(state, picked.Id, At));
        Assert.Equal(new[] { star, cued, picked }, LowerThirdLayoutRead.InUse(state, picked.Id, At.AddMinutes(1)));   // it left by itself

        Assert.Single(LowerThirdLayoutRead.Read(new[] { star, star }, new[] { Lobby, Lobby }));
    }

    private static CheckRow? Row(LayoutReport? report) => SuperCheck.Run(new CheckFacts { Layouts = report }).Rows.SingleOrDefault(r => r.Item == "Layouts");

    [Fact]
    public void TheSuperChecksRowIsAmberPastTheSideAndGreenWithANoteWhereTheMainOneFits()
    {
        Assert.Null(Row(null));
        Assert.Null(Row(LayoutReport.Empty));

        var clean = LowerThirdPresets.Create("Clean");
        var amber = Row(Report(clean, Main, Lobby))!;
        Assert.Equal((CheckLight.Amber, "1 lower third past the side"), (amber.Light, amber.Value));
        Assert.StartsWith("'Clean' has no tall layout: on 3 · Lobby (1080x1920)", amber.Note, StringComparison.Ordinal);
        Assert.EndsWith(" FIX: add a tall layout on the Lower thirds page.", amber.Note, StringComparison.Ordinal);

        var many = Row(Report(clean, Enumerable.Range(1, 5).Select(n => new ShapeCanvas($"{n} · Side", 1080, 1920)).ToArray()))!;
        Assert.Contains("lower thirds past the side in 5 places", many.Value, StringComparison.Ordinal);
        Assert.Contains("3 · Side", many.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("4 · Side", many.Note, StringComparison.Ordinal);
        Assert.Contains("And 2 more.", many.Note, StringComparison.Ordinal);

        clean.ScalePct = 50;
        var note = Row(Report(clean, Main, Lobby))!;
        Assert.Equal(CheckLight.Green, note.Light);
        Assert.Equal("'Clean' has no tall layout: on 3 · Lobby (1080x1920) it draws the main one.", note.Note);
        LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall);
        Assert.Equal((CheckLight.Green, ""), (Row(Report(clean, Main, Lobby))!.Light, Row(Report(clean, Main, Lobby))!.Note));
    }

    [Fact]
    public void TheAirsOwnSentenceIsSaidBesideTheEditsWhereTheyPart()
    {
        var clean = LowerThirdPresets.Create("Clean");
        var edited = clean.Clone(newId: false);
        LowerThirdDesigner.AddLayout(edited, LowerThirdShape.Tall);
        var report = new LayoutReport(LowerThirdLayoutRead.Read(new[] { edited }, new[] { Lobby }), LowerThirdLayoutRead.Read(new[] { clean }, new[] { Lobby }));
        Assert.Equal(("", ""), (report.For(clean.Id), report.PastOf(clean.Id)));
        Assert.Contains("733 px", report.OnAir(clean.Id), StringComparison.Ordinal);
        Assert.StartsWith("on air: 'Clean' has no tall layout", Assert.Single(report.Sentences(pastAlone: true)), StringComparison.Ordinal);
        Assert.Single((report with { Show = report.Air }).Sentences(pastAlone: true));     // the same words are said once
    }

    [Fact]
    public void TheRemedyIsOneThatMendsWhatIsSaid()
    {
        const string wider = "make the wide layout narrower, or change its margin or its scale, on the Lower thirds page";
        const string update = "put the edit on air with UPDATE ON AIR on the Lower thirds page";
        var clean = LowerThirdPresets.Create("Clean");
        (clean.Width, clean.MarginX, clean.Anchor) = (1920, 0, Anchor9.BottomCenter);
        var stage = new ShapeCanvas("1 · Stage", 1280, 1024);

        // 5:4 is wide: it draws the main layout, and no other could be added for it.
        var row = Row(Report(clean, stage))!;
        Assert.Equal((CheckLight.Amber, "'Clean' runs 270 px past the side on 1 · Stage (1280x1024). FIX: " + wider + "."), (row.Light, row.Note));
        Assert.Null(LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Wide));
        Assert.Equal(new[] { "add a tall layout on the Lower thirds page", "add a square layout on the Lower thirds page", wider }.Order(),
            Report(clean, stage, Lobby, new("4 · Side", 1080, 1920), new("5 · Cube", 1080, 1080)).Remedies(pastAlone: true).Order());

        // A shape's own layout that runs past is there already.
        var own = LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall)!;
        (own.Width, own.ScalePct) = (1080, 100);
        var narrow = new ShapeCanvas("6 · Slim", 1080, 1350);
        own.Anchor = Anchor9.BottomLeft;
        own.MarginX = 0;
        Assert.Empty(Report(clean, narrow).Remedies(pastAlone: true));
        var found = new LayoutFinding("d", "Clean", narrow, Own: true, PastPx: 9);
        Assert.Equal("make the tall layout narrower, or change its margin or its scale, on the Lower thirds page", found.Remedy);

        // What the edit has mended is mended on air by the edit; what it has not is mended in the edit.
        var onAir = LowerThirdPresets.Create("Clean");
        var edited = onAir.Clone(newId: false);
        LayoutFinding Air() => Assert.Single(LowerThirdLayoutRead.ReadAir(onAir, edited, new[] { Lobby }));
        Assert.Equal("add a tall layout on the Lower thirds page", Air().Remedy);
        Assert.Equal("add a tall layout on the Lower thirds page", Assert.Single(LowerThirdLayoutRead.ReadAir(onAir, null, new[] { Lobby })).Remedy);
        LowerThirdDesigner.AddLayout(edited, LowerThirdShape.Tall);
        Assert.Equal(update, Air().Remedy);
        Assert.Contains("733 px", Air().Words, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ShowActionKind.LowerThirdShow, "", true)]
    [InlineData(ShowActionKind.LowerThirdPreview, "", true)]
    [InlineData(ShowActionKind.LowerThirdShowFor, "5", true)]
    [InlineData(ShowActionKind.LowerThirdHold, "5", false)]
    public void ACueThatShowsADesignPastTheSideSaysSoSoftly(ShowActionKind kind, string value, bool said)
    {
        var state = new ShowState();
        var clean = LowerThirdPresets.Create("Clean");
        state.LowerThirds.Designs.Add(clean);
        var cue = new RunCueConfig { Name = "Name on" };
        cue.Actions.Add(new CueActionConfig { Kind = kind, Target = clean.Id, Value = value });
        CueStacks.Caller(state).Cues.Add(cue);
        var asked = 0;
        string Trouble(string id)
        {
            asked++;
            return Report(clean, Main, Lobby).PastOf(id);
        }
        var ctx = new CueValidationContext { FileExists = _ => true, LayoutTrouble = Trouble };
        var checks = CueValidator.Validate(state, CueStacks.Caller(state), ctx);
        Assert.Equal(said ? "action 1: " + Report(clean, Lobby).PastOf(clean.Id) : "", checks.SoftFor(cue.Id));
        Assert.Equal(0, checks.BrokenCount);
        Assert.Equal(said ? 1 : 0, asked);
        Assert.Empty(CueValidator.ValidateOne(state, cue, ctx).Issues);
        Assert.Equal(said ? 1 : 0, asked);                                        // GO asks nothing of it
    }

    [Fact]
    public void AnExportNotesEachShapeItHasNoLayoutForOnceAndGoesOn()
    {
        using var dir = TempRun.Folder("lt-layout-note-");
        var folder = Path.Combine(dir, "out");
        var clean = LowerThirdPresets.Create("Clean");
        ExportPlan Plan(params ExportSize[] sizes) => ExportPlan.Of(
            new ExportRequest { Design = clean, Brand = new BrandKit(), People = new[] { new LowerThirdEntry { Name = "Alex Morgan", Role = "Chair" } }, Sizes = sizes, HoldMs = 5000, Folder = folder },
            new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false)));
        string[] Said(ExportPlan plan) => plan.Notes.Where(n => n.Matter == ExportMatter.Layout).Select(n => n.Words).ToArray();

        var plan = Plan(new(1920, 1080), new(1080, 1920), new(720, 1280), new(1080, 1080));
        Assert.Equal(new[]
        {
            "'Clean' has no tall layout, so 1080x1920, 720x1280 are drawn in the main one: add a tall layout on the Lower thirds page for one",
            "'Clean' has no square layout, so 1080x1080 is drawn in the main one: add a square layout on the Lower thirds page for one",
        }, Said(plan));
        Assert.All(plan.Notes.Where(n => n.Matter == ExportMatter.Layout), n => Assert.DoesNotContain("Clean", n.Listed, StringComparison.Ordinal));
        Assert.True(plan.Ready, string.Join(" ", plan.Refusals.Select(r => r.Words)));

        LowerThirdDesigner.AddLayout(clean, LowerThirdShape.Tall);
        Assert.Empty(Said(Plan(new(1920, 1080), new(1080, 1920))));
        Assert.Empty(Said(Plan(new ExportSize(1920, 1080))));
    }
}
