using System.Collections.ObjectModel;
using Patterns.Core.Model;

namespace Patterns.Core.Services;

/// <summary>The content state a look captures (rig arrangement and infrastructure stay put).</summary>
public sealed class LookData
{
    public PatternConfig Pattern { get; init; } = new();
    public ObservableCollection<OutputAssignment> Independent { get; init; } = new();
    public OverlaySet Overlays { get; init; } = new();
    public CountdownConfig Countdown { get; init; } = new();
    public bool Blackout { get; init; }

    /// <summary>
    /// Screens that were showing their own pattern when the look was saved. Null in looks
    /// saved before this field existed — applying those leaves the flags alone.
    /// </summary>
    public List<string>? CustomScreens { get; init; }

    /// <summary>
    /// The lower third on air when the look was saved (its id), "" for none. Null in looks saved
    /// before lower thirds existed — applying those leaves whatever is on alone.
    /// </summary>
    public string? LowerThirdId { get; init; }
}

/// <summary>Capture/apply logic for looks, plus cue-firing arithmetic. Pure and unit tested.</summary>
public static class LookService
{
    public static string Capture(ShowState state) => JsonUtil.Serialize(Snapshot(state));

    private static LookData Snapshot(ShowState state) => new()
    {
        Pattern = JsonUtil.Clone(state.Pattern),
        Independent = JsonUtil.Clone(state.Independent),
        Overlays = JsonUtil.Clone(state.Overlays),
        Countdown = JsonUtil.Clone(state.Countdown),
        Blackout = state.Blackout,
        CustomScreens = state.Output.Placements.Where(p => p.UseCustomPattern).Select(p => p.ScreenId)
            .Concat(state.Output.CanvasNames.Where(c => c.UseCustomPattern).Select(c => c.MemberKey))
            .ToList(),
        LowerThirdId = state.LowerThirds.IsShowing ? state.LowerThirds.ActiveId : "",
    };

    /// <summary>
    /// The picture a state shows, in a form two captures of the same picture share: a countdown's
    /// arm time is dropped (a duration countdown re-arms on every recall) and a look saved before
    /// the screen flags existed reads as none. Two equal fingerprints are the same look on screen.
    /// </summary>
    public static string Fingerprint(ShowState state) => Normalise(Snapshot(state));

    /// <summary>
    /// Round 79: what the audience sees, as one string — each target's shown picture in the order given, then the
    /// rig-wide layers a picture carries (the overlays, the countdown, the blackout, the lower third on screen). Two
    /// equal strings are the same pictures on the screens, whoever owns them: a screen made its own with the same
    /// picture reads the same here and differs in <see cref="Fingerprint"/>, which is how a take's effect tells
    /// "the pictures changed" from "only the ownership did".
    /// </summary>
    public static string Seen(ShowState state, IEnumerable<string> targets)
    {
        var parts = new List<string>();
        foreach (var t in targets) parts.Add(JsonUtil.SerializeCompact(Shown(state, t)));
        parts.Add(JsonUtil.SerializeCompact(state.Overlays));
        parts.Add(JsonUtil.SerializeCompact(state.Countdown));
        parts.Add(state.Blackout ? "black" : "lit");
        parts.Add(state.LowerThirds.IsShowing ? state.LowerThirds.ActiveId : "");
        return string.Join("\n", parts);
    }

    /// <summary>The fingerprint of a saved look; "" when its JSON cannot be read.</summary>
    public static string Fingerprint(string lookJson)
    {
        try
        {
            var data = JsonUtil.Deserialize<LookData>(lookJson);
            return data is null ? "" : Normalise(data);
        }
        catch
        {
            return "";
        }
    }

    /// <summary>The lower third a saved look carries, by id: "" for none, null when the look predates the field or cannot be read.</summary>
    public static string? LowerThirdIdOf(string lookJson)
    {
        try
        {
            return JsonUtil.Deserialize<LookData>(lookJson)?.LowerThirdId;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>True when the state shows exactly the look's picture — the look is in use, unedited.</summary>
    public static bool Matches(string lookJson, ShowState state)
    {
        var look = Fingerprint(lookJson);
        return look.Length > 0 && look == Fingerprint(state);
    }

    private static string Normalise(LookData data)
    {
        data.Countdown.ArmedAtUtc = null;
        var custom = data.CustomScreens ?? new List<string>();
        var normalised = new LookData
        {
            Pattern = data.Pattern,
            Independent = data.Independent,
            Overlays = data.Overlays,
            Countdown = data.Countdown,
            Blackout = data.Blackout,
            CustomScreens = custom.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            LowerThirdId = data.LowerThirdId ?? "",
        };
        return JsonUtil.Serialize(normalised);
    }

    /// <summary>
    /// The picture a saved look asks one target to show: its own, if the look gave it one, else the
    /// look's programme. The live twin of this is <see cref="SnapshotBus.PatternFor"/>; they have to
    /// agree, which is why the mirror is resolved here too.
    /// </summary>
    public static PatternConfig PatternFor(LookData data, ShowState rig, string? targetId)
    {
        if (targetId is { Length: > 0 })
        {
            var resolved = ScreenRoles.ResolveMirror(rig, targetId);
            if (data.CustomScreens is null || data.CustomScreens.Contains(resolved))
            {
                foreach (var a in data.Independent)
                {
                    if (a.ScreenId == resolved) return a.Pattern;
                }
            }
        }
        return data.Pattern;
    }

    /// <summary>
    /// Which targets are showing something other than what the look asked them to.
    ///
    /// The desk has always been able to say that the picture as a whole has moved since a look was
    /// recalled — one fingerprint against another, one boolean for the whole show. What it could
    /// never say is WHERE, and on a rig with eight screens that is the only part an operator needs:
    /// "the look is up, but screen 3 is on something else" is a different thing to know from "the
    /// look is up" and from "the look is not up", and a key that cannot tell the three apart is a
    /// key you have to walk over and check.
    ///
    /// Compared by the same identity the engine uses to decide a picture has changed, so a layer
    /// dragged about is not a screen going its own way.
    /// </summary>
    public static List<string> TargetsOffLook(ShowState air, string lookJson, IReadOnlyList<string> targetIds)
    {
        var off = new List<string>();
        if (targetIds.Count == 0) return off;
        var data = Read(lookJson);
        if (data is null) return off;
        foreach (var id in targetIds)
        {
            // A locked screen is doing exactly as it was told: LOCK means "keep your picture
            // through looks, cues and TAKE", and Apply re-imposes what it was showing. Reading one
            // as having gone its own way would light the key from the moment any look was recalled
            // and never put it out — a warning that is always on is a warning nobody reads.
            if (ScreenRoles.IsLocked(air, id)) continue;
            var wanted = PatternFor(data, air, id);
            var shown = Shown(air, id);
            if (JsonUtil.SerializeIdentity(wanted) != JsonUtil.SerializeIdentity(shown)) off.Add(id);
        }
        return off;
    }

    /// <summary>
    /// What a target is actually drawing right now: a repeater draws its source's, a content target
    /// on its own picture uses its assignment, everything else shows the programme.
    ///
    /// The one implementation of that rule. <see cref="SnapshotBus.PatternFor"/> is the hot path and
    /// calls this; the look comparison calls it too, because a second copy of the rule would answer
    /// a different question the first time somebody changed one of them.
    /// </summary>
    public static PatternConfig Shown(ShowState state, string? targetId)
    {
        if (targetId is { Length: > 0 })
        {
            var resolved = ScreenRoles.ResolveMirror(state, targetId);
            if (ContentTargets.UsesOwnPattern(state, resolved))
            {
                foreach (var a in state.Independent)
                {
                    if (a.ScreenId == resolved) return a.Pattern;
                }
            }
        }
        return state.Pattern;
    }

    /// <summary>A look's payload, or null when it cannot be read. Never throws: a hand-edited file is not a crash.</summary>
    public static LookData? Read(string lookJson)
    {
        try
        {
            return JsonUtil.Deserialize<LookData>(lookJson);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The one resolver for everything that names a look — F-keys aside, looks are referenced
    /// by name, and four code paths used to disagree on case. Id first, then name, case-insensitive.
    /// </summary>
    public static LookConfig? Find(ShowState state, string nameOrId)
    {
        if (string.IsNullOrWhiteSpace(nameOrId)) return null;
        var looks = state.LooksAndCues.Looks;
        return looks.FirstOrDefault(l => l.Id == nameOrId)
               ?? looks.FirstOrDefault(l => string.Equals(l.Name, nameOrId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What still points at a look. A delete lists these instead of orphaning them.</summary>
    public static IReadOnlyList<string> References(ShowState state, LookConfig look)
    {
        var refs = new List<string>();
        foreach (var cue in state.LooksAndCues.Cues)
        {
            if (string.Equals(cue.LookName, look.Name, StringComparison.OrdinalIgnoreCase))
            {
                refs.Add($"scheduled cue at {cue.Time}");
            }
        }
        foreach (var (stack, cue, action) in CueStacks.AllActions(state))
        {
            if (action.Kind != ShowActionKind.ApplyLook) continue;
            if (string.Equals(action.Target, look.Id, StringComparison.Ordinal) ||
                string.Equals(action.Target, look.Name, StringComparison.OrdinalIgnoreCase))
            {
                refs.Add($"{stack.Name} cue {cue.Number} {cue.Name}");
            }
        }
        for (var i = 0; i < state.Presenter.Steps.Count; i++)
        {
            if (string.Equals(state.Presenter.Steps[i].LookName, look.Name, StringComparison.OrdinalIgnoreCase))
            {
                refs.Add($"presenter step {i + 1}");
            }
        }
        return refs;
    }

    /// <summary>Applies a captured look in place (bindings keep their object references).</summary>
    /// <param name="rearmCountdown">A recall (F-key, cue, schedule): a duration countdown the look carries starts
    /// now rather than from the stale moment it was saved. State transfers (sandbox restore, recovery) leave it.</param>
    /// <param name="lowerThird">False leaves the title as it is, whatever the look says of it: what comes back is a picture that was covered, and nothing covers a title.</param>
    public static bool Apply(string lookJson, ShowState state, bool rearmCountdown = false, bool lowerThird = true)
    {
        LookData? data;
        try
        {
            data = JsonUtil.Deserialize<LookData>(lookJson);
        }
        catch (Exception ex)
        {
            Log.Warn("Look could not be read.", ex);
            return false;
        }
        if (data is null) return false;

        // A locked target — a confidence monitor, an info screen — keeps the picture it has
        // through every look; read what it keeps before the look moves anything.
        var held = ScreenRoles.Held(state);

        ModelCopier.Copy(data.Pattern, state.Pattern);
        state.Independent.Clear();
        foreach (var a in data.Independent)
        {
            state.Independent.Add(JsonUtil.Clone(a));
        }
        ModelCopier.Copy(data.Overlays, state.Overlays);
        ModelCopier.Copy(data.Countdown, state.Countdown);
        state.Blackout = data.Blackout;

        // Which screens show their own pattern is part of the picture: without it the same
        // look shows a different program after any per-screen send than it did in rehearsal.
        if (data.CustomScreens is { } custom)
        {
            foreach (var p in state.Output.Placements)
            {
                p.UseCustomPattern = custom.Contains(p.ScreenId);
            }
            // Joined canvases are targets too (keyed a+b); a look saved before canvases could
            // hold content simply lists none, which reads as "no canvas has its own pattern".
            // A canvas the show has no row for yet gets one, so the look lands as saved.
            foreach (var c in state.Output.CanvasNames)
            {
                c.UseCustomPattern = custom.Contains(c.MemberKey);
            }
            foreach (var key in custom)
            {
                if (ContentTargets.IsCanvasKey(key)) ContentTargets.SetOwnPattern(state, key, true);
            }
        }

        // The locked targets get their pictures back as their own patterns, whatever the look said.
        foreach (var (id, kept) in held)
        {
            var brought = state.Independent.FirstOrDefault(a => a.ScreenId == id);
            if (brought is not null) state.Independent.Remove(brought);
            state.Independent.Add(kept);
            ContentTargets.SetOwnPattern(state, id, true);
        }

        if (rearmCountdown && state.Countdown.Enabled && state.Countdown.TargetKind == CountdownTargetKind.Duration)
        {
            state.Countdown.ArmedAtUtc = DateTime.UtcNow;
        }

        // The lower third is part of the picture: a recall shows the look's design afresh (or takes
        // the one on air off when the look had none); a state transfer only makes sure it is on.
        if (lowerThird && data.LowerThirdId is { } title)
        {
            var lowers = state.LowerThirds;
            if (title.Length == 0)
            {
                lowers.Hide(ShowClock.UtcNow);
            }
            else if (lowers.Find(title) is { } design)
            {
                if (rearmCountdown || lowers.ActiveId != design.Id || !lowers.IsShowing) lowers.Show(design, ShowClock.UtcNow);
            }
        }

        // Looks captured before playlist sections existed carry flat lists — lift them.
        PlaylistSequencer.Normalize(state.Pattern.Media.Playlist);
        foreach (var a in state.Independent)
        {
            PlaylistSequencer.Normalize(a.Pattern.Media.Playlist);
        }
        return true;
    }

    /// <summary>
    /// The picture a saved look holds for one target: the target's own pattern when the look had it
    /// showing its own, else the look's program — what SCREEN n LOOK puts on that screen alone.
    /// Null when the look's JSON cannot be read.
    /// </summary>
    public static PatternConfig? PictureFor(string lookJson, string targetId)
    {
        LookData? data;
        try
        {
            data = JsonUtil.Deserialize<LookData>(lookJson);
        }
        catch (Exception ex)
        {
            Log.Warn("Look could not be read.", ex);
            return null;
        }
        if (data is null) return null;
        var own = data.CustomScreens?.Contains(targetId) == true
            ? data.Independent.FirstOrDefault(a => a.ScreenId == targetId)?.Pattern
            : null;
        return JsonUtil.ClonePattern(own ?? data.Pattern);
    }

    /// <summary>A cue fires when enabled, its minute matches, and it hasn't fired today.</summary>
    public static bool ShouldFire(CueConfig cue, DateTime localNow)
    {
        if (!cue.Enabled || string.IsNullOrWhiteSpace(cue.LookName)) return false;
        if (!CountdownService.TryParseTime(cue.Time, out var tod)) return false;
        if (localNow.Hour != tod.Hours || localNow.Minute != tod.Minutes) return false;
        return cue.LastFiredDate?.Date != localNow.Date;
    }

    /// <summary>Next enabled cue occurrence after now (for the "next cue" readout).</summary>
    public static (CueConfig Cue, DateTime At)? NextCue(IEnumerable<CueConfig> cues, DateTime localNow)
    {
        (CueConfig Cue, DateTime At)? best = null;
        foreach (var cue in cues)
        {
            if (!cue.Enabled || !CountdownService.TryParseTime(cue.Time, out var tod)) continue;
            var at = localNow.Date + tod;
            if (at <= localNow) at = at.AddDays(1);
            if (best is null || at < best.Value.At) best = (cue, at);
        }
        return best;
    }
}
