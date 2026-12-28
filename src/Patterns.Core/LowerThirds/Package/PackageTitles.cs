using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// The titles of a package that another Patterns can put on the air: the design, the brand kit and the people of the set, and the
/// pictures they show. A picture travels when the set's own pictures show it, and no other does; a file of this desk is in it neither by
/// its name nor byte for byte. It is decided whole, with no picture opened but for its size, and then written; the show it is made of is not touched.
/// </summary>
public sealed class PackageTitles
{
    /// <summary>The folder of the pictures in the package.</summary>
    public const string PicturesFolder = "desk/pictures";

    /// <summary>The path of one picture, counted from 1.</summary>
    public static string PictureName(int number) => string.Create(CultureInfo.InvariantCulture, $"{PicturesFolder}/{number:0000}.png");

    internal const string Kind = "patterns titles";
    internal const int Version = 1;

    private readonly LowerThirdDesign _design;
    private readonly BrandKit _brand;
    private readonly List<Someone> _people = new();
    private readonly List<ExportFinding> _refusals = new();
    private readonly List<ExportFinding> _notes = new();
    private readonly List<string> _pictures = new();

    /// <summary>One person as the package has them. <paramref name="Picture"/> is a file of this desk, "" for none.</summary>
    private sealed record Someone(ExportPerson Person, bool HoldBack, string Picture);

    private PackageTitles(ExportPlan plan, ExportRequest asked, Func<string, ExportSize?> sizeOf)
    {
        _design = asked.Design.Clone(newId: false);
        _brand = JsonUtil.Clone(plan.Brand);
        foreach (var e in _design.Elements.Where(e => e is not { Kind: LowerThirdElementKind.Text, TextKind: LowerThirdTextKind.Custom })) e.Text = "";       // left over from when it was the operator's own words: nobody sees it
        Dates();
        Texts(plan);
        Pictures(plan, asked);
        PictureNames();
        _design.PersonName = _design.PersonRole = _design.Company = "";
        var pixels = _pictures.ToDictionary(path => path, path => sizeOf(path)?.Pixels ?? 0, StringComparer.Ordinal);
        PicturePixels = pixels.Values.Sum();
        Taken(asked.Design, pixels);
    }

    /// <summary>What stops the package.</summary>
    public IReadOnlyList<ExportFinding> Refusals => _refusals;

    /// <summary>What the operator reads: what stays behind and what they may not know goes along. None of it is for the manifest.</summary>
    public IReadOnlyList<ExportFinding> Notes => _notes;

    /// <summary>The files of this desk whose pictures go along, each once, in the order they are used in: the design's, the logo, the people's.</summary>
    public IReadOnlyList<string> SourcePictures => _pictures;

    /// <summary>The pixels of them all.</summary>
    public long PicturePixels { get; }

    /// <summary>About what they come to: a photograph written again without loss is much larger than its file.</summary>
    public long PictureBytes => PicturePixels * 3 / 2;

    /// <summary>What a package of this plan's set would have for another Patterns.</summary>
    /// <param name="plan">The set's plan, made of <paramref name="asked"/>: its paths are whole and its people are the set's.</param>
    /// <param name="asked">What the plan was asked with: who is held back is in it, and in no plan.</param>
    /// <param name="sizeOf">The size of the picture in a file, as the plan's own probe has it.</param>
    public static PackageTitles Of(ExportPlan plan, ExportRequest asked, Func<string, ExportSize?> sizeOf) => new(plan, asked, sizeOf);

    /// <summary>
    /// The pictures, one after the other, and then the titles' file. Two files that show the same are one picture.
    /// <paramref name="png"/> gives a file's picture as the air opens it, in a file with nothing else in it.
    /// </summary>
    public void Write(IExportFiles into, Func<string, byte[]> png)
    {
        if (Refusals.Count > 0) throw new InvalidOperationException("titles that are refused are not written");
        var names = new Dictionary<string, string>(StringComparer.Ordinal) { [""] = "" };
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in _pictures)
        {
            var bytes = png(path);
            var hash = ExportHash.Of(bytes);
            if (!written.TryGetValue(hash, out var name))
            {
                name = PictureName(written.Count + 1);
                into.Write(name, bytes);
                written.Add(hash, name);
            }
            names.Add(path, name);
        }
        into.Write(PackageManifest.TitlesFile, Written(names));
    }

    private byte[] Written(Dictionary<string, string> names)
    {
        var design = _design.Clone(newId: false);
        foreach (var e in design.Elements) e.Path = names[e.Path];
        var brand = JsonUtil.Clone(_brand);
        brand.LogoPath = names[brand.LogoPath];

        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("kind", Kind);
            json.WriteNumber("version", Version);
            json.WriteNumber("schema", ShowState.CurrentSchemaVersion);
            json.WritePropertyName("design");
            JsonSerializer.Serialize(json, design, PackageTexts.Json);
            json.WritePropertyName("brand");
            JsonSerializer.Serialize(json, brand, PackageTexts.Json);
            json.WriteStartArray("people");
            foreach (var (person, holdBack, picture) in _people)
            {
                json.WriteStartObject();
                if (person.Id is { } id) json.WriteString("id", id);
                else json.WriteNull("id");
                json.WriteString("name", person.Name);
                json.WriteString("role", person.Role);
                json.WriteString("company", person.Company);
                json.WriteBoolean("holdBack", holdBack);
                json.WriteString("picture", names[picture]);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        bytes.WriteByte((byte)'\n');
        return bytes.ToArray();
    }

    // ---- the pictures -------------------------------------------------------------------------------

    private void Pictures(ExportPlan plan, ExportRequest asked)
    {
        if (plan.People.Count == 0) return;                       // the plan is refused for that
        var photo = LowerThirdsConfig.PhotoElement(_design);
        var own = plan.People.Select(p => asked.People[p.Number - 1].Photo.Length > 0).ToList();
        for (var i = 0; i < _design.Elements.Count; i++)
        {
            var e = _design.Elements[i];
            var had = e.OwnPicture().Length > 0;
            e.Path = "";
            if (e.Kind is not (LowerThirdElementKind.Image or LowerThirdElementKind.Media)) continue;
            if (!e.Enabled)
            {
                if (had) Note($"{Called(e)} is hidden: its picture stays here");
            }
            else if (!ReferenceEquals(e, photo)) e.Path = Used(plan.People[0].Design.Elements[i].Path);
            else if (own.IndexOf(false) is >= 0 and var without) e.Path = Used(plan.People[without].Design.Elements[i].Path);
            else if (had) Note($"{Called(e)}: everybody has a photograph, so the design's own picture stays here");
        }

        var logo = _design.Elements.Any(e => e.Enabled && (e.Kind == LowerThirdElementKind.Logo || (e.Kind == LowerThirdElementKind.Particles && e.Particles.Shape == ParticleShape.Logo)));
        _brand.LogoPath = logo ? Used(_brand.LogoPath) : "";

        var shown = photo is { Enabled: true };
        var place = photo is null ? -1 : _design.Elements.IndexOf(photo);
        for (var i = 0; i < plan.People.Count; i++)
        {
            var person = plan.People[i];
            _people.Add(new Someone(person, asked.People[person.Number - 1].HoldBack, shown && own[i] ? Used(person.Design.Elements[place].Path) : ""));
        }
        if (!shown && own.Contains(true)) Note("the title shows nobody's photograph: the photographs stay here");
    }

    /// <summary>
    /// What another computer would refuse, or none would take: whoever is handed the package has nothing but the package, and here the title can still be changed.
    /// <paramref name="design"/> is the operator's, with the names they gave.
    /// </summary>
    private void Taken(LowerThirdDesign design, Dictionary<string, long> pixels)
    {
        if (PackageTitlesFile.PastTheAir(_design) is { } past) Note($"{past}: no computer takes the titles in");
        var (count, together, largest) = TitlePictures.Heaviest(_design, _people.Select(p => p.Picture), path => pixels[path]);
        if (count > MemoryBudget.PictureCapacity) Note($"one title opens {ExportWords.Count(count)} pictures, and at most {ExportWords.Count(MemoryBudget.PictureCapacity)} are kept for the air: no computer takes the titles in");
        long Kept(double gigabytes) => MemoryBudget.TitlePixels(MemoryBudget.PictureCacheBytes(gigabytes * 1024));
        var (small, standard, most) = (Kept(4), Kept(16), Kept(64));
        if (together <= small) return;
        var shows = _design.Elements.ToList().FindIndex(e => e.Path == largest);
        var who = shows >= 0 ? Called(design.Elements[shows]) : $"the photograph of {_people.First(p => p.Picture == largest).Person.Folder}";
        var keeps = together > most ? $"no computer keeps more than {ExportWords.Count(most / 1_000_000)} of a title for the air, and none takes the titles in"
            : $"a computer with {(together > standard ? 32 : 8)} GB of memory or less keeps at most {ExportWords.Count((together > standard ? standard : small) / 1_000_000)} of a title for the air, and does not take the titles in";
        Note($"one title opens {TitlePictures.Megapixels(together)} megapixels, {TitlePictures.Megapixels(pixels[largest])} of them in {who}: {keeps}. Make the pictures smaller");
    }

    /// <summary>
    /// A picture that is placed is called after its file, and that is often somebody, whose name stays when another picture takes its place: whatever
    /// shows a picture goes along as what it is. A person's photograph finds its place by the word in the name.
    /// </summary>
    private void PictureNames()
    {
        var photo = LowerThirdsConfig.PhotoElement(_design);
        var called = new Dictionary<LowerThirdElementKind, int>();
        foreach (var e in _design.Elements.Where(e => e.Kind is LowerThirdElementKind.Image or LowerThirdElementKind.Media))
        {
            if (ReferenceEquals(e, photo))
            {
                e.Name = "Photo";
                continue;
            }
            var n = called[e.Kind] = called.GetValueOrDefault(e.Kind) + 1;
            e.Name = n == 1 ? e.Kind.ToString() : string.Create(CultureInfo.InvariantCulture, $"{e.Kind} {n}");
        }
    }

    /// <summary>A date or a time that was typed and that nothing shows is left over, as another element's words are.</summary>
    private void Dates()
    {
        bool Shown(LowerThirdTextKind kind) => _design.Elements.Any(e => e is { Enabled: true, Kind: LowerThirdElementKind.Text } && (e.TextKind == kind || e.TextKind == LowerThirdTextKind.DateAndTime));
        if (!Shown(LowerThirdTextKind.Date)) _design.DateText = "";
        if (!Shown(LowerThirdTextKind.Time)) _design.TimeText = "";
    }

    private string Used(string path)
    {
        if (path.Length > 0 && !_pictures.Contains(path)) _pictures.Add(path);
        return path;
    }

    // ---- the words ----------------------------------------------------------------------------------

    /// <summary>What was typed goes along as it is, and a path in it says whose machine this is and what lies on it.</summary>
    private void Texts(ExportPlan plan)
    {
        Path(_design, "the title");
        foreach (var e in _design.Elements)
        {
            foreach (var of in new object[] { e, e.Particles, e.Fractal }) Path(of, Called(e), e);
            if (!e.Enabled && e is { Kind: LowerThirdElementKind.Text, TextKind: LowerThirdTextKind.Custom, Text.Length: > 0 }) Note($"{Called(e)} is hidden: its words go along, for whoever opens the titles");
        }
        foreach (var place in _design.Layouts?.SelectMany(l => l.Places) ?? []) Path(place, "a layout of the title");
        Path(_brand, "the brand kit");
        foreach (var person in plan.People)
        {
            var words = new LowerThirdEntry { Name = person.Name, Role = person.Role, Company = person.Company, SheetId = person.Id };
            Path(words, person.Folder, null, person.Number);
        }
    }

    private void Path(object of, string who, LowerThirdElement? e = null, int person = 0)
    {
        if (PackageTexts.WithAPath(of) is not { } text) return;
        _refusals.Add(new ExportFinding(ExportMatter.Private, person, e?.Name ?? "", $"{who}: {What(text)} holds a path of a computer, and a package is handed on: take it out"));
    }

    private static string What(string text) => text switch
    {
        nameof(LowerThirdElement.Text) => "its text",
        nameof(LowerThirdElement.Name) => "the name",
        nameof(LowerThirdEntry.Role) => "the role",
        nameof(LowerThirdEntry.Company) or nameof(BrandKit.CompanyName) => "the company",
        nameof(LowerThirdElement.FontFamily) => "the font",
        nameof(LowerThirdDesign.DateText) => "the date",
        nameof(LowerThirdDesign.TimeText) => "the time",
        _ => $"a setting ({text})",
    };

    private void Note(string words) => _notes.Add(new ExportFinding(ExportMatter.Private, 0, "", words));

    private static string Called(LowerThirdElement e) => NameChecks.Quoted(e.Name.Trim().Length > 0 ? e.Name.Trim() : e.Kind.ToString());
}
