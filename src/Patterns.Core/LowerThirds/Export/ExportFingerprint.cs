using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// What one output's pictures are made of, a hash of each part on its own, so that what changed can be told. Two outputs of
/// one size with the same parts are the same pictures; the other way round is not promised: a part counts what the design
/// holds and does not show.
/// </summary>
public sealed record ExportParts(string Design, string Person, string Pictures, string Brand, string Fonts, string Frames, string Maker)
{
    /// <summary>One hash of them all at a size.</summary>
    public string Fingerprint(ExportSize size) => ExportHash.Of(size.ToString(), Design, Person, Pictures, Brand, Fonts, Frames, Maker);
}

/// <summary>One person at one size: what has a folder of its own, and is drawn or kept whole. Its parts are null where nobody could tell all of them.</summary>
public sealed record ExportOutput(ExportPerson Person, ExportSize Size, ExportParts? Parts)
{
    /// <summary>"p0001/1920x1080".</summary>
    public string Folder { get; } = $"{Person.Folder}/{Size}";

    /// <summary>One hash of all of it and of the size; "" without the parts.</summary>
    public string Fingerprint { get; } = Parts?.Fingerprint(Size) ?? "";
}

/// <summary>SHA-256 in lower hex, as every hash in a set's marker is.</summary>
public static class ExportHash
{
    public const int Length = 64;

    public static string Of(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Several words as one, no two lists of them alike: each has its length before it.</summary>
    public static string Of(params string[] words)
    {
        var all = new StringBuilder();
        foreach (var w in words) all.Append(CultureInfo.InvariantCulture, $"{w.Length}:{w}\n");
        return Of(Encoding.UTF8.GetBytes(all.ToString()));
    }

    /// <summary>A file by all that is in it; "" for one that does not open.</summary>
    public static string OfFile(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexStringLower(SHA256.HashData(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "";
        }
    }

    public static bool Is(string? words) => words is { Length: Length } && words.All(char.IsAsciiHexDigitLower);
}

/// <summary>One hash over the names, the lengths and the bytes of files, in the order they are given.</summary>
public sealed class ExportFilesHash : IDisposable
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public void Add(string path, ReadOnlySpan<byte> bytes)
    {
        _hash.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{path.Length}:{path} {bytes.Length}\n")));
        _hash.AppendData(bytes);
    }

    /// <summary>The hash of what was given since it was last asked for.</summary>
    public string Taken() => Convert.ToHexStringLower(_hash.GetHashAndReset());

    public void Dispose() => _hash.Dispose();
}

/// <summary>
/// The parts of an output, from whole objects less a short list of what no picture shows: a property that is added to the
/// model is counted without anybody thinking of it. No path is in any part, nor when a file was written: the same show in
/// another folder is the same pictures.
/// </summary>
internal static class ExportFingerprint
{
    /// <summary>Of a design: which one it is and where it came from, and the words, which are a person's.</summary>
    private static readonly string[] NotOfDesign =
    {
        nameof(LowerThirdDesign.Id), nameof(LowerThirdDesign.Name), nameof(LowerThirdDesign.Preset), nameof(LowerThirdDesign.Origin),
        nameof(LowerThirdDesign.PersonName), nameof(LowerThirdDesign.PersonRole), nameof(LowerThirdDesign.Company),
    };

    /// <summary>Of an element: which one it is, and its file, which counts by what is in it.</summary>
    private static readonly string[] NotOfElement = { nameof(LowerThirdElement.Id), nameof(LowerThirdElement.Name), nameof(LowerThirdElement.Path), nameof(LowerThirdElement.Covered) };

    /// <summary>Of a person: who they are to the desk and to their sheet, what is never drawn, and their file.</summary>
    private static readonly string[] NotOfPerson = { nameof(LowerThirdEntry.Id), nameof(LowerThirdEntry.SheetId), nameof(LowerThirdEntry.HereAtLoss), nameof(LowerThirdEntry.HoldBack), nameof(LowerThirdEntry.Note), nameof(LowerThirdEntry.Photo) };

    /// <summary>The numbers a layout has in place of the design's own, and a place in place of the element's.</summary>
    private static readonly string[] OfBox = typeof(ILowerThirdBox).GetProperties().Select(p => p.Name).ToArray();
    private static readonly string[] OfPlace = typeof(ILowerThirdPlace).GetProperties().Select(p => p.Name).ToArray();

    /// <summary>
    /// The design as a canvas of this size draws it: the numbers of the layout it is drawn in and of no other. What a person
    /// puts into it, their words and their photograph, is in the other parts, so it is the same for everybody.
    /// </summary>
    public static string Design(LowerThirdDesign design, ExportSize size)
    {
        var layout = LowerThirdLayouts.On(design, size.Width, size.Height);
        var drawn = Json(design, [.. NotOfDesign, nameof(LowerThirdDesign.Layouts)]);
        if (layout is not null)
        {
            Without(drawn, OfBox);
            drawn["Layout"] = Json(layout, nameof(LowerThirdLayout.Places));
        }
        var elements = drawn[nameof(LowerThirdDesign.Elements)]!.AsArray();
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i]!.AsObject();
            Without(element, NotOfElement);
            if (layout is null || LowerThirdLayouts.OwnPlaceOf(layout, design.Elements[i]) is not { } place) continue;
            Without(element, OfPlace);
            element["Place"] = Json(place, nameof(LowerThirdPlace.ElementId));
        }
        return Hash(drawn);
    }

    /// <summary>
    /// All of a design that is edited on its page, for whether it still is what it was. What a cue writes into it is no edit: the words, and the
    /// file of the element a photograph goes into, which is asked about where the photographs are known. Any other picture counts by its file's name: the folder it is in may be another machine's.
    /// </summary>
    public static string Edited(LowerThirdDesign design)
    {
        var whole = Json(design, NotOfDesign);
        var photo = LowerThirdsConfig.PhotoElement(design);
        foreach (var (e, json) in design.Elements.Zip(whole[nameof(LowerThirdDesign.Elements)]!.AsArray()))
        {
            Without(json!.AsObject(), [nameof(LowerThirdElement.Covered)]);
            json[nameof(LowerThirdElement.Path)] = e == photo ? "" : Path.GetFileName(e.Path);
        }
        return Hash(whole);
    }

    public static string Person(LowerThirdEntry entry) => Hash(Json(entry, NotOfPerson));

    /// <param name="logo">The hash of what is in the logo's file, "" for none.</param>
    public static string Brand(BrandKit brand, string logo)
    {
        var kit = Json(brand, nameof(BrandKit.LogoPath));
        kit["Logo"] = logo;
        return Hash(kit);
    }

    public static string Frames(ExportPlan plan)
        => ExportHash.Of(plan.Still ? "still" : "sequence", plan.Rate.ToString(), Number(plan.RunHoldMs), Number(plan.Frames), plan.Still ? plan.StillAt.ToString("R", CultureInfo.InvariantCulture) : "");

    private static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

    private static JsonObject Json<T>(T whole, params string[] without)
    {
        var json = JsonNode.Parse(JsonUtil.Serialize(whole))!.AsObject();
        Without(json, without);
        return json;
    }

    private static void Without(JsonObject json, string[] names)
    {
        foreach (var name in names) json.Remove(name);
    }

    private static string Hash(JsonObject json) => ExportHash.Of(JsonSerializer.SerializeToUtf8Bytes(json));
}
