using System.Buffers.Text;
using System.Globalization;
using System.Text.Json;
using System.Text.Unicode;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// Reads a manifest as a stranger's file: twice over its bytes, first for whether it is JSON of our kind with no field given
/// twice, then field by field. A field that is missing or of another kind, and a value this version does not have, are refused and
/// never filled in; a field that is not known is passed over and named. No document is built of it, so what a manifest costs in memory is
/// what it lists.
/// </summary>
internal sealed class PackageManifestReader
{
    private readonly List<string> _unknown = [];
    private int _row;                                             // the place in the list that is being read, for the words

    private delegate void Take(ref Utf8JsonReader json, string field);

    private delegate T Row<out T>(ref Utf8JsonReader json);

    /// <summary>Carries a refusal out of however deep it was found.</summary>
    private sealed class RefusedException(PackageRefusal refusal) : JsonException(refusal.Words)
    {
        public PackageRefusal Refusal { get; } = refusal;
    }

    public PackageRead Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            if (bytes.Length > PackageLimits.Manifest) return new PackageRead(null, PackageManifest.TooLong, []);
            Whole(bytes, PackageManifest.Kind);
            return new PackageRead(Manifest(bytes), null, _unknown);
        }
        catch (RefusedException ex)
        {
            return new PackageRead(null, ex.Refusal, _unknown);
        }
        catch (JsonException)
        {
            return new PackageRead(null, PackageRefusal.Of(PackageRefusal.NotJson, "", 0, "it is not whole JSON, or goes deeper than a package's does"), []);
        }
    }

    /// <summary>An approval, by the same rules; null for whatever breaks one.</summary>
    public PackageApproval? Approval(ReadOnlySpan<byte> bytes)
    {
        try
        {
            if (bytes.Length > PackageApproval.Longest) return null;
            Whole(bytes, PackageApproval.Kind);
            var json = Json(bytes);
            json.Read();
            var (package, by, at) = ("", "", default(DateTime));
            Each(ref json, "", ["kind", "version", "package", "by", "at"], 0, (ref Utf8JsonReader value, string field) =>
            {
                if (field == "package") package = Hash(ref value, field);
                else if (field == "by") by = Text(ref value, field, PackageApproval.LongestName);
                else if (field == "at" && !PackageApproval.TryTime(Text(ref value, field, PackageLimits.Text), out at)) throw Refused(PackageRefusal.Value, field, "not a time in UTC to the second");
            });
            return new PackageApproval(package, by, at);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private RefusedException Refused(string code, string at, string words) => new(PackageRefusal.Of(code, at, _row, words));

    private static Utf8JsonReader Json(ReadOnlySpan<byte> bytes)
        => new(bytes, new JsonReaderOptions { MaxDepth = PackageLimits.Depth, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });

    // ---- is it one of ours ----------------------------------------------------------------------------------------

    /// <summary>All of it is JSON, it is of this kind, of this version, and no object in it has a field twice.</summary>
    private void Whole(ReadOnlySpan<byte> bytes, string of)
    {
        if (!Utf8.IsValid(bytes)) throw Refused(PackageRefusal.NotJson, "", "it is not text in UTF-8");
        var json = Json(bytes);
        var seen = new HashSet<string>?[PackageLimits.Depth + 1];
        var (kind, version, twice, root) = ("", "", "", JsonTokenType.None);
        string? head = null, unread = null, many = null, before = null;
        while (json.Read())
        {
            if (root == JsonTokenType.None) root = json.TokenType;
            if (before == "kind") kind = json.TokenType == JsonTokenType.String && Is(ref json, of) ? of : "";
            if (before == "version") version = json.TokenType == JsonTokenType.Number ? System.Text.Encoding.ASCII.GetString(json.ValueSpan[..Math.Min(json.ValueSpan.Length, 32)]) : "none";
            before = null;
            if (json.TokenType == JsonTokenType.StartObject)
            {
                ref var names = ref seen[json.CurrentDepth + 1];
                if (names is null || names.Count > 64) names = new HashSet<string>(StringComparer.Ordinal);
                else names.Clear();
            }
            if (json.TokenType != JsonTokenType.PropertyName) continue;
            if (Name(ref json) is not { } name)
            {
                unread ??= "a field whose name is no text";
                continue;
            }
            var here = seen[json.CurrentDepth]!;
            if (here.Count >= PackageLimits.Fields) many ??= "an object with more fields than any package's has";
            else if (!here.Add(name))
            {
                if (json.CurrentDepth == 1 && (name is "kind" or "version")) head ??= name;
                else if (twice.Length == 0) twice = Shown(name);
            }
            if (json.CurrentDepth == 1) before = name;
        }
        if (root != JsonTokenType.StartObject) throw Refused(PackageRefusal.OtherKind, "", "it is not a package's list");
        if (head is not null) throw Refused(PackageRefusal.Twice, head, "given twice");
        if (kind.Length == 0) throw Refused(PackageRefusal.OtherKind, "kind", "it is not a package's list");
        if (version.Length == 0) throw Refused(PackageRefusal.Field, "version", "not there");
        if (version == "none") throw Refused(PackageRefusal.Field, "version", "not a number");
        if (version != "1")
        {
            if (!version.All(char.IsAsciiDigit) || version == "0") throw Refused(PackageRefusal.Value, "version", "not a version");
            throw Refused(PackageRefusal.Newer, "version", $"made by a newer Patterns: version {version}");
        }
        if (unread is not null) throw Refused(PackageRefusal.Value, "", unread);
        if (many is not null) throw Refused(PackageRefusal.TooMany, "", many);
        if (twice.Length > 0) throw Refused(PackageRefusal.Twice, twice, "given twice in one object");
    }

    private static string? Name(ref Utf8JsonReader json)
    {
        try
        {
            return json.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;                                          // half of a pair of surrogates, which parses and is no text
        }
    }

    /// <summary>The text is this one. One that is written with escapes may be half of a pair, which no comparing gets past.</summary>
    private static bool Is(ref Utf8JsonReader json, string words)
        => json.ValueIsEscaped ? json.ValueSpan.Length <= words.Length * 6L && Name(ref json) == words : json.ValueTextEquals(words);

    /// <summary>A field's name as words can say it: no marks, and no longer than a line has room for.</summary>
    private static string Shown(string name)
    {
        var clean = new string(name.Take(64).Select(c => char.IsControl(c) || char.IsSurrogate(c) || ExportNames.Turns(c) || c is '\'' ? '_' : c).ToArray());
        return clean.Length > 0 ? clean : "_";
    }

    // ---- field by field ------------------------------------------------------------------------------------------

    private PackageManifest Manifest(ReadOnlySpan<byte> bytes)
    {
        var json = Json(bytes);
        json.Read();
        var (called, release) = ("", 0);
        PackageMedia? media = null;
        PackageSheet? sheet = null;
        PackageOgraf? ograf = null;
        IReadOnlyList<PackageFont> fonts = [];
        IReadOnlyList<string> notes = [];
        IReadOnlyList<PackageFile> files = [];
        Each(ref json, "", ["kind", "version", "name", "release", "media", "sheet", "titles", "ograf", "fonts", "notes", "files"], 0, (ref Utf8JsonReader at, string field) =>
        {
            switch (field)
            {
                case "name":
                    called = Text(ref at, field, ExportNames.SetNameLength);
                    break;
                case "release":
                    release = (int)Number(ref at, field, 1, PackageLimits.Releases);
                    break;
                case "media":
                    media = Media(ref at);
                    break;
                case "sheet":
                    sheet = Sheet(ref at);
                    break;
                case "titles":
                    One(ref at, field, PackageManifest.TitlesFile);
                    break;
                case "ograf":
                    if (at.TokenType != JsonTokenType.Null) ograf = Ograf(ref at);
                    break;
                case "fonts":
                    fonts = List(ref at, field, PackageLimits.Rows, "more faces than a package has", Font);
                    break;
                case "notes":
                    notes = List(ref at, field, PackageLimits.Rows, "more notes than a package has", (ref Utf8JsonReader row) => Text(ref row, "notes[]", PackageLimits.Text));
                    break;
                case "files":
                    files = List(ref at, field, PackageLimits.Files, PackageLimits.FilesWords, File);
                    break;
            }
        });
        var manifest = new PackageManifest { Called = called, Release = release, Media = media!, Sheet = sheet!, Ograf = ograf, Fonts = fonts, Notes = notes, Files = files };
        if (PackagePath.Trouble(files.Select(f => f.Path).ToList(), "files[].path") is { } trouble) throw new RefusedException(trouble);
        Agree(manifest);
        return manifest;
    }

    private PackageMedia Media(ref Utf8JsonReader json)
    {
        var (still, frames, rateAt, holdAt) = (false, 0, false, false);
        ExportRate? rate = null;
        PackageHold? hold = null;
        IReadOnlyList<PackageOutput> outputs = [];
        Each(ref json, "media", ["folder", "list", "as", "frames", "picture", "outputs", "rate", "hold"], 2, (ref Utf8JsonReader at, string field) =>
        {
            var place = "media." + field;
            switch (field)
            {
                case "folder":
                    One(ref at, place, PackageMedia.Folder);
                    break;
                case "list":
                    One(ref at, place, PackageMedia.List);
                    break;
                case "as":
                    still = OneOf(ref at, place, "sequence", "still") == "still";
                    break;
                case "frames":
                    frames = (int)Number(ref at, place, 1, PackageLimits.Frames);
                    break;
                case "picture":
                    Picture(ref at);
                    break;
                case "outputs":
                    outputs = List(ref at, place, ExportLimits.People * ExportLimits.Sizes, "more people and sizes than a package has", Output);
                    if (outputs.Count == 0) throw Refused(PackageRefusal.Value, place, "nobody in it");
                    break;
                case "rate":
                    (rate, rateAt) = (Rate(ref at), true);
                    break;
                case "hold":
                    (hold, holdAt) = (Hold(ref at), true);
                    break;
            }
        });
        if (still && (rateAt || holdAt)) throw Refused(PackageRefusal.Field, rateAt ? "media.rate" : "media.hold", "a still has none");
        if (still && frames != 1) throw Refused(PackageRefusal.Value, "media.frames", "a still is one picture");
        if (!still && !rateAt) throw Refused(PackageRefusal.Field, "media.rate", "not there");
        if (hold is { } h && (h.First is null && h.Out is null || h.First >= frames || h.Out >= frames || h.First >= h.Out)) throw Refused(PackageRefusal.Value, "media.hold", "not two of the frames, one after the other");
        return new PackageMedia(still, rate, frames, hold, outputs);
    }

    private ExportRate Rate(ref Utf8JsonReader json)
    {
        var (num, den) = (0, 0);
        Each(ref json, "media.rate", ["num", "den"], 0, (ref Utf8JsonReader at, string field) =>
        {
            if (field == "num") num = (int)Number(ref at, "media.rate.num", 1, 240_000);
            else den = (int)Number(ref at, "media.rate.den", 1, 1001);
        });
        if (System.Numerics.BigInteger.GreatestCommonDivisor(num, den) != 1) throw Refused(PackageRefusal.Value, "media.rate", "not in its lowest terms");
        return num >= den && num <= 240 * den ? new ExportRate(num, den) : throw Refused(PackageRefusal.Value, "media.rate", "not between 1 and 240 pictures a second");
    }

    private PackageHold Hold(ref Utf8JsonReader json)
    {
        int? first = null, last = null;
        Each(ref json, "media.hold", ["first", "out"], 0, (ref Utf8JsonReader at, string field) =>
        {
            int? frame = at.TokenType == JsonTokenType.Null ? null : (int)Number(ref at, "media.hold." + field, 0, PackageLimits.Frames);
            if (field == "first") first = frame;
            else last = frame;
        });
        return new PackageHold(first, last);
    }

    private void Picture(ref Utf8JsonReader json)
        => Each(ref json, "media.picture", ["bits", .. PackageLimits.Picture.Select(p => p.Field)], 0, (ref Utf8JsonReader at, string field) =>
        {
            if (field == "bits") Number(ref at, "media.picture.bits", PackageLimits.Bits, PackageLimits.Bits);
            else One(ref at, "media.picture." + field, PackageLimits.Picture.First(p => p.Field == field).Value);
        });

    private PackageOutput Output(ref Utf8JsonReader json)
    {
        const string row = "media.outputs[]";
        var (folder, person, shape, width, height) = ("", "", "", 0, 0);
        Each(ref json, row, ["folder", "person", "width", "height", "shape"], 0, (ref Utf8JsonReader at, string field) =>
        {
            var place = $"{row}.{field}";
            switch (field)
            {
                case "folder":
                    folder = Text(ref at, place, PackagePath.Longest);
                    break;
                case "person":
                    person = Text(ref at, place, PackagePath.LongestPart);
                    break;
                case "shape":
                    shape = OneOf(ref at, place, "wide", "square", "tall");
                    break;
                case "width":
                    width = (int)Number(ref at, place, ExportLimits.SmallestSide, ExportLimits.LargestSide);
                    break;
                case "height":
                    height = (int)Number(ref at, place, ExportLimits.SmallestSide, ExportLimits.LargestSide);
                    break;
            }
        });
        var output = new PackageOutput(person, new ExportSize(width, height));
        if (person.Contains('/', StringComparison.Ordinal) || !ExportNames.IsFolderOfASet(person)) throw Refused(PackageRefusal.Value, row + ".person", "not a set's word for a person");
        if (output.Size.Pixels > ExportLimits.LargestPixels) throw Refused(PackageRefusal.Value, row, "a picture larger than any a set has");
        if (shape != output.Shape) throw Refused(PackageRefusal.Value, row + ".shape", "not the shape of that width and height");
        return folder == output.Folder ? output : throw Refused(PackageRefusal.Value, row + ".folder", "not the folder of that person and size");
    }

    private PackageSheet Sheet(ref Utf8JsonReader json)
    {
        var (shown, held) = (0, 0);
        IReadOnlyList<string> pages = [];
        Each(ref json, "sheet", ["pages", "shown", "heldBack"], 0, (ref Utf8JsonReader at, string field) =>
        {
            if (field == "pages") pages = List(ref at, "sheet.pages", PackageLimits.Files, "more pages than a package has files", (ref Utf8JsonReader row) => Text(ref row, "sheet.pages[]", PackagePath.Longest));
            else if (field == "shown") shown = (int)Number(ref at, "sheet.shown", 0, ExportLimits.People);
            else held = (int)Number(ref at, "sheet.heldBack", 0, ExportLimits.People);
        });
        return pages.Count > 0 ? new PackageSheet(pages, shown, held) : throw Refused(PackageRefusal.Value, "sheet.pages", "a contact sheet has a page");
    }

    private PackageOgraf Ograf(ref Utf8JsonReader json)
    {
        IReadOnlyList<string> graphics = [];
        Each(ref json, "ograf", ["folder", "graphics"], 0, (ref Utf8JsonReader at, string field) =>
        {
            if (field == "folder") One(ref at, "ograf.folder", PackageOgraf.Folder);
            else graphics = List(ref at, "ograf.graphics", ExportLimits.People, "more graphics than people", (ref Utf8JsonReader row) => Text(ref row, "ograf.graphics[]", PackagePath.Longest));
        });
        return new PackageOgraf(graphics);
    }

    private PackageFont Font(ref Utf8JsonReader json)
    {
        var (family, style, hash, from, licence) = ("", "", "", "", "");
        Each(ref json, "fonts[]", ["family", "style", "hash", "from", "licence"], 0, (ref Utf8JsonReader at, string field) =>
        {
            var place = "fonts[]." + field;
            switch (field)
            {
                case "family":
                    family = Text(ref at, place, PackageLimits.Text);
                    break;
                case "style":
                    style = Text(ref at, place, PackageLimits.Text, empty: true);
                    break;
                case "hash":
                    hash = Hash(ref at, place);
                    break;
                case "from":
                    from = OneOf(ref at, place, "patterns", "system");
                    break;
                case "licence":
                    licence = OneOf(ref at, place, "OFL-1.1", "not known here");
                    break;
            }
        });
        var font = new PackageFont(family, style, hash, from == "patterns");
        return licence == font.Licence ? font : throw Refused(PackageRefusal.Value, "fonts[].licence", "not what is known of a face from there");
    }

    private PackageFile File(ref Utf8JsonReader json)
    {
        var (path, size, hash) = ("", 0L, "");
        Each(ref json, "files[]", ["path", "size", "hash"], 0, (ref Utf8JsonReader at, string field) =>
        {
            if (field == "path") path = Text(ref at, "files[].path", PackagePath.Longest, code: PackageRefusal.Path);
            else if (field == "size") size = Number(ref at, "files[].size", 0, PackageLimits.Number);
            else hash = Hash(ref at, "files[].hash");
        });
        return new PackageFile(path, size, hash);
    }

    // ---- what the parts say of each other -------------------------------------------------------------------------

    /// <summary>Everything the manifest speaks of is in its list of files, and each output has its pictures from the first to the last and no others.</summary>
    private void Agree(PackageManifest m)
    {
        var listed = m.Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        void There(string path, string at, int row)
        {
            _row = row;
            if (!listed.Contains(path)) throw Refused(PackageRefusal.Disagrees, at, "not one of the files");
        }
        There(PackageMedia.List, "media.list", 0);
        There(PackageManifest.TitlesFile, "titles", 0);
        Listed(m.Sheet.Pages, "sheet.pages[]", "sheet/", ".png");
        if (m.Ograf is { } ograf) Listed(ograf.Graphics, "ograf.graphics[]", PackageOgraf.Folder + "/", ".ograf.json");

        var people = m.Media.Outputs.Select(o => o.Person).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if (people > ExportLimits.People) throw Refused(PackageRefusal.TooMany, "media.outputs", "more people than a package has");
        if (m.Media.Outputs.Select(o => o.Size).Distinct().Count() > ExportLimits.Sizes) throw Refused(PackageRefusal.TooMany, "media.outputs", "more sizes than a package has");
        if (m.Sheet.Shown + m.Sheet.HeldBack != people) throw Refused(PackageRefusal.Disagrees, "sheet", "its people are not as many as the pictures'");

        var folders = m.Files.CountBy(f => f.Path[..Math.Max(0, f.Path.LastIndexOf('/'))], StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < m.Media.Outputs.Count; i++)
        {
            _row = i;
            var output = m.Media.Outputs[i];
            if (!outputs.Add(output.Folder)) throw Refused(PackageRefusal.Twice, "media.outputs[]", "one person at one size twice");
            // counted first: only a folder with that many files is looked through name by name
            var whole = folders.GetValueOrDefault(output.Folder) == m.Media.Frames;
            for (var n = 0; whole && n < m.Media.Frames; n++) whole = listed.Contains(m.Media.PictureOf(output, n));
            if (!whole) throw Refused(PackageRefusal.Disagrees, "media.outputs[]", "its files are not its pictures, from the first to the last and no others");
        }

        void Listed(IReadOnlyList<string> paths, string at, string begins, string ends)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < paths.Count; i++)
            {
                There(paths[i], at, i);
                if (!paths[i].StartsWith(begins, StringComparison.Ordinal) || !paths[i].EndsWith(ends, StringComparison.Ordinal)) throw Refused(PackageRefusal.Value, at, $"not a '{ends}' in '{begins}'");
                if (!seen.Add(paths[i])) throw Refused(PackageRefusal.Twice, at, "there twice");
            }
        }
    }

    // ---- one value ------------------------------------------------------------------------------------------------

    /// <summary>One object: each field it knows is given to <paramref name="take"/>, any other passed over and named. All but the last <paramref name="may"/> of them have to be there.</summary>
    private void Each(ref Utf8JsonReader json, string at, string[] fields, int may, Take take)
    {
        if (json.TokenType != JsonTokenType.StartObject) throw Refused(PackageRefusal.Field, at, "not an object");
        var seen = 0u;
        while (json.Read() && json.TokenType != JsonTokenType.EndObject)
        {
            var i = 0;
            while (i < fields.Length && !json.ValueTextEquals(fields[i])) i++;
            if (i == fields.Length)
            {
                var name = (at.Length == 0 ? "" : at + ".") + Shown(json.GetString()!);
                if (_unknown.Count < PackageLimits.Unknown && !_unknown.Contains(name)) _unknown.Add(name);
                json.Read();
                json.Skip();
                continue;
            }
            seen |= 1u << i;
            json.Read();
            take(ref json, fields[i]);
        }
        for (var i = 0; i < fields.Length - may; i++)
        {
            if ((seen & (1u << i)) == 0) throw Refused(PackageRefusal.Field, (at.Length == 0 ? "" : at + ".") + fields[i], "not there");
        }
    }

    private List<T> List<T>(ref Utf8JsonReader json, string at, int most, string more, Row<T> row)
    {
        if (json.TokenType != JsonTokenType.StartArray) throw Refused(PackageRefusal.Field, at, "not a list");
        var rows = new List<T>();
        for (_row = 0; json.Read() && json.TokenType != JsonTokenType.EndArray; _row++)
        {
            if (rows.Count == most) throw Refused(PackageRefusal.TooMany, at, more);
            rows.Add(row(ref json));
        }
        return rows;
    }

    /// <summary>A whole number in digits alone: "3.0", "1e3" and "-0" are whole to one program and not to another.</summary>
    private long Number(ref Utf8JsonReader json, string at, long least, long most)
    {
        if (json.TokenType != JsonTokenType.Number) throw Refused(PackageRefusal.Field, at, "not a number");
        var digits = json.ValueSpan;
        if (digits.ContainsAnyExceptInRange((byte)'0', (byte)'9') || !Utf8Parser.TryParse(digits, out long n, out var used) || used != digits.Length || n < least || n > most)
        {
            throw Refused(PackageRefusal.Value, at, least == most ? string.Create(CultureInfo.InvariantCulture, $"not {least}") : string.Create(CultureInfo.InvariantCulture, $"not a whole number in digits alone, from {least} to {most}"));
        }
        return n;
    }

    /// <summary>A text with nothing in it that shows as something else than it is.</summary>
    private string Text(ref Utf8JsonReader json, string at, int longest, bool empty = false, string code = PackageRefusal.Value)
    {
        if (json.TokenType != JsonTokenType.String) throw Refused(PackageRefusal.Field, at, "not a text");
        // six bytes is the longest a UTF-16 unit is written with: no text of a hundred megabytes is made to be refused
        if (json.ValueSpan.Length > longest * 6L || Name(ref json) is not { } text) throw Refused(code, at, "longer than it may be, or half of a pair of surrogates");
        if (text.Length > longest || (text.Length == 0 && !empty)) throw Refused(code, at, string.Create(CultureInfo.InvariantCulture, $"not {(empty ? 0 : 1)} to {longest} characters long"));
        return text.Any(c => char.IsControl(c) || ExportNames.Turns(c)) ? throw Refused(code, at, "a control character or a mark that turns a line round is in it") : text;
    }

    private string Hash(ref Utf8JsonReader json, string at)
        => Text(ref json, at, PackageLimits.Text) is var hash && PackageManifest.IsHash(hash) ? hash : throw Refused(PackageRefusal.Value, at, "not 'sha256:' and 64 small hex digits");

    private void One(ref Utf8JsonReader json, string at, string only) => OneOf(ref json, at, only);

    private string OneOf(ref Utf8JsonReader json, string at, params string[] words)
    {
        if (json.TokenType != JsonTokenType.String) throw Refused(PackageRefusal.Field, at, "not a text");
        foreach (var w in words)
        {
            if (Is(ref json, w)) return w;
        }
        throw Refused(PackageRefusal.Value, at, $"not {string.Join(" or ", words.Select(w => $"'{w}'"))}");
    }
}
