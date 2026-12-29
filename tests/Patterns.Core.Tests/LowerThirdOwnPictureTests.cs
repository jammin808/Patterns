using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>A person's photograph covers the picture a design has of its own and never replaces it: nobody is shown beside somebody else's face.</summary>
public class LowerThirdOwnPictureTests
{
    private static readonly LowerThirdEntry Jane = new() { Name = "Jane Doe", Role = "Chair", Company = "Acme", Photo = "/show/jane.jpg" };
    private static readonly LowerThirdEntry Kim = new() { Name = "Kim Lee", Photo = "/show/kim.png" };
    private static readonly LowerThirdEntry Sam = new() { Name = "Sam Patel" };

    private static LowerThirdElement Image(string name, string path) => new() { Name = name, Kind = LowerThirdElementKind.Image, Path = path };

    private static LowerThirdDesign Design(params LowerThirdElement[] elements)
    {
        var d = new LowerThirdDesign { Name = "Title" };
        foreach (var e in elements) d.Elements.Add(e);
        return d;
    }

    private static T Saved<T>(T whole) => JsonUtil.Deserialize<T>(JsonUtil.Serialize(whole))!;

    [Theory]
    [InlineData("/show/crest.png")]
    [InlineData("")]
    public void WhoeverHasNoPhotographIsShownWithTheDesignsOwnPicture(string own)
    {
        var design = Design(Image("Photo", own));
        LowerThirdsConfig.Fill(design, Sam);
        var untouched = JsonUtil.Serialize(design);
        Assert.DoesNotContain("Covered", untouched, StringComparison.Ordinal);           // a show without anybody's photograph keeps its bytes

        foreach (var people in new[] { new[] { Jane }, [Jane, Jane], [Jane, Kim] })
        {
            foreach (var person in people)
            {
                Assert.Same(design.Elements[0], LowerThirdsConfig.Fill(design, person));
                Assert.Equal(person.Photo, design.Elements[0].Path);
                design = Saved(design);
            }
            Assert.Null(LowerThirdsConfig.Fill(design, Sam));
            Assert.Equal(own, design.Elements[0].Path);
            Assert.Equal(untouched, JsonUtil.Serialize(design));
        }
    }

    /// <summary>A file that is chosen while somebody's photograph is there is the design's own from then on, be it that very photograph.</summary>
    [Fact]
    public void AFileThatIsChosenOverAPhotographIsTheDesignsOwn()
    {
        var typed = Design(Image("Photo", "/show/crest.png"));
        LowerThirdsConfig.Fill(typed, Jane);
        typed.Elements[0].Path = "/show/new-crest.png";
        LowerThirdsConfig.Fill(Saved(typed), Sam);
        Assert.Equal("/show/new-crest.png", typed.Elements[0].Path);
        LowerThirdsConfig.Fill(typed, Kim);
        LowerThirdsConfig.Fill(typed, Sam);
        Assert.Equal("/show/new-crest.png", typed.Elements[0].Path);

        foreach (var file in new[] { "/show/new-crest.png", Jane.Photo })
        {
            var placed = Design(Image("Photo", "/show/crest.png"));
            LowerThirdsConfig.Fill(placed, Jane);
            LowerThirdDesigner.PlaceFile(placed.Elements[0], file);
            LowerThirdsConfig.Fill(placed, Sam);
            Assert.Equal(file, placed.Elements[0].Path);
        }

        // an element that is called after its file is called after the next one, whoever is over it
        var crest = Design(Image("Image", ""));
        LowerThirdDesigner.PlaceFile(crest.Elements[0], "/show/crest.png");
        LowerThirdsConfig.Fill(crest, Jane);
        LowerThirdDesigner.PlaceFile(crest.Elements[0], "/show/new-crest.png");
        Assert.Equal(("new-crest", "/show/new-crest.png"), (crest.Elements[0].Name, crest.Elements[0].Path));
    }

    /// <summary>Where a photograph goes is told by the names of the elements, which can change while one is there.</summary>
    [Fact]
    public void APhotographLeavesTheElementItWasInWhenItsPlaceIsAnotherNow()
    {
        var design = Design(Image("Badge", "/show/badge.png"));
        LowerThirdsConfig.Fill(design, Jane);
        design.Elements.Add(Image("Portrait", ""));
        LowerThirdsConfig.Fill(design, Kim);
        Assert.Equal(new[] { "/show/badge.png", Kim.Photo }, design.Elements.Select(e => e.Path));
        LowerThirdsConfig.Fill(design, Sam);
        Assert.Equal(new[] { "/show/badge.png", "" }, design.Elements.Select(e => e.Path));
    }

    /// <summary>
    /// A release without a place for a picture has no photograph to hand over: the one that takes its place shows who was in it, with the
    /// photograph the library has of them or its own picture, and never whoever was tried in it; and once more puts it back.
    /// </summary>
    [Theory]
    [InlineData("Kim Lee", "/show/kim.png")]
    [InlineData("Sam Patel", "/show/crest.png")]
    [InlineData("Nobody Here", "/show/crest.png")]
    public void AReleaseThatTakesThePlaceOfOneWithoutAPictureShowsNobodyElse(string shown, string picture)
    {
        var state = new ShowState();
        var designer = new LowerThirdDesigner(state.LowerThirds);
        foreach (var person in new[] { Jane, Kim, Sam }) state.LowerThirds.Entries.Add(person.Clone());
        var bare = designer.Adopt(Design(), "Bare");
        var pictured = designer.Adopt(Design(Image("Photo", "/show/crest.png")), "Pictured");
        LowerThirdsConfig.Fill(bare, new LowerThirdEntry { Name = shown });
        LowerThirdsConfig.Fill(pictured, Jane);
        var before = JsonUtil.Serialize(state);

        designer.Exchange(bare, pictured, state.LowerThirds);
        Assert.Equal((shown, picture), (pictured.PersonName, pictured.Elements[0].Path));
        designer.Exchange(pictured, bare, state.LowerThirds);
        Assert.Equal(before, JsonUtil.Serialize(state));
    }

    /// <summary>The check before the show reads the picture this cue brings: its person's photograph, else the design's own, whoever is in the title now; a file that is not there draws a blank.</summary>
    [Theory]
    [InlineData("Jane Doe", "Jane Doe's photo 'jane.jpg' is missing; it draws a blank.")]
    [InlineData("Kim Lee", "")]
    [InlineData("Sam Patel", "'crest.png' on 'Photo' is missing; it draws a blank.")]
    [InlineData("", "'jane.jpg' on 'Photo' is missing; it draws a blank.")]
    public void TheCheckReadsThePictureTheCueBrings(string person, string trouble)
    {
        var state = new ShowState();
        foreach (var p in new[] { Jane, Kim, Sam }) state.LowerThirds.Entries.Add(p.Clone());
        var design = Design(Image("Photo", "/show/crest.png"));
        state.LowerThirds.Designs.Add(design);
        LowerThirdsConfig.Fill(design, Jane);
        var cue = new RunCueConfig { Number = "1", Name = "Title", Actions = { new CueActionConfig { Kind = ShowActionKind.LowerThirdShow, Target = design.Id, Value = person } } };
        CueStacks.Caller(state).Cues.Add(cue);
        var issues = CueValidator.Validate(state, CueStacks.Caller(state), new CueValidationContext { FileExists = f => f == Kim.Photo }).Issues.Where(i => i.Text.Contains("missing", StringComparison.Ordinal)).ToList();
        if (trouble.Length == 0) Assert.Empty(issues);
        else Assert.EndsWith(trouble, Assert.Single(issues).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A show from before the own picture was kept: a photograph of somebody in its list, where photographs go, is taken for a photograph, and what it covered is
    /// not known, so the next person without one has none. Any other file is the design's own. It is asked once: a photograph that is chosen for the design's own since stays that.
    /// </summary>
    [Fact]
    public void AShowFromBeforeKeepsThePictureItShowsAndLosesTheFaceWithTheNextPerson()
    {
        var state = new ShowState { SchemaVersion = 11 };
        state.LowerThirds.Entries.Add(Jane.Clone());
        foreach (var path in new[] { Jane.Photo, "/other/jane.jpg", "/show/crest.png", "" })
        {
            var d = Design(Image("Logo", Jane.Photo), Image("Photo", path));
            d.PersonName = Sam.Name;                                             // Jane's face beside Sam's name, as it was saved
            state.LowerThirds.Designs.Add(d);
        }
        var designs = state.LowerThirds.Designs;
        SettingsStore.Migrate(state);
        Assert.Equal(new[] { Jane.Photo, "/other/jane.jpg", "/show/crest.png", "" }, designs.Select(d => d.Elements[1].Path));

        state = Saved(state);
        SettingsStore.Migrate(state);
        foreach (var d in state.LowerThirds.Designs) LowerThirdsConfig.Fill(d, Sam);
        Assert.Equal(new[] { "", "", "/show/crest.png", "" }, state.LowerThirds.Designs.Select(d => d.Elements[1].Path));
        Assert.All(state.LowerThirds.Designs, d => Assert.Equal(Jane.Photo, d.Elements[0].Path));

        // an upgrade that broke off leaves its number, and is asked again: what is known by then stays
        LowerThirdsConfig.Fill(state.LowerThirds.Designs[2], Jane);
        state.SchemaVersion = 11;
        SettingsStore.Migrate(state);
        Assert.Equal("/show/crest.png", state.LowerThirds.Designs[2].Elements[1].OwnPicture());

        LowerThirdDesigner.PlaceFile(state.LowerThirds.Designs[0].Elements[1], Jane.Photo);
        state = Saved(state);
        SettingsStore.Migrate(state);
        LowerThirdsConfig.Fill(state.LowerThirds.Designs[0], Sam);
        Assert.Equal(Jane.Photo, state.LowerThirds.Designs[0].Elements[1].Path);
    }
}
