using Patterns.Core.LowerThirds;
using Patterns.Rendering.LowerThirds;
using Patterns.Core.Media;
using Patterns.Rendering.Media;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.Services;

/// <summary>
/// The lower thirds' verbs: shown, previewed, taken, updated, hidden; which design a person goes into.
/// </summary>
public sealed partial class ShowActions
{
    private ActionResult? RunLowerThirds(ShowAction a, ActionOrigin origin)
    {
        switch (a.Kind)
        {
            case ShowActionKind.LowerThirdShow:
            case ShowActionKind.LowerThirdPreview:
            {
                var toPreview = a.Kind == ShowActionKind.LowerThirdPreview;
                if (toPreview && !_s.Sandbox.Active)
                {
                    return ActionResult.Refused("Switch EDIT SAFE on to preview a lower third — without it the preview is the air (AIR puts it on straight away).");
                }
                // An empty target is the design in the preview (for a preview) or on air, else the show's default (★): a person recalled into whatever is showing.
                var design = a.Target.Length == 0
                    ? DefaultLowerThird(toPreview)
                    : State.LowerThirds.Find(a.Target) ?? _s.AirState.LowerThirds.Find(a.Target);
                if (design is null)
                {
                    return ActionResult.Refused(a.Target.Length == 0 ? "No lower third design in the show." : $"Lower third '{a.Target}' not found.");
                }
                LowerThirdEntry? who = null;
                if (a.Value.Length > 0)
                {
                    // A wrong name must never reach the screen: an entry that is not there refuses the show.
                    // The air's own copy of the library may know somebody by a name mended since: it is the same person, as the library has them now.
                    // A name that is several people's here is nobody's, though the air's copy may know it as one person's.
                    who = State.LowerThirds.FindEntry(a.Value)
                          ?? (!State.LowerThirds.IsSeverals(a.Value) && _s.AirState.LowerThirds.FindEntry(a.Value) is { } known ? State.LowerThirds.FindEntry(known.Id) ?? known : null);
                    if (who is null) return ActionResult.Refused($"{State.LowerThirds.WhyNobody(a.Value)}.");
                }
                var now = ShowClock.UtcNow;
                if (toPreview)
                {
                    // The edited design is the preview's copy: the PREVIEW pane, the multiview's Preview tile and REVIEW draw it.
                    _s.BulkEdit(() =>
                    {
                        if (who is not null) LowerThirdsConfig.Fill(design, who);
                        State.LowerThirds.Show(design, now);
                    });
                    return ActionResult.Done(who is null
                        ? $"Lower third '{design.Name}' in the preview — TAKE puts it on air."
                        : $"Lower third '{design.Name}' in the preview — {State.LowerThirds.Called(who)}. TAKE puts it on air.");
                }
                // The designer follows the person who went on air — unless this design is holding the next name in the
                // preview, which stays as the operator left it (the status line names who is on).
                var designInPreview = _s.LowerThirdInPreview() && State.LowerThirds.ActiveId == design.Id;
                if (who is not null && _s.Sandbox.Active && !designInPreview) _s.BulkEdit(() => LowerThirdsConfig.Fill(design, who));
                _s.EditAir(air =>
                {
                    // To air as the design is now: with EDIT SAFE open the program holds its own copy, refreshed on
                    // every show so an edit made since the last one goes with it (a copy left as it was is exactly
                    // "shown on the desk, not on the output"). Without the sandbox the air's design is this one.
                    var onAir = PutOnAir(air, design);
                    if (who is not null) LowerThirdsConfig.Fill(onAir, who);
                    air.LowerThirds.Show(onAir, now);
                });
                return ActionResult.Done(WithFit(who is null ? $"Lower third '{design.Name}' on." : $"Lower third '{design.Name}' on — {State.LowerThirds.Called(who)}.", design));
            }
            case ShowActionKind.LowerThirdHide:
                _s.EditAir(air => air.LowerThirds.Hide(ShowClock.UtcNow));
                return ActionResult.Done("Lower third off.");
            case ShowActionKind.LowerThirdPreviewOff:
            {
                if (!_s.Sandbox.Active) return ActionResult.Done("The preview is the air while EDIT SAFE is off — nothing to clear.");
                var preview = State.LowerThirds;
                if (!_s.LowerThirdInPreview()) return ActionResult.Done("The preview is clear.");
                var name = preview.Active?.Name ?? "";
                _s.BulkEdit(() => preview.Hide(ShowClock.UtcNow));
                return ActionResult.Done($"Lower third '{name}' leaving the preview.");
            }
            case ShowActionKind.LowerThirdTake:
            {
                if (!_s.Sandbox.Active) return ActionResult.Refused("Nothing is in the preview — EDIT SAFE is off, so AIR puts a lower third on straight away.");
                var preview = State.LowerThirds;
                var now = ShowClock.UtcNow;
                if (!_s.LowerThirdInPreview() || preview.Active is not { } next || !LowerThirdClock.IsLive(preview, now))
                {
                    return ActionResult.Refused("No lower third in the preview to take — PVW one first.");
                }
                _s.EditAir(air =>
                {
                    var onAir = PutOnAir(air, next);
                    air.LowerThirds.Show(onAir, now);   // afresh: it arrives on air the way it was designed to
                });
                _s.BulkEdit(() => preview.Hide(now));   // the preview clears, ready for the next name
                return ActionResult.Done(WithFit(next.PersonName.Length > 0
                    ? $"Lower third '{next.Name}' taken to air — {next.PersonName}."
                    : $"Lower third '{next.Name}' taken to air.", next));
            }
            case ShowActionKind.LowerThirdUpdate:
            {
                if (!_s.Sandbox.Active) return ActionResult.Done("EDIT SAFE is off — the design on air is the design you edit; it is already live.");
                var air = _s.AirState.LowerThirds;
                if (!air.IsShowing || air.Active is not { } onAir) return ActionResult.Refused("No lower third on air to update.");
                var edited = State.LowerThirds.Find(onAir.Id);
                if (edited is null) return ActionResult.Refused($"Lower third '{onAir.Name}' is no longer in the show — HIDE it, or AIR another.");
                if (LowerThirdsConfig.SameDesign(edited, onAir)) return ActionResult.Done($"Lower third '{onAir.Name}' on air is already as edited.");
                // In place: the copy changes under the same id and the instants stay, so it neither leaves nor arrives again.
                _s.EditAir(a2 => a2.LowerThirds.Put(edited.Clone(newId: false)));
                return ActionResult.Done(WithFit($"Lower third '{edited.Name}' updated on air.", edited));
            }
            case ShowActionKind.LowerThirdShowFor:
            {
                // Round 73: on air for this run's hold — the design's own hold untouched. STAY or 0 keeps this run until hidden.
                if (!LowerThirdHolds.TryParse(a.Value, out var runHold)) return ActionResult.Refused($"'{a.Value}' is not a number of seconds (or STAY).");
                var design = a.Target.Length == 0 ? DefaultLowerThird() : State.LowerThirds.Find(a.Target) ?? _s.AirState.LowerThirds.Find(a.Target);
                if (design is null) return ActionResult.Refused(a.Target.Length == 0 ? "No lower third design in the show." : $"Lower third '{a.Target}' not found.");
                var now = ShowClock.UtcNow;
                _s.EditAir(air =>
                {
                    var onAir = PutOnAir(air, design);
                    air.LowerThirds.Show(onAir, now, runHold);
                });
                return ActionResult.Done(WithFit(runHold > 0
                    ? $"Lower third '{design.Name}' on for {LowerThirdHolds.Words(runHold)} — it leaves by itself."
                    : $"Lower third '{design.Name}' on — until hidden.", design));
            }
            case ShowActionKind.LowerThirdHold:
            {
                // Round 73: the design's own hold, saved with the show; the copy on air retimes with it.
                if (!LowerThirdHolds.TryParse(a.Value, out var hold)) return ActionResult.Refused($"'{a.Value}' is not a number of seconds (or STAY).");
                var design = a.Target.Length == 0 ? DefaultLowerThird() : State.LowerThirds.Find(a.Target);
                if (design is null) return ActionResult.Refused(a.Target.Length == 0 ? "No lower third design in the show." : $"Lower third '{a.Target}' not found.");
                _s.BulkEdit(() =>
                {
                    design.Timed = hold > 0;
                    if (hold > 0) design.HoldMs = hold;
                });
                _s.EditAir(air =>
                {
                    if (ReferenceEquals(air, State)) return;
                    var copy = air.LowerThirds.Find(design.Id);
                    if (copy is null) return;
                    copy.Timed = hold > 0;
                    if (hold > 0) copy.HoldMs = hold;
                });
                return ActionResult.Done(hold > 0
                    ? $"Lower third '{design.Name}' holds {LowerThirdHolds.Words(hold)}, then leaves by itself."
                    : $"Lower third '{design.Name}' stays until hidden.");
            }
            case ShowActionKind.LowerThirdSwap:
                return SwapRelease(a.Target, a.Value);
            default:
                return null;
        }
    }

    /// <summary>
    /// Another release of a title's package in its place, for whoever pressed: the title's menu and page, the wire, a deck, a pad, the assistant.
    /// What is on a screen stays as it is, so neither of the two may be on one.
    /// </summary>
    private ActionResult SwapRelease(string title, string release)
    {
        var gone = ActionResult.Refused("The title or its other release is not in the show any more.");
        if (State.LowerThirds.Find(title) is not { } design) return gone;
        if (design.Origin is not { } was) return ActionResult.Refused($"'{design.Name}' was drawn here: it is no release of a package.");
        var byNumber = TitleOrigin.IsRelease(release, out var number);
        if (byNumber && number == was.Release) return ActionResult.Refused($"'{design.Name}' is {was.Words()} already.");
        var found = State.LowerThirds.OtherReleasesOf(design)
            .Where(o => byNumber ? o.Design.Origin!.Release == number : o.Design.Id == release || string.Equals(o.Design.Name, release, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) return gone;
        var other = found[0].Design;
        var now = other.Origin!;
        if (found.Count > 1)
        {
            return ActionResult.Refused(byNumber ? $"{string.Join(" and ", found.Select(o => $"'{o.Design.Name}'"))} are {now.Words()}: say which by its name."
                : $"{found.Count} titles are called '{release}', {string.Join(" and ", found.Select(o => $"release {o.Design.Origin!.Release}"))} of '{now.Package}': say which by its {(found.TrueForAll(o => TitleOrigin.IsRelease(o.Word, out _)) ? "number" : "id, or give one a name of its own first")}.");
        }
        foreach (var d in new[] { design, other })
        {
            if (_s.LowerThirdShown(d) is { Length: > 0 } where) return ActionResult.Refused($"'{d.Name}' is {where}: take it off first.");
        }
        // a crash under a clip comes back to the look that was covered, with its title by its id: the other release would come up
        if (_s.Stingers.OwnsScreens) return ActionResult.Refused("A clip is on, and what it covers comes back when it ends: press again then.");
        if (_s.Navigator is { } navigator) navigator.ExchangeLowerThirds(design, other);
        else _s.BulkEdit(() => new LowerThirdDesigner(State.LowerThirds).Exchange(design, other, _s.AirState.LowerThirds));
        return ActionResult.Done($"'{other.Name}' is {now.Words()} now, and '{design.Name}' is {was.Words()}: exchange the two again to put it back."
            + (_s.Sandbox.Active ? " EDIT SAFE is open: it counts from the next time a cue brings the title in." : ""));
    }

    /// <summary>What a verb that put a design on air says, with the outputs it runs past the side of; the same words as ever when it is inside every one.</summary>
    private string WithFit(string said, LowerThirdDesign design)
        => LayoutReport.Reply(_s.Layouts.OnAir(design)) is { Length: > 0 } past ? $"{said.TrimEnd('.')} — {past}." : said;

    /// <summary>
    /// The lower third a person goes into when none is named: for a preview the one already in the
    /// preview; then the one on air; then the show's default (★, else the first); then whatever was
    /// last shown. The edited design is preferred (it is the one the desk edits and the program copies).
    /// </summary>
    private LowerThirdDesign? DefaultLowerThird(bool forPreview = false)
    {
        var air = _s.AirState.LowerThirds;
        var edited = State.LowerThirds;
        if (forPreview && _s.LowerThirdInPreview() && edited.Active is { } inPreview) return inPreview;
        if (air.IsShowing && air.ActiveId.Length > 0 && (edited.Find(air.ActiveId) ?? air.Find(air.ActiveId)) is { } onAir) return onAir;
        if (edited.DefaultDesign is { } chosen) return chosen;
        var id = air.ActiveId.Length > 0 ? air.ActiveId : edited.ActiveId;
        return (id.Length > 0 ? edited.Find(id) ?? air.Find(id) : null) ?? air.DefaultDesign;
    }

    /// <summary>
    /// The design the air draws: the design itself when the air is the live state, else the frozen
    /// program's own copy, refreshed from the edited design now (same id: its row and its instants stay).
    /// </summary>
    private LowerThirdDesign PutOnAir(ShowState air, LowerThirdDesign design)
        => ReferenceEquals(air, State) ? design : air.LowerThirds.Put(design.Clone(newId: false));

    /// <summary>
    /// A look about to land on the frozen program names a lower third by id: the program gets the
    /// edited design's current copy first, so the recall shows the design as it is now, and shows it
    /// at all when it was made while EDIT SAFE was open (the frozen clone never saw it).
    /// </summary>
    private void SyncLookLowerThird(ShowState air, string lookJson)
    {
        if (ReferenceEquals(air, State)) return;
        var id = LookService.LowerThirdIdOf(lookJson);
        if (string.IsNullOrEmpty(id)) return;
        var edited = State.LowerThirds.Find(id);
        if (edited is not null) air.LowerThirds.Put(edited.Clone(newId: false));
    }
}
