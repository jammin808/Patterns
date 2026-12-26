using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>What a contact sheet and a read-me say, and who is on the one and in neither.</summary>
public sealed class PackageSheetsTests
{
    private const string Canary = "Quillfeather";

    [Fact]
    public void APageSaysHowManyAreNotOnItAndNeverWho()
    {
        Assert.Equal("clean, release 3.", PackageSheets.Foot("clean", 3, 0));
        Assert.Equal("clean, release 3. 1 person is held back and not shown here.", PackageSheets.Foot("clean", 3, 1));
        Assert.Equal("clean, release 1000. 12 people are held back and not shown here.", PackageSheets.Foot("clean", 1000, 12));
        Assert.Equal(["sheet/sheet-001.png", "sheet/sheet-1000.png"], new[] { 1, 1000 }.Select(PackageSheets.PageOf));
    }

    /// <summary>A set of some people of a list: who is held back is held by who they are, not by how many come before them in the set.</summary>
    [Fact]
    public void WhoIsHeldBackIsThePersonAndNotTheirPlaceInTheSet()
    {
        var design = new LowerThirdDesign { Name = "Clean" };
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
        var asked = new ExportRequest
        {
            Design = design,
            Brand = new BrandKit(),
            People = [new LowerThirdEntry { Name = "Alex Morgan", HoldBack = true }, new LowerThirdEntry { Name = "Kim Lee" }, new LowerThirdEntry { Name = "Sam Patel", SheetId = "42", HoldBack = true }, new LowerThirdEntry { Name = "Ivy Lee" }],
            Chosen = [2, 3, 4],
            Folder = Path.GetTempPath(),
        };
        var plan = ExportPlan.Of(asked, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready);
        Assert.Equal(["id-42"], PackageSheets.HeldBack(plan, asked));
        var media = new PackageMedia(Still: true, null, 1, null, plan.Outputs.Select(o => new PackageOutput(o.Person.Folder, o.Size)).ToList());
        Assert.Equal(["p0002", "p0004"], Assert.Single(PackageSheets.Pages(media, PackageSheets.HeldBack(plan, asked))).Select(o => o.Person));
    }

    [Fact]
    public void TheReadMeSaysWhatIsHereInPlainWords()
    {
        var plays = new PackageMedia(Still: false, new ExportRate(30000, 1001), 200, new PackageHold(20, 180), [new PackageOutput("id-" + Canary, new ExportSize(1920, 1080))]);
        var words = Encoding.UTF8.GetString(PackageReadMe.Of(plays, "clean", 3));
        Assert.EndsWith(".\n", words, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', words);
        Assert.InRange(words.Split('\n').Length, 12, 22);
        Assert.All(words.Split('\n'), line => Assert.InRange(line.Length, 0, 100));
        Assert.All(words, c => Assert.True(c == '\n' || char.IsBetween(c, ' ', '~')));
        foreach (var said in new[] { "clean, release 3", "CONFIDENTIAL", "real people", "Only the folder 'sheet'", "30000/1001 frames a second", "200 frames", "straight alpha", "not included", "breaks the approval", "\nmedia ", "\nsheet ", "\ndesk " }) Assert.Contains(said, words, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, words, StringComparison.OrdinalIgnoreCase);
        Assert.False(PackageTexts.HoldsAPath(words));

        var still = Encoding.UTF8.GetString(PackageReadMe.Of(new PackageMedia(Still: true, null, 1, null, plays.Outputs), "clean", 3));
        Assert.Contains("one still picture", still, StringComparison.Ordinal);
        Assert.DoesNotContain("a second", still, StringComparison.Ordinal);
    }
}
