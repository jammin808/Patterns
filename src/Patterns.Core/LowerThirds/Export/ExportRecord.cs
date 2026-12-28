using System.Text.Json;
using Patterns.Core.LowerThirds;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>One output of a set as its marker has it: its pictures in the order they stand in, one hash over their names, lengths and bytes, and what they were made of where that is known.</summary>
public sealed record ExportMade(IReadOnlyList<KeyValuePair<string, long>> Pictures, string Files, ExportParts? Parts, string Fingerprint);

/// <summary>
/// What the marker of a finished set says: every file by its size, and of each output what it was made of. A set made before
/// a marker held that has its files here and nothing else: it is ours, and nothing can be told of what it was made of.
/// </summary>
public sealed class ExportRecord
{
    /// <summary>The first version that says what an output was made of.</summary>
    internal const int FirstWithParts = 2;

    private ExportRecord(IReadOnlyDictionary<string, long> files, IReadOnlyDictionary<string, ExportMade> outputs, string sheet)
    {
        Files = files;
        Outputs = outputs;
        Sheet = sheet;
    }

    /// <summary>Every file of the set by its path inside it, with its size.</summary>
    public IReadOnlyDictionary<string, long> Files { get; }

    /// <summary>By folder, "p0001/1920x1080"; empty for a set whose marker says nothing of them.</summary>
    public IReadOnlyDictionary<string, ExportMade> Outputs { get; }

    /// <summary>The hash of the set's list of its people; "" where the marker has none.</summary>
    public string Sheet { get; }

    /// <summary>What a marker's words say; null when any of it is not as an export writes it. The marker may be anybody's: each word of it is looked at so many times, however many outputs or people it says it has.</summary>
    internal static ExportRecord? Of(JsonElement root, int version, CancellationToken stop = default)
    {
        if (!root.TryGetProperty("files", out var rows) || rows.ValueKind != JsonValueKind.Object) return null;
        var files = new Dictionary<string, long>(StringComparer.Ordinal);
        var pictures = new Dictionary<string, List<KeyValuePair<string, long>>>(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateObject())
        {
            if (row.Value.ValueKind != JsonValueKind.Number || !row.Value.TryGetInt64(out var size) || !files.TryAdd(row.Name, size)) return null;
            if (row.Name.LastIndexOf('/') is not (> 0 and var end)) continue;
            if (!pictures.TryGetValue(row.Name[..end], out var of)) pictures[row.Name[..end]] = of = new List<KeyValuePair<string, long>>();
            of.Add(new KeyValuePair<string, long>(row.Name, size));
        }
        if (version < FirstWithParts) return new ExportRecord(files, new Dictionary<string, ExportMade>(StringComparer.Ordinal), "");
        if (Hash(root, "sheet") is not { } sheet || !files.ContainsKey(ExportMarker.People)) return null;
        if (!root.TryGetProperty("made", out var made) || made.ValueKind != JsonValueKind.Object || !root.TryGetProperty("outputs", out var outputs) || outputs.ValueKind != JsonValueKind.Object) return null;
        var parts = new Made(made);
        var found = new Dictionary<string, ExportMade>(StringComparer.Ordinal);
        foreach (var row in outputs.EnumerateObject())
        {
            stop.ThrowIfCancellationRequested();
            if (!pictures.TryGetValue(row.Name, out var of) || OutputOf(parts, row, of) is not { } output || !found.TryAdd(row.Name, output)) return null;
        }
        return found.Count == pictures.Count ? new ExportRecord(files, found, sheet) : null;
    }

    /// <summary>What the outputs share, taken out of the marker once: a name is looked for in JSON from one end to the other.</summary>
    private sealed class Made
    {
        public Made(JsonElement made)
        {
            Brand = Hash(made, "brand");
            Frames = Hash(made, "frames");
            Maker = Hash(made, "maker");
            foreach (var shape in Enum.GetValues<LowerThirdShape>().Select(LowerThirdShapes.Word)) Designs[shape] = Hash(made, "designs", shape);
            if (!made.TryGetProperty("people", out var people) || people.ValueKind != JsonValueKind.Object) return;
            foreach (var person in people.EnumerateObject()) People[person.Name] = (Hash(person.Value, "words"), Hash(person.Value, "pictures"));
        }

        public string? Brand { get; }
        public string? Frames { get; }
        public string? Maker { get; }
        public Dictionary<string, string?> Designs { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (string? Words, string? Pictures)> People { get; } = new(StringComparer.Ordinal);
    }

    private static ExportMade? OutputOf(Made made, JsonProperty row, List<KeyValuePair<string, long>> pictures)
    {
        if (Hash(row.Value, "files") is not { } files) return null;
        if (!row.Value.TryGetProperty("fingerprint", out _)) return new ExportMade(pictures, files, null, "");
        if (Hash(row.Value, "fingerprint") is not { } fingerprint || row.Name.Split('/') is not [var person, var size] || !ExportSize.TryParse(size, out var pixels)) return null;
        var shape = LowerThirdShapes.Word(LowerThirdShapes.Of(pixels.Width, pixels.Height));
        if (made.Designs.GetValueOrDefault(shape) is not { } design || !made.People.TryGetValue(person, out var of) || of is not ({ } words, { } shown)
            || made.Brand is not { } brand || Hash(row.Value, "fonts") is not { } fonts || made.Frames is not { } frames || made.Maker is not { } maker) return null;
        var parts = new ExportParts(design, words, shown, brand, fonts, frames, maker);
        return parts.Fingerprint(pixels) == fingerprint ? new ExportMade(pictures, files, parts, fingerprint) : null;
    }

    private static string? Hash(JsonElement at, params string[] names)
    {
        foreach (var name in names)
        {
            if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(name, out at)) return null;
        }
        return at.ValueKind == JsonValueKind.String && at.GetString() is { } words && ExportHash.Is(words) ? words : null;
    }
}
