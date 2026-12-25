using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// The file that makes a folder a finished set: what is in it, by name and size, and how it was made. It holds no name of a person,
/// no design, no machine, no path outside the set and no time, so the same export twice gives the same bytes and the list
/// can go wherever the pictures go.
/// </summary>
public static class ExportMarker
{
    /// <summary>The marker's name: written after everything it lists.</summary>
    public const string Name = "patterns-export.json";

    /// <summary>What says a folder is an export under way. No finished set has it.</summary>
    public const string Begin = "patterns-export.part";

    /// <summary>The set's list of its people.</summary>
    public const string People = "people.csv";

    private const string Kind = "patterns lower thirds";
    private const int Version = 1;

    /// <summary>A list of a million files is some 60 MB; past this it is no list of ours.</summary>
    private const long LargestBytes = 256_000_000;

    public static byte[] Of(ExportPlan plan, IReadOnlyList<KeyValuePair<string, long>> files)
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("kind", Kind);
            json.WriteNumber("version", Version);
            json.WriteString("as", plan.Still ? "still" : "sequence");
            json.WriteString("rate", plan.Rate.ToString());
            json.WriteNumber("frames", plan.Frames);
            if (plan.Still) json.WriteNumber("atSeconds", plan.StillAt);
            else
            {
                json.WriteNumber("holdMs", plan.RunHoldMs);
                Frame(json, "firstHoldFrame", plan.Clock.FirstHold);
                Frame(json, "firstOutFrame", plan.Clock.FirstOut);
            }
            json.WriteString("picture", "PNG, 8 bits a channel, straight alpha, sRGB values");
            json.WriteStartArray("sizes");
            foreach (var size in plan.Sizes) json.WriteStringValue(size.ToString());
            json.WriteEndArray();
            json.WriteStartArray("people");
            foreach (var person in plan.People) json.WriteStringValue(person.Folder);
            json.WriteEndArray();
            json.WriteStartArray("notes");
            foreach (var words in plan.Notes.Select(n => n.Listed).Where(w => w.Length > 0).Distinct()) json.WriteStringValue(words);
            json.WriteEndArray();
            json.WriteStartObject("files");
            foreach (var (path, size) in files) json.WriteNumber(path, size);
            json.WriteEndObject();
            json.WriteEndObject();
        }
        bytes.WriteByte((byte)'\n');
        return bytes.ToArray();
    }

    private static void Frame(Utf8JsonWriter json, string name, long? frame)
    {
        if (frame is { } n) json.WriteNumber(name, n);
        else json.WriteNull(name);
    }

    /// <summary>The files a folder's marker lists, by path and size; null when it has no marker, or one that is not ours.</summary>
    public static IReadOnlyDictionary<string, long>? Read(string folder)
    {
        var file = new FileInfo(Path.Combine(folder, Name));
        if (!file.Exists || ExportDisk.IsLink(file) || file.Length > LargestBytes) return null;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != Kind
                || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != Version
                || !root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object) return null;
            var listed = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var row in files.EnumerateObject())
            {
                if (row.Value.ValueKind != JsonValueKind.Number || !row.Value.TryGetInt64(out var size) || !listed.TryAdd(row.Name, size)) return null;
            }
            return listed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What the begin-file says to whoever finds one.</summary>
    internal static readonly byte[] BeginWords = Encoding.UTF8.GetBytes("Patterns was writing lower thirds here. The next export of this name removes this folder.\n");
}
