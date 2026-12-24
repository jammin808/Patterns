using System.Globalization;
using System.Runtime.InteropServices;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;
using Patterns.Rendering.LowerThirds.Export;

namespace Patterns.LowerThirds;

/// <summary>
/// Lower thirds of a show as picture files, with no desk and no display. The plan and the run are the ones the desk calls;
/// here are only the words of the command line. The show is read and never written.
/// </summary>
internal static class Program
{
    private const int Made = 0;
    private const int Failed = 1;
    private const int BadCommand = 2;
    private const int Refused = 3;
    private const int Cancelled = 4;

    public static int Main(string[] args)
    {
        CultureGuard.Apply();                                    // the same numbers and words on every machine, before anything formats or parses
        using var output = new ToolOut(Console.OpenStandardOutput());
        using var stop = new CancellationTokenSource();
        void Signalled(PosixSignalContext context)
        {
            context.Cancel = true;                               // the export ends between two frames and takes its unfinished files with it
            stop.Cancel();
        }
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Signalled);
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Signalled);

        try
        {
            return Run(output, args, stop.Token);
        }
        catch (Exception ex)
        {
            Log.Error("An export ended where nothing was known to end it.", ex);
            return Ended(output, Failed, $"it ended on something it does not know: {ex.GetType().Name}");
        }
    }

    private static int Run(ToolOut output, string[] args, CancellationToken stop)
    {
        var options = ToolOptions.Parse(args, out var refusal);
        if (options is null) return Ended(output, BadCommand, refusal);
        var show = ShowReader.Read(options.Show, out var problem);
        if (show is null) return Ended(output, BadCommand, $"--show: {problem}");
        return options.List ? List(output, show) : Export(output, options, show, stop);
    }

    private static int Ended(ToolOut output, int code, string words)
    {
        output.Line((code == Made ? "OK " : "ERR ") + words);
        return code;
    }

    private static int List(ToolOut output, ShowState show)
    {
        var designs = show.LowerThirds.Designs;
        var people = show.LowerThirds.Entries;
        for (var i = 0; i < designs.Count; i++)
        {
            var d = designs[i];
            var length = d.EffectiveHoldMs > 0 ? Seconds(d.InMs + d.EffectiveHoldMs + d.OutMs) : "stays until hidden";
            output.Line(string.Create(CultureInfo.InvariantCulture, $"design {i + 1}: {d.Name} ({length}, id {d.Id})"));
        }
        for (var i = 0; i < people.Count; i++)
        {
            var p = people[i];
            output.Line($"{ExportNames.PersonFolder(i + 1)}: {string.Join(", ", new[] { p.Name, p.Role, p.Company }.Where(w => w.Length > 0))}");
        }
        return Ended(output, Made, $"{Of(designs.Count, "lower third", "lower thirds")}, {Of(people.Count, "person", "people")}");
    }

    private static int Export(ToolOut output, ToolOptions options, ShowState show, CancellationToken stop)
    {
        var designs = show.LowerThirds.Designs;
        if (ExportRequest.PlaceOf(designs, options.Design, out var problem) is not { } place) return Ended(output, BadCommand, $"--design: {problem}");

        IReadOnlyList<LowerThirdEntry> people = show.LowerThirds.Entries;
        if (options.People is { } sheet)
        {
            var read = ShowReader.People(sheet, out var notes, out problem);
            foreach (var note in notes) output.Line("note: " + note);
            if (read is null) return Ended(output, BadCommand, $"--people: {problem}");
            people = read;
        }
        var chosen = new List<int>();
        foreach (var words in options.Persons)
        {
            if (ExportRequest.NumberOf(people, words, out problem) is not { } number) return Ended(output, BadCommand, $"--person: {problem}");
            chosen.Add(number);
        }

        // the whole process looks for the show's own files here: set once, before the plan looks any of them up
        ShowFiles.MediaDirectory = options.Media ?? Path.Combine(Path.GetDirectoryName(options.Show) ?? "", "media");
        RenderingModule.Register();
        var plan = LowerThirdExport.Plan(new ExportRequest
        {
            Design = designs[place - 1],
            DesignPlace = place,
            Brand = show.Brand,
            People = people,
            Library = options.People is null ? Array.Empty<LowerThirdEntry>() : show.LowerThirds.Entries,
            Chosen = chosen.Count > 0 ? chosen : null,
            Sizes = options.Sizes.Count > 0 ? options.Sizes : new[] { new ExportSize(1920, 1080) },
            Rate = options.Rate,
            Still = options.Still,
            AtFrame = options.At,
            HoldMs = options.HoldMs,
            Folder = options.Out,
            Name = options.Name,
        });
        // a dry run looks at the set's place too, which a run does itself with the place locked
        if (options.DryRun && ExportFolder.Against(plan) is { } against) plan = plan.Refused(ExportMatter.Place, against);
        Say(output, plan);
        if (!plan.Ready) return Ended(output, Refused, $"nothing is exported: {Of(plan.Refusals.Count, "thing", "things")} to mend");
        if (options.DryRun) return Ended(output, Made, $"nothing is written: this was a dry run of {plan.SetFolder}");

        var result = LowerThirdExport.Run(plan, new Tenths(output, plan.Files), null, stop);
        return result.Outcome switch
        {
            ExportOutcome.Done => Ended(output, Made, $"{result.Words}: {result.Folder}"),
            ExportOutcome.Refused => Ended(output, Refused, result.Words),
            ExportOutcome.Cancelled => Ended(output, Cancelled, result.Words),
            _ => Ended(output, Failed, result.Words),
        };
    }

    /// <summary>The plan as the operator reads it: who, what and how much, every note and every refusal.</summary>
    private static void Say(ToolOut output, ExportPlan plan)
    {
        foreach (var person in plan.People) output.Line($"{person.Folder}: {person.Name}");
        var frames = plan.Still ? $"a still at {Seconds(plan.StillAt * 1000)}" : $"{Of(plan.Frames, "frame", "frames")} at {plan.Rate} a second";
        output.Line($"{Of(plan.People.Count, "person", "people")}, {string.Join(" and ", plan.Sizes)}, {frames}: {Of(plan.Files, "file", "files")}");
        if (plan.Estimate is { } estimate) output.Line($"about {ExportPlan.Megabytes(estimate.Bytes)} MB, about {Seconds(Math.Max(1000, estimate.Seconds * 1000), "0")}");
        foreach (var note in plan.Notes) output.Line("note: " + note.Words);
        foreach (var refusal in plan.Refusals) output.Line("refused: " + refusal.Words);
    }

    private static string Of(long n, string one, string many) => $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? one : many)}";

    private static string Seconds(double ms, string format = "0.###") => (ms / 1000).ToString(format, CultureInfo.InvariantCulture) + " s";

    /// <summary>Says each tenth of the way, on the thread that draws.</summary>
    private sealed class Tenths(ToolOut output, long files) : IProgress<ExportProgress>
    {
        private long _said;

        public void Report(ExportProgress value)
        {
            var tenth = value.Done * 10 / files;
            if (tenth == _said) return;
            _said = tenth;
            output.Line($"{value.Done.ToString(CultureInfo.InvariantCulture)} of {Of(files, "file", "files")}");
        }
    }
}
