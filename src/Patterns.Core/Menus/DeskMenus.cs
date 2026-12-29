using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.Menus;

/// <summary>
/// The right-click menus of the desk, built from facts: a tile of the wall, the programme, the
/// PREVIEW pane, a cue, a look, a lower-third design, a person of the library, a layer, an
/// overlay, the countdown. One builder per thing, and the same three promises on every menu:
/// what changes a picture lands in the preview (EDIT SAFE opens; CUT or TAKE puts it up), what
/// cannot be chosen says why, and every entry the wire can say carries its line.
/// </summary>
public static class DeskMenus
{
    public const string PreviewNote = "Lands in the preview — the audience sees nothing until CUT or TAKE.";
    public const string LiveNote = "Changes the desk or the air now.";
    public const string StackNote = "Edits the running order, never the picture.";
    private const string NeedKey = "Save an Anthropic API key on the Assistant page first.";

    // ---- a tile: a screen, a canvas, or the programme ----------------------------------

    public static DeskMenu Screen(DeskFacts d, ScreenFacts s)
    {
        if (s.IsProgram) return Program(d, s);
        var target = s.TargetId;
        var n = s.WireTarget;
        string W(string words) => n.Length > 0 ? $"SCREEN {n} {words}" : "";
        var look = d.LookOnAirName;

        var preview = new List<MenuEntry>
        {
            new("stage.reset", d.HasLookOnAir ? $"Reset to '{look}' as the look had it" : "Reset to the look on air", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "The look's own picture for this screen, back on its PVW",
                Wire = W("PVW RESET"),
                Action = new ShowAction(ShowActionKind.ScreenStageReset, target),
                Because = !d.HasLookOnAir ? "No look is on air to reset to — the picture the room is watching was never a look."
                    : !s.OffLook ? $"It shows '{look}' exactly as the look asked." : "",
            },
            LookDrawer("stage.look", d, id => new ShowAction(ShowActionKind.ScreenStageLook, target, id), name => W($"PVW LOOK {name}"), "The look's picture for this screen, on its PVW"),
            PresetDrawer("stage.preset", d, name => new ShowAction(ShowActionKind.ScreenStagePreset, target, name), name => W($"PVW PRESET {name}")),
            KindDrawer("stage.kind", d, s.ShowingKind, word => new ShowAction(ShowActionKind.ScreenStagePattern, target, word), word => W($"PVW PATTERN {word}")),
            new("stage.program", "Follow the programme", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "Its own picture dropped on the PVW — TAKE makes it follow again",
                Wire = W("PVW PROGRAM"),
                Action = new ShowAction(ShowActionKind.ScreenStageProgram, target),
                Because = s.IsMirror ? "A repeater draws its source's picture and has none of its own." : !s.Own && !s.Staged ? "It follows the programme already." : "",
            },
            new("to.preview", "Its air picture into the preview (→ PVW)", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "To edit; the tile stays focused, so SEND stages it back here and a FOCUSED take puts it up",
                Wire = W("PVW"),
                Action = new ShowAction(ShowActionKind.ScreenToPreview, target),
            },
        };

        // Round 96: a window Stagewatch granted this desk, staged on the PVW — offered only while one is granted.
        if (d.Windows.Count > 0) preview.Insert(4, WindowDrawer("stage.window", d, name => new ShowAction(ShowActionKind.ScreenStageWindow, target, name), name => W($"PVW WINDOW {name}")));

        var tile = new List<MenuEntry>
        {
            new("tile.lock", s.Locked ? "Unlock — follow looks and cues again" : "Lock — keep its picture", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "Through looks, cues, TAKE ALL and stingers (a confidence or info screen); saved with the show",
                Wire = n.Length > 0 ? $"LOCK {n} {(s.Locked ? "OFF" : "ON")}" : "",
                Action = new ShowAction(s.Locked ? ShowActionKind.ScreenUnlock : ShowActionKind.ScreenLock, target),
                IsOn = s.Locked,
            },
            new("tile.arm", s.Armed ? "Armed for the next CUT / TAKE" : "Held through the next CUT / TAKE", MenuScope.Live, MenuTone.Tile)
            {
                Detail = s.Armed ? "Choose to hold it: it keeps the picture the audience sees" : "Choose to arm it: the next CUT / TAKE changes it",
                Edit = "tile.arm",
                IsOn = s.Armed,
                Because = s.Locked ? "A locked tile keeps its picture whatever is armed — unlock it first." : "",
            },
            GroupDrawer(s, target, W),
            SoundDrawer(s, target, W),
            new("tile.out", s.Enabled ? "Output on" : "Output off", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The screen's output window, live",
                Wire = W(s.Enabled ? "OFF" : "ON"),
                Action = new ShowAction(s.Enabled ? ShowActionKind.ScreenOff : ShowActionKind.ScreenOn, target),
                IsOn = s.Enabled,
            },
            new("tile.mon", "Draw its miniatures (MON)", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "Off saves GPU on a big rig; changes nothing on air",
                Edit = "tile.mon",
                IsOn = s.Monitored,
            },
            new("tile.collapse", s.Collapsed ? "Open the tile again" : "Collapse to its title bar", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The show remembers it",
                Edit = "tile.collapse",
            },
        };

        var go = new List<MenuEntry>
        {
            Go("go.screens", "Screens page — role, follows cues, mirror of", "Screens", target),
            Go("go.pattern", "Pattern page — the editors on this picture", "Pattern", target),
            Go("go.looks", "Looks page", "Looks"),
            Go("go.multiview", "Multiview page", "Multiview"),
        };
        // Round 73: a picture with a studio of its own (a fractal, particles, a reactive scene, media) has its editor one entry away.
        if (PictureEditors.StudioPage(s.ShowingKind) is { } studio)
        {
            go.Insert(2, Go("go.editor", $"{studio} page — this picture's own editor ({s.ShowingKind})", studio, target));
        }

        var state = s.OnAir ? "on air" : "not on air";
        var picture = s.IsMirror ? "a repeater of another target" : s.Own ? $"its own picture{(s.ShowingKind.Length > 0 ? $" ({s.ShowingKind})" : "")}" : "the programme";
        var offLook = s.OffLook && d.HasLookOnAir ? $" It has gone its own way since '{look}' was recalled." : "";
        var question = $"Screen {(n.Length > 0 ? n + " " : "")}'{s.Title}' is {state}, showing {picture}{(s.Locked ? ", locked" : "")}{(s.Staged ? ", with a picture staged on its PVW" : "")}.{offLook} The look on air is {(d.HasLookOnAir ? $"'{look}'" : "not a saved look")}. What would you check on this screen, and what would you put on it next?";

        var subtitle = string.Join(" · ", new[]
        {
            s.OnAir ? "ON AIR" : "off air",
            s.IsMirror ? "repeater" : s.Own ? "its own picture" : "follows the programme",
            s.Locked ? "LOCKED" : "",
            s.Staged ? "staged — CUT or TAKE puts it up" : "",
            s.OffLook && d.HasLookOnAir ? $"off the look '{look}'" : "",
            s.RoleBadge,
        }.Where(w => w.Length > 0));

        return WithMidi(d, new DeskMenu("screen", target, s.Title, subtitle, s.OffLook ? MenuTone.Warn : s.OnAir ? MenuTone.Live : MenuTone.Plain, new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, preview) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, ScreenTakeEntries(d, s, target, W).Append(NextTransitionDrawer(d)).Concat(d.Windows.Count > 0 ? new[] { LiveWindowDrawer(d, s, target, W) } : Array.Empty<MenuEntry>()).ToList()) { Note = "This screen alone: it becomes its own picture (OWN lights up) and every other screen stays." },
            new MenuGroup("THIS TILE", MenuTone.Tile, tile) { Note = "The tile's own switches — live, as its buttons are." },
            new MenuGroup("GO TO", MenuTone.Go, go),
            new MenuGroup("ASK", MenuTone.Ask, new[] { Ask("ask.screen", "Ask the assistant about this screen", question, d) }),
        }));
    }

    /// <summary>The PGM tile and the PROGRAM strip: what is on air, what the preview can take from it, TAKE and CUT.</summary>
    public static DeskMenu Program(DeskFacts d, ScreenFacts? s = null)
    {
        var look = d.LookOnAirName;
        var subtitle = d.HasLookOnAir ? $"On air: '{look}'{(d.LookEdited ? " — changed since it was recalled" : "")}" : "On air: a picture nobody saved as a look";
        var question = $"What is on air is {(d.HasLookOnAir ? $"the look '{look}'{(d.LookEdited ? ", changed since it was recalled" : "")}" : "a picture that is not a saved look")}. {(d.SandboxOpen ? "EDIT SAFE is open, so the preview holds an edit waiting for a TAKE." : "EDIT SAFE is off, so edits go straight to the screens.")} What would you check before the next TAKE?";
        return WithMidi(d, new DeskMenu("program", "", s?.Title ?? "PGM · the programme", subtitle, MenuTone.Live, new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, ProgramPreview(d)) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, TakeEntries(d).Append(NextTransitionDrawer(d)).ToList()) { Note = "The operator's own press — the same as the TAKE and CUT keys." },
            new MenuGroup("THIS TILE", MenuTone.Tile, new[]
            {
                new MenuEntry("tile.mon", "Draw its miniatures (MON)", MenuScope.Live, MenuTone.Tile) { Detail = "Off saves GPU on a big rig; changes nothing on air", Edit = "tile.mon", IsOn = s?.Monitored ?? true },
                new MenuEntry("tile.collapse", s?.Collapsed == true ? "Open the tile again" : "Collapse to its title bar", MenuScope.Live, MenuTone.Tile) { Detail = "The show remembers it", Edit = "tile.collapse" },
            }),
            new MenuGroup("GO TO", MenuTone.Go, new[]
            {
                Go("go.pattern", "Pattern page — the editors", "Pattern"),
                Go("go.looks", "Looks page", "Looks"),
                Go("go.layers", "Layers page", "Layers"),
                Go("go.overlays", "Overlays page", "Overlays"),
            }),
            new MenuGroup("ASK", MenuTone.Ask, new[] { Ask("ask.program", "Ask the assistant what is on air and what is waiting", question, d) }),
        }));
    }

    /// <summary>The PREVIEW strip: the picture being built, EDIT SAFE, and what the next TAKE puts up.</summary>
    public static DeskMenu Preview(DeskFacts d)
    {
        var entries = new List<MenuEntry>(ProgramPreview(d))
        {
            new(d.SandboxOpen ? "preview.discard" : "preview.open", d.SandboxOpen ? "Discard the preview — back to what is on air" : "Open EDIT SAFE", MenuScope.Live, MenuTone.Preview)
            {
                Detail = d.SandboxOpen ? "The outputs never notice; the edit is gone" : "Edits build here without going live until CUT or TAKE",
                Edit = d.SandboxOpen ? "preview.discard" : "preview.open",
            },
        };
        var question = d.SandboxOpen
            ? $"EDIT SAFE is open and the preview holds an edit; the look on air is {(d.HasLookOnAir ? $"'{d.LookOnAirName}'" : "not a saved look")}. What should I check in the preview before I TAKE?"
            : "EDIT SAFE is off, so every edit goes straight to the screens. When should I open it, and what does a safe workflow look like from here?";
        return WithMidi(d, new DeskMenu("preview", "", "PREVIEW", d.SandboxOpen ? "EDIT SAFE — edits stay here until CUT or TAKE" : "LIVE — every edit goes straight to the screens", MenuTone.Preview, new[]
        {
            SourceGroup(d),
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, entries) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, TakeEntries(d).Append(NextTransitionDrawer(d)).ToList()) { Note = "The operator's own press — the same as the TAKE and CUT keys." },
            new MenuGroup("GO TO", MenuTone.Go, new[]
            {
                Go("go.pattern", "Pattern page — the editors", "Pattern"),
                Go("go.looks", "Looks page — save this as a look", "Looks"),
                Go("go.layers", "Layers page", "Layers"),
                Go("go.overlays", "Overlays page", "Overlays"),
                Go("go.lowerthirds", "Lower thirds page", "Lower thirds"),
            }),
            new MenuGroup("ASK", MenuTone.Ask, new[] { Ask("ask.preview", "Ask the assistant about the preview", question, d) }),
        }));
    }

    /// <summary>
    /// SOURCE (round 63): what the preview's picture is — a still, a clip, the playlist, a feed, a
    /// capture device, a web page, a deck, the arcade — and a still or clip of the library straight
    /// in. A right-click on the picture itself asked for it; the Pattern drawer beside it changes the
    /// kind of picture, this one changes what a media picture shows.
    /// </summary>
    private static MenuGroup SourceGroup(DeskFacts d)
    {
        var current = Enum.TryParse<MediaSource>(d.PreviewSource, true, out var now) ? now : (MediaSource?)null;
        var sources = Enum.GetValues<MediaSource>().Select(s => new MenuEntry($"media.source:{s}", Capital(PreviewEdits.MediaSourceWords(s)), MenuScope.Preview, MenuTone.Preview)
        {
            Edit = $"media.source:{s}",
            IsOn = current == s,
        }).ToList();
        var media = d.Media.Select(m => new MenuEntry($"media.pick:{m.Id}", m.Name, MenuScope.Preview, MenuTone.Preview)
        {
            Detail = m.IsVideo ? "a clip" : "a still",
            Edit = $"media.pick:{m.Id}",
        }).ToList();
        return new MenuGroup("SOURCE", MenuTone.Preview, new[]
        {
            new MenuEntry("media.source", current is { } c ? $"Media source — {PreviewEdits.MediaSourceWords(c)}" : "Media source", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "What the picture shows: a still, a clip, the playlist, an NDI feed, a capture device, a web page, a deck, the arcade",
                Children = sources,
            },
            new MenuEntry("media.pick", "Pick from the library", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "A still or a clip of the media library, full frame",
                Children = media,
                Because = d.Media.Count == 0 ? "The library is empty — add pictures on the Media page." : "",
            },
        }) { Note = "The picture becomes a media picture with that source; its settings are on the Media page." };
    }

    private static List<MenuEntry> ProgramPreview(DeskFacts d)
    {
        var look = d.LookOnAirName;
        return new List<MenuEntry>
        {
            new("stage.reset", d.HasLookOnAir ? $"Reset the preview to '{look}'" : "Reset the preview to the look on air", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "The whole look as it was saved — pattern, overlays, every screen — back into the preview",
                Wire = "PVW RESET",
                Action = new ShowAction(ShowActionKind.ScreenStageReset, ""),
                Because = !d.HasLookOnAir ? "No look is on air to reset to — the picture the room is watching was never a look." : "",
            },
            LookDrawer("stage.look", d, id => new ShowAction(ShowActionKind.ApplyLookToPreview, id), name => $"PVW LOOK {name}", "The whole look into the preview"),
            PresetDrawer("stage.preset", d, name => new ShowAction(ShowActionKind.ScreenStagePreset, "", name), name => $"PVW PRESET {name}"),
            KindDrawer("stage.kind", d, "", word => new ShowAction(ShowActionKind.ScreenStagePattern, "", word), word => $"PVW PATTERN {word}"),
            new("to.preview", "What is on air into the preview (→ PVW)", MenuScope.Preview, MenuTone.Preview)
            {
                Detail = "The programme the room is watching, into the preview to change and take again",
                Wire = "PVW",
                Action = new ShowAction(ShowActionKind.ScreenToPreview, ""),
            },
        };
    }

    /// <summary>
    /// The tile's own CUT and TAKE (round 63): what its PVW shows — its own picture while it is OWN, else
    /// the programme's preview (round 81) — to this one screen, as its own picture: OWN lights up on it,
    /// the programme and every other screen stay. Live, because they are the operator's press on the
    /// tile, exactly as the wall's keys are. A settled OWN tile has nothing new to put up, and the entry
    /// says so before the press: SEND copies the programme's preview onto its PVW.
    /// </summary>
    private static List<MenuEntry> ScreenTakeEntries(DeskFacts d, ScreenFacts s, string target, Func<string, string> w)
    {
        var because = s.IsMirror ? "A repeater draws its source's picture and has none of its own."
            : !d.SandboxOpen ? "EDIT SAFE is off — the preview is the air; there is nothing to take."
            : s.Own && !s.Staged ? "It already shows its own picture — SEND the programme's preview to its PVW, or select the tile and edit it." : "";
        return new List<MenuEntry>
        {
            new("screen.take", "TAKE — what its PVW shows to this screen alone, with the transition", MenuScope.Live, MenuTone.Live)
            {
                Detail = "Its own picture while it is OWN, else the programme's preview; it becomes the screen's own (OWN lights up) and every other screen stays",
                Wire = w("TAKE"),
                Action = new ShowAction(ShowActionKind.ScreenTake, target),
                Because = because,
            },
            new("screen.cut", "CUT — the same, instantly", MenuScope.Live, MenuTone.Live)
            {
                Wire = w("CUT"),
                Action = new ShowAction(ShowActionKind.ScreenCut, target),
                Because = because,
            },
        };
    }

    /// <summary>
    /// THIS TILE → Group (round 67.7): the group the screen is in — its role — with the others to choose.
    /// Main follows looks, cues and TAKE; Confidence and Info keep their own picture (the choice locks the
    /// tile, as the Screens page does); Repeater draws another target's picture and needs a source chosen
    /// on the Screens page. A canvas sets every screen in it. The lettered canvas (GROUP A) is geometry —
    /// read in the tile's title, never chosen here. The same verb as SCREEN n ROLE / GROUP on the wire.
    /// </summary>
    /// <summary>
    /// Round 69: the output the screen's sound leaves by — the route itself follows the picture (the programme's
    /// sound while it shows the programme, its own picture's while it shows one of its own, the repeated screen's
    /// while it repeats), so the drawer names the wire once. The same verb as the Screens page's Sound out.
    /// </summary>
    private static MenuEntry SoundDrawer(ScreenFacts s, string target, Func<string, string> W)
    {
        MenuEntry Choice(string key, string label, string detail) => new($"tile.sound:{(key.Length == 0 ? "off" : key)}", label, MenuScope.Live, MenuTone.Tile)
        {
            Detail = detail,
            Wire = W($"AUDIO {(key.Length == 0 ? "OFF" : label)}"),
            Action = new ShowAction(ShowActionKind.ScreenAudio, target, key.Length == 0 ? "OFF" : key),
            IsOn = s.SoundOutKey.Equals(key, StringComparison.OrdinalIgnoreCase),
        };
        var children = new List<MenuEntry>
        {
            Choice("", "None — the Audio page's rows alone", "No output of its own: the picture's sound leaves only where a row of the matrix puts it"),
        };
        var carries = s.IsCanvas ? "Every screen of the canvas sends its sound here" : $"Carries {(s.SoundSource.Length > 0 ? s.SoundSource : "what the screen shows")}, moving with every take";
        foreach (var (key, label) in s.SoundChoices) children.Add(Choice(key, label, carries));
        return new MenuEntry("tile.sound", $"Sound out — {(s.SoundOut.Length > 0 ? s.SoundOut : "none")}", MenuScope.Live, MenuTone.Tile)
        {
            Detail = s.SoundOut.Length > 0
                ? $"The sound follows the picture: {(s.SoundSource.Length > 0 ? s.SoundSource : "what each screen shows")} → {s.SoundOut}"
                : "The output this screen's sound leaves by; the route follows the picture — the programme, its own picture, the screen it repeats",
            Children = children,
        };
    }

    private static MenuEntry GroupDrawer(ScreenFacts s, string target, Func<string, string> W)
    {
        var current = s.Group;
        MenuEntry Choice(string word, string text, string detail, string because = "") => new($"tile.group:{word}", text, MenuScope.Live, MenuTone.Tile)
        {
            Detail = detail,
            Wire = W($"GROUP {word}"),
            Action = new ShowAction(ShowActionKind.ScreenRole, target, word),
            IsOn = !s.GroupsMixed && current.Equals(word, StringComparison.OrdinalIgnoreCase),
            Because = because,
        };
        var name = s.GroupsMixed ? "mixed — its screens differ" : ScreenRoles.Parse(current) is { } role ? role.ToString() : "not set";
        var repeater = s.IsCanvas ? "A canvas cannot repeat — make one screen a repeater on the Screens page."
            : s.MirrorSource.Length == 0 && !current.Equals("repeater", StringComparison.OrdinalIgnoreCase) ? "Choose the screen it repeats on the Screens page first (Mirror of) — a repeater needs a source."
            : "";
        return new MenuEntry("tile.group", $"Group — {name}", MenuScope.Live, MenuTone.Tile)
        {
            Detail = s.IsCanvas ? "What these screens are for — the choice sets every screen of the canvas" : "What the screen is for — Main follows the programme; Confidence and Info keep their own picture",
            Children = new[]
            {
                Choice("main", "Main — the audience's picture", "Follows looks, cues and TAKE; the tile unlocks"),
                Choice("confidence", "Confidence — a stage monitor", "Its own picture, left alone by looks and cues; the tile locks"),
                Choice("info", "Info — a foyer or info screen", "Its own picture, left alone by looks and cues; the tile locks"),
                Choice("repeater", "Repeater — a copy of another screen", s.MirrorSource.Length > 0 ? $"Repeats {s.MirrorSource}" : "Draws another target's picture", repeater),
            },
        };
    }

    /// <summary>
    /// NEXT TRANSITION (round 67.6): what the next TAKE alone arrives by — a kind, a rate, a video sting
    /// of the library, or the show's own again. One shot: the show's transition never moves. The same
    /// drawer on every TAKE the desk has — the wall's, a tile's, the PGM and PREVIEW strips' — and TAKE NEXT on the wire.
    /// </summary>
    private static MenuEntry NextTransitionDrawer(DeskFacts d)
    {
        // The pending wire words split into the kind ("wipe left", "cut", "STING Whoosh") and the rate ("800"):
        // a kind row is on when the kind matches whatever the rate, a rate row when the rate matches whatever the kind.
        var current = d.NextTakeWire;
        var isSting = current.StartsWith("STING", StringComparison.OrdinalIgnoreCase);
        var tokens = current.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var currentKind = isSting ? current : string.Join(' ', tokens.Where(t => !t.All(char.IsDigit)));
        var currentRate = isSting ? "" : tokens.FirstOrDefault(t => t.All(char.IsDigit)) ?? "";
        bool KindOn(string words) => currentKind.Length > 0 && words.Equals(currentKind, StringComparison.OrdinalIgnoreCase);
        bool RateOn(int ms) => currentRate == ms.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MenuEntry Choice(string id, string text, string words, string detail = "", bool on = false) => new($"take.next:{id}", text, MenuScope.Live, MenuTone.Live)
        {
            Detail = detail,
            Wire = "TAKE NEXT " + words,
            Action = new ShowAction(ShowActionKind.NextTransition, "", words),
            IsOn = on,
        };
        // A rate keeps the kind that is on — "wipe left" pending and 0.5 s pressed is "wipe left 500", never a bare rate.
        var rateKind = !isSting && !currentKind.Equals("cut", StringComparison.OrdinalIgnoreCase) ? currentKind : "";
        string Rate(int ms) => (rateKind.Length > 0 ? rateKind + " " : "") + ms.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MenuEntry Kind(string id, string text, string words, string detail = "") => Choice(id, text, words, detail, KindOn(words));
        var children = new List<MenuEntry>
        {
            Choice("default", "The show's own transition", "CLEAR", $"As set on the Screens page — {d.TransitionDefault}", on: current.Length == 0),
            Kind("dissolve", "Dissolve", "dissolve", "A crossfade at the show's rate"),
            Kind("dip", "Dip", "dip", "Through the dip colour"),
            Kind("wipe", "Wipe", "wipe", "The show's direction"),
            Kind("wipe-left", "Wipe left", "wipe left"),
            Kind("wipe-right", "Wipe right", "wipe right"),
            Kind("push", "Push", "push", "The new picture pushes the old one off"),
            Kind("brand", "Brand stinger", "brand", "The brand kit sweeps over the cut, the logo at its peak"),
            Kind("reactive", "Reactive", "reactive", "The show's reactive scene wipes"),
            Kind("cut", "Cut", "cut", "No transition — the TAKE key cuts this once"),
            Choice("rate-200", "0.2 s", Rate(200), "The rate for the next take alone", RateOn(200)),
            Choice("rate-500", "0.5 s", Rate(500), on: RateOn(500)),
            Choice("rate-1000", "1 s", Rate(1000), on: RateOn(1000)),
            Choice("rate-2000", "2 s", Rate(2000), on: RateOn(2000)),
        };
        foreach (var sting in d.Stings)
        {
            var words = $"STING {sting.Name}";
            children.Add(Choice($"sting:{sting.Id}", $"Sting — {sting.Name}", words, "The clip covers the screens and the preview lands when it ends", KindOn(words)));
        }
        return new MenuEntry("take.next", d.NextTake.Length > 0 ? $"Next take — {d.NextTake} (one shot)" : "Next take — the show's transition", MenuScope.Live, MenuTone.Live)
        {
            Detail = "How the next TAKE alone arrives; the show's transition on the Screens page never moves",
            Children = children,
        };
    }

    private static List<MenuEntry> TakeEntries(DeskFacts d) => new()
    {
        new("take", "TAKE — the preview to every armed screen, with the transition", MenuScope.Live, MenuTone.Live)
        {
            Action = new ShowAction(ShowActionKind.Take),
            Because = !d.SandboxOpen ? "EDIT SAFE is off — the preview is the air; there is nothing to take." : "",
        },
        new("cut", "CUT — the same, instantly", MenuScope.Live, MenuTone.Live)
        {
            Action = new ShowAction(ShowActionKind.Cut),
            Because = !d.SandboxOpen ? "EDIT SAFE is off — the preview is the air; there is nothing to cut." : "",
        },
    };

    // ---- a cue ------------------------------------------------------------------------

    public static DeskMenu Cue(DeskFacts d, CueFacts c)
    {
        var who = $"{c.Number} · {c.Name}";
        var run = new List<MenuEntry>
        {
            new("cue.standby", "Standby here", MenuScope.Live, MenuTone.Plain)
            {
                Detail = "Changes nothing on air — the next GO fires it",
                Wire = $"CUE STANDBY {c.Number}",
                Edit = "cue.standby",
                Because = c.IsStandby ? "It is on standby now." : c.IsClicker ? "The clicker list has no standby — NEXT and PREV step it." : "",
            },
            new("cue.go", "GO this cue now", MenuScope.Live, MenuTone.Live)
            {
                Detail = "Fires it wherever the standby is",
                Edit = "cue.go",
                Because = c.IsBroken ? c.Problem : !c.Enabled ? "It is skipped — put it back in the run first." : "",
            },
            new("cue.note", "Note…", MenuScope.Live, MenuTone.Plain) { Detail = "The caller's in-show note, typed on the row and saved with the show", Edit = "cue.note" },
            new("cue.skip", c.Enabled ? "Skip this cue" : "Back in the run", MenuScope.Stack, MenuTone.Stack) { Detail = c.Enabled ? "GO passes over it" : "GO fires it again", Edit = "cue.skip", IsOn = !c.Enabled },
        };

        var lookChildren = d.Looks.Select(l => new MenuEntry($"cue.look:{l.Id}", l.Name, MenuScope.Stack, MenuTone.Stack)
        {
            Detail = Join(l.Hotkey > 0 ? $"F{l.Hotkey}" : "", l.OnAir ? "on air" : ""),
            Edit = $"cue.look:{l.Id}",
            IsOn = l.Id == c.LookId,
        }).ToList();

        var transitionChildren = CueMenuEdits.Transitions.Select(t => new MenuEntry($"cue.transition:{t.Words}", t.Label, MenuScope.Stack, MenuTone.Stack)
        {
            Detail = t.Words.Length == 0 ? (d.TransitionDefault.Length > 0 ? d.TransitionDefault : "As the Looks page sets it") : "",
            Edit = $"cue.transition:{t.Words}",
            IsOn = string.Equals(t.Words, c.Transition, StringComparison.OrdinalIgnoreCase),
        }).ToList();

        var overlayChildren = CueMenuEdits.Overlays.Select(o => new MenuEntry($"cue.overlay:{o.On}", o.Label, MenuScope.Stack, MenuTone.Stack)
        {
            Detail = c.Overlays.Contains(o.On) ? "In with the GO — choose to take it out of the cue" : "Choose to bring it in with the GO",
            Edit = $"cue.overlay:{o.On}",
            IsOn = c.Overlays.Contains(o.On),
        }).ToList();
        overlayChildren.Add(new MenuEntry("cue.clean", "Clean picture — every overlay off", MenuScope.Stack, MenuTone.Stack)
        {
            Detail = "The clock, the message, the countdown, the logo, the PiP and the weather all off with the GO",
            Edit = "cue.clean",
            IsOn = c.CleanPicture,
        });

        var design = d.Designs.FirstOrDefault(x => x.Id == c.LowerThirdDesignId) ?? d.Designs.FirstOrDefault(x => x.IsDefault) ?? (d.Designs.Count > 0 ? d.Designs[0] : null);
        var timingChildren = new List<MenuEntry>();
        if (design is not null)
        {
            foreach (var t in CueMenuEdits.LowerThirdTimings)
            {
                var outWord = t.Out is { } o ? o.ToString("0.#", CultureInfo.InvariantCulture) : "-";
                timingChildren.Add(new MenuEntry($"cue.lt:{design.Id}:{t.In.ToString("0.#", CultureInfo.InvariantCulture)}:{outWord}", t.Label, MenuScope.Stack, MenuTone.Stack)
                {
                    Detail = $"with '{design.Name}'{(design.IsDefault ? " (the default)" : "")}",
                    Edit = $"cue.lt:{design.Id}:{t.In.ToString("0.#", CultureInfo.InvariantCulture)}:{outWord}",
                    IsOn = c.HasLowerThird && c.LowerThirdDesignId == design.Id && Math.Abs(c.LowerThirdInAfter - t.In) < 0.01 && Same(c.LowerThirdOutAfter, t.Out),
                });
            }
            timingChildren.Add(new MenuEntry("cue.lt.remove", "No lower third in this cue", MenuScope.Stack, MenuTone.Stack)
            {
                Edit = "cue.lt.remove",
                Because = c.HasLowerThird ? "" : "It brings no lower third.",
            });
        }
        var designChildren = d.Designs.Select(x => new MenuEntry($"cue.lt.design:{x.Id}", (x.IsDefault ? "★ " : "") + x.Name, MenuScope.Stack, MenuTone.Stack)
        {
            Edit = $"cue.lt.design:{x.Id}",
            IsOn = x.Id == c.LowerThirdDesignId,
        }).ToList();

        var followChildren = CueMenuEdits.Follows.Select(f => new MenuEntry($"cue.follow:{(f.Seconds is { } s ? s.ToString(CultureInfo.InvariantCulture) : "-")}", f.Label, MenuScope.Stack, MenuTone.Stack)
        {
            Edit = $"cue.follow:{(f.Seconds is { } s2 ? s2.ToString(CultureInfo.InvariantCulture) : "-")}",
            IsOn = f.Seconds == c.FollowSeconds,
        }).ToList();

        var markChildren = Enum.GetValues<CueMark>().Select(m => new MenuEntry($"cue.mark:{m}", m == CueMark.None ? "Nothing" : m.ToString(), MenuScope.Stack, MenuTone.Stack)
        {
            Detail = m == CueMark.None ? "" : "The estimates count down to it",
            Edit = $"cue.mark:{m}",
            IsOn = m == c.Mark,
        }).ToList();

        var stack = new List<MenuEntry>
        {
            new("cue.look", c.HasLook ? $"Look — '{c.LookName}'" : "Look — none yet", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "Which look the cue recalls",
                Children = lookChildren,
                Because = d.Looks.Count == 0 ? "No looks yet — save one on the Looks page." : "",
            },
            new("cue.transition", $"Transition in — {TransitionLabel(c.Transition)}", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "How the look comes in when the cue fires",
                Children = transitionChildren,
                Because = c.HasLook ? "" : "Give the cue a look first — a transition belongs to its recall.",
            },
            new("cue.overlays", "Overlays", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = c.Overlays.Count > 0 ? $"Brings in: {string.Join(", ", CueMenuEdits.Overlays.Where(o => c.Overlays.Contains(o.On)).Select(o => o.Label.ToLowerInvariant()))}" : "What the cue brings in or takes out with the GO",
                Children = overlayChildren,
            },
            new("cue.lt", c.HasLowerThird ? $"Lower third — '{c.LowerThirdName}', {CueMenuEdits.TimingWords(c.LowerThirdInAfter, c.LowerThirdOutAfter)}" : "Lower third — none", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "When it comes in after the GO and when it goes",
                Children = timingChildren,
                Because = d.Designs.Count == 0 ? "No lower-third designs yet — make one on the Lower thirds page." : "",
            },
            new("cue.lt.design", "Lower third design", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = c.HasLowerThird ? $"'{c.LowerThirdName}' — choose another" : "Which design the cue brings in",
                Children = designChildren,
                Because = d.Designs.Count == 0 ? "No lower-third designs yet — make one on the Lower thirds page." : "",
            },
            new("cue.follow", $"Auto-follow — {FollowLabel(c.FollowSeconds)}", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "After this cue fires, the next GOes by itself",
                Children = followChildren,
                Because = c.IsClicker ? "The clicker list is the speaker's own: every step waits for the click." : "",
            },
            new("cue.mark", c.Mark == CueMark.None ? "Mark — nothing" : $"Mark — {c.Mark}", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "A break, lunch or the end: what the caller's estimates count down to",
                Children = markChildren,
            },
            new("cue.confirm", "Confirm twice", MenuScope.Stack, MenuTone.Stack) { Detail = "GO asks for a second press within a few seconds", Edit = "cue.confirm", IsOn = c.RequireConfirm },
            new("cue.ready", "Built (ready)", MenuScope.Stack, MenuTone.Stack) { Detail = "The visual operator's tick — not a gate", Edit = "cue.ready", IsOn = c.Ready },
        };

        var go = new List<MenuEntry>
        {
            Go("cue.edit", "Open in the cue editor", "Cues", c.Id),
            Go("go.looks", "Looks page", "Looks"),
            Go("go.lowerthirds", "Lower thirds page", "Lower thirds"),
        };

        var question = $"Cue {c.Number} '{c.Name}' does: {(c.Summary.Length > 0 ? c.Summary : "nothing yet")}.{(c.IsBroken ? $" It reads as broken: {c.Problem}." : "")}{(c.FollowSeconds is { } fs ? $" The next cue auto-follows {(fs == 0 ? "at once" : $"after {fs} s")}." : "")} Is anything missing for this moment of the show, and what would you add to it?";
        var subtitle = Join(c.IsStandby ? "STANDBY" : "", c.Enabled ? "" : "SKIPPED", c.IsBroken ? "BROKEN — " + c.Problem : c.Summary);
                // Round 74: the cue removed — from a deck's navigator or the wire; refused while the stack is armed.
        stack.Add(new MenuEntry("cue.delete", "Delete this cue", MenuScope.Stack, MenuTone.Warn)
        {
            Detail = "Out of the stack — its actions with it; standby moves on if it was here",
            Wire = $"CUE DELETE {c.Number}",
            Action = new ShowAction(ShowActionKind.CueDelete, "", c.Number),
        });
return WithMidi(d, new DeskMenu("cue", c.Id, who, subtitle, c.IsBroken ? MenuTone.Live : c.IsStandby ? MenuTone.Preview : MenuTone.Stack, new[]
        {
            new MenuGroup("RUN", MenuTone.Plain, run) { Note = "The row's own verbs." },
            new MenuGroup("THE CUE", MenuTone.Stack, stack) { Note = StackNote },
            new MenuGroup("GO TO", MenuTone.Go, go),
            new MenuGroup("ASK", MenuTone.Ask, new[] { Ask("ask.cue", "Ask the assistant about this cue", question, d) }),
        }));
    }

    // ---- a look -----------------------------------------------------------------------

    public static DeskMenu Look(DeskFacts d, MenuLook l)
    {
        var hotkeys = new List<MenuEntry> { new("look.hotkey:0", "No F-key", MenuScope.Stack, MenuTone.Stack) { Edit = "look.hotkey:0", IsOn = l.Hotkey == 0 } };
        for (var n = 1; n <= 12; n++)
        {
            var taken = d.Looks.FirstOrDefault(x => x.Hotkey == n && x.Id != l.Id);
            hotkeys.Add(new MenuEntry($"look.hotkey:{n}", $"F{n}", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = taken is not null ? $"now '{taken.Name}' — it moves here" : "",
                Edit = $"look.hotkey:{n}",
                IsOn = l.Hotkey == n,
            });
        }
        var groups = new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, new[]
            {
                new MenuEntry("look.preview", "Into the preview", MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "The whole look — pattern, overlays, every screen — for a sign-off; TAKE puts it up",
                    Wire = $"PVW LOOK {l.Name}",
                    Action = new ShowAction(ShowActionKind.ApplyLookToPreview, l.Id),
                    IsOn = l.InPreview,
                },
            }) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, new[]
            {
                new MenuEntry("look.air", "On air now — with the transition", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "What its button and its F-key do",
                    Wire = $"LOOK {l.Name}",
                    Action = new ShowAction(ShowActionKind.ApplyLook, l.Id),
                    IsOn = l.OnAir,
                    Because = d.PrepMode ? "PREP mode — the show is not live; looks land in the preview." : "",
                },
                new MenuEntry("look.cut", "On air now — cut", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "No transition, whatever the show's setting",
                    Action = new ShowAction(ShowActionKind.ApplyLook, l.Id, "cut"),
                    Because = d.PrepMode ? "PREP mode — the show is not live; looks land in the preview." : "",
                },
            }) { Note = LiveNote },
            new MenuGroup("THE LOOK", MenuTone.Stack, new[]
            {
                new MenuEntry("look.update", "Update it from the preview", MenuScope.Stack, MenuTone.Stack)
                {
                    Detail = "The picture in the preview becomes this look; the cues that recall it follow",
                    Edit = "look.update",
                    Because = d.SandboxOpen ? "" : "Open EDIT SAFE and build the picture first.",
                },
                new MenuEntry("look.hotkey", l.Hotkey > 0 ? $"F-key — F{l.Hotkey}" : "F-key — none", MenuScope.Stack, MenuTone.Stack) { Detail = "The key that puts it on air", Children = hotkeys },
                // Round 74: the look removed — from a deck's navigator or the wire; a look a cue recalls stays.
                new MenuEntry("look.delete", "Delete this look", MenuScope.Stack, MenuTone.Warn)
                {
                    Detail = "Out of the show file",
                    Wire = $"LOOK DELETE {l.Name}",
                    Action = new ShowAction(ShowActionKind.LookDelete, "", l.Name),
                    Because = l.UsedBy.Count > 0 ? $"Cues {string.Join(", ", l.UsedBy)} recall it — change those first." : "",
                },
            }) { Note = "Edits the look in the show file." },
            new MenuGroup("GO TO", MenuTone.Go, new[] { Go("go.looks", "Looks page", "Looks", l.Id), Go("go.cues", "Cues page", "Cues") }),
            new MenuGroup("ASK", MenuTone.Ask, new[]
            {
                Ask("ask.look", "Ask the assistant about this look", $"The look '{l.Name}' {(l.OnAir ? "is on air" : l.InPreview ? "is in the preview" : "is saved")}{(l.Hotkey > 0 ? $" on F{l.Hotkey}" : "")}{(l.UsedBy.Count > 0 ? $" and cues {string.Join(", ", l.UsedBy)} recall it" : " and no cue recalls it")}. What would you check about it, and where else could it be used?", d),
            }),
        };
        var subtitle = Join(l.OnAir ? "ON AIR" : "", l.InPreview ? "in the preview" : "", l.Hotkey > 0 ? $"F{l.Hotkey}" : "", l.UsedBy.Count > 0 ? $"used by {string.Join(", ", l.UsedBy)}" : "no cue recalls it");
        return WithMidi(d, new DeskMenu("look", l.Id, l.Name, subtitle, l.OnAir ? MenuTone.Live : l.InPreview ? MenuTone.Preview : MenuTone.Stack, groups));
    }

    // ---- a lower third, a person -----------------------------------------------------

    public static DeskMenu LowerThird(DeskFacts d, MenuDesign design)
    {
        List<MenuEntry> People(string prefix, Func<string, ShowAction> action, Func<string, string> wire) => d.People.Select(p => new MenuEntry($"{prefix}:{p.Id}", p.Name, MenuScope.Preview, MenuTone.Preview)
        {
            Detail = Join(p.Trouble, p.Summary),
            Action = action(p.Id),
            Wire = wire(p.Word),
        }).ToList();
        var groups = new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, new[]
            {
                new MenuEntry("lt.preview", "Into the preview for a sign-off", MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "The PREVIEW pane, the multiview's Preview tile and REVIEW show it; TAKE TO AIR puts it on",
                    Wire = $"LT PVW {design.Name}",
                    Action = new ShowAction(ShowActionKind.LowerThirdPreview, design.Id),
                    IsOn = design.InPreview,
                },
                new MenuEntry("lt.preview.with", "Into the preview with a person", MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "Filled from the library first — name, role, company, photo",
                    Children = People("lt.preview.with", id => new ShowAction(ShowActionKind.LowerThirdPreview, design.Id, id), word => $"LT PVW {design.Name} WITH {word}"),
                    Because = d.People.Count == 0 ? "The library is empty — add people on the Lower thirds page." : "",
                },
            }) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, new[]
            {
                new MenuEntry("lt.air", "On air now", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "What the chip does; again restarts its way in",
                    Wire = $"LT {design.Name}",
                    Action = new ShowAction(ShowActionKind.LowerThirdShow, design.Id),
                    IsOn = design.OnAir,
                },
                new MenuEntry("lt.air.with", "On air with a person", MenuScope.Live, MenuTone.Live)
                {
                    Children = People("lt.air.with", id => new ShowAction(ShowActionKind.LowerThirdShow, design.Id, id), word => $"LT {design.Name} WITH {word}").Select(e => e with { Scope = MenuScope.Live, Tone = MenuTone.Live }).ToList(),
                    Because = d.People.Count == 0 ? "The library is empty — add people on the Lower thirds page." : "",
                },
                new MenuEntry("lt.take", "Take the preview's lower third to air", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "It arrives the way it was designed to; the preview clears",
                    Wire = "LT TAKE",
                    Action = new ShowAction(ShowActionKind.LowerThirdTake),
                    Because = design.InPreview ? "" : "It is not in the preview.",
                },
                new MenuEntry("lt.update", "Update the copy on air", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "Every edit, the words too, without it leaving and arriving again",
                    Wire = "LT UPDATE",
                    Action = new ShowAction(ShowActionKind.LowerThirdUpdate),
                    Because = design.OnAir ? "" : "It is not on air.",
                },
                new MenuEntry("lt.off", "Off air", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "It leaves the way it was designed to",
                    Wire = "LT OFF",
                    Action = new ShowAction(ShowActionKind.LowerThirdHide),
                    Because = design.OnAir ? "" : "It is not on air.",
                },
            }) { Note = LiveNote },
            new MenuGroup("THE DESIGN", MenuTone.Stack, new[]
            {
                new MenuEntry("lt.default", "Make it the show's default ★", MenuScope.Stack, MenuTone.Stack)
                {
                    Detail = "PERSON on the wire and the library's chips use the default",
                    Edit = "lt.default",
                    Because = design.IsDefault ? "It is the default." : "",
                },
            }.Concat(ReleasesOf(d, design)).Concat(LayoutsOf(design)).ToList()) { Note = "Edits the show file." },
            new MenuGroup("GO TO", MenuTone.Go, new[] { Go("go.lowerthirds", "Lower thirds page — the designer", "Lower thirds", design.Id), Export("lt.export", design.Id, d) }),
            new MenuGroup("ASK", MenuTone.Ask, new[]
            {
                Ask("ask.lt", "Ask the assistant about this lower third", $"The lower third '{design.Name}' {(design.OnAir ? "is on air" : design.InPreview ? "is in the preview" : "is ready")}{(design.IsDefault ? " and is the show's default" : "")}. What would you check about it before it goes on, and who should it name?", d),
            }),
        };
        var subtitle = Join(design.OnAir ? "ON AIR" : "", design.InPreview ? "in the preview" : "", design.IsDefault ? "★ the default" : "",
            design.Shapes is { Count: > 0 } shapes ? $"layouts: {string.Join(", ", shapes.Select(LowerThirdShapes.Word).Prepend("wide"))}" : "");
        return WithMidi(d, new DeskMenu("lowerthird", design.Id, design.Name, subtitle, design.OnAir ? MenuTone.Live : design.InPreview ? MenuTone.Preview : MenuTone.Plain, groups));
    }

    /// <summary>The entry that puts another release of a title's package in its place; before the other title's id, the one that names it.</summary>
    public const string ReleaseEdit = "lt.release";

    /// <summary>The show's other titles of the package this one is of. One that was drawn here is of none, and has no such entry.</summary>
    private static IEnumerable<MenuEntry> ReleasesOf(DeskFacts d, MenuDesign design)
    {
        if (design.Origin is not { } mine) yield break;
        var titles = d.Designs.Where(x => x.Origin?.IsOfOnePackageWith(mine) == true).ToList();
        var called = titles.ConvertAll(x => (x.Origin!.Release, x.Name));
        var others = titles.Where(x => x.Id != design.Id).Select(x =>
        {
            var word = TitleOrigin.SwapWord(x.Id, x.Name, x.Origin!.Release, called);
            return new MenuEntry($"{ReleaseEdit}:{x.Id}", $"'{x.Name}', {x.Origin.Words()}", MenuScope.Stack, MenuTone.Stack)
            {
                Detail = "The two exchange their names and their places",
                Wire = $"LT SWAP {design.Name} WITH {word}",
                Action = new ShowAction(ShowActionKind.LowerThirdSwap, design.Id, x.Id),
                Because = x.Shown,
            };
        }).ToList();
        yield return new MenuEntry(ReleaseEdit, "Put another release in its place", MenuScope.Stack, MenuTone.Stack)
        {
            Detail = $"It is {mine.Words()}. Cues, looks and keys bring the other one from then on",
            Children = others,
            Because = design.Shown.Length > 0 ? design.Shown : others.Count == 0 ? $"It is {mine.Words()}, and the show has no other." : "",
        };
    }

    /// <summary>A design's layouts for tall and for square screens: add, copy and remove, all always there, and one that cannot be done is off with its reason.</summary>
    private static IEnumerable<MenuEntry> LayoutsOf(MenuDesign design)
    {
        foreach (var shape in new[] { LowerThirdShape.Tall, LowerThirdShape.Square })
        {
            var (word, screens, has) = (LowerThirdShapes.Word(shape), shape == LowerThirdShape.Tall ? "Portrait screens" : "Square screens", design.Has(shape));
            var none = has ? "" : $"It has no {word} layout.";
            MenuEntry Entry(string verb, string label, string detail, string because) => new(LayoutEdits.Of(verb, shape), label, MenuScope.Stack, MenuTone.Stack)
            {
                Detail = detail,
                Edit = LayoutEdits.Of(verb, shape),
                Because = because,
            };
            yield return Entry(LayoutEdits.Add, $"Add a {word} layout", $"{screens} draw it from then on: the main layout's numbers, sized to fit", has ? $"It has a {word} layout." : "");
            yield return Entry(LayoutEdits.Copy, $"Copy the main layout to {word}", "Every number of the main one over it", none);
            yield return Entry(LayoutEdits.Remove, $"Remove the {word} layout", $"{screens} draw the main one again{(design.OnAir ? "; on air, so asked twice" : "")}", none);
        }
    }

    /// <summary>The edit that holds a person back from the contact sheet, or no longer.</summary>
    public const string HoldBackEdit = "person.holdback";

    public static DeskMenu Person(DeskFacts d, MenuPerson p)
    {
        var defaultDesign = d.Designs.FirstOrDefault(x => x.IsDefault) ?? (d.Designs.Count > 0 ? d.Designs[0] : null);
        var designs = d.Designs.Select(x => new MenuEntry($"person.preview.with:{x.Id}", (x.IsDefault ? "★ " : "") + x.Name, MenuScope.Preview, MenuTone.Preview)
        {
            Action = new ShowAction(ShowActionKind.LowerThirdPreview, x.Id, p.Id),
            Wire = $"LT PVW {x.Name} WITH {p.Word}",
        }).ToList();
        var groups = new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, new[]
            {
                new MenuEntry("person.preview", defaultDesign is null ? "Into the preview" : $"Into the preview with '{defaultDesign.Name}'", MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "The default design filled with this person, for a sign-off",
                    Wire = $"LT PVW WITH {p.Word}",
                    Action = new ShowAction(ShowActionKind.LowerThirdPreview, "", p.Id),
                    Because = defaultDesign is null ? "No lower-third designs yet — make one on the Lower thirds page." : "",
                },
                new MenuEntry("person.preview.with", "Into the preview with a design", MenuScope.Preview, MenuTone.Preview)
                {
                    Children = designs,
                    Because = d.Designs.Count == 0 ? "No lower-third designs yet — make one on the Lower thirds page." : "",
                },
            }) { Note = PreviewNote },
            new MenuGroup("TO AIR", MenuTone.Live, new[]
            {
                new MenuEntry("person.air", defaultDesign is null ? "On air now" : $"On air now with '{defaultDesign.Name}'", MenuScope.Live, MenuTone.Live)
                {
                    Detail = "What the wire's PERSON does",
                    Wire = $"PERSON {p.Word}",
                    Action = new ShowAction(ShowActionKind.LowerThirdShow, "", p.Id),
                    Because = defaultDesign is null ? "No lower-third designs yet — make one on the Lower thirds page." : "",
                },
            }) { Note = LiveNote },
            new MenuGroup("THE PERSON", MenuTone.Stack, new[]
            {
                new MenuEntry(HoldBackEdit, "Hold back from the contact sheet", MenuScope.Stack, MenuTone.Stack)
                {
                    Detail = p.HoldBack ? "Held back: a package's contact sheet counts them and shows nobody. Press to show them there" : "A package's contact sheet then counts them and does not show them; every other list has them as anybody",
                    Edit = HoldBackEdit,
                    IsOn = p.HoldBack,
                },
            }) { Note = "Edits the show file." },
            new MenuGroup("GO TO", MenuTone.Go, new[] { Go("go.lowerthirds", "Lower thirds page — the library", "Lower thirds", p.Id), Export("person.export", p.Id, d) }),
            new MenuGroup("ASK", MenuTone.Ask, new[]
            {
                Ask("ask.person", "Ask the assistant about this name", $"The lower-thirds library has '{p.Name}'{(p.Summary.Length > 0 ? $" — {p.Summary}" : "")}. Which cues should name them, and what would you check on the card?", d),
            }),
        };
        return WithMidi(d, new DeskMenu("person", p.Id, p.Name, Join(p.Trouble, p.Summary), MenuTone.Plain, groups));
    }

    // ---- a layer, an overlay, the countdown -------------------------------------------

    public static DeskMenu Layer(DeskFacts d, LayerFacts l)
    {
        var i = l.Index;
        var sources = Enum.GetValues<LayerSource>().Select(s => new MenuEntry($"layer.source:{i}:{s}", Capital(PreviewEdits.SourceWords(s)), MenuScope.Preview, MenuTone.Preview)
        {
            Edit = $"layer.source:{i}:{s}",
            IsOn = s == l.Source,
        }).ToList();
        var fits = Enum.GetValues<FitMode>().Select(f => new MenuEntry($"layer.fit:{i}:{f}", f.ToString(), MenuScope.Preview, MenuTone.Preview)
        {
            Detail = f switch { FitMode.Fill => "Crops to cover the box", FitMode.Fit => "Letterboxes", FitMode.Stretch => "Ignores the shape", FitMode.Center => "Draws 1:1", FitMode.Tile => "Repeats", _ => "" },
            Edit = $"layer.fit:{i}:{f}",
            IsOn = f == l.Fit,
        }).ToList();
        var media = d.Media.Select(m => new MenuEntry($"layer.media:{i}:{m.Id}", m.Name, MenuScope.Preview, MenuTone.Preview)
        {
            Detail = m.IsVideo ? "a clip" : "a still",
            Edit = $"layer.media:{i}:{m.Id}",
        }).ToList();
        var groups = new[]
        {
            new MenuGroup("IN THE PREVIEW", MenuTone.Preview, new[]
            {
                new MenuEntry($"layer.on:{i}", l.Enabled ? "On" : "Off", MenuScope.Preview, MenuTone.Preview) { Detail = l.Enabled ? "Choose to switch it off in the preview" : "Choose to switch it on in the preview", Edit = $"layer.on:{i}", IsOn = l.Enabled },
                new MenuEntry("layer.source", $"Source — {PreviewEdits.SourceWords(l.Source)}", MenuScope.Preview, MenuTone.Preview) { Detail = "What the layer shows", Children = sources },
                new MenuEntry("layer.media", "Pick from the library", MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "A still or a clip of the media library",
                    Children = media,
                    Because = d.Media.Count == 0 ? "The library is empty — add pictures on the Media page." : "",
                },
                new MenuEntry($"layer.browse:{i}", "Choose a file…", MenuScope.Preview, MenuTone.Preview) { Detail = "A still or a clip from this machine", Edit = $"layer.browse:{i}" },
                new MenuEntry("layer.fit", $"Fit — {l.Fit}", MenuScope.Preview, MenuTone.Preview) { Detail = "How the picture sits in the box", Children = fits },
            }) { Note = PreviewNote },
            new MenuGroup("GO TO", MenuTone.Go, new[]
            {
                Go("go.layers", "Layers page — the box, the crop, the border", "Layers", $"layer{i}"),
                Go("go.media", "Media page", "Media"),
                Go("go.library", "Library page", "Library"),
                Go("go.ndi", "NDI page — the feeds", "NDI"),
            }),
            new MenuGroup("ASK", MenuTone.Ask, new[]
            {
                Ask("ask.layer", "Ask the assistant about this layer", $"Layer {i} is {(l.Enabled ? "on" : "off")} and shows {PreviewEdits.SourceWords(l.Source)}{(l.Words.Length > 0 ? $" ('{l.Words}')" : "")}, fitted as {l.Fit.ToString().ToLowerInvariant()}. What would you put on it for this show, and what should I check?", d),
            }),
        };
        return WithMidi(d, new DeskMenu("layer", $"layer{i}", $"Layer {i}", Join(l.Enabled ? "ON" : "off", PreviewEdits.SourceWords(l.Source), l.Words), l.Enabled ? MenuTone.Preview : MenuTone.Plain, groups));
    }

    public static DeskMenu Overlay(DeskFacts d, OverlayFacts o)
    {
        var label = o.Label.Length > 0 ? o.Label : PreviewEdits.OverlayLabel(o.Kind);
        var preview = new List<MenuEntry>();
        if (o.IsCountdown)
        {
            var minutes = PreviewEdits.CountdownMinutes.Select(m => new MenuEntry($"countdown.start:{m.ToString("0.#", CultureInfo.InvariantCulture)}", $"{m:0.#} min", MenuScope.Preview, MenuTone.Preview)
            {
                Edit = $"countdown.start:{m.ToString("0.#", CultureInfo.InvariantCulture)}",
                IsOn = o.PreviewOn && Math.Abs(o.CountdownMinutes - m) < 0.01,
            }).ToList();
            var labels = PreviewEdits.CountdownLabels.Select(w => new MenuEntry($"countdown.label:{w}", w.Length == 0 ? "No label" : w, MenuScope.Preview, MenuTone.Preview)
            {
                Edit = $"countdown.label:{w}",
                IsOn = string.Equals(w, o.Words, StringComparison.OrdinalIgnoreCase),
            }).ToList();
            preview.Add(new MenuEntry("countdown.start", "Start a countdown", MenuScope.Preview, MenuTone.Preview) { Detail = "Runs in the preview from now; TAKE puts it on air", Children = minutes });
            preview.Add(new MenuEntry("countdown.stop", "Stop it", MenuScope.Preview, MenuTone.Preview) { Edit = "countdown.stop", Because = o.PreviewOn ? "" : "It is not running in the preview." });
            preview.Add(new MenuEntry("countdown.follow", "Follow the running order", MenuScope.Preview, MenuTone.Preview) { Detail = "Its target is the standby cue's planned start, and moves with the plan", Edit = "countdown.follow", IsOn = o.CountdownFollow });
            preview.Add(new MenuEntry("countdown.label", o.Words.Length > 0 ? $"Label — {o.Words}" : "Label — none", MenuScope.Preview, MenuTone.Preview) { Children = labels });
            preview.Add(new MenuEntry("countdown.anchor", "Position", MenuScope.Preview, MenuTone.Preview) { Children = Anchors("countdown.anchor", a => $"countdown.anchor:{a}", o.Anchor) });
        }
        else
        {
            preview.Add(new MenuEntry($"overlay.on:{o.Kind}", o.PreviewOn ? "On" : "Off", MenuScope.Preview, MenuTone.Preview) { Detail = o.PreviewOn ? "Choose to switch it off in the preview" : "Choose to switch it on in the preview", Edit = $"overlay.on:{o.Kind}", IsOn = o.PreviewOn });
            if (o.Anchor is not null) preview.Add(new MenuEntry("overlay.anchor", "Position", MenuScope.Preview, MenuTone.Preview) { Children = Anchors("overlay.anchor", a => $"overlay.anchor:{o.Kind}:{a}", o.Anchor) });
        }

        var live = new List<MenuEntry>();
        if (o.IsCountdown)
        {
            var m = o.CountdownMinutes.ToString("0.#", CultureInfo.InvariantCulture);
            live.Add(new MenuEntry("countdown.air.start", $"Start {m} min on air now", MenuScope.Live, MenuTone.Live) { Detail = "What SHOW CONTROLS' START does", Wire = $"COUNTDOWN {m}", Action = new ShowAction(ShowActionKind.CountdownStart, "", m) });
            live.Add(new MenuEntry("countdown.air.stop", "Stop it on air", MenuScope.Live, MenuTone.Live) { Wire = "COUNTDOWN STOP", Action = new ShowAction(ShowActionKind.CountdownStop), Because = o.AirOn ? "" : "It is not running on air." });
        }
        else if (LiveKinds(o.Kind) is { } kinds)
        {
            live.Add(new MenuEntry($"overlay.air:{o.Kind}", o.AirOn ? "Off air now" : "On air now", MenuScope.Live, MenuTone.Live)
            {
                Detail = "Straight to the screens, like SHOW CONTROLS' SEND",
                Wire = $"{kinds.Word} {(o.AirOn ? "OFF" : "ON")}",
                Action = new ShowAction(o.AirOn ? kinds.Off : kinds.On),
                IsOn = o.AirOn,
            });
        }

        var groups = new List<MenuGroup>
        {
            new("IN THE PREVIEW", MenuTone.Preview, preview) { Note = PreviewNote },
        };
        if (live.Count > 0) groups.Add(new MenuGroup("TO AIR", MenuTone.Live, live) { Note = LiveNote });
        groups.Add(new MenuGroup("GO TO", MenuTone.Go, o.IsCountdown
            ? new[] { Go("go.countdown", "Countdown page — the target, the look at zero", "Countdown"), Go("go.overlays", "Overlays page", "Overlays") }
            : new[] { Go("go.overlays", $"Overlays page — {label.ToLowerInvariant()}", "Overlays", o.Kind) }));
        groups.Add(new MenuGroup("ASK", MenuTone.Ask, new[]
        {
            Ask($"ask.{o.Kind}", $"Ask the assistant about the {label.ToLowerInvariant()}", $"The {label.ToLowerInvariant()} is {(o.AirOn ? "on air" : "off air")}{(o.PreviewOn != o.AirOn ? $" and {(o.PreviewOn ? "on" : "off")} in the preview" : "")}{(o.Words.Length > 0 ? $", with the words '{o.Words}'" : "")}. When should it be on for this show, and what would you check?", d),
        }));
        var subtitle = Join(o.AirOn ? "ON AIR" : "off air", o.PreviewOn != o.AirOn ? (o.PreviewOn ? "on in the preview" : "off in the preview") : "", o.Words);
        return WithMidi(d, new DeskMenu("overlay", o.Kind, label, subtitle, o.AirOn ? MenuTone.Live : o.PreviewOn ? MenuTone.Preview : MenuTone.Plain, groups));
    }

    // ---- the pieces --------------------------------------------------------------------

    private static MenuEntry LookDrawer(string id, DeskFacts d, Func<string, ShowAction> action, Func<string, string> wire, string detail)
        => new(id, "Look", MenuScope.Preview, MenuTone.Preview)
        {
            Detail = detail,
            Children = d.Looks.Select(l => new MenuEntry($"{id}:{l.Id}", l.Name, MenuScope.Preview, MenuTone.Preview)
            {
                Detail = Join(l.Hotkey > 0 ? $"F{l.Hotkey}" : "", l.OnAir ? "on air" : "", l.InPreview ? "in the preview" : ""),
                Action = action(l.Id),
                Wire = wire(l.Name),
                IsOn = l.OnAir,
            }).ToList(),
            Because = d.Looks.Count == 0 ? "No looks yet — save one on the Looks page." : "",
        };

    private static MenuEntry PresetDrawer(string id, DeskFacts d, Func<string, ShowAction> action, Func<string, string> wire)
        => new(id, "Preset", MenuScope.Preview, MenuTone.Preview)
        {
            Detail = "A pattern saved on the Pattern page — no overlays, no screens, just the picture",
            Children = d.Presets.Select(p => new MenuEntry($"{id}:{p}", p, MenuScope.Preview, MenuTone.Preview) { Action = action(p), Wire = wire(p) }).ToList(),
            Because = d.Presets.Count == 0 ? "No presets yet — save one on the Pattern page." : "",
        };

    /// <summary>
    /// Round 96 (Show Bus 1.3 §12): a window Stagewatch granted this desk, staged on the PVW — its page opens and its shell is told what to
    /// show while the air is untouched; TAKE puts it up once its PVW shows it.
    /// </summary>
    private static MenuEntry WindowDrawer(string id, DeskFacts d, Func<string, ShowAction> action, Func<string, string> wire)
        => new(id, "Stagewatch window", MenuScope.Preview, MenuTone.Preview)
        {
            Detail = "A window a Stagewatch operator granted this desk — its page opens on the PVW first",
            Children = d.Windows.Select(w => new MenuEntry($"{id}:{w.Name}", w.Name, MenuScope.Preview, MenuTone.Preview)
            {
                Action = action(w.Line),
                Wire = wire(w.Line),
                Detail = w.Shown.Length > 0 ? w.Shown : w.Ready ? "ready" : w.Why,
            }).ToList(),
        };

    /// <summary>
    /// Round 96 (Show Bus 1.3 §12.9): a granted window on this screen alone, live — chosen only when its page is ready here; otherwise the
    /// entry says why and the PVW drawer is the way.
    /// </summary>
    private static MenuEntry LiveWindowDrawer(DeskFacts d, ScreenFacts s, string target, Func<string, string> w)
        => new("screen.window", "Stagewatch window, live", MenuScope.Live, MenuTone.Live)
        {
            Detail = "A ready window straight onto this screen alone — the air never shows a page still opening",
            Children = d.Windows.Select(win => new MenuEntry($"screen.window:{win.Name}", win.Name, MenuScope.Live, MenuTone.Live)
            {
                Action = new ShowAction(ShowActionKind.ScreenWindow, target, win.Line),
                Wire = w($"WINDOW {win.Line}"),
                Because = s.Locked ? "A locked tile keeps its picture — unlock it first."
                    : !win.Ready ? $"Not ready — {win.Why}. Stage it on the PVW first (IN THE PREVIEW ▸ Stagewatch window), then TAKE." : "",
            }).ToList(),
        };

    private static MenuEntry KindDrawer(string id, DeskFacts d, string showing, Func<string, ShowAction> action, Func<string, string> wire)
        => new(id, "Pattern", MenuScope.Preview, MenuTone.Preview)
        {
            Detail = "The kind of picture; its settings are kept, so a grid comes back a grid",
            Children = d.Kinds.Select(k => new MenuEntry($"{id}:{k.Word}", k.Label, MenuScope.Preview, MenuTone.Preview)
            {
                Action = action(k.Word),
                Wire = wire(k.Word),
                IsOn = string.Equals(k.Word, showing, StringComparison.OrdinalIgnoreCase),
            }).ToList(),
        };

    private static List<MenuEntry> Anchors(string prefix, Func<Anchor9, string> key, Anchor9? current)
        => Enum.GetValues<Anchor9>().Select(a => new MenuEntry($"{prefix}:{a}", PreviewEdits.AnchorWords(a), MenuScope.Preview, MenuTone.Preview) { Edit = key(a), IsOn = a == current }).ToList();

    private static (ShowActionKind On, ShowActionKind Off, string Word)? LiveKinds(string kind) => kind switch
    {
        "clock" => (ShowActionKind.ClockOn, ShowActionKind.ClockOff, "CLOCK"),
        "logo" => (ShowActionKind.LogoOn, ShowActionKind.LogoOff, "LOGO"),
        "message" => (ShowActionKind.MessageOn, ShowActionKind.MessageOff, "MESSAGE"),
        "pip" => (ShowActionKind.PipOn, ShowActionKind.PipOff, "PIP"),
        "weather" => (ShowActionKind.WeatherOn, ShowActionKind.WeatherOff, "WEATHER"),
        _ => null,
    };

    // ---- the RUN surface's monitor: one screen large, for the caller's eye ----

    /// <summary>
    /// The monitor's menu (round 62): which screen it shows — the main screen, any screen or canvas
    /// of the rig, the programme — or hidden. The desk's own eye, so its entries are live and wear
    /// the rig's violet: nothing here reaches the air.
    /// </summary>
    public static DeskMenu Monitor(DeskFacts d, MonitorFacts m)
    {
        var show = new List<MenuEntry>
        {
            new("monitor.main", m.MainTitle.Length > 0 ? $"The main screen — {m.MainTitle}" : "The main screen", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The first screen whose role is Main; the monitor follows it when the rig changes",
                Wire = "RUN MONITOR MAIN",
                Action = new ShowAction(ShowActionKind.RunMonitor, "MAIN"),
                IsOn = m.IsMain,
                Because = m.MainTargetId.Length == 0 ? "No screen is in the rig yet." : "",
            },
        };
        foreach (var c in m.Choices)
        {
            show.Add(new($"monitor.{c.TargetId}", c.Title, MenuScope.Live, MenuTone.Tile)
            {
                Detail = c.Number.Length > 0 ? $"Screen {c.Number}, as its output shows it" : "The canvas, as its outputs show it",
                Wire = $"RUN MONITOR {c.Wire}",
                Action = new ShowAction(ShowActionKind.RunMonitor, c.TargetId),
                IsOn = !m.IsMain && !m.IsOff && !m.IsProgram && string.Equals(m.Current, c.TargetId, StringComparison.Ordinal),
            });
        }
        show.Add(new("monitor.pgm", "The programme (PGM)", MenuScope.Live, MenuTone.Tile)
        {
            Detail = "What every screen that follows the programme shows",
            Wire = "RUN MONITOR PGM",
            Action = new ShowAction(ShowActionKind.RunMonitor, "PGM"),
            IsOn = m.IsProgram,
        });
        show.Add(new("monitor.off", "Hide the monitor", MenuScope.Live, MenuTone.Tile)
        {
            Detail = "The history takes the room; RUN MONITOR MAIN or a choice here brings it back",
            Wire = "RUN MONITOR OFF",
            Action = new ShowAction(ShowActionKind.RunMonitorOff),
            IsOn = m.IsOff,
        });

        var shown = m.ShownTargetId ?? "";
        var go = new List<MenuEntry>
        {
            Go("go.screens", "Screens page — the screen it shows", "Screens", shown),
            Go("go.multiview", "Multiview page — every screen at once", "Multiview"),
        };
        var question = $"The RUN surface's monitor shows {m.ShowingWords}. What should the caller be watching during this show, and why?";

        return WithMidi(d, new DeskMenu("monitor", m.Current, "MONITOR", $"showing {m.ShowingWords}", m.IsOff ? MenuTone.Plain : MenuTone.Tile, new[]
        {
            new MenuGroup("SHOW ON THE MONITOR", MenuTone.Tile, show) { Note = "The desk's own eye — nothing here changes the air. The show remembers the choice." },
            new MenuGroup("GO TO", MenuTone.Go, go),
            new MenuGroup("ASK", MenuTone.Ask, new[] { Ask("ask.monitor", "Ask the assistant what to watch", question, d) }),
        }));
    }

    // ---- another show app's card (Show Bus §2, 13.6.8, 13.16.6) ------------------------

    /// <summary>
    /// Another show app's card on the Nodes page (Show Bus §2): what this desk can do about it. On a Stagewatch, its LINK group
    /// (<see cref="LinkGroup"/>) — the link's own verbs in step with the Nodes page's boxes and buttons. ASK with the card's words in the
    /// question.
    /// </summary>
    public static DeskMenu ShowApp(DeskFacts d, MenuShowApp app)
    {
        // The show network's verbs for the app, the one builder the Eye's card and edge read too (Show Bus 1.3 §13.16.6).
        var groups = new List<MenuGroup>(NetworkMenus.Groups(d, app));
        groups.Add(new MenuGroup("ASK", MenuTone.Ask, new[]
        {
            new MenuEntry("app.ask", "What is this?", MenuScope.Ask, MenuTone.Ask)
            {
                Detail = "The app, its link and what it said, in the question",
                Question = $"On the Nodes page, the show app '{app.KindLabel} {app.Name}' reads: {app.Line}. What is it, and what does it need from me now? Answer from these words, and say unknown where they are silent.",
                Because = d.AssistantReady ? "" : NeedKey,
            },
        })
        { Note = "The assistant answers from the facts; the desk runs nothing." });
        return WithMidi(d, new DeskMenu("showapp", app.Id, $"{app.KindLabel} {app.Name}".Trim(), app.Line, app.Linked ? MenuTone.Tile : MenuTone.Plain, groups));
    }

    /// <summary>
    /// Show Bus 1.3 §13.5 / §13.16.6: an app key's row on the Nodes page — Revoke it, change its scope on the ladder, or let it speak
    /// for another connector, in step with the row's own buttons. Each entry is the operator's own action from the desk, with no wire
    /// line: KEY MAKE, KEY BIND and KEY REVOKE are refused from a deck, the wire, a peer, a running order and the assistant, which
    /// proposes none of them. Speak for another connector takes typed words, so it opens the Nodes page where they are typed.
    /// </summary>
    public static DeskMenu AppKey(DeskFacts d, MenuAppKey key)
    {
        var who = AppKeys.ConnectorWords(key.Bound);
        var entries = new List<MenuEntry>
        {
            new("key.revoke", "Revoke key " + key.Kid, MenuScope.Live, MenuTone.Tile)
            {
                Detail = $"{who} can no longer link with it; a link that uses it now is refused at once",
                Action = new ShowAction(ShowActionKind.AppKeyRevoke, key.Kid),
                Because = d.IsNode ? "App keys are the desk's — revoke it there" : "",
            },
        };
        foreach (var scope in LinkAcceptor.Scopes.Where(s => s != key.Scope))
        {
            entries.Add(new MenuEntry("key.scope." + scope, "Scope " + scope, MenuScope.Live, MenuTone.Tile)
            {
                Detail = LinkAcceptor.Rank(scope) < LinkAcceptor.Rank(key.Scope)
                    ? $"Lower: {who}'s live link with it ends, and it links again at {scope}"
                    : $"Raise: {who} may run {ScopeReach(scope)} from its next link",
                Action = new ShowAction(ShowActionKind.AppKeyBind, key.Kid, key.Bound + " " + scope),
                Because = d.IsNode ? "App keys are the desk's — change it there" : "",
            });
        }
        // An enrolled key's K lives only at the connector that enrolled it, so it never speaks for another: its scope is all that moves.
        if (key.Made != AppKeys.Enrolled)
        {
            entries.Add(new MenuEntry("key.bind", "Let this key speak for another connector…", MenuScope.Go, MenuTone.Go)
            {
                Detail = "Type its kind:id beside BIND on the Nodes page — the key's live link ends, and only that connector may link with it",
                Route = new MenuRoute("Nodes", key.Kid),
            });
        }
        var groups = new List<MenuGroup>
        {
            new("KEY", MenuTone.Tile, entries)
            {
                Note = "The operator's on this desk: never on the wire or a deck, never proposed by the assistant. The key itself was shown once, when it was made.",
            },
        };
        var subtitle = $"{who} · scope {key.Scope} · {key.Made}" + (key.ClearSeen ? " · △ seen in clear — replace it" : "");
        return new DeskMenu("appkey", key.Kid, "App key " + key.Kid, subtitle, MenuTone.Tile, groups);
    }

    /// <summary>
    /// Show Bus 1.3 §13.16.5–6: one app link this desk accepted, from its row on the Nodes page (and its node on the Eye) — close it, or
    /// revoke the key it stands on, in step with the row's own CLOSE and REVOKE KEY. Each entry is the operator's own action from the
    /// desk, with no wire line: refused from a deck, the wire, a peer, a running order and the assistant, which proposes neither. A code's
    /// link has no key to revoke (a new pairing token ends it, on the Remote page); a link that has ended, or that was told its last word
    /// and is closing, has nothing left to close — the entry says why, in step with the action's refusal.
    /// </summary>
    public static DeskMenu AppLink(DeskFacts d, MenuAppLink link)
    {
        var entries = new List<MenuEntry>
        {
            new("link.close", "Close this link", MenuScope.Live, MenuTone.Tile)
            {
                Detail = $"{link.Label} hears that this desk's operator closed it, runs nothing more and the connection ends; the key stays in force, so it may link again — {AcceptorWords.ClosedSeenAs}",
                Action = new ShowAction(ShowActionKind.AppLinkClose, link.Lid),
                Because = link.Ended ? "This link has ended already" : link.Told ? ClosingAlready : d.IsNode ? "App links are the desk's — close it there" : "",
            },
        };
        if (link.KeyKid.Length > 0)
        {
            entries.Add(new MenuEntry("link.revoke", "Revoke its key " + link.KeyKid, MenuScope.Live, MenuTone.Tile)
            {
                Detail = $"{link.Label} can no longer link with it; this link and any other that uses it are refused at once",
                Action = new ShowAction(ShowActionKind.AppKeyRevoke, link.KeyKid),
                Because = d.IsNode ? "App keys are the desk's — revoke it there" : "",
            });
        }
        else
        {
            entries.Add(new MenuEntry("link.revoke", "Revoke its key", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "It proved the pairing token: NEW TOKEN on the Remote page ends it and every link and deck paired by the token",
                Because = "A link the pairing token proved has no key of its own to revoke",
            });
        }
        if (link.KeyKid.Length > 0)
        {
            // Show Bus 1.3 §13.16.6's Let this key speak for…: the key's own row's entry, its connector typed on the Nodes page.
            entries.Add(new MenuEntry("link.speakfor", "Let its key speak for another connector…", MenuScope.Go, MenuTone.Go)
            {
                Detail = $"Key {link.KeyKid} into the BIND boxes on the Nodes page — type the kind:id it speaks for; this link ends, and only that connector may link with it",
                Route = new MenuRoute("Nodes", link.KeyKid),
                Because = d.IsNode ? "App keys are the desk's — bind it there" : "",
            });
        }
        var groups = new List<MenuGroup>
        {
            new("LINK", MenuTone.Tile, entries)
            {
                Note = "The operator's on this desk: never on the wire or a deck, never proposed by the assistant.",
            },
        };
        var subtitle = $"{AppKeys.ConnectorWords(link.Client)} · {(link.Verified == "code" ? "the pairing token" : "key " + link.KeyKid)} · scope {link.Scope} · {link.Mark}"
                       + (link.Ended ? " · ended" : link.Told ? " · closing" : "");
        return new DeskMenu("applink", link.Lid, "App link " + link.Label, subtitle, MenuTone.Tile, groups);
    }

    /// <summary>Why a link told its last word takes no CLOSE: the menu's words, the Nodes page's and the action's refusal say the same.</summary>
    public const string ClosingAlready = "This link is closing already — it was told its last word and runs nothing more; its row goes grey once the connection ends";

    /// <summary>What a scope reaches on this desk, as the menu says it (§8.2's map, <see cref="AppKeyScopes"/>).</summary>
    public static string ScopeReach(string scope) => scope switch
    {
        "follow" or "post" => "STATE, STATUS, CONTEXT, EYE and the other reads, and RECORD",
        "drive" => "the reads and VIDEO, CUE GO and STANDBY, SECTION and STAGE MESSAGE — a cue runs as it was built, whatever steps are in it, and SECTION puts that part of the playlist on air",
        _ => "every verb, as the operator — the outputs, TAKE and CUT, SCREEN and the settings among them",
    };

    /// <summary>The desk edit that adds a heard Show Bus node as a device, after its app's id.</summary>
    public const string AddDeviceEdit = "device.add:";

    /// <summary>
    /// Round 97: the DEVICE group of a Show Bus node's card, here and on the Eye — a heard PlayMap added as a device (on the
    /// Interactive page, its address and wire port filled in, its Secret box waiting for the node's pairing token), or the device
    /// that drives it opened there. Null for any other app. A desk's own press: the wire has no verb that adds a device.
    /// </summary>
    public static MenuGroup? DeviceGroup(DeskFacts d, MenuShowApp app)
    {
        if (app.KindLabel != "PlayMap") return null;
        var entries = new List<MenuEntry>();
        if (app.DeviceId.Length > 0)
        {
            entries.Add(new MenuEntry("device.open", "Its device on the Interactive page", MenuScope.Go, MenuTone.Go)
            {
                Detail = "Where its pairing token, its link and each line's receipt are",
                Route = new MenuRoute("Interactive", app.DeviceId),
            });
        }
        else if (app.AddAsDevice)
        {
            entries.Add(new MenuEntry("device.add", "Add as a device…", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "A Show Bus node device on the Interactive page, its address and wire port filled in — type the node's pairing token in its Secret box (PlayMap: its Network drawer)",
                Edit = AddDeviceEdit + app.Id,
                Because = d.IsNode ? "Devices are the desk's — add it there" : "",
            });
        }
        return entries.Count == 0 ? null : new MenuGroup("DEVICE", MenuTone.Tile, entries)
        {
            Note = "Its verbs go through the device, each with its own receipt; it pairs by its token before anything is taken from it.",
        };
    }

    /// <summary>The trust waiting for the app with this id (a card's id, or an Eye node's after <c>app:</c>); null when none waits for it.</summary>
    public static MenuTrust? TrustFor(DeskFacts d, string appId) => d.StagewatchTrust is { } t && appId.Length > 0 && t.AppId == appId ? t : null;

    /// <summary>
    /// The LINK group of a Stagewatch's card, here and on the Eye (G34, Show Bus 1.3 §13.16.6), or null for an app that is none. The
    /// linked one: Unlink, the stage following its timer, Link again now, its floor lowered when one is recorded — each the wire's own
    /// line, so a deck and the menu press the same verb — and the person's own presses beside its fingerprint, which no line carries:
    /// Trust (13.6.8), the key sent to it (its binding), and Accept, which takes typed hex and so opens the Nodes page where it is typed,
    /// never pre-filled. Release held fact is there with the reason it is greyed: this desk follows no fact of a Stagewatch's for safety,
    /// so none is ever held (13.17). Another Stagewatch heard: Link to it by its show network id. The assistant proposes none of them.
    /// </summary>
    public static MenuGroup? LinkGroup(DeskFacts d, string appId, bool stagewatch, string name)
    {
        var sw = d.Stagewatch;
        var linked = sw.On && appId.Length > 0 && sw.LinkedId == appId;
        var trust = TrustFor(d, appId);
        if (!stagewatch && !linked && trust is null) return null;
        var who = name.Length > 0 ? name : "this Stagewatch";
        var entries = new List<MenuEntry>();
        if (linked)
        {
            entries.Add(new MenuEntry("link.off", "Unlink", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "The link off — this desk's own stage timer runs",
                Wire = "STAGEWATCH LINK OFF",
                Action = new ShowAction(ShowActionKind.StagewatchLinkSet, "", "OFF"),
            });
            entries.Add(new MenuEntry("link.follow", "The stage follows its timer", MenuScope.Live, MenuTone.Tile)
            {
                IsOn = sw.Follow,
                Detail = sw.Follow ? $"On: choose to give the stage pages this desk's own timer instead of {who}'s" : $"Off: choose to put {who}'s time on the stage pages",
                Wire = sw.Follow ? "STAGEWATCH FOLLOW OFF" : "STAGEWATCH FOLLOW ON",
                Action = new ShowAction(ShowActionKind.StagewatchFollow, "", sw.Follow ? "OFF" : "ON"),
            });
            entries.Add(new MenuEntry("link.again", "Link again now", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "A refused key's hold and the redial's wait end; the next dial is due now",
                Wire = "STAGEWATCH LINK AGAIN",
                Action = new ShowAction(ShowActionKind.StagewatchLinkAgain),
            });
            entries.Add(new MenuEntry("link.release", "Release held fact", MenuScope.Live, MenuTone.Tile)
            {
                Detail = "A blackout or a hold followed for safety, held since the link was lost, let go",
                Wire = "STAGEWATCH RELEASE",
                Action = new ShowAction(ShowActionKind.StagewatchRelease),
                Because = StagewatchVerbs.NothingHeldWords,
            });
        }
        else if (stagewatch && sw.Heard.Contains(appId))
        {
            entries.Add(new MenuEntry("link.to", "Link to this Stagewatch", MenuScope.Live, MenuTone.Tile)
            {
                Detail = sw.On && sw.LinkedId.Length > 0
                    ? $"In place of {(sw.LinkedName.Length > 0 ? sw.LinkedName : "the one linked now")} — dialled by its show network id; the key goes only where it is bound"
                    : "Dialled by its show network id, wherever it is heard; the key goes only where it is bound",
                Wire = "STAGEWATCH LINK " + StageFollow.IdPrefix + appId,
                Action = new ShowAction(ShowActionKind.StagewatchLinkSet, "", StageFollow.IdPrefix + appId),
            });
        }
        if (trust is not null) entries.Add(TrustEntry(trust));
        if (linked && TlsFingerprint.IsValid(sw.Pending))
        {
            var shortFp = TlsFingerprint.Short(sw.Pending);
            entries.Add(new MenuEntry("link.accept", "Accept its new certificate…", MenuScope.Go, MenuTone.Go)
            {
                Detail = $"Compare {shortFp} with the fingerprint on {who}'s own screen, then type at least 8 hex of it beside ACCEPT on the Nodes page",
                Route = new MenuRoute("Nodes"),
            });
        }
        if (linked && !d.IsNode)
        {
            // Show Bus 1.3 §12.4: the window's name is typed on the Nodes page (a deck asks for it where the * is); a person on that
            // Stagewatch's desk decides, and the grant comes back on the link.
            entries.Add(new MenuEntry("link.ask.window", "Ask it for a window…", MenuScope.Go, MenuTone.Go)
            {
                Detail = $"Type the window's name beside ASK on the Nodes page — a person on {who}'s desk decides; a grant comes back on the link",
                Wire = "NODES ASK WINDOW *",
                Action = new ShowAction(ShowActionKind.NodesAskWindow, "", "*"),          // the line's own action, the * where the name goes (a deck asks for it)
                Route = new MenuRoute("Nodes"),
            });
        }
        if (linked && sw.Floor)
        {
            entries.Add(new MenuEntry("link.floor", "Lower its floor", MenuScope.Live, MenuTone.Tile)
            {
                Detail = $"{who} proved itself before and now offers less — take the lesser link, said amber",
                Wire = "STAGEWATCH FLOOR LOWER",
                Action = new ShowAction(ShowActionKind.StagewatchFloorLower),
            });
        }
        if (sw.BindTarget.Length > 0 && (linked || sw.BindTarget == StagewatchKeyFor.Node(appId)))
        {
            entries.Add(new MenuEntry("link.bind", "Send it this desk's key", MenuScope.Live, MenuTone.Tile)
            {
                Detail = $"The key is bound to another Stagewatch — bind it to {(sw.BindName.Length > 0 ? sw.BindName : who)} and it goes there from the next dial",
                Action = new ShowAction(ShowActionKind.StagewatchKeyBind, "", sw.BindTarget),
            });
        }
        if (linked)
        {
            // Show Bus 1.3 §13.16.6's Accept new id: the node that answered in its place, a person's on this desk beside its id — no line.
            entries.Add(new MenuEntry("link.newid", sw.OtherId.Length > 0 ? $"Accept new id {sw.OtherId}" : "Accept new id", MenuScope.Live, MenuTone.Tile)
            {
                Detail = sw.OtherId.Length > 0
                    ? $"Something else answers in {who}'s place, as {sw.OtherId} — link to it from now, with no pin or floor of {who}'s; compare it on its own screen first"
                    : $"When another node answers in {who}'s place, the link waits here for a person to take it",
                Action = new ShowAction(ShowActionKind.StagewatchAcceptId, "", sw.OtherId),
                Because = sw.OtherId.Length > 0 ? "" : $"Nothing else answers in {who}'s place — the link is to the node it dials",
            });
        }
        if (entries.Count == 0) return null;
        return new MenuGroup("LINK", MenuTone.Tile, entries)
        {
            Note = "The link's verbs are the operator's: never proposed by the assistant. Trust, Accept, Accept new id and the key are a person's on this desk — never on the wire or a deck.",
        };
    }

    /// <summary>
    /// Trust beside the short fingerprint (Show Bus 1.3 §13.6.8): the Nodes card's button's own action, a person's on this desk, with no
    /// wire line, so no deck, cue or assistant pins a certificate.
    /// </summary>
    private static MenuEntry TrustEntry(MenuTrust t)
    {
        var shortFp = TlsFingerprint.Short(t.Fingerprint);
        return new MenuEntry("link.trust", "Trust its certificate " + shortFp, MenuScope.Live, MenuTone.Tile)
        {
            Detail = $"Compare {shortFp} with the fingerprint on {t.Name}'s own screen first — then this desk sends it its key",
            Action = new ShowAction(ShowActionKind.StagewatchTrust, "", t.Fingerprint),
        };
    }

    // ---- MIDI learn (round 73) ----------------------------------------------------------

    public const string MidiNote = "Choose a line, then press the control on the surface: the next thing it sends is bound to that line, saved with the show.";

    /// <summary>
    /// Round 73: the MIDI group on every menu. A drawer of the menu's own wire lines — every
    /// entry the wire can say, the drawers' choices included — and choosing one arms learn for it:
    /// the next control moved on any open surface is bound to that line, into the Interactive
    /// area's own table. A line already bound is ticked and names its control (press another to
    /// replace it); the line learn waits for now says so; a bound line has a FORGET entry. A node
    /// has no surface and no group; a desk with no surface, or none open, says where to look. The
    /// same on the wire (MENU … carries scope "learn" with MIDI LEARN lines) and on the deck.
    /// </summary>
    public static DeskMenu WithMidi(DeskFacts d, DeskMenu menu)
    {
        if (d.IsNode) return menu;
        var lines = new List<MenuEntry>();
        var forget = new List<MenuEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in menu.Flatten())
        {
            if (!e.HasWire || e.Scope == MenuScope.Learn || e.TakesText) continue;   // a verb that takes a text has no pad
            var wire = MidiBindings.Normalise(e.Wire);
            if (!seen.Add(wire)) continue;
            var bound = MidiBindings.For(d.MidiBindings, wire);
            var armed = d.MidiLearning.Length > 0 && MidiBindings.SameLine(d.MidiLearning, wire);
            var controls = string.Join(" · ", bound.Select(b => b.Words));
            lines.Add(new MenuEntry("midi.learn:" + e.Id, e.Text, MenuScope.Learn, MenuTone.Tile)
            {
                Detail = armed ? "LEARNING — press the control now"
                    : bound.Count > 0 ? $"⌁ {controls} — press another control to replace it"
                    : "then press the control — " + wire,
                Wire = "MIDI LEARN " + wire,
                Action = new ShowAction(ShowActionKind.MidiLearn, "", wire),
                IsOn = armed || bound.Count > 0,
            });
            if (bound.Count > 0)
            {
                forget.Add(new MenuEntry("midi.forget:" + e.Id, $"Forget ⌁ {controls} → {wire}", MenuScope.Learn, MenuTone.Tile)
                {
                    Detail = "The control does nothing until it is learned again",
                    Wire = "MIDI FORGET " + wire,
                    Action = new ShowAction(ShowActionKind.MidiForget, "", wire),
                });
            }
        }
        if (lines.Count == 0) return menu;
        var because = !d.HasMidiSurface ? "Add a MIDI control surface on the Interactive page first (+ MIDI CONTROL SURFACE)."
            : !d.MidiSurfaceOpen ? "No surface is open — switch the Interactive area on and check the surface's port." : "";
        var entries = new List<MenuEntry>
        {
            new("midi.learn", d.MidiLearning.Length > 0 ? $"MIDI LEARN — waiting for a control for {d.MidiLearning}" : "MIDI LEARN — bind a control to…", MenuScope.Learn, MenuTone.Tile)
            {
                Detail = d.MidiLearning.Length > 0 ? "Press the pad, turn the knob, move the fader: the row writes itself" : "Choose the line, then press the pad, turn the knob or move the fader",
                Because = because,
                Children = lines,
                IsOn = d.MidiLearning.Length > 0,
            },
        };
        entries.AddRange(forget);
        if (d.MidiLearning.Length > 0)
        {
            entries.Add(new MenuEntry("midi.learn.off", "Cancel MIDI learn", MenuScope.Learn, MenuTone.Tile)
            {
                Detail = "Nothing is bound (Esc does the same)",
                Wire = "MIDI LEARN OFF",
                Action = new ShowAction(ShowActionKind.MidiLearnOff),
            });
        }
        var groups = menu.Groups.ToList();
        groups.Add(new MenuGroup("MIDI", MenuTone.Tile, entries) { Note = MidiNote });
        return menu with { Groups = groups };
    }

    /// <summary>
    /// Round 73: the RUN surface's own buttons — GO, standby, HOLD, BLACKOUT, STOP ALL, the
    /// clicker — as a menu, so a control can be learned for any of them by the same right-click
    /// as everything else. Every entry is its wire line parsed, so the line and the action can
    /// never disagree. TAKE and CUT are not here: a wire cannot take a half-built preview, and a
    /// surface is a wire.
    /// </summary>
    public static DeskMenu Transport(DeskFacts d)
    {
        static MenuEntry Live(string id, string text, string wire, string detail) => new(id, text, MenuScope.Live, MenuTone.Live)
        {
            Detail = detail,
            Wire = wire,
            Action = ControlProtocol.Parse(wire).Action,
        };
        var live = new[]
        {
            Live("go", "GO — the standby cue", "CUE GO", "Runs the standby cue and moves standby to the next; refused unarmed, under HOLD or under BLACKOUT"),
            Live("standby.next", "Standby down", "CUE STANDBY NEXT", "Moves standby to the next cue — no output change"),
            Live("standby.prev", "Standby up", "CUE STANDBY BACK", "Moves standby to the cue before — no output change"),
            Live("hold.on", "HOLD on", "CUE HOLD ON", "A latched GO inhibit: GO from any origin is refused until released"),
            Live("hold.off", "HOLD off", "CUE HOLD OFF", "GO is allowed again"),
            Live("blackout", "BLACKOUT — toggle", "BLACKOUT", "Immediate black on every output, and back"),
            Live("stopall", "STOP ALL", "STOPALL", "Stops the audio track, break music, any VOG or stinger and the tone — never the outputs"),
            Live("next", "NEXT — the clicker's forward", "NEXT", "The deck or the armed list one step on"),
            Live("back", "BACK — the clicker's back", "BACK", "The deck or the armed list one step back"),
        };
        return WithMidi(d, new DeskMenu("transport", "", "TRANSPORT", "the RUN surface's buttons", MenuTone.Live, new[]
        {
            new MenuGroup("LIVE", MenuTone.Live, live) { Note = LiveNote },
        }));
    }

    // ---- a page of the rail (round 74) ----------------------------------------------------

    /// <summary>The build group's rule in one line.</summary>
    public const string BuildNote = "Edits the show file from a deck: a * takes the words the deck asks for.";

    /// <summary>
    /// Round 74: a page's own menu — what a deck's navigator lays on its keys when the operator
    /// steps onto the page. The things on it (looks, cues, designs, people, kinds, presets, media,
    /// screens, overlays, tracks, games), each with its line, its tick and the words that open its
    /// own menu; the page's build verbs (a look saved, a cue added, a preset saved, a design made),
    /// with * where the deck's text goes; the page on the desk and its settings column; and the
    /// MIDI group like every menu. Built from facts alone, so the wire (MENU PAGE Looks), the deck
    /// and a test read the same menu. Every line is its wire line parsed, so the two never disagree.
    /// </summary>
    public static DeskMenu Page(DeskFacts d, PageFacts p)
    {
        var header = p.Header;
        var groups = new List<MenuGroup>();
        switch (header)
        {
            case "Panel":
            case "Run":
                groups.Add(new MenuGroup("TRANSPORT", MenuTone.Live, Transport(d).Groups[0].Entries) { Note = LiveNote });
                groups.Add(LooksGroup(d));
                break;
            case "Looks":
                groups.Add(LooksGroup(d));
                groups.Add(new MenuGroup("BUILD", MenuTone.Stack, new[]
                {
                    Build("build.look.save", "Save the preview as a look…", "LOOK SAVE *", "A name; a look of that name is updated instead"),
                    new MenuEntry("build.look.update", d.HasLookOnAir ? $"Update '{d.LookOnAirName}' from the preview" : "Update the look on air", MenuScope.Stack, MenuTone.Stack)
                    {
                        Detail = "The picture in the preview becomes the look on air",
                        Wire = "LOOK UPDATE",
                        Action = new ShowAction(ShowActionKind.LookUpdate),
                        Because = d.HasLookOnAir ? "" : "No look is on air — LOOK UPDATE <name> names one.",
                    },
                    Build("build.look.delete", "Delete a look…", "LOOK DELETE *", "By name; a look a cue recalls is refused"),
                }) { Note = BuildNote });
                break;
            case "Cues":
            {
                var cues = p.Cues.Select(c => new MenuEntry("cue:" + c.Id, $"{c.Number} {c.Name}".TrimEnd(), MenuScope.Stack, c.Problem.Length > 0 ? MenuTone.Warn : MenuTone.Stack)
                {
                    Detail = c.Problem.Length > 0 ? c.Problem : c.Standby ? "STANDBY — GO runs it" : "Standby it: GO runs it next",
                    Wire = $"CUE STANDBY {c.Number}",
                    Action = new ShowAction(ShowActionKind.CueStandby, c.Number),
                    Menu = $"CUE {c.Number}",
                    IsOn = c.Standby,
                }).ToList();
                if (cues.Count > 0) groups.Add(new MenuGroup("THE STACK", MenuTone.Stack, cues) { Note = "Standby moves; nothing goes to air until GO." });
                groups.Add(new MenuGroup("BUILD", MenuTone.Stack, new[]
                {
                    new MenuEntry("build.cue.add", "Add a cue after the standby", MenuScope.Stack, MenuTone.Stack)
                    {
                        Detail = "Numbered to fit, named 'New cue' — the settings column opens for it on the desk",
                        Wire = "CUE ADD",
                        Action = new ShowAction(ShowActionKind.CueAdd),
                    },
                    Build("build.cue.add.named", "Add a cue named…", "CUE ADD *", "After the standby, numbered to fit"),
                    Build("build.cue.delete", "Delete a cue…", "CUE DELETE *", "By number or name; refused while the stack is armed"),
                }) { Note = BuildNote });
                break;
            }
            case "Lower thirds":
            {
                var designs = d.Designs.Select(x => new MenuEntry("lt:" + x.Id, (x.IsDefault ? "★ " : "") + x.Name, MenuScope.Live, MenuTone.Live)
                {
                    Detail = x.OnAir ? "ON AIR" : x.InPreview ? "in the preview" : "On air now, with the show's default name",
                    Wire = $"LT {x.Name}",
                    Action = new ShowAction(ShowActionKind.LowerThirdShow, x.Name),
                    Menu = $"LT {x.Name}",
                    IsOn = x.OnAir,
                    Because = d.PrepMode ? "PREP mode — the show is not live." : "",
                }).ToList();
                if (designs.Count > 0) groups.Add(new MenuGroup("DESIGNS", MenuTone.Live, designs) { Note = LiveNote });
                var people = d.People.Select(x => new MenuEntry("person:" + x.Id, x.Name, MenuScope.Live, MenuTone.Live)
                {
                    Detail = Join(x.Trouble, x.Summary.Length > 0 ? x.Summary : "On air now, in the show's default design"),
                    Wire = $"PERSON {x.Word}",
                    Action = new ShowAction(ShowActionKind.LowerThirdShow, "", x.Word),
                    Menu = $"PERSON {x.Word}",
                    Because = d.PrepMode ? "PREP mode — the show is not live." : "",
                }).ToList();
                if (people.Count > 0) groups.Add(new MenuGroup("PEOPLE", MenuTone.Live, people) { Note = LiveNote });
                var presets = LowerThirds.LowerThirdPresets.Names.Concat(new[] { "Blank" }).Select(name => new MenuEntry("build.lt.new:" + name, name, MenuScope.Stack, MenuTone.Stack)
                {
                    Detail = "A new design from this preset, named…",
                    Wire = $"LT NEW * FROM {name}",
                    Action = new ShowAction(ShowActionKind.LowerThirdNew, name, "*"),
                }).ToList();
                groups.Add(new MenuGroup("BUILD", MenuTone.Stack, new[]
                {
                    Build("build.lt.new", "New lower third named…", "LT NEW *", "From the Clean preset; the Lower thirds page opens on it"),
                    new MenuEntry("build.lt.from", "New lower third from a preset…", MenuScope.Stack, MenuTone.Stack) { Detail = "Choose the preset, then the name", Children = presets },
                    new MenuEntry("build.lt.off", "Lower third off", MenuScope.Live, MenuTone.Live) { Detail = "Whatever is on screen leaves", Wire = "LT OFF", Action = new ShowAction(ShowActionKind.LowerThirdHide) },
                }) { Note = BuildNote });
                break;
            }
            case "Pattern":
            {
                var kinds = d.Kinds.Select(k => new MenuEntry("kind:" + k.Word, k.Label, MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = "The editing target's picture becomes this kind — in the preview",
                    Wire = $"PVW PATTERN {k.Word}",
                    Action = ControlProtocol.Parse($"PVW PATTERN {k.Word}").Action,
                }).ToList();
                groups.Add(new MenuGroup("KINDS", MenuTone.Preview, kinds) { Note = PreviewNote });
                if (d.Presets.Count > 0) groups.Add(new MenuGroup("PRESETS", MenuTone.Preview, PresetEntries(d, "PVW PRESET")) { Note = PreviewNote });
                groups.Add(new MenuGroup("BUILD", MenuTone.Stack, new[] { Build("build.preset.save", "Save the picture as a preset…", "PRESET SAVE *", "The editing target's picture into the Library, by name") }) { Note = BuildNote });
                break;
            }
            case "Library":
            case "Media":
            {
                if (d.Presets.Count > 0 && header == "Library") groups.Add(new MenuGroup("PRESETS", MenuTone.Preview, PresetEntries(d, "LIBRARY")) { Note = PreviewNote });
                var media = d.Media.Select(m => new MenuEntry("media:" + m.Id, m.Name, MenuScope.Preview, MenuTone.Preview)
                {
                    Detail = (m.IsVideo ? "a clip" : "a still") + " — onto the editing target's preview",
                    Wire = $"LIBRARY {m.Name}",
                    Action = new ShowAction(ShowActionKind.ScreenStageLibrary, "FOCUSED", m.Name),
                }).ToList();
                if (media.Count > 0) groups.Add(new MenuGroup("MEDIA", MenuTone.Preview, media) { Note = PreviewNote });
                if (header == "Media")
                {
                    groups.Add(new MenuGroup("THE CLIP", MenuTone.Live, new[]
                    {
                        new MenuEntry("video.restart", "Clip from the top", MenuScope.Live, MenuTone.Live) { Detail = "The clip on air restarts", Wire = "VIDEO RESTART", Action = new ShowAction(ShowActionKind.VideoRestart), Because = VideoClock.WhyNot(ShowActionKind.VideoRestart, d.Clip) },
                        new MenuEntry("video.end", "Clip to its end", MenuScope.Live, MenuTone.Live) { Detail = "The clip on air jumps to its last seconds", Wire = "VIDEO END", Action = new ShowAction(ShowActionKind.VideoToEnd), Because = VideoClock.WhyNot(ShowActionKind.VideoToEnd, d.Clip) },
                        new MenuEntry("video.pause", "Pause the clip", MenuScope.Live, MenuTone.Live) { Detail = "The clip on air holds where it is, silent, until Play — a playlist's clock and a stinger's ending hold with it", Wire = "VIDEO PAUSE", Action = new ShowAction(ShowActionKind.VideoPause), Because = VideoClock.WhyNot(ShowActionKind.VideoPause, d.Clip) },
                        new MenuEntry("video.play", "Play the clip on", MenuScope.Live, MenuTone.Live) { Detail = "A paused or stopped clip plays on from where it is held, and what held with it runs on", Wire = "VIDEO PLAY", Action = new ShowAction(ShowActionKind.VideoPlay), Because = VideoClock.WhyNot(ShowActionKind.VideoPlay, d.Clip) },
                        new MenuEntry("video.stop", "Stop the clip", MenuScope.Live, MenuTone.Live) { Detail = "Back to its top and held there until Play — the outputs stay on (a stinger's clip is put back by STINGER STOP)", Wire = "VIDEO STOP", Action = new ShowAction(ShowActionKind.VideoStop), Because = VideoClock.WhyNot(ShowActionKind.VideoStop, d.Clip) },
                    }) { Note = LiveNote });
                    // A layer's or a screen's own clip, by its key: the wire's lines, each disabled by the rule the wire refuses with.
                    var others = d.OtherClips.Take(OtherClipsShown).SelectMany(c =>
                    {
                        var toggle = c.Paused ? ShowActionKind.VideoPlay : ShowActionKind.VideoPause;
                        var at = $"{VideoClock.Times(c)} — the clip on air plays on untouched";
                        return new[]
                        {
                            ClipEntry(c, toggle, c.Paused ? "play" : "pause", c.Paused ? $"Play '{c.Name}' on" : $"Pause '{c.Name}'", at),
                            ClipEntry(c, ShowActionKind.VideoRestart, "restart", $"'{c.Name}' from the top", at),
                            ClipEntry(c, ShowActionKind.VideoStop, "stop", $"Stop '{c.Name}'", "Back to its top and held there until Play"),
                        };
                    }).ToList();
                    if (others.Count > 0)
                    {
                        var more = d.OtherClips.Count - OtherClipsShown;
                        groups.Add(new MenuGroup("OTHER CLIPS", MenuTone.Live, others) { Note = more > 0 ? $"{LiveNote} {more} more on the air: VIDEO … ON <key>, the key from STATE videos[]." : LiveNote });
                    }
                }
                break;
            }
            case "Overlays":
            case "Countdown":
            {
                var kinds = header == "Countdown" ? PreviewEdits.OverlayKinds.Where(k => k.Kind == "countdown") : PreviewEdits.OverlayKinds;
                groups.Add(new MenuGroup("OVERLAYS", MenuTone.Go, kinds.Select(k => new MenuEntry("overlay:" + k.Kind, k.Label, MenuScope.Go, MenuTone.Go)
                {
                    Detail = "Its own menu: on and off, where it sits, its words",
                    Menu = k.Kind.ToUpperInvariant(),
                    Route = new MenuRoute(header),
                }).ToList()));
                break;
            }
            case "Layers":
                groups.Add(new MenuGroup("LAYERS", MenuTone.Go, new[] { 1, 2 }.Select(i => new MenuEntry("layer:" + i, $"Layer {i}", MenuScope.Go, MenuTone.Go)
                {
                    Detail = "Its own menu: on and off, its source, its blend",
                    Menu = $"LAYER {i}",
                    Route = new MenuRoute("Layers"),
                }).ToList()));
                break;
            case "Screens":
            case "Multiview":
            {
                var screens = p.Screens.Select(x => new MenuEntry("screen:" + x.TargetId, x.Number.Length > 0 ? $"{x.Number} · {x.Title}" : x.Title, MenuScope.Go, MenuTone.Go)
                {
                    Detail = x.Words,
                    Menu = x.Number.Length > 0 ? $"SCREEN {x.Number}" : $"SCREEN {x.TargetId}",
                    Route = new MenuRoute("Screens", x.TargetId),
                    IsOn = x.Live,
                }).ToList();
                if (screens.Count > 0) groups.Add(new MenuGroup("SCREENS", MenuTone.Go, screens) { Note = "Each screen's own menu: its picture, its switches, its group." });
                groups.Add(new MenuGroup("THE PROGRAMME", MenuTone.Go, new[]
                {
                    new MenuEntry("screen:pgm", "The programme", MenuScope.Go, MenuTone.Go) { Detail = "The picture every screen without its own follows", Menu = "PGM", Route = new MenuRoute("Screens") },
                }));
                break;
            }
            case "Audio":
            {
                var tracks = p.Tracks.Select(t => new MenuEntry("track:" + t.Id, t.Name, MenuScope.Live, MenuTone.Live)
                {
                    Detail = "Plays now, through the routing matrix",
                    Wire = $"AUDIO PLAY {t.Name}",
                    Action = new ShowAction(ShowActionKind.AudioPlay, t.Name),
                }).ToList();
                if (tracks.Count > 0) groups.Add(new MenuGroup("TRACKS", MenuTone.Live, tracks) { Note = LiveNote });
                var music = p.Music.Select(m => new MenuEntry("music:" + m.Id, m.Name, MenuScope.Live, MenuTone.Live)
                {
                    Detail = "Break music, now",
                    Wire = $"MUSIC PLAY {m.Name}",
                    Action = new ShowAction(ShowActionKind.SpotifyPlay, m.Name),
                }).ToList();
                if (music.Count > 0) groups.Add(new MenuGroup("BREAK MUSIC", MenuTone.Live, music) { Note = LiveNote });
                groups.Add(new MenuGroup("SOUND", MenuTone.Live, new[]
                {
                    new MenuEntry("music.pause", "Break music — pause", MenuScope.Live, MenuTone.Live) { Detail = "The break music pauses", Wire = "MUSIC PAUSE", Action = new ShowAction(ShowActionKind.SpotifyPause) },
                    new MenuEntry("stopall", "STOP ALL", MenuScope.Live, MenuTone.Live) { Detail = "The track, the music, any VOG or stinger and the tone — never the outputs", Wire = "STOPALL", Action = new ShowAction(ShowActionKind.StopAll) },
                }) { Note = LiveNote });
                break;
            }
            case "Arcade":
            {
                var games = p.Games.Select(g => new MenuEntry("game:" + g.Id, g.Name, MenuScope.Live, MenuTone.Live)
                {
                    Detail = "Starts on the arcade source",
                    Wire = $"ARCADE START {g.Id}",
                    Action = new ShowAction(ShowActionKind.ArcadeStart, "", g.Id),
                }).ToList();
                if (games.Count > 0) groups.Add(new MenuGroup("GAMES", MenuTone.Live, games) { Note = LiveNote });
                groups.Add(new MenuGroup("THE ARCADE", MenuTone.Live, new[]
                {
                    new MenuEntry("arcade.stop", "Stop the game", MenuScope.Live, MenuTone.Live) { Detail = "Back to attract mode", Wire = "ARCADE STOP", Action = new ShowAction(ShowActionKind.ArcadeStop) },
                }) { Note = LiveNote });
                break;
            }
            case "Eye":
                groups.Add(new MenuGroup("THE EYE", MenuTone.Go, new[]
                {
                    new MenuEntry("eye.next", "Next problem", MenuScope.Go, MenuTone.Go) { Detail = "The Eye focuses the next thing that needs a look", Wire = "EYE NEXT", Action = new ShowAction(ShowActionKind.EyeNext), Route = new MenuRoute("Eye") },
                    new MenuEntry("eye.prev", "Previous problem", MenuScope.Go, MenuTone.Go) { Wire = "EYE PREV", Action = new ShowAction(ShowActionKind.EyePrev), Route = new MenuRoute("Eye") },
                    new MenuEntry("eye.reset", "Whole picture", MenuScope.Go, MenuTone.Go) { Detail = "The camera fits everything", Wire = "EYE RESET", Action = new ShowAction(ShowActionKind.EyeReset), Route = new MenuRoute("Eye") },
                    new MenuEntry("eye.replay", "Replay the record", MenuScope.Go, MenuTone.Go) { Detail = "The picture relit from the journal and the metrics file at an instant — the scrub bar on the Eye page; the rail stays on now", Wire = "EYE REPLAY ON", Action = new ShowAction(ShowActionKind.EyeReplay, "", "ON"), Route = new MenuRoute("Eye") },
                    new MenuEntry("eye.live", "Back to now", MenuScope.Go, MenuTone.Go) { Detail = "The replay closes; the page shows the picture of now", Wire = "EYE REPLAY OFF", Action = new ShowAction(ShowActionKind.EyeReplay, "", "OFF"), Route = new MenuRoute("Eye") },
                }));
                break;
            case "Assistant":
                groups.Add(new MenuGroup("ASK", MenuTone.Ask, new[]
                {
                    Ask("ask.show", "What should I check before the show?", "Looking at the show as it stands — the rig, the cue stack, the looks, the lower thirds and the machine — what should be checked before the doors open?", d),
                    Ask("ask.cues", "Walk me through the cue stack", "Read the caller's cue stack in order and say, for each cue, what it puts up and what could go wrong?", d),
                }));
                break;
        }
        var go = new List<MenuEntry>
        {
            new("go.page", p.IsCurrent ? "The desk is on this page" : "Open on the desk", MenuScope.Go, MenuTone.Go)
            {
                Detail = p.IsCurrent ? "" : $"The {p.Rail} rail turns to it",
                Route = new MenuRoute(header),
                Wire = "NAV " + header,
                Action = new ShowAction(ShowActionKind.NavPage, header),
                IsOn = p.IsCurrent,
            },
        };
        if (p.HasSettings)
        {
            go.Add(new MenuEntry("go.settings", p.SettingsOpen ? "Settings column — open" : "Settings column", MenuScope.Go, MenuTone.Go)
            {
                Detail = "The column beside the page, for the selected thing's settings",
                Route = new MenuRoute(header),
                Wire = "NAV SETTINGS TOGGLE",
                Action = new ShowAction(ShowActionKind.NavSettings, "", "TOGGLE"),
                IsOn = p.SettingsOpen,
            });
        }
        groups.Add(new MenuGroup("GO TO", MenuTone.Go, go));
        var subtitle = Join(p.Rail.Length > 0 ? $"{p.Rail} rail" : "", p.IsCurrent ? "the desk is here" : "", p.SettingsOpen ? "settings column open" : "");
        return WithMidi(d, new DeskMenu("page", header, header.ToUpperInvariant(), subtitle, MenuTone.Go, groups));
    }

    /// <summary>The show's looks as a page lists them: each fires on air, opens its own menu, and is ticked when it is the look on air.</summary>
    private static MenuGroup LooksGroup(DeskFacts d)
    {
        var looks = d.Looks.Select(l => new MenuEntry("look:" + l.Id, l.Name, MenuScope.Live, MenuTone.Live)
        {
            Detail = Join(l.OnAir ? "ON AIR" : "", l.InPreview ? "in the preview" : "", l.Hotkey > 0 ? $"F{l.Hotkey}" : "", "on air now, with the transition"),
            Wire = $"LOOK {l.Name}",
            Action = new ShowAction(ShowActionKind.ApplyLook, l.Name),
            Menu = $"LOOK {l.Name}",
            IsOn = l.OnAir,
            Because = d.PrepMode ? "PREP mode — the show is not live; looks land in the preview." : "",
        }).ToList();
        if (looks.Count == 0)
        {
            looks.Add(new MenuEntry("look:none", "No looks yet", MenuScope.Go, MenuTone.Go) { Detail = "Build a picture and save it as a look on the Looks page", Route = new MenuRoute("Looks") });
        }
        return new MenuGroup("LOOKS", MenuTone.Live, looks) { Note = LiveNote };
    }

    private static List<MenuEntry> PresetEntries(DeskFacts d, string verb) => d.Presets.Select(name => new MenuEntry("preset:" + name, name, MenuScope.Preview, MenuTone.Preview)
    {
        Detail = "Into the editing target's preview",
        Wire = $"{verb} {name}",
        Action = ControlProtocol.Parse($"{verb} {name}").Action,
    }).ToList();

    /// <summary>How many other clips the Media page's menu lists; the rest are reached by the wire's line, and the group's note says so.</summary>
    public const int OtherClipsShown = 3;

    /// <summary>One entry of OTHER CLIPS: a transport verb on the clip its key names, the wire's line as the wire writes it.</summary>
    private static MenuEntry ClipEntry(VideoReading clip, ShowActionKind kind, string word, string label, string detail)
    {
        var action = new ShowAction(kind, clip.Key);
        return new MenuEntry($"video.{word}:{clip.Key}", label, MenuScope.Live, MenuTone.Live) { Detail = detail, Wire = WireWriter.Line(action), Action = action, Because = VideoClock.WhyNot(kind, clip) };
    }

    /// <summary>A build verb that takes a text where its * is; the action is the line parsed with the * in place, so the kind is the line's.</summary>
    private static MenuEntry Build(string id, string text, string wire, string detail) => new(id, text, MenuScope.Stack, MenuTone.Stack)
    {
        Detail = detail,
        Wire = wire,
        Action = ControlProtocol.Parse(wire).Action,
    };

    private static MenuEntry Go(string id, string text, string page, string item = "")
        => new(id, text, MenuScope.Go, MenuTone.Go) { Route = new MenuRoute(page, item) };

    /// <summary>The Lower thirds page's route item that opens its export on a design or a person (their id after this prefix).</summary>
    public const string ExportRoute = "export:";

    /// <summary>The way to the page's export. It starts none and has no line: files are written by the hand at the desk, never by a remote one.</summary>
    private static MenuEntry Export(string id, string item, DeskFacts d)
        => Go(id, "Export as files", "Lower thirds", ExportRoute + item) with
        {
            Detail = "Opens the page's export, as a set of files and as a package. Nothing changes on air or in the show.",
            Because = d.IsNode ? "Files are the desk's to export." : "",
        };

    private static MenuEntry Ask(string id, string text, string question, DeskFacts d)
        => new(id, text, MenuScope.Ask, MenuTone.Ask)
        {
            Detail = "The facts go with the question; the answer comes to the Assistant page",
            Question = question,
            Because = d.AssistantReady ? "" : NeedKey,
        };

    private static string TransitionLabel(string words)
    {
        if (words.Length == 0) return "the show's default";
        var known = CueMenuEdits.Transitions.FirstOrDefault(t => string.Equals(t.Words, words, StringComparison.OrdinalIgnoreCase)).Label;
        return known is { Length: > 0 } ? known.ToLowerInvariant() : words;
    }

    private static string FollowLabel(int? seconds)
        => seconds is null ? "the caller presses GO" : seconds == 0 ? "at once" : $"after {CueMenuEdits.SecondsWords(seconds.Value)}";

    private static bool Same(double? a, double? b) => a is null && b is null || (a is { } x && b is { } y && Math.Abs(x - y) < 0.01);

    private static string Join(params string[] words) => string.Join(" · ", words.Where(w => w.Length > 0));

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
}
