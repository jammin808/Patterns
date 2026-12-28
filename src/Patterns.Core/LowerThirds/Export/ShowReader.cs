using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// Reads somebody's show, and a sheet of people, without touching either: nothing is moved, mended or written, and no
/// backup is taken in a file's place. The desk that owns the show may be saving it at that moment.
/// </summary>
public static class ShowReader
{
    /// <summary>The show in the file, brought up to this build in memory; or null and what is wrong with the file.</summary>
    public static ShowState? Read(string path, out string problem)
    {
        var name = Path.GetFileName(path);
        problem = "";
        try
        {
            var text = System.Text.Encoding.UTF8.GetString(Bytes(path)).TrimStart('\uFEFF');
            if (!IsShow(text))
            {
                problem = $"'{name}' is not a show";
                return null;
            }
            var state = JsonUtil.Deserialize<ShowState>(text)!;
            if (state.SchemaVersion > ShowState.CurrentSchemaVersion)
            {
                problem = $"'{name}' was written by a newer Patterns than this one: export it with that one";
                return null;
            }
            if ((Hole(state.Brand, nameof(ShowState.Brand)) ?? Hole(state.LowerThirds, nameof(ShowState.LowerThirds))) is { } hole)
            {
                problem = $"'{name}' cannot be read as a show: {hole} in it is null";
                return null;
            }
            SettingsStore.Migrate(state);
            return state;
        }
        catch (Exception ex)
        {
            problem = Words(name, ex, "a show");
            return null;
        }
    }

    /// <summary>
    /// The first section, list or row in this part of a show that a file holds as null and the model has no null for, by its
    /// place in the file; null when the part is whole. A text that is null is an empty one, as the desk's own fields take it.
    /// </summary>
    private static string? Hole(object? value, string at)
    {
        if (value is null) return at;
        if (value is string) return null;
        if (value is IEnumerable rows)
        {
            var n = 0;
            foreach (var row in rows)
            {
                if (Hole(row, $"{at}[{(n++).ToString(CultureInfo.InvariantCulture)}]") is { } hole) return hole;
            }
            return null;
        }
        var type = JsonUtil.Options.GetTypeInfo(value.GetType());
        if (type.Kind != JsonTypeInfoKind.Object) return null;
        foreach (var p in type.Properties)
        {
            if (p.Get is null) continue;
            var held = p.Get(value);
            if (held is null && p.IsGetNullable) continue;
            if (held is null && p.PropertyType == typeof(string) && p.Set is { } set) set(value, "");
            else if (Hole(held, $"{at}.{p.Name}") is { } hole) return hole;
        }
        return null;
    }

    /// <summary>The people of a CSV or of an Excel file's first sheet, as the desk's own import reads them; or null and what is wrong with the file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="notes">What there is to say of it.</param>
    /// <param name="problem">What is wrong with it, or "".</param>
    /// <param name="library">The show's own people, whose being held back a sheet that has no word of it does not end; null where nobody asks for that.</param>
    public static IReadOnlyList<LowerThirdEntry>? People(string path, out IReadOnlyList<string> notes, out string problem, IReadOnlyCollection<LowerThirdEntry>? library = null)
    {
        var name = Path.GetFileName(path);
        notes = Array.Empty<string>();
        problem = "";
        try
        {
            using var file = new MemoryStream(Bytes(path));
            using var text = new StreamReader(file);
            var table = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) ? XlsxTable.Read(file) : CsvTable.Parse(text.ReadToEnd());
            var read = LowerThirdLibrary.Import(table);
            if (read.Refusal.Length > 0)
            {
                problem = $"'{name}' is not read: {read.Refusal}";
                return null;
            }
            (IReadOnlyList<string> Notes, string Refusal) held = library is null || read.HasHolds ? ([], "") : LowerThirdLibrary.HoldAsIn(library, read.Entries);
            if (held.Refusal.Length > 0)
            {
                problem = $"'{name}' is not read: {held.Refusal}";
                return null;
            }
            notes = [.. read.Notes, .. held.Notes];
            if (read.Entries.Count > 0) return read.Entries;
            problem = $"'{name}' has nobody in it{(read.Notes.Count > 0 ? ": " + read.Notes[0] : "")}";
            return null;
        }
        catch (Exception ex)
        {
            problem = Words(name, ex, "a sheet of people");
            return null;
        }
    }

    /// <summary>The whole file, with every other program left free to read, write and replace it.</summary>
    private static byte[] Bytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var into = new MemoryStream();
        file.CopyTo(into);
        return into.ToArray();
    }

    /// <summary>An object that says which show format it is in: any other JSON would open as an empty show.</summary>
    private static bool IsShow(string text)
    {
        using var json = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(nameof(ShowState.SchemaVersion), out _);
    }

    private static string Words(string name, Exception ex, string what) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => $"'{name}' is not there",
        IOException or UnauthorizedAccessException => $"'{name}' could not be opened: {ex.Message}",
        _ => $"'{name}' cannot be read as {what}",
    };
}
