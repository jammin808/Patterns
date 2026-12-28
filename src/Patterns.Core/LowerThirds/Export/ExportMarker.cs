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

    /// <summary>What this build writes. The one before it is read too: a set of it is ours, and says nothing of what it was made of.</summary>
    private const int Version = 2;
    private const int Oldest = 1;

    /// <summary>A list of a million files is some 60 MB; past this it is no list of ours.</summary>
    internal const long LargestBytes = 256_000_000;

    /// <param name="plan">The set's plan. Its order is the marker's, whatever order the files were written in.</param>
    /// <param name="files">Every file of the set and its size.</param>
    /// <param name="hashes">Of each output by its folder, and of the list of the people by its name: one hash over its files' names, lengths and bytes in order.</param>
    public static byte[] Of(ExportPlan plan, IReadOnlyDictionary<string, long> files, IReadOnlyDictionary<string, string> hashes)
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
            json.WriteNumber("holdMs", plan.RunHoldMs);
            if (plan.Still) json.WriteNumber("atSeconds", plan.StillAt);
            else
            {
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
            Made(json, plan);
            json.WriteStartObject("outputs");
            foreach (var output in plan.Outputs)
            {
                json.WriteStartObject(output.Folder);
                if (output.Parts is { } parts)
                {
                    json.WriteString("fingerprint", output.Fingerprint);
                    json.WriteString("fonts", parts.Fonts);
                }
                json.WriteString("files", hashes[output.Folder]);
                json.WriteEndObject();
            }
            json.WriteEndObject();
            json.WriteString("sheet", hashes[People]);
            json.WriteStartObject("files");
            foreach (var path in plan.Outputs.SelectMany(plan.PicturesOf).Append(People)) json.WriteNumber(path, files[path]);
            json.WriteEndObject();
            json.WriteEndObject();
        }
        bytes.WriteByte((byte)'\n');
        return bytes.ToArray();
    }

    /// <summary>What the set's pictures are made of, each part once: a hash, and never what it is of.</summary>
    private static void Made(Utf8JsonWriter json, ExportPlan plan)
    {
        json.WriteStartObject("made");
        var told = plan.Outputs.Where(o => o.Parts is not null).ToList();
        if (told.Count > 0)
        {
            var one = told[0].Parts!;
            json.WriteStartObject("designs");
            foreach (var of in told.GroupBy(o => LowerThirdShapes.Of(o.Size.Width, o.Size.Height)).OrderBy(g => g.Key)) json.WriteString(LowerThirdShapes.Word(of.Key), of.First().Parts!.Design);
            json.WriteEndObject();
            json.WriteString("brand", one.Brand);
            json.WriteString("frames", one.Frames);
            json.WriteString("maker", one.Maker);
            json.WriteStartObject("people");
            foreach (var of in told.GroupBy(o => o.Person.Folder))
            {
                json.WriteStartObject(of.Key);
                json.WriteString("words", of.First().Parts!.Person);
                json.WriteString("pictures", of.First().Parts!.Pictures);
                json.WriteEndObject();
            }
            json.WriteEndObject();
        }
        json.WriteEndObject();
    }

    private static void Frame(Utf8JsonWriter json, string name, long? frame)
    {
        if (frame is { } n) json.WriteNumber(name, n);
        else json.WriteNull(name);
    }

    /// <summary>The files a folder's marker lists, by path and size; null when it has no marker, or one that is not ours.</summary>
    public static IReadOnlyDictionary<string, long>? Read(string folder) => Record(folder)?.Files;

    /// <summary>All a folder's marker says; null when it has no marker, one of a later version, or one that is not as an export writes it.</summary>
    public static ExportRecord? Record(string folder)
    {
        var file = new FileInfo(Path.Combine(folder, Name));
        if (!file.Exists || ExportDisk.IsLink(file) || file.Length > LargestBytes) return null;
        return Of(File.ReadAllBytes(file.FullName), new JsonDocumentOptions(), (root, version) => ExportRecord.Of(root, version));
    }

    /// <summary>
    /// What a marker's bytes say of how the set plays and what it holds; null for one of any version but this build's, for one that is not as
    /// an export writes it, and for one with a field twice, which two programs read two ways.
    /// </summary>
    /// <param name="tokens">The most words, numbers and brackets it may have. They are counted before any is kept: what keeps them takes many times the bytes they are written in.</param>
    public static ExportTold? Told(ReadOnlyMemory<byte> bytes, long tokens = long.MaxValue, CancellationToken stop = default)
        => IsWithin(bytes.Span, tokens, stop)
            ? Of(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false }, (root, version) => version == Version && ExportRecord.Of(root, version, stop) is { } record ? ExportTold.Of(root, record) : null)
            : null;

    private static bool IsWithin(ReadOnlySpan<byte> bytes, long tokens, CancellationToken stop)
    {
        var json = new Utf8JsonReader(bytes);
        try
        {
            for (var n = 0L; json.Read(); n++)
            {
                if (n == tokens) return false;
                if (n % 4096 == 0) stop.ThrowIfCancellationRequested();
            }
            return true;
        }
        catch (JsonException)
        {
            return false;                                         // no JSON at all
        }
    }

    private static T? Of<T>(ReadOnlyMemory<byte> bytes, JsonDocumentOptions options, Func<JsonElement, int, T?> take) where T : class
    {
        try
        {
            using var json = JsonDocument.Parse(bytes, options);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != Kind
                || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v is < Oldest or > Version) return null;
            return take(root, v);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;                                          // no JSON, or bytes in one of its words that are no text
        }
    }

    /// <summary>What the begin-file says to whoever finds one.</summary>
    internal static readonly byte[] BeginWords = Encoding.UTF8.GetBytes("Patterns was writing lower thirds here. The next export of this name removes this folder.\n");
}
