using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Rendering;

/// <summary>The canvases a published show draws its titles on, one for each output that is on: what its sinks give a frame as its canvas.</summary>
public static class ShapeCanvases
{
    /// <summary>
    /// Every screen that is on, joined with those that are on beside it as the output windows join them, a wall once, by the
    /// canvas its picture is laid out on (a canvas of the pattern's own size decides over the screen's). A planned screen has
    /// no window yet: what it will make with its neighbours is read beside what they make without it. And every NDI send of
    /// the program, which is drawn at its own frame size.
    /// </summary>
    public static IReadOnlyList<ShapeCanvas> Of(ShowSnapshot show)
    {
        var state = show.State;
        var canvases = new List<ShapeCanvas>();
        var open = show.Rig.Among(state, p => p.Enabled && !p.Planned);
        var coming = show.Rig.Among(state, p => p.Enabled);
        foreach (var (rig, target) in open.Targets.Select(t => (open, t)).Concat(coming.Targets.Except(open.Targets).Select(t => (coming, t))))
        {
            // the engine asks the whole rig for the gaps, whatever is on
            var canvas = CanvasResolver.Resolve(show.PatternFor(target), rig.SizeOf(target).ToSk(), show.Rig.GapsOf(target));
            canvases.Add(new ShapeCanvas(LabelOf(show, rig, target), canvas.Width, canvas.Height));
        }
        foreach (var sender in state.Ndi.Senders)
        {
            if (!sender.Enabled || sender.SourceScreenId.Length > 0) continue;
            var canvas = CanvasResolver.Resolve(state.Pattern, new SkiaSharp.SKSizeI(sender.Width, sender.Height));
            canvases.Add(new ShapeCanvas($"NDI {sender.Name}", canvas.Width, canvas.Height));
        }
        return canvases;
    }

    /// <summary>The wall's words for a target; what is left of a wall has none there, and is named by the screens that make it.</summary>
    private static string LabelOf(ShowSnapshot show, RigGeometry rig, string target)
        => !ContentTargets.IsCanvasKey(target) || show.Rig.LetterOf(target).Length > 0
            ? show.Rig.LabelFor(show.State, target)
            : string.Join(" + ", rig.MembersOf(target).Select(id => show.Rig.LabelFor(show.State, id)));
}
