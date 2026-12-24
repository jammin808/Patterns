using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering;

namespace Patterns.App.Services;

/// <summary>
/// How the lower thirds sit on the outputs that are on, for every reader of the desk: the page, the Super Check, the cues'
/// rows, STATE, the replies and the assistant. Worked out from the published pair when it is asked for and a part of the show
/// it is made from is another object than last time, or a title has arrived or left by the clock, which publishes nothing: so
/// a reader never sees an old rig or a title that is gone, and a repeated question costs nothing.
/// </summary>
public sealed class LowerThirdLayoutReader
{
    private sealed record Kept(object[] From, bool OnAir, bool InEdit, LayoutReport Report);

    private readonly SnapshotBus _bus;
    private volatile Kept? _kept;
    private volatile string _selected = "";

    public LowerThirdLayoutReader(SnapshotBus bus) => _bus = bus;

    /// <summary>The design the page has selected: it is read whether a cue names it or not.</summary>
    public string SelectedDesignId { get => _selected; set => _selected = value ?? ""; }

    public LayoutReport Report
    {
        get
        {
            var pair = _bus.Pair;
            var (air, edited) = (pair.Current, pair.Sandbox ?? pair.Current);
            var from = Parts(air).Concat(Parts(edited)).Append(edited.State.Stacks).Append(_selected).ToArray();
            var now = ShowClock.UtcNow;
            var airs = air.State.LowerThirds;
            var (onAir, inEdit) = (LowerThirdClock.IsLive(airs, now), LowerThirdClock.IsLive(edited.State.LowerThirds, now));
            if (_kept is { } last && last.OnAir == onAir && last.InEdit == inEdit && last.From.Zip(from).All(p => ReferenceEquals(p.First, p.Second))) return last.Report;
            var report = new LayoutReport(
                LowerThirdLayoutRead.Read(LowerThirdLayoutRead.InUse(edited.State, _selected, now), ShapeCanvases.Of(edited)),
                onAir && airs.Active is { } on ? LowerThirdLayoutRead.ReadAir(on, edited.State.LowerThirds.Find(on.Id), ShapeCanvases.Of(air)) : Array.Empty<LayoutFinding>());
            _kept = new Kept(from, onAir, inEdit, report);
            return report;
        }
    }

    /// <summary>How a design about to be on air sits on the outputs that are on, before it is published there.</summary>
    public IReadOnlyList<LayoutFinding> OnAir(LowerThirdDesign design) => LowerThirdLayoutRead.Read(new[] { design }, ShapeCanvases.Of(_bus.Current));

    private static object[] Parts(ShowSnapshot show) => new object[] { show.State.LowerThirds, show.State.Output, show.State.Independent, show.State.Pattern, show.State.Ndi, show.Rig };
}
