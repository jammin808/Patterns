using System.Globalization;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>A picture's size in pixels.</summary>
public readonly record struct ExportSize(int Width, int Height)
{
    public long Pixels => (long)Width * Height;

    /// <summary>"1920x1080": the folder's name and the words.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");

    /// <summary>"1920x1080", two whole numbers and nothing else; false for any other words.</summary>
    public static bool TryParse(string? words, out ExportSize size)
    {
        size = default;
        var parts = (words ?? "").Trim().Split('x', 'X');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var w)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var h)) return false;
        size = new ExportSize(w, h);
        return true;
    }
}

/// <summary>Pictures a second as a fraction of whole numbers: 50 is 50/1, and 30000/1001 is not 29.97.</summary>
public readonly record struct ExportRate(int Num, int Den)
{
    /// <summary>The rates an export is made at.</summary>
    public static readonly IReadOnlyList<ExportRate> All = new ExportRate[]
    {
        new(24, 1), new(25, 1), new(30, 1), new(50, 1), new(60, 1), new(24000, 1001), new(30000, 1001), new(60000, 1001),
    };

    public static readonly ExportRate Default = new(50, 1);

    public override string ToString()
        => Den == 1 ? Num.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{Num}/{Den}");

    /// <summary>One of <see cref="All"/> as it is written; false with what to write instead.</summary>
    public static bool TryParse(string? words, out ExportRate rate, out string problem)
    {
        var w = (words ?? "").Trim();
        problem = "";
        foreach (var known in All)
        {
            if (known.ToString() != w) continue;
            rate = known;
            return true;
        }
        rate = default;
        problem = w switch
        {
            "23.976" or "23.98" => "that rate is 24000/1001: write the fraction",
            "29.97" => "that rate is 30000/1001: write the fraction",
            "59.94" => "that rate is 60000/1001: write the fraction",
            _ => "a rate is " + string.Join(", ", All.Take(All.Count - 1)) + " or " + All[^1],
        };
        return false;
    }
}

/// <summary>
/// What an export is asked for. The plan clones the design, the brand kit and the people as it is made: nothing edited
/// after that reaches a file.
/// </summary>
public sealed record ExportRequest
{
    public required LowerThirdDesign Design { get; init; }

    /// <summary>The design's place in the show, from 1: what a set is named by when the design's own name is a person's.</summary>
    public int DesignPlace { get; init; } = 1;

    public required BrandKit Brand { get; init; }

    /// <summary>The sheet or library this export reads, whole and in its own order: a person's number is their place in it.</summary>
    public required IReadOnlyList<LowerThirdEntry> People { get; init; }

    /// <summary>The show's own library when <see cref="People"/> is another sheet: whose photograph a design holds, and whose name, is asked of both.</summary>
    public IReadOnlyList<LowerThirdEntry> Library { get; init; } = Array.Empty<LowerThirdEntry>();

    /// <summary>The numbers of those to export; null is everybody.</summary>
    public IReadOnlyList<int>? Chosen { get; init; }

    public IReadOnlyList<ExportSize> Sizes { get; init; } = new[] { new ExportSize(1920, 1080) };

    public ExportRate Rate { get; init; } = ExportRate.Default;

    /// <summary>One picture a person and size, not a run of them.</summary>
    public bool Still { get; init; }

    /// <summary>The frame a still is of; null is the hold.</summary>
    public int? AtFrame { get; init; }

    /// <summary>This export's hold over the design's own, in milliseconds; null is the design's.</summary>
    public int? HoldMs { get; init; }

    /// <summary>The folder the set's own folder is made in.</summary>
    public required string Folder { get; init; }

    /// <summary>The set's name as the operator typed it; null is the design's.</summary>
    public string? Name { get; init; }

    /// <summary>The same request with copies of its own of everything somebody can edit: what is made of it later is of the show as it was here.</summary>
    public ExportRequest Copy() => this with
    {
        Design = Design.Clone(newId: false),
        Brand = JsonUtil.Clone(Brand),
        People = People.Select(p => p.Clone()).ToList(),
        Library = Library.Select(p => p.Clone()).ToList(),
        Chosen = Chosen?.ToList(),
        Sizes = Sizes.ToList(),
    };

    /// <summary>The longest hold, as a run's (<see cref="LowerThirdHolds"/>).</summary>
    public const int LongestHoldMs = 600_000;

    /// <summary>A hold in seconds ("8", "7.5", "8 s"). A file has an end: the words for "until hidden", and 0, are refused here.</summary>
    public static bool TryHold(string? words, out int holdMs, out string problem)
    {
        problem = "";
        if (LowerThirdHolds.TryParse(words, out holdMs) && holdMs > 0) return true;
        problem = holdMs == LowerThirdHolds.StayMs
            ? "a file has an end: give the hold in seconds, up to 600"
            : "a hold is a number of seconds, up to 600";
        holdMs = 0;
        return false;
    }

    /// <summary>
    /// One person of a list by name, by number (their place in it, from 1) or by the sheet's id: "1042", or "id-1042", which is
    /// always the id. A name two people share is nobody until a number says which, and words that are one person's one way
    /// and another's another way are nobody's.
    /// </summary>
    public static int? NumberOf(IReadOnlyList<LowerThirdEntry> people, string words, out string problem)
    {
        problem = "";
        var key = words.Trim();
        var ids = Enumerable.Range(1, people.Count).Where(n => people[n - 1].SheetId is not null).ToList();
        int? WithId(string id) => ids.Find(n => PersonIds.Same(people[n - 1].SheetId, id)) is > 0 and var n ? n : null;
        if (key.StartsWith(ExportNames.IdPrefix, StringComparison.OrdinalIgnoreCase) && WithId(key[ExportNames.IdPrefix.Length..]) is { } theirs) return theirs;

        var same = new List<int>();
        for (var i = 0; i < people.Count; i++)
        {
            if (key.Length > 0 && string.Equals(people[i].Name.Trim(), key, StringComparison.OrdinalIgnoreCase)) same.Add(i + 1);
        }
        if (same.Count > 1)
        {
            problem = $"{same.Count} people have that name: give the number of one of them, {Numbers(same)}";
            return null;
        }
        var readings = new List<(int Number, string As)>();
        if (same.Count == 1) readings.Add((same[0], "name"));
        if (WithId(key) is { } id) readings.Add((id, "id"));
        if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var place) && place >= 1 && place <= people.Count) readings.Add((place, "number"));
        if (readings.Select(r => r.Number).Distinct().Count() == 1) return readings[0].Number;
        if (readings.Count > 1)
        {
            string Whose(int n, string what) => $"the {what} of {NameChecks.Quoted(people[n - 1].Name)} ({ExportNames.PersonFolder(n, people[n - 1].SheetId)})";
            problem = $"that is {string.Join(" and ", readings.Select(r => Whose(r.Number, r.As)))}: give another of the name, the number and the id, or the id as '{ExportNames.IdPrefix}…'";
            return null;
        }
        problem = $"nobody has that name{(ids.Count > 0 ? ", number or id" : " or number")}: there {(people.Count == 1 ? "is 1 person" : $"are {people.Count.ToString(CultureInfo.InvariantCulture)} people")}";
        return null;
    }

    /// <summary>One design by id, name or number (its place in the show, from 1). A name two designs share is none of them until a number says which.</summary>
    public static int? PlaceOf(IReadOnlyList<LowerThirdDesign> designs, string words, out string problem)
    {
        problem = "";
        var key = words.Trim();
        var same = new List<int>();
        for (var i = 0; i < designs.Count; i++)
        {
            if (designs[i].Id == key) return i + 1;
            if (key.Length > 0 && string.Equals(designs[i].Name.Trim(), key, StringComparison.OrdinalIgnoreCase)) same.Add(i + 1);
        }
        if (same.Count == 1) return same[0];
        if (same.Count > 1)
        {
            problem = $"{same.Count} lower thirds have that name: give the number of one of them, {Numbers(same)}";
            return null;
        }
        if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= designs.Count) return n;
        problem = $"the show has no lower third of that name, id or number: it has {designs.Count.ToString(CultureInfo.InvariantCulture)}";
        return null;
    }

    private static string Numbers(IEnumerable<int> numbers) => string.Join(", ", numbers.Select(n => n.ToString(CultureInfo.InvariantCulture)));
}
