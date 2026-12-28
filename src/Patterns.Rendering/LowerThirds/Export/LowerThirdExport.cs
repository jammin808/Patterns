using System.Diagnostics;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// Lower thirds as picture files: what the desk and the tool both call. <see cref="Plan"/> decides everything that can be
/// known before a frame is drawn, and <see cref="Run"/> does what the plan says and has no rule of its own.
/// </summary>
public static class LowerThirdExport
{
    /// <summary>How often progress is said at most.</summary>
    public static readonly TimeSpan ProgressEvery = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The plan of a request, with what stands in its place and what it is thought to need: two frames are drawn at each size of
    /// the first person who is not kept.
    /// <paramref name="sizes"/> remembers the pictures a plan before this one opened. <paramref name="step"/> is called before
    /// each text, picture, edge and frame, and gives the plan up by throwing from then on: the check of a text reads one that
    /// throws as a line that cannot be laid out, and the next step ends the plan. A <paramref name="look"/> takes a picture it has
    /// read before for the same by its length and its time; the plan of a run reads every one.
    /// </summary>
    public static ExportPlan Plan(ExportRequest request, ExportPictureSizes? sizes = null, Action? step = null, bool look = false)
    {
        using var paints = new PaintCache();
        var plan = Decided(request, paints, new ExportFaces(paints), sizes ?? new ExportPictureSizes(), step, look);
        plan = plan with { There = ExportFolder.Looked(plan) };
        if (!plan.Ready) return plan;
        try
        {
            return plan.With(Estimated(plan, step), ExportDisk.Real.FreeBytes(plan.Folder));
        }
        catch (ExportDrawException ex)
        {
            return plan.Refused(ExportMatter.Draw, ex.Message);
        }
    }

    /// <summary>The plan of a request with nothing drawn and no place looked at. <paramref name="faces"/> has the faces its words are set in afterwards, for as long as <paramref name="paints"/> is held.</summary>
    internal static ExportPlan Decided(ExportRequest request, PaintCache paints, ExportFaces faces, ExportPictureSizes sizes, Action? step, bool look)
        => ExportPlan.Of(request, new ExportProbes(
            TextProbe.Ask is { } ask ? Stepped(ask, step) : null,
            Stepped<string, ExportSize?>(sizes.Of, step),
            (d, e, brand, size) =>
            {
                step?.Invoke();
                return ExportEdges.Of(paints, d, e, brand, size);
            })
        {
            Faces = Stepped<TextAsk, IReadOnlyCollection<string>?>(faces.Of, step),
            Maker = ExportMaker.Here,
            Content = Stepped<string, string>(look ? sizes.ContentOf : ExportHash.OfFile, step),
        });

    /// <summary>
    /// The plan's set, drawn and in its folder whole, or not there at all. It never throws for what a disk, a picture or a
    /// stop can do. <paramref name="beforeFrame"/> is as <see cref="Draw"/> has it, and <paramref name="beforeFile"/> the same for
    /// each file of the set that is there, which is read and may be copied before the first frame: that is how an export waits for
    /// the show. <paramref name="found"/> hears what changes before the first of them.
    /// </summary>
    public static ExportResult Run(ExportPlan plan, IProgress<ExportProgress>? progress, Action<CancellationToken>? beforeFrame, CancellationToken stop,
        Action<CancellationToken>? beforeFile = null, Action<ExportChanges>? found = null)
        => ExportFolder.Make(plan, (files, outputs) => Draw(plan, files, progress, beforeFrame, stop, outputs), beforeFile: () =>
        {
            beforeFile?.Invoke(stop);
            stop.ThrowIfCancellationRequested();
        }, found: found);

    /// <summary>
    /// Every picture of the plan, or of <paramref name="only"/> these outputs of it, in the order they are given.
    /// <paramref name="beforeFrame"/> is called before each and may hold it there. A title that does not draw whole throws
    /// <see cref="ExportDrawException"/>; a stop is taken between two frames.
    /// </summary>
    public static void Draw(ExportPlan plan, IExportFiles into, IProgress<ExportProgress>? progress, Action<CancellationToken>? beforeFrame, CancellationToken stop, IReadOnlyList<ExportOutput>? only = null)
    {
        var outputs = only ?? plan.Outputs;
        var files = plan.Frames * outputs.Count;
        using var canvas = new ExportCanvas();
        var said = Stopwatch.StartNew();
        long done = 0, bytes = 0;
        foreach (var of in outputs.GroupBy(o => o.Person.Folder))
        {
            using var pictures = new ExportPictures(plan.Pictures);
            foreach (var output in of)
            {
                using var title = new ExportCanvas.Title(plan, output.Person, output.Size, pictures);
                for (var n = 0L; n < plan.Frames; n++)
                {
                    beforeFrame?.Invoke(stop);
                    stop.ThrowIfCancellationRequested();
                    canvas.Draw(title, plan.SecondsOf(n), n);
                    var file = canvas.Encode();
                    into.Write(plan.PictureOf(output.Person, output.Size, n), file);
                    done++;
                    bytes += file.Length;
                    if (progress is null || (said.Elapsed < ProgressEvery && done < files)) continue;
                    said.Restart();
                    progress.Report(new ExportProgress(done, files, bytes));
                }
            }
        }
    }

    /// <summary>
    /// Mid way in and the first of the hold, of the first person at each size whose pictures are made, drawn and packed. No late
    /// frame is asked for: a field of particles is walked to a late instant from its start, which a run does once and this would do
    /// for each size. What is kept takes the room it takes now, and no time.
    /// </summary>
    private static ExportEstimate Estimated(ExportPlan plan, Action? step)
    {
        using var canvas = new ExportCanvas();
        var changes = plan.There?.Changes;
        double bytes = changes?.KeptBytes ?? 0, seconds = 0;
        foreach (var of in (changes is null ? plan.Outputs : changes.Make.Select(c => c.Output)).GroupBy(o => o.Size))
        {
            var person = of.First().Person;
            using var pictures = new ExportPictures(plan.Pictures);
            using var title = new ExportCanvas.Title(plan, person, of.Key, pictures);
            var files = (double)plan.Frames * of.Count();
            var instants = new[] { person.Design.InMs / 2000.0, person.Design.InMs / 1000.0 };
            foreach (var at in instants)
            {
                step?.Invoke();
                var clock = Stopwatch.StartNew();
                canvas.Draw(title, at, 0);
                bytes += canvas.Encode().Length * files / instants.Length;
                seconds += clock.Elapsed.TotalSeconds * files / instants.Length;
            }
        }
        return new ExportEstimate((long)bytes, seconds, ExportList.ToMake(plan, changes));
    }

    private static Func<TIn, TOut> Stepped<TIn, TOut>(Func<TIn, TOut> ask, Action? step) => asked =>
    {
        step?.Invoke();
        return ask(asked);
    };
}
