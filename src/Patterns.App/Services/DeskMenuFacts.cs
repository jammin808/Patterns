using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.Menus;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.Services;

/// <summary>
/// The facts a right-click menu is built from, read off the desk's services: what is open, what
/// is on air, what the show has to offer, and the state of the one thing the menu is for. The
/// desk's view models and the wire's MENU query both read them here, so a menu on the screen and
/// the same menu answered to a tablet never disagree.
/// </summary>
public static class DeskMenuFacts
{
    /// <summary>
    /// The page windows Stagewatch granted this desk as the menus offer them: each named by its name, or by <c>&lt;node&gt;/&lt;window&gt;</c>
    /// where that name finds windows of more than one Stagewatch, so a line from the menu names exactly one.
    /// </summary>
    private static IReadOnlyList<MenuWindow> MenuWindows(AppServices s)
    {
        var grants = s.StagewatchWindows.Grants;
        return s.StagewatchWindows.Rows().Where(r => r.How == StagewatchGrants.HowPage)
            .Select(r => new MenuWindow(r.Name, r.Ready, r.ReadyWhy, r.Shown, StagewatchGrants.Matches(grants, r.Name).Count == 1 ? "" : r.Sw + "/" + r.Window))
            .ToList();
    }

    /// <summary>The desk's facts every menu reads.</summary>
    public static DeskFacts Desk(AppServices s)
    {
        var state = s.State;
        var onAir = s.LookTally.OnAir();
        var usedBy = UsedBy(state);
        return new DeskFacts
        {
            SandboxOpen = s.Sandbox.Active,
            PrepMode = state.Mode == ShowMode.Prep,
            AssistantReady = s.Assistant.HasKey,
            StagewatchTrust = StagewatchLinkActions.MenuFact(s.Kernel.Stagewatch, s.Nodes.ShowApps),
            Stagewatch = StagewatchLinkActions.MenuStagewatch(s.Kernel.Stagewatch, state.Control.Stagewatch, s.Nodes.ShowApps),
            ShowApps = s.Nodes.ShowApps.Select(MenuShowApp.Of).ToList(),                    // round 97: the Eye's card reads the Nodes card's DEVICE entries
            AppLinks = s.Control.AppLinkList.Select(MenuAppLink.Of).ToList(),               // Show Bus 1.3 §13.16.5: the Eye's app link node reads its Nodes row's entries
            LookOnAirId = onAir?.Id ?? "",
            LookOnAirName = onAir?.Name ?? "",
            LookEdited = s.LookTally.AirEdited(),
            Looks = state.LooksAndCues.Looks.Select(l => new MenuLook(l.Id, l.Name, l.Hotkey, onAir?.Id == l.Id, s.Sandbox.Active && s.PreviewLookId == l.Id)
            {
                UsedBy = usedBy.TryGetValue(l.Id, out var cues) ? cues : Array.Empty<string>(),
            }).ToList(),
            Presets = s.Store.PresetNames().ToList(),
            Designs = Designs(state),
            People = People(state, s.Names.Standing),
            Media = Media(state),
            TransitionDefault = TransitionWords(state.Transition),
            PreviewSource = state.Pattern.Kind == PatternKind.Media ? state.Pattern.Media.Source.ToString() : "",
            NextTake = s.NextTake.Pending?.Words ?? "",
            NextTakeWire = s.NextTake.Pending?.WireWords ?? "",
            Stings = state.Stingers.Items.Where(i => i.Kind == StingerKind.Sting && i.Source == StingerSource.File).Select(i => new MenuSting(i.Id, i.DisplayName)).ToList(),
            // Round 73: the MIDI group's facts — the map, whether a press can come, what learn waits for.
            MidiBindings = s.MidiLearn.Bindings,
            HasMidiSurface = s.MidiLearn.HasSurface,
            MidiSurfaceOpen = s.MidiLearn.SurfaceOpen,
            MidiLearning = s.MidiLearn.Wire,
            Clip = s.VideoOnAir(),
            OtherClips = s.OtherVideosOnAir(),
            Windows = MenuWindows(s),
        };
    }

    /// <summary>
    /// Round 74: a page's facts for its menu — the rail and the hue from the desk's one table,
    /// whether the desk is on it and its settings column is there and open, and the things on it
    /// the desk's facts do not carry: the screens in the overview's order, the caller's cues with
    /// the standby and any hard problem, the playlist's tracks, the break-music entries, the games.
    /// </summary>
    public static PageFacts Page(AppServices s, string header)
    {
        var state = s.State;
        var page = DeskPages.Find(header);
        var nav = s.Navigator?.Facts();
        var onIt = nav is not null && (header == "Run" ? nav.Run : nav.Page == header && !nav.Run);
        var stack = CueStacks.Caller(state);
        var standbyId = s.CueStack.StandbyCue?.Id ?? "";
        var report = header == "Cues" ? CueValidator.Validate(state, stack, s.ValidationContext) : null;
        return new PageFacts(header)
        {
            Rail = page is null ? "" : DeskPages.FindRail(page.Rail)?.Label ?? page.Rail,
            Hue = page?.Hue ?? "",
            IsCurrent = onIt,
            HasSettings = header is "Cues" or "Screens" or "Lower thirds" or "Machine" or "Audio",   // round 73: the long pages keep their settings in the column
            SettingsOpen = onIt && nav is { SettingsOpen: true },
            Screens = header is "Screens" or "Multiview"
                ? Rig.OrderedLivePlacements(state, s.Screens.All).Select((x, i) =>
                {
                    var f = Screen(s, x.Placement.ScreenId);
                    var words = string.Join(" · ", new[] { f.OnAir ? "on air" : "", f.Own ? "its own picture" : "follows the programme", f.Locked ? "LOCKED" : "", f.Armed ? "" : "not armed", f.RoleBadge }.Where(w => w.Length > 0));
                    return new MenuScreen((i + 1).ToString(CultureInfo.InvariantCulture), x.Placement.ScreenId, f.Title, words, f.OnAir);
                }).ToList()
                : Array.Empty<MenuScreen>(),
            Cues = header == "Cues"
                ? stack.Cues.Select(c => new MenuCue(c.Id, c.Number, c.Name, c.Id == standbyId, report is not null && report.Broken.TryGetValue(c.Id, out var why) ? why : "")).ToList()
                : Array.Empty<MenuCue>(),
            Tracks = header == "Audio" ? state.AudioPlayer.Items.Select(t => new MenuThing(t.Id, t.DisplayName)).ToList() : Array.Empty<MenuThing>(),
            Music = header == "Audio" ? state.Spotify.Items.Select(m => new MenuThing(m.Id, m.DisplayName)).ToList() : Array.Empty<MenuThing>(),
            Games = header == "Arcade" ? Patterns.Arcade.ArcadeEngine.Catalogue.Select(g => new MenuThing(g.Id, g.Title)).ToList() : Array.Empty<MenuThing>(),
        };
    }

    /// <summary>A node's facts: the show it mirrors, nothing of a desk's own (no preview, no presets folder, no assistant).</summary>
    public static DeskFacts Node(ShowState state)
    {
        var usedBy = UsedBy(state);
        return new DeskFacts
        {
            IsNode = true,
            Looks = state.LooksAndCues.Looks.Select(l => new MenuLook(l.Id, l.Name, l.Hotkey, false, false)
            {
                UsedBy = usedBy.TryGetValue(l.Id, out var cues) ? cues : Array.Empty<string>(),
            }).ToList(),
            Designs = Designs(state),
            People = People(state, Patterns.Core.LowerThirds.NameStanding.Level),   // a node reads no names
            Media = Media(state),
            TransitionDefault = TransitionWords(state.Transition),
        };
    }

    /// <summary>A tile of the wall by its target: a screen id or a canvas key; "" is the programme.</summary>
    public static ScreenFacts Screen(AppServices s, string targetId, bool monitored = true)
    {
        var state = s.State;
        if (targetId.Length == 0)
        {
            return new ScreenFacts
            {
                TargetId = "",
                Title = "PGM",
                OnAir = s.Outputs.IsLive && !state.Blackout,
                Armed = true,
                Enabled = true,
                Monitored = monitored,
                Collapsed = state.Desk.CollapsedTiles.Contains(""),
                ShowingKind = state.Pattern.Kind.ToString(),
            };
        }
        var screens = s.Screens.All;
        var isCanvas = ContentTargets.IsCanvasKey(targetId);
        var members = isCanvas ? ContentTargets.Members(targetId) : new[] { targetId };
        var placements = members.Select(id => state.Output.Placements.FirstOrDefault(p => p.ScreenId == id)).Where(p => p is not null).Select(p => p!).ToList();
        var first = placements.FirstOrDefault();
        var number = Number(s, targetId);
        var geo = Rig.Geometry(state, screens);
        var title = isCanvas ? CanvasTitle(s, targetId) : $"{number} · {geo.LabelFor(state, targetId)}";
        var oneRole = placements.Select(p => p.Role).Distinct().Count() == 1;
        return new ScreenFacts
        {
            TargetId = targetId,
            Number = number,
            Title = title,
            IsCanvas = isCanvas,
            OnAir = s.Outputs.IsLive && !state.Blackout && placements.Count > 0 && placements.All(p => p.Enabled) && !s.Bus.BlackTargets.Contains(targetId),
            Own = ContentTargets.UsesOwnPattern(state, targetId),
            Locked = ScreenRoles.IsLocked(state, targetId),
            Armed = s.Arming.IsArmed(targetId),
            Enabled = placements.Count > 0 && placements.All(p => p.Enabled),
            OffLook = s.LookTally.IsOffLook(targetId),
            Staged = s.Sandbox.IsStaged(targetId),
            IsMirror = !isCanvas && first is not null && first.MirrorOf.Length > 0 && ContentTargets.IsInRig(state, first.MirrorOf),
            Monitored = monitored,
            Collapsed = state.Desk.CollapsedTiles.Contains(targetId),
            RoleBadge = first is not null && oneRole ? ScreenRoles.Badge(first.Role) : "",
            // Round 67.7: the group — the role's word; a canvas whose screens differ is mixed; a repeater names its source.
            Group = first is not null && oneRole ? ScreenRoles.Word(first.Role) : "",
            GroupsMixed = placements.Count > 1 && !oneRole,
            MirrorSource = !isCanvas && first is { MirrorOf.Length: > 0 } && ContentTargets.IsInRig(state, first.MirrorOf) ? geo.LabelFor(state, first.MirrorOf) : "",
            ShowingKind = LookService.Shown(state, targetId).Kind.ToString(),
            // Round 69: the output the sound leaves by (one for the whole canvas, or none), what the sound is now, and the outputs to choose from.
            SoundOut = first is { AudioOutput.Length: > 0 } && placements.All(p => p.AudioOutput == first.AudioOutput) ? AudioRouting.DestinationLabel(state, first.AudioOutput) : "",
            SoundOutKey = first is { AudioOutput.Length: > 0 } && placements.All(p => p.AudioOutput == first.AudioOutput) ? first.AudioOutput : "",
            SoundSource = !isCanvas && first is not null ? AudioRouting.SourceOfScreenWords(s.AirState, first.ScreenId) : "",
            SoundChoices = AudioRouting.Destinations(state, s.AudioEndpoints.RenderNames).Select(d => (d.Key, d.Label)).ToList(),   // round 71: the catalogue's list — a menu opens without asking Windows
        };
    }

    /// <summary>The RUN monitor's facts (round 62): what it shows, the main screen, every canvas and screen of the rig in the wall's order.</summary>
    public static MonitorFacts Monitor(AppServices s)
    {
        var state = s.State;
        var screens = s.Screens.All;
        var ordered = Rig.OrderedLivePlacements(state, screens);
        var geo = Rig.Geometry(state, screens);
        var groups = Rig.CanvasGroups(state, screens);
        var grouped = groups.SelectMany(g => g).Select(p => p.ScreenId).ToHashSet(StringComparer.Ordinal);
        var choices = new List<MonitorChoice>();
        foreach (var members in groups)
        {
            var key = CanvasNameConfig.KeyFor(members.Select(m => m.ScreenId));
            choices.Add(new MonitorChoice(key, "", CanvasTitle(s, key)));
        }
        for (var i = 0; i < ordered.Count; i++)
        {
            var id = ordered[i].Placement.ScreenId;
            if (grouped.Contains(id)) continue;
            var n = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            choices.Add(new MonitorChoice(id, n, $"{n} · {geo.LabelFor(state, id)}"));
        }
        var main = MainTarget(s);
        return new MonitorFacts
        {
            Current = state.Desk.RunMonitor,
            MainTargetId = main ?? "",
            MainTitle = main is null ? "" : choices.FirstOrDefault(c => c.TargetId == main)?.Title ?? geo.LabelFor(state, main),
            Choices = choices,
        };
    }

    /// <summary>
    /// The main screen: the first screen of the rig whose role is Main, else the first screen —
    /// as the canvas it belongs to when it is joined into one, since the audience's picture is the
    /// whole wall. Null with no rig.
    /// </summary>
    public static string? MainTarget(AppServices s)
    {
        var state = s.State;
        var ordered = Rig.OrderedLivePlacements(state, s.Screens.All);
        if (ordered.Count == 0) return null;
        var main = ordered.FirstOrDefault(x => x.Placement.Role == ScreenRole.Main).Placement ?? ordered[0].Placement;
        foreach (var members in Rig.CanvasGroups(state, s.Screens.All))
        {
            if (members.Any(m => m.ScreenId == main.ScreenId)) return CanvasNameConfig.KeyFor(members.Select(m => m.ScreenId));
        }
        return main.ScreenId;
    }

    /// <summary>The monitor's word for STATE and the wire: OFF, PGM, MAIN, a screen's number, or a canvas key.</summary>
    public static string MonitorWord(AppServices s)
    {
        var current = s.State.Desk.RunMonitor;
        if (current.Equals("OFF", StringComparison.OrdinalIgnoreCase)) return "OFF";
        if (current.Equals("PGM", StringComparison.OrdinalIgnoreCase)) return "PGM";
        if (current.Length == 0) return "MAIN";
        var number = Number(s, current);
        return number.Length > 0 ? number : current;
    }

    /// <summary>The wire's number for a screen (overview order, 1-based); "" for a canvas or a screen not in the rig.</summary>
    public static string Number(AppServices s, string targetId)
    {
        if (targetId.Length == 0 || ContentTargets.IsCanvasKey(targetId)) return "";
        var ordered = Rig.OrderedLivePlacements(s.State, s.Screens.All);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Placement.ScreenId == targetId) return (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return "";
    }

    /// <summary>"A · Main wall" for a canvas key, as the wall titles it.</summary>
    public static string CanvasTitle(AppServices s, string key)
    {
        var groups = Rig.CanvasGroups(s.State, s.Screens.All);
        for (var i = 0; i < groups.Count; i++)
        {
            if (CanvasNameConfig.KeyFor(groups[i].Select(m => m.ScreenId)) != key) continue;
            var letter = ((char)('A' + i)).ToString();
            var stored = s.State.Output.CanvasNames.FirstOrDefault(c => c.MemberKey == key)?.Name;
            return $"{letter} · {(string.IsNullOrWhiteSpace(stored) ? $"Canvas {letter}" : stored)}";
        }
        return key;
    }

    /// <summary>A cue as its menu sees it.</summary>
    public static CueFacts Cue(ShowState state, RunCueConfig cue, bool standby, string problem, string summary)
    {
        var lookStep = CueMenuEdits.LookStep(cue);
        var look = lookStep is null ? null : LookService.Find(state, lookStep.Target);
        var lt = CueMenuEdits.LowerThird(cue);
        var design = lt is null ? null : state.LowerThirds.Find(lt.Value.DesignId);
        var overlays = new HashSet<ShowActionKind>();
        foreach (var o in CueMenuEdits.Overlays)
        {
            if (CueMenuEdits.HasStep(cue, o.On)) overlays.Add(o.On);
        }
        return new CueFacts
        {
            Id = cue.Id,
            Number = cue.Number,
            Name = cue.Name,
            Enabled = cue.Enabled,
            IsStandby = standby,
            Problem = problem,
            Summary = summary,
            LookId = look?.Id ?? lookStep?.Target ?? "",
            LookName = look?.Name ?? lookStep?.Target ?? "",
            Transition = lookStep?.Value ?? "",
            FollowSeconds = cue.FollowSeconds,
            Mark = cue.Mark,
            RequireConfirm = cue.RequireConfirm,
            Ready = cue.Ready,
            Overlays = overlays,
            CleanPicture = CueMenuEdits.HasStep(cue, ShowActionKind.OverlaysOff),
            LowerThirdDesignId = lt?.DesignId ?? "",
            LowerThirdName = design?.Name ?? lt?.DesignId ?? "",
            LowerThirdInAfter = lt?.InAfter ?? 0,
            LowerThirdOutAfter = lt?.OutAfter,
            IsClicker = CueStacks.Clicker(state).Cues.Contains(cue),
        };
    }

    /// <summary>One of the two layers of the picture being edited.</summary>
    public static LayerFacts Layer(PatternConfig picture, int index)
    {
        var layer = index == 2 ? picture.Layer2 : picture.Layer1;
        var words = layer.Source switch
        {
            LayerSource.Image => Path.GetFileName(layer.ImagePath),
            LayerSource.Video => Path.GetFileName(layer.VideoPath),
            LayerSource.NdiFeed => layer.NdiSourceName,
            LayerSource.Capture => layer.CaptureDevice,
            LayerSource.Screen => layer.TargetId,
            LayerSource.Web => WindowAddresses.PublicForm(layer.WebUrl),   // round 89: a menu names a private page in public, never its pass
            _ => "",
        };
        return new LayerFacts { Index = index, Enabled = layer.Enabled, Source = layer.Source, Words = words, Fit = layer.Fit };
    }

    /// <summary>An overlay or the countdown, on the preview and on the air.</summary>
    public static OverlayFacts Overlay(AppServices s, string kind)
    {
        var preview = PreviewEdits.Overlay(s.State, kind);
        var air = PreviewEdits.Overlay(s.AirState, kind);
        var countdown = kind == "countdown";
        return new OverlayFacts
        {
            Kind = kind,
            Label = PreviewEdits.OverlayLabel(kind),
            PreviewOn = preview?.IsOn() ?? false,
            AirOn = air?.IsOn() ?? false,
            Words = kind == "message" ? s.State.Overlays.Message.Text : countdown ? s.State.Countdown.Label : "",
            Anchor = preview?.Anchored?.Anchor,
            CountdownMinutes = s.State.Countdown.DurationMinutes,
            CountdownFollow = s.State.Countdown.FollowPlan,
        };
    }

    private static List<MenuDesign> Designs(ShowState state)
        => state.LowerThirds.Designs.Select(MenuDesign.Of).ToList();

    private static List<MenuPerson> People(ShowState state, Patterns.Core.LowerThirds.NameStanding names)
    {
        // the library is asked for a word only where a name is several people's: a menu opens over any number of people
        var called = state.LowerThirds.Entries.ToLookup(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        return state.LowerThirds.Entries.Select(e => MenuPerson.Of(e, names, called[e.Name.Trim()].Skip(1).Any() ? state.LowerThirds.WordFor(e) : null)).ToList();
    }

    private static List<MenuMedia> Media(ShowState state)
        => state.MediaLibrary.Select(m => new MenuMedia(m.Id, m.Name.Length > 0 ? m.Name : Path.GetFileName(m.Path), m.IsVideo)).ToList();

    /// <summary>The cues that recall each look, by number — "used by 02.010, 05.030".</summary>
    private static Dictionary<string, List<string>> UsedBy(ShowState state)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (_, cue, action) in CueStacks.AllActions(state))
        {
            if (action.Kind != ShowActionKind.ApplyLook) continue;
            var look = LookService.Find(state, action.Target);
            if (look is null) continue;
            if (!map.TryGetValue(look.Id, out var list)) map[look.Id] = list = new List<string>();
            if (!list.Contains(cue.Number)) list.Add(cue.Number);
        }
        return map;
    }

    private static string TransitionWords(TransitionConfig t)
        => !t.Enabled ? "cut" : $"{t.Kind.ToString().ToLowerInvariant()} · {t.DurationMs:0} ms";
}
