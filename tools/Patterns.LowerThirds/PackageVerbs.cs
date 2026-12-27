using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Rendering.LowerThirds.Package;

namespace Patterns.LowerThirds;

/// <summary>A set of the show's as a delivery package, and any package held to its own list. An approval is given on the desk, by somebody who looked, and by no command.</summary>
internal static class PackageVerbs
{
    public const string Usage =
        "Patterns.LowerThirds package --set <folder> --show <file> --design <name, id or number> --out <folder> " +
        "[--people <csv or xlsx>] [--media <folder>] [--release <number>] [--dry-run] | " +
        "Patterns.LowerThirds verify <folder> [--quick]";

    public static int Make(ToolOut output, ToolOptions options, ShowState show, int place, IReadOnlyList<LowerThirdEntry> people, CancellationToken stop)
    {
        var plan = TitlePackage.Plan(new PackageRequest
        {
            Set = options.Set,
            Design = show.LowerThirds.Designs[place - 1],
            DesignPlace = place,
            Brand = show.Brand,
            People = people,
            Library = options.People is null ? Array.Empty<LowerThirdEntry>() : show.LowerThirds.Entries,
            Folder = options.Out,
            Release = options.Release,
        });
        foreach (var note in plan.Notes) output.Line("note: " + note.Words);
        foreach (var refusal in plan.Refusals) output.Line("refused: " + refusal.Words);
        if (!plan.Ready) return Program.Ended(output, Program.Refused, $"no package is made: {ExportWords.Of(plan.Refusals.Count, "thing", "things")} to mend");
        output.Line($"{ExportWords.Of(plan.Media!.Outputs.Count, "output", "outputs")}, {ExportWords.Of(plan.Files.Count, "file", "files")}, about {ExportPlan.Megabytes(plan.Bytes)} MB; {ExportWords.Of(plan.HeldBack.Count, "person", "people")} held back from the contact sheet");
        if (options.DryRun) return Program.Ended(output, Program.Made, $"nothing is written: this was a dry run of {plan.Place}");

        var tenths = new Tenths(output);
        var result = TitlePackage.Run(plan, at => tenths.At(at.Stage switch { PackageStage.Copying => "copied", PackageStage.Drawing => "drawn", _ => "read back" }, at.Done, at.Of), null, stop);
        return result.Outcome switch
        {
            ExportOutcome.Done => Program.Ended(output, Program.Made, $"{result.Words}, {result.Hash}: {result.Folder}"),
            ExportOutcome.Refused => Program.Ended(output, Program.Refused, result.Words),
            ExportOutcome.Cancelled => Program.Ended(output, Program.Cancelled, result.Words),
            _ => Program.Ended(output, Program.Failed, result.Words),
        };
    }

    /// <summary>"verify &lt;folder&gt; [--quick]"; a refusal names an argument by its position, never by what it says.</summary>
    public static int Verify(ToolOut output, string[] args, CancellationToken stop)
    {
        if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal) || args[1].Trim().Length == 0) return Program.Ended(output, Program.BadCommand, $"verify takes a folder — {Usage}");
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i] != "--quick" || i > 2) return Program.Ended(output, Program.BadCommand, string.Create(CultureInfo.InvariantCulture, $"argument {i + 1} is not an option of verify — {Usage}"));
        }
        var quick = args.Length > 2;
        var tenths = new Tenths(output);
        var check = quick ? PackageCheck.Quick(Path.GetFullPath(args[1])) : PackageCheck.Whole(Path.GetFullPath(args[1]), at => tenths.At("read", at.Files, at.OfFiles), stop: stop);
        foreach (var line in PackageWords.Findings(check)) output.Line(line);
        if (check.Manifest is { } m) output.Line($"{m.Called}, release {m.Release.ToString(CultureInfo.InvariantCulture)}, {ExportWords.Of(m.Media.Outputs.Count, "output", "outputs")}, {ExportWords.Of(m.Sheet.HeldBack, "person", "people")} held back from the contact sheet");
        if (PackageWords.OfApproval(check) is { Length: > 0 } approval) output.Line(approval);
        var words = PackageWords.Of(check) + (check.Hash.Length > 0 ? $": {check.Hash}" : "");
        return Program.Ended(output, check.State switch
        {
            PackageState.Valid => Program.Made,
            PackageState.Complete when quick => Program.Made,
            PackageState.Unread => Program.Failed,
            PackageState.Stopped => Program.Cancelled,
            _ => Program.Refused,
        }, words);
    }

    /// <summary>How far it is, a line for each tenth and none twice.</summary>
    private sealed class Tenths(ToolOut output)
    {
        private string _said = "";

        public void At(string what, long done, long of)
        {
            if (of == 0) return;
            var words = $"{what} {(done * 10 / of * 10).ToString(CultureInfo.InvariantCulture)} %";
            if (words == _said) return;
            _said = words;
            output.Line(words);
        }
    }
}
