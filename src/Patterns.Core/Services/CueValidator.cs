using Patterns.Core.Model;

namespace Patterns.Core.Services;

public enum IssueSeverity
{
    /// <summary>The cue cannot run as written: GO refuses with this reason. The list around it still runs.</summary>
    Hard,
    /// <summary>Worth a look; the cue runs.</summary>
    Soft,
}

public sealed record CueIssue(string CueId, IssueSeverity Severity, string Text);

/// <summary>What the validator may ask the environment (tests answer differently from the app).</summary>
public sealed class CueValidationContext
{
    public static CueValidationContext Default { get; } = new();

    public Func<string, bool> FileExists { get; init; } = path => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    /// <summary>libVLC present — a video stinger needs it.</summary>
    public bool VideoDecoderAvailable { get; init; } = true;

    /// <summary>Spotify is signed in — break music can actually run tonight.</summary>
    public bool MusicReady { get; init; } = true;

    /// <summary>
    /// The presets this machine has, by name. A preset is a file beside the show rather than part of
    /// it, so the pure checks cannot see one; the desk hands the list in. Null means "this build
    /// cannot tell", and a cue naming a preset is then left alone rather than warned about wrongly.
    /// </summary>
    public IReadOnlyCollection<string>? Presets { get; init; }

    /// <summary>
    /// Round 89: what a held page address (<c>kept://…</c>, <c>unkept://…</c>) opens on this machine — the desk's book of
    /// kept addresses, handed in as the presets are. The checks ask only whether it opens and, when it does not, the
    /// book's words; they never hold the real address. Null means "this build cannot tell", and a page step naming a
    /// held address is left alone.
    /// </summary>
    public Func<string, WebPassResolution>? ResolveHeld { get; init; }

    /// <summary>
    /// What is wrong with a name on this machine, by the design's id and the person's ("" for the design's own words):
    /// the desk's last read of the names, looked up and never measured here. "" is nothing wrong; null means "this build
    /// cannot tell". Asked only while a whole list is checked: GO's own check of one cue never waits for it, and a name
    /// that does not draw never stops a GO.
    /// </summary>
    public Func<string, string, string>? NameTrouble { get; init; }

    /// <summary>
    /// Where a design runs past the side of an output that is on, by its id: the desk's sentence, "" where it does not. Null
    /// means "this build cannot tell". Asked, like the names, only while a whole list is checked, and never stops a GO.
    /// </summary>
    public Func<string, string>? LayoutTrouble { get; init; }
}

/// <summary>The result of validating one list.</summary>
public sealed class CueValidationReport
{
    public List<CueIssue> Issues { get; } = new();

    /// <summary>Cue id → the first hard reason. A cue here is <em>Broken</em>: GO refuses it, the rest of the list runs.</summary>
    public Dictionary<string, string> Broken { get; } = new(StringComparer.Ordinal);

    /// <summary>Cue id → the first soft note.</summary>
    public Dictionary<string, string> Warnings { get; } = new(StringComparer.Ordinal);

    private readonly Dictionary<string, List<string>> _soft = new(StringComparer.Ordinal);

    /// <summary>List-level notes: numbering that repeats or runs backwards.</summary>
    public List<string> StackNotes { get; } = new();

    /// <summary>The devices' lines that name a person who is nobody: a surface's pad is refused at the press, and this is where that is said before it.</summary>
    public List<string> DeviceNotes { get; } = new();

    public bool IsBroken(string cueId) => Broken.ContainsKey(cueId);

    public string? ReasonFor(string cueId) => Broken.TryGetValue(cueId, out var r) ? r : null;

    /// <summary>Every soft note of a cue, in the order found; "" with none. <see cref="Warnings"/> holds the first alone, and a missing photo must not hide a name that does not draw. One look-up: the desk asks it for every row of a list.</summary>
    public string SoftFor(string cueId) => _soft.TryGetValue(cueId, out var notes) ? string.Join("  ", notes) : "";

    public int BrokenCount => Broken.Count;

    internal void Add(CueIssue issue)
    {
        Issues.Add(issue);
        if (issue.Severity == IssueSeverity.Hard)
        {
            Broken.TryAdd(issue.CueId, issue.Text);
            return;
        }
        Warnings.TryAdd(issue.CueId, issue.Text);
        if (!_soft.TryGetValue(issue.CueId, out var notes)) _soft[issue.CueId] = notes = new List<string>(1);
        notes.Add(issue.Text);
    }
}

/// <summary>
/// Validates a list by simulating it: cues are walked in order and every Apply Look lands on
/// a clone of the show, so a reference that resolves against "whatever is on air" (a playlist
/// part) is checked against what the preceding cues will have left there. Pure, so it runs on
/// load, on every stack edit, when the screens change and again for one cue at GO.
/// </summary>
public static class CueValidator
{
    public static CueValidationReport Validate(ShowState state, CueStackConfig stack, CueValidationContext? context = null)
    {
        var ctx = context ?? CueValidationContext.Default;
        var report = new CueValidationReport();
        var sim = JsonUtil.Clone(state);
        foreach (var cue in stack.Cues)
        {
            ValidateCue(state, sim, cue, ctx, report, simulate: true);
        }
        foreach (var note in CueNumber.Warnings(stack.Cues)) report.StackNotes.Add(note);
        foreach (var line in LowerThirds.PersonLine.Of(state.Interactive.Devices))
        {
            if (state.LowerThirds.FindEntry(line.Word) is null) report.DeviceNotes.Add($"{line.Where}: {state.LowerThirds.WhyNobody(line.Word)}.");
        }
        return report;
    }

    /// <summary>One cue against the live state (the re-check at GO). Hard issues only matter here.</summary>
    public static CueValidationReport ValidateOne(ShowState state, RunCueConfig cue, CueValidationContext? context = null)
    {
        var report = new CueValidationReport();
        ValidateCue(state, state, cue, context ?? CueValidationContext.Default, report, simulate: false);
        return report;
    }

    private static void ValidateCue(ShowState state, ShowState sim, RunCueConfig cue, CueValidationContext ctx,
        CueValidationReport report, bool simulate)
    {
        void Hard(string text) => report.Add(new CueIssue(cue.Id, IssueSeverity.Hard, text));
        void Soft(string text) => report.Add(new CueIssue(cue.Id, IssueSeverity.Soft, text));
        void SoftName(string where, string designId, string personId)
        {
            if (!simulate || ctx.NameTrouble is not { } trouble) return;
            if (trouble(designId, personId) is { Length: > 0 } words) Soft($"{where}: {words}");
        }
        void SoftLayout(string where, string designId)
        {
            if (simulate && ctx.LayoutTrouble?.Invoke(designId) is { Length: > 0 } words) Soft($"{where}: {words}");
        }

        if (cue.PlannedStart.Length > 0 && CueTiming.ParseClock(cue.PlannedStart) is null)
        {
            Soft($"planned start '{cue.PlannedStart}' is not a clock time (HH:mm) — the estimates ignore it.");
        }

        var hasVideoTakeover = false;
        var hasContent = false;
        var hasBlackoutOn = false;
        var k = 0;
        foreach (var a in cue.Actions)
        {
            k++;
            var where = $"action {k}";
            if (ActionSpec.DeskOnly(a.Kind) is { } deskOnly)
            {
                Hard($"{where}: {ActionSpec.Label(a.Kind)} is {deskOnly} — not a step a cue can carry.");
                continue;
            }
            // The one table of the verbs that change the picture (ActionSpec.ChangesContent): a video
            // stinger cannot share a cue with any of them. The cases below add what the table cannot
            // know, and the two used to disagree — a preset on a screen slipped past this rule.
            if (ActionSpec.ChangesContent(a.Kind)) hasContent = true;
            switch (a.Kind)
            {
                case ShowActionKind.Unknown:
                    Hard($"{where} comes from a newer build and cannot run here.");
                    break;
                case ShowActionKind.Note:
                    break;
                case ShowActionKind.ApplyLook:
                {
                    hasContent = true;
                    var look = LookService.Find(sim, a.Target);
                    if (look is null)
                    {
                        Hard($"{where}: look '{a.Target}' not found.");
                        break;
                    }
                    if (!ActionSpec.TryParseTransition(a.Value, out _, out _))
                    {
                        Hard($"{where}: transition '{a.Value}' is not 'cut', a fade in milliseconds, or a transition by name (dissolve, dip, wipe, push, stinger, reactive — with a way and a scene: 'wipe left 800', 'reactive vortex 1200').");
                    }
                    SoftLookChecks(state, look, ctx, Soft, where);
                    if (simulate) LookService.Apply(look.Json, sim);
                    break;
                }
                case ShowActionKind.AudioPlay:
                {
                    var list = state.AudioPlayer;
                    if (!AudioPlaylist.HasTracks(list))
                    {
                        Hard($"{where}: the audio playlist is empty (Audio page).");
                        break;
                    }
                    if (a.Target.Length > 0)
                    {
                        // A named track must be a row; a number is a place in the order, which the folders can still fill at show time.
                        var track = AudioPlaylist.FindItem(list, a.Target);
                        if (track is null && !int.TryParse(a.Target, out _)) Hard($"{where}: audio track '{a.Target}' is not in the list.");
                        else if (track is not null && !ctx.FileExists(track.Path)) Hard($"{where}: audio file missing — {track.DisplayName}.");
                        break;
                    }
                    var rows = list.Items.Where(i => i.Path.Length > 0).ToList();
                    if (rows.Count > 0 && list.Folders.Count == 0 && rows.All(i => !ctx.FileExists(i.Path)))
                    {
                        Hard($"{where}: no audio file of the list is on disk — {rows[0].DisplayName}{(rows.Count > 1 ? " and the others" : "")}.");
                    }
                    else if (rows.Count == 0 && list.Folders.Count == 0 && list.Path.Length > 0 && !ctx.FileExists(list.Path))
                    {
                        Hard($"{where}: audio file missing — {Path.GetFileName(list.Path)}.");
                    }
                    break;
                }
                case ShowActionKind.AudioNext:
                case ShowActionKind.AudioPrev:
                    if (!AudioPlaylist.HasTracks(state.AudioPlayer)) Soft($"{where}: the audio playlist is empty — nothing to step through.");
                    break;
                case ShowActionKind.StingerFire:
                {
                    var s = StingerLibrary.Find(state, a.Target);
                    if (s is null)
                    {
                        Hard($"{where}: VOG or stinger '{a.Target}' not found.");
                        break;
                    }
                    if (s.Source == StingerSource.EffectPulse) break; // a pulse needs no file, owns no screens and has no ending
                    if (!ctx.FileExists(s.Path)) Hard($"{where}: stinger file missing — {Path.GetFileName(s.Path)}.");
                    if (PlaylistSequencer.IsVideoPath(s.Path))
                    {
                        // The takeover follows the file, never the kind: a video VOG takes every screen too.
                        hasVideoTakeover = true;
                        if (!ctx.VideoDecoderAvailable) Hard($"{where}: a video stinger needs the video runtime (libVLC), which is not present.");
                    }
                    if (StingerLibrary.AfterProblem(state, s) is { } bad) Hard($"{where}: {bad}");
                    else if (StingerLibrary.AfterNote(state, s) is { } note) Soft($"{where}: {note}");
                    break;
                }
                case ShowActionKind.PlaylistPart:
                {
                    hasContent = true;
                    var playlist = MediaLocator.FindActivePlaylist(sim)?.Playlist ?? sim.Pattern.Media.Playlist;
                    var found = playlist.Sections.Any(x => string.Equals(x.Name, a.Target, StringComparison.OrdinalIgnoreCase));
                    if (!found) Hard($"{where}: playlist part '{a.Target}' is not in the playlist that will be on air.");
                    break;
                }
                case ShowActionKind.StreamStart:
                    if (!state.Stream.Destinations.Any(d => d.Enabled && d.Url.Length > 0)) Hard($"{where}: no enabled stream destination (Stream tab).");
                    break;
                case ShowActionKind.BlackoutOn:
                    hasBlackoutOn = true;
                    break;
                case ShowActionKind.ScreenOn:
                case ShowActionKind.ScreenOff:
                    hasContent = true;
                    if (state.Output.Placements.All(p => p.ScreenId != a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    break;
                case ShowActionKind.ScreenLock:
                case ShowActionKind.ScreenUnlock:
                    if (!ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    break;
                case ShowActionKind.ScreenRole:
                    if (state.Output.Placements.All(p => p.ScreenId != a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    if (ScreenRoles.Parse(a.Value) is null) Hard($"{where}: a role is main, confidence, info or repeater — not '{a.Value}'.");
                    break;
                case ShowActionKind.FadeToBlack:
                case ShowActionKind.FadeUp:
                {
                    // Where: nothing (the rig), FOCUSED, TICKED, GROUPS, GROUP <kind>, SCREEN n, CANVAS A, CANVASES, or a target in the rig; how long: seconds, or the show's.
                    var scope = FadeScope.Parse(a.Target);
                    if (scope is null) Hard($"{where}: '{a.Target}' is not a place to fade — leave it empty for every screen, or SCREEN 2, CANVAS A, GROUP CONFIDENCE, FOCUSED, TICKED, GROUPS, ID <screen id>.");
                    else if (scope.Value.Kind == FadeScopeKind.Target && !ContentTargets.IsInRig(state, scope.Value.Arg)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    if (a.Value.Trim().Length > 0 && !(double.TryParse(a.Value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var secs) && secs >= 0 && secs <= 600))
                        Hard($"{where}: '{a.Value}' is not a number of seconds for the fade.");
                    break;
                }
                case ShowActionKind.PatternPreset:
                case ShowActionKind.ScreenPreset:
                {
                    if (a.Value.Length == 0) Hard($"{where}: which preset? Choose one saved on the Pattern page.");
                    else if (ctx.Presets is { } presets && !presets.Any(p => string.Equals(p, a.Value, StringComparison.OrdinalIgnoreCase)))
                    {
                        // Soft, not hard: presets live beside the show rather than in it, so a show
                        // carried to another machine names presets that machine may not have yet —
                        // and refusing the cue would be refusing a show that is about to be fine as
                        // soon as somebody copies the folder.
                        Soft($"{where}: preset '{a.Value}' is not in the presets folder on this machine — the picture stays as it is.");
                    }
                    if (a.Kind == ShowActionKind.ScreenPreset && a.Target.Length == 0) Hard($"{where}: which screen?");
                    break;
                }
                case ShowActionKind.ScreenWindow:
                    // Round 96: live only once the window's page is ready here — the run refuses it otherwise, nothing changed.
                    hasContent = true;
                    if (!ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    if (a.Value.Length == 0) Hard($"{where}: which Stagewatch window? Name one granted to this desk.");
                    else Soft($"{where}: the window goes on air only when its page is ready here — stage it on the PVW in the cue before.");
                    break;
                case ShowActionKind.ScreenPattern:
                    hasContent = true;
                    if (!ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    if (ActionSpec.ParsePatternKind(a.Value) is null) Hard($"{where}: '{a.Value}' is not a kind of picture — Grid, ColorBars, LedWall, Media, Particles, Fractal…");
                    break;
                case ShowActionKind.RunMonitor:
                    // The desk's own eye, never the air: the main screen, the programme, or a target in the rig.
                    if (!ContentTargets.IsMonitorMain(a.Target) && !ContentTargets.IsProgramTarget(a.Target) && !ContentTargets.IsInRig(state, a.Target))
                        Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    break;
                case ShowActionKind.ScreenStageLook:
                case ShowActionKind.ScreenStagePreset:
                case ShowActionKind.ScreenStagePattern:
                case ShowActionKind.ScreenStageProgram:
                case ShowActionKind.ScreenStageReset:
                case ShowActionKind.ScreenStageLibrary:
                case ShowActionKind.ScreenStageWindow:
                {
                    // Staged on the preview, never on air: not content for the stinger rule. The
                    // target is a screen, a canvas, or blank / PGM for the programme.
                    if (!ContentTargets.IsProgramTarget(a.Target) && !ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    switch (a.Kind)
                    {
                        case ShowActionKind.ScreenStageLook:
                            if (a.Value.Length == 0) Hard($"{where}: which look? Choose the look to stage on the preview.");
                            else if (LookService.Find(state, a.Value) is null) Hard($"{where}: look '{a.Value}' not found — the cue reads as broken until it exists.");
                            break;
                        case ShowActionKind.ScreenStagePreset:
                            if (a.Value.Length == 0) Hard($"{where}: which preset? Choose one saved on the Pattern page.");
                            else if (ctx.Presets is { } stagePresets && !stagePresets.Any(p => string.Equals(p, a.Value, StringComparison.OrdinalIgnoreCase)))
                                Soft($"{where}: preset '{a.Value}' is not in the presets folder on this machine — the preview stays as it is.");
                            break;
                        case ShowActionKind.ScreenStagePattern:
                            if (ActionSpec.ParsePatternKind(a.Value) is null) Hard($"{where}: '{a.Value}' is not a kind of picture — Grid, ColorBars, LedWall, Media, Particles, Fractal…");
                            break;
                        case ShowActionKind.ScreenStageLibrary:
                            // Round 73: the tile is found when the cue runs (files come and go); a blank name never can be.
                            if (a.Value.Length == 0) Hard($"{where}: which Library tile? Name one as the Library page lists it.");
                            break;
                        case ShowActionKind.ScreenStageWindow:
                            // Round 96: a grant comes and goes on Stagewatch's word, so the window is found when the cue runs.
                            if (a.Value.Length == 0) Hard($"{where}: which Stagewatch window? Name one granted to this desk.");
                            break;
                    }
                    break;
                }
                case ShowActionKind.ScreenLook:
                case ShowActionKind.ScreenProgram:
                    hasContent = true;
                    if (!ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    if (a.Kind == ShowActionKind.ScreenLook)
                    {
                        if (a.Value.Length == 0) Hard($"{where}: which look? Choose the look this screen shows.");
                        else if (LookService.Find(state, a.Value) is null) Hard($"{where}: look '{a.Value}' not found — the cue reads as broken until it exists.");
                    }
                    break;
                case ShowActionKind.CanvasOn:
                case ShowActionKind.CanvasOff:
                {
                    hasContent = true;
                    var members = ContentTargets.Members(a.Target);
                    if (members.Length < 2 || members.Any(m => state.Output.Placements.All(p => p.ScreenId != m)))
                    {
                        Hard($"{where}: canvas '{a.Target}' is not in the rig.");
                    }
                    break;
                }
                case ShowActionKind.CountdownStart:
                    if (!double.TryParse(a.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var minutes) || minutes <= 0)
                    {
                        Hard($"{where}: countdown minutes '{a.Value}' is not a number above zero.");
                    }
                    break;
                case ShowActionKind.MessageOn:
                    if (string.IsNullOrWhiteSpace(a.Value)) Soft($"{where}: the message text is empty.");
                    break;
                case ShowActionKind.WeatherOn:
                    if (!state.Weather.HasLocation) Soft($"{where}: no place is set for the weather (Overlays page) — the chip will say so.");
                    break;
                case ShowActionKind.WeatherView:
                    if (WeatherWords.ParseView(a.Value) is null) Hard($"{where}: weather view '{a.Value}' is not now, day or tomorrow.");
                    break;
                case ShowActionKind.LowerThirdTake:
                    if (state.LowerThirds.Designs.Count == 0) Soft($"{where}: the show has no lower third design to take.");
                    break;
                case ShowActionKind.WebKey:
                case ShowActionKind.WebClick:
                case ShowActionKind.WebType:
                case ShowActionKind.WebReload:
                case ShowActionKind.WebArm:
                case ShowActionKind.WebMark:
                {
                    // The page is looked for in what the preceding cues leave on air (the look a cue recalls is simulated first).
                    var pages = WebPresets.PagesIn(sim);
                    if (a.Target.Length > 0)
                    {
                        if (!pages.Any(p => WebPresets.Matches(p.Key, p.Url, sim.InputLabel(p.Key, ""), a.Target)))
                        {
                            Hard($"{where}: web page '{a.Target}' is not in what will be on air — put it on the pattern or a layer of the look before this cue, or leave the page blank for the page on air.");
                        }
                    }
                    else if (pages.Count == 0)
                    {
                        Soft($"{where}: no web page is on air at this cue as far as the checks can see — the action reaches whatever page is on when it fires.");
                    }
                    if (a.Kind == ShowActionKind.WebKey)
                    {
                        if (a.Value.Length == 0) Hard($"{where}: a web page key needs a key (ArrowRight, Space, Ctrl+Shift+F5) or an action (next, prev, play, present, exit, black…).");
                        else if (!WebPresets.IsActionOrKey(a.Value)) Hard($"{where}: '{a.Value}' is neither a key (ArrowRight, Space, k, Ctrl+Shift+F5) nor a page action (next, prev, first, last, present, exit, play, pause, mute, restart, black, white…).");
                    }
                    if (a.Kind == ShowActionKind.WebClick && !WebPresets.TryParsePoint(a.Value, out _, out _))
                    {
                        Hard($"{where}: a web page click needs 'x y' in percent of the page, e.g. 50 50.");
                    }
                    if (a.Kind == ShowActionKind.WebType && a.Value.Length == 0) Soft($"{where}: nothing to type.");
                    if (a.Kind is ShowActionKind.WebArm or ShowActionKind.WebMark && !WebVt.IsValidValue(a.Value))
                    {
                        Hard($"{where}: '{a.Value}' is not a point in a video — 1:23, 83 or 1m23s (empty for the mark, off to disarm).");
                    }
                    break;
                }
                case ShowActionKind.DeckNext:
                case ShowActionKind.DeckPrev:
                case ShowActionKind.DeckPage:
                {
                    if (a.Kind == ShowActionKind.DeckPage && !Decks.TryParsePage(a.Value, out _, out _))
                    {
                        Hard($"{where}: a deck page is a number (1-based), first or last — not '{a.Value}'.");
                    }
                    if (MediaLocator.FindActiveMedia(sim, MediaSource.Deck) is null)
                    {
                        Soft($"{where}: no deck is on air at this cue as far as the checks can see — the action reaches whatever deck is on when it fires.");
                    }
                    break;
                }
                case ShowActionKind.VideoToEnd:
                case ShowActionKind.VideoRestart:
                case ShowActionKind.VideoPlay:
                case ShowActionKind.VideoPause:
                case ShowActionKind.VideoSeek:
                case ShowActionKind.VideoStop:
                {
                    if (a.Kind == ShowActionKind.VideoToEnd && !VideoClock.TryParseBeforeEnd(a.Value, out _))
                    {
                        Hard($"{where}: the seconds before the end must be a number (blank = 10) — not '{a.Value}'.");
                    }
                    if (a.Kind == ShowActionKind.VideoSeek && !VideoClock.TryParseSeek(a.Value, out _, out _))
                    {
                        Hard($"{where}: the point must be a time from the top (1:23, 83) or from the end (END, END 5) — not '{a.Value}'.");
                    }
                    if (a.Target.Length > 0)
                    {
                        // A clip named by its key is refused when it fires unless the programme holds that clip then; the checks cannot see the mounts.
                        if (!a.Target.StartsWith("vid:", StringComparison.Ordinal)) Hard($"{where}: '{a.Target}' is not a clip's key — a key is vid: and the file, as STATE videos[] lists it (blank = the clip on air).");
                    }
                    else if (MediaLocator.FindActiveMedia(sim, MediaSource.Video) is null && MediaLocator.FindActivePlaylist(sim) is null)
                    {
                        Soft($"{where}: no video is on air at this cue as far as the checks can see — the action reaches whatever clip is on when it fires.");
                    }
                    break;
                }
                case ShowActionKind.DeviceSend:
                {
                    if (a.Value.Trim().Length == 0) Hard($"{where}: nothing to send — the line the device expects, e.g. RELAY 1.");
                    var device = Interactive.Find(state.Interactive, a.Target);
                    if (device is null) Hard(a.Target.Length == 0 ? $"{where}: the show has no device (Interactive page)." : $"{where}: device '{a.Target}' is not on the Interactive page.");
                    else if (!state.Interactive.Enabled) Soft($"{where}: the Interactive area is switched off — the line goes nowhere until it is on.");
                    else if (!device.Enabled) Soft($"{where}: device '{device.Name}' is switched off on the Interactive page.");
                    break;
                }
                case ShowActionKind.Announce:
                {
                    // A named announcement, or the words themselves; a name in the value finds the announcement too.
                    var slot = a.Target.Length > 0 ? Schedule.Find(state.Install, a.Target) : a.Value.Length > 0 ? Schedule.Find(state.Install, a.Value, SlotKind.Announcement) : null;
                    if (a.Target.Length > 0 && slot is null) Hard($"{where}: announcement '{a.Target}' is not on the Install page — or leave it blank and put the words in the value.");
                    else if (slot is { Kind: SlotKind.Programme }) Hard($"{where}: '{slot.Name}' is a programme, not an announcement.");
                    else if (slot is null && a.Value.Trim().Length == 0) Hard($"{where}: nothing to announce — choose an announcement or type the words.");
                    else if (slot is not null && slot.Look.Length > 0 && LookService.Find(state, slot.Look) is null) Hard($"{where}: announcement '{slot.Name}' names look '{slot.Look}', which is not in the show.");
                    else if (slot is not null && slot.Sound.Length > 0 && StingerLibrary.Find(state, slot.Sound) is null) Soft($"{where}: announcement '{slot.Name}' names VOG '{slot.Sound}', which is not in the library — the words still go up.");
                    break;
                }
                case ShowActionKind.AdvertPlay:
                {
                    var slot = Schedule.Find(state.Install, a.Target, SlotKind.Advert);
                    if (a.Target.Length == 0) Hard($"{where}: which advert? Choose one from the Install page.");
                    else if (slot is null) Hard($"{where}: advert '{a.Target}' is not on the Install page.");
                    else if (slot.Look.Length == 0) Hard($"{where}: advert '{slot.Name}' has no look.");
                    else if (LookService.Find(state, slot.Look) is null) Hard($"{where}: advert '{slot.Name}' names look '{slot.Look}', which is not in the show.");
                    break;
                }
                case ShowActionKind.ScheduleOn:
                    if (state.Install.Slots.Count == 0) Soft($"{where}: the Install page has no rows — the schedule has nothing to run.");
                    break;
                case ShowActionKind.LowerThirdShow:
                case ShowActionKind.LowerThirdPreview:
                {
                    // An empty target means the design on air (else the show's default): a library entry recalled into whatever is showing.
                    var design = a.Target.Length == 0 ? state.LowerThirds.DefaultDesign : state.LowerThirds.Find(a.Target);
                    if (design is null) Hard(a.Target.Length == 0 ? $"{where}: no lower third design in the show." : $"{where}: lower third '{a.Target}' not found.");
                    else if (design.Elements.Count == 0) Soft($"{where}: lower third '{design.Name}' has nothing in it.");
                    var who = a.Value.Length > 0 ? state.LowerThirds.FindEntry(a.Value) : null;
                    var picture = design is null ? null : LowerThirds.LowerThirdsConfig.PhotoElement(design);
                    if (design is not null)
                    {
                        // A picture or a clip whose file did not travel draws a blank in front of
                        // the room, and the machine it was built on gave no sign: the check is the
                        // only place this is ever caught early.
                        foreach (var el in design.Elements)
                        {
                            if (!el.Enabled) continue;
                            if (el.Kind is not (LowerThirds.LowerThirdElementKind.Image or LowerThirds.LowerThirdElementKind.Media)) continue;
                            // The cue's person covers the picture with their photograph (below), or leaves the design's own there, whoever is in the title now.
                            if (who is { Photo.Length: > 0 } && el == picture) continue;
                            var path = who is null ? el.Path : el.OwnPicture();
                            if (path.Length == 0 || ctx.FileExists(ShowFiles.ResolveExact(path))) continue;
                            Soft($"{where}: lower third '{design.Name}' — '{Path.GetFileName(path)}' on '{el.Name}' is missing; it draws a blank.");
                        }
                        SoftLayout(where, design.Id);
                    }
                    if (a.Value.Length > 0)
                    {
                        if (who is null) Hard($"{where}: {state.LowerThirds.WhyNobody(a.Value)} — a wrong name must never reach the screen.");
                        else
                        {
                            if (who.Photo.Length > 0 && !ctx.FileExists(ShowFiles.ResolveExact(who.Photo)))
                                Soft($"{where}: {who.Name}'s photo '{Path.GetFileName(who.Photo)}' is missing{(picture is { Enabled: true } ? "; it draws a blank" : "")}.");
                            if (design is not null) SoftName(where, design.Id, who.Id);
                            if (string.Equals(who.Name.Trim(), a.Value.Trim(), StringComparison.OrdinalIgnoreCase) && state.LowerThirds.PeopleCalled(who.Name) is > 1 and var called)
                            {
                                Soft($"{where}: {called} people are called '{who.Name.Trim()}' and this shows the first — pick the one you mean.");
                            }
                        }
                    }
                    else if (design is not null)
                    {
                        SoftName(where, design.Id, "");
                    }
                    break;
                }
                case ShowActionKind.LowerThirdShowFor:
                case ShowActionKind.LowerThirdHold:
                {
                    // Round 73: the timed forms name a design and a number of seconds (or STAY).
                    var design = a.Target.Length == 0 ? state.LowerThirds.DefaultDesign : state.LowerThirds.Find(a.Target);
                    if (design is null) Hard(a.Target.Length == 0 ? $"{where}: no lower third design in the show." : $"{where}: lower third '{a.Target}' not found.");
                    else
                    {
                        SoftName(where, design.Id, "");
                        if (a.Kind == ShowActionKind.LowerThirdShowFor) SoftLayout(where, design.Id);
                    }
                    if (!LowerThirds.LowerThirdHolds.TryParse(a.Value, out _)) Hard($"{where}: '{a.Value}' is not a number of seconds (or STAY).");
                    break;
                }
                case ShowActionKind.AudioVolume:
                    if (!ActionSpec.TryParsePercent(a.Value, out _))
                    {
                        Hard($"{where}: audio volume '{a.Value}' is not a number from 0 to 125.");
                    }
                    break;
                case ShowActionKind.AudioRoute:
                case ShowActionKind.AudioUnroute:
                {
                    if (AudioRouting.FindSource(state, a.Target) is null) Hard($"{where}: '{a.Target}' is not a sound the show has — programme, a screen with its own picture, preview, music, vog, sting or tone.");
                    var (to, db) = AudioRouting.ParseRouteValue(a.Value);
                    if (to.Length == 0) Hard($"{where}: the route needs a destination — an output's name or an NDI send.");
                    else if (a.Kind == ShowActionKind.AudioRoute && double.IsNaN(db)) Hard($"{where}: the level after AT is not a number in dB.");
                    else if (AudioRouting.FindDestination(state, Array.Empty<string>(), to) is null) Soft($"{where}: '{to}' is not a destination the show names yet — it is looked up among this machine's outputs when the cue fires.");
                    break;
                }
                case ShowActionKind.AudioVogMode:
                    if (!AudioRouting.TryParseVogMode(a.Value, out _)) Hard($"{where}: '{a.Value}' is not what a VOG does — duck, replace or leave.");
                    break;
                case ShowActionKind.SpotifyPlay:
                case ShowActionKind.SpotifyPause:
                case ShowActionKind.SpotifyNext:
                case ShowActionKind.SpotifyVolume:
                {
                    if (a.Kind == ShowActionKind.SpotifyPlay && a.Target.Length > 0)
                    {
                        var m = SpotifyLibrary.Find(state, a.Target);
                        if (m is null)
                        {
                            Hard($"{where}: break music '{a.Target}' not found.");
                            break;
                        }
                        if (!SpotifyUri.IsValid(m.Uri))
                        {
                            Hard($"{where}: break music '{m.DisplayName}' has no valid Spotify link.");
                            break;
                        }
                    }
                    if (a.Kind == ShowActionKind.SpotifyVolume && !ActionSpec.TryParseLevel(a.Value, out _))
                    {
                        Hard($"{where}: break music level '{a.Value}' is not a number from 0 to 100.");
                        break;
                    }
                    // Soft only, deliberately: a Hard issue refuses the WHOLE cue and the GO gate skips
                    // it, so an operator unticking "Use break music" mid-show would silently drop the
                    // look this cue applies. Sound going quiet is survivable; the picture not changing is not.
                    if (!state.Spotify.Enabled)
                    {
                        Soft($"{where}: break music is off (Audio page) — this action will do nothing.");
                        break;
                    }
                    if (!ctx.MusicReady)
                    {
                        Soft($"{where}: Spotify is not connected yet — connect on the Audio page before the show.");
                    }
                    else if (a.Kind == ShowActionKind.SpotifyPlay && state.Spotify.DeviceName.Length == 0)
                    {
                        Soft($"{where}: no Spotify device chosen — whichever device is active will play.");
                    }
                    break;
                }
                case ShowActionKind.ListArm:
                case ShowActionKind.ListDisarm:
                case ShowActionKind.ListGo:
                case ShowActionKind.ListBack:
                case ShowActionKind.ListReset:
                    if (CueStacks.Find(state, a.Target) is null) Hard($"{where}: list '{a.Target}' not found.");
                    break;
                case ShowActionKind.ApplyLookToPreview:
                    if (LookService.Find(sim, a.Target) is null) Hard($"{where}: look '{a.Target}' not found.");
                    break;
                case ShowActionKind.LookBack:
                    if (!ActionSpec.TryParseTransition(a.Value, out _, out _)) Hard($"{where}: transition '{a.Value}' is not 'cut', a fade in milliseconds, or a transition by name (dissolve, dip, wipe, push, stinger, reactive — with a way and a scene: 'wipe left 800', 'reactive vortex 1200').");
                    break;
                case ShowActionKind.ScreenToggle:
                    hasContent = true;
                    if (state.Output.Placements.All(p => p.ScreenId != a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    break;
                case ShowActionKind.ScreenLockToggle:
                    if (!ContentTargets.IsInRig(state, a.Target)) Hard($"{where}: screen '{a.Target}' is not in the rig.");
                    break;
                case ShowActionKind.ClockFormat:
                    if (!ActionSpec.TryParseHours(a.Value, out _)) Hard($"{where}: the clock's hours are 12 or 24 — not '{a.Value}'.");
                    break;
                case ShowActionKind.ClockSeconds:
                case ShowActionKind.ClockDate:
                case ShowActionKind.MessageScroll:
                case ShowActionKind.AudioFollow:
                    if (!ActionSpec.IsSwitchWord(a.Value)) Hard($"{where}: on, off or toggle — not '{a.Value}'.");
                    break;
                case ShowActionKind.CountdownTo:
                    if (CueTiming.ParseClock(a.Value) is null) Hard($"{where}: a countdown to a time of day needs HH:mm (24-hour) — not '{a.Value}'.");
                    break;
                case ShowActionKind.CountdownLabel:
                    if (string.IsNullOrWhiteSpace(a.Value)) Soft($"{where}: the label is empty — the countdown's words are cleared.");
                    break;
                case ShowActionKind.PatternKind:
                    if (ActionSpec.ParsePatternKind(a.Value) is null) Hard($"{where}: '{a.Value}' is not a kind of picture — one of {string.Join(", ", Enum.GetNames<PatternKind>())}.");
                    else hasContent = true;
                    break;
                case ShowActionKind.WebOpen:
                    if (string.IsNullOrWhiteSpace(a.Value)) Hard($"{where}: which address? A web page to open — https://… or a local HTML file.");
                    // A held address this machine's book cannot open is refused at GO: worth a look before then, not a
                    // refusal now — the address may be pasted here (and kept) before the cue is reached.
                    else if (ctx.ResolveHeld is { } resolveHeld && WindowAddresses.IsHeld(a.Value) && resolveHeld(a.Value) is { Resolved: false } nowhere)
                    {
                        Soft($"{where}: {WindowAddresses.HostOf(a.Value)}'s private address does not open on this machine — {nowhere.Why}.");
                    }
                    break;
                case ShowActionKind.LogoOn:
                case ShowActionKind.LogoToggle:
                    if (state.Brand.LogoPath.Length == 0) Soft($"{where}: no logo file is set (Branding page) — the logo overlay has nothing to show.");
                    break;
            }
        }

        if (hasVideoTakeover && hasContent)
        {
            Hard("A video VOG or stinger takes every screen — it cannot share a cue with a look, part, screen or canvas change.");
        }
        if (hasVideoTakeover && hasBlackoutOn)
        {
            Hard("A video VOG or stinger lifts blackout — it cannot share a cue with Blackout on.");
        }
    }

    private static void SoftLookChecks(ShowState state, LookConfig look, CueValidationContext ctx, Action<string> soft, string where)
    {
        LookData? data;
        try
        {
            data = JsonUtil.Deserialize<LookData>(look.Json);
        }
        catch
        {
            data = null;
        }
        if (data is null) return;
        if (data.CustomScreens is null)
        {
            soft($"{where}: look '{look.Name}' was saved before looks recorded which screens show their own pattern — re-save it.");
        }
        // Music on a look is never Hard: the picture must land whatever the music does.
        if (SpotifyLibrary.StartsMusic(look))
        {
            if (SpotifyLibrary.Find(state, look.MusicItemId) is null)
            {
                soft($"{where}: look '{look.Name}' starts break music that is no longer in the library — the look still applies; the music step is skipped.");
            }
            else if (!state.Spotify.Enabled)
            {
                soft($"{where}: look '{look.Name}' starts break music, but break music is off (Audio page) — the look still applies.");
            }
        }
        foreach (var pattern in Patterns(data))
        {
            if (pattern.Kind != PatternKind.Media) continue;
            var path = pattern.Media.Source switch
            {
                MediaSource.Image => pattern.Media.ImagePath,
                MediaSource.Video => pattern.Media.VideoPath,
                _ => "",
            };
            if (path.Length > 0 && !ctx.FileExists(path))
            {
                soft($"{where}: look '{look.Name}' uses a media file that is missing — {Path.GetFileName(path)} (a slate shows instead).");
            }
        }
        if (data.CustomScreens is { } custom)
        {
            foreach (var id in custom)
            {
                var placement = state.Output.Placements.FirstOrDefault(p => p.ScreenId == id);
                if (placement is { Planned: true })
                {
                    soft($"{where}: look '{look.Name}' targets planned screen '{Rig(placement)}' — adopt it at the venue.");
                }
            }
        }
    }

    private static IEnumerable<PatternConfig> Patterns(LookData data)
    {
        if (data.Pattern is not null) yield return data.Pattern;
        if (data.Independent is null) yield break;
        foreach (var a in data.Independent) yield return a.Pattern;
    }

    private static string Rig(ScreenPlacement p) => p.CustomLabel.Length > 0 ? p.CustomLabel : p.ScreenId;
}
