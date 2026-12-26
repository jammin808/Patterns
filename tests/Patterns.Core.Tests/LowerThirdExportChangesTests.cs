using System.Text;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A set asked for again is made of what is still the same, copied to the byte with its times, and of what is not, drawn: and
/// is then the set that would have been made from nothing. Whatever stops it, the set that was there is whole.
/// </summary>
public sealed class LowerThirdExportChangesTests : IDisposable
{
    private static readonly ExportSize Wide = new(32, 18);
    private static readonly ExportSize Tall = new(18, 32);
    private static readonly DateTime Long = new(2020, 2, 29, 12, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _dir = TempRun.Folder("lt-export-changes-");

    public void Dispose() => _dir.Dispose();

    private string Out => Path.Combine(_dir, "out");

    private string Set => Path.Combine(Out, "Clean");

    /// <summary>What is asked for: the parts a test changes, and the plan of them.</summary>
    private sealed class Asked
    {
        public LowerThirdDesign Design { get; } = new() { Name = "Clean", InMs = 0, HoldMs = 60, OutMs = 0 };
        public BrandKit Brand { get; } = new();
        public List<LowerThirdEntry> People { get; } = new();
        public List<ExportSize> Sizes { get; } = new() { Wide, Tall };
        public int? HoldMs { get; set; }
        public string Maker { get; set; } = "a maker";
        public string Font { get; set; } = "a font";
        public bool Faces { get; set; } = true;

        public Asked(int people, bool ids = false)
        {
            Design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
            // somebody with no photograph has the design's picture: any file that is there will do
            Design.Elements.Add(new LowerThirdElement { Name = "Photo", Kind = LowerThirdElementKind.Image, Path = Path.Combine(AppContext.BaseDirectory, "Patterns.Core.Tests.runtimeconfig.json") });
            for (var n = 1; n <= people; n++) People.Add(new LowerThirdEntry { Name = $"Quillfeather {n}", Role = "Speaker", SheetId = ids ? $"{40 + n}" : null });
        }

        public ExportPlan Plan(string folder)
        {
            var plan = ExportPlan.Of(new ExportRequest { Design = Design, Brand = Brand, People = People, Sizes = Sizes, HoldMs = HoldMs, Folder = folder, Name = "Clean" },
                new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => new ExportSize(4, 4), (_, _, _, _) => new EdgeVerdict("", false)) { Maker = Maker, Faces = Faces ? _ => new[] { Font } : null });
            Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
            return plan;
        }
    }

    private Asked Three => new(3);

    /// <summary>The machine's disk with room on it, that keeps what it was asked and may refuse one thing, or everything from there on.</summary>
    private sealed class Disk : ExportDisk
    {
        public List<string> Asked { get; } = new();
        public int RefuseAt { get; init; } = -1;
        public bool Dies { get; init; }
        public Func<string, bool>? Refuses { get; init; }
        public int Reason { get; init; } = unchecked((int)0x80131620);
        public Action? Locked { get; init; }
        private bool _dead;

        private void Ask(string what)
        {
            Asked.Add(what);
            if (!_dead && Asked.Count - 1 != RefuseAt && Refuses?.Invoke(what) != true) return;
            _dead |= Dies;
            throw new IOException("the disk said no", Reason);
        }

        public override IDisposable? Lock(string path)
        {
            var held = base.Lock(path);
            Locked?.Invoke();
            return held;
        }

        public override void MakeFolder(string path)
        {
            Ask("make " + path);
            base.MakeFolder(path);
        }

        protected override void Fill(FileStream file, ReadOnlySpan<byte> bytes)
        {
            base.Fill(file, bytes[..(bytes.Length / 2)]);
            Ask("write " + file.Name);
            base.Fill(file, bytes[(bytes.Length / 2)..]);
        }

        protected override void Flush(FileStream file)
        {
            Ask("flush " + file.Name);
            base.Flush(file);
        }

        public override ReadOnlySpan<byte> Read(string path, ref byte[] buffer, out DateTime written)
        {
            Ask("read " + path);
            return base.Read(path, ref buffer, out written);
        }

        public override void Rename(string from, string to)
        {
            Ask($"rename {from} > {to}");
            base.Rename(from, to);
        }

        public override void RemoveFile(string path)
        {
            Ask("remove " + path);
            base.RemoveFile(path);
        }

        public override void RemoveEmptyFolder(string path)
        {
            Ask("remove " + path);
            base.RemoveEmptyFolder(path);
        }

        public long? Free { get; init; }

        public override long? FreeBytes(string path) => Free;
    }

    /// <summary>What each picture would be if all it is made of were in it, so an output that is kept and should not have been is not the fresh one.</summary>
    private static ExportResult Run(ExportPlan plan, Disk? disk = null, List<string>? drawn = null, Action? beforeFile = null, Action<ExportChanges>? found = null)
        => ExportFolder.Make(plan, (files, outputs) =>
        {
            foreach (var output in outputs)
            {
                drawn?.Add(output.Folder);
                foreach (var path in plan.PicturesOf(output)) files.Write(path, Encoding.UTF8.GetBytes($"{output.Fingerprint} {path}"));
            }
        }, disk ?? new Disk(), beforeFile, found);

    /// <summary>The first set, written long ago.</summary>
    private void First(Asked asked)
    {
        Assert.Equal(ExportOutcome.Done, Run(asked.Plan(Out)).Outcome);
        foreach (var file in Directory.GetFiles(Set, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, Long);
    }

    private static SortedDictionary<string, string> Seen(string folder)
    {
        var seen = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return seen;
        foreach (var e in ExportDisk.Walk(folder)) seen[e.Path] = e.IsFolder ? "" : Convert.ToHexString(File.ReadAllBytes(ExportDisk.Below(folder, e.Path)));
        return seen;
    }

    /// <summary>The set this plan is made into where nothing was.</summary>
    private SortedDictionary<string, string> Fresh(Asked asked)
    {
        var elsewhere = Path.Combine(_dir, "fresh");
        if (Directory.Exists(elsewhere)) Directory.Delete(elsewhere, recursive: true);
        Assert.Equal(ExportOutcome.Done, Run(asked.Plan(elsewhere)).Outcome);
        return Seen(Path.Combine(elsewhere, "Clean"));
    }

    private bool IsOld(string path) => File.GetLastWriteTimeUtc(ExportDisk.Below(Set, path)) == Long;

    [Fact]
    public void OneRoleOfEightIsTwoFoldersOfSixteenAndTheSetIsTheOneMadeFromNothing()
    {
        var asked = new Asked(8);
        First(asked);
        asked.People[4].Role = "Chair";
        var plan = asked.Plan(Out);
        var (drawn, found) = (new List<string>(), new List<ExportChanges>());
        var result = Run(plan, drawn: drawn, found: found.Add);
        Assert.Equal((ExportOutcome.Done, 48L), (result.Outcome, result.Files));
        Assert.Equal(new[] { "p0005/32x18", "p0005/18x32" }, drawn);
        Assert.Same(Assert.Single(found), result.Changes);
        Assert.False(result.Changes!.IsNew);
        Assert.All(result.Changes.Make, c => Assert.Equal(new[] { ExportReason.Words }, c.Why));
        Assert.Equal(14, result.Changes.Kept.Count);
        foreach (var output in plan.Outputs) Assert.All(plan.PicturesOf(output), path => Assert.Equal(output.Person.Number != 5, IsOld(path)));
        Assert.Equal(Fresh(asked), Seen(Set));
        Assert.Equal(new[] { "Clean" }, Directory.GetFileSystemEntries(Out).Select(Path.GetFileName));
    }

    // ---- why ------------------------------------------------------------------------------------------------

    public static TheoryData<string, string> Changed => new()
    {
        { "nothing", "" },
        { "a colour", "all Design" },
        { "the tall layout", "p0001/18x32 Design, p0002/18x32 Design, p0003/18x32 Design" },
        { "a role", "p0002/32x18 Words, p0002/18x32 Words" },
        { "a photograph", "p0003/32x18 Picture, p0003/18x32 Picture" },
        { "the brand", "all Brand" },
        { "a font", "all Font" },
        { "the hold", "all Frames" },
        { "the build", "all Maker" },
        { "a font and a role", "p0001/32x18 Font, p0001/18x32 Font, p0002/32x18 Words+Font, p0002/18x32 Words+Font, p0003/32x18 Font, p0003/18x32 Font" },
        { "a size more", "p0001/40x40 Size, p0002/40x40 Size, p0003/40x40 Size" },
        { "a size less", "- p0001/18x32, p0002/18x32, p0003/18x32" },
        { "somebody more", "p0004/32x18 Person, p0004/18x32 Person" },
        { "somebody less", "- p0003/32x18, p0003/18x32" },
        { "ids", "id-7/32x18 Id, id-7/18x32 Id, id-8/32x18 Person, id-8/18x32 Person - p0001/32x18, p0001/18x32, p0002/32x18, p0002/18x32" },
        { "no fonts told", "all Untold" },
        { "a set that says nothing", "all Untold" },
    };

    [Theory]
    [MemberData(nameof(Changed))]
    public void EveryChangeIsFoundAndSaysWhy(string what, string expected)
    {
        var asked = Three;
        asked.Design.Layouts = new ShowCollection<LowerThirdLayout> { new() { Shape = LowerThirdShape.Tall } };
        var photo = Path.Combine(_dir, "three.png");
        File.WriteAllText(photo, "a face");
        asked.People[2].Photo = photo;
        First(asked);
        switch (what)
        {
            case "a colour": asked.Design.Elements[0].FillColor = "#FF123456"; break;
            case "the tall layout": asked.Design.Layouts![0].MarginY = 31; break;
            case "a role": asked.People[1].Role = "Chair"; break;
            case "a photograph":
                var time = File.GetLastWriteTimeUtc(photo);
                File.WriteAllText(photo, "a mask");
                File.SetLastWriteTimeUtc(photo, time);
                break;
            case "the brand": asked.Brand.CompanyName = "Another"; break;
            case "a font": asked.Font = "another font"; break;
            case "the hold": asked.HoldMs = 100; break;
            case "the build": asked.Maker = "another maker"; break;
            case "a font and a role":
                asked.Font = "another font";
                asked.People[1].Role = "Chair";
                break;
            case "a size more": asked.Sizes.Add(new ExportSize(40, 40)); break;
            case "a size less": asked.Sizes.RemoveAt(1); break;
            case "somebody more": asked.People.Add(new LowerThirdEntry { Name = "Pebblewick", Role = "Guest" }); break;
            case "somebody less": asked.People.RemoveAt(2); break;
            case "ids":
                asked.People[0].SheetId = "7";
                asked.People[1].SheetId = "8";
                asked.People[1].Role = "Chair";
                break;
            case "no fonts told": asked.Faces = false; break;
            case "a set that says nothing":
                var marker = JsonNode.Parse(File.ReadAllText(Path.Combine(Set, ExportMarker.Name)))!.AsObject();
                foreach (var later in new[] { "made", "outputs", "sheet" }) marker.Remove(later);
                marker["version"] = 1;
                File.WriteAllText(Path.Combine(Set, ExportMarker.Name), marker.ToJsonString());
                break;
        }
        var plan = asked.Plan(Out);
        if (expected.StartsWith("all ", StringComparison.Ordinal)) expected = string.Join(", ", plan.Outputs.Select(o => $"{o.Folder} {expected[4..]}"));
        var drawn = new List<string>();
        var result = Run(plan, drawn: drawn);
        Assert.Equal(what == "nothing" ? ExportOutcome.Unchanged : ExportOutcome.Done, result.Outcome);
        var changes = result.Changes!;
        var said = string.Join(", ", changes.Make.Select(c => $"{c.Output.Folder} {string.Join('+', c.Why)}")) + (changes.Gone.Count > 0 ? " - " + string.Join(", ", changes.Gone) : "");
        Assert.Equal(expected, said.Trim());
        Assert.Equal(changes.Make.Select(c => c.Output.Folder), drawn);
        Assert.Equal(plan.Outputs.Count, changes.Make.Count + changes.Kept.Count);
        foreach (var kept in changes.Kept) Assert.All(plan.PicturesOf(kept), path => Assert.True(IsOld(path), path));
        Assert.Equal(Fresh(asked), Seen(Set));
    }

    // ---- nothing, and next to nothing ---------------------------------------------------------------------------

    [Fact]
    public void NothingChangedIsReadAndNothingIsWritten()
    {
        First(Three);
        var (before, disk, drawn) = (Seen(Out), new Disk(), new List<string>());
        var folder = Directory.GetLastWriteTimeUtc(Set);
        var plan = Three.Plan(Out);
        var result = Run(plan, disk, drawn);
        Assert.Equal((ExportOutcome.Unchanged, Set, "nothing changed: 'Clean' is as it was", 18L), (result.Outcome, result.Folder, result.Words, result.Files));
        Assert.Empty(drawn);
        Assert.Equal(before, Seen(Out));
        Assert.All(before.Keys.Where(k => k.EndsWith(".png", StringComparison.Ordinal)), k => Assert.True(IsOld(k["Clean/".Length..]), k));
        Assert.Equal(folder, Directory.GetLastWriteTimeUtc(Set));
        // every file was read, and the disk was asked for nothing else but the place
        Assert.Equal(new[] { "make " + Out }, disk.Asked.Where(a => !a.StartsWith("read ", StringComparison.Ordinal)));
        Assert.Equal(19, disk.Asked.Where(a => a.StartsWith("read ", StringComparison.Ordinal) && !a.EndsWith(ExportMarker.Name, StringComparison.Ordinal)).Distinct().Count());
    }

    /// <summary>A set that is as it would be made needs no room, and one that is not is asked for it, by the plan and by the run.</summary>
    [Fact]
    public void WhereNothingChangedNoRoomIsAskedFor()
    {
        First(Three);
        var before = Seen(Out);
        var asked = Three;
        foreach (var same in new[] { true, false })
        {
            if (!same) asked.People[1].Role = "Chair";
            var estimate = new ExportEstimate(1_000_000, 1);
            var plan = asked.Plan(Out);
            Assert.Equal(same, (plan with { There = ExportFolder.Looked(plan) }).With(estimate, 1_000).Ready);
            var drawn = new List<string>();
            var result = Run(plan.With(estimate, null), new Disk { Free = 1_000 }, drawn);
            Assert.Equal(same ? ExportOutcome.Unchanged : ExportOutcome.Refused, result.Outcome);
            if (!same) Assert.Contains("MB of files do not fit", result.Words, StringComparison.Ordinal);
            Assert.Empty(drawn);
            Assert.Equal(before, Seen(Out));
        }
    }

    /// <summary>With ids the folders stay when the list is sorted, so no picture is drawn, and the list of the people is written anew.</summary>
    [Fact]
    public void ASheetInAnotherOrderDrawsNothingAndIsANewList()
    {
        var asked = new Asked(3, ids: true);
        First(asked);
        asked.People.Reverse();
        var (plan, drawn) = (asked.Plan(Out), new List<string>());
        var result = Run(plan, drawn: drawn);
        Assert.Equal(ExportOutcome.Done, result.Outcome);
        Assert.Empty(drawn);
        Assert.Equal(6, result.Changes!.Kept.Count);
        Assert.StartsWith("id-43,", File.ReadAllLines(Path.Combine(Set, ExportMarker.People))[1], StringComparison.Ordinal);
        Assert.All(plan.Outputs.SelectMany(plan.PicturesOf), path => Assert.True(IsOld(path), path));
        Assert.Equal(Fresh(asked), Seen(Set));
    }

    // ---- a set somebody has been at -------------------------------------------------------------------------------

    /// <summary>A picture somebody retouched is found by what is in it when its size does not tell, whether it would have been kept, drawn again or left out, before anything is drawn.</summary>
    [Theory]
    [InlineData("p0001/32x18/p0001_32x18_00001.png", "a picture in 'p0001/32x18' is not as it was written")]
    [InlineData("p0002/18x32/p0002_18x32_00002.png", "a picture in 'p0002/18x32' is not as it was written")]
    [InlineData("p0003/32x18/p0003_32x18_00000.png", "a picture in 'p0003/32x18' is not as it was written")]
    [InlineData(ExportMarker.People, "'people.csv' is not as it was written")]
    public void AFileChangedByHandIsFoundThoughItsSizeIsTheSame(string path, string said)
    {
        First(Three);
        var at = ExportDisk.Below(Set, path);
        var bytes = File.ReadAllBytes(at);
        bytes[^1] ^= 1;
        File.WriteAllBytes(at, bytes);
        var before = Seen(Out);
        var asked = Three;
        asked.People[1].Role = "Chair";
        asked.People.RemoveAt(2);
        foreach (var plan in new[] { asked.Plan(Out), Three.Plan(Out) })
        {
            var drawn = new List<string>();
            var result = Run(plan, drawn: drawn);
            Assert.Equal((ExportOutcome.Refused, ""), (result.Outcome, result.Folder));
            Assert.Equal($"the folder 'Clean' is not only an export's own: {said}. Nothing in it is touched: give the set another name, or move that folder", result.Words);
            Assert.Empty(drawn);
            Assert.Equal(before, Seen(Out));
        }
    }

    /// <summary>
    /// A picture retouched while the new set is drawn is found by the time it was written, its size being the same: it stays,
    /// and the new set is put beside it. Whose times alone moved is read again and is as it was.
    /// </summary>
    [Theory]
    [InlineData("p0001/32x18/p0001_32x18_00001.png")]
    [InlineData("p0002/18x32/p0002_18x32_00002.png")]
    [InlineData("p0003/32x18/p0003_32x18_00000.png")]
    [InlineData(ExportMarker.People)]
    public void AFileChangedByHandWhileTheNewSetIsDrawnIsKept(string path)
    {
        foreach (var touched in new[] { false, true })
        {
            if (Directory.Exists(Out)) Directory.Delete(Out, recursive: true);
            First(Three);
            var asked = Three;
            asked.People[1].Role = "Chair";
            asked.People.RemoveAt(2);
            var (plan, at) = (asked.Plan(Out), ExportDisk.Below(Set, path));
            var old = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var result = ExportFolder.Make(plan, (files, outputs) =>
            {
                foreach (var output in outputs)
                {
                    foreach (var picture in plan.PicturesOf(output)) files.Write(picture, Encoding.UTF8.GetBytes($"{output.Fingerprint} {picture}"));
                }
                var bytes = File.ReadAllBytes(at);
                if (!touched) bytes[^1] ^= 1;
                File.WriteAllBytes(at, bytes);
                old = Seen(Set);
            }, new Disk());
            if (touched)
            {
                Assert.Equal((ExportOutcome.Done, Set), (result.Outcome, result.Folder));
                Assert.Equal(Fresh(asked), Seen(Set));
                continue;
            }
            Assert.Equal((ExportOutcome.Kept, Set + " (new)"), (result.Outcome, result.Folder));
            Assert.Contains("is not as it was written. Nothing in it is touched", result.Words, StringComparison.Ordinal);
            Assert.Equal(old, Seen(Set));
            Assert.Equal(Fresh(asked), Seen(Set + " (new)"));
        }
    }

    /// <summary>What was looked at is not what is there: the set is compared again once nobody else can write it.</summary>
    [Fact]
    public void TheSetIsComparedWithItsPlaceLocked()
    {
        First(Three);
        var (chair, both) = (Three, Three);
        chair.People[0].Role = "Chair";
        both.People[0].Role = "Chair";
        both.People[2].Role = "Guest";
        Assert.Null(ExportFolder.Against(both.Plan(Out)));
        // another export of this name ends as this one waits for its lock
        var other = Path.Combine(_dir, "other");
        Assert.Equal(ExportOutcome.Done, Run(chair.Plan(other)).Outcome);
        var disk = new Disk
        {
            Locked = () =>
            {
                Directory.Delete(Set, recursive: true);
                Directory.Move(Path.Combine(other, "Clean"), Set);
            },
        };
        var drawn = new List<string>();
        Assert.Equal(ExportOutcome.Done, Run(both.Plan(Out), disk, drawn).Outcome);
        Assert.Equal(new[] { "p0003/32x18", "p0003/18x32" }, drawn);
        Assert.Equal(Fresh(both), Seen(Set));
    }

    // ---- when it is stopped, held or refused ------------------------------------------------------------------------

    /// <summary>
    /// Each thing the disk is asked for is refused once, and once as the last thing the program did, over a set of which most is
    /// kept: what stands under the name is the old set whole or the new one whole, and the next export ends with the new one.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhateverIsRefusedTheOldSetOrTheNewOneIsWhole(bool dies)
    {
        var (first, then) = (new Asked(2, ids: true), new Asked(2, ids: true));
        first.People.Add(new LowerThirdEntry { Name = "Pebblewick" });
        then.People[1].Role = "Chair";
        First(first);
        var (old, now, steps) = (Seen(Set), Fresh(then), new HashSet<string>());
        Directory.Delete(Out, recursive: true);
        for (var at = 0; ; at++)
        {
            First(first);
            var disk = new Disk { RefuseAt = at, Dies = dies };
            var result = Run(then.Plan(Out), disk);
            if (disk.Asked.Count <= at) break;
            var what = $"{(dies ? "died" : "refused")} at {at}: {disk.Asked[at].Replace(Out, "", StringComparison.Ordinal)}";
            steps.Add(disk.Asked[at].Split(' ')[0]);
            var there = Seen(Set);
            if (result.Outcome == ExportOutcome.Done) Assert.True(there.SequenceEqual(now), what);
            else if (there.Count > 0) Assert.True(there.SequenceEqual(old) || there.SequenceEqual(now), $"{what}: a mix");
            else Assert.True(dies && Directory.GetDirectories(Out, ".Clean.old-*").Any(o => Seen(o).SequenceEqual(old)), $"{what}: the set before is gone");
            if (result.Outcome == ExportOutcome.Kept) Assert.True(Seen(result.Folder).SequenceEqual(now), what);
            Assert.True(result.Outcome != ExportOutcome.Unchanged, what);

            var again = Run(then.Plan(Out));
            Assert.True(again.Outcome is ExportOutcome.Done or ExportOutcome.Unchanged, $"{what}: {again.Words}");
            Assert.True(Seen(Set).SequenceEqual(now), $"{what}: the next one is not whole");
            Assert.All(Directory.GetFileSystemEntries(Out).Select(Path.GetFileName), n => Assert.True(n is "Clean" or "Clean (new)", $"{what}: {n}"));
            Directory.Delete(Out, recursive: true);
        }
        Assert.Equal(new[] { "flush", "make", "read", "remove", "rename", "write" }, steps.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AFullDiskWhileItCopiesKeepsTheSetThatWasThere()
    {
        First(Three);
        var before = Seen(Out);
        var asked = Three;
        asked.People[2].Role = "Chair";
        var (full, drawn) = (new Disk { Refuses = a => a.StartsWith("write ", StringComparison.Ordinal) && a.EndsWith("p0002_32x18_00001.png", StringComparison.Ordinal), Reason = OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28 }, new List<string>());
        var result = Run(asked.Plan(Out), full, drawn);
        Assert.Equal((ExportOutcome.Failed, "the disk is full: no file of this export is kept; the set 'Clean' that was there is as it was"), (result.Outcome, result.Words));
        Assert.Empty(drawn);
        Assert.Equal(before, Seen(Out));
    }

    /// <summary>Whoever holds the disk back for a running show is asked before each file that is read or copied, and a stop is taken there: no file is touched past it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryFileWaitsForTheShowAndAStopIsTakenThere(bool changed)
    {
        First(Three);
        var before = Seen(Out);
        var asked = Three;
        if (changed) asked.People[2].Role = "Chair";
        var disk = new Disk();
        var asks = new List<int>();
        Assert.Equal(changed ? ExportOutcome.Done : ExportOutcome.Unchanged, Run(asked.Plan(Out), disk, beforeFile: () => asks.Add(FilesTouched(disk))).Outcome);
        // 18 pictures and the list are read, each after it was asked, and a copy is part of its read
        Assert.Equal(Enumerable.Range(0, 19), asks);

        Directory.Delete(Out, recursive: true);
        First(Three);
        var (stopped, n, drawn) = (new Disk(), 0, new List<string>());
        var result = Run(asked.Plan(Out), stopped, drawn, () =>
        {
            if (++n == 8) throw new OperationCanceledException();
        });
        Assert.Equal(ExportOutcome.Cancelled, result.Outcome);
        Assert.Equal(7, FilesTouched(stopped));
        Assert.Empty(drawn);
        Assert.Equal(before, Seen(Out));
    }

    private static int FilesTouched(Disk disk) => disk.Asked.Count(a => a.StartsWith("read ", StringComparison.Ordinal) && !a.EndsWith(ExportMarker.Name, StringComparison.Ordinal));

    // ---- the list, before the work --------------------------------------------------------------------------------

    private static ExportChanges Against(ExportPlan plan) => ExportFolder.Looked(plan).Changes!;

    [Fact]
    public void WhatIsTrueOfEverybodyIsSaidOnceAndFirst()
    {
        var asked = new Asked(4);
        First(asked);
        var plan = asked.Plan(Out);
        Assert.Empty(ExportList.Why(plan, Against(plan), names: true));
        Assert.Equal("nothing changed: 8 outputs kept", ExportList.Counts(plan, Against(plan), ExportFolder.Looked(plan).Same));

        asked.HoldMs = 80;
        asked.People[1].Role = "Chair";
        asked.People.Add(new LowerThirdEntry { Name = "Quillfeather 5", Role = "Speaker" });
        plan = asked.Plan(Out);
        Assert.Equal(new[] { "everybody: the rate or the hold changed", "p0002 (Quillfeather 2): their words changed", "p0005 (Quillfeather 5): new to the set" }, ExportList.Why(plan, Against(plan), names: true));
        Assert.Equal("10 outputs to make (40 files), 0 kept", ExportList.Counts(plan, Against(plan), same: false));

        // by folder where the words are kept
        Assert.DoesNotContain("Quillfeather", string.Join('\n', ExportList.Why(plan, Against(plan), names: false)), StringComparison.Ordinal);
    }

    [Fact]
    public void AReasonOfOneSizeSaysWhich()
    {
        var asked = new Asked(3);
        First(asked);
        asked.Sizes.Remove(Tall);
        asked.Sizes.Add(new ExportSize(20, 20));
        asked.People[2].Role = "Chair";
        var plan = asked.Plan(Out);
        Assert.Equal(new[] { "everybody: 20x20 is new to them", "p0003: their words changed at 32x18", "18x32: taken out" }, ExportList.Why(plan, Against(plan), names: false));
        Assert.Equal("4 outputs to make (12 files), 2 kept, 3 taken out", ExportList.Counts(plan, Against(plan), same: false));

        asked.People.RemoveAt(2);
        plan = asked.Plan(Out);
        Assert.Equal(new[] { "everybody: 20x20 is new to them", "p0003: taken out", "18x32: taken out" }, ExportList.Why(plan, Against(plan), names: false));
    }

    /// <summary>One person is not everybody: what changed is theirs.</summary>
    [Fact]
    public void OfOnePersonNothingIsEverybodys()
    {
        var asked = new Asked(1);
        First(asked);
        asked.Brand.AccentColor = "#FF102030";
        var plan = asked.Plan(Out);
        Assert.StartsWith("p0001: ", Assert.Single(ExportList.Why(plan, Against(plan), names: false)), StringComparison.Ordinal);
    }

    /// <summary>What is found before the work is what the work goes by, and it stands before the first picture and the first copy are asked for.</summary>
    [Fact]
    public void TheListIsToldBeforeAnythingIsReadOrDrawnAndIsTheLooksOwn()
    {
        var asked = new Asked(3);
        First(asked);
        asked.People[1].Role = "Chair";
        var plan = asked.Plan(Out);
        var look = ExportList.Why(plan, ExportFolder.Looked(plan, read: true).Changes!, names: true);
        var order = new List<string>();
        var result = ExportFolder.Make(plan, (files, outputs) =>
        {
            order.Add("draw");
            foreach (var path in outputs.SelectMany(plan.PicturesOf)) files.Write(path, Encoding.UTF8.GetBytes(path));
        }, new Disk(), () => order.Add("read"), changes => order.Add(string.Join('\n', ExportList.Why(plan, changes, names: true))));
        Assert.Equal(ExportOutcome.Done, result.Outcome);
        Assert.Equal(string.Join('\n', look), order[0]);
        Assert.Contains("read", order);
        Assert.Contains("draw", order);
        Assert.Equal("2 outputs made again, 4 kept, 18 files into 'Clean'", ExportWords.Row(plan, result, 6));
        Assert.StartsWith("2 outputs made again, 4 kept, 18 files", result.Words, StringComparison.Ordinal);
    }

    /// <summary>A set the last export had moved aside when it died is the one the next goes by, so it is the one the list is of; the look leaves it where it is.</summary>
    [Fact]
    public void TheListIsOfTheSetThatStandsAsideWhenNothingIsInItsPlace()
    {
        var asked = new Asked(2);
        First(asked);
        Directory.Move(Set, Path.Combine(Out, ".Clean.old-0123abcd"));
        var before = Seen(Out);
        var plan = asked.Plan(Out);
        foreach (var read in new[] { false, true })
        {
            var same = ExportFolder.Looked(plan, read);
            Assert.Equal((null, true, 0, 4), (same.Against, same.Same, same.Changes!.Make.Count, same.Changes.Kept.Count));
        }
        asked.People[1].Role = "Chair";
        plan = asked.Plan(Out);
        var look = ExportFolder.Looked(plan, read: true).Changes!;
        Assert.Equal(before, Seen(Out));
        var told = new List<ExportChanges>();
        Assert.Equal(ExportOutcome.Done, Run(plan, found: told.Add).Outcome);
        Assert.Equal("2 outputs to make (6 files), 2 kept", ExportList.Counts(plan, look, same: false));
        Assert.Equal(ExportList.Counts(plan, told[0], same: false), ExportList.Counts(plan, look, same: false));
        Assert.Equal(ExportList.Why(plan, told[0], names: true), ExportList.Why(plan, look, names: true));
        Assert.Equal(Fresh(asked), Seen(Set));

        // one that is no longer only ours does not go back, and is no set of ours to anybody
        Directory.Move(Set, Path.Combine(Out, ".Clean.old-0123abcd"));
        File.WriteAllText(Path.Combine(Out, ".Clean.old-0123abcd", "notes.txt"), "mine");
        Assert.True(ExportFolder.Looked(plan).Changes!.IsNew);
    }

    /// <summary>A set of the version before has no hash of its pictures: that it cannot tell a retouched one is said before it is replaced.</summary>
    [Theory]
    [InlineData(1, "p0001: ")]
    [InlineData(3, "everybody: ")]
    public void ASetThatCannotTellARetouchedPictureSaysSo(int people, string who)
    {
        var asked = new Asked(people);
        First(asked);
        var marker = JsonNode.Parse(File.ReadAllText(Path.Combine(Set, ExportMarker.Name)))!.AsObject();
        foreach (var later in new[] { "made", "outputs", "sheet" }) marker.Remove(later);
        marker["version"] = 1;
        File.WriteAllText(Path.Combine(Set, ExportMarker.Name), marker.ToJsonString());
        var plan = asked.Plan(Out);
        Assert.Equal(new[] { "the set is of an older Patterns and cannot tell whether a picture in it was retouched: all of it is replaced", who + "the set does not say what it was made of" },
            ExportList.Why(plan, Against(plan), names: false));

        // one that has its hashes, and was made where the fonts could not be told, can
        asked.Faces = false;
        Run(asked.Plan(Out));
        plan = asked.Plan(Out);
        Assert.Equal(who + "the set does not say what it was made of", Assert.Single(ExportList.Why(plan, Against(plan), names: false)));
    }

    /// <summary>A look reads names and sizes and no more; asked to read, it finds what an export would stop at.</summary>
    [Fact]
    public void ALookTouchesNothingAndReadsWhenItIsAskedTo()
    {
        var asked = new Asked(2);
        First(asked);
        var picture = ExportDisk.Below(Set, "p0002/32x18/p0002_32x18_00001.png");
        var bytes = File.ReadAllBytes(picture);
        bytes[^1] ^= 1;
        File.WriteAllBytes(picture, bytes);
        var plan = asked.Plan(Out);
        var before = Seen(Out);
        Assert.Null(ExportFolder.Looked(plan).Against);
        Assert.True(ExportFolder.Looked(plan).Same);
        var files = 0;
        var read = ExportFolder.Looked(plan, read: true, () => files++);
        Assert.Contains("a picture in 'p0002/32x18' is not as it was written", read.Against, StringComparison.Ordinal);
        Assert.Null(read.Changes);
        Assert.InRange(files, 1, 12);
        Assert.Equal(before, Seen(Out));
        Assert.Equal(ExportOutcome.Refused, Run(plan).Outcome);
    }
}
