using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// The titles of a package as another Patterns made them, read as a stranger's file: all of it is what this version would have written, or
/// nothing of it is taken. A value past a limit of the model, a word it does not know, a clip, a sound, a clock or a picture that the
/// manifest does not list is refused and never mended, for a mended title is not the one that was approved. No disk is asked for anything here.
/// </summary>
public sealed record PackageTitlesFile
{
    /// <summary>How deep the file's objects and lists go.</summary>
    private const int Depth = 32;

    private static readonly JsonSerializerOptions Strict = new() { Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) }, TypeInfoResolver = PackageTexts.Json.TypeInfoResolver };

    private PackageTitlesFile()
    {
    }

    /// <summary>Which package's they are. <see cref="TitleOrigin.Taken"/> is empty until a show has them.</summary>
    public required TitleOrigin From { get; init; }

    /// <summary>The design, with the package's own path for each picture it shows.</summary>
    public required LowerThirdDesign Design { get; init; }

    /// <summary>The brand kit the pictures were drawn with: what this show's is compared with, and never what it becomes.</summary>
    public required BrandKit Brand { get; init; }

    /// <summary>The people in the set's order, as a sheet of them would be read, with the package's own path for a photograph.</summary>
    public required IReadOnlyList<LowerThirdEntry> People { get; init; }

    /// <summary>The pictures the design and the people show, each once.</summary>
    public required IReadOnlyList<PackageFile> Pictures { get; init; }

    /// <summary>What a package's titles say, or why nothing of them is taken. <paramref name="manifest"/> is of the same package and was checked, and <paramref name="hash"/> is the package's. It throws for a stop.</summary>
    public static (PackageTitlesFile? Titles, string Why) Read(ReadOnlyMemory<byte> bytes, PackageManifest manifest, string hash, CancellationToken stop = default)
    {
        if (bytes.Length > PackageLimits.Titles) return (null, TooLong);
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = Depth, AllowDuplicateProperties = false });
            return (new Reader(manifest, hash, stop).Read(json.RootElement), "");
        }
        catch (RefusedException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // half of a pair of surrogates parses, and is no text when it is asked for
            return (null, "the titles are no JSON a package has, or say one thing twice");
        }
    }

    /// <summary>The titles of a package on a disk. They are read again and held to the manifest, for the check of it is over. It throws for a stop.</summary>
    public static (PackageTitlesFile? Titles, string Why) Open(string folder, PackageManifest manifest, string hash, ExportDisk? disk = null, CancellationToken stop = default)
    {
        var listed = manifest.Files.First(f => f.Path == PackageManifest.TitlesFile);
        if (listed.Size > PackageLimits.Titles) return (null, TooLong);
        try
        {
            var bytes = TitlePictures.Read(folder, listed, disk ?? ExportDisk.Real);
            return bytes is null ? (null, $"'{listed.Path}' is not the file it was when the package was checked: check it again") : Read(bytes, manifest, hash, stop);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, "the disk did not give the titles: check the package again");
        }
    }

    private static readonly string TooLong = string.Create(CultureInfo.InvariantCulture, $"the titles are longer than {PackageLimits.Titles / (1024 * 1024)} MB");

    /// <summary>Why a design is more than is drawn in time on every frame of a show, or null. A picture that is worked out anew for each of them takes a machine without a graphics card most of a second at 1080p.</summary>
    internal static string? PastTheAir(LowerThirdDesign design)
    {
        if (design.Elements.Count > PackageLimits.Elements) return $"the title has {ExportWords.Count(design.Elements.Count)} elements, and at most {ExportWords.Count(PackageLimits.Elements)} are drawn on the air";
        var moving = design.Elements.Count(e => e.Kind is LowerThirdElementKind.Particles or LowerThirdElementKind.Fractal);
        return moving > PackageLimits.Moving ? $"{ExportWords.Count(moving)} elements of the title are worked out anew for every frame, as particles are, and at most {ExportWords.Count(PackageLimits.Moving)} are drawn on the air" : null;
    }

    private sealed class RefusedException(string why) : JsonException(why);

    /// <summary>One file being read.</summary>
    private sealed class Reader(PackageManifest manifest, string hash, CancellationToken stop)
    {
        private readonly Dictionary<string, PackageFile> _listed = manifest.Files.Where(f => f.Path.StartsWith(PackageTitles.PicturesFolder + "/", StringComparison.Ordinal)).ToDictionary(f => f.Path, StringComparer.Ordinal);
        private readonly List<PackageFile> _pictures = [];
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);

        public PackageTitlesFile Read(JsonElement root)
        {
            Fields(root, "the titles", "kind", "version", "schema", "design", "brand", "people");
            if (root.GetProperty("kind") is not { ValueKind: JsonValueKind.String } kind || kind.GetString() != PackageTitles.Kind) throw new RefusedException("the titles are another kind of file");
            var (version, schema) = (Number(root, "version"), Number(root, "schema"));
            if (version > PackageTitles.Version) throw new RefusedException(Newer("version", version, PackageTitles.Version));
            if (schema > ShowState.CurrentSchemaVersion) throw new RefusedException(Newer("a show of schema", schema, ShowState.CurrentSchemaVersion));

            var design = Same<LowerThirdDesign>(root.GetProperty("design"), "design");
            var brand = Same<BrandKit>(root.GetProperty("brand"), "brand");
            OfDesign(design);
            Path(brand, "brand");
            if (brand.LogoPath.Length > 0) Listed(brand.LogoPath, "the logo");
            return new PackageTitlesFile { From = new TitleOrigin { Package = manifest.Called, Release = manifest.Release, Hash = hash }, Design = design, Brand = brand, People = People(root.GetProperty("people")), Pictures = _pictures };
        }

        private static string Newer(string what, int has, int known)
            => string.Create(CultureInfo.InvariantCulture, $"made by a newer Patterns: {what} {has}, and this one knows {known}. The pictures can still be played");

        private static int Number(JsonElement of, string name)
            => of.GetProperty(name) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var number) && number >= 1 ? number : throw new RefusedException($"'{name}' is no number a package has");

        /// <summary>The object has these fields and no others.</summary>
        private static void Fields(JsonElement of, string what, params string[] names)
        {
            if (of.ValueKind != JsonValueKind.Object) throw new RefusedException($"{what}: not what a package has there");
            foreach (var name in names)
            {
                if (!of.TryGetProperty(name, out _)) throw new RefusedException($"{what}: '{name}' is not there");
            }
            if (of.EnumerateObject().Count() != names.Length) throw new RefusedException($"{what}: it has a field this Patterns does not know");
        }

        // ---- a design and a brand kit ----------------------------------------------------------------

        /// <summary>What the model makes of an element of the file, which written again has every field of it as it was.</summary>
        private T Same<T>(JsonElement file, string what)
        {
            if (file.ValueKind != JsonValueKind.Object) throw new RefusedException($"'{what}' is not what a package has there");
            // counted in the file as it stands: two brackets of a list become a whole element of the model, a thousand times as much
            var rows = 0;
            Count(file, what, ref rows);
            T read;
            try
            {
                read = file.Deserialize<T>(Strict)!;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                // the reader's own words may hold what stands in the file
                throw new RefusedException($"'{what}' has a value or a word that no title of this version has{(ex is JsonException { Path: { Length: > 2 } at } && Plain(at[2..]) ? $", at '{at[2..]}'" : "")}");
            }
            Same(file, JsonSerializer.SerializeToElement(read, Strict), what);
            return read;
        }

        /// <summary>All that is in all the lists of it, however deep.</summary>
        private void Count(JsonElement file, string what, ref int rows)
        {
            if (file.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in file.EnumerateObject()) Count(field.Value, what, ref rows);
            }
            if (file.ValueKind != JsonValueKind.Array) return;
            stop.ThrowIfCancellationRequested();
            foreach (var one in file.EnumerateArray())
            {
                if (++rows > PackageLimits.Rows) throw new RefusedException(string.Create(CultureInfo.InvariantCulture, $"'{what}' has more than {PackageLimits.Rows} things in its lists"));
                Count(one, what, ref rows);
            }
        }

        private static bool Plain(string at) => at.Length <= 120 && at.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '[' or ']');

        private static void Same(JsonElement was, JsonElement now, string at)
        {
            if (was.ValueKind == JsonValueKind.Null) throw new RefusedException($"'{at}' is null, which nothing in a title is");
            var same = was.ValueKind == now.ValueKind;
            if (same && was.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in was.EnumerateObject())
                {
                    if (!now.TryGetProperty(field.Name, out var then)) throw new RefusedException($"'{at}' has a field this Patterns does not know");
                    Same(field.Value, then, $"{at}.{field.Name}");
                }
                return;
            }
            if (same && was.ValueKind == JsonValueKind.Array)
            {
                var i = 0;
                foreach (var (one, then) in was.EnumerateArray().Zip(now.EnumerateArray())) Same(one, then, string.Create(CultureInfo.InvariantCulture, $"{at}[{i++}]"));
                same = was.GetArrayLength() == now.GetArrayLength();
            }
            else if (same) same = JsonElement.DeepEquals(was, now);
            if (!same) throw new RefusedException($"'{at}' has a value that no title of this version has");
            if (was.ValueKind == JsonValueKind.String) Short(was.GetString()!, at);
        }

        private static void Short(string text, string at)
        {
            if (text.Length > PackageLimits.Text) throw new RefusedException(string.Create(CultureInfo.InvariantCulture, $"'{at}' is longer than {PackageLimits.Text} letters"));
        }

        private void OfDesign(LowerThirdDesign design)
        {
            if (PastTheAir(design) is { } past) throw new RefusedException(past);
            Path(design, "design");
            for (var i = 0; i < design.Elements.Count; i++)
            {
                var e = design.Elements[i];
                var at = string.Create(CultureInfo.InvariantCulture, $"design.Elements[{i}]");
                foreach (var of in new object[] { e, e.Particles, e.Fractal }) Path(of, at);
                if (e.Path.Length > 0)
                {
                    if (e.Kind is not (LowerThirdElementKind.Image or LowerThirdElementKind.Media)) throw new RefusedException($"'{at}' is no picture and names one");
                    Use(Listed(e.Path, $"'{at}'"));
                }
                if (e.Enabled && Moves(design, e) is { } what) throw new RefusedException($"'{at}' {what}, which no picture in a package was made with");
            }
            foreach (var place in design.Layouts?.SelectMany(l => l.Places) ?? []) Path(place, "design.Layouts");
        }

        /// <summary>What of an element is of the machine it is shown on and not of the title, or null.</summary>
        private static string? Moves(LowerThirdDesign design, LowerThirdElement e) => e.Kind switch
        {
            LowerThirdElementKind.Fractal when e.Fractal.AudioSource != AudioSourceKind.None => "moves with the sound in the room",
            LowerThirdElementKind.Text when e.TextKind is LowerThirdTextKind.Date or LowerThirdTextKind.DateAndTime && design.DateText.Length == 0 => "shows today's date",
            LowerThirdElementKind.Text when e.TextKind is LowerThirdTextKind.Time or LowerThirdTextKind.DateAndTime && design.TimeText.Length == 0 => "shows the time of day",
            _ => null,
        };

        private static void Path(object of, string at)
        {
            if (PackageTexts.WithAPath(of) is not null) throw new RefusedException($"'{at}' holds a path of a computer");
        }

        /// <summary>The file of the package that a path names. Any other is refused before a disk is asked whether it is there: Windows signs on to a share merely to look at it.</summary>
        private PackageFile Listed(string path, string who)
            => _listed.TryGetValue(path, out var file) ? file : throw new RefusedException($"{who} shows something that is not a picture of the package");

        private string Use(PackageFile file)
        {
            if (file.Size > PackageLimits.TitlePicture) throw new RefusedException($"'{file.Path}' is larger than any picture a title has");
            if (_used.Add(file.Path)) _pictures.Add(file);
            return file.Path;
        }

        // ---- the people -----------------------------------------------------------------------------------

        private List<LowerThirdEntry> People(JsonElement file)
        {
            if (file.ValueKind != JsonValueKind.Array) throw new RefusedException("'people' is not what a package has there");
            var folders = manifest.Media.Outputs.Select(o => o.Person).Distinct(StringComparer.Ordinal).ToList();
            if (file.GetArrayLength() != folders.Count) throw new RefusedException("the titles are of other people than the pictures");
            var (people, i) = (new List<LowerThirdEntry>(folders.Count), 0);
            foreach (var one in file.EnumerateArray())
            {
                stop.ThrowIfCancellationRequested();
                var at = string.Create(CultureInfo.InvariantCulture, $"people[{i}]");
                Fields(one, $"'{at}'", "id", "name", "role", "company", "holdBack", "picture");
                string Text(string field)
                {
                    if (one.GetProperty(field) is not { ValueKind: JsonValueKind.String } value) throw new RefusedException($"'{at}.{field}' is no text");
                    Short(value.GetString()!, $"{at}.{field}");
                    return value.GetString()!;
                }
                var hold = one.GetProperty("holdBack").ValueKind;
                if (hold is not (JsonValueKind.True or JsonValueKind.False)) throw new RefusedException($"'{at}.holdBack' is neither true nor false");
                var id = one.GetProperty("id").ValueKind == JsonValueKind.Null ? null : Text("id");
                if (id is not null && !PersonIds.May(id)) throw new RefusedException($"'{at}.id': {PersonIds.Rule}");
                // the word of somebody with no id is their number in a list that is not here
                if (id is null ? PersonIds.IsWord(folders[i]) : folders[i] != ExportNames.PersonFolder(0, id)) throw new RefusedException("the titles are of other people than the pictures");
                var person = new LowerThirdEntry { SheetId = id, Name = Text("name"), Role = Text("role"), Company = Text("company"), HoldBack = hold == JsonValueKind.True };
                if (person.Name.Trim().Length == 0) throw new RefusedException($"'{at}' has no name");
                Path(person, at);
                if (Text("picture") is { Length: > 0 } picture) person.Photo = Use(Listed(picture, $"'{at}'"));
                people.Add(person);
                i++;
            }
            return people;
        }
    }
}
