using System.Globalization;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.LowerThirds;

/// <summary>
/// What the tool was started with. Every option is named and has its value, and all but --person and --size are given once.
/// Anything else is refused with words, and a refusal never repeats an argument it did not recognise: it is named by its
/// position, for it may be something typed in the wrong place.
/// </summary>
internal sealed record ToolOptions
{
    public const string Usage =
        "Patterns.LowerThirds list --show <file> | " +
        "Patterns.LowerThirds export --show <file> --design <name, id or number> --out <folder> " +
        "[--people <csv or xlsx>] [--person <name, number or id>]... [--size <W>x<H>]... " +
        "[--rate 24|25|30|50|60|24000/1001|30000/1001|60000/1001] [--as sequence|still] [--at <frame>|hold] " +
        "[--hold <seconds>] [--media <folder>] [--name <set name>] [--dry-run] | " + Compare.Usage + " | " + PackageVerbs.Usage;

    private static readonly string[] OfList = { "--show" };

    private static readonly string[] OfExport =
    {
        "--show", "--design", "--out", "--people", "--person", "--size", "--rate", "--as", "--at", "--hold", "--media", "--name", "--dry-run",
    };

    private static readonly string[] OfPackage = { "--set", "--show", "--design", "--out", "--people", "--media", "--release", "--dry-run" };

    private static readonly string[] Many = { "--person", "--size" };

    /// <summary>Only what the show holds is asked for; nothing is drawn.</summary>
    public bool List { get; init; }

    /// <summary>A set that is made goes into a delivery package.</summary>
    public bool Package { get; init; }

    /// <summary>That set's folder.</summary>
    public string Set { get; init; } = "";

    /// <summary>The package's release; null is the next.</summary>
    public int? Release { get; init; }

    public string Show { get; init; } = "";
    public string Design { get; init; } = "";
    public string Out { get; init; } = "";

    /// <summary>The sheet that stands for the show's own library in this run; null is the library.</summary>
    public string? People { get; init; }

    public IReadOnlyList<string> Persons { get; init; } = Array.Empty<string>();
    public IReadOnlyList<ExportSize> Sizes { get; init; } = Array.Empty<ExportSize>();
    public ExportRate Rate { get; init; } = ExportRate.Default;
    public bool Still { get; init; }

    /// <summary>The still's frame; null is the hold.</summary>
    public int? At { get; init; }

    public int? HoldMs { get; init; }

    /// <summary>Where the show's own files are; null is the media folder beside the show.</summary>
    public string? Media { get; init; }

    public string? Name { get; init; }

    /// <summary>Everything is said and nothing is written.</summary>
    public bool DryRun { get; init; }

    /// <summary>The options read, or null and the refusal's words.</summary>
    public static ToolOptions? Parse(IReadOnlyList<string> args, out string refusal)
    {
        refusal = "";
        if (args.Count == 0 || args[0] is not ("list" or "export" or "package"))
        {
            refusal = $"the first word is list, export, compare, package or verify — {Usage}";
            return null;
        }
        var o = new ToolOptions { List = args[0] == "list", Package = args[0] == "package" };
        var known = o.List ? OfList : o.Package ? OfPackage : OfExport;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Count; i++)
        {
            var name = args[i];
            if (!known.Contains(name, StringComparer.Ordinal))
            {
                refusal = $"argument {(i + 1).ToString(CultureInfo.InvariantCulture)} is not an option of {args[0]} — {Usage}";
                return null;
            }
            if (!seen.Add(name) && !Many.Contains(name, StringComparer.Ordinal))
            {
                refusal = $"{name} is given twice";
                return null;
            }
            if (name == "--dry-run")
            {
                o = o with { DryRun = true };
                continue;
            }
            if (i + 1 >= args.Count)
            {
                refusal = $"{name} needs a value";
                return null;
            }
            var next = Apply(o, name, args[++i], out refusal);
            if (next is null) return null;
            o = next;
        }
        refusal = Missing(o, seen);
        return refusal.Length == 0 ? o : null;
    }

    private static string Missing(ToolOptions o, HashSet<string> seen)
    {
        var needed = o.List ? new[] { "--show" } : o.Package ? new[] { "--set", "--show", "--design", "--out" } : new[] { "--show", "--design", "--out" };
        if (needed.FirstOrDefault(n => !seen.Contains(n)) is { } gone) return $"{gone} is needed — {Usage}";
        return seen.Contains("--at") && !o.Still ? "--at goes with --as still: a sequence is every frame" : "";
    }

    private static ToolOptions? Apply(ToolOptions o, string name, string value, out string refusal)
    {
        refusal = "";
        if (value.Trim().Length == 0) return Refuse(name, "a value that is not empty", out refusal);
        switch (name)
        {
            case "--show":
                return o with { Show = Path.GetFullPath(value) };
            case "--set":
                return o with { Set = Path.GetFullPath(value) };
            case "--release":
                return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var release) ? o with { Release = release } : Refuse(name, "a whole number", out refusal);
            case "--design":
                return o with { Design = value };
            case "--out":
                return o with { Out = Path.GetFullPath(value) };
            case "--people":
                return o with { People = Path.GetFullPath(value) };
            case "--person":
                return o with { Persons = o.Persons.Append(value).ToList() };
            case "--size":
                return ExportSize.TryParse(value, out var size) ? o with { Sizes = o.Sizes.Append(size).ToList() } : Refuse(name, "a width and a height in pixels, as in 1920x1080", out refusal);
            case "--rate":
                if (ExportRate.TryParse(value, out var rate, out var problem)) return o with { Rate = rate };
                refusal = $"--rate: {problem}";
                return null;
            case "--as":
                return value switch
                {
                    "sequence" => o with { Still = false },
                    "still" => o with { Still = true },
                    _ => Refuse(name, "sequence or still", out refusal),
                };
            case "--at":
                if (value == "hold") return o with { At = null };
                return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var at) ? o with { At = at } : Refuse(name, "a frame's number, or hold", out refusal);
            case "--hold":
                if (ExportRequest.TryHold(value, out var ms, out problem)) return o with { HoldMs = ms };
                refusal = $"--hold: {problem}";
                return null;
            case "--media":
                return o with { Media = Path.GetFullPath(value) };
            case "--name":
                return o with { Name = value };
            default:
                return Refuse(name, "nothing the tool knows", out refusal);
        }
    }

    private static ToolOptions? Refuse(string name, string wanted, out string refusal)
    {
        refusal = $"{name} takes {wanted}";
        return null;
    }
}
