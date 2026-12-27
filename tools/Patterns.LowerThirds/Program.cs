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
/// Lower thirds of a show as picture files and as delivery packages, with no desk and no display, and two folders of pictures against each other. The plan and the run are the ones the desk calls;
/// here are only the words of the command line. The show is read and never written.
/// </summary>
internal static class Program
{
    internal const int Made = 0;
    internal const int Failed = 1;
    internal const int BadCommand = 2;
    internal const int Refused = 3;
    internal const int Cancelled = 4;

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
        if (args is ["compare", ..]) return Compare.Run(output, args, stop);
        if (args is ["verify", ..]) return PackageVerbs.Verify(output, args, stop);
        var options = ToolOptions.Parse(args, out var refusal);
        if (options is null) return Ended(output, BadCommand, refusal);
        var show = ShowReader.Read(options.Show, out var problem);
        if (show is null) return Ended(output, BadCommand, $"--show: {problem}");
        return options.List ? List(output, show) : Export(output, options, show, stop);
    }

    internal static int Ended(ToolOut output, int code, string words)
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
            var length = d.EffectiveHoldMs > 0 ? ExportWords.Seconds(d.InMs + d.EffectiveHoldMs + d.OutMs) : "stays until hidden";
            output.Line(string.Create(CultureInfo.InvariantCulture, $"design {i + 1}: {d.Name} ({length}, id {d.Id})"));
        }
        for (var i = 0; i < people.Count; i++)
        {
            var p = people[i];
            output.Line($"{ExportNames.PersonFolder(i + 1, p.SheetId)}: {string.Join(", ", new[] { p.Name, p.Role, p.Company }.Where(w => w.Length > 0))}");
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
            var read = ShowReader.People(sheet, out var notes, out problem, options.Package ? show.LowerThirds.Entries : null);
            foreach (var note in notes) output.Line("note: " + note);
            if (read is null) return Ended(output, BadCommand, $"--people: {problem}");
            people = read;
        }
        // the whole process looks for the show's own files here: set once, before a plan looks any of them up
        ShowFiles.MediaDirectory = options.Media ?? Path.Combine(Path.GetDirectoryName(options.Show) ?? "", "media");
        RenderingModule.Register();
        if (options.Package) return PackageVerbs.Make(output, options, show, place, people, stop);
        var chosen = new List<int>();
        foreach (var words in options.Persons)
        {
            if (ExportRequest.NumberOf(people, words, out problem) is not { } number) return Ended(output, BadCommand, $"--person: {problem}");
            chosen.Add(number);
        }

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
        var look = options.DryRun ? ExportFolder.Looked(plan, read: true, stop.ThrowIfCancellationRequested) : null;
        if (look?.Against is { } against) plan = plan.Refused(ExportMatter.Place, against);
        Say(output, plan);
        if (!plan.Ready) return Ended(output, Refused, ExportWords.ToMend(plan));
        if (look is { Changes: { } would }) Changes(output, plan, would);
        if (options.DryRun) return Ended(output, Made, $"nothing is written: this was a dry run of {plan.SetFolder}");

        var result = LowerThirdExport.Run(plan, new Tenths(output), null, stop, found: changes => Changes(output, plan, changes));
        return result.Outcome switch
        {
            ExportOutcome.Done or ExportOutcome.Unchanged => Ended(output, Made, $"{result.Words}: {result.Folder}"),
            ExportOutcome.Refused => Ended(output, Refused, result.Words),
            ExportOutcome.Cancelled => Ended(output, Cancelled, result.Words),
            _ => Ended(output, Failed, result.Words),
        };
    }

    /// <summary>The plan as the operator reads it: who, what and how much, every note and every refusal.</summary>
    private static void Say(ToolOut output, ExportPlan plan)
    {
        foreach (var person in plan.People) output.Line($"{person.Folder}: {person.Name}");
        output.Line(ExportWords.Counts(plan));
        if (ExportWords.Needs(plan) is { Length: > 0 } needs) output.Line(needs);
        foreach (var note in plan.Notes) output.Line("note: " + note.Words);
        foreach (var refusal in plan.Refusals) output.Line("refused: " + refusal.Words);
    }

    /// <summary>What it changes in the set that is there, the same words before a run and in a dry one.</summary>
    private static void Changes(ToolOut output, ExportPlan plan, ExportChanges changes)
    {
        if (changes.IsNew) return;
        foreach (var line in ExportList.Why(plan, changes, names: true)) output.Line(line);
        output.Line(ExportList.Counts(plan, changes, same: false));
    }

    private static string Of(long n, string one, string many) => ExportWords.Of(n, one, many);

    /// <summary>Says each tenth of the way, on the thread that draws.</summary>
    private sealed class Tenths(ToolOut output) : IProgress<ExportProgress>
    {
        private long _said;

        public void Report(ExportProgress value)
        {
            var tenth = value.Done * 10 / value.Files;
            if (tenth == _said) return;
            _said = tenth;
            output.Line($"{ExportWords.Count(value.Done)} of {Of(value.Files, "file", "files")}");
        }
    }
}
