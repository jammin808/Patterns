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
    /// The plan of a request, with what it is thought to need: two frames of the first person are drawn at each size.
    /// <paramref name="sizes"/> remembers the pictures a plan before this one opened. <paramref name="step"/> is called before
    /// each text, picture, edge and frame, and gives the plan up by throwing from then on: the check of a text reads one that
    /// throws as a line that cannot be laid out, and the next step ends the plan. A <paramref name="look"/> takes a picture it has
    /// read before for the same by its length and its time; the plan of a run reads every one.
    /// </summary>
    public static ExportPlan Plan(ExportRequest request, ExportPictureSizes? sizes = null, Action? step = null, bool look = false)
    {
        using var paints = new PaintCache();
        var faces = new ExportFaces(paints);
        sizes ??= new ExportPictureSizes();
        var plan = ExportPlan.Of(request, new ExportProbes(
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

    /// <summary>
    /// The plan's set, drawn and in its folder whole, or not there at all. It never throws for what a disk, a picture or a
    /// stop can do. <paramref name="beforeFrame"/> is as <see cref="Draw"/> has it.
    /// </summary>
    public static ExportResult Run(ExportPlan plan, IProgress<ExportProgress>? progress, Action<CancellationToken>? beforeFrame, CancellationToken stop)
        => ExportFolder.Make(plan, files => Draw(plan, files, progress, beforeFrame, stop));

    /// <summary>
    /// Every picture of the plan, in its order. <paramref name="beforeFrame"/> is called before each and may hold it there for
    /// as long as it likes: that is how an export waits for the show. A title that does not draw whole throws
    /// <see cref="ExportDrawException"/>; a stop is taken between two frames.
    /// </summary>
    public static void Draw(ExportPlan plan, IExportFiles into, IProgress<ExportProgress>? progress, Action<CancellationToken>? beforeFrame, CancellationToken stop)
    {
        using var canvas = new ExportCanvas();
        var said = Stopwatch.StartNew();
        long done = 0, bytes = 0;
        foreach (var person in plan.People)
        {
            using var pictures = new ExportPictures(plan.Pictures);
            foreach (var size in plan.Sizes)
            {
                using var title = new ExportCanvas.Title(plan, person, size, pictures);
                for (var n = 0L; n < plan.Frames; n++)
                {
                    beforeFrame?.Invoke(stop);
                    stop.ThrowIfCancellationRequested();
                    canvas.Draw(title, plan.SecondsOf(n), n);
                    var file = canvas.Encode();
                    into.Write(plan.PictureOf(person, size, n), file);
                    done++;
                    bytes += file.Length;
                    if (progress is null || (said.Elapsed < ProgressEvery && done < plan.Files)) continue;
                    said.Restart();
                    progress.Report(new ExportProgress(done, plan.Files, bytes));
                }
            }
        }
    }

    /// <summary>
    /// Mid way in and the first of the hold, of the first person at each size, drawn and packed. No late frame is asked for: a
    /// field of particles is walked to a late instant from its start, which a run does once and this would do for each size.
    /// </summary>
    private static ExportEstimate Estimated(ExportPlan plan, Action? step)
    {
        using var canvas = new ExportCanvas();
        using var pictures = new ExportPictures(plan.Pictures);
        var person = plan.People[0];
        double bytes = 0, seconds = 0;
        foreach (var size in plan.Sizes)
        {
            using var title = new ExportCanvas.Title(plan, person, size, pictures);
            var files = (double)plan.Frames * plan.People.Count;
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
        return new ExportEstimate((long)bytes, seconds);
    }

    private static Func<TIn, TOut> Stepped<TIn, TOut>(Func<TIn, TOut> ask, Action? step) => asked =>
    {
        step?.Invoke();
        return ask(asked);
    };
}
