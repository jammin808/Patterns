using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Export;
using Patterns.Tests;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace Patterns.Core.Tests;

/// <summary>
/// The tool as somebody runs it: a process of its own with no display, its exit code, its words and what it leaves on the
/// disk.
/// </summary>
public sealed class LowerThirdToolTests : IDisposable
{
    private const string Typed = "s3cret-in-the-wrong-place";

    private readonly ITestOutputHelper _out;
    private readonly TempFolder _dir = TempRun.Folder("lt-tool-");

    public LowerThirdToolTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => _dir.Dispose();

    private string Out => Path.Combine(_dir, "out");

    private string Set => Path.Combine(Out, "Clean");

    private static string Dll() => typeof(LowerThirdToolTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "PatternsLowerThirds").Value!;

    /// <summary>The dotnet host this test run is on (the CLI names it to its children), else the one on the path.</summary>
    private static string DotnetHost() => Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet";

    private static Process Started(params string[] args)
    {
        var dll = Dll();
        Assert.True(File.Exists(dll), $"the tool was not built where this build says it is: {dll}");
        var start = new ProcessStartInfo(DotnetHost()) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = new UTF8Encoding(false) };
        start.ArgumentList.Add(dll);
        foreach (var a in args) start.ArgumentList.Add(a);
        // nothing here needs a screen: no desk's display is lent to it
        start.Environment.Remove("DISPLAY");
        start.Environment.Remove("WAYLAND_DISPLAY");
        return Process.Start(start)!;
    }

    private sealed record Ended(int Code, string Words, string Warned)
    {
        public string Last => Words.TrimEnd('\n').Split('\n')[^1];
    }

    private static async Task<Ended> EndOf(Process tool)
    {
        using (tool)
        {
            var words = tool.StandardOutput.ReadToEndAsync();
            var warned = tool.StandardError.ReadToEndAsync();
            using var bound = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            await tool.WaitForExitAsync(bound.Token);
            return new Ended(tool.ExitCode, await words, await warned);
        }
    }

    private static Task<Ended> Run(params string[] args) => EndOf(Started(args));

    /// <summary>A show with the Clean preset held for as long as makes the title two seconds, another that stays, and two people.</summary>
    private string Show(Action<ShowState>? also = null)
    {
        var state = new ShowState();
        var clean = LowerThirdPresets.Create("Clean");
        clean.Timed = true;
        clean.HoldMs = 2000 - clean.InMs - clean.OutMs;
        var stays = LowerThirdPresets.Create("Neon");
        stays.Timed = false;
        state.LowerThirds.Designs.Add(clean);
        state.LowerThirds.Designs.Add(stays);
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Alex Morgan", Role = "Head of Product", Company = "Acme" });
        state.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Sam Patel", Role = "Guest" });
        also?.Invoke(state);
        var path = Path.Combine(_dir, "opening.json");
        File.WriteAllText(path, JsonUtil.Serialize(state));
        return path;
    }

    private static bool Whole(string set)
    {
        var listed = ExportMarker.Read(set);
        if (listed is null) return false;
        var files = ExportDisk.Walk(set).Where(e => !e.IsFolder && e.Path != ExportMarker.Name).ToDictionary(e => e.Path, e => e.Size, StringComparer.Ordinal);
        return files.Count == listed.Count && files.All(f => listed.TryGetValue(f.Key, out var size) && size == f.Value);
    }

    [Fact]
    public async Task TwoPeopleAtTwoSizesForTwoSecondsAreFourHundredFiles()
    {
        var clock = Stopwatch.StartNew();
        var ended = await Run("export", "--show", Show(), "--design", "Clean", "--out", Out, "--size", "1920x1080", "--size", "3072x3072");
        clock.Stop();
        Assert.True(ended.Code == 0, ended.Words + ended.Warned);
        Assert.Equal($"OK 2 people, 2 sizes, 400 files into 'Clean': {Set}", ended.Last);
        Assert.Contains("p0001: Alex Morgan\n", ended.Words, StringComparison.Ordinal);
        Assert.Contains("2 people, 1920x1080 and 3072x3072, 100 frames at 50 a second: 400 files\n", ended.Words, StringComparison.Ordinal);
        // which pictures are named hangs on how fast they are made; that each tenth is said at most once, in order, to the end does not
        var said = ended.Words.Split('\n').Where(l => l.EndsWith(" of 400 files", StringComparison.Ordinal)).Select(l => int.Parse(l.Split(' ')[0], CultureInfo.InvariantCulture)).ToList();
        Assert.InRange(said.Count, 2, 10);
        Assert.Equal(400, said[^1]);
        Assert.Equal(said.Select(n => n / 40).Distinct().Order(), said.Select(n => n / 40));
        Assert.Equal("", ended.Warned);

        Assert.True(Whole(Set));
        var pictures = Directory.GetFiles(Set, "*.png", SearchOption.AllDirectories);
        Assert.Equal(400, pictures.Length);
        Assert.Equal(100, Directory.GetFiles(Path.Combine(Set, "p0002", "3072x3072")).Length);
        using (var first = SKCodec.Create(Path.Combine(Set, "p0002", "3072x3072", "p0002_3072x3072_00050.png"))) Assert.Equal((3072, 3072), (first.Info.Width, first.Info.Height));
        Assert.Equal(new[] { "Clean" }, Directory.GetFileSystemEntries(Out).Select(Path.GetFileName));
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"400 files, {pictures.Sum(p => new FileInfo(p).Length) / 1e6:0.0} MB, {clock.Elapsed.TotalSeconds:0.0} s from start to exit"));
        _out.WriteLine(ended.Words);
    }

    [Fact]
    public async Task ListSaysWhatTheShowHolds()
    {
        var show = Show();
        var before = File.ReadAllBytes(show);
        var ended = await Run("list", "--show", show);
        Assert.Equal(0, ended.Code);
        Assert.Matches("(?m)^design 1: Clean \\(2 s, id [^)]+\\)$", ended.Words);
        Assert.Matches("(?m)^design 2: Neon \\(stays until hidden, id [^)]+\\)$", ended.Words);
        Assert.Contains("p0001: Alex Morgan, Head of Product, Acme\n", ended.Words, StringComparison.Ordinal);
        Assert.Equal("OK 2 lower thirds, 2 people", ended.Last);
        Assert.Equal(before, File.ReadAllBytes(show));
        Assert.Equal(new[] { "opening.json" }, Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName));
    }

    public static TheoryData<string[], string> Mistyped => new()
    {
        { Array.Empty<string>(), "the first word is list, export, compare, package or verify" },
        { new[] { Typed }, "the first word is list, export, compare, package or verify" },
        { new[] { "export", Typed }, "argument 2 is not an option of export" },
        { new[] { "list", "--show", "SHOW", "--out", Typed }, "argument 4 is not an option of list" },
        { new[] { "export", "--show", "SHOW", "--" + Typed, "x" }, "argument 4 is not an option of export" },
        { new[] { "export", "--show", "SHOW", "--show", "SHOW" }, "--show is given twice" },
        { new[] { "export", "--show", "SHOW", "--design" }, "--design needs a value" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean" }, "--out is needed" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--size", Typed }, "--size takes a width and a height in pixels, as in 1920x1080" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--rate", "29.97" }, "--rate: that rate is 30000/1001: write the fraction" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--as", Typed }, "--as takes sequence or still" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--at", "3" }, "--at goes with --as still" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--hold", "STAY" }, "--hold: a file has an end" },
        { new[] { "export", "--show", "SHOW", "--design", Typed, "--out", "OUT" }, "--design: the show has no lower third of that name, id or number: it has 2" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--person", Typed }, "--person: nobody has that name or number: there are 2 people" },
        { new[] { "list", "--show", "GONE" }, "--show: 'gone.json' is not there" },
        { new[] { "compare", Typed }, "compare takes two folders" },
        { new[] { "compare", Typed, "OUT" }, "the first folder is not there" },
        { new[] { "compare", "OUT", "OUT", Typed }, "argument 4 is not an option of compare" },
        { new[] { "compare", "OUT", "OUT", "--box", Typed }, "--box takes a place and a size in pixels" },
        { new[] { "list", "--show", "TEXT" }, "--show: 'people.csv' cannot be read as a show" },
        { new[] { "export", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--people", "GONE" }, "--people: 'gone.json' is not there" },
        { new[] { "package", Typed }, "argument 2 is not an option of package" },
        { new[] { "package", "--show", "SHOW", "--design", "Clean", "--out", "OUT" }, "--set is needed" },
        { new[] { "package", "--set", "OUT", "--show", "SHOW", "--design", "Clean", "--out", "OUT", "--release", Typed }, "--release takes a whole number" },
        { new[] { "verify" }, "verify takes a folder" },
        { new[] { "verify", "--quick" }, "verify takes a folder" },
        { new[] { "verify", "OUT", Typed }, "argument 3 is not an option of verify" },
    };

    [Theory]
    [MemberData(nameof(Mistyped))]
    public async Task ACommandLineThatIsWrongIsTwoAndIsNeverRepeated(string[] args, string said)
    {
        var show = Show();
        var text = Path.Combine(_dir, "people.csv");
        File.WriteAllText(text, "Name,Role\nSam Patel,Guest\n");
        var ended = await Run(args.Select(a => a switch { "SHOW" => show, "OUT" => Out, "GONE" => Path.Combine(_dir, "gone.json"), "TEXT" => text, _ => a }).ToArray());
        Assert.Equal(2, ended.Code);
        Assert.StartsWith("ERR " + said, ended.Last, StringComparison.Ordinal);
        Assert.DoesNotContain(Typed, ended.Words + ended.Warned, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Out));
    }

    private static void Picture(string file, int width, int height, params (SKRect Rect, SKColor Color)[] drawn)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        foreach (var (rect, color) in drawn)
        {
            using var paint = new SKPaint { Color = color, BlendMode = SKBlendMode.Src };
            surface.Canvas.DrawRect(rect, paint);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(file, data.ToArray());
    }

    [Fact]
    public async Task CompareSaysHowFarApartTwoFoldersAreAndJudgesNothing()
    {
        var (a, b) = (Path.Combine(_dir, "a"), Path.Combine(_dir, "b"));
        var white = new SKColor(240, 240, 240);
        // the same panel but for one level, and a word two pixels further right in the second; one folder keeps its pictures deeper
        Picture(Path.Combine(a, "p0001", "64x40", "one.png"), 64, 40, (SKRect.Create(4, 4, 50, 30), white), (SKRect.Create(10, 10, 20, 8), SKColors.Black));
        Picture(Path.Combine(b, "one.png"), 64, 40, (SKRect.Create(4, 4, 50, 30), new SKColor(239, 240, 240)), (SKRect.Create(12, 10, 20, 8), SKColors.Black));
        Picture(Path.Combine(a, "same.png"), 8, 8, (SKRect.Create(0, 0, 4, 4), new SKColor(200, 100, 50, 128)));
        Picture(Path.Combine(b, "same.png"), 8, 8, (SKRect.Create(0, 0, 4, 4), new SKColor(200, 100, 50, 128)));
        Picture(Path.Combine(b, "extra.png"), 8, 8);
        Picture(Path.Combine(a, "size.png"), 8, 8);
        Picture(Path.Combine(b, "size.png"), 9, 8);
        var ended = await Run("compare", a, b, "--box", "8,8,30,12");
        Assert.True(ended.Code == 0, ended.Words);
        Assert.Contains("one.png: largest 240, mean 6.003 over 1500 pixels; drawn 4,4,50,30 against 4,4,50,30; outside the boxes 1\n  8,8,30,12: 10,10,20,8 against 12,10,20,8\n", ended.Words, StringComparison.Ordinal);
        Assert.Contains("same.png: largest 0, mean 0.000 over 16 pixels; drawn 0,0,4,4 against 0,0,4,4; outside the boxes 0\n  8,8,30,12: outside the picture\n", ended.Words, StringComparison.Ordinal);
        Assert.Contains("size.png: 8x8 against 9x8, not compared\n", ended.Words, StringComparison.Ordinal);
        Assert.Equal("OK 3 pictures in both folders, 0 only in the first folder, 1 only in the second", ended.Last);

        Directory.CreateDirectory(Path.Combine(_dir, "empty"));
        var none = await Run("compare", a, Path.Combine(_dir, "empty"));
        Assert.Equal((1, "ERR no picture is in both folders: 3 only in the first folder, 0 only in the second"), (none.Code, none.Last));
    }

    [Fact]
    public async Task ARuleThatRefusesIsThreeAndEveryRefusalIsSaid()
    {
        var show = Show(s =>
        {
            s.LowerThirds.Designs[0].Elements.Add(new LowerThirdElement { Name = "Clock", Kind = LowerThirdElementKind.Text, TextKind = LowerThirdTextKind.Time });
            s.LowerThirds.Designs[0].Elements.Add(new LowerThirdElement { Name = "Roll", Kind = LowerThirdElementKind.Media, Path = "roll.mp4" });
        });
        var ended = await Run("export", "--show", show, "--design", "1", "--out", Out);
        Assert.Equal(3, ended.Code);
        Assert.Contains("refused: 'Clock' shows the time of day", ended.Words, StringComparison.Ordinal);
        Assert.Contains("refused: 'Roll' plays a clip", ended.Words, StringComparison.Ordinal);
        Assert.Equal("ERR nothing is exported: 2 things to mend", ended.Last);

        // a title that stays until it is hidden has no length but the one that is given
        var stays = await Run("export", "--show", show, "--design", "Neon", "--out", Out);
        Assert.Equal(3, stays.Code);
        Assert.Contains("refused: 'Neon' stays until it is hidden, and a file has an end: give the hold in seconds", stays.Words, StringComparison.Ordinal);
        var given = await Run("export", "--show", show, "--design", "Neon", "--out", Out, "--hold", "3", "--dry-run");
        Assert.True(given.Code == 0, given.Words);
        Assert.False(Directory.Exists(Out));                     // refused and a dry run alike

        // and a folder that is somebody's
        Directory.CreateDirectory(Path.Combine(Out, "Neon"));
        File.WriteAllText(Path.Combine(Out, "Neon", "mine.txt"), "mine");
        var folder = await Run("export", "--show", show, "--design", "Neon", "--out", Out, "--as", "still");
        Assert.Equal(3, folder.Code);
        Assert.Contains("'mine.txt' is in it", folder.Last, StringComparison.Ordinal);
        Assert.Equal(new[] { "mine.txt" }, Directory.GetFileSystemEntries(Path.Combine(Out, "Neon")).Select(Path.GetFileName));
    }

    /// <summary>A dry run is asked before the day: what it lets by, the run lets by.</summary>
    [Fact]
    public async Task ADryRunLooksAtTheFolderAndTouchesNothing()
    {
        var show = Show();
        var args = new[] { "export", "--show", show, "--design", "Clean", "--out", Out, "--as", "still", "--size", "320x180" };
        Directory.CreateDirectory(Set);
        File.WriteAllText(Path.Combine(Set, "work.txt"), "mine");
        var real = await Run(args);
        var dry = await Run(args.Append("--dry-run").ToArray());
        Assert.Equal((3, 3), (real.Code, dry.Code));
        Assert.Contains($"refused: {real.Last["ERR ".Length..]}\n", dry.Words, StringComparison.Ordinal);
        Assert.Equal("ERR nothing is exported: 1 thing to mend", dry.Last);
        Assert.Equal(new[] { "work.txt" }, Directory.GetFileSystemEntries(Set).Select(Path.GetFileName));
        Assert.Equal(new[] { "Clean" }, Directory.GetFileSystemEntries(Out).Select(Path.GetFileName));

        // with all else that is against it, said at once
        var both = await Run("export", "--show", show, "--design", "Neon", "--name", "Clean", "--out", Out, "--dry-run");
        Assert.Equal("ERR nothing is exported: 2 things to mend", both.Last);

        File.Delete(Path.Combine(Set, "work.txt"));
        Assert.Equal(0, (await Run(args.Append("--dry-run").ToArray())).Code);
        Assert.Empty(Directory.GetFileSystemEntries(Set));
    }

    private Task<Ended> Packaged(string show, params string[] more) => Run(new[] { "package", "--set", Set, "--show", show, "--design", "Clean", "--out", Path.Combine(_dir, "packages") }.Concat(more).ToArray());

    /// <summary>A sheet with no word of whom the show holds back does not put them on the contact sheet, whether the set was drawn from that sheet or from the show.</summary>
    [Fact]
    public async Task ASheetWithoutTheColumnHoldsBackWhomTheShowDoes()
    {
        var show = Show(s =>
        {
            s.LowerThirds.Entries.Clear();
            s.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Ann Winner", Role = "Best Actor", SheetId = "1", HoldBack = true });
            s.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Bob Guest", Role = "Guest", SheetId = "2" });
        });
        var sheet = Path.Combine(_dir, "people.csv");
        File.WriteAllText(sheet, "Id,Name,Role\n1,Ann Winner,Best Actor\n2,Bob Guest,Guest\n");
        foreach (var more in new[] { new[] { "--people", sheet }, [] })
        {
            Assert.Equal(0, (await Run(new[] { "export", "--show", show, "--design", "Clean", "--size", "192x108", "--as", "still", "--out", Out }.Concat(more).ToArray())).Code);
            var dry = await Packaged(show, "--people", sheet, "--dry-run");
            Assert.True(dry.Code == 0, dry.Words + dry.Warned);
            Assert.Contains("note: no 'Hold back' column: 1 person stays held back, as in the show\n", dry.Words, StringComparison.Ordinal);
            Assert.Contains("; 1 person held back from the contact sheet\n", dry.Words, StringComparison.Ordinal);
        }
        var made = await Packaged(show, "--people", sheet);
        Assert.True(made.Code == 0, made.Words + made.Warned);
        Assert.Contains(", 1 person held back from the contact sheet\n", (await Run("verify", Path.Combine(_dir, "packages", "Clean-r001"), "--quick")).Words, StringComparison.Ordinal);

        // a sheet that lacks who is held back may have them under another name, and no package is made of it
        File.WriteAllText(sheet, "Id,Name,Role\n2,Bob Guest,Guest\n3,Annabel Winner,Best Actor\n");
        var no = await Packaged(show, "--people", sheet);
        Assert.Equal(2, no.Code);
        Assert.Contains("'people.csv' is not read: 1 person the show holds back is not in it under the name the show has", no.Words + no.Warned, StringComparison.Ordinal);

        // the sheet has the last word where it has one
        File.WriteAllText(sheet, "Id,Name,Role,Hold back\n1,Ann Winner,Best Actor,\n2,Bob Guest,Guest,\n");
        Assert.Contains("; 0 people held back from the contact sheet\n", (await Packaged(show, "--people", sheet, "--dry-run")).Words, StringComparison.Ordinal);
    }

    /// <summary>From the show to a package another process finds whole, and what each ending is.</summary>
    [Fact]
    public async Task ASetBecomesAPackageThatVerifyCallsValid()
    {
        var show = Show(s => s.LowerThirds.Entries[1].HoldBack = true);
        var made = await Run("export", "--show", show, "--design", "Clean", "--out", Out, "--size", "320x180", "--size", "180x320");
        Assert.True(made.Code == 0, made.Words + made.Warned);
        var first = Path.Combine(_dir, "packages", "Clean-r001");

        var dry = await Packaged(show, "--dry-run");
        Assert.Equal((0, $"OK nothing is written: this was a dry run of {first}"), (dry.Code, dry.Last));
        Assert.False(Directory.Exists(Path.Combine(_dir, "packages")));
        var clock = Stopwatch.StartNew();
        var package = await Packaged(show);
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{clock.Elapsed.TotalSeconds:0.0} s from start to exit"));
        _out.WriteLine(package.Words);
        Assert.True(package.Code == 0, package.Words + package.Warned);
        Assert.Contains("4 outputs, 405 files, about ", package.Words, StringComparison.Ordinal);
        Assert.Contains("; 1 person held back from the contact sheet\n", package.Words, StringComparison.Ordinal);
        var hash = PackageManifest.HashOf(File.ReadAllBytes(Path.Combine(first, PackageManifest.Name)));
        Assert.StartsWith("OK 'Clean-r001' is made: 405 files, ", package.Last, StringComparison.Ordinal);
        Assert.EndsWith($", {hash}: {first}", package.Last, StringComparison.Ordinal);
        Assert.Equal("", package.Warned);

        var whole = await Run("verify", first);
        Assert.Equal((0, $"OK valid: 405 files, every byte read and as listed, and nothing else there: {hash}"), (whole.Code, whole.Last));
        Assert.Contains("Clean, release 1, 4 outputs, 1 person held back from the contact sheet\nnot approved\n", whole.Words, StringComparison.Ordinal);
        Assert.Equal((0, $"OK complete: 405 files with the names and sizes listed. No picture was opened: {hash}"), await Last("verify", first, "--quick"));

        // the next one stands beside it, and the one that is there is taken
        var taken = await Packaged(show, "--release", "1");
        Assert.Equal((3, "ERR no package is made: 1 thing to mend"), (taken.Code, taken.Last));
        Assert.Contains("refused: release 1 is there already, in 'Clean-r001'", taken.Words, StringComparison.Ordinal);
        Assert.Equal(0, (await Packaged(show)).Code);
        Assert.Equal(["Clean-r001", "Clean-r002"], Directory.GetFileSystemEntries(Path.Combine(_dir, "packages")).Select(Path.GetFileName).Order());

        // a set of the folder's own name would have taken the place of the pictures
        var into = await Run("export", "--show", show, "--design", "Clean", "--name", "media", "--out", first);
        Assert.Equal((3, "ERR 'Clean-r001' is a package, and nothing in a package is ever changed: choose a folder outside it"), (into.Code, into.Last));

        // one byte of one picture: the names and sizes say nothing of it, and a check that reads says it by itself
        var picture = Directory.GetFiles(Path.Combine(first, "media", "p0002"), "*.png", SearchOption.AllDirectories)[0];
        var bytes = File.ReadAllBytes(picture);
        bytes[^1] ^= 1;
        File.WriteAllBytes(picture, bytes);
        Assert.Equal(0, (await Run("verify", first, "--quick")).Code);
        var changed = await Run("verify", first);
        Assert.Equal((3, $"ERR differs: 1 thing is not as listed: {hash}"), (changed.Code, changed.Last));
        Assert.Contains($"{Path.GetRelativePath(first, picture).Replace(Path.DirectorySeparatorChar, '/')}: other bytes than those listed, of the same length\n", changed.Words, StringComparison.Ordinal);
        File.Move(Path.Combine(first, PackageManifest.Name), Path.Combine(_dir, "list.json"));
        Assert.Equal((3, "ERR unfinished: it is still being written, or its list has not arrived"), await Last("verify", first));
        Assert.Equal((1, "ERR not read: the disk did not give the folder: there is none here of that name"), await Last("verify", Path.Combine(_dir, "nowhere")));

        async Task<(int, string)> Last(params string[] args)
        {
            var ended = await Run(args);
            return (ended.Code, ended.Last);
        }
    }

    [Fact]
    public async Task ASetMadeOfASheetIsPackagedWithThatSheet()
    {
        var show = Show();
        var sheet = Path.Combine(_dir, "speakers.csv");
        File.WriteAllText(sheet, "Id,Name,Role\n1042,Kim Lee,Chair\n1043,Ivy Lee,Guest\n");
        var made = await Run("export", "--show", show, "--design", "Clean", "--people", sheet, "--out", Out, "--size", "320x180", "--as", "still");
        Assert.True(made.Code == 0, made.Words + made.Warned);
        var without = await Packaged(show);
        Assert.Equal(3, without.Code);
        Assert.Contains("refused: nobody in the list is id-1042, id-1043 of the set: choose the list it was made of", without.Words, StringComparison.Ordinal);
        var with = await Packaged(show, "--people", sheet);
        Assert.True(with.Code == 0, with.Words + with.Warned);
        Assert.Equal(0, (await Run("verify", Path.Combine(_dir, "packages", "Clean-r001"))).Code);
    }

    /// <summary>The desk makes its plans in its own process: one build has one word for what a picture is made of, whichever program asks.</summary>
    [Fact]
    public async Task TheToolAndAnotherProgramOfTheSameBuildTellTheSamePictures()
    {
        var show = Show(s => s.LowerThirds.Entries[0].SheetId = "42");
        var ended = await Run("export", "--show", show, "--design", "Clean", "--out", Out, "--size", "320x180", "--size", "180x320", "--as", "still");
        Assert.True(ended.Code == 0, ended.Words + ended.Warned);
        var state = JsonUtil.Deserialize<ShowState>(File.ReadAllText(show))!;
        var plan = LowerThirdExport.Plan(new ExportRequest
        {
            Design = state.LowerThirds.Designs[0],
            Brand = state.Brand,
            People = state.LowerThirds.Entries,
            Sizes = new[] { new ExportSize(320, 180), new ExportSize(180, 320) },
            Still = true,
            Folder = Path.Combine(_dir, "elsewhere"),
        });
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var made = ExportMarker.Record(Set)!.Outputs;
        Assert.Equal(new[] { "id-42/320x180", "id-42/180x320", "p0002/320x180", "p0002/180x320" }, plan.Outputs.Select(o => o.Folder));
        Assert.All(plan.Outputs, o => Assert.NotEqual("", o.Fingerprint));
        Assert.Equal(plan.Outputs.ToDictionary(o => o.Folder, o => o.Fingerprint), made.ToDictionary(o => o.Key, o => o.Value.Fingerprint));
    }

    /// <summary>What is made again is said before it is, and a dry run says what the run does.</summary>
    [Fact]
    public async Task ADryRunAndTheRunSayTheSameListAndNothingChangedIsNoFailure()
    {
        var args = new[] { "--design", "Clean", "--out", Out, "--as", "still", "--size", "320x180", "--size", "180x320" };
        Task<Ended> Asked(string show, params string[] more) => Run(new[] { "export", "--show", show }.Concat(args).Concat(more).ToArray());
        var first = await Asked(Show());
        Assert.True(first.Code == 0, first.Words + first.Warned);
        Assert.DoesNotContain("to make", first.Words, StringComparison.Ordinal);

        var same = await Asked(Show());
        Assert.Equal((0, $"OK nothing changed: 'Clean' is as it was: {Set}"), (same.Code, same.Last));

        var show = Show(s =>
        {
            s.LowerThirds.Entries[1].Role = "Chair";
            s.LowerThirds.Entries.Add(new LowerThirdEntry { Name = "Kim Lee", Role = "Guest" });
        });
        static string[] List(Ended ended) => ended.Words.Split('\n').SkipWhile(l => !l.StartsWith("p0002 (", StringComparison.Ordinal)).TakeWhile(l => !l.Contains(" of ", StringComparison.Ordinal) && !l.StartsWith("OK ", StringComparison.Ordinal)).ToArray();
        var dry = await Asked(show, "--dry-run");
        Assert.True(dry.Code == 0, dry.Words + dry.Warned);
        Assert.Equal(new[] { "p0002 (Sam Patel): their words changed", "p0003 (Kim Lee): new to the set", "4 outputs to make (4 files), 2 kept" }, List(dry));
        Assert.True(Whole(Set));
        var run = await Asked(show);
        Assert.Equal((0, $"OK 4 outputs made again, 2 kept, 6 files into 'Clean': {Set}"), (run.Code, run.Last));
        Assert.Equal(List(dry), List(run));

        // and a dry run stops at what the run would
        var picture = Directory.GetFiles(Path.Combine(Set, "p0001"), "*.png", SearchOption.AllDirectories)[0];
        var bytes = File.ReadAllBytes(picture);
        bytes[^1] ^= 1;
        File.WriteAllBytes(picture, bytes);
        var spoiled = await Asked(show, "--dry-run");
        Assert.Equal(3, spoiled.Code);
        Assert.Contains("is not as it was written", spoiled.Words, StringComparison.Ordinal);
        Assert.Equal(3, (await Asked(show)).Code);
    }

    /// <summary>A show with a hole in it, by hand or by another program, ends in words like any file that is not a show.</summary>
    [Theory]
    [InlineData("LowerThirds", "\"LowerThirds\": null")]
    [InlineData("Brand", "\"Brand\": null")]
    [InlineData("LowerThirds.Designs", "\"LowerThirds\": { \"Designs\": null }")]
    [InlineData("LowerThirds.Designs[0]", "\"LowerThirds\": { \"Designs\": [null] }")]
    [InlineData("LowerThirds.Entries[1]", "\"LowerThirds\": { \"Entries\": [{}, null] }")]
    [InlineData("LowerThirds.Designs[0].Elements[0].In", "\"LowerThirds\": { \"Designs\": [{ \"Name\": \"Clean\", \"Elements\": [{ \"In\": null }] }] }")]
    public async Task AShowWithANullInItIsTwoForBothWords(string at, string json)
    {
        var show = Path.Combine(_dir, "hole.json");
        File.WriteAllText(show, $"{{ \"SchemaVersion\": {ShowState.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture)}, {json} }}");
        foreach (var args in new[] { new[] { "list", "--show", show }, new[] { "export", "--show", show, "--design", "Clean", "--out", Out } })
        {
            var ended = await Run(args);
            Assert.True(ended.Code == 2, ended.Words + ended.Warned);
            Assert.Equal($"ERR --show: 'hole.json' cannot be read as a show: {at} in it is null", ended.Last);
        }
        Assert.False(Directory.Exists(Out));
    }

    [Fact]
    public async Task ADiskThatWillNotTakeItIsOne()
    {
        var file = Path.Combine(_dir, "file");
        File.WriteAllText(file, "mine");
        var ended = await Run("export", "--show", Show(), "--design", "Clean", "--out", Path.Combine(file, "below"), "--as", "still");
        Assert.True(ended.Code == 1, ended.Words + ended.Warned);
        Assert.StartsWith("ERR ", ended.Last, StringComparison.Ordinal);
        Assert.Equal("mine", File.ReadAllText(file));
    }

    [Fact]
    public async Task ASheetAPersonAndAStill()
    {
        var sheet = Path.Combine(_dir, "people.csv");
        File.WriteAllText(sheet, "Name,Role\nJo Bloggs,Guest\nSam Patel,Host\nSam Patel,Chair\n");
        var two = await Run("export", "--show", Show(), "--design", "Clean", "--out", Out, "--people", sheet, "--person", "sam patel");
        Assert.Equal(2, two.Code);
        Assert.Contains("--person: 2 people have that name: give the number of one of them, 2, 3", two.Last, StringComparison.Ordinal);
        var ended = await Run("export", "--show", Show(), "--design", "Clean", "--out", Out, "--people", sheet, "--person", "3", "--as", "still", "--at", "40", "--size", "640x360");
        Assert.True(ended.Code == 0, ended.Words + ended.Warned);
        Assert.Contains("p0003: Sam Patel\n", ended.Words, StringComparison.Ordinal);
        Assert.Contains("a still at 0.8 s: 1 file\n", ended.Words, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Out, "Clean 0003", "p0003", "640x360", "p0003_640x360.png")));
    }

    /// <summary>A sheet's id names the folder and every file in it, in a sorted sheet as in the first one; ids that cannot stand are a sheet that is refused.</summary>
    [Fact]
    public async Task AnIdIsTheFolderHoweverTheSheetIsSorted()
    {
        var sheet = Path.Combine(_dir, "people.csv");
        var args = new[] { "export", "--show", Show(), "--design", "Clean", "--out", Out, "--people", sheet, "--as", "still", "--size", "640x360" };
        File.WriteAllText(sheet, "Id,Name\n1042,Jo Bloggs\n1077,Sam Patel\n,Kim Lee\n");
        var ended = await Run(args);
        Assert.True(ended.Code == 0, ended.Words + ended.Warned);
        Assert.Contains("id-1042: Jo Bloggs\nid-1077: Sam Patel\np0003: Kim Lee\n", ended.Words, StringComparison.Ordinal);
        Assert.Contains("id-1077,Sam Patel", File.ReadAllText(Path.Combine(Set, ExportMarker.People)), StringComparison.Ordinal);
        var jo = File.ReadAllBytes(Path.Combine(Set, "id-1042", "640x360", "id-1042_640x360.png"));

        File.WriteAllText(sheet, "Id,Name\n1077,Sam Patel\n1042,Jo Bloggs\n");
        Assert.Equal(0, (await Run(args)).Code);
        Assert.True(Whole(Set));
        Assert.Equal(new[] { "id-1042", "id-1077" }, Directory.GetDirectories(Set).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(jo, File.ReadAllBytes(Path.Combine(Set, "id-1042", "640x360", "id-1042_640x360.png")));

        var one = await Run(args.Concat(new[] { "--person", "id-1077" }).ToArray());
        Assert.EndsWith($"into 'Clean 1077': {Path.Combine(Out, "Clean 1077")}", one.Last, StringComparison.Ordinal);

        File.WriteAllText(sheet, "Id,Name\n1077,Sam Patel\n1077,Jo Bloggs\n");
        var refused = await Run(args);
        Assert.Equal(2, refused.Code);
        Assert.Contains("--people: 'people.csv' is not read: Rows 2 and 3 have the same id '1077'", refused.Last, StringComparison.Ordinal);
    }

    /// <summary>Killed half way over a good set, the good set is there; started again, the new one is, and nothing else.</summary>
    [Fact]
    public async Task KilledOnTheWayAndStartedAgain()
    {
        var args = new[] { "export", "--show", Show(), "--design", "Clean", "--out", Out, "--size", "1280x720" };
        Assert.Equal(0, (await Run(args)).Code);
        var before = File.ReadAllBytes(Path.Combine(Set, ExportMarker.Name));
        var tool = Started(args.Concat(new[] { "--hold", "20" }).ToArray());
        try
        {
            var clock = Stopwatch.StartNew();
            while (!(Directory.GetDirectories(Out, ".Clean.part-*").FirstOrDefault() is { } part && Directory.GetFiles(part, "*.png", SearchOption.AllDirectories).Length > 10))
            {
                Assert.False(tool.HasExited, "it ended before it could be killed");
                Assert.True(clock.Elapsed < TimeSpan.FromMinutes(2), "it never began");
                await Task.Delay(20);
            }
        }
        finally
        {
            tool.Kill();
        }
        Assert.NotEqual(0, (await EndOf(tool)).Code);
        Assert.True(Whole(Set));
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(Set, ExportMarker.Name)));

        var again = await Run(args.Concat(new[] { "--hold", "1" }).ToArray());
        Assert.True(again.Code == 0, again.Words + again.Warned);
        Assert.True(Whole(Set));
        Assert.NotEqual(before, File.ReadAllBytes(Path.Combine(Set, ExportMarker.Name)));
        Assert.Equal(new[] { "Clean" }, Directory.GetFileSystemEntries(Out).Select(Path.GetFileName));
    }

    /// <summary>Ctrl-C. Windows gives a test no way to press it in another program's console.</summary>
    [Fact]
    public async Task StoppedItLeavesNothingAndIsFour()
    {
        if (OperatingSystem.IsWindows()) return;
        var tool = Started("export", "--show", Show(), "--design", "Clean", "--out", Out, "--size", "1280x720", "--hold", "60");
        var clock = Stopwatch.StartNew();
        while (!Directory.Exists(Out) || Directory.GetFiles(Out, "*.png", SearchOption.AllDirectories).Length < 5)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromMinutes(2) && !tool.HasExited, "it never began");
            await Task.Delay(20);
        }
        using (var kill = Process.Start(new ProcessStartInfo("kill") { ArgumentList = { "-INT", tool.Id.ToString(CultureInfo.InvariantCulture) }, UseShellExecute = false })!) await kill.WaitForExitAsync();
        var ended = await EndOf(tool);
        Assert.Equal(4, ended.Code);
        Assert.Equal("ERR stopped: no file of this export is kept", ended.Last);
        Assert.Empty(Directory.GetFileSystemEntries(Out));
    }
}
