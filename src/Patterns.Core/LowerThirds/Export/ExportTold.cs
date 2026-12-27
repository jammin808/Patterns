using System.Text.Json;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>How a finished set says it is to be played, beside what it says of its files. The words are as they stand in the marker.</summary>
internal sealed record ExportTold(bool Still, string Rate, long Frames, int? FirstHold, int? FirstOut, IReadOnlyList<string> Sizes, IReadOnlyList<string> People, ExportRecord Record)
{
    /// <summary>The hold the set was made with; null for a set that does not say it.</summary>
    public int? HoldMs { get; private init; }

    /// <summary>The instant a still is of.</summary>
    public double? AtSeconds { get; private init; }

    /// <summary>What the operator was told when the set was made, each with nobody and nothing of the show named.</summary>
    public IReadOnlyList<string> Notes { get; private init; } = [];

    /// <summary>Null when any of it is not as an export writes it.</summary>
    internal static ExportTold? Of(JsonElement root, ExportRecord record)
    {
        if (Text(root, "as") is not ("still" or "sequence") || Text(root, "rate") is not { } rate || !root.TryGetProperty("frames", out var n) || n.ValueKind != JsonValueKind.Number || !n.TryGetInt64(out var frames)
            || Texts(root, "sizes") is not { } sizes || Texts(root, "people") is not { } people) return null;
        var still = Text(root, "as") == "still";
        var (first, last) = ((int?)null, (int?)null);
        return still || (Frame(root, "firstHoldFrame", out first) && Frame(root, "firstOutFrame", out last)) ? new ExportTold(still, rate, frames, first, last, sizes, people, record)
        {
            HoldMs = root.TryGetProperty("holdMs", out var hold) && hold.ValueKind == JsonValueKind.Number && hold.TryGetInt32(out var ms) ? ms : null,
            AtSeconds = still && root.TryGetProperty("atSeconds", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetDouble(out var seconds) ? seconds : null,
            Notes = Texts(root, "notes") ?? [],
        } : null;
    }

    private static string? Text(JsonElement at, string name) => at.TryGetProperty(name, out var words) && words.ValueKind == JsonValueKind.String ? words.GetString() : null;

    private static List<string>? Texts(JsonElement at, string name)
        => at.TryGetProperty(name, out var rows) && rows.ValueKind == JsonValueKind.Array && rows.EnumerateArray().All(r => r.ValueKind == JsonValueKind.String) ? rows.EnumerateArray().Select(r => r.GetString()!).ToList() : null;

    private static bool Frame(JsonElement at, string name, out int? frame)
    {
        frame = null;
        if (!at.TryGetProperty(name, out var n)) return false;
        if (n.ValueKind == JsonValueKind.Null) return true;
        if (n.ValueKind != JsonValueKind.Number || !n.TryGetInt32(out var number)) return false;
        frame = number;
        return true;
    }
}
