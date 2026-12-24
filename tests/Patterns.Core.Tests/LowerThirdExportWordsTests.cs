using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>What is kept of an export names no person and no path, however it ended; and a request that waits is the show as it was.</summary>
public class LowerThirdExportWordsTests
{
    private const string Canary = "Quillfeather";

    private static ExportRequest Ask(string? name = null, int people = 2) => new()
    {
        Design = Design(),
        Brand = new BrandKit { CompanyName = "Acme" },
        People = Enumerable.Range(1, people).Select(i => new LowerThirdEntry { Name = $"{Canary} {i}", Role = "Guest" }).ToList(),
        Sizes = new[] { new ExportSize(320, 180), new ExportSize(180, 180) },
        Folder = Path.Combine(Path.GetTempPath(), Canary),
        Name = name,
    };

    private static LowerThirdDesign Design()
    {
        var d = new LowerThirdDesign { Name = "Clean", InMs = 400, HoldMs = 1200, OutMs = 400 };
        d.Elements.Add(new LowerThirdElement { Name = "Name", Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Name });
        return d;
    }

    private static ExportPlan Plan(ExportRequest request)
        => ExportPlan.Of(request, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false)));

    private static ExportResult Ended(ExportOutcome outcome, string why = "") => new(outcome, $"/home/{Canary}/out", $"{Canary}'s set went to /home/{Canary}/out", Why: why);

    [Theory]
    [InlineData(ExportOutcome.Done, "", "2 people, 2 sizes, 400 files into 'Clean'")]
    [InlineData(ExportOutcome.Kept, "", "2 people, 2 sizes, 400 files into 'Clean': its place was taken, and the finished set is beside it under another name")]
    [InlineData(ExportOutcome.Cancelled, "", "2 people, 2 sizes, 400 files into 'Clean': stopped after 1 file")]
    [InlineData(ExportOutcome.Refused, "", "2 people, 2 sizes, 400 files into 'Clean': refused its place")]
    [InlineData(ExportOutcome.Failed, "the disk is full", "2 people, 2 sizes, 400 files into 'Clean': failed after 1 file: the disk is full")]
    public void ARowSaysHowItEndedAndTakesNothingFromTheWordsForTheHand(ExportOutcome outcome, string why, string row)
    {
        var plan = Plan(Ask());
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        Assert.Equal(row, ExportWords.Row(plan, Ended(outcome, why), 1));
        Assert.Equal("Clean", ExportWords.Target(plan));
    }

    [Fact]
    public void ASetNamedAfterAPersonIsNotNamedInARow()
    {
        var plan = Plan(Ask($"for {Canary} 2"));
        Assert.True(plan.NamesSomebody);
        Assert.Contains(Canary, plan.SetName, StringComparison.Ordinal);
        Assert.Equal("a set named after a person", ExportWords.Target(plan));
        Assert.Equal("2 people, 2 sizes, 400 files into a set named after a person", ExportWords.Row(plan, Ended(ExportOutcome.Done), 400));
        Assert.False(Plan(Ask("Gala")).NamesSomebody);
    }

    [Fact]
    public void ARowOfNoPlanOrOneWithThingsToMendSaysThatMuch()
    {
        Assert.Equal("", ExportWords.Target(null));
        Assert.Equal("stopped before a picture was drawn", ExportWords.Row(null, Ended(ExportOutcome.Cancelled), 0));
        Assert.Equal("ended before a picture was drawn: IOException", ExportWords.Row(null, Ended(ExportOutcome.Failed, "IOException"), 0));
        var refused = Plan(Ask() with { Sizes = new[] { new ExportSize(20_000, 20_000) }, Folder = "" });
        Assert.False(refused.Ready);
        var row = ExportWords.Row(refused, Ended(ExportOutcome.Refused), 0);
        Assert.StartsWith($"nothing is exported: {refused.Refusals.Count} things to mend: ", row, StringComparison.Ordinal);
        foreach (var r in refused.Refusals) Assert.Contains(r.Matter.ToString(), row, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.2, "about 1 s left")]
    [InlineData(61.2, "about 62 s left")]
    [InlineData(90, "about 2 min left")]
    [InlineData(601, "about 11 min left")]
    public void TheTimeLeftIsSecondsThenMinutes(double seconds, string words) => Assert.Equal(words, ExportWords.Left(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void ACopyIsOfTheShowAsItWas()
    {
        var people = new List<LowerThirdEntry> { new() { Name = "Alex Morgan" }, new() { Name = "Sam Patel" } };
        var library = new List<LowerThirdEntry> { new() { Name = "Kim Lee" } };
        var chosen = new List<int> { 1 };
        var sizes = new List<ExportSize> { new(320, 180) };
        var asked = Ask() with { People = people, Library = library, Chosen = chosen, Sizes = sizes };
        var copy = asked.Copy();
        Assert.Equal(asked.Design.Id, copy.Design.Id);
        asked.Design.Name = "Another";
        asked.Design.Elements.Clear();
        asked.Brand.CompanyName = "Another";
        people[0].Name = "Another";
        people.RemoveAt(1);
        library[0].Name = "Another";
        chosen.Add(2);
        sizes.Clear();
        Assert.Equal(("Clean", 1, "Acme"), (copy.Design.Name, copy.Design.Elements.Count, copy.Brand.CompanyName));
        Assert.Equal(new[] { "Alex Morgan", "Sam Patel" }, copy.People.Select(p => p.Name));
        Assert.Equal("Kim Lee", Assert.Single(copy.Library).Name);
        Assert.Equal(new[] { 1 }, copy.Chosen);
        Assert.Equal(new[] { new ExportSize(320, 180) }, copy.Sizes);
    }
}
