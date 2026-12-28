using System.Diagnostics;
using System.Globalization;
using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// A folder is the package its list says when every byte is, and nothing else is there. What is not is named by its file; what the disk
/// did not give is said of the disk and never of the package; and the check itself leaves nothing behind.
/// </summary>
public sealed class PackageCheckTests : IDisposable
{
    private readonly TempFolder _dir = TempRun.Folder("lt-package-check-");

    public void Dispose() => _dir.Dispose();

    private string Pack => Path.Combine(_dir, "clean-r003");

    private string At(string inside) => ExportDisk.Below(Pack, inside);

    private void Put(string inside, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(inside))!);
        File.WriteAllBytes(At(inside), bytes);
    }

    private void Put(string inside, string text) => Put(inside, Encoding.UTF8.GetBytes(text));

    /// <summary>The package of a real set: two people at two sizes, in a sequence with a hold, or a still.</summary>
    private PackageManifest Made(bool still = false)
    {
        var design = new LowerThirdDesign { Name = "Clean", InMs = 40, HoldMs = 40, OutMs = 40 };
        design.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
        var plan = ExportPlan.Of(new ExportRequest
        {
            Design = design,
            Brand = new BrandKit(),
            People = [new LowerThirdEntry { Name = "Zoe Quillfeather", SheetId = "1042" }, new LowerThirdEntry { Name = "Ivy Quillfeather" }],
            Sizes = [new ExportSize(32, 18), new ExportSize(18, 32)],
            Still = still,
            Folder = _dir,
            Name = "Clean",
        }, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), _ => null, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var set = ExportFolder.Make(plan, (files, _) =>
        {
            foreach (var path in plan.Outputs.SelectMany(plan.PicturesOf)) files.Write(path, Encoding.UTF8.GetBytes("a picture " + path));
        });
        Assert.Equal(ExportOutcome.Done, set.Outcome);
        Directory.CreateDirectory(Pack);
        Directory.Move(plan.SetFolder, At("media"));
        Put("sheet/sheet-001.png", "a sheet");
        Put("desk/titles.json", "{}");
        Put("read-me.txt", "read me");
        var hold = still ? null : new PackageHold((int?)plan.Clock.FirstHold, (int?)plan.Clock.FirstOut);
        if (!still) Assert.Equal(new PackageHold(2, 4), hold);
        return Listed(new PackageManifest
        {
            Called = "Clean",
            Release = 3,
            Media = new PackageMedia(still, still ? null : plan.Rate, (int)plan.Frames, hold, plan.Outputs.Select(o => new PackageOutput(o.Person.Folder, o.Size)).ToList()),
            Sheet = new PackageSheet(["sheet/sheet-001.png"], 2, 0),
            Files = [],
        });
    }

    /// <summary>The manifest with every file that is there now, written beside them.</summary>
    private PackageManifest Listed(PackageManifest manifest)
    {
        File.Delete(At(PackageManifest.Name));
        var files = ExportDisk.Walk(Pack).Where(e => !e.IsFolder && e.Path != PackageManifest.Approval).Select(e => new PackageFile(e.Path, e.Size, PackageManifest.HashOf(File.ReadAllBytes(At(e.Path))))).ToList();
        var made = manifest with { Files = files };
        var (bytes, refusal) = made.Write();
        Assert.Null(refusal);
        Put(PackageManifest.Name, bytes);
        return made;
    }

    private void Approve(string? package = null, string by = "A. Producer", string at = "2026-12-24T15:06:55Z", string more = "")
        => Put(PackageManifest.Approval, $"{{ \"kind\": \"patterns package approval\", \"version\": 1, \"package\": \"{package ?? PackageManifest.HashOf(File.ReadAllBytes(At(PackageManifest.Name)))}\", \"by\": \"{by}\", \"at\": \"{at}\"{more} }}");

    /// <summary>The machine's disk to be read from alone, that keeps what was opened and can refuse, or give something else.</summary>
    private sealed class Disk : ExportDisk
    {
        public List<string> Opened { get; } = new();

        public int Asked { get; private set; }

        public int RefuseAt { get; init; } = -1;

        public Func<string, Stream, Stream>? Gives { get; init; }

        private void Ask()
        {
            if (Asked++ == RefuseAt) throw new IOException("the disk said no");
        }

        public override ExportEntry? At(string folder, string inside)
        {
            Ask();
            return base.At(folder, inside);
        }

        public override List<ExportEntry> Look(string folder)
        {
            Ask();
            return base.Look(folder);
        }

        public override Stream Open(string path)
        {
            Ask();
            Opened.Add(Path.GetFileName(path));
            var file = base.Open(path);
            return new Reads(Gives?.Invoke(path, file) ?? file, Ask);
        }

        private static InvalidOperationException Never(string what) => new("a check wrote: " + what);

        public override IDisposable? Lock(string path) => throw Never(path);

        public override void MakeFolder(string path) => throw Never(path);

        protected override void Fill(FileStream file, ReadOnlySpan<byte> bytes) => throw Never(file.Name);

        protected override void Flush(FileStream file) => throw Never(file.Name);

        public override void Rename(string from, string to) => throw Never(to);

        public override void RemoveFile(string path) => throw Never(path);

        public override void RemoveEmptyFolder(string path) => throw Never(path);
    }

    /// <summary>A file each read of which the disk can refuse.</summary>
    private sealed class Reads(Stream file, Action ask, Func<int, int>? after = null) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => file.Length;
        public override long Position { get => file.Position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ask();
            var n = file.Read(buffer, offset, count);
            return n > 0 || after is null ? n : after(count);
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) file.Dispose();
            base.Dispose(disposing);
        }
    }

    private (string Code, string Path)[] Found(PackageState state = PackageState.Differs)
    {
        var whole = PackageCheck.Whole(Pack, disk: new Disk());
        Assert.True(state == whole.State, PackageWords.Of(whole) + string.Concat(whole.Findings));
        Assert.Equal(whole.Findings.Count, whole.Found);
        return whole.Findings.Select(f => (f.Code, f.Path)).ToArray();
    }

    /// <summary>Every byte is read and nothing is written, with a sequence and with a still; the quick look opens the manifest and the approval alone and never says valid.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APackageThatIsAsItsListIsValid(bool still)
    {
        var made = Made(still);
        var before = Directory.GetFileSystemEntries(Pack, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(p => (p, File.GetLastWriteTimeUtc(p))).ToList();
        var (disk, told) = (new Disk(), new List<PackageProgress>());
        var whole = PackageCheck.Whole(Pack, told.Add, disk);
        Assert.True(whole.State == PackageState.Valid, PackageWords.Of(whole));
        Assert.Equal((0, ApprovalStanding.None, PackageManifest.HashOf(File.ReadAllBytes(At(PackageManifest.Name)))), (whole.Found, whole.Standing, whole.Hash));
        Assert.Equal((made.Files.Sum(f => f.Size), whole.Bytes), (whole.BytesRead, whole.BytesRead));
        Assert.Equal(made.Files.Count + 1, disk.Opened.Count);
        Assert.Equal(new PackageProgress(made.Files.Count, made.Files.Count, whole.Bytes, whole.Bytes), told[^1]);
        Assert.Equal(told.Select(p => p.Bytes).Order(), told.Select(p => p.Bytes));
        Assert.StartsWith($"valid: {made.Files.Count} files, every byte read and as listed", PackageWords.Of(whole), StringComparison.Ordinal);

        Approve();
        disk = new Disk();
        var quick = PackageCheck.Quick(Pack, disk);
        Assert.Equal((PackageState.Complete, ApprovalStanding.Unproved, 0L), (quick.State, quick.Standing, quick.BytesRead));
        Assert.Equal([PackageManifest.Name, PackageManifest.Approval], disk.Opened);
        Assert.Contains("No picture was opened", PackageWords.Of(quick), StringComparison.Ordinal);
        File.Delete(At(PackageManifest.Approval));
        Assert.Equal(before, Directory.GetFileSystemEntries(Pack, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(p => (p, File.GetLastWriteTimeUtc(p))).ToList());
    }

    /// <summary>One bit of any file, and that file is named and no other. By names and sizes nobody can see it, and the quick look says so.</summary>
    [Fact]
    public void OneChangedByteNamesItsFile()
    {
        foreach (var file in Made().Files)
        {
            var (bytes, time) = (File.ReadAllBytes(At(file.Path)), File.GetLastWriteTimeUtc(At(file.Path)));
            var other = bytes.ToArray();
            other[^1] ^= 1;
            Put(file.Path, other);
            File.SetLastWriteTimeUtc(At(file.Path), time);
            Assert.Equal([(PackageFinding.Hash, file.Path)], Found());
            Assert.Equal(PackageState.Complete, PackageCheck.Quick(Pack).State);
            Put(file.Path, bytes);
        }
        Assert.Empty(Found(PackageState.Valid));
    }

    /// <summary>Each thing that is not as listed, by name; all of them in one check, and the same for the quick look, but for what only the bytes show.</summary>
    [Fact]
    public void EachThingThatIsNotAsListedIsNamed()
    {
        var made = Made();
        var pictures = made.Files.Where(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Select(f => f.Path).ToList();
        File.Delete(At(pictures[0]));
        Put(pictures[1], "longer than it was before, by some");
        Put("media/p0002/18x32/other.png", "x");
        Directory.CreateDirectory(At("nothing/in it"));
        Put("a\u202eb.txt", "x");
        var listed = new[]
        {
            (PackageFinding.Extra, "a_b.txt"), (PackageFinding.Extra, "media/p0002/18x32/other.png"), (PackageFinding.Extra, "nothing"), (PackageFinding.Extra, "nothing/in it"),
            (PackageFinding.Missing, pictures[0]), (PackageFinding.Size, pictures[1]),
        }.OrderBy(f => f.Item2, StringComparer.Ordinal).ToArray();
        Assert.Equal(listed, Found().OrderBy(f => f.Path, StringComparer.Ordinal));
        var quick = PackageCheck.Quick(Pack);
        Assert.Equal((PackageState.Differs, listed.Length), (quick.State, quick.Found));
        Assert.StartsWith("differs: 6 things are not as listed", PackageWords.Of(quick), StringComparison.Ordinal);

        // and a changed byte is found beside them
        var last = File.ReadAllBytes(At(pictures[^1]));
        last[0] ^= 1;
        Put(pictures[^1], last);
        Assert.Contains((PackageFinding.Hash, pictures[^1]), Found());
        Assert.Equal(listed.Length + 1, Found().Length);
    }

    /// <summary>A link says where to read and not what is there: it is named, whatever it is called and wherever it goes, and nothing behind it is opened.</summary>
    [Fact]
    public void ALinkIsNamedAndNotFollowed()
    {
        var picture = Made().Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path;
        var elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        var theirs = Path.Combine(elsewhere, "the same bytes.png");
        File.WriteAllText(theirs, "a picture");
        Link(At("more"), elsewhere);
        Assert.Equal([(PackageFinding.Link, "more")], Found());

        // Windows asks for a right to make a link to a file, which a runner may not have
        if (OperatingSystem.IsWindows()) return;
        File.Move(At(picture), theirs, overwrite: true);
        File.CreateSymbolicLink(At(picture), theirs);
        File.CreateSymbolicLink(At("Thumbs.db"), theirs);
        var disk = new Disk();
        var whole = PackageCheck.Whole(Pack, disk: disk);
        Assert.Equal(new[] { "Thumbs.db", picture, "more" }.Order(StringComparer.Ordinal).Select(p => (PackageFinding.Link, p)), whole.Findings.Select(f => (f.Code, f.Path)));
        Assert.DoesNotContain(Path.GetFileName(picture), disk.Opened);
        Assert.Empty(whole.OfASystem);

        // the list itself as a link is no list
        File.Move(At(PackageManifest.Name), theirs + ".json");
        File.CreateSymbolicLink(At(PackageManifest.Name), theirs + ".json");
        Assert.Equal([(PackageFinding.Link, PackageManifest.Name)], Found());
    }

    /// <summary>A folder that stands for another. Windows asks for a right to make a symbolic link and for none to make a junction.</summary>
    internal static void Link(string at, string to)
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

    /// <summary>What Windows and a Mac leave behind on a stick is no difference, and is said once.</summary>
    [Fact]
    public void WhatASystemLeavesIsNoDifference()
    {
        Made();
        foreach (var name in new[] { "Thumbs.db", "media/thumbs.db", "desktop.ini", ".DS_Store", "media/.DS_Store", "._read-me.txt" }) Put(name, "x");
        var whole = PackageCheck.Whole(Pack);
        Assert.Equal((PackageState.Valid, 4), (whole.State, whole.OfASystem.Count));
        Assert.Contains("left there by a system, and no difference: ", PackageWords.Of(whole), StringComparison.Ordinal);
        Directory.CreateDirectory(At("._folder"));
        Assert.Equal([(PackageFinding.Extra, "._folder")], Found());
    }

    [Fact]
    public void TwentyAreNamedAndTheRestAreCounted()
    {
        Made();
        for (var n = 0; n <= PackageCheck.Named; n++) Put(string.Create(CultureInfo.InvariantCulture, $"more-{n:D2}.txt"), "x");
        foreach (var c in new[] { PackageCheck.Quick(Pack), PackageCheck.Whole(Pack) })
        {
            Assert.Equal((PackageState.Differs, 20, 21), (c.State, c.Findings.Count, c.Found));
            var words = PackageWords.Findings(c);
            Assert.Equal((21, "1 more"), (words.Count, words[^1]));
        }
    }

    /// <summary>A file that grows or is written again while it is read is not the one that was listed, whatever its bytes were.</summary>
    [Fact]
    public void AFileThatDoesNotHoldStillIsNamed()
    {
        var picture = Made().Files.Last(f => f.Path.EndsWith("00001.png", StringComparison.Ordinal)).Path;
        bool Is(string path) => path == At(picture);
        var longer = PackageCheck.Whole(Pack, disk: new Disk { Gives = (path, file) => Is(path) ? new Reads(file, () => { }, _ => 1) : file });
        Assert.Equal((PackageState.Differs, PackageFinding.Moved, picture), (longer.State, longer.Findings.Single().Code, longer.Findings.Single().Path));
        var again = PackageCheck.Whole(Pack, disk: new Disk { Gives = (path, file) =>
        {
            if (Is(path)) File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return file;
        } });
        Assert.Equal((PackageState.Differs, PackageFinding.Moved, picture), (again.State, again.Findings.Single().Code, again.Findings.Single().Path));
        Assert.Equal(PackageState.Valid, PackageCheck.Whole(Pack).State);
    }

    /// <summary>A file that comes, goes or changes once the reading is past it is no part of what was read. What a system leaves, and an approval, are no difference then either.</summary>
    [Fact]
    public void WhatHappensWhileTheFilesAreReadIsNamed()
    {
        var made = Made();
        var first = made.Files.First(f => f.Path.EndsWith("00000.png", StringComparison.Ordinal));
        var bytes = File.ReadAllBytes(At(first.Path));
        (string, string)[] After(Action does)
        {
            var done = false;
            var c = PackageCheck.Whole(Pack, p =>
            {
                if (done || p.Files != made.Files.Count || p.Bytes != p.OfBytes) return;
                done = true;
                does();
            });
            Assert.Equal(c.Found == 0 ? PackageState.Valid : PackageState.Differs, c.State);
            Assert.All(c.Findings, f => Assert.Contains("while the files were read", f.Words, StringComparison.Ordinal));
            return c.Findings.Select(f => (f.Code, f.Path)).ToArray();
        }
        Assert.Equal([(PackageFinding.Extra, "stray.txt")], After(() => Put("stray.txt", "x")));
        File.Delete(At("stray.txt"));
        Assert.Equal([(PackageFinding.Moved, first.Path)], After(() =>
        {
            Put(first.Path, [.. bytes[..^1], (byte)(bytes[^1] ^ 1)]);
            File.SetLastWriteTimeUtc(At(first.Path), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }));
        Put(first.Path, bytes);
        Assert.Equal([(PackageFinding.Moved, PackageManifest.Name), (PackageFinding.Missing, first.Path)], After(() =>
        {
            File.Delete(At(first.Path));
            File.AppendAllText(At(PackageManifest.Name), "\n");
        }).OrderByDescending(f => f.Item1, StringComparer.Ordinal));
        Put(first.Path, bytes);
        Listed(made);
        Assert.Empty(After(() =>
        {
            Put("media/Thumbs.db", "x");
            Approve();
        }));
    }

    /// <summary>A disk that does not answer says nothing of the package: wherever it stops, the check says which file and what the system said, and never that the package differs.</summary>
    [Fact]
    public void ADiskThatFailsIsNoDifference()
    {
        Made();
        Approve();
        var all = new Disk();
        PackageCheck.Whole(Pack, disk: all);
        Assert.InRange(all.Asked, 40, 2000);
        for (var n = 0; n < all.Asked; n++)
        {
            var c = PackageCheck.Whole(Pack, disk: new Disk { RefuseAt = n });
            Assert.True(c.State == PackageState.Unread && c.Unread.Contains("the disk said no", StringComparison.Ordinal) && c.Found == 0 && c.Standing != ApprovalStanding.Approved, $"at {n}: {c.State} {c.Unread} {c.Standing}");
        }
        Assert.Equal(PackageState.Unread, PackageCheck.Whole(Path.Combine(_dir, "nobody")).State);
        Assert.Equal(PackageState.Unread, PackageCheck.Quick(At("read-me.txt")).State);
    }

    /// <summary>A stop is heard inside one large file, not at its end.</summary>
    [Fact]
    public void AStopIsHeardInsideAFile()
    {
        var made = Made();
        Put("desk/pictures/0001.png", new byte[5 * 1024 * 1024]);
        Listed(made);
        using var stop = new CancellationTokenSource();
        var read = 0L;
        var c = PackageCheck.Whole(Pack, p =>
        {
            read = p.Bytes;
            if (p.Bytes > 1_500_000) stop.Cancel();
        }, stop: stop.Token);
        Assert.Equal((PackageState.Stopped, 0, ApprovalStanding.None), (c.State, c.Found, c.Standing));
        Assert.InRange(read, 1_500_000, 3_500_000);
        using var before = new CancellationTokenSource();
        before.Cancel();
        Assert.Equal(PackageState.Stopped, PackageCheck.Whole(Pack, stop: before.Token).State);
    }

    /// <summary>Half a copy is not a package that differs: with the begin file there, or no list yet, it is unfinished.</summary>
    [Fact]
    public void WhatIsStillArrivingIsUnfinished()
    {
        Made();
        Put(PackageManifest.Begin, "");
        Assert.Equal(PackageState.Unfinished, PackageCheck.Whole(Pack).State);
        File.Delete(At(PackageManifest.Begin));
        File.Delete(At(PackageManifest.Name));
        var c = PackageCheck.Quick(Pack);
        Assert.Equal((PackageState.Unfinished, PackageRefusal.NoManifest), (c.State, c.Refusal?.Code));
    }

    /// <summary>A list that cannot be trusted is refused with the reader's own code, and no file it speaks of is opened. One that is too long is not read.</summary>
    [Fact]
    public void AListThatCannotBeTrustedIsRefused()
    {
        Made();
        var good = File.ReadAllText(At(PackageManifest.Name));
        Assert.Contains("_00001.png", good, StringComparison.Ordinal);
        foreach (var (from, to, code) in new[] { ("\"version\": 1", "\"version\": 2", PackageRefusal.Newer), ("read-me.txt", "../read-me.txt", PackageRefusal.Path), ("_00001.png", "_00009.png", PackageRefusal.Disagrees), ("}", "", PackageRefusal.NotJson) })
        {
            Put(PackageManifest.Name, good.Replace(from, to, StringComparison.Ordinal));
            var disk = new Disk();
            var c = PackageCheck.Whole(Pack, disk: disk);
            Assert.Equal((PackageState.Refused, code), (c.State, c.Refusal?.Code));
            Assert.Equal(PackageManifest.HashOf(File.ReadAllBytes(At(PackageManifest.Name))), c.Hash);
            Assert.Equal([PackageManifest.Name], disk.Opened);
            Assert.StartsWith("refused: ", PackageWords.Of(c), StringComparison.Ordinal);
        }
        using (var file = File.OpenWrite(At(PackageManifest.Name))) file.SetLength(PackageLimits.Manifest + 1L);
        var none = new Disk();
        Assert.Equal(PackageRefusal.TooLong, PackageCheck.Whole(Pack, disk: none).Refusal?.Code);
        Assert.Empty(none.Opened);
    }

    /// <summary>
    /// A program plays by the set's own list and a person reads the manifest: where one of the two was changed, and both are listed with the
    /// bytes they have, the package says two things and is refused.
    /// </summary>
    [Fact]
    public void TheManifestAndTheSetsOwnListSayTheSame()
    {
        var made = Made();
        var list = File.ReadAllText(At(PackageMedia.List));
        var last = made.Files.Last(f => f.Path.EndsWith(".png", StringComparison.Ordinal) && f.Path.StartsWith("media/", StringComparison.Ordinal)).Path["media/".Length..];
        foreach (var (at, from, to) in new[]
        {
            ("media.rate", "\"rate\": \"50\"", "\"rate\": \"60\""),
            ("media.frames", "\"frames\": 6", "\"frames\": 5"),
            ("media.hold", "\"firstHoldFrame\": 2", "\"firstHoldFrame\": 3"),
            ("media.hold", "\"firstOutFrame\": 4", "\"firstOutFrame\": null"),
            ("media.as", "\"as\": \"sequence\"", "\"as\": \"still\""),
            ("media.outputs", "    \"32x18\",\n    \"18x32\"\n", "    \"18x32\",\n    \"32x18\"\n"),
            ("media.outputs", "    \"p0002\"\n", "    \"p0003\"\n"),
            ("files", $"\"{last}\": ", $"\"{last}\": 1"),
            ("media.list", "\"version\": 2", "\"version\": 1"),
            ("media.list", "\"version\": 2", "\"version\": 3"),
            ("media.list", "\"rate\": \"50\"", "\"rate\": \"60\", \"rate\": \"50\""),
            ("media.list", "\"rate\": \"50\"", "\"rate\": 50"),
            ("media.list", "{", ""),
        })
        {
            var first = list.IndexOf(from, StringComparison.Ordinal);
            Assert.True(first >= 0, $"{from} is not in {list}");
            Put(PackageMedia.List, string.Concat(list.AsSpan(0, first), to, list.AsSpan(first + from.Length)));
            Listed(made);
            var c = PackageCheck.Whole(Pack);
            Assert.Equal((to, PackageState.Refused, PackageRefusal.Disagrees, at), (to, c.State, c.Refusal?.Code, c.Refusal?.At));
            // no file but the set's own list is opened by the quick look, so it cannot tell, and says that no picture was opened
            Assert.Equal(PackageState.Complete, PackageCheck.Quick(Pack).State);
        }
        Put(PackageMedia.List, list);
        Listed(made);
        Assert.Equal(PackageState.Valid, PackageCheck.Whole(Pack).State);
        // a file in the set's folder that its own list does not have
        Put("media/more.txt", "x");
        Listed(made);
        Assert.Equal("files", PackageCheck.Whole(Pack).Refusal?.At);
    }

    /// <summary>
    /// A list as an export writes it, with <paramref name="outputs"/> outputs of one person and <paramref name="junk"/> fields nobody asks for,
    /// among the people it was made of or in a field of their own.
    /// </summary>
    private static byte[] StrangersList(int outputs, int junk, bool amongPeople)
    {
        var h = new string('a', 64);
        var (rows, files, sizes) = (new StringBuilder(), new StringBuilder(), Enumerable.Range(0, outputs).Select(n => new ExportSize(1000 + n % 1000, 1000 + n / 1000)).ToList());
        foreach (var size in sizes)
        {
            rows.Append(CultureInfo.InvariantCulture, $"\"p0001/{size}\":{{\"fingerprint\":\"{new ExportParts(h, h, h, h, h, h, h).Fingerprint(size)}\",\"fonts\":\"{h}\",\"files\":\"{h}\"}},");
            files.Append(CultureInfo.InvariantCulture, $"\"p0001/{size}/a.png\":1,");
        }
        var more = string.Concat(Enumerable.Range(0, junk).Select(n => string.Create(CultureInfo.InvariantCulture, $",\"{n:x8}\":0")));
        return Encoding.UTF8.GetBytes($"{{\"kind\":\"patterns lower thirds\",\"version\":2,\"as\":\"still\",\"rate\":\"50\",\"frames\":1,\"sizes\":[],\"people\":[],\"notes\":[],\"sheet\":\"{h}\",\"more\":{{\"a\":0{(amongPeople ? "" : more)}}},"
            + $"\"made\":{{\"designs\":{{\"wide\":\"{h}\",\"square\":\"{h}\",\"tall\":\"{h}\"}},\"brand\":\"{h}\",\"frames\":\"{h}\",\"maker\":\"{h}\",\"people\":{{\"p0001\":{{\"words\":\"{h}\",\"pictures\":\"{h}\"}}{(amongPeople ? more : "")}}}}},"
            + $"\"outputs\":{{{rows.ToString().TrimEnd(',')}}},\"files\":{{{files}\"people.csv\":1}}}}");
    }

    /// <summary>What a list costs goes by its length. One with many outputs and as many people nobody asked for costs no more than one with the same words elsewhere, and a stop is heard on the way.</summary>
    [Fact]
    public void AStrangersListCostsWhatItsLengthDoes()
    {
        static TimeSpan Time(byte[] list)
        {
            var best = TimeSpan.MaxValue;
            for (var n = 0; n < 3; n++)
            {
                var watch = Stopwatch.StartNew();
                Assert.Equal(3000, ExportMarker.Told(list)!.Record.Outputs.Count);
                best = watch.Elapsed < best ? watch.Elapsed : best;
            }
            return best;
        }
        var (among, beside) = (Time(StrangersList(3000, 200_000, amongPeople: true)), Time(StrangersList(3000, 200_000, amongPeople: false)));
        Assert.True(among < beside * 4 + TimeSpan.FromMilliseconds(200), $"{among.TotalMilliseconds:F0} ms with the people among them, {beside.TotalMilliseconds:F0} ms without");

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => ExportMarker.Told(StrangersList(1, 0, amongPeople: false), stop: stop.Token));
    }

    /// <summary>A list that is longer than one of so many files can be is not opened, and one that has more words is refused before any of it is kept: a megabyte of brackets is many megabytes of memory.</summary>
    [Fact]
    public void AListOfMoreWordsThanItsFilesIsRefusedBeforeItIsKept()
    {
        var made = Made();
        var most = PackageLimits.ListBytes(made.Files.Count);
        byte[] Brackets(long length) => Encoding.ASCII.GetBytes("{\"a\":[" + string.Concat(Enumerable.Repeat("[],", (int)((length - 9) / 3))) + "0]}");
        void Refused(byte[] list, bool opened)
        {
            Put(PackageMedia.List, list);
            Listed(made);
            var disk = new Disk();
            var before = GC.GetAllocatedBytesForCurrentThread();
            var c = PackageCheck.Whole(Pack, disk: disk);
            var kept = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal((PackageState.Refused, "media.list", opened), (c.State, c.Refusal?.At, disk.Opened.Contains("patterns-export.json")));
            Assert.True(kept < most + 2 * 1024 * 1024, $"{kept} bytes for a list of {list.Length}");
        }
        Refused(Brackets(most + 100), opened: false);
        Refused(Brackets(most), opened: true);
        // every list of ours has room: a person, an output and a file each, by the longest words there are
        Assert.True(PackageLimits.ListTokens(PackageLimits.Files) >= 19L * PackageLimits.Files && PackageLimits.ListBytes(PackageLimits.Files) == PackageLimits.Manifest);
        Assert.Equal((10_000L + 20 * 7, 1024L * 1024 + 1024 * 7), (PackageLimits.ListTokens(7), PackageLimits.ListBytes(7)));
    }

    /// <summary>An approval is good for the package it names, once every byte of that was read and agrees, and for nothing else.</summary>
    [Fact]
    public void AnApprovalIsOfTheseExactFiles()
    {
        var made = Made();
        Approve(more: ", \"note\": 1");
        var c = PackageCheck.Whole(Pack);
        Assert.Equal((PackageState.Valid, ApprovalStanding.Approved, "A. Producer"), (c.State, c.Standing, c.Approval?.By));
        Assert.Equal("approved by A. Producer, 2026-12-24 15:06 UTC", PackageWords.OfApproval(c));
        Assert.Equal("an approval is there; the bytes were not checked", PackageWords.OfApproval(PackageCheck.Quick(Pack)));

        // a changed picture, with the manifest and the approval as they were
        var picture = made.Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path;
        var bytes = File.ReadAllBytes(At(picture));
        Put(picture, [.. bytes[..^1], (byte)(bytes[^1] ^ 1)]);
        c = PackageCheck.Whole(Pack);
        Assert.Equal((PackageState.Differs, ApprovalStanding.Unproved), (c.State, c.Standing));
        Assert.StartsWith("not approved", PackageWords.OfApproval(c), StringComparison.Ordinal);
        Put(picture, bytes);

        // a changed manifest, whatever is in it
        Listed(made with { Release = 4 });
        c = PackageCheck.Whole(Pack);
        Assert.Equal((PackageState.Valid, ApprovalStanding.ForAnother), (c.State, c.Standing));

        foreach (var broken in new Action[]
        {
            () => Approve(by: ""), () => Approve(by: new string('a', 81)), () => Approve(by: "a\u202eb"), () => Approve(by: "a\\nb"), () => Approve(at: "2026-12-24T15:06:55+01:00"), () => Approve(at: "2026-13-24T15:06:55Z"),
            () => Approve(package: "sha256:12"), () => Approve(more: ", \"by\": \"B\""), () => Approve(more: ", \"more\": \"" + new string('x', 4096) + "\""), () => Put(PackageManifest.Approval, "{ \"kind\": \"patterns pack"), () => Put(PackageManifest.Approval, ""),
        })
        {
            broken();
            c = PackageCheck.Whole(Pack);
            Assert.Equal((PackageState.Valid, ApprovalStanding.Unreadable, null), (c.State, c.Standing, c.Approval));
        }
        Approve(by: new string('a', 80));
        Assert.Equal(ApprovalStanding.Approved, PackageCheck.Whole(Pack).Standing);
    }

    // ---- given at the desk ---------------------------------------------------------------------------------------

    private static readonly DateTime Now = new DateTime(2026, 12, 24, 15, 6, 55, DateTimeKind.Utc).AddMilliseconds(987);

    private byte[]? Approval => File.Exists(At(PackageManifest.Approval)) ? File.ReadAllBytes(At(PackageManifest.Approval)) : null;

    /// <summary>One form, one time, and what this Patterns reads: it goes with the package wherever that is copied, and one byte of a picture ends it.</summary>
    [Fact]
    public void AnApprovalIsGivenOnceAndGoesWithThePackage()
    {
        var made = Made();
        var seen = PackageCheck.Whole(Pack);
        var given = PackageApproval.Give(Pack, seen, "  A. \"Producer\" ", () => Now);
        Assert.Equal("", given.Why);
        Assert.Equal((ApprovalStanding.Approved, PackageState.Valid, new PackageApproval(seen.Hash, "A. \"Producer\"", Now.AddMilliseconds(-987))), (given.Check!.Standing, given.Check.State, given.Check.Approval));
        var bytes = Approval!;
        Assert.Equal($"{{\n  \"kind\": \"patterns package approval\",\n  \"version\": 1,\n  \"package\": \"{seen.Hash}\",\n  \"by\": \"A. \\\"Producer\\\"\",\n  \"at\": \"2026-12-24T15:06:55Z\"\n}}\n", Encoding.UTF8.GetString(bytes));
        Assert.Equal(given.Check.Approval, PackageCheck.Whole(Pack).Approval);

        // what is there is not written over, by the check from before it and by one that knows of it
        foreach (var check in new[] { seen, PackageCheck.Whole(Pack) })
        {
            var again = PackageApproval.Give(Pack, check, "Somebody Else", () => Now);
            Assert.Equal((null, "it has an approval already, and none is written over"), (again.Check, again.Why));
        }
        Assert.Equal(bytes, Approval);

        var stick = Path.Combine(_dir, "stick", "another name");
        foreach (var e in ExportDisk.Walk(Pack).Where(e => !e.IsFolder))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ExportDisk.Below(stick, e.Path))!);
            File.Copy(At(e.Path), ExportDisk.Below(stick, e.Path));
        }
        Assert.Equal(ApprovalStanding.Approved, PackageCheck.Whole(stick).Standing);
        var picture = ExportDisk.Below(stick, made.Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path);
        var pixels = File.ReadAllBytes(picture);
        pixels[^1] ^= 1;
        File.WriteAllBytes(picture, pixels);
        Assert.Equal((PackageState.Differs, ApprovalStanding.Unproved), (PackageCheck.Whole(stick).State, PackageCheck.Whole(stick).Standing));
    }

    /// <summary>Nobody approves what was not read to its last byte, nor what is another package or another folder's files by the time they press.</summary>
    [Fact]
    public void AnApprovalIsRefusedForAnythingButWhatWasReadWhole()
    {
        var made = Made();
        var seen = PackageCheck.Whole(Pack);
        void No(string why, PackageChecked? check, string by = "A. Producer")
        {
            var no = PackageApproval.Give(Pack, check, by, () => Now);
            Assert.Null(no.Check);
            Assert.Contains(why, no.Why, StringComparison.Ordinal);
            Assert.Null(Approval);
        }
        No("check the package first, every byte of it", null);
        No("check the package first, every byte of it", PackageCheck.Quick(Pack));
        No("check the package first, every byte of it", seen with { State = PackageState.Differs });
        foreach (var blank in new[] { "", "  " }) No("type your name to approve", seen, blank);
        No("at most 80 characters", seen, new string('a', 81));
        foreach (var odd in new[] { "a\u202eb", "a\nb", "a\ud83d" }) No("a mark in it", seen, odd);

        var manifest = File.ReadAllBytes(At(PackageManifest.Name));
        Put(PackageManifest.Name, [.. manifest, (byte)'\n']);
        No("it is another package than the one that was checked", seen);
        File.Delete(At(PackageManifest.Name));
        No("it is another package than the one that was checked", seen);
        Put(PackageManifest.Name, manifest);

        var picture = made.Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path;
        var pixels = File.ReadAllBytes(At(picture));
        Put(picture, [.. pixels, 1]);
        No("its files are not as listed any more", seen);
        File.Delete(At(picture));
        No("its files are not as listed any more", seen);
        Put(picture, pixels);
        Put("more.txt", "one more");
        No("its files are not as listed any more", seen);
        File.Delete(At("more.txt"));

        Approve(package: "sha256:" + new string('0', 64));
        var other = Approval;
        Assert.Contains("an approval of another package is there, and none is written over", PackageApproval.Give(Pack, seen, "A. Producer", () => Now).Why, StringComparison.Ordinal);
        Assert.Equal(other, Approval);
        Put(PackageManifest.Approval, "{ \"kind\": \"patterns pack");
        Assert.Contains("Delete that file by hand", PackageApproval.Give(Pack, seen, "A. Producer", () => Now).Why, StringComparison.Ordinal);
        File.Delete(At(PackageManifest.Approval));

        // other bytes of the same length and the same time, since they were read: only reading them shows it
        var time = File.GetLastWriteTimeUtc(At(picture));
        Put(picture, [.. pixels[..^1], (byte)(pixels[^1] ^ 1)]);
        File.SetLastWriteTimeUtc(At(picture), time);
        No("its files are not as listed any more", seen);
        Put(picture, pixels);

        // what the desk then says of it was read by the press itself; a stop in the middle writes nothing
        using var stop = new CancellationTokenSource();
        Assert.Equal("not approved: it was stopped", PackageApproval.Give(Pack, seen, "A. Producer", () => Now, progress: _ => stop.Cancel(), stop: stop.Token).Why);
        Assert.Null(Approval);
        Assert.Equal(seen.BytesRead, PackageApproval.Give(Pack, seen with { BytesRead = 0 }, "A. Producer", () => Now).Check?.BytesRead);
    }

    /// <summary>The machine's disk, on which something happens as a folder is looked at for the nth time, or as a file is opened.</summary>
    private sealed class Turns(int look, Action does) : ExportDisk
    {
        private int _looks;

        public string Opens { get; init; } = "";

        public override List<ExportEntry> Look(string folder)
        {
            if (++_looks == look) does();
            return base.Look(folder);
        }

        public override Stream Open(string path)
        {
            if (Opens.Length > 0 && path.EndsWith(Opens, StringComparison.Ordinal)) does();
            return base.Open(path);
        }
    }

    /// <summary>
    /// An approval that is taken away, comes or is given to another package while the files are read is no difference between the package and its list; what is said
    /// of it is how it stands at the end.
    /// </summary>
    [Fact]
    public void AnApprovalIsAsItStandsAtTheEnd()
    {
        Made();
        var at = At(PackageManifest.Approval);
        PackageChecked While(Action does) => PackageCheck.Whole(Pack, disk: new Turns(2, does));
        void Stands(ApprovalStanding standing, PackageChecked c)
        {
            Assert.Equal((PackageState.Valid, 0, standing), (c.State, c.Found, c.Standing));
            Assert.Empty(c.Findings);
            Assert.Equal(standing is ApprovalStanding.Approved or ApprovalStanding.ForAnother, c.Approval is not null);
        }
        Approve();
        Stands(ApprovalStanding.None, While(() => File.Delete(at)));
        Stands(ApprovalStanding.Approved, While(() => Approve()));
        Stands(ApprovalStanding.ForAnother, While(() => Approve(package: "sha256:" + new string('0', 64))));
        Stands(ApprovalStanding.Unreadable, While(() => Put(PackageManifest.Approval, "{")));
    }

    /// <summary>A stop is heard as the folder is looked at for the last time and while each thing in it is asked for; nothing is written after it, and nothing while whoever is told how far it is holds it.</summary>
    [Fact]
    public void AStopIsHeardUpToTheWrite()
    {
        Made();
        var seen = PackageCheck.Whole(Pack);
        using (var stop = new CancellationTokenSource())
        {
            Assert.Equal(PackageState.Stopped, PackageCheck.Whole(Pack, disk: new Turns(2, stop.Cancel), stop: stop.Token).State);
        }
        using (var stop = new CancellationTokenSource())
        {
            // the quick look, and the two of the whole one
            var no = PackageApproval.Give(Pack, seen, "A. Producer", () => Now, new Turns(3, stop.Cancel), stop: stop.Token);
            Assert.Equal((null, "not approved: it was stopped", true), (no.Check, no.Why, no.Stopped));
            Assert.Null(Approval);
        }
        var (last, after) = (false, 0);
        PackageCheck.Whole(Pack, _ => after += last ? 1 : 0, new Turns(2, () => last = true));
        Assert.True(after > seen.Manifest!.Files.Count, $"told {after} times after the last look");

        // the time is asked for as the name is written, when every byte was read
        var read = 0L;
        var given = PackageApproval.Give(Pack, seen, "A. Producer", () => Now.AddSeconds(read == seen.Bytes ? 60 : 0), progress: p => read = p.Bytes);
        Assert.Equal(Now.AddSeconds(60).AddMilliseconds(-987), given.Check!.Approval!.At);
    }

    /// <summary>An approval that is stopped after it found a file that is another says so: "stopped" alone would leave the package as valid as the check before it said.</summary>
    [Fact]
    public void AStoppedApprovalKeepsWhatItFound()
    {
        var made = Made();
        var seen = PackageCheck.Whole(Pack);
        var picture = At(made.Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path);
        var bytes = File.ReadAllBytes(picture);
        bytes[^1] ^= 1;
        File.WriteAllBytes(picture, bytes);
        using var stop = new CancellationTokenSource();
        var no = PackageApproval.Give(Pack, seen, "A. Producer", () => Now, new Turns(3, stop.Cancel), stop: stop.Token);
        Assert.Equal((null, "not approved: its files are not as listed any more. Check it again", false), (no.Check, no.Why, no.Stopped));
        Assert.Null(Approval);
    }

    /// <summary>Whoever is told how far it is may hold it there for as long as a show is on: nobody is told after the disk was asked for the last time, or what is said would be of a folder as it was before that.</summary>
    [Fact]
    public void NobodyIsToldAfterTheLastLook()
    {
        Made();
        var disk = new Disk();
        var asked = 0;
        Assert.Equal(PackageState.Valid, PackageCheck.Whole(Pack, _ => asked = disk.Asked, disk).State);
        Assert.InRange(asked, 1, disk.Asked - 1);
    }

    /// <summary>Of an approval whose package was not read to its end nobody says that the files were found to be others.</summary>
    [Fact]
    public void AnApprovalOfFilesThatWereNotReadSaysNothingOfThem()
    {
        var made = Made();
        Approve();
        var picture = made.Files.First(f => f.Path.EndsWith(".png", StringComparison.Ordinal)).Path;
        const string unread = "not approved: an approval of this list is there, and the files were not all read";
        using var stop = new CancellationTokenSource();
        var stopped = PackageCheck.Whole(Pack, disk: new Turns(0, stop.Cancel) { Opens = Path.GetFileName(picture) }, stop: stop.Token);
        Assert.Equal((PackageState.Stopped, ApprovalStanding.Unproved, unread), (stopped.State, stopped.Standing, PackageWords.OfApproval(stopped)));
        var broken = PackageCheck.Whole(Pack, disk: new Turns(0, () => throw new IOException("no")) { Opens = Path.GetFileName(picture) });
        Assert.Equal((PackageState.Unread, unread), (broken.State, PackageWords.OfApproval(broken)));
        Put("more.txt", "x");
        Assert.Equal("not approved: an approval of this list is there, and the files were not found as listed", PackageWords.OfApproval(PackageCheck.Whole(Pack)));
    }

    /// <summary>The machine's disk, that refuses to take a file: before a byte of it, or with half of it there.</summary>
    private sealed class Refuses(Exception why, bool half = false) : ExportDisk
    {
        protected override void Fill(FileStream file, ReadOnlySpan<byte> bytes)
        {
            if (half) base.Fill(file, bytes[..(bytes.Length / 2)]);
            else
            {
                // Windows takes no file away that somebody has open
                file.Dispose();
                File.Delete(file.Name);
            }
            throw why;
        }
    }

    /// <summary>A folder that takes nothing says so, and an approval half written is said to be one that nobody can read.</summary>
    [Fact]
    public void ADiskThatTakesNoApprovalIsSaidAndNothingIsApproved()
    {
        Made();
        var seen = PackageCheck.Whole(Pack);
        foreach (var (why, words) in new (Exception, string)[]
        {
            (new UnauthorizedAccessException("no"), "nothing may be written in this folder"),
            (new IOException("no", unchecked((int)0x80070070)), "the disk is full"),
            (new IOException("no"), "the disk did not take the file"),
        })
        {
            var no = PackageApproval.Give(Pack, seen, "A. Producer", () => Now, new Refuses(why));
            Assert.Equal((null, "not approved: " + words, null), (no.Check, no.Why, Approval));
        }
        var half = PackageApproval.Give(Pack, seen, "A. Producer", () => Now, new Refuses(new IOException("no"), half: true));
        Assert.Null(half.Check);
        Assert.EndsWith($"Delete '{PackageManifest.Approval}' by hand to approve again", half.Why, StringComparison.Ordinal);
        Assert.Equal((PackageState.Valid, ApprovalStanding.Unreadable), (PackageCheck.Whole(Pack).State, PackageCheck.Whole(Pack).Standing));
        File.Delete(At(PackageManifest.Approval));
        Assert.StartsWith("not approved: the disk did not give", PackageApproval.Give(Path.Combine(_dir, "none"), seen, "A. Producer", () => Now).Why, StringComparison.Ordinal);
    }

    /// <summary>What is kept of a check names nobody: not a person, not who approved, not a path, and not a name this show knows to be somebody's.</summary>
    [Fact]
    public void WhatIsKeptOfACheckNamesNobody()
    {
        var made = Made();
        Approve(by: "Zoe Quillfeather");
        var c = PackageCheck.Whole(Pack);
        Assert.Equal(("Clean-r003", "a package named after a person"), (PackageWords.Target(c, ["Zoe Quillfeather"]), PackageWords.Target(c, ["Zoe Quillfeather", "clean"])));
        Assert.Equal($"valid, 2 people, {made.Files.Count} files, every byte read, approved, {PackageManifest.Short(c.Hash)}", PackageWords.Checked(c));
        Assert.Equal($"complete, 2 people, {made.Files.Count} files by name and size, no byte read, an approval is there, {PackageManifest.Short(c.Hash)}", PackageWords.Checked(PackageCheck.Quick(Pack)));

        Put("Zoe Quillfeather.txt", "a note");
        Assert.Equal($"differs in 1 thing, {PackageManifest.Short(c.Hash)}", PackageWords.Checked(PackageCheck.Whole(Pack)));
        Put(PackageManifest.Name, "{ \"name\": \"Zoe Quillfeather\" }");
        c = PackageCheck.Whole(Pack);
        Assert.Equal(("a package", $"refused, other-kind, {PackageManifest.Short(c.Hash)}"), (PackageWords.Target(c, []), PackageWords.Checked(c)));
        c = PackageCheck.Whole(Path.Combine(_dir, "Zoe Quillfeather"));
        Assert.Equal(("a package", "not read: the disk did not answer"), (PackageWords.Target(c, []), PackageWords.Checked(c)));
    }
}
