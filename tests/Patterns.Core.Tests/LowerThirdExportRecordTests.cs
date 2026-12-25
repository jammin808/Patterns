using System.Text;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// What a finished set says of itself: each person at each size by what their pictures were made of and by what is in the
/// files. The same export says the same, no name and no place is in it, and what cannot be told is left out and never guessed.
/// </summary>
public sealed class LowerThirdExportRecordTests : IDisposable
{
    private const string Canary = "Quillfeather";
    private static readonly ExportSize Wide = new(32, 18);
    private static readonly ExportSize Tall = new(18, 32);

    private readonly TempFolder _dir = TempRun.Folder("lt-export-record-");

    public void Dispose() => _dir.Dispose();

    private string Out => Path.Combine(_dir, "out");

    private string Set => Path.Combine(Out, "Clean");

    private string Marker => Path.Combine(Set, ExportMarker.Name);

    private static ExportProbes Probes(string maker = "a maker", bool faces = true) => new(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false))
    {
        Maker = maker,
        Faces = faces ? asked => new[] { ExportHash.Of(asked.Family) } : null,
    };

    private ExportPlan Plan(ExportProbes? probes = null, string? role = null)
    {
        var design = new LowerThirdDesign { Name = "Clean", InMs = 0, HoldMs = 60, OutMs = 0 };
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
        var plan = ExportPlan.Of(new ExportRequest
        {
            Design = design,
            Brand = new BrandKit(),
            People = Enumerable.Range(1, 2).Select(n => new LowerThirdEntry { Name = $"{Canary} {n}", Role = role ?? "Speaker" }).ToList(),
            Sizes = new[] { Wide, Tall },
            Folder = Out,
            Name = "Clean",
        }, probes ?? Probes());
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        return plan;
    }

    private static void Make(ExportPlan plan, bool sizesFirst = false, string run = "one")
    {
        var order = sizesFirst ? plan.Outputs.OrderBy(o => o.Size.ToString(), StringComparer.Ordinal).ToList() : plan.Outputs;
        var result = ExportFolder.Make(plan, (files, _) =>
        {
            foreach (var path in order.SelectMany(plan.PicturesOf)) files.Write(path, Encoding.UTF8.GetBytes($"{run} {path}"));
        });
        Assert.Equal(ExportOutcome.Done, result.Outcome);
    }

    [Fact]
    public void EveryOutputSaysWhatItWasMadeOfAndWhatIsInIt()
    {
        var plan = Plan();
        Assert.Equal(new[] { "p0001/32x18", "p0001/18x32", "p0002/32x18", "p0002/18x32" }, plan.Outputs.Select(o => o.Folder));
        Assert.All(plan.Outputs, o => Assert.True(ExportHash.Is(o.Fingerprint)));
        Assert.Equal(4, plan.Outputs.Select(o => o.Fingerprint).Distinct().Count());
        Make(plan);
        var record = ExportMarker.Record(Set);
        Assert.NotNull(record);
        Assert.Equal(plan.Outputs.Select(o => o.Folder), record.Outputs.Keys);
        using var hash = new ExportFilesHash();
        foreach (var output in plan.Outputs)
        {
            var made = record.Outputs[output.Folder];
            Assert.Equal((output.Fingerprint, output.Parts), (made.Fingerprint, made.Parts));
            Assert.Equal(plan.PicturesOf(output), made.Pictures.Select(p => p.Key));
            foreach (var path in plan.PicturesOf(output)) hash.Add(path, File.ReadAllBytes(ExportDisk.Below(Set, path)));
            Assert.Equal(hash.Taken(), made.Files);
        }
        hash.Add(ExportMarker.People, File.ReadAllBytes(Path.Combine(Set, ExportMarker.People)));
        Assert.Equal(hash.Taken(), record.Sheet);
        Assert.Equal(13, record.Files.Count);
    }

    /// <summary>Nothing in the marker says who, where or when: the same export on another day, in another folder and drawn in another order has the same one.</summary>
    [Fact]
    public void TheMarkerIsTheSameForTheSameExportAndNamesNobody()
    {
        Make(Plan());
        var first = File.ReadAllText(Marker);
        foreach (var secret in new[] { Canary, "Clean", _dir.ToString()!, Environment.MachineName, Environment.UserName, "Speaker", "a maker", "Inter" }.Where(s => s.Length > 3)) Assert.DoesNotContain(secret, first, StringComparison.OrdinalIgnoreCase);
        // each of them where no set is: over the first one nothing would be made again
        void Anew(ExportPlan plan, bool sizesFirst = false, string run = "one")
        {
            if (Directory.Exists(Set)) Directory.Delete(Set, recursive: true);
            Make(plan, sizesFirst, run);
        }
        Anew(Plan(), sizesFirst: true);
        Assert.Equal(first, File.ReadAllText(Marker));
        var elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.Move(Out, elsewhere);
        Make(Plan());
        Assert.Equal(first, File.ReadAllText(Marker));
        // the pictures are in it by what they are, and what somebody is called by nothing but a hash
        Anew(Plan(), run: "two");
        Assert.NotEqual(first, File.ReadAllText(Marker));
        Anew(Plan(role: "Chair"));
        Assert.NotEqual(first, File.ReadAllText(Marker));
    }

    /// <summary>A side that cannot tell its fonts, or does not say who it is, makes the set all the same, and the set says nothing of what it was made of.</summary>
    [Theory]
    [InlineData("a maker", false)]
    [InlineData("", true)]
    public void WhatCannotBeToldIsLeftOut(string maker, bool faces)
    {
        var plan = Plan(Probes(maker, faces));
        Assert.Equal(4, plan.Outputs.Count);
        Assert.All(plan.Outputs, o => Assert.Equal((null, ""), (o.Parts, o.Fingerprint)));
        Make(plan);
        var record = ExportMarker.Record(Set)!;
        Assert.Equal(4, record.Outputs.Count);
        Assert.All(record.Outputs.Values, o => Assert.Equal((null, "", true), (o.Parts, o.Fingerprint, ExportHash.Is(o.Files))));
    }

    /// <summary>A set made before a set said what it was made of is still ours, and is replaced; one of a later program is not.</summary>
    [Fact]
    public void ASetOfTheVersionBeforeIsOursAndOneOfALaterIsNot()
    {
        Make(Plan());
        var marker = JsonNode.Parse(File.ReadAllText(Marker))!.AsObject();
        Assert.Equal(2, (int)marker["version"]!);
        foreach (var later in new[] { "made", "outputs", "sheet" }) Assert.True(marker.Remove(later));
        marker["version"] = 1;
        File.WriteAllText(Marker, marker.ToJsonString());
        var record = ExportMarker.Record(Set)!;
        Assert.Equal((13, 0, ""), (record.Files.Count, record.Outputs.Count, record.Sheet));
        Assert.Null(ExportFolder.Against(Plan()));
        Make(Plan(), run: "two");
        Assert.Equal(4, ExportMarker.Record(Set)!.Outputs.Count);

        // the same words under the number this one writes are not a marker of ours, and nor is any under a later one
        foreach (var version in new[] { 0, 2, 3 })
        {
            marker["version"] = version;
            File.WriteAllText(Marker, marker.ToJsonString());
            Assert.Null(ExportMarker.Record(Set));
            Assert.Contains("is not one this Patterns wrote", ExportFolder.Against(Plan()), StringComparison.Ordinal);
        }
    }

    /// <summary>A marker somebody has been at says nothing: a hash that is no hash, one that does not follow from its parts, an output that is not listed or has no pictures.</summary>
    [Theory]
    [InlineData("outputs/p0001~32x18/files", "not a hash")]
    [InlineData("outputs/p0001~32x18/files", null)]
    [InlineData("outputs/p0001~32x18/fingerprint", "0")]
    [InlineData("outputs/p0001~32x18/fonts", "0")]
    [InlineData("outputs/p0001~32x18", null)]
    [InlineData("made/brand", "0")]
    [InlineData("made/designs/tall", null)]
    [InlineData("made/people/p0002/words", "0")]
    [InlineData("made", null)]
    [InlineData("sheet", null)]
    [InlineData("files/p0002~18x32~p0002_18x32_00000.png", null)]
    public void AMarkerThatDoesNotHangTogetherIsNotRead(string at, string? put)
    {
        Make(Plan());
        var marker = JsonNode.Parse(File.ReadAllText(Marker))!.AsObject();
        var owner = marker;
        var names = at.Split('/').Select(n => n.Replace('~', '/')).ToArray();
        foreach (var name in names[..^1]) owner = owner[name]!.AsObject();
        Assert.True(owner.ContainsKey(names[^1]), at);
        if (put is null) owner.Remove(names[^1]);
        else owner[names[^1]] = put == "0" ? new string('0', ExportHash.Length) : put;
        File.WriteAllText(Marker, marker.ToJsonString());
        // a picture that is not listed is the folder's to find: the outputs still say all they said
        if (names[0] == "files") Assert.Contains("is no part of the set", ExportFolder.Against(Plan()), StringComparison.Ordinal);
        else Assert.Null(ExportMarker.Record(Set));
    }
}
