using System.Reflection;
using System.Text;
using System.Text.Json;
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
/// A package's titles hold what the set's pictures show and the words that make them, and nothing else of the desk they come from:
/// no note to oneself, no folder, no sound device, nobody who is not in the set and no picture nobody saw.
/// </summary>
public sealed class PackageTitlesTests : IDisposable
{
    private const string Canary = "Quillfeather";

    private readonly TempFolder _dir = TempRun.Folder("lt-package-titles-");

    public void Dispose() => _dir.Dispose();

    /// <summary>Where the files of a package land, in the order they are written in.</summary>
    private sealed class Files : IExportFiles
    {
        public List<(string Path, byte[] Bytes)> All { get; } = new();

        public void Write(string path, ReadOnlySpan<byte> bytes) => All.Add((path, bytes.ToArray()));

        public string Titles => Encoding.UTF8.GetString(All.Single(f => f.Path == PackageManifest.TitlesFile).Bytes);

        public string[] Pictures => All.Where(f => f.Path != PackageManifest.TitlesFile).Select(f => f.Path + " " + Encoding.UTF8.GetString(f.Bytes)).ToArray();
    }

    private static ExportSize? SizeOf(string path) => path.EndsWith(".png", StringComparison.Ordinal) ? new ExportSize(400, 300) : null;

    private static ExportPlan Plan(ExportRequest asked)
    {
        var plan = ExportPlan.Of(asked, new ExportProbes(_ => new TextVerdict("", Failed: false, FamilyFound: true, OverPx: 0), SizeOf, (_, _, _, _) => new EdgeVerdict("", false)));
        Assert.True(plan.Ready, string.Join("; ", plan.Refusals.Select(r => r.Words)));
        return plan;
    }

    private ExportRequest Ask(LowerThirdDesign design, BrandKit? brand = null, params LowerThirdEntry[] people) => new()
    {
        Design = design,
        Brand = brand ?? new BrandKit(),
        People = people.Length > 0 ? people : [new LowerThirdEntry { Name = "Alex Morgan", SheetId = "7" }],
        Folder = _dir,
        Name = "set",
    };

    private static PackageTitles Titles(ExportRequest asked) => PackageTitles.Of(Plan(asked), asked, SizeOf);

    private static Files Written(ExportRequest asked)
    {
        var titles = Titles(asked);
        Assert.True(titles.Refusals.Count == 0, string.Join("; ", titles.Refusals.Select(r => r.Words)));
        var files = new Files();
        titles.Write(files, File.ReadAllBytes);
        return files;
    }

    /// <summary>A picture's file whose bytes are its own words.</summary>
    private string Picture(string name, string? holds = null)
    {
        var path = Path.Combine(_dir, name + ".png");
        File.WriteAllText(path, holds ?? "pixels of " + name);
        return path;
    }

    private static LowerThirdDesign Design(params LowerThirdElement[] elements)
    {
        var d = new LowerThirdDesign { Name = "Clean" };
        foreach (var e in elements.Length > 0 ? elements : [new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name }]) d.Elements.Add(e);
        return d;
    }

    private static LowerThirdElement Image(string name, string path, bool enabled = true) => new() { Name = name, Kind = LowerThirdElementKind.Image, Path = path, Enabled = enabled };

    // ---- the lists ------------------------------------------------------------------------------------

    /// <summary>Every type a title is made of, from the three whole things that go into a package.</summary>
    private static HashSet<Type> Reached()
    {
        var reached = new HashSet<Type>();
        var next = new Stack<Type>([typeof(LowerThirdDesign), typeof(BrandKit), typeof(LowerThirdEntry)]);
        while (next.TryPop(out var type))
        {
            if (!reached.Add(type)) continue;
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                foreach (var of in p.PropertyType.GetGenericArguments().Append(p.PropertyType).Where(t => t.IsClass && t.Namespace?.StartsWith("Patterns", StringComparison.Ordinal) == true && !t.IsGenericType)) next.Push(of);
            }
        }
        return reached;
    }

    private static IEnumerable<PropertyInfo> TextsOf(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && (p.PropertyType == typeof(string) || typeof(IEnumerable<string>).IsAssignableFrom(p.PropertyType)));

    [Fact]
    public void EveryTextOfTheModelIsOnOneOfTheThreeLists()
    {
        var types = Reached();
        Assert.Superset(new HashSet<Type> { typeof(LowerThirdElement), typeof(LowerThirdKeyframe), typeof(LowerThirdLayout), typeof(LowerThirdPlace), typeof(ParticleOptions), typeof(FractalOptions) }, types);
        var texts = types.SelectMany(t => TextsOf(t).Select(p => (t, p.Name))).OrderBy(t => t.t.Name, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
        var decided = PackageTexts.Fates.Keys.OrderBy(t => t.Of.Name, StringComparer.Ordinal).ThenBy(t => t.Text, StringComparer.Ordinal).Select(t => (t.Of, t.Text)).ToList();
        // a text nobody decided on is written into no package: say here what becomes of it
        Assert.Equal(texts, decided);
    }

    /// <summary>Each text of the model with a word of its own in it: what is carried is there, and of the rest not one.</summary>
    [Fact]
    public void WhatIsCarriedIsThereAndNothingElseIs()
    {
        // the words that must be what they are for the title to be drawn at all
        var logo = Picture("the-logo");
        var face = Picture("a-face");
        var design = Design(
            new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name },
            Image("Photo", face),
            new LowerThirdElement { Name = "Logo", Kind = LowerThirdElementKind.Logo },
            new LowerThirdElement { Name = "When", TextKind = LowerThirdTextKind.DateAndTime },
            new LowerThirdElement { Name = "Line" });
        design.Layouts = [new LowerThirdLayout { Shape = LowerThirdShape.Tall, Places = { new LowerThirdPlace() } }];
        var brand = new BrandKit();
        var person = new LowerThirdEntry { Photo = face };
        var marks = new Dictionary<string, bool>(StringComparer.Ordinal);
        var n = 0;
        void Mark(object of)
        {
            foreach (var p in TextsOf(of.GetType()))
            {
                var fate = PackageTexts.Fates[(of.GetType(), p.Name)];
                // a place is of an element, and a file is of a picture that is there: the rest is anything
                if (of is LowerThirdPlace || p.Name is nameof(LowerThirdElement.Path) or nameof(LowerThirdEntry.Photo) or nameof(BrandKit.LogoPath)) continue;
                var mark = $"{Canary}{++n:000}{of.GetType().Name}{p.Name}";
                if (of is LowerThirdEntry && p.Name == nameof(LowerThirdEntry.SheetId)) mark = $"{Canary}{n:000}";
                p.SetValue(of, mark);
                // an element's words go along where they are what it shows, and the name of one that shows a picture, which may be the picture's, nowhere
                marks.Add(mark, fate == PackageFate.Carried && (p.Name != nameof(LowerThirdElement.Name) || of is not LowerThirdElement { Kind: LowerThirdElementKind.Image }) && (p.Name != nameof(LowerThirdElement.Text) || of is not LowerThirdElement || of == design.Elements[^1]));
            }
        }
        foreach (var e in design.Elements)
        {
            foreach (var of in new object[] { e, e.Particles, e.Fractal }) Mark(of);
        }
        design.Elements[1].Name = "Photo " + design.Elements[1].Name;
        design.Layouts[0].Places[0].ElementId = design.Elements[0].Id;
        Mark(design);
        Mark(brand);
        Mark(person);
        brand.LogoPath = logo;

        var files = Written(Ask(design, brand, person) with { Library = [new LowerThirdEntry { Name = Canary + "Other", Note = Canary + "Other" }] });
        var whole = files.Titles;
        Assert.True(marks.Count > 60);
        foreach (var (mark, goes) in marks) Assert.True(whole.Contains(mark, StringComparison.Ordinal) == goes, $"{mark} goes along: {goes}");
        foreach (var secret in new[] { Canary + "Other", _dir.ToString()!, "a-face", "the-logo", person.Id, design.Id }) Assert.DoesNotContain(secret, whole, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["desk/pictures/0001.png pixels of the-logo", "desk/pictures/0002.png pixels of a-face"], files.Pictures);
    }

    // ---- what is in it -------------------------------------------------------------------------------

    [Fact]
    public void ItReadsBackAsTheTitleTheBrandAndThePeopleOfTheSet()
    {
        var design = Design(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name }, Image("Photo", Picture("stand-in")), Image("Crest", Picture("badge")));
        (design.PersonName, design.PersonRole, design.Company) = ("Sample Person", "Sample Role", "Sample Company");
        design.Elements[1].In.Add(new LowerThirdKeyframe { U = 0.25, X = 12, Ease = EaseKind.Bounce });
        var asked = Ask(design, new BrandKit { CompanyName = "Acme", PrimaryColor = "#010203" },
            new LowerThirdEntry { Name = "Alex Morgan", Role = "Chair", Company = "Acme", SheetId = "1042", Photo = Picture("alex") },
            new LowerThirdEntry { Name = "Kim Lee", Note = "the winner" },
            new LowerThirdEntry { Name = "Sam Patel", HoldBack = true }) with { Chosen = [1, 3] };
        var before = JsonUtil.Serialize(asked.Design) + JsonUtil.Serialize(asked.Brand) + JsonUtil.Serialize(asked.People);
        var files = Written(asked);
        Assert.Equal(before, JsonUtil.Serialize(asked.Design) + JsonUtil.Serialize(asked.Brand) + JsonUtil.Serialize(asked.People));

        Assert.Equal(["desk/pictures/0001.png pixels of stand-in", "desk/pictures/0002.png pixels of badge", "desk/pictures/0003.png pixels of alex"], files.Pictures);
        Assert.Equal(PackageManifest.TitlesFile, files.All[^1].Path);
        Assert.EndsWith("}\n", files.Titles, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', files.Titles);
        var root = JsonNode.Parse(files.Titles)!;
        Assert.Equal(["kind", "version", "schema", "design", "brand", "people"], root.AsObject().Select(f => f.Key));
        Assert.Equal(("patterns titles", 1, ShowState.CurrentSchemaVersion), ((string)root["kind"]!, (int)root["version"]!, (int)root["schema"]!));
        Assert.Equal("""[{"id":"1042","name":"Alex Morgan","role":"Chair","company":"Acme","holdBack":false,"picture":"desk/pictures/0003.png"},{"id":null,"name":"Sam Patel","role":"","company":"","holdBack":true,"picture":""}]""", root["people"]!.ToJsonString());
        Assert.DoesNotContain("Kim", files.Titles, StringComparison.Ordinal);

        // as the show has them, but for what is said here
        var back = JsonUtil.Deserialize<LowerThirdDesign>(root["design"]!.ToJsonString())!;
        Assert.Equal(("", "", ""), (back.PersonName, back.PersonRole, back.Company));
        Assert.Equal(["", "desk/pictures/0001.png", "desk/pictures/0002.png"], back.Elements.Select(e => e.Path));
        (back.Id, back.PersonName, back.PersonRole, back.Company) = (design.Id, design.PersonName, design.PersonRole, design.Company);
        Assert.Equal("Image", back.Elements[2].Name);
        back.Elements[2].Name = design.Elements[2].Name;
        for (var i = 0; i < 3; i++) back.Elements[i].Path = design.Elements[i].Path;
        Assert.Equal(JsonUtil.Serialize(design), JsonUtil.Serialize(back));
        Assert.Equal(JsonUtil.Serialize(asked.Brand), JsonUtil.Serialize(JsonUtil.Deserialize<BrandKit>(root["brand"]!.ToJsonString())!));
    }

    [Fact]
    public void TwoWithOnePhotographAreOneFileAndSoAreTwoFilesOfOnePicture()
    {
        var one = Picture("one");
        var asked = Ask(Design(Image("Photo", "")), null,
            new LowerThirdEntry { Name = "Alex Morgan", Photo = one }, new LowerThirdEntry { Name = "Kim Lee", Photo = one }, new LowerThirdEntry { Name = "Sam Patel", Photo = Picture("again", "pixels of one") }, new LowerThirdEntry { Name = "Ivy Lee", Photo = Picture("two") });
        var titles = Titles(asked);
        Assert.Equal(3, titles.SourcePictures.Count);
        Assert.Equal((3 * 400 * 300, 3 * 400 * 300 * 3 / 2), (titles.PicturePixels, titles.PictureBytes));
        var files = Written(asked);
        Assert.Equal(["desk/pictures/0001.png pixels of one", "desk/pictures/0002.png pixels of two"], files.Pictures);
        Assert.Equal(["desk/pictures/0001.png", "desk/pictures/0001.png", "desk/pictures/0001.png", "desk/pictures/0002.png"], JsonNode.Parse(files.Titles)!["people"]!.AsArray().Select(p => (string)p!["picture"]!));
        // and the same again
        var again = Written(asked);
        Assert.Equal(files.All.Select(f => (f.Path, Convert.ToHexString(f.Bytes))), again.All.Select(f => (f.Path, Convert.ToHexString(f.Bytes))));
    }

    /// <summary>Whoever was put into the title on this desk is in the package as one of its people or not at all.</summary>
    [Fact]
    public void WhoeverIsInTheTitleHereIsNotItsPictureInThePackage()
    {
        var design = Design(Image("Photo", Picture("own")));
        LowerThirdsConfig.Fill(design, new LowerThirdEntry { Name = Canary, Photo = Picture(Canary) });
        var files = Written(Ask(design, null, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") }, new LowerThirdEntry { Name = "Sam Patel" }));
        Assert.Equal(["desk/pictures/0001.png pixels of own", "desk/pictures/0002.png pixels of alex"], files.Pictures);
        var element = JsonNode.Parse(files.Titles)!["design"]!["Elements"]![0]!.AsObject();
        Assert.Equal("desk/pictures/0001.png", (string)element["Path"]!);
        Assert.DoesNotContain("Covered", element.Select(p => p.Key));
        Assert.DoesNotContain(Canary, files.Titles, StringComparison.Ordinal);

        // everybody has a photograph: the picture that stays here is the design's own, and one it has not is not spoken of
        var all = new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") };
        Assert.Equal(["'Photo': everybody has a photograph, so the design's own picture stays here"], Titles(Ask(design, null, all)).Notes.Select(n => n.Words));
        var none = Design(Image("Photo", ""));
        LowerThirdsConfig.Fill(none, all);
        Assert.Empty(Titles(Ask(none, null, all)).Notes);
    }

    // ---- what stays behind ----------------------------------------------------------------------------

    [Fact]
    public void APictureNobodySeesStaysAndItsPathWithIt()
    {
        var hidden = Image("Backdrop", Picture("hidden"), enabled: false);
        var changed = new LowerThirdElement { Name = "Was a picture", Kind = LowerThirdElementKind.Bar, Path = Picture("left-behind") };
        var brand = new BrandKit { LogoPath = Picture("unused-logo") };
        var asked = Ask(Design(Image("Photo", Picture("somebody")), hidden, changed), brand, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") });
        var titles = Titles(asked);
        Assert.Equal(["'Photo': everybody has a photograph, so the design's own picture stays here", "'Backdrop' is hidden: its picture stays here"], titles.Notes.Select(n => n.Words));
        Assert.All(titles.Notes, n => Assert.Equal("", n.Listed));
        var files = Written(asked);
        Assert.Equal(["desk/pictures/0001.png pixels of alex"], files.Pictures);
        var root = JsonNode.Parse(files.Titles)!;
        Assert.Equal(["", "", ""], root["design"]!["Elements"]!.AsArray().Select(e => (string)e!["Path"]!));
        Assert.Equal("", (string)root["brand"]!["LogoPath"]!);
        Assert.DoesNotContain("left-behind", files.Titles, StringComparison.Ordinal);
    }

    /// <summary>
    /// A picture is called after its file when it is placed: what stays here would have gone along by name, and so would the name of the file that was there before
    /// it. So would the words of an element that was the operator's own line once and shows the person's name now. The pictures go along as what they are.
    /// </summary>
    [Fact]
    public void AnElementCalledAfterItsFileAndWordsNobodySeesStayHere()
    {
        var hidden = Image("Image", "", enabled: false);
        LowerThirdDesigner.PlaceFile(hidden, Picture(Canary + " Winner"));
        Assert.Equal(Canary + " Winner", hidden.Name);
        var shown = Image("Image", "");
        LowerThirdDesigner.PlaceFile(shown, Picture(Canary + " Backdrop"));
        // named after somebody, and holding another file or none by now
        var moved = Image(Canary + " stood here", Picture("badge-2026"));
        var emptied = Image(Canary, "", enabled: false);
        var clip = new LowerThirdElement { Name = Canary + " walks on", Kind = LowerThirdElementKind.Media, Path = Picture("loop") };
        var name = new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name, Text = Canary + " wins at nine" };
        var asked = Ask(Design(name, Image("Photo", ""), shown, hidden, moved, emptied, clip), null, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") });
        Assert.Equal([$"'{Canary} Winner' is hidden: its picture stays here"], Titles(asked).Notes.Select(n => n.Words));
        var files = Written(asked);
        Assert.DoesNotContain(Canary, files.Titles, StringComparison.Ordinal);
        Assert.Equal(["Name", "Photo", "Image", "Image 2", "Image 3", "Image 4", "Media"], Names(files));
        Assert.Equal(Canary + " Winner", hidden.Name);

        // the place of the photographs is found by a word in its name, and is found by it there
        var portrait = Image("Image", "");
        LowerThirdDesigner.PlaceFile(portrait, Picture("Portrait " + Canary));
        asked = Ask(Design(name, Image("Badge", Picture("badge")), portrait), null, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") });
        files = Written(asked);
        Assert.DoesNotContain(Canary, files.Titles, StringComparison.Ordinal);
        Assert.Equal(["Name", "Image", "Photo"], Names(files));
    }

    private static IEnumerable<string> Names(Files files) => JsonNode.Parse(files.Titles)!["design"]!["Elements"]!.AsArray().Select(e => (string)e!["Name"]!);

    /// <summary>An element that is called after its file is called after the next one, and one an operator named keeps the name.</summary>
    [Fact]
    public void TheNameOfAFileGoesWithTheFile()
    {
        var e = Image("Image", "");
        foreach (var file in new[] { "Kim Winner", "backdrop" })
        {
            LowerThirdDesigner.PlaceFile(e, Picture(file));
            Assert.Equal(file, e.Name);
        }
        e.Name = "Badge";
        LowerThirdDesigner.PlaceFile(e, Picture("another"));
        Assert.Equal("Badge", e.Name);
    }

    /// <summary>The place of the photographs is found by a word in its name. Where that word was its file's, another file leaves it the place, and leaves the name of the first behind.</summary>
    [Theory]
    [InlineData("headshot", "silhouette")]
    [InlineData("portrait placeholder", "blank")]
    public void ThePlaceOfThePhotographsStaysThatWhateverFileIsPutThere(string first, string then)
    {
        var (back, place) = (Image("Image", ""), Image("Image", ""));
        LowerThirdDesigner.PlaceFile(back, Picture("backplate"));
        LowerThirdDesigner.PlaceFile(place, Picture(first));
        var design = Design(back, place);
        LowerThirdDesigner.PlaceFile(place, Picture(then));
        Assert.Equal("Photo", place.Name);
        Assert.Same(place, LowerThirdsConfig.Fill(design, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") }));
        Assert.Equal("backplate", Path.GetFileNameWithoutExtension(back.Path));
        // and the next file is one more in the same place
        LowerThirdDesigner.PlaceFile(place, Picture("another"));
        Assert.Equal("Photo", place.Name);
    }

    /// <summary>
    /// What a smaller computer would refuse is said where the package is made, by the picture that costs the most: whoever gets it has nothing but the package. The photograph of one
    /// person takes the place of the design's own, and is what one title opens; the logo is beside it.
    /// </summary>
    [Theory]
    [InlineData(6000, 4000, 3840, 2160, "")]
    [InlineData(8000, 6000, 3840, 2160, "one title opens 57 megapixels, 48 of them in the photograph of id-42: a computer with 8 GB of memory or less keeps at most 33 of a title for the air, and does not take the titles in. Make the pictures smaller")]
    [InlineData(4000, 3000, 8000, 8000, "one title opens 76 megapixels, 64 of them in 'Plate': a computer with 32 GB of memory or less keeps at most 67 of a title for the air, and does not take the titles in. Make the pictures smaller")]
    [InlineData(10000, 8000, 8000, 8000, "one title opens 144 megapixels, 80 of them in the photograph of id-42: no computer keeps more than 134 of a title for the air, and none takes the titles in. Make the pictures smaller")]
    public void WhatASmallerComputerWouldRefuseIsSaidWhereItIsMade(int width, int height, int plateWidth, int plateHeight, string words)
    {
        var (own, plate, large, small) = (Picture("own"), Picture("plate"), Picture("large"), Picture("small"));
        var asked = Ask(Design(Image("Photo", own), Image("Plate", plate)), null, new LowerThirdEntry { Name = "Kim Lee", SheetId = "41", Photo = small }, new LowerThirdEntry { Name = "Alex Morgan", SheetId = "42", Photo = large }, new LowerThirdEntry { Name = "Sam Patel", SheetId = "43" });
        ExportSize? Sizes(string path) => path == plate ? new ExportSize(plateWidth, plateHeight) : path == large ? new ExportSize(width, height) : new ExportSize(100, 100);
        Assert.Equal(words.Length == 0 ? [] : [words], PackageTitles.Of(Plan(asked), asked, Sizes).Notes.Select(n => n.Words));
    }

    /// <summary>More than is drawn on the air of any computer is said there too: more pictures than are kept, more elements, and more of those that are worked out anew for every frame.</summary>
    [Fact]
    public void ATitleNobodyCouldTakeInIsSaidWhereItIsMade()
    {
        IEnumerable<string> Notes(IEnumerable<LowerThirdElement> elements)
        {
            var asked = Ask(Design([.. elements]), null, new LowerThirdEntry { Name = "Alex Morgan" });
            return PackageTitles.Of(Plan(asked), asked, _ => new ExportSize(100, 100)).Notes.Select(n => n.Words);
        }
        static IEnumerable<LowerThirdElement> Many(int many, Func<int, LowerThirdElement> one) => Enumerable.Range(0, many).Select(one);
        Assert.Equal(["one title opens 33 pictures, and at most 32 are kept for the air: no computer takes the titles in"], Notes(Many(33, i => Image($"Light {i}", Picture($"light{i}")))));
        Assert.Equal(["the title has 101 elements, and at most 100 are drawn on the air: no computer takes the titles in"], Notes(Many(101, _ => new LowerThirdElement { Kind = LowerThirdElementKind.Bar })));
        Assert.Equal(["9 elements of the title are worked out anew for every frame, as particles are, and at most 8 are drawn on the air: no computer takes the titles in"],
            Notes(Many(9, i => new LowerThirdElement { Kind = i % 2 == 0 ? LowerThirdElementKind.Particles : LowerThirdElementKind.Fractal })));
        Assert.Empty(Notes(Many(100, i => new LowerThirdElement { Kind = i < 8 ? LowerThirdElementKind.Particles : LowerThirdElementKind.Bar })));
    }

    /// <summary>A date and a time that were typed go along where something shows them, and stay here where nothing does.</summary>
    [Theory]
    [InlineData(null, true, "", "")]
    [InlineData(LowerThirdTextKind.Date, true, "12 May", "")]
    [InlineData(LowerThirdTextKind.Time, true, "", "21:00")]
    [InlineData(LowerThirdTextKind.DateAndTime, true, "12 May", "21:00")]
    [InlineData(LowerThirdTextKind.DateAndTime, false, "", "")]
    public void ADateNobodySeesStaysHere(LowerThirdTextKind? kind, bool enabled, string date, string time)
    {
        var design = Design();
        if (kind is { } shown) design.Elements.Add(new LowerThirdElement { Name = "When", TextKind = shown, Enabled = enabled });
        (design.DateText, design.TimeText) = ("12 May", "21:00");
        var written = JsonNode.Parse(Written(Ask(design)).Titles)!["design"]!;
        Assert.Equal((date, time), ((string)written["DateText"]!, (string)written["TimeText"]!));
        Assert.Equal(("12 May", "21:00"), (design.DateText, design.TimeText));
    }

    [Fact]
    public void AHiddenPlaceForPhotographsKeepsThemAllHere()
    {
        var asked = Ask(Design(new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name }, Image("Photo", "", enabled: false), new LowerThirdElement { Name = "Embargo", Text = "until noon", Enabled = false }), null, new LowerThirdEntry { Name = "Alex Morgan", Photo = Picture("alex") });
        Assert.Equal(["'Embargo' is hidden: its words go along, for whoever opens the titles", "the title shows nobody's photograph: the photographs stay here"], Titles(asked).Notes.Select(n => n.Words));
        var files = Written(asked);
        Assert.Empty(files.Pictures);
        Assert.Equal("", (string)JsonNode.Parse(files.Titles)!["people"]![0]!["picture"]!);
    }

    [Fact]
    public void TheLogoGoesAlongForWhateverShowsIt()
    {
        var logo = new BrandKit { LogoPath = Picture("logo") };
        var fall = new LowerThirdElement { Name = "Fall", Kind = LowerThirdElementKind.Particles };
        Assert.Empty(Written(Ask(Design(fall), logo)).Pictures);
        fall.Particles.Shape = ParticleShape.Logo;
        Assert.Equal(["desk/pictures/0001.png pixels of logo"], Written(Ask(Design(fall), logo)).Pictures);
        fall.Enabled = false;
        Assert.Empty(Written(Ask(Design(fall, new LowerThirdElement { Name = "Name", TextKind = LowerThirdTextKind.Name }), logo)).Pictures);
    }

    // ---- a path in the words --------------------------------------------------------------------------

    [Theory]
    [InlineData(@"see C:\Shows\2026", true)]
    [InlineData("c:/shows/2026", true)]
    [InlineData(@"\\server\share", true)]
    [InlineData("file:///x", true)]
    [InlineData("(/home/someone/pictures)", true)]
    [InlineData("/Users/someone", true)]
    [InlineData("~/Desktop", true)]
    [InlineData("https://acme.example/home/people", false)]
    [InlineData("R&D / home / away", false)]
    [InlineData("Doors 19:00 / home/away", false)]
    [InlineData("Chair, Acme A/S", false)]
    [InlineData(@"Rock \ Pop", false)]
    [InlineData("Team A: a/b", false)]
    [InlineData("", false)]
    public void APathIsToldFromWords(string words, bool isOne) => Assert.Equal(isOne, PackageTexts.HoldsAPath(words));

    [Fact]
    public void APathInTheWordsRefusesThePackageAndNamesWhereItStands()
    {
        const string path = @"C:\Shows\Secret";
        var at = new LowerThirdElement { Name = "Line", Text = "from " + path };
        var design = Design(at, new LowerThirdElement { Name = "Glow", Kind = LowerThirdElementKind.Particles, Particles = { ColorsCsv = path } });
        design.Name = path;
        design.Layouts = [new LowerThirdLayout { Shape = LowerThirdShape.Tall, Places = { new LowerThirdPlace { ElementId = path } } }];
        var titles = Titles(Ask(design, new BrandKit { CompanyName = path }, new LowerThirdEntry { Name = "Alex Morgan", Role = path }));
        const string why = " holds a path of a computer, and a package is handed on: take it out";
        Assert.Equal(["the title: the name" + why, "'Line': its text" + why, "'Glow': a setting (ColorsCsv)" + why, "a layout of the title: a setting (ElementId)" + why, "the brand kit: the company" + why, "p0001: the role" + why], titles.Refusals.Select(r => r.Words));
        Assert.All(titles.Refusals, r => Assert.Equal((ExportMatter.Private, ""), (r.Matter, r.Listed)));
        Assert.Equal(("Line", 1), (titles.Refusals[1].Element, titles.Refusals[^1].Person));
        Assert.DoesNotContain("Secret", string.Join(" ", titles.Refusals.Select(r => r.Words)), StringComparison.Ordinal);
        var files = new Files();
        Assert.Throws<InvalidOperationException>(() => titles.Write(files, File.ReadAllBytes));
        Assert.Empty(files.All);
        // a sample name is not written, so nothing is wrong with one
        var fine = Design();
        fine.PersonName = path;
        Assert.Empty(Titles(Ask(fine)).Refusals);
    }
}
