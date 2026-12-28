using System.Text.Encodings.Web;
using System.Text.Json;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>Why a manifest cannot be trusted as a list: a code for a program, where in it, and the words. The words never repeat what the manifest says.</summary>
public sealed record PackageRefusal(string Code, string At, string Words)
{
    public const string
        NoManifest = "no-manifest",
        TooLong = "too-long",
        NotJson = "not-json",
        OtherKind = "other-kind",
        Newer = "newer",
        /// <summary>A field that is not there, or holds another kind of thing.</summary>
        Field = "field",
        /// <summary>A field that holds what no package of this version may say.</summary>
        Value = "value",
        Path = "path",
        /// <summary>One field, file or output given twice.</summary>
        Twice = "twice",
        TooMany = "too-many",
        /// <summary>Two parts of the manifest, or the manifest and the set's own list, say different things.</summary>
        Disagrees = "disagrees";

    /// <param name="at">With "[]" where the place in a list goes, counted from 0 as JSON's readers do.</param>
    internal static PackageRefusal Of(string code, string at, int index, string words)
    {
        var where = at.Replace("[]", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{index}]"), StringComparison.Ordinal);
        return new PackageRefusal(code, where, where.Length == 0 ? words : $"'{where}': {words}");
    }
}

/// <summary>What the package's pictures play as. <paramref name="Rate"/> and <paramref name="Hold"/> are null for a still.</summary>
public sealed record PackageMedia(bool Still, ExportRate? Rate, int Frames, PackageHold? Hold, IReadOnlyList<PackageOutput> Outputs)
{
    /// <summary>The set's own folder in the package, and its list.</summary>
    public const string Folder = "media", List = Folder + "/" + ExportMarker.Name;

    /// <summary>One picture of an output, or the one of a still, by its path in the package.</summary>
    public string PictureOf(PackageOutput output, int frame) => $"{Folder}/{ExportNames.PictureOf(output.Person, output.Size, Still ? null : frame)}";
}

/// <summary>The first frame that stands still and the first of the way out, counted from 0; null for one that no frame falls on.</summary>
public sealed record PackageHold(int? First, int? Out);

/// <summary>One person at one size. <paramref name="Person"/> is the set's word for them, and never their name.</summary>
public sealed record PackageOutput(string Person, ExportSize Size)
{
    public string Folder => $"{PackageMedia.Folder}/{Person}/{Size}";

    public string Shape => LowerThirdShapes.Word(LowerThirdShapes.Of(Size.Width, Size.Height));
}

/// <summary>The contact sheet's pages, how many people are on them and how many were held back from them.</summary>
public sealed record PackageSheet(IReadOnlyList<string> Pages, int Shown, int HeldBack);

/// <summary>The graphics for a player of OGraf, where the package has any.</summary>
public sealed record PackageOgraf(IReadOnlyList<string> Graphics)
{
    public const string Folder = "ograf";
}

/// <summary>A face the pictures were drawn with. The font itself is never in a package.</summary>
/// <param name="Ours">It is one of the files inside Patterns, known by its hash.</param>
public sealed record PackageFont(string Family, string Style, string Hash, bool Ours)
{
    public string From => Ours ? "patterns" : "system";

    /// <summary>What is known of its licence: that of the files inside Patterns, and nothing of any other.</summary>
    public string Licence => Ours ? "OFL-1.1" : "not known here";
}

/// <summary>One file of the package by its path in it, its length and the SHA-256 of its bytes.</summary>
public readonly record struct PackageFile(string Path, long Size, string Hash);

/// <summary>What was made of a manifest's bytes: the manifest or why not, and the fields of it this Patterns does not know.</summary>
public sealed record PackageRead(PackageManifest? Manifest, PackageRefusal? Refusal, IReadOnlyList<string> Unknown);

/// <summary>
/// The list that makes a folder a delivery package: every other file of it by length and hash, and how the pictures are to be
/// played. The SHA-256 of the bytes of this file as they lie on the disk is the package's identity: nothing is ever written again
/// to work it out. No person's name, machine, path of ours, time or version of Patterns is in it, so the same package made twice by
/// one build on one machine has the same bytes.
/// </summary>
public sealed record PackageManifest
{
    /// <summary>The manifest's own file: written after everything it lists.</summary>
    public const string Name = "patterns-package.json";

    /// <summary>The approval of these exact bytes, beside the manifest and in no list.</summary>
    public const string Approval = "patterns-approval.json";

    /// <summary>What says that a folder is a package under way.</summary>
    public const string Begin = "patterns-package.part";

    /// <summary>The people and the design, for another Patterns.</summary>
    public const string TitlesFile = "desk/titles.json";

    internal const string Kind = "patterns title package";
    internal const int Version = 1;

    /// <summary>What every hash in a package begins with.</summary>
    private const string HashPrefix = "sha256:";

    /// <summary>The set's name, for people: no reader makes a path of it.</summary>
    public required string Called { get; init; }

    public required int Release { get; init; }

    public required PackageMedia Media { get; init; }

    public required PackageSheet Sheet { get; init; }

    public PackageOgraf? Ograf { get; init; }

    public IReadOnlyList<PackageFont> Fonts { get; init; } = [];

    /// <summary>What an operator was told when the set was made, each as it says it without anybody's name.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Every file of the package but this one and the approval.</summary>
    public required IReadOnlyList<PackageFile> Files { get; init; }

    /// <summary>The hash a manifest names a file by, and an approval names a manifest by.</summary>
    public static string HashOf(ReadOnlySpan<byte> bytes) => HashPrefix + ExportHash.Of(bytes);

    /// <summary>The same for a hash already made, in lower hex.</summary>
    public static string HashOf(string hex) => HashPrefix + hex;

    public static bool IsHash(string? words) => words is not null && words.StartsWith(HashPrefix, StringComparison.Ordinal) && ExportHash.Is(words[HashPrefix.Length..]);

    /// <summary>"1a2b 3c4d 5e6f": the beginning of a hash, short enough for two people to read to each other. Comparing is always of the whole.</summary>
    public static string Short(string hash) => IsHash(hash) ? $"{hash[7..11]} {hash[11..15]} {hash[15..19]}" : "";

    /// <summary>The manifest's bytes, and why no reader would take them: what is written is held to the rules it is read by.</summary>
    public (byte[] Bytes, PackageRefusal? Refusal) Write()
    {
        if (Files.Count > PackageLimits.Files) return ([], PackageRefusal.Of(PackageRefusal.TooMany, "files", 0, PackageLimits.FilesWords));
        var bytes = Written();
        return (bytes, Read(bytes).Refusal);
    }

    /// <summary>A manifest longer than any may be: it is not read at all.</summary>
    internal static readonly PackageRefusal TooLong = PackageRefusal.Of(PackageRefusal.TooLong, "", 0, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"it is longer than {PackageLimits.Manifest} bytes"));

    /// <summary>No manifest is there: a package under way, or none.</summary>
    internal static readonly PackageRefusal None = PackageRefusal.Of(PackageRefusal.NoManifest, "", 0, $"no '{Name}' is there");

    /// <summary>What a manifest's bytes say, or why they cannot be trusted. Never throws for what is in them.</summary>
    public static PackageRead Read(ReadOnlySpan<byte> bytes) => new PackageManifestReader().Read(bytes);

    private byte[] Written()
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("kind", Kind);
            json.WriteNumber("version", Version);
            json.WriteString("name", Called);
            json.WriteNumber("release", Release);
            Write(json, Media);
            json.WriteStartObject("sheet");
            Write(json, "pages", Sheet.Pages);
            json.WriteNumber("shown", Sheet.Shown);
            json.WriteNumber("heldBack", Sheet.HeldBack);
            json.WriteEndObject();
            json.WriteString("titles", TitlesFile);
            if (Ograf is null) json.WriteNull("ograf");
            else
            {
                json.WriteStartObject("ograf");
                json.WriteString("folder", PackageOgraf.Folder);
                Write(json, "graphics", Ograf.Graphics);
                json.WriteEndObject();
            }
            json.WriteStartArray("fonts");
            foreach (var font in Fonts.OrderBy(f => f.Family, StringComparer.Ordinal).ThenBy(f => f.Style, StringComparer.Ordinal).ThenBy(f => f.Hash, StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("family", font.Family);
                json.WriteString("style", font.Style);
                json.WriteString("hash", font.Hash);
                json.WriteString("from", font.From);
                json.WriteString("licence", font.Licence);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            Write(json, "notes", Notes);
            json.WriteStartArray("files");
            foreach (var file in Files.OrderBy(f => f.Path, StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("path", file.Path);
                json.WriteNumber("size", file.Size);
                json.WriteString("hash", file.Hash);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        bytes.WriteByte((byte)'\n');
        return bytes.ToArray();
    }

    private static void Write(Utf8JsonWriter json, PackageMedia media)
    {
        json.WriteStartObject("media");
        json.WriteString("folder", PackageMedia.Folder);
        json.WriteString("list", PackageMedia.List);
        json.WriteString("as", media.Still ? "still" : "sequence");
        if (media.Rate is { } rate)
        {
            json.WriteStartObject("rate");
            json.WriteNumber("num", rate.Num);
            json.WriteNumber("den", rate.Den);
            json.WriteEndObject();
        }
        json.WriteNumber("frames", media.Frames);
        if (media.Hold is { } hold)
        {
            json.WriteStartObject("hold");
            Write(json, "first", hold.First);
            Write(json, "out", hold.Out);
            json.WriteEndObject();
        }
        json.WriteStartObject("picture");
        json.WriteString("format", "png");
        json.WriteNumber("bits", PackageLimits.Bits);
        foreach (var (name, value) in PackageLimits.Picture.Skip(1)) json.WriteString(name, value);
        json.WriteEndObject();
        json.WriteStartArray("outputs");
        foreach (var output in media.Outputs)
        {
            json.WriteStartObject();
            json.WriteString("folder", output.Folder);
            json.WriteString("person", output.Person);
            json.WriteNumber("width", output.Size.Width);
            json.WriteNumber("height", output.Size.Height);
            json.WriteString("shape", output.Shape);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void Write(Utf8JsonWriter json, string name, int? number)
    {
        if (number is { } n) json.WriteNumber(name, n);
        else json.WriteNull(name);
    }

    private static void Write(Utf8JsonWriter json, string name, IReadOnlyList<string> words)
    {
        json.WriteStartArray(name);
        foreach (var w in words) json.WriteStringValue(w);
        json.WriteEndArray();
    }
}
