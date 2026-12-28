using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A folder with a package's name was read back whole once, whatever the disk refuses and whenever the program ends; it holds the set its list
/// was read from and the title that made it, or it is not there. Nothing is ever replaced.
/// </summary>
public sealed class PackageFolderTests : IDisposable
{
    private readonly TempFolder _dir = TempRun.Folder("lt-package-folder-");

    public void Dispose() => _dir.Dispose();

    private string Sets => Path.Combine(_dir, "sets");
    private string Set => Path.Combine(Sets, "Clean");
    private string Out => Path.Combine(_dir, "out");
    private string First => Path.Combine(Out, "Clean-r001");

    /// <summary>The show a set is made of, and what the machine that makes it has: what a test changes between the set and the package.</summary>
    private sealed class Show
    {
        public LowerThirdDesign Design { get; } = Clean();
        public BrandKit Brand { get; } = new() { CompanyName = "Acme" };
        public List<LowerThirdEntry> People { get; } = [new() { Name = "Alex Morgan", SheetId = "7" }, new() { Name = "Kim Lee", HoldBack = true }];
        public List<ExportSize> Sizes { get; } = [new(32, 18), new(18, 32)];
        public string Font { get; set; } = "a font";
        public string Maker { get; set; } = "a build";
        public string Name { get; set; } = "Clean";
        public bool Still { get; set; }
        public int? At { get; set; }
        public int? HoldMs { get; set; }
        public IReadOnlyList<int>? Chosen { get; set; }

        private static LowerThirdDesign Clean()
        {
            var design = new LowerThirdDesign { Name = "Clean", InMs = 20, HoldMs = 40, OutMs = 20 };
            design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
            design.Elements.Add(new LowerThirdElement { Name = "Face", Kind = LowerThirdElementKind.Image });
            return design;
        }

        public ExportPlan Plan(ExportRequest asked) => ExportPlan.Of(asked, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), SizeOf, (_, _, _, _) => new EdgeVerdict("", false))
        {
            Faces = _ => [Font],
            Maker = Maker,
        });
    }

    private readonly Show _show = new();

    private static ExportSize? SizeOf(string path) => File.Exists(path) ? new ExportSize(8, 8) : null;

    public PackageFolderTests()
    {
        var face = Path.Combine(_dir, "face.png");
        File.WriteAllText(face, "a face");
        foreach (var p in _show.People) p.Photo = face;
    }

    private static string Words(IEnumerable<ExportFinding> findings) => string.Join("; ", findings.Select(f => f.Words));

    /// <summary>The set of the show in its place, each file its own words and those of the run.</summary>
    private string Exported(string run = "one")
    {
        var plan = _show.Plan(new ExportRequest
        {
            Design = _show.Design, Brand = _show.Brand, People = _show.People, Chosen = _show.Chosen, Sizes = _show.Sizes, Still = _show.Still, AtFrame = _show.At, HoldMs = _show.HoldMs, Folder = Sets, Name = _show.Name,
        });
        Assert.True(plan.Ready, Words(plan.Refusals));
        var made = ExportFolder.Make(plan, (files, outputs) =>
        {
            foreach (var path in outputs.SelectMany(plan.PicturesOf)) files.Write(path, Encoding.UTF8.GetBytes($"{run} {path}"));
        }, new Disk());
        Assert.True(made.Outcome is ExportOutcome.Done or ExportOutcome.Unchanged, made.Words);
        return made.Folder;
    }

    private PackagePlan Plan(string? set = null, string? folder = null, int? release = null, IReadOnlyList<LowerThirdEntry>? people = null, ExportDisk? disk = null, string family = "Inter")
        => PackagePlan.Of(new PackageRequest { Set = set ?? Set, Design = _show.Design, Brand = _show.Brand, People = people ?? _show.People, Folder = folder ?? Out, Release = release },
            new PackageProbes(_show.Plan, SizeOf, () => [new PackageFont(family, "Regular", PackageManifest.HashOf(new string('a', 64)), Ours: true)]), disk ?? new Disk());

    private static PackageResult Made(PackagePlan plan, ExportDisk? disk = null, Action? before = null, Action<PackageStep>? progress = null)
        => PackageFolder.Make(plan, File.ReadAllBytes, (file, into, each) =>
        {
            var shown = plan.Media!.Outputs.Where(o => !plan.HeldBack.Contains(o.Person)).ToList();
            foreach (var output in shown)
            {
                each();
                Assert.NotEmpty(file(plan.Media.PictureOf(output, PackageSheets.FrameOf(plan.Media))));
            }
            into.Write(PackageSheets.PageOf(1), "a page"u8);
            return new PackageSheet([PackageSheets.PageOf(1)], shown.Select(o => o.Person).Distinct().Count(), plan.HeldBack.Count);
        }, disk ?? new Disk(), before, progress);

    private PackageResult Good(string? folder = null, string? set = null)
    {
        var plan = Plan(folder: folder, set: set);
        Assert.True(plan.Ready, Words(plan.Refusals));
        var made = Made(plan);
        Assert.True(made.Outcome == ExportOutcome.Done, made.Words);
        return made;
    }

    private static string[] Names(string folder) => Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray() : [];

    /// <summary>Every file of a folder with its bytes, and every folder.</summary>
    private static SortedDictionary<string, string> Seen(string folder)
    {
        var seen = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return seen;
        foreach (var e in ExportDisk.Walk(folder)) seen[e.Path] = e.IsFolder || e.IsLink ? "" : Convert.ToHexString(File.ReadAllBytes(ExportDisk.Below(folder, e.Path)));
        return seen;
    }

    /// <summary>The machine's disk with room on it, that keeps what it was asked and refuses the one thing it is told to; or, once it has, everything after it, as a program that died does.</summary>
    private sealed class Disk : ExportDisk
    {
        public List<string> Asked { get; } = new();
        public int RefuseAt { get; init; } = -1;
        public bool Dies { get; init; }
        public int Reason { get; init; } = unchecked((int)0x80131620);
        public long? Free { get; init; } = 900_000_000_000;

        /// <summary>The end of the name of a file that lands with another byte than it was given.</summary>
        public string Spoils { get; init; } = "nothing";
        private bool _dead;

        private void Ask(string what)
        {
            Asked.Add(what);
            if (!_dead && Asked.Count - 1 != RefuseAt) return;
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
            var rest = bytes[(bytes.Length / 2)..].ToArray();
            if (file.Name.EndsWith(Spoils, StringComparison.Ordinal)) rest[^1] ^= 1;
            base.Fill(file, rest);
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

        public override ExportEntry? At(string folder, string inside)
        {
            Ask("at " + Below(folder, inside));
            return base.At(folder, inside);
        }

        public override List<ExportEntry> Look(string folder)
        {
            Ask("look " + folder);
            return base.Look(folder);
        }

        public override Stream Open(string path)
        {
            Ask("open " + path);
            return base.Open(path);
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

        public override long? FreeBytes(string path) => Free;
    }

    // ---- into its place ----------------------------------------------------------------------------------

    [Fact]
    public void ASetBecomesAPackageThatWasReadBackBeforeItHadItsName()
    {
        Exported();
        var before = Seen(Set);
        var (disk, steps) = (new Disk(), new List<PackageStep>());
        var plan = Plan();
        Assert.True(plan.Ready, Words(plan.Refusals));
        var made = Made(plan, disk, progress: steps.Add);
        Assert.True(made.Outcome == ExportOutcome.Done, made.Words);
        Assert.Equal((First, "'Clean-r001' is made: 22 files, 1 MB, written and read back"), (made.Folder, made.Words));
        Assert.Equal(["Clean-r001"], Names(Out));                   // no lock, no work folder

        var check = PackageCheck.Whole(First);
        Assert.Equal((PackageState.Valid, made.Hash, ApprovalStanding.None), (check.State, check.Hash, check.Standing));
        Assert.Equal((22, plan.Files.Count), (check.Manifest!.Files.Count, check.Manifest.Files.Count));
        Assert.Equal(plan.Files.Order(StringComparer.Ordinal), check.Manifest.Files.Select(f => f.Path));
        Assert.Equal((1, 1), (check.Manifest.Sheet.Shown, check.Manifest.Sheet.HeldBack));
        Assert.Equal((new ExportRate(50, 1), 4, new PackageHold(1, 3)), (check.Manifest.Media.Rate, check.Manifest.Media.Frames, check.Manifest.Media.Hold));
        // the set as it is, its own list with it, and nothing done to it
        Assert.Equal(before, Seen(Path.Combine(First, "media")));
        Assert.Equal(before, Seen(Set));

        // the list after all it lists, the mark of a making away before the look, the whole of it read, and the name last
        var asked = disk.Asked.Select(a => a.Replace(Path.DirectorySeparatorChar, '/')).ToList();
        var list = asked.FindLastIndex(a => a.StartsWith("write ", StringComparison.Ordinal));
        Assert.EndsWith("/" + PackageManifest.Name, asked[list], StringComparison.Ordinal);
        Assert.EndsWith("/" + PackageManifest.Begin, asked[list + 2], StringComparison.Ordinal);
        Assert.StartsWith("remove ", asked[list + 2], StringComparison.Ordinal);
        Assert.Equal(23, asked.Skip(list).Count(a => a.StartsWith("open ", StringComparison.Ordinal)));
        Assert.StartsWith("rename ", asked[^1], StringComparison.Ordinal);
        Assert.Equal([PackageStage.Copying, PackageStage.Drawing, PackageStage.Checking], steps.Select(s => s.Stage).Distinct());
        Assert.All(steps.GroupBy(s => s.Stage), g => Assert.Equal(g.Last().Of, g.Last().Done));
    }

    /// <summary>A folder with a date after its r, or any number no release has, is not a release. When the last there is stands there, it is named.</summary>
    [Fact]
    public void ANumberNoReleaseHasStandsInNobodysWay()
    {
        Exported();
        foreach (var name in new[] { "clean-r20261224", "clean-r2147483647", "clean-r0", "clean-r99999999999", "Clean-r002" }) Directory.CreateDirectory(Path.Combine(Out, name));
        Assert.Equal((3, true), (Plan().Release, Plan().Ready));
        Assert.EndsWith("the next is 3", Words(Plan(release: 2).Refusals), StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(Out, "clean-r99999"));
        const string last = "'clean-r99999' is there, and no release has a larger number: name one that is free, or choose another folder";
        Assert.Equal(last, Words(Plan().Refusals));
        Assert.EndsWith("a release is never replaced: " + last, Words(Plan(release: 2).Refusals), StringComparison.Ordinal);
        Assert.True(Plan(release: 7).Ready);
    }

    /// <summary>What somebody puts into the folder while it is read back is in no package.</summary>
    [Fact]
    public void AFileThatCameWhileItWasReadBackKeepsThePackageFromItsName()
    {
        Exported();
        var made = Made(Plan(), progress: step =>
        {
            if (step.Stage != PackageStage.Checking || step.Done != step.Of) return;
            foreach (var part in Directory.GetDirectories(Out, "*part*")) File.WriteAllText(Path.Combine(part, "stray.txt"), "x");
        });
        Assert.Equal((ExportOutcome.Failed, false), (made.Outcome, Directory.Exists(First)));
        Assert.Contains("it does not read back as it was written", made.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameSetTwiceIsTheSamePackageAndInOnePlaceTheNextRelease()
    {
        Exported();
        var (a, b) = (Good(Path.Combine(_dir, "a")), Good(Path.Combine(_dir, "b")));
        Assert.Equal(a.Hash, b.Hash);
        Assert.Equal(Seen(a.Folder), Seen(b.Folder));
        var next = Good(Path.Combine(_dir, "a"));
        Assert.Equal("Clean-r002", Path.GetFileName(next.Folder));
        Assert.NotEqual(a.Hash, next.Hash);
        Assert.Equal(Seen(b.Folder), Seen(a.Folder));
    }

    // ---- the set and the show ------------------------------------------------------------------------------

    public static TheoryData<string, string> Changed => new()
    {
        { "design", "everybody: the design changed" },
        { "words", "p0002: their words changed" },
        { "picture", "everybody: a picture changed" },
        { "brand", "everybody: the brand changed" },
        { "font", "everybody: a font changed" },
        { "frames", "everybody: the rate or the hold changed" },
    };

    [Theory]
    [MemberData(nameof(Changed))]
    public void ASetThatIsNoLongerTheShowsTitleIsRefusedWithWhatChanged(string what, string said)
    {
        Exported();
        switch (what)
        {
            case "design":
                _show.Design.Elements[0].X += 1;
                break;
            case "words":
                _show.People[1].Role = "Chair";
                break;
            case "picture":
                File.WriteAllText(_show.People[0].Photo, "b face");
                break;
            case "brand":
                _show.Brand.CompanyName = "Acme Ltd";
                break;
            case "font":
                _show.Font = "another";
                break;
            default:
                var list = Path.Combine(Set, ExportMarker.Name);
                File.WriteAllText(list, File.ReadAllText(list).Replace("\"holdMs\": 40", "\"holdMs\": 41", StringComparison.Ordinal));
                break;
        }
        var plan = Plan();
        Assert.Equal($"the pictures of 'Clean' and the title in the show are not the same any more: {said}. Export it again first", Words(plan.Refusals));
        // another build beside it: nobody need have done anything
        _show.Maker = "another build";
        Assert.Contains("Another version of Patterns may count a title in another way", Words(Plan().Refusals), StringComparison.Ordinal);
        Assert.Equal(ExportOutcome.Refused, Made(plan).Outcome);
        Assert.False(Directory.Exists(Out));
    }

    /// <summary>At fifty pictures a second a hold of five milliseconds, and a way out as short, fall between two of them: the package names no hold, and is one.</summary>
    [Theory]
    [InlineData(210, 5, 5)]
    [InlineData(205, 10, 0)]
    public void AHoldThatFallsOnNoFrameIsNoHoldAndNoTrouble(int inMs, int holdMs, int outMs)
    {
        (_show.Design.InMs, _show.Design.HoldMs, _show.Design.OutMs) = (inMs, holdMs, outMs);
        Exported();
        var made = PackageCheck.Whole(Good().Folder);
        Assert.Equal((PackageState.Valid, 11, null), (made.State, made.Manifest!.Media.Frames, made.Manifest.Media.Hold));
    }

    [Fact]
    public void AnotherBuildAloneIsANote()
    {
        Exported();
        _show.Maker = "another build";
        var plan = Plan();
        Assert.True(plan.Ready, Words(plan.Refusals));
        Assert.Single(plan.Notes, n => n.Words == "another version of Patterns, or another machine, made these pictures: they go as they are");
        Assert.Equal(ExportOutcome.Done, Made(plan).Outcome);
        // the notes that go along are the set's own
        Assert.Equal(["no tall layout, so 18x32 is drawn in the main one"], PackageCheck.Whole(First).Manifest!.Notes);
    }

    /// <summary>How it plays is asked of the set: its rate, a hold that was its own, some of the people, a still at a frame and one at the moment an export takes.</summary>
    [Fact]
    public void ASetIsWhatItSaysItIsAndNotWhatThePanelStandsOn()
    {
        (_show.HoldMs, _show.Chosen, _show.Name) = (110, [2], "One");
        var set = Exported();
        var media = PackageCheck.Whole(Good(set: set).Folder).Manifest!.Media;
        Assert.Equal((8, new PackageHold(1, 7)), (media.Frames, media.Hold));
        Assert.Equal(["p0002"], media.Outputs.Select(o => o.Person).Distinct());
        foreach (var (at, hold, name) in new[] { ((int?)null, (int?)null, "Still"), (2, null, "Still at"), (null, 3000, "Still held") })
        {
            (_show.Still, _show.At, _show.HoldMs, _show.Name) = (true, at, hold, name);
            var still = PackageCheck.Whole(Good(set: Exported()).Folder);
            Assert.Equal((PackageState.Valid, true, 1), (still.State, still.Manifest!.Media.Still, still.Manifest.Media.Frames));
            Assert.Null(still.Manifest.Media.Rate);
        }
    }

    /// <summary>The list a set was made of is the one it is packaged with; the same people in another order are the same set, in the set's order.</summary>
    [Fact]
    public void TheListTheSetWasMadeOfIsNeeded()
    {
        var sheet = new List<LowerThirdEntry> { new() { Name = "Sam Patel", SheetId = "42", Photo = _show.People[0].Photo }, new() { Name = "Ivy Lee", SheetId = "43", Photo = _show.People[0].Photo } };
        var library = _show.People.ToList();
        _show.People.Clear();
        _show.People.AddRange(sheet);
        Exported();
        Assert.Equal("nobody in the list is id-42, id-43 of the set: choose the list it was made of, or export it again first", Words(Plan(people: library).Refusals));
        var plan = Plan(people: [sheet[1], sheet[0]]);
        Assert.True(plan.Ready, Words(plan.Refusals));
        Assert.Equal(["id-42", "id-42", "id-43", "id-43"], plan.Media!.Outputs.Select(o => o.Person));
        Assert.Equal(ExportOutcome.Done, Made(plan).Outcome);
    }

    [Fact]
    public void WhatCannotBeToldOrGivesANameAwayIsRefused()
    {
        Assert.Contains("is no finished set of titles, or not only one: it is not there", Words(Plan().Refusals), StringComparison.Ordinal);
        Exported();
        var marker = Path.Combine(Set, ExportMarker.Name);
        var whole = File.ReadAllText(marker);
        File.WriteAllText(marker, whole.Replace("\"version\": 2", "\"version\": 1", StringComparison.Ordinal));
        Assert.Equal("'Clean' was made by an older Patterns and does not say what it was made of: export it again first", Words(Plan().Refusals));
        File.WriteAllText(marker, whole);
        File.WriteAllText(Path.Combine(Set, "mine.txt"), "mine");
        Assert.Contains("'mine.txt' is no part of the set", Words(Plan().Refusals), StringComparison.Ordinal);
        File.Delete(Path.Combine(Set, "mine.txt"));
        Assert.True(Plan().Ready);

        _show.Name = "For Alex Morgan";
        Assert.Contains("the name 'For Alex Morgan' holds a person's name", Words(Plan(Exported()).Refusals), StringComparison.Ordinal);
        _show.Name = "Ids";
        _show.People[0].SheetId = "alex-morgan";
        Assert.Contains("id-alex-morgan: their id holds their name", Words(Plan(Exported()).Refusals), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatNoReaderWouldTakeIsRefusedBeforeACopyBegins()
    {
        Exported();
        Assert.Contains("no reader would take a package of this set: 'fonts[0].family'", Words(Plan(family: "Inter\u202E").Refusals), StringComparison.Ordinal);
        Assert.Contains("MB of files do not fit", Words(Plan(disk: new Disk { Free = 1_000_000_000 }).Refusals), StringComparison.Ordinal);
    }

    // ---- while it is copied --------------------------------------------------------------------------------

    [Fact]
    public void APictureThatWasRetouchedIsFoundByWhatIsInIt()
    {
        Exported();
        var picture = ExportDisk.Below(Set, "p0002/18x32/p0002_18x32_00001.png");
        File.WriteAllText(picture, File.ReadAllText(picture).Replace("one", "two", StringComparison.Ordinal));
        var plan = Plan();
        Assert.True(plan.Ready, Words(plan.Refusals));             // the sizes agree, and a plan opens none of them
        var made = Made(plan);
        Assert.Equal(ExportOutcome.Refused, made.Outcome);
        Assert.StartsWith("a picture in 'p0002/18x32' of 'Clean' is not as it was written", made.Words, StringComparison.Ordinal);
        Assert.Empty(Names(Out));
    }

    [Fact]
    public void ASetThatIsMadeAgainInTheMiddleOfTheCopyIsNotMixed()
    {
        Exported();
        var plan = Plan();
        var n = 0;
        var made = Made(plan, before: () =>
        {
            if (++n != 6) return;
            _show.Design.Elements[0].X += 1;
            Exported("two");
        });
        Assert.Equal(ExportOutcome.Refused, made.Outcome);
        Assert.Contains("the set was made again meanwhile", made.Words, StringComparison.Ordinal);
        Assert.Empty(Names(Out));
    }

    /// <summary>The disk took every byte and gave one of them back wrong: the package never has its name.</summary>
    [Theory]
    [InlineData("p0002_32x18_00003.png")]
    [InlineData("titles.json")]
    [InlineData(PackageManifest.Name)]
    public void WhatDoesNotReadBackAsItWasWrittenIsNoPackage(string file)
    {
        Exported();
        var made = Made(Plan(), new Disk { Spoils = file });
        Assert.Equal((ExportOutcome.Failed, "the package did not read back as it was written"), (made.Outcome, made.Why));
        Assert.StartsWith("it does not read back as it was written (", made.Words, StringComparison.Ordinal);
        Assert.EndsWith(": no package is made", made.Words, StringComparison.Ordinal);
        Assert.Empty(Names(Out));
    }

    /// <summary>The program dies, or the disk refuses once, at each thing that is asked of it: there is no folder of the name, or a whole package; and the next making clears what is left.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhereverItEndsThereIsNoFolderOfThatNameOrAWholeOne(bool dies)
    {
        Exported();
        var good = new Disk();
        Assert.Equal(ExportOutcome.Done, Made(Plan(folder: Path.Combine(_dir, "good")), good).Outcome);
        Assert.True(good.Asked.Count > 100, "the disk was hardly asked");
        for (var i = 0; i < good.Asked.Count; i++)
        {
            var made = Made(Plan(), new Disk { RefuseAt = i, Dies = dies });
            var there = Names(Out).Where(n => n[0] != '.').ToList();
            if (there.Count > 0)
            {
                Assert.Equal(["Clean-r001"], there);
                Assert.Equal(PackageState.Valid, PackageCheck.Whole(First).State);
                Assert.Equal(ExportOutcome.Done, made.Outcome);
                Directory.Delete(First, recursive: true);
            }
            else
            {
                Assert.Equal(ExportOutcome.Failed, made.Outcome);
                Assert.Contains("the disk said no", made.Words, StringComparison.Ordinal);
            }
            Good();
            Assert.Equal(["Clean-r001"], Names(Out));
            Directory.Delete(First, recursive: true);
        }
    }

    [Fact]
    public void AFullDiskAndAStopLeaveNothing()
    {
        Exported();
        var full = Made(Plan(), new Disk { RefuseAt = 40, Reason = unchecked((int)0x80070070) });
        Assert.Equal((ExportOutcome.Failed, "the disk is full: no package is made"), (full.Outcome, full.Words));
        Assert.Empty(Names(Out));
        Assert.Contains("do not fit", Made(Plan(), new Disk { Free = 1_000_000_000 }).Words, StringComparison.Ordinal);

        var asked = 0;
        Assert.Equal(ExportOutcome.Done, Made(Plan(folder: Path.Combine(_dir, "good")), before: () => asked++).Outcome);
        foreach (var at in new[] { 1, 10, asked / 2, asked })       // before the first file, in the copy, and at the last byte that is read back
        {
            var n = 0;
            var stopped = Made(Plan(), before: () =>
            {
                if (++n == at) throw new OperationCanceledException();
            });
            Assert.Equal((ExportOutcome.Cancelled, "stopped: no package is made"), (stopped.Outcome, stopped.Words));
            Assert.Empty(Names(Out));
        }
    }

    // ---- its place ------------------------------------------------------------------------------------------

    [Fact]
    public void AReleaseThatIsThereIsNeverReplaced()
    {
        Exported();
        Directory.CreateDirectory(Path.Combine(Out, "clean-r004"));
        Assert.Equal(5, Plan().Release);                             // one folder on Windows, whatever its case
        Assert.Equal("release 4 is there already, in 'clean-r004', and a release is never replaced: the next is 5", Words(Plan(release: 4).Refusals));
        Assert.Equal(("Clean-r012", true), (Plan(release: 12).Name, Plan(release: 12).Ready));
        Assert.Equal("a release is a number from 1 to 99999", Words(Plan(release: 0).Refusals));

        // made by somebody else between the plan and the run, before it begins and while it goes on
        var plan = Plan(release: 6);
        File.WriteAllText(Path.Combine(Out, "CLEAN-r006"), "mine");
        Assert.StartsWith("release 6 is there already", Made(plan).Words, StringComparison.Ordinal);
        plan = Plan(release: 7);
        var n = 0;
        var made = Made(plan, before: () =>
        {
            if (++n == 30) Directory.CreateDirectory(Path.Combine(Out, "clean-r007"));
        });
        Assert.StartsWith("release 7 is there already, in 'clean-r007'", made.Words, StringComparison.Ordinal);
        Assert.Equal(["CLEAN-r006", "clean-r004", "clean-r007"], Names(Out));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Out, "CLEAN-r006")));
    }

    [Fact]
    public void TwoMakersOfOnePackageAreOne()
    {
        Exported();
        PackageResult? second = null;
        var made = Made(Plan(), before: () => second ??= Made(Plan()));
        Assert.Equal((ExportOutcome.Refused, "'Clean-r001' is being made by another program"), (second!.Outcome, second.Words));
        Assert.Equal(ExportOutcome.Done, made.Outcome);
        Assert.Equal(["Clean-r001"], Names(Out));
    }

    [Theory]
    [InlineData("Überblick Öl")]
    [InlineData("العنوان")]
    public void ASetsNameMayBeInAnyScriptAndEveryPathInsideIsPlain(string name)
    {
        _show.Name = name;
        var made = Good(set: Exported());
        Assert.Equal(name + "-r001", Path.GetFileName(made.Folder));
        var check = PackageCheck.Whole(made.Folder);
        Assert.Equal((PackageState.Valid, name), (check.State, check.Manifest!.Called));
        Assert.All(check.Manifest.Files.SelectMany(f => f.Path), c => Assert.InRange(c, ' ', '~'));
        Assert.Equal(name + "-r002", Path.GetFileName(Good(set: Path.Combine(Sets, name)).Folder));
    }

    /// <summary>While it is made its name is longer than it will be: that is the path that has to be opened.</summary>
    [Fact]
    public void TheLongestPathIsOneWindowsOpens()
    {
        Exported();
        const string longest = "/.Clean-r001.part-00000000/media/p0001/32x18/p0001_32x18_00000.png";
        var root = Path.Combine(_dir, "deep");
        string Deep(int length)
        {
            var folder = root;
            while (folder.Length < length) folder = folder + "/" + new string('d', Math.Min(50, Math.Max(1, length - folder.Length - 1)));
            return folder;
        }
        var fits = Deep(ExportNames.LongestPath - longest.Length);
        Assert.Equal(ExportNames.LongestPath - longest.Length, fits.Length);
        Assert.True(Plan(folder: fits).Ready, Words(Plan(folder: fits).Refusals));
        Assert.Equal("the longest path while the package is made would be 260 characters, and Windows opens 259: choose a folder nearer the drive", Words(Plan(folder: fits + "d").Refusals));
    }

    [Fact]
    public void NothingIsMadeInsideAPackageNorAPackageInsideASet()
    {
        Exported();
        var package = Good().Folder;
        var before = Seen(package);
        var link = Path.Combine(_dir, "elsewhere");
        PackageCheckTests.Link(link, Path.Combine(package, "media"));
        foreach (var folder in new[] { package, Path.Combine(package, "media"), Path.Combine(package, "media", "p0002", "32x18"), Path.Combine(package, "new", "deeper"), link, Path.Combine(link, "p0002") })
        {
            // a set called as the folder of the pictures is would have taken their place
            var export = _show.Plan(new ExportRequest { Design = _show.Design, Brand = _show.Brand, People = _show.People, Folder = folder, Name = "media" });
            Assert.True(export.Ready, Words(export.Refusals));
            const string said = "'Clean-r001' is a package, and nothing in a package is ever changed: choose a folder outside it";
            Assert.Equal(said, ExportFolder.Against(export));
            var disk = new Disk();
            Assert.Equal((ExportOutcome.Refused, said), (ExportFolder.Make(export, (_, _) => { }, disk).Outcome, ExportFolder.Make(export, (_, _) => { }, disk).Words));
            Assert.Empty(disk.Asked);
            Assert.Contains(said, Words(Plan(folder: folder).Refusals), StringComparison.Ordinal);
        }
        // the top of the drive has nothing above it to look in
        Assert.Null(ExportDisk.LeadsTo(Path.GetPathRoot(_dir)!));
        Assert.Null(PackagePlace.Against(Path.GetPathRoot(_dir)!));
        Assert.Contains("'Clean' is a set of titles, and a package in it would be taken for a part of it", Words(Plan(folder: Path.Combine(Set, "p0001", "packages")).Refusals), StringComparison.Ordinal);
        // over the package itself
        var over = _show.Plan(new ExportRequest { Design = _show.Design, Brand = _show.Brand, People = _show.People, Folder = Out, Name = "Clean-r001" });
        Assert.Contains("is a package", ExportFolder.Against(over), StringComparison.Ordinal);
        Assert.Equal(before, Seen(package));
        // the folder became one between the plan and the run
        var plan = Plan(folder: Path.Combine(_dir, "later"));
        Directory.CreateDirectory(plan.Folder);
        File.WriteAllText(Path.Combine(plan.Folder, ExportMarker.Name), "{}");
        Assert.Contains("is a set of titles", Made(plan).Words, StringComparison.Ordinal);
        Assert.Equal([ExportMarker.Name], Names(plan.Folder));
    }

    [Fact]
    public void WhatACrashLeftOfThisPackageIsClearedAndNothingElse()
    {
        Exported();
        void Left(string name, params string[] files)
        {
            foreach (var file in files)
            {
                var path = ExportDisk.Below(Path.Combine(Out, name), file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "x");
            }
        }
        string[] made = [PackageManifest.Begin, "media/p0009/32x18/p0009_32x18_00000.png", "media/patterns-export.json", "sheet/sheet-001.png", "desk/pictures/0001.png", "desk/titles.json", "read-me.txt", "Thumbs.db"];
        Left(".Clean-r001.part-0123abcd", made);
        Left(".Clean-r002.part-0123abcd", made);
        Left(".Clean-r001.part-mine", made);
        Left(".Other-r001.part-0123abcd", made);
        Left(".Clean-r001.part-0123abce", [.. made, "desk/notes.txt"]);
        var result = Good();
        Assert.Equal([".Clean-r001.part-0123abce", ".Clean-r001.part-mine", ".Clean-r002.part-0123abcd", ".Other-r001.part-0123abcd", "Clean-r001"], Names(Out));
        Assert.EndsWith("; left as it is, for something in it is not a package's: '.Clean-r001.part-0123abce'", result.Words, StringComparison.Ordinal);
        Assert.Equal(9, Seen(Path.Combine(Out, ".Clean-r001.part-0123abce")).Count(e => e.Value.Length > 0));
    }
}
