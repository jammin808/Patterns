using System.Text;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Tests;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The titles of another Patterns' package in a show of this one: a stranger's file until every value of it is one this version would have
/// written, pictures that are named after what is in them, and people who are changed as it was said before the press or not at all.
/// </summary>
public sealed class PackageTakingTests : IDisposable
{
    private readonly TempFolder _dir = TempRun.Folder("lt-package-taking-");

    public void Dispose() => _dir.Dispose();

    private string Media => Path.Combine(_dir, "media");

    /// <summary>A package's desk folder on the disk, and the manifest's rows of it.</summary>
    private sealed class Files(string folder) : IExportFiles
    {
        public List<PackageFile> All { get; } = new();

        public void Write(string path, ReadOnlySpan<byte> bytes)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
            All.RemoveAll(f => f.Path == path);
            All.Add(new PackageFile(path, bytes.Length, PackageManifest.HashOf(bytes)));
        }
    }

    private static readonly byte[] Png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>What stands for a picture here opens: one that says its size in its last bytes has that size.</summary>
    private static ExportSize? SizeOf(ReadOnlyMemory<byte> file)
    {
        var last = Encoding.UTF8.GetString(file.Span[Png.Length..]).Split(' ')[^1];
        return ExportSize.TryParse(last, out var size) ? size : last == "broken" ? null : new ExportSize(200, 200);
    }

    private string Picture(string name, string holds)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, [.. Png, .. Encoding.UTF8.GetBytes(holds)]);
        return path;
    }

    private static LowerThirdDesign Design(string name = "Opening")
    {
        var d = new LowerThirdDesign { Name = name, Timed = true, HoldMs = 500 };
        d.Elements.Add(new LowerThirdElement { Name = "Photo", Kind = LowerThirdElementKind.Image, W = 200, H = 200 });
        d.Elements.Add(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name });
        d.Elements.Add(new LowerThirdElement { Name = "Role", TextKind = LowerThirdTextKind.Role });
        d.Elements.Add(new LowerThirdElement { Name = "Company", TextKind = LowerThirdTextKind.Company });
        return d;
    }

    private (string Folder, PackageManifest Manifest) Package(string name, LowerThirdDesign design, BrandKit? brand, params LowerThirdEntry[] people)
    {
        static ExportSize? SizeOf(string path) => new ExportSize(200, 200);
        var asked = new ExportRequest { Design = design, Brand = brand ?? new BrandKit(), People = people, Folder = Path.Combine(_dir, "sets"), Name = "set" };
        var plan = ExportPlan.Of(asked, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), SizeOf, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        var titles = PackageTitles.Of(plan, asked, SizeOf);
        Assert.Empty(titles.Refusals);
        var files = new Files(Path.Combine(_dir, name));
        titles.Write(files, File.ReadAllBytes);
        return (Path.Combine(_dir, name), new PackageManifest
        {
            Called = "set",
            Release = 1,
            Media = new PackageMedia(false, new ExportRate(25, 1), 10, new PackageHold(1, 8), plan.People.Select(p => new PackageOutput(p.Folder, new ExportSize(320, 180))).ToList()),
            Sheet = new PackageSheet([], people.Length, 0),
            Files = files.All,
        });
    }

    private static string HashOf(PackageManifest manifest) => PackageManifest.HashOf(manifest.Write().Bytes);

    private static PackageTitlesFile Opened((string Folder, PackageManifest Manifest) package)
    {
        var (titles, why) = PackageTitlesFile.Open(package.Folder, package.Manifest, HashOf(package.Manifest));
        Assert.True(titles is not null, why);
        return titles!;
    }

    private static TitlesShow Into(ShowState show) => new(show.LowerThirds, show.Brand, show.Stacks, show.Interactive.Devices);

    private static ShowState Show(params LowerThirdEntry[] people)
    {
        var show = new ShowState();
        show.LowerThirds.Designs.Clear();
        show.LowerThirds.Entries.Clear();
        foreach (var p in people) show.LowerThirds.Entries.Add(p);
        return show;
    }

    private TitlesTaking Taken((string Folder, PackageManifest Manifest) package, ShowState show)
    {
        var titles = Opened(package);
        var places = TitlePictures.Places(titles, Media);
        var said = TitlesTaking.Of(titles, places, Into(show));
        Assert.Equal("", said.Refusal);
        Assert.Equal("", TitlePictures.Copy(package.Folder, titles, Media, SizeOf).Trouble);
        var taken = TitlesTaking.Run(titles, places, Into(show), said);
        Assert.Equal("", taken.Refusal);
        Assert.True(taken.Says(said));
        return taken;
    }

    [Fact]
    public void ASecondShowGetsTheDesignItsPeopleAndTheirPictures()
    {
        var kim = new LowerThirdEntry { Name = "Kim Lee", Role = "Chair", Company = "Acme", SheetId = "42", Photo = Picture("a.png", "kim"), Note = "late" };
        var ivy = new LowerThirdEntry { Name = "Ivy Lee", Photo = Picture("b.png", "ivy"), HoldBack = true };
        var design = Design();
        var package = Package("p", design, null, kim, ivy);
        var show = Show();
        show.LowerThirds.Designs.Add(new LowerThirdDesign { Name = "opening" });
        show.LowerThirds.DefaultDesignId = show.LowerThirds.Designs[0].Id;
        var (star, brand) = (show.LowerThirds.DefaultDesignId, JsonUtil.Serialize(show.Brand));

        var taken = Taken(package, show);
        Assert.Equal(("Opening 2", 2, 0), (taken.Design, taken.New, taken.Changed));
        Assert.Equal(["new: 'Kim Lee, Chair, Acme'", "new: 'Ivy Lee', held back"], taken.Changes);
        Assert.Empty(taken.Notes);
        Assert.Equal((2, star, ""), (show.LowerThirds.Designs.Count, show.LowerThirds.DefaultDesignId, show.LowerThirds.ActiveId));
        Assert.Equal(brand, JsonUtil.Serialize(show.Brand));
        var here = show.LowerThirds.Designs[1];
        Assert.Equal(design.Elements.Count, here.Elements.Count);
        Assert.Empty(here.Elements.Select(e => e.Id).Intersect(design.Elements.Select(e => e.Id)));
        foreach (var (person, was) in show.LowerThirds.Entries.Zip(new[] { kim, ivy }))
        {
            Assert.Equal((was.Name, was.Role, was.Company, was.SheetId, was.HoldBack, ""), (person.Name, person.Role, person.Company, person.SheetId, person.HoldBack, person.Note));
            Assert.Equal(Media, Path.GetDirectoryName(person.Photo));
            Assert.Matches("^title-[0-9a-f]{16}\\.png$", Path.GetFileName(person.Photo));
            Assert.Equal(File.ReadAllBytes(was.Photo), File.ReadAllBytes(person.Photo));
        }
        Assert.Equal(2, Directory.GetFiles(Media).Length);

        // the next release of it: another design, and nobody and no picture twice
        package = Package("again", design, null, kim, ivy);
        package.Manifest = package.Manifest with { Release = 2 };
        taken = Taken(package, show);
        Assert.Equal(("Opening 3", false, 0, 0, 0), (taken.Design, taken.Here, taken.New, taken.Changed, taken.Changes.Count));
        Assert.Equal((3, 2, 2), (show.LowerThirds.Designs.Count, show.LowerThirds.Entries.Count, Directory.GetFiles(Media).Length));
        Assert.Equal([null, 1, 2], show.LowerThirds.Designs.Select(d => d.Origin?.Release));
        // the package can be gone: the show has its own
        Directory.Delete(package.Folder, recursive: true);
        Assert.All(show.LowerThirds.Entries, e => Assert.True(File.Exists(e.Photo)));
    }

    /// <summary>What a cue writes into a title, another name, another folder of the show and a save are no edit of it. An edit makes it another title than the package's, and the package's comes beside it.</summary>
    [Fact]
    public void APackageTakenTwiceIsOneDesignAndTwoOnceItWasEdited()
    {
        var design = Design();
        design.Elements.Add(new LowerThirdElement { Name = "Crest", Kind = LowerThirdElementKind.Image, Path = Picture("crest.png", "crest") });
        LowerThirdDesigner.AddLayout(design, LowerThirdShape.Tall);
        var kim = new LowerThirdEntry { Name = "Kim Lee", SheetId = "42", Photo = Picture("a.png", "kim") };
        var package = Package("p", design, null, kim);
        var show = Show();
        Assert.False(Taken(package, show).Here);
        var here = show.LowerThirds.Designs[0];
        var origin = here.Origin!;
        Assert.Equal(("set", 1, HashOf(package.Manifest)), (origin.Package, origin.Release, origin.Hash));
        Assert.True(ExportHash.Is(origin.Taken));

        Assert.NotNull(LowerThirdsConfig.Fill(here, new LowerThirdEntry { Name = "Ivy Lee", Role = "Host", Company = "Acme", Photo = "/show/ivy.png" }));
        here.Name = "Walk-on";
        here.Elements[^1].Path = Path.Combine("moved", Path.GetFileName(here.Elements[^1].Path));
        show = JsonUtil.Deserialize<ShowState>(JsonUtil.Serialize(show))!;
        var taken = Taken(package, show);
        Assert.Equal(("Walk-on", true, true, 0), (taken.Design, taken.Here, taken.Nothing, taken.Notes.Count));
        Assert.Equal(origin, Assert.Single(show.LowerThirds.Designs).Origin);
        show.LowerThirds.Entries.Clear();
        taken = Taken(package, show);
        Assert.Equal((true, false, 1), (taken.Here, taken.Nothing, taken.New));

        // edited, and said before the press
        here = show.LowerThirds.Designs[0];
        here.Elements[1].FontSizePx += 1;
        taken = Taken(package, show);
        Assert.Equal(("Opening", false, false), (taken.Design, taken.Here, taken.Nothing));
        Assert.Equal(["'Walk-on' is of this package too and was changed here since: it stays as it is, and the package's comes beside it"], taken.Notes);
        Assert.Equal(2, show.LowerThirds.Designs.Count);
        // the one that is as it was is found from then on, wherever it is in the list
        taken = Taken(package, show);
        Assert.Equal(("Opening", true, 0), (taken.Design, taken.Here, taken.Notes.Count));
        here.Elements[1].FontSizePx -= 1;
        Assert.Equal("Walk-on", Taken(package, show).Design);
    }

    /// <summary>A picture that the package has of its own in the place of the photographs, a crest where nobody has a face, is the title's until somebody of the list is in it.</summary>
    [Fact]
    public void APictureOfTheTitlesOwnThatWasReplacedMakesItAnotherTitle()
    {
        var design = Design();
        (design.Elements[0].Name, design.Elements[0].Path) = ("Sponsor logo", Picture("logo.png", "logo"));
        var package = Package("p", design, null, new LowerThirdEntry { Name = "Kim Lee" });
        var show = Show(new LowerThirdEntry { Name = "Ivy Lee", Photo = "/show/ivy.png" });
        Taken(package, show);
        var here = show.LowerThirds.Designs[0];
        var own = here.Elements[0].Path;
        here.Elements[0].Path = Path.Combine("moved", Path.GetFileName(own));
        Assert.True(Taken(package, show).Nothing);
        LowerThirdsConfig.Fill(here, show.LowerThirds.Entries[0]);
        Assert.True(Taken(package, show).Nothing);

        here.Elements[0].Path = "/show/wrong-sponsor.png";
        var taken = Taken(package, show);
        Assert.Equal(("Opening 2", false, 2), (taken.Design, taken.Here, show.LowerThirds.Designs.Count));
        Assert.Equal(["'Opening' is of this package too and was changed here since: it stays as it is, and the package's comes beside it"], taken.Notes);
        Assert.Equal(own, show.LowerThirds.Designs[1].Elements[0].Path);
    }

    /// <summary>Where a title came from is the show's own: a package made of a taken title says nothing of it, and one that says something is refused.</summary>
    [Fact]
    public void WhereATitleCameFromGoesIntoNoPackage()
    {
        var show = Show();
        var kim = new LowerThirdEntry { Name = "Kim Lee", SheetId = "42", Photo = Picture("a.png", "kim") };
        Taken(Package("p", Design(), null, kim), show);
        var second = Package("q", show.LowerThirds.Designs[0], null, kim);
        var text = File.ReadAllText(Path.Combine(second.Folder, PackageManifest.TitlesFile));
        Assert.DoesNotContain("Origin", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Release", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("'design' has a field this Patterns does not know", Read(second, json => json["design"]!["Origin"] = new JsonObject { ["Release"] = 7 }).Why);
    }

    [Fact]
    public void WhoeverIsMetIsSaidFromWhatToWhatAndNothingMovesUntilThePress()
    {
        var package = Package("p", Design(), new BrandKit { CompanyName = "Theirs", PrimaryColor = "#010203" },
            new LowerThirdEntry { Name = "Kim Lee-Park", Role = "President", SheetId = "42", Photo = Picture("a.png", "kim") },
            new LowerThirdEntry { Name = "Sam Patel", SheetId = "7", Photo = Picture("a.png", "kim") });
        // the id says who it is, whatever the name
        var show = Show(new LowerThirdEntry { Name = "Kim Lee", Role = "Chair", Company = "Acme", SheetId = "42", Photo = "/show/kim.jpg" }, new LowerThirdEntry { Name = "Ivy Lee", SheetId = "9" });
        show.Brand.CompanyName = "Ours";
        var before = JsonUtil.Serialize(show);
        var titles = Opened(package);
        var places = TitlePictures.Places(titles, Media);
        var said = TitlesTaking.Of(titles, places, Into(show));
        Assert.Equal(before, JsonUtil.Serialize(show));
        Assert.False(Directory.Exists(Media));
        Assert.Equal(("", 1, 1), (said.Refusal, said.New, said.Changed));
        var picture = Path.GetFileName(places.Values.Distinct().Single());
        Assert.Equal([$"'Kim Lee': 'Kim Lee' → 'Kim Lee-Park', role 'Chair' → 'President', photograph 'kim.jpg' → '{picture}'", "new: 'Sam Patel'"], said.Changes);
        Assert.Equal([
            "this show's colours are other ones, and the title draws in this show's",
            "whoever has no company is shown with this show's, 'Ours', and in the package with 'Theirs'",
            "'Kim Lee-Park' keeps a company 'Acme' the package has none of: the title is not the approved one for them",
        ], said.Notes);

        // the show moved on after it was said
        show.LowerThirds.Entries[0].Role = "Founder";
        before = JsonUtil.Serialize(show);
        Assert.Equal("the show changed since this was worked out: read it again", TitlesTaking.Run(titles, places, Into(show), said).Refusal);
        Assert.Equal(before, JsonUtil.Serialize(show));

        // the name is here under another number: the ids are not whose they were, and nobody is given somebody's face on a guess
        var crossed = Show(new LowerThirdEntry { Name = "Kim Lee", Role = "Chair", SheetId = "42" }, new LowerThirdEntry { Name = "Kim Lee-Park", SheetId = "9" });
        before = JsonUtil.Serialize(crossed);
        Assert.StartsWith("Could not read the package: ", TitlesTaking.Run(titles, places, Into(crossed), said).Refusal, StringComparison.Ordinal);
        Assert.Equal(before, JsonUtil.Serialize(crossed));

        // a list that cannot be added to refuses the design with it
        var two = Show(new LowerThirdEntry { Name = "Sam Patel", Role = "Host" }, new LowerThirdEntry { Name = "Sam Patel", Role = "Guest" });
        var nameless = Opened(Package("q", Design(), null, new LowerThirdEntry { Name = "Sam Patel", Role = "Chair", Photo = Picture("a.png", "kim") }));
        before = JsonUtil.Serialize(two);
        var refused = TitlesTaking.Run(nameless, TitlePictures.Places(nameless, Media), Into(two), said);
        Assert.StartsWith("Could not read the package: 2 people are called 'Sam Patel' here", refused.Refusal, StringComparison.Ordinal);
        Assert.Equal(before, JsonUtil.Serialize(two));
    }

    /// <summary>The first picture of every package has one name, and two of them may be of one length: each show keeps the face that is somebody's.</summary>
    [Fact]
    public void TwoPackagesWithAPictureOfOneNameAndOneLengthKeepEachItsOwn()
    {
        var kim = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", SheetId = "1", Photo = Picture("a.png", "kim") });
        var ivy = Package("q", Design(), null, new LowerThirdEntry { Name = "Ivy Lee", SheetId = "2", Photo = Picture("b.png", "ivy") });
        Assert.Equal(kim.Manifest.Files[0].Path, ivy.Manifest.Files[0].Path);
        Assert.Equal(kim.Manifest.Files[0].Size, ivy.Manifest.Files[0].Size);
        var show = Show();
        Taken(kim, show);
        Taken(ivy, show);
        Assert.EndsWith("kim", Encoding.UTF8.GetString(File.ReadAllBytes(show.LowerThirds.Entries[0].Photo)), StringComparison.Ordinal);
        Assert.EndsWith("ivy", Encoding.UTF8.GetString(File.ReadAllBytes(show.LowerThirds.Entries[1].Photo)), StringComparison.Ordinal);
    }

    /// <summary>A disk that counts what it is asked for, and stops giving at one of them.</summary>
    private sealed class Disk : ExportDisk
    {
        public List<string> Asked { get; } = new();
        public int FailsAtWrite { get; init; } = int.MaxValue;
        private int _writes;

        public override ExportEntry? At(string folder, string inside)
        {
            Asked.Add(Path.Combine(folder, inside));
            return base.At(folder, inside);
        }

        protected override void Fill(FileStream file, ReadOnlySpan<byte> bytes)
        {
            if (++_writes >= FailsAtWrite) throw new IOException("no more");
            base.Fill(file, bytes);
        }
    }

    [Fact]
    public void ACopyThatEndsHalfWayLeavesTheFolderAsItWas()
    {
        var package = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", Photo = Picture("a.png", "kim") }, new LowerThirdEntry { Name = "Ivy Lee", Photo = Picture("b.png", "ivy") });
        var titles = Opened(package);
        Directory.CreateDirectory(Media);
        File.WriteAllText(Path.Combine(Media, "mine.png"), "mine");
        string[] There() => Directory.GetFiles(Media).Select(f => Path.GetFileName(f)!).Order().ToArray();
        var full = TitlePictures.Copy(package.Folder, titles, Media, SizeOf, disk: new Disk { FailsAtWrite = 2 });
        Assert.Equal(("the disk did not give or take a picture", 0), (full.Trouble, full.Made));
        Assert.Equal(["mine.png"], There());

        var held = 0;
        Assert.Throws<OperationCanceledException>(() => TitlePictures.Copy(package.Folder, titles, Media, SizeOf, () =>
        {
            if (++held == 5) throw new OperationCanceledException();
        }));
        Assert.Equal(["mine.png"], There());

        // a picture that is another one by now, though as long
        var second = Path.Combine(package.Folder, titles.Pictures[1].Path);
        var bytes = File.ReadAllBytes(second);
        bytes[^1] ^= 1;
        File.WriteAllBytes(second, bytes);
        Assert.Equal($"'{titles.Pictures[1].Path}' is not the file it was when the package was checked: check it again", TitlePictures.Copy(package.Folder, titles, Media, SizeOf).Trouble);
        Assert.Equal(["mine.png"], There());
        bytes[^1] ^= 1;
        File.WriteAllBytes(second, bytes);

        // something else has the name, and stays
        var name = TitlePictures.NameOf(titles.Pictures[1]);
        File.WriteAllText(Path.Combine(Media, name), "not it");
        Assert.Equal($"the show's media folder has something else called '{name}': it is moved away by hand first", TitlePictures.Copy(package.Folder, titles, Media, SizeOf).Trouble);
        Assert.Equal(new[] { "mine.png", name }.Order(), There());
        Assert.Equal("not it", File.ReadAllText(Path.Combine(Media, name)));
        File.Delete(Path.Combine(Media, name));

        // what was there before is not this copy's to take away
        Assert.Equal(2, TitlePictures.Copy(package.Folder, titles, Media, SizeOf).Made);
        var again = TitlePictures.Copy(package.Folder, titles, Media, SizeOf);
        again.Undo();
        Assert.Equal(3, There().Length);
    }

    /// <summary>
    /// A picture that does not open, one larger than any title opens, and several that are it together: found before a file is copied, on the thread
    /// that copies. Somebody's photograph takes the place of the design's own, and is not counted beside it.
    /// </summary>
    [Fact]
    public void APictureThatWouldNotDrawIsFoundBeforeOneIsCopied()
    {
        var design = Design();
        design.Elements.Add(new LowerThirdElement { Name = "Light", Kind = LowerThirdElementKind.Image, Path = Picture("light.png", "light 10000x10000") });
        design.Elements[0].Path = Picture("own.png", "own 10000x10000");
        string Said(string name, string holds)
        {
            var package = Package(name, design, null, new LowerThirdEntry { Name = "Kim Lee", Photo = Picture("kim.png", "kim") }, new LowerThirdEntry { Name = "Ivy Lee", Photo = Picture(name + ".png", holds) }, new LowerThirdEntry { Name = "Sam Patel" });
            var titles = Opened(package);
            var asked = 0;
            var copy = TitlePictures.Copy(package.Folder, titles, Media, SizeOf, () => asked++);
            Assert.Equal(copy.Trouble.Length == 0 ? 1 + 2 * titles.Pictures.Count : asked, asked);
            var one = titles.People[1].Photo;
            return copy.Trouble.Replace(one, "it", StringComparison.Ordinal);
        }
        Assert.Equal("'it' is no picture, or holds more than its pixels", Said("broken", "ivy broken"));
        Assert.Equal("'it' is 16000x16000, 256 megapixels, and this machine keeps at most 200 of a title for the air: ask whoever made it for smaller pictures", Said("large", "ivy 16000x16000"));
        Assert.Equal("one title of it opens 201 megapixels, and this machine keeps at most 200 of a title for the air: ask whoever made it for smaller pictures", Said("together", "ivy 10100x10000"));
        Assert.False(Directory.Exists(Media));
        Assert.Equal("", Said("just", "ivy 9900x10000"));
        Assert.Equal(4, Directory.GetFiles(Media).Length);
    }

    /// <summary>The limit is the machine's, and the count is one too: past either, each picture puts another out and all of them are opened on every frame.</summary>
    [Fact]
    public void ATitleOpensNoMoreThanTheMachineKeeps()
    {
        var design = Design();
        design.Elements.Add(new LowerThirdElement { Name = "Light", Kind = LowerThirdElementKind.Image, Path = Picture("light.png", "light 6000x5000") });
        var package = Package("p", design, null, new LowerThirdEntry { Name = "Kim Lee", Photo = Picture("kim.png", "kim 6000x5000") });
        Assert.Equal("one title of it opens 60 megapixels, and this machine keeps at most 58 of a title for the air: ask whoever made it for smaller pictures", TitlePictures.Copy(package.Folder, Opened(package), Media, SizeOf, most: 58_800_000).Trouble);
        Assert.False(Directory.Exists(Media));
        Assert.Equal((128, 256, 512), (Kept(4_096), Kept(16_384), Kept(65_536)));
        static long Kept(double machine) => MemoryBudget.TitlePixels(MemoryBudget.PictureCacheBytes(machine)) * 4 / (1024 * 1024);
        // a photograph of 24 megapixels over a 4K plate, on the smallest machine there is
        Assert.InRange(6000 * 4000 + 3840 * 2160, 1, MemoryBudget.TitlePixels(MemoryBudget.PictureCacheBytes(4_096)));

        design = Design();
        for (var i = 0; i < MemoryBudget.PictureCapacity; i++) design.Elements.Add(new LowerThirdElement { Name = $"Light {i}", Kind = LowerThirdElementKind.Image, Path = Picture($"light{i}.png", $"light {i} 10x10") });
        package = Package("q", design, null, new LowerThirdEntry { Name = "Kim Lee", Photo = Picture("kim.png", "kim 10x10") });
        Assert.Equal("one title of it opens 33 pictures, and at most 32 are kept for the air: ask whoever made it for fewer", TitlePictures.Copy(package.Folder, Opened(package), Media, SizeOf).Trouble);
    }

    /// <summary>The titles' file of a package with something else in it, as somebody could have written it and listed it.</summary>
    private static (PackageTitlesFile? Titles, string Why) Read((string Folder, PackageManifest Manifest) package, Action<JsonNode> change, PackageManifest? manifest = null, CancellationToken stop = default)
    {
        var json = JsonNode.Parse(File.ReadAllBytes(Path.Combine(package.Folder, PackageManifest.TitlesFile)))!;
        change(json);
        return PackageTitlesFile.Read(Encoding.UTF8.GetBytes(json.ToJsonString()), manifest ?? package.Manifest, HashOf(package.Manifest), stop);
    }

    /// <summary>
    /// Two brackets in a list are an element of the title with everything it can have, a thousand times as much: they are counted in the file, all lists
    /// together, before one of them is made.
    /// </summary>
    [Fact]
    public void AListOfNothingsIsCountedBeforeOneIsMade()
    {
        var package = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", SheetId = "42", Photo = Picture("kim.png", "kim") });
        static JsonArray Nothings(int many) => new([.. Enumerable.Range(0, many).Select(_ => new JsonObject())]);
        const string why = "'design' has more than 10000 things in its lists";
        foreach (var fill in new Action<JsonNode>[]
        {
            d => d["Elements"] = Nothings(350_000),
            d => d["Layouts"] = Nothings(10_001),
            // each list is short, and they are ten thousand of them
            d => d["Layouts"] = new JsonArray([.. Enumerable.Range(0, 200).Select(_ => new JsonObject { ["Places"] = Nothings(100) })]),
        })
        {
            var had = GC.GetAllocatedBytesForCurrentThread();
            var titles = Read(package, json => fill(json["design"]!));
            Assert.Equal((null, why), titles);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - had, 1, 500L * 1024 * 1024);
        }

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => Read(package, _ => { }, stop: stop.Token));
    }

    /// <summary>
    /// What is read in a second is drawn anew for every frame of the show: a title has no more elements than a machine draws in time, and fewer still of those
    /// that are worked out for every frame.
    /// </summary>
    [Fact]
    public void ATitleHasNoMoreElementsThanAreDrawnInTime()
    {
        var package = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", SheetId = "42", Photo = Picture("kim.png", "kim") });
        (PackageTitlesFile? Titles, string Why) Of(int many, Func<int, LowerThirdElementKind> kind) => Read(package, json =>
        {
            var bar = json["design"]!["Elements"]!.AsArray().First(e => (string)e!["Path"]! == "")!;
            json["design"]!["Elements"] = new JsonArray([.. Enumerable.Range(0, many).Select(i =>
            {
                var one = bar.DeepClone();
                (one["Id"], one["Kind"]) = (i.ToString(System.Globalization.CultureInfo.InvariantCulture), kind(i).ToString());
                return one;
            })]);
        });
        static LowerThirdElementKind Moving(int i) => i % 2 == 0 ? LowerThirdElementKind.Particles : LowerThirdElementKind.Fractal;

        Assert.Equal((null, "the title has 101 elements, and at most 100 are drawn on the air"), Of(101, _ => LowerThirdElementKind.Bar));
        Assert.Equal((null, "9 elements of the title are worked out anew for every frame, as particles are, and at most 8 are drawn on the air"), Of(9, Moving));
        var (titles, why) = Of(100, i => i < 8 ? Moving(i) : LowerThirdElementKind.Bar);
        Assert.True(titles is not null, why);
    }

    /// <summary>Ten thousand people, and a title of ten thousand elements with a picture each: what one title opens is worked out once for the title and once for each of them, not once for every two. By what is allocated: there each picture of a person takes a list of all of them anew.</summary>
    [Fact]
    public void TheHeaviestTitleOfManyIsFoundAtOnce()
    {
        const int many = ExportLimits.People, faces = 2_000;
        static string Id(int i) => i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var package = Package("p", Design(), null, [.. Enumerable.Range(0, faces).Select(i => new LowerThirdEntry { Name = "Kim Lee", SheetId = Id(i), Photo = Picture($"{i}.png", $"face {i} 10x10") })]);
        var output = package.Manifest.Media.Outputs[0];
        var manifest = package.Manifest with { Media = package.Manifest.Media with { Outputs = Enumerable.Range(0, many).Select(i => output with { Person = ExportNames.PersonFolder(i + 1, Id(i)) }).ToList() } };
        static JsonArray Many(JsonArray of, string id, string prefix) => new([.. Enumerable.Range(0, many).Select(i =>
        {
            var one = of[i % of.Count]!.DeepClone();
            one[id] = prefix + Id(i);
            return one;
        })]);
        var (titles, why) = Read(package, json =>
        {
            json["people"] = Many(json["people"]!.AsArray(), "id", "");
        }, manifest);
        Assert.True(titles is not null, why);
        // a file with so many elements is refused before this, and what is held here is held whatever may be read
        var design = titles!.Design;
        design.Elements.Clear();
        for (var i = 0; i < many; i++) design.Elements.Add(new LowerThirdElement { Name = "Light", Kind = LowerThirdElementKind.Image, Path = titles.People[i].Photo });
        Assert.Equal((many, many, faces), (titles!.People.Count, titles.Design.Elements.Count, titles.Pictures.Count));
        var had = GC.GetAllocatedBytesForCurrentThread();
        var trouble = TitlePictures.Copy(package.Folder, titles, Media, SizeOf).Trouble;
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - had, 1, 100L * 1024 * 1024);
        Assert.Equal("one title of it opens 2000 pictures, and at most 32 are kept for the air: ask whoever made it for fewer", trouble);
    }

    /// <summary>Every preset, with everything a design can have, is what the reader takes: it refuses nothing that is written here.</summary>
    [Fact]
    public void WhatIsWrittenHereIsReadHere()
    {
        foreach (var preset in LowerThirdPresets.Names)
        {
            var design = LowerThirdPresets.Create(preset);
            (design.Timed, design.HoldMs, design.DateText, design.TimeText) = (true, 500, "12 May", "19:00");
            foreach (var e in design.Elements.Where(e => e.Kind is LowerThirdElementKind.Media)) e.Path = Picture("still.png", "still");
            LowerThirdDesigner.AddLayout(design, LowerThirdShape.Tall);
            design.Elements.Add(new LowerThirdElement { Name = "Motes", Kind = LowerThirdElementKind.Particles, LineBreaks = 1 });
            design.Elements.Add(new LowerThirdElement { Name = "Smoke", Kind = LowerThirdElementKind.Fractal });
            var titles = Opened(Package("p-" + preset, design, new BrandKit { CompanyName = "Größe & Söhne" }, new LowerThirdEntry { Name = "Zoë 🎤", Photo = Picture("z.png", "zoe") }));
            Assert.Equal(design.Elements.Count, titles.Design.Elements.Count);
            Assert.Equal(design.Layouts!.Count, titles.Design.Layouts!.Count);
            Assert.Equal(("Größe & Söhne", "Zoë 🎤"), (titles.Brand.CompanyName, titles.People[0].Name));
        }
    }

    public static TheoryData<string, string, string> Strangers() => new()
    {
        { "version", "2", "made by a newer Patterns: version 2, and this one knows 1. The pictures can still be played" },
        { "schema", "9999", $"made by a newer Patterns: a show of schema 9999, and this one knows {ShowState.CurrentSchemaVersion}. The pictures can still be played" },
        { "schema", "0", "'schema' is no number a package has" },
        { "kind", "\"patterns show\"", "the titles are another kind of file" },
        { "more", "1", "the titles: it has a field this Patterns does not know" },
        { "design.Elements[1].FontSizePx", "601", "'design.Elements[1].FontSizePx' has a value that no title of this version has" },
        { "design.InMs", "-1", "'design.InMs' has a value that no title of this version has" },
        { "design.InMs", "1.5", "'design' has a value or a word that no title of this version has, at 'InMs'" },
        { "design.Anchor", "\"Nowhere\"", "'design' has a value or a word that no title of this version has, at 'Anchor'" },
        { "design.Name", "null", "'design.Name' is null, which nothing in a title is" },
        { "design.Elements[1]", "null", "'design.Elements[1]' is null, which nothing in a title is" },
        { "design.PreviewText", "\"x\"", "'design' has a field this Patterns does not know" },
        { "design.Elements[1].Fractal.AudioDevice", "\"Microphone\"", "'design.Elements[1].Fractal' has a field this Patterns does not know" },
        { "design.Elements[1].TextKind", "\"Time\"", "'design.Elements[1]' shows the time of day, which no picture in a package was made with" },
        { "design.Elements[1].Text", "\"C:\\\\show\\\\list.txt\"", "'design.Elements[1]' holds a path of a computer" },
        { "design.Elements[1].Path", "\"desk/pictures/0001.png\"", "'design.Elements[1]' is no picture and names one" },
        { "design.Elements[0].Path", "\"/etc/hostname\"", "'design.Elements[0]' shows something that is not a picture of the package" },
        { "design.Elements[0].Path", "\"\\\\\\\\server\\\\share\\\\a.png\"", "'design.Elements[0]' shows something that is not a picture of the package" },
        { "design.Elements[0].Path", "\"desk/pictures/0002.png\"", "'design.Elements[0]' shows something that is not a picture of the package" },
        { "design.Elements[0].Path", "\"desk/pictures/../titles.json\"", "'design.Elements[0]' shows something that is not a picture of the package" },
        { "design.Elements[0].Path", "\"media/clip.mp4\"", "'design.Elements[0]' shows something that is not a picture of the package" },
        { "brand.LogoPath", "\"C:\\\\logo.png\"", "the logo shows something that is not a picture of the package" },
        { "brand.CompanyName", "null", "'brand.CompanyName' is null, which nothing in a title is" },
        { "people", "[]", "the titles are of other people than the pictures" },
        { "people[0].id", "\"43\"", "the titles are of other people than the pictures" },
        { "people[0].id", "\"../x\"", "'people[0].id': " + PersonIds.Rule },
        { "people[0].name", "\" \"", "'people[0]' has no name" },
        { "people[0].role", "3", "'people[0].role' is no text" },
        { "people[0].holdBack", "\"yes\"", "'people[0].holdBack' is neither true nor false" },
        { "people[0].picture", "\"\\\\\\\\server\\\\share\\\\a.png\"", "'people[0]' shows something that is not a picture of the package" },
        { "people[0].note", "\"x\"", "'people[0]': it has a field this Patterns does not know" },
    };

    [Theory]
    [MemberData(nameof(Strangers))]
    public void AStrangersTitlesAreRefusedWholeAndNoDiskIsAsked(string at, string value, string words)
    {
        var package = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", SheetId = "42", Photo = Picture("a.png", "kim") });
        var file = Path.Combine(package.Folder, PackageManifest.TitlesFile);
        var json = JsonNode.Parse(File.ReadAllBytes(file))!;
        JsonNode node = json;
        var steps = at.Replace("[", ".[", StringComparison.Ordinal).Split('.');
        foreach (var step in steps[..^1]) node = step[0] == '[' ? node[int.Parse(step[1..^1], System.Globalization.CultureInfo.InvariantCulture)]! : node[step]!;
        if (steps[^1] is ['[', ..] last) node[int.Parse(last[1..^1], System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value);
        else node[steps[^1]] = JsonNode.Parse(value);
        var disk = new Disk();
        new Files(package.Folder).Write(PackageManifest.TitlesFile, Encoding.UTF8.GetBytes(json.ToJsonString()));
        var bytes = File.ReadAllBytes(file);
        var manifest = package.Manifest with { Files = package.Manifest.Files.Where(f => f.Path != PackageManifest.TitlesFile).Append(new PackageFile(PackageManifest.TitlesFile, bytes.Length, PackageManifest.HashOf(bytes))).ToList() };
        var (titles, why) = PackageTitlesFile.Open(package.Folder, manifest, HashOf(manifest), disk);
        Assert.Null(titles);
        Assert.Equal(words, why);
        Assert.Equal([Path.Combine(package.Folder, PackageManifest.TitlesFile)], disk.Asked);
    }

    [Fact]
    public void TitlesThatAreNoFileOfThisPackageAreRefused()
    {
        var package = Package("p", Design(), null, new LowerThirdEntry { Name = "Kim Lee", Photo = Picture("a.png", "kim") });
        var file = Path.Combine(package.Folder, PackageManifest.TitlesFile);
        var text = File.ReadAllText(file);
        File.WriteAllText(file, text.Replace("Kim Lee", "Kim Low", StringComparison.Ordinal));
        Assert.Equal("'desk/titles.json' is not the file it was when the package was checked: check it again", PackageTitlesFile.Open(package.Folder, package.Manifest, HashOf(package.Manifest)).Why);
        string Why(string json) => PackageTitlesFile.Read(Encoding.UTF8.GetBytes(json), package.Manifest, HashOf(package.Manifest)).Why;
        Assert.Equal("the titles are no JSON a package has, or say one thing twice", Why(text.Replace("\"version\": 1,", "\"version\": 1, \"version\": 1,", StringComparison.Ordinal)));
        Assert.Equal("the titles are no JSON a package has, or say one thing twice", Why(text[..^20]));
        Assert.Equal("the titles: not what a package has there", Why("[]"));
        Assert.Equal("the titles are no JSON a package has, or say one thing twice", Why(text.Replace("\"role\": \"\"", "\"role\": \"\\ud800\"", StringComparison.Ordinal)));
        Assert.Equal("the titles are longer than 16 MB", PackageTitlesFile.Read(new byte[PackageLimits.Titles + 1], package.Manifest, HashOf(package.Manifest)).Why);
        Assert.Equal("", Why(text));
    }
}
