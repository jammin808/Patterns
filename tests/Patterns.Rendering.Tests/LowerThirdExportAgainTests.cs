using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Rendering.LowerThirds;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Tests;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A set asked for again with the real drawing: only what changed is drawn, and what comes of it is, file for file, the set
/// drawn from nothing.
/// </summary>
[Collection("InputBus")]
public sealed class LowerThirdExportAgainTests : IDisposable
{
    private static readonly DateTime Long = new(2020, 2, 29, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _dir = TempRun.Folder("lt-export-again-");

    public void Dispose() => _dir.Dispose();

    private string Out => Path.Combine(_dir, "out");

    private string Set => Path.Combine(Out, "Clean");

    private static ExportRequest Ask(string folder, int people)
    {
        var design = LowerThirdPresets.Create("Clean");
        (design.InMs, design.HoldMs, design.OutMs, design.Timed) = (100, 80, 100, true);
        return new ExportRequest
        {
            Design = design,
            Brand = new BrandKit(),
            People = Enumerable.Range(1, people).Select(n => new LowerThirdEntry { Name = $"Alex Morgan {n}", Role = "Speaker" }).ToList(),
            Sizes = new[] { new ExportSize(320, 180), new ExportSize(180, 320) },
            Rate = new ExportRate(25, 1),
            Folder = folder,
        };
    }

    private static ExportPlan Planned(ExportRequest ask)
    {
        var plan = LowerThirdExport.Plan(ask);
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        Assert.All(plan.Outputs, o => Assert.NotEqual("", o.Fingerprint));
        return plan;
    }

    private static Dictionary<string, string> Files(string set)
        => Directory.GetFiles(set, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(set, f).Replace('\\', '/'), f => Convert.ToHexString(File.ReadAllBytes(f)), StringComparer.Ordinal);

    [Fact]
    public void EightPeopleAtTwoSizesAndOneRoleChangedDrawTwoFoldersOfSixteen()
    {
        var first = Planned(Ask(Out, 8));
        Assert.Equal(ExportOutcome.Done, LowerThirdExport.Run(first, null, null, CancellationToken.None).Outcome);
        var pictures = first.Outputs.SelectMany(first.PicturesOf).ToList();
        foreach (var path in pictures) File.SetLastWriteTimeUtc(ExportDisk.Below(Set, path), Long);

        var ask = Ask(Out, 8);
        ask.People[4].Role = "Head of Product";
        var plan = Planned(ask);
        var (frames, said) = (0, new List<ExportProgress>());
        var result = LowerThirdExport.Run(plan, new Told(said), _ => frames++, CancellationToken.None);
        Assert.Equal(ExportOutcome.Done, result.Outcome);
        Assert.Equal(new[] { "p0005/320x180", "p0005/180x320" }, result.Changes!.Make.Select(c => c.Output.Folder));
        Assert.Equal(14, result.Changes.Kept.Count);
        Assert.Equal(2 * plan.Frames, frames);
        Assert.Equal((2 * plan.Frames, 2 * plan.Frames), (said[^1].Done, said[^1].Files));
        foreach (var path in pictures) Assert.True(File.GetLastWriteTimeUtc(ExportDisk.Below(Set, path)) == Long != path.StartsWith("p0005/", StringComparison.Ordinal), path);

        var elsewhere = Path.Combine(_dir, "fresh");
        var fresh = Ask(elsewhere, 8);
        fresh.People[4].Role = "Head of Product";
        Assert.Equal(ExportOutcome.Done, LowerThirdExport.Run(Planned(fresh), null, null, CancellationToken.None).Outcome);
        Assert.Equal(Files(Path.Combine(elsewhere, "Clean")), Files(Set));

        // and asked for once more, by another plan of the same show, nothing is drawn
        Assert.Equal(ExportOutcome.Unchanged, LowerThirdExport.Run(Planned(ask), null, _ => frames = -1, CancellationToken.None).Outcome);
        Assert.Equal(2 * plan.Frames, frames);
    }

    private sealed class Told(List<ExportProgress> said) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => said.Add(value);
    }

    /// <summary>The plan says by which photograph the picture is another one: the drawing takes that one or none, and the set that was there stands.</summary>
    [Fact]
    public void APhotographChangedAfterThePlanStopsTheDrawing()
    {
        var photo = Path.Combine(_dir, "face.png");
        void Take(SKColor colour)
        {
            using var bitmap = new SKBitmap(40, 40);
            bitmap.Erase(colour);
            using var file = File.Create(photo);
            Assert.True(bitmap.Encode(file, SKEncodedImageFormat.Png, 100));
        }
        ExportRequest With()
        {
            var ask = Ask(Out, 2);
            ask.Design.Elements.Insert(0, new LowerThirdElement { Name = "Photo", Kind = LowerThirdElementKind.Image, X = 0, Y = 0, W = 60, H = 60 });
            ask.People[0].Photo = ask.People[1].Photo = photo;
            return ask;
        }
        Take(SKColors.Teal);
        Assert.Equal(ExportOutcome.Done, LowerThirdExport.Run(Planned(With()), null, null, CancellationToken.None).Outcome);
        var before = Files(Set);
        Take(SKColors.Coral);
        var plan = Planned(With());
        Take(SKColors.Black);
        File.SetLastWriteTimeUtc(photo, Long);
        var result = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        Assert.Equal(ExportOutcome.Failed, result.Outcome);
        Assert.All(result.Changes!.Make, c => Assert.Equal(new[] { ExportReason.Picture }, c.Why));
        Assert.Equal(before, Files(Set));
    }

    /// <summary>The time is that of what is drawn, and the room that of the whole set: what is kept takes what it takes.</summary>
    [Fact]
    public void WhatItNeedsIsWhatIsMadeAndWhatIsKeptTakesItsOwnRoom()
    {
        Assert.Equal(ExportOutcome.Done, LowerThirdExport.Run(Planned(Ask(Out, 8)), null, null, CancellationToken.None).Outcome);
        var same = Planned(Ask(Out, 8));
        var pictures = Directory.GetFiles(Set, "*.png", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        Assert.True(same.There!.Same);
        Assert.Equal(new ExportEstimate(pictures, 0, 0), same.Estimate!.Value);

        var ask = Ask(Out, 8);
        ask.People[7].Role = "Head of Product";
        var one = Planned(ask);
        Assert.Equal(2 * one.Frames, one.Estimate!.Value.Files);
        Assert.InRange(one.Estimate.Value.Bytes, pictures * 9 / 10, pictures * 11 / 10);
        Assert.True(one.Estimate.Value.Seconds > 0);
    }

    /// <summary>The first who is made is the one who is tried: whoever is kept is not drawn, not for the estimate either.</summary>
    [Fact]
    public void TheEstimateDrawsSomebodyWhoIsMade()
    {
        var ask = Ask(Out, 2) with { Sizes = new[] { new ExportSize(640, 360) } };
        (ask.People[0].Name, ask.People[0].Role) = ("Al", "");
        Assert.Equal(ExportOutcome.Done, LowerThirdExport.Run(Planned(ask), null, null, CancellationToken.None).Outcome);
        // a longer name makes larger files than the first's
        ask.People[1].Name = "Alexandra Montgomery-Fitzwilliam";
        ask.People[1].Company = "Consolidated Engineering";
        var plan = Planned(ask);
        var made = LowerThirdExport.Run(plan, null, null, CancellationToken.None);
        var real = Directory.GetFiles(Path.Combine(Set, "p0002"), "*.png", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        var first = Directory.GetFiles(Path.Combine(Set, "p0001"), "*.png", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        Assert.Equal(ExportOutcome.Done, made.Outcome);
        Assert.True(real > first * 4 / 3, $"{real} against {first}: the two must differ for this to tell");
        Assert.InRange(plan.Estimate!.Value.Bytes - first, real * 4 / 5, real * 6 / 5);
    }
}
