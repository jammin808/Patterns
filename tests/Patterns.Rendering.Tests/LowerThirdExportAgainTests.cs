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
}
