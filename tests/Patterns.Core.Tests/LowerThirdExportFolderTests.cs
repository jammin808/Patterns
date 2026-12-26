using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A set is in its place whole or not at all, whatever the disk refuses and whenever the program ends, and nothing that is
/// not the export's own is ever replaced or removed.
/// </summary>
public sealed class LowerThirdExportFolderTests : IDisposable
{
    private const string Canary = "Quillfeather";

    private readonly TempFolder _dir = TempRun.Folder("lt-export-folder-");

    public void Dispose() => _dir.Dispose();

    private string Out => Path.Combine(_dir, "out");

    private string Set => Path.Combine(Out, "Clean");

    private ExportPlan Plan(string name = "Clean", int people = 2, ExportEstimate? estimate = null)
    {
        var design = new LowerThirdDesign { Name = "Clean", InMs = 0, HoldMs = 60, OutMs = 0 };
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
        var plan = ExportPlan.Of(new ExportRequest
        {
            Design = design,
            Brand = new BrandKit(),
            People = Enumerable.Range(1, people).Select(n => new LowerThirdEntry { Name = $"{Canary} {n}", Role = "Speaker" }).ToList(),
            Sizes = new ExportSize[] { new(32, 18) },
            Folder = Out,
            Name = name,
        }, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        Assert.Equal(3 * people, plan.Files);
        return estimate is { } e ? plan.With(e, null) : plan;
    }

    /// <summary>Every picture of the plan, each file its own words and those of the run.</summary>
    private static Action<IExportFiles, IReadOnlyList<ExportOutput>> Drawn(ExportPlan plan, string run) => (files, _) =>
    {
        foreach (var person in plan.People)
        {
            foreach (var size in plan.Sizes)
            {
                for (var n = 0L; n < plan.Frames; n++)
                {
                    var path = plan.PictureOf(person, size, n);
                    files.Write(path, Encoding.UTF8.GetBytes($"{run} {path}"));
                }
            }
        }
    };

    private ExportResult Made(string run, ExportDisk? disk = null, string name = "Clean", int people = 2)
    {
        var plan = Plan(name, people);
        return ExportFolder.Make(plan, Drawn(plan, run), disk ?? new Disk());
    }

    private void Good(string run) => Assert.Equal(ExportOutcome.Done, Made(run).Outcome);

    /// <summary>Every file of a folder with its bytes, and every folder.</summary>
    private static SortedDictionary<string, string> Seen(string folder)
    {
        var seen = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return seen;
        foreach (var e in ExportDisk.Walk(folder)) seen[e.Path] = e.IsFolder || e.IsLink ? "" : Convert.ToHexString(File.ReadAllBytes(ExportDisk.Below(folder, e.Path)));
        return seen;
    }

    private string[] Names() => Directory.GetFileSystemEntries(Out).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray();

    /// <summary>The run a set is of, when it is exactly what its marker lists; null when it is anything else.</summary>
    private static string? RunOf(string set)
    {
        var listed = ExportMarker.Read(set);
        if (listed is null) return null;
        var files = ExportDisk.Walk(set).Where(e => !e.IsFolder && e.Path != ExportMarker.Name).ToDictionary(e => e.Path, e => e.Size, StringComparer.Ordinal);
        if (files.Count != listed.Count || files.Any(f => !listed.TryGetValue(f.Key, out var size) || size != f.Value)) return null;
        var runs = files.Keys.Where(p => p != ExportMarker.People).Select(p => File.ReadAllText(ExportDisk.Below(set, p)).Split(' ')[0]).Distinct().ToList();
        return runs.Count == 1 ? runs[0] : null;
    }

    /// <summary>The machine's disk with room on it, that keeps what it was asked and refuses the one thing it is told to; or, once it has, everything after it, as a program that died does.</summary>
    private sealed class Disk : ExportDisk
    {
        public List<string> Asked { get; } = new();
        public int RefuseAt { get; init; } = -1;
        public bool Dies { get; init; }
        public Func<string, bool>? Refuses { get; init; }
        public int Reason { get; init; } = unchecked((int)0x80131620);
        public Func<int, long?> Free { get; init; } = _ => 900_000_000_000;
        private bool _dead;
        private int _rooms;

        private void Ask(string what)
        {
            Asked.Add(what);
            if (!_dead && Asked.Count - 1 != RefuseAt && Refuses?.Invoke(what) != true) return;
            _dead |= Dies;
            throw new IOException("the disk said no", Reason);
        }

        public override void MakeFolder(string path)
        {
            Ask("make " + path);
            base.MakeFolder(path);
        }

        protected override void Fill(FileStream file, ReadOnlySpan<byte> bytes)
        {
            base.Fill(file, bytes[..(bytes.Length / 2)]);          // a write that is refused has often written some of it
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

        public override long? FreeBytes(string path) => Free(_rooms++);
    }

    // ---- into its place ----------------------------------------------------------------------------------

    [Fact]
    public void ASetIsWrittenWholeAndItsMarkerIsTheLastThingWritten()
    {
        var disk = new Disk();
        var result = Made("one", disk);
        Assert.Equal(new ExportResult(ExportOutcome.Done, Set, "2 people, 1 size, 6 files into 'Clean'", 6, result.Bytes) { Changes = result.Changes }, result);
        Assert.Equal("one", RunOf(Set));
        Assert.Equal(new[] { "Clean" }, Names());                   // no lock, no work folder
        Assert.Equal(ExportMarker.Name, Path.GetFileName(disk.Asked.Last(a => a.StartsWith("write ", StringComparison.Ordinal))));
        Assert.StartsWith("rename ", disk.Asked[^1], StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Set, ExportMarker.Begin)));
        // each file is on the disk before the next is begun
        for (var i = 0; i < disk.Asked.Count; i++)
        {
            if (disk.Asked[i].StartsWith("write ", StringComparison.Ordinal)) Assert.Equal("flush " + disk.Asked[i][6..], disk.Asked[i + 1]);
        }
        var sheet = File.ReadAllText(Path.Combine(Set, ExportMarker.People));
        Assert.Contains($"p0002,{Canary} 2,Speaker,", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMarkerListsEveryFileAndNamesNobody()
    {
        Good("one");
        var words = File.ReadAllText(Path.Combine(Set, ExportMarker.Name));
        foreach (var secret in new[] { Canary, "Clean", _dir.ToString()!, Environment.MachineName, Environment.UserName, "Speaker" }.Where(s => s.Length > 3)) Assert.DoesNotContain(secret, words, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(words);
        var root = json.RootElement;
        Assert.Equal("50", root.GetProperty("rate").GetString());
        Assert.Equal(3, root.GetProperty("frames").GetInt32());
        Assert.Equal(0, root.GetProperty("firstHoldFrame").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("firstOutFrame").ValueKind);
        Assert.Equal(7, root.GetProperty("files").EnumerateObject().Count());
        Assert.DoesNotContain(ExportMarker.Name, root.GetProperty("files").EnumerateObject().Select(f => f.Name));
    }

    [Fact]
    public void TheSameExportTwiceIsTheSameBytes()
    {
        Good("one");
        var first = Seen(Set);
        Good("one");
        Assert.Equal(first, Seen(Set));
    }

    [Fact]
    public void OurOwnSetIsReplacedAndSoIsAnEmptyFolder()
    {
        Directory.CreateDirectory(Set);
        Good("one");
        Assert.Equal("one", RunOf(Set));
        // a set somebody looked at has the shell's own files in it
        File.WriteAllText(Path.Combine(Set, "Thumbs.db"), "x");
        File.WriteAllText(Path.Combine(Set, "p0001", ".DS_Store"), "x");
        File.WriteAllText(Path.Combine(Set, "p0001", "32x18", "desktop.ini"), "x");
        Good("two");
        Assert.Equal("two", RunOf(Set));
        Assert.Equal(new[] { "Clean" }, Names());
        // fewer people than before: none of the ones before is left in it, and the words say there were more
        Assert.Equal("1 person, 1 size, 3 files into 'Clean', in place of a set of 2 people", Made("three", people: 1).Words);
        Assert.False(Directory.Exists(Path.Combine(Set, "p0002")));
    }

    // ---- what is not ours ------------------------------------------------------------------------------------

    public static TheoryData<string, string> Spoiled => new()
    {
        { "extra", "'notes.txt' is no part of the set" },
        { "extra below", "'p0001/32x18/extra.png' is no part of the set" },
        { "extra folder", "the folder 'mine' is no part of the set" },
        { "size", "'p0001/32x18/p0001_32x18_00001.png' is not as it was written" },
        { "gone", "'p0002/32x18/p0002_32x18_00002.png' is gone from it" },
        { "no marker", "and no 'patterns-export.json'" },
        { "bad marker", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "newer marker", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "marker with a byte in its kind", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "marker with a byte in a file's name", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "marker with a byte in a hash", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "no list of the people", "its 'patterns-export.json' is not one this Patterns wrote" },
        { "somebody's folder", "'holiday.jpg' is in it, and no 'patterns-export.json'" },
        { "a file", "it is a file" },
        { "link inside", "'elsewhere' is a link to another place" },
        { "a link", "it is a link to another place" },
    };

    [Theory]
    [MemberData(nameof(Spoiled))]
    public void AFolderThatIsNotOnlyOursIsLeftAsItIs(string how, string said)
    {
        var elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, "keep.txt"), "keep");
        if (how is "somebody's folder" or "a file" or "a link") Directory.CreateDirectory(Out);
        else Good("one");
        var marker = Path.Combine(Set, ExportMarker.Name);
        switch (how)
        {
            case "extra":
                File.WriteAllText(Path.Combine(Set, "notes.txt"), "mine");
                break;
            case "extra below":
                File.WriteAllText(Path.Combine(Set, "p0001", "32x18", "extra.png"), "mine");
                break;
            case "extra folder":
                Directory.CreateDirectory(Path.Combine(Set, "mine"));
                break;
            case "size":
                File.AppendAllText(Path.Combine(Set, "p0001", "32x18", "p0001_32x18_00001.png"), "!");
                break;
            case "gone":
                File.Delete(Path.Combine(Set, "p0002", "32x18", "p0002_32x18_00002.png"));
                break;
            case "no marker":
                File.Delete(marker);
                break;
            case "bad marker":
                File.WriteAllText(marker, File.ReadAllText(marker)[..^20]);
                break;
            case "newer marker":
                File.WriteAllText(marker, File.ReadAllText(marker).Replace("\"version\": 2", "\"version\": 3", StringComparison.Ordinal));
                break;
            case "marker with a byte in its kind":
                Flip(marker, "\"kind\": \"");
                break;
            case "marker with a byte in a file's name":
                Flip(marker, "\"p0001/32x18/");
                break;
            case "marker with a byte in a hash":
                Flip(marker, "\"sheet\": \"");
                break;
            case "no list of the people":
                File.Delete(Path.Combine(Set, ExportMarker.People));
                var json = JsonNode.Parse(File.ReadAllText(marker))!;
                Assert.True(json["files"]!.AsObject().Remove(ExportMarker.People));
                File.WriteAllText(marker, json.ToJsonString());
                break;
            case "somebody's folder":
                Directory.CreateDirectory(Set);
                File.WriteAllText(Path.Combine(Set, "holiday.jpg"), "mine");
                break;
            case "a file":
                File.WriteAllText(Set, "mine");
                break;
            case "link inside":
                Link(Path.Combine(Set, "elsewhere"), elsewhere);
                break;
            case "a link":
                Link(Set, elsewhere);
                break;
        }
        var before = Seen(Out);
        var against = ExportFolder.Against(Plan());
        Assert.Equal(before, Seen(Out));
        var disk = new Disk();
        var result = Made("two", disk);
        Assert.Equal(ExportOutcome.Refused, result.Outcome);
        Assert.Equal(result.Words, against);                       // looking alone finds what the run is refused for
        Assert.Contains(said, result.Words, StringComparison.Ordinal);
        Assert.Contains("the folder 'Clean' is not only an export's own", result.Words, StringComparison.Ordinal);
        Assert.Equal(before, Seen(Out));
        Assert.DoesNotContain(disk.Asked, a => a.StartsWith("write ", StringComparison.Ordinal));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(elsewhere, "keep.txt")));
    }

    /// <summary>One byte behind these words is no longer a letter of any text.</summary>
    private static void Flip(string file, string behind)
    {
        var bytes = File.ReadAllBytes(file);
        var at = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(behind));
        Assert.True(at >= 0, behind);
        bytes[at + behind.Length] ^= 0x80;
        File.WriteAllBytes(file, bytes);
    }

    /// <summary>What a set's place is asked without making the set: nothing is made there, and what a run would take is let by.</summary>
    [Fact]
    public void APlaceIsLookedAtAndNothingIsMadeInIt()
    {
        Assert.Null(ExportFolder.Against(Plan()));
        Assert.False(Directory.Exists(Out));
        Directory.CreateDirectory(Set);
        Assert.Null(ExportFolder.Against(Plan()));
        Good("one");
        var before = Seen(Out);
        Assert.Null(ExportFolder.Against(Plan()));
        Assert.Equal(before, Seen(Out));

        // what stands where the lock goes, and a file where the folder goes
        File.WriteAllText(Path.Combine(Out, "Clean.lock"), "mine");
        Assert.Equal(Made("two").Words, ExportFolder.Against(Plan()));
        Directory.Delete(Out, recursive: true);
        File.WriteAllText(Out, "mine");
        Assert.Equal("'out' is a file, and no folder can be made in it", ExportFolder.Against(Plan()));
        Assert.Equal("mine", File.ReadAllText(Out));
    }

    /// <summary>A folder that stands for another. Windows asks for a right to make a symbolic link and for none to make a junction.</summary>
    private static void Link(string at, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(at, to);
            return;
        }
        using var made = Process.Start(new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "mklink", "/J", at, to }, UseShellExecute = false, CreateNoWindow = true })!;
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }

    [Fact]
    public void AFolderThatIsFilledWhileTheExportRunsIsLeftAndTheNewSetIsKeptBesideIt()
    {
        Good("one");
        var plan = Plan();
        var result = ExportFolder.Make(plan, (files, outputs) =>
        {
            Drawn(plan, "two")(files, outputs);
            File.WriteAllText(Path.Combine(Set, "notes.txt"), "mine");
        }, new Disk());
        Assert.Equal(ExportOutcome.Kept, result.Outcome);
        Assert.Equal("two", RunOf(result.Folder));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Set, "notes.txt")));
        Assert.Equal(new[] { "Clean", "Clean (new)" }, Names());
    }

    // ---- when the disk says no -----------------------------------------------------------------------------------

    /// <summary>
    /// Each thing the disk is asked for is refused once, and once as the last thing the program did. What stands under the
    /// name is then the old set whole, the new one whole, or nothing until the next export puts the old one back; and that
    /// export ends with one whole set and nothing beside it.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void WhateverIsRefusedTheSetIsWholeOrPutBack(bool dies, bool overOne)
    {
        var steps = 0;
        var ends = new HashSet<ExportOutcome>();
        for (var at = 0; ; at++)
        {
            Directory.CreateDirectory(Out);
            if (overOne) Good("one");
            var disk = new Disk { RefuseAt = at, Dies = dies };
            var result = Made("two", disk);
            if (disk.Asked.Count <= at) break;
            steps++;
            ends.Add(result.Outcome);
            var what = $"{(dies ? "died" : "refused")} at {at}: {disk.Asked[at].Replace(Out, "", StringComparison.Ordinal)}";

            var run = RunOf(Set);
            if (result.Outcome == ExportOutcome.Done) Assert.True(run == "two", what);
            else if (Directory.Exists(Set)) Assert.True(overOne ? run is "one" or "two" : run is "two", $"{what}: {run ?? "a mix"}");
            else Assert.True(!overOne || Directory.GetDirectories(Out, ".Clean.old-*").Any(o => RunOf(o) == "one"), $"{what}: the set before is gone");
            if (result.Outcome == ExportOutcome.Kept) Assert.True(RunOf(result.Folder) == "two", what);
            if (!dies && result.Outcome == ExportOutcome.Failed) Assert.True(run == (overOne ? "one" : null), what);

            // the next one is cancelled: it has put right what was left all the same
            var none = Plan();
            Assert.Equal(ExportOutcome.Cancelled, ExportFolder.Make(none, (_, _) => throw new OperationCanceledException(), new Disk()).Outcome);
            if (overOne) Assert.True(RunOf(Set) is "one" or "two", $"{what}: not put back");
            Assert.True(Names().All(n => n is "Clean" or "Clean (new)"), $"{what}: {string.Join(", ", Names())}");
            Good("three");
            Assert.True(RunOf(Set) == "three", what);
            Directory.Delete(Out, recursive: true);
        }
        Assert.True(steps > (overOne ? 30 : 20), $"only {steps} steps were refused");
        Assert.Contains(ExportOutcome.Failed, ends);
        Assert.Contains(ExportOutcome.Kept, ends);
        if (overOne) Assert.Contains(ExportOutcome.Done, ends);     // the old set's removal can fail without the new one's
    }

    [Theory]
    [InlineData("p0001_32x18_00000.png")]
    [InlineData("p0002_32x18_00001.png")]
    [InlineData(ExportMarker.Name)]
    public void AFullDiskKeepsTheSetThatWasThere(string file)
    {
        Good("one");
        var before = Seen(Out);
        var full = new Disk { Refuses = a => a.StartsWith("write ", StringComparison.Ordinal) && a.EndsWith(file, StringComparison.Ordinal), Reason = OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28 };
        var result = Made("two", full);
        Assert.Equal(ExportOutcome.Failed, result.Outcome);
        Assert.Equal("the disk is full: no file of this export is kept; the set 'Clean' that was there is as it was", result.Words);
        Assert.Equal(before, Seen(Out));
    }

    [Fact]
    public void TheShowsRoomOnTheDiskIsKeptFree()
    {
        // before the start
        var plan = Plan(estimate: new ExportEstimate(1_000_000_000, 1));
        var little = ExportFolder.Make(plan, Drawn(plan, "one"), new Disk { Free = _ => 3_000_000_000 });
        Assert.Equal(ExportOutcome.Refused, little.Outcome);
        Assert.Contains("the disk has 3000 MB free", little.Words, StringComparison.Ordinal);
        Assert.Empty(Names());

        // and on the way: it is asked before the first picture and every fiftieth
        var many = Plan(people: 40);
        var written = 0;
        var result = ExportFolder.Make(many, (files, outputs) => Drawn(many, "one")(new Counting(files, () => written++), outputs), new Disk { Free = n => n < 2 ? 900_000_000_000 : 2_000_000_001 });
        Assert.Equal(ExportOutcome.Failed, result.Outcome);
        Assert.Equal(2 * ExportFolder.RoomEvery, written);
        Assert.Contains("2000 MB is kept for the show", result.Words, StringComparison.Ordinal);
        Assert.Empty(Names());

        // a disk nobody can ask is not a full one
        Assert.Equal(ExportOutcome.Done, Made("one", new Disk { Free = _ => null }).Outcome);
    }

    private sealed class Counting(IExportFiles files, Action wrote) : IExportFiles
    {
        public void Write(string path, ReadOnlySpan<byte> bytes)
        {
            files.Write(path, bytes);
            wrote();
        }
    }

    /// <summary>On Windows a folder somebody looks into cannot be renamed. An hour's work is not thrown away for that.</summary>
    [Fact]
    public void ASetThatCannotBeMovedAsideKeepsItsPlaceAndTheNewOneIsBesideIt()
    {
        Good("one");
        var held = new Disk { Refuses = a => a.StartsWith($"rename {Set} >", StringComparison.Ordinal), Reason = unchecked((int)0x80070005) };
        var result = Made("two", held);
        Assert.Equal(ExportOutcome.Kept, result.Outcome);
        Assert.Equal(Path.Combine(Out, "Clean (new)"), result.Folder);
        Assert.Contains("a window of files or a player has it open. Close it. The finished set is in 'Clean (new)'", result.Words, StringComparison.Ordinal);
        Assert.Equal(("one", "two"), (RunOf(Set), RunOf(result.Folder)));

        var again = Made("three", new Disk { Refuses = a => a.StartsWith($"rename {Set} >", StringComparison.Ordinal) });
        Assert.Equal(Path.Combine(Out, "Clean (new 2)"), again.Folder);
        Assert.Equal(new[] { "Clean", "Clean (new 2)", "Clean (new)" }, Names());
    }

    /// <summary>The new set does not go into its place and the one before it does not go back: that one is all there is of it, and is called so.</summary>
    [Fact]
    public void ASetThatStandsAsideIsNotCalledSafeToRemove()
    {
        Good("one");
        var stuck = new Disk { Refuses = a => a.StartsWith("rename ", StringComparison.Ordinal) && a.EndsWith($"> {Set}", StringComparison.Ordinal) };
        var result = Made("two", stuck);
        var aside = Assert.Single(Names(), n => n.StartsWith(".Clean.old-", StringComparison.Ordinal));
        Assert.Equal((ExportOutcome.Kept, "two", "one"), (result.Outcome, RunOf(result.Folder), RunOf(Path.Combine(Out, aside))));
        Assert.DoesNotContain("safe to remove", result.Words, StringComparison.Ordinal);
        Assert.EndsWith($"; the set that was there stands in '{aside}', and the next export of this name puts it back", result.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void AStopLeavesTheSetThatWasThereAndNothingElse()
    {
        Good("one");
        var before = Seen(Out);
        var plan = Plan();
        var result = ExportFolder.Make(plan, (files, outputs) =>
        {
            files.Write(plan.PictureOf(plan.People[0], plan.Sizes[0], 0), "two"u8);
            throw new OperationCanceledException();
        }, new Disk());
        Assert.Equal((ExportOutcome.Cancelled, ""), (result.Outcome, result.Folder));
        Assert.Equal(before, Seen(Out));

        var failed = ExportFolder.Make(plan, (_, _) => throw new ExportDrawException("p0001: 'Swirl' could not be drawn"), new Disk());
        Assert.Equal(ExportOutcome.Failed, failed.Outcome);
        Assert.StartsWith("p0001: 'Swirl' could not be drawn: no file of this export is kept", failed.Words, StringComparison.Ordinal);
        Assert.Equal(before, Seen(Out));

        // fewer pictures than the plan has is no set either
        Assert.Equal(ExportOutcome.Failed, ExportFolder.Make(plan, (files, outputs) => files.Write("p0001/32x18/x.png", "two"u8), new Disk()).Outcome);
        Assert.Equal(before, Seen(Out));

        // what cannot be removed is said by its name
        var stuck = ExportFolder.Make(plan, (_, _) => throw new OperationCanceledException(), new Disk { Refuses = a => a.StartsWith("remove ", StringComparison.Ordinal) });
        var left = Assert.Single(Names(), n => n != "Clean");
        Assert.Contains($"still there and safe to remove: '{left}'", stuck.Words, StringComparison.Ordinal);
    }

    // ---- two at once, and what a crash leaves --------------------------------------------------------------------

    [Fact]
    public void OneNameHasOneWriterAndTwoNamesHaveTwo()
    {
        var plan = Plan();
        ExportResult? same = null, other = null;
        var result = ExportFolder.Make(plan, (files, outputs) =>
        {
            same = Made("two");
            other = Made("three", name: "Other");
            Drawn(plan, "one")(files, outputs);
        }, new Disk());
        Assert.Equal((ExportOutcome.Refused, "another export is writing 'Clean'"), (same!.Outcome, same.Words));
        Assert.Equal(ExportOutcome.Done, other!.Outcome);
        Assert.Equal(ExportOutcome.Done, result.Outcome);
        Assert.Equal(("one", "three"), (RunOf(Set), RunOf(Path.Combine(Out, "Other"))));
        Assert.Equal(new[] { "Clean", "Other" }, Names());
    }

    [Fact]
    public void ALockLeftByAPowerCutIsTakenAndSomebodysFileOfThatNameIsNot()
    {
        Directory.CreateDirectory(Out);
        var at = Path.Combine(Out, "Clean.lock");
        File.WriteAllBytes(at, Array.Empty<byte>());
        Good("one");
        File.WriteAllText(at, "mine");
        Assert.Equal(ExportOutcome.Refused, Made("two").Outcome);
        Assert.Equal("mine", File.ReadAllText(at));
    }

    [Fact]
    public void OnlyWhatAnExportOfThisNameLeftIsPutRight()
    {
        Good("one");
        var others = new[] { ".Clean.part-0000000g", ".Clean.part-ABCDEF01", ".Clean.part-0123456", ".Clean2.part-01234567", ".Clean.part-01234567", ".Clean.old-89abcdef", "Clean.part-01234567" };
        foreach (var name in others)
        {
            // each holds somebody's work and nothing that says it is ours
            Directory.CreateDirectory(Path.Combine(Out, name));
            File.WriteAllText(Path.Combine(Out, name, "work.txt"), "mine");
        }
        // a part as a crash leaves it: begun, some of it written
        var part = Path.Combine(Out, ".Clean.part-deadbeef");
        Directory.CreateDirectory(Path.Combine(part, "p0001", "32x18"));
        File.WriteAllText(Path.Combine(part, ExportMarker.Begin), "x");
        File.WriteAllText(Path.Combine(part, "p0001", "32x18", "p0001_32x18_00000.png"), "half");
        Directory.CreateDirectory(Path.Combine(part, "id-1042", "32x18"));
        File.WriteAllText(Path.Combine(part, "id-1042", "32x18", "id-1042_32x18_00000.png"), "half");
        Good("two");
        Assert.Equal("two", RunOf(Set));
        Assert.Equal(others.Append("Clean").Order(StringComparer.Ordinal), Names());
        Assert.All(others, name => Assert.Equal("mine", File.ReadAllText(Path.Combine(Out, name, "work.txt"))));
    }

    /// <summary>What a crash left is ours until somebody puts something into it: then it is theirs too, all of it is left, and it is named.</summary>
    [Theory]
    [InlineData("notes-of-mine.txt")]
    [InlineData("p0001/32x18/notes.png")]
    [InlineData("p0001/32x18/p0001_32x18_00000.txt")]
    [InlineData("mine/")]
    [InlineData("id-10 42/")]
    [InlineData("p0001/32x18/copy of id-1042_32x18_00000.png")]
    public void AHalfWrittenFolderWithSomebodysFileInItIsLeftAndSaid(string theirs)
    {
        var name = ".Clean.part-deadbeef";
        var part = Path.Combine(Out, name);
        Directory.CreateDirectory(Path.Combine(part, "p0001", "32x18"));
        File.WriteAllText(Path.Combine(part, ExportMarker.Begin), "x");
        File.WriteAllText(Path.Combine(part, "p0001", "32x18", "p0001_32x18_00000.png"), "half");
        if (theirs.EndsWith('/')) Directory.CreateDirectory(Path.Combine(part, theirs));
        else File.WriteAllText(ExportDisk.Below(part, theirs), "mine");
        var before = Seen(part);
        var result = Made("one");
        Assert.Equal(ExportOutcome.Done, result.Outcome);
        Assert.EndsWith($"; left as it is, for something in it is not an export's: '{name}'", result.Words, StringComparison.Ordinal);
        Assert.Equal(before, Seen(part));
        Assert.Equal(new[] { name, "Clean" }, Names());
    }

    /// <summary>And so it is with the folder of the export that is running, when it stops.</summary>
    [Fact]
    public void AStopWithSomebodysFileInItsFolderLeavesItAndSaysSo()
    {
        var plan = Plan();
        var result = ExportFolder.Make(plan, (files, outputs) =>
        {
            files.Write(plan.PictureOf(plan.People[0], plan.Sizes[0], 0), "two"u8);
            File.WriteAllText(Path.Combine(Assert.Single(Directory.GetDirectories(Out)), "notes.txt"), "mine");
            throw new OperationCanceledException();
        }, new Disk());
        var left = Assert.Single(Names());
        Assert.Equal($"stopped: the set is not made; left as it is, for something in it is not an export's: '{left}'", result.Words);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Out, left, "notes.txt")));
    }

    [Fact]
    public void ASetThatStoodAsideGoesBackWhenNothingIsInItsPlace()
    {
        Good("one");
        Directory.Move(Set, Path.Combine(Out, ".Clean.old-89abcdef"));
        var plan = Plan();
        Assert.Equal(ExportOutcome.Cancelled, ExportFolder.Make(plan, (_, _) => throw new OperationCanceledException(), new Disk()).Outcome);
        Assert.Equal("one", RunOf(Set));
        Assert.Equal(new[] { "Clean" }, Names());
    }

    /// <summary>The machine's own disk, with its lock and its flush.</summary>
    [Fact]
    public void OnTheMachinesOwnDisk()
    {
        Assert.True(ExportDisk.Real.FreeBytes(Path.Combine(Out, "not", "there")) > 0);
        var plan = Plan();
        ExportResult? second = null;
        var first = ExportFolder.Make(plan, (files, outputs) =>
        {
            second = ExportFolder.Make(plan, Drawn(plan, "two"));
            Drawn(plan, "one")(files, outputs);
        }, new Roomy());
        Assert.Equal(ExportOutcome.Refused, second!.Outcome);
        Assert.Equal((ExportOutcome.Done, "one"), (first.Outcome, RunOf(Set)));
    }

    /// <summary>The real disk, on a machine that may have less free than an export leaves.</summary>
    private sealed class Roomy : ExportDisk
    {
        public override long? FreeBytes(string path) => null;
    }
}
