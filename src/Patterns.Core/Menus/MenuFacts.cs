using Patterns.Core.LowerThirds;
using Patterns.Core.Services;
using System.Text.RegularExpressions;
using Patterns.Core.Model;

namespace Patterns.Core.Menus;

/// <summary>A look as a menu sees it.</summary>
public sealed record MenuLook(string Id, string Name, int Hotkey, bool OnAir, bool InPreview)
{
    /// <summary>The cues that recall it, by number — "used by 02.010, 05.030" on the entry.</summary>
    public IReadOnlyList<string> UsedBy { get; init; } = Array.Empty<string>();
}

/// <summary>A kind of picture: the enum's word (what the wire takes) and the desk's label.</summary>
public sealed record MenuKind(string Word, string Label);

/// <summary>A lower-third design as a menu sees it; <paramref name="Shapes"/> are the canvases it has a layout of its own for, beside the main one, null for none.</summary>
public sealed record MenuDesign(string Id, string Name, bool IsDefault, bool OnAir, bool InPreview, IReadOnlyList<LowerThirdShape>? Shapes = null)
{
    /// <summary>The package's release it was taken in from; null for one that was drawn here.</summary>
    public TitleOrigin? Origin { get; init; }

    /// <summary>What keeps another release out of its place, "" with nothing: whatever is on a screen stays as it is.</summary>
    public string Shown => OnAir ? "It is on air: take it off first." : InPreview ? "It is in the preview: take it off first." : "";

    public static MenuDesign Of(LowerThirdDesign d) => new(d.Id, d.Name, d.IsDefault, d.IsOnAir, d.IsInPreview, LowerThirdLayouts.ShapesOf(d)) { Origin = d.Origin };

    public bool Has(LowerThirdShape shape) => Shapes?.Contains(shape) ?? false;
}

/// <summary>A person of the lower-thirds library; <paramref name="Trouble"/> is what this machine found wrong with how their words draw, "" with nothing. It leads what a menu says of them and is in no question to the assistant.</summary>
public sealed record MenuPerson(string Id, string Name, string Summary, string Trouble = "")
{
    /// <summary>What a line calls them by, on the wire and on a deck: the name, or the word that is theirs alone when several people have it.</summary>
    public string Word { get; init; } = Name;

    /// <summary>They are on no contact sheet of a delivery package.</summary>
    public bool HoldBack { get; init; }

    /// <param name="standing">How the read the entry's words came from stands to the show: one the show has moved past is said as the last read's.</param>
    /// <param name="word">The library's word for them (<see cref="LowerThirds.LowerThirdsConfig.WordFor"/>); null for the name.</param>
    public static MenuPerson Of(LowerThirds.LowerThirdEntry entry, LowerThirds.NameStanding standing, string? word = null)
        => new(entry.Id, entry.Name, entry.Summary, entry.NameTrouble.Length > 0 && standing == LowerThirds.NameStanding.Reading ? LowerThirds.NameBand.AtLastRead + entry.NameTrouble : entry.NameTrouble) { Word = word ?? entry.Name, HoldBack = entry.HoldBack };
}

/// <summary>A picture of the media library a layer can take.</summary>
public sealed record MenuMedia(string Id, string Name, bool IsVideo);

/// <summary>
/// The desk's facts every menu reads: what is open, what is on air, what the show has to offer.
/// Pure data — the App gathers it from its services, the wire's MENU query from the same, a test
/// from nothing at all.
/// </summary>
public sealed record DeskFacts
{
    public bool SandboxOpen { get; init; }
    public bool PrepMode { get; init; }
    public bool AssistantReady { get; init; }
    /// <summary>A caller node: the stack and the pages, no wall and no preview of its own.</summary>
    public bool IsNode { get; init; }
    public string LookOnAirId { get; init; } = "";
    public string LookOnAirName { get; init; } = "";
    /// <summary>The look on air has been changed since it was recalled.</summary>
    public bool LookEdited { get; init; }
    public IReadOnlyList<MenuLook> Looks { get; init; } = Array.Empty<MenuLook>();
    public IReadOnlyList<string> Presets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<MenuKind> Kinds { get; init; } = DefaultKinds;
    public IReadOnlyList<MenuDesign> Designs { get; init; } = Array.Empty<MenuDesign>();
    public IReadOnlyList<MenuPerson> People { get; init; } = Array.Empty<MenuPerson>();
    public IReadOnlyList<MenuMedia> Media { get; init; } = Array.Empty<MenuMedia>();
    /// <summary>The show's transition in words — "dissolve · 800 ms" — for the cue menu's "show default" line.</summary>
    public string TransitionDefault { get; init; } = "";

    /// <summary>The preview picture's media source by its enum word ("Web") when the picture is a media picture; "" otherwise (round 63).</summary>
    public string PreviewSource { get; init; } = "";

    /// <summary>Round 67.6: what the next TAKE alone arrives by, in the operator's words ("WIPE LEFT 800 ms", "STING Whoosh"); "" for the show's own.</summary>
    public string NextTake { get; init; } = "";

    /// <summary>The same as the words after TAKE NEXT that set it, for the menu to mark the choice that is on.</summary>
    public string NextTakeWire { get; init; } = "";

    /// <summary>The video stings of the library, for the NEXT TRANSITION drawer.</summary>
    public IReadOnlyList<MenuSting> Stings { get; init; } = Array.Empty<MenuSting>();

    /// <summary>Round 73: the controls bound on the show's MIDI surfaces (the Interactive area's trigger rows read as bindings), for the MIDI drawer's ticks and words.</summary>
    public IReadOnlyList<MidiBinding> MidiBindings { get; init; } = Array.Empty<MidiBinding>();

    /// <summary>Round 73: a MIDI control surface is in the show (the Interactive page), so a learn has somewhere to listen.</summary>
    public bool HasMidiSurface { get; init; }

    /// <summary>Round 73: one of the surfaces is open now — a press will arrive.</summary>
    public bool MidiSurfaceOpen { get; init; }

    /// <summary>Round 73: the wire line MIDI learn is armed for now, "" when it is not.</summary>
    public string MidiLearning { get; init; } = "";

    /// <summary>
    /// Show Bus 1.3 §13.6.8: the linked Stagewatch whose certificate waits for a person's Trust — its card's id, its name and the
    /// certificate pinned at first use; null when none waits.
    /// </summary>
    public MenuTrust? StagewatchTrust { get; init; }

    /// <summary>G34: the Stagewatch link as the menus read it — on, which Stagewatch it dials, the stage's follow, what waits for a person.</summary>
    public MenuStagewatch Stagewatch { get; init; } = MenuStagewatch.Off;

    /// <summary>Round 97: the other show apps' cards as their menus read them — the Eye's card for an app reads the same entries.</summary>
    public IReadOnlyList<MenuShowApp> ShowApps { get; init; } = Array.Empty<MenuShowApp>();

    /// <summary>Show Bus 1.3 §13.16.5: the app links this desk accepted, so the Eye's node of one reads the Nodes page row's own entries.</summary>
    public IReadOnlyList<MenuAppLink> AppLinks { get; init; } = Array.Empty<MenuAppLink>();

    /// <summary>
    /// The clip on air as the transport reads it — null with none, and on a node. THE CLIP's entries
    /// are disabled by the rule the wire refuses with (<see cref="VideoClock.WhyNot"/>), in its words.
    /// </summary>
    public VideoReading? Clip { get; init; }

    /// <summary>
    /// The other clips the programme holds — a layer's, a screen's own — as the transport reads each by its key;
    /// empty with none, and on a node. OTHER CLIPS' entries send the wire's lines, VIDEO … ON &lt;key&gt;.
    /// </summary>
    public IReadOnlyList<VideoReading> OtherClips { get; init; } = Array.Empty<VideoReading>();

    /// <summary>
    /// Round 96 (Show Bus 1.3 §12): the windows Stagewatch granted this desk — the tile menus stage one on a PVW and put a ready one on
    /// air; an entry that cannot be chosen says why (not ready, no address). Empty with none, and on a node.
    /// </summary>
    public IReadOnlyList<MenuWindow> Windows { get; init; } = Array.Empty<MenuWindow>();

    public bool HasLookOnAir => LookOnAirId.Length > 0;

    public bool PreviewIsMedia => PreviewSource.Length > 0;

    /// <summary>Every kind of picture, its enum word and a readable label (the desk hands its own labels in when it has them).</summary>
    public static readonly IReadOnlyList<MenuKind> DefaultKinds = Enum.GetNames<PatternKind>()
        .Select(n => new MenuKind(n, Regex.Replace(n, "(?<=[a-z0-9])(?=[A-Z])", " ", RegexOptions.None, SafeRegex.Timeout).Replace("Color", "Colour")))
        .ToList();
}

/// <summary>A tile of the wall — a screen, a joined canvas, or the programme — as its menu sees it.</summary>
public sealed record ScreenFacts
{
    /// <summary>A screen id, a canvas key, or "" for the programme.</summary>
    public string TargetId { get; init; } = "";
    /// <summary>The wire's screen number (overview order), "" for a canvas or the programme.</summary>
    public string Number { get; init; } = "";
    public string Title { get; init; } = "";
    public bool IsCanvas { get; init; }
    public bool OnAir { get; init; }
    public bool Own { get; init; }
    public bool Locked { get; init; }
    public bool Armed { get; init; }
    public bool Enabled { get; init; }
    /// <summary>Showing something other than what the look on air asked for.</summary>
    public bool OffLook { get; init; }
    /// <summary>Holding a picture the preview put there that the audience has not seen.</summary>
    public bool Staged { get; init; }
    public bool IsMirror { get; init; }
    public bool Monitored { get; init; } = true;
    public bool Collapsed { get; init; }
    public string RoleBadge { get; init; } = "";
    /// <summary>
    /// Round 67.7: the group the screen is in — its role's word (main, confidence, info, repeater); "" for the
    /// programme, or a canvas whose screens are in different groups (<see cref="GroupsMixed"/>).
    /// </summary>
    public string Group { get; init; } = "";
    /// <summary>A canvas whose screens are in different groups.</summary>
    public bool GroupsMixed { get; init; }
    /// <summary>The words of the target a repeater repeats ("1 · Main wall"); "" when none is chosen.</summary>
    public string MirrorSource { get; init; } = "";
    /// <summary>The kind of picture the target shows now (the enum's word), "" when unknown.</summary>
    public string ShowingKind { get; init; } = "";

    /// <summary>Round 69: the output the screen's sound leaves by, as its label ("Info HDMI"); "" for none, or a canvas whose screens differ.</summary>
    public string SoundOut { get; init; } = "";
    /// <summary>The destination key behind <see cref="SoundOut"/> ("dev:Info HDMI"); "" for none.</summary>
    public string SoundOutKey { get; init; } = "";
    /// <summary>What the screen's sound is now, for the drawer's words ("the programme", "its own picture", "Main wall's picture (repeated)"); "" for a canvas.</summary>
    public string SoundSource { get; init; } = "";
    /// <summary>The outputs the sound may leave by — the matrix's destinations as (key, label): this machine's outputs, the show's NDI sends, the rows.</summary>
    public IReadOnlyList<(string Key, string Label)> SoundChoices { get; init; } = Array.Empty<(string, string)>();

    public bool IsProgram => TargetId.Length == 0;

    /// <summary>The wire's target for this tile: the screen number, else the id (a canvas key rides the action, not the wire).</summary>
    public string WireTarget => Number.Length > 0 ? Number : "";
}

/// <summary>A cue of the running order as its menu sees it.</summary>
public sealed record CueFacts
{
    public string Id { get; init; } = "";
    public string Number { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public bool IsStandby { get; init; }
    /// <summary>Why the cue cannot run ("" when it can).</summary>
    public string Problem { get; init; } = "";
    public string Summary { get; init; } = "";
    public string LookId { get; init; } = "";
    public string LookName { get; init; } = "";
    /// <summary>The look recall's transition words ("" = the show's default).</summary>
    public string Transition { get; init; } = "";
    public int? FollowSeconds { get; init; }
    public CueMark Mark { get; init; }
    public bool RequireConfirm { get; init; }
    public bool Ready { get; init; }
    /// <summary>The overlay steps the cue carries, by their ON kind.</summary>
    public IReadOnlySet<ShowActionKind> Overlays { get; init; } = new HashSet<ShowActionKind>();
    public bool CleanPicture { get; init; }
    public string LowerThirdDesignId { get; init; } = "";
    public string LowerThirdName { get; init; } = "";
    public double LowerThirdInAfter { get; init; }
    public double? LowerThirdOutAfter { get; init; }
    public bool IsClicker { get; init; }

    public bool HasLook => LookId.Length > 0;
    public bool HasLowerThird => LowerThirdDesignId.Length > 0;
    public bool IsBroken => Problem.Length > 0;
}

/// <summary>One of the two layers over the picture as its menu sees it.</summary>
public sealed record LayerFacts
{
    public int Index { get; init; } = 1;
    public bool Enabled { get; init; }
    public LayerSource Source { get; init; } = LayerSource.Image;
    /// <summary>What it shows, in words: the file's name, the feed, the screen.</summary>
    public string Words { get; init; } = "";
    public FitMode Fit { get; init; } = FitMode.Fill;
}

/// <summary>An overlay — the clock, the logo, the message, the PiP, the weather, the badge, the info chip, or the countdown — as its menu sees it.</summary>
public sealed record OverlayFacts
{
    /// <summary>clock · logo · message · pip · weather · badge · info · countdown.</summary>
    public string Kind { get; init; } = "clock";
    public string Label { get; init; } = "";
    public bool PreviewOn { get; init; }
    public bool AirOn { get; init; }
    /// <summary>The message's words, the countdown's label.</summary>
    public string Words { get; init; } = "";
    public Anchor9? Anchor { get; init; }
    public double CountdownMinutes { get; init; } = 5;
    public bool CountdownFollow { get; init; }

    public bool IsCountdown => Kind == "countdown";
}

/// <summary>A thing the RUN monitor can show: a screen (with its wire number) or a canvas.</summary>
public sealed record MonitorChoice(string TargetId, string Number, string Title)
{
    /// <summary>The wire's word for it: the number for a screen, the key for a canvas.</summary>
    public string Wire => Number.Length > 0 ? Number : TargetId;
}

/// <summary>The RUN surface's monitor as its menu reads it (round 62): what it shows now and what it could.</summary>
public sealed record MonitorFacts
{
    /// <summary>"" the main screen, "PGM" the programme, "OFF" hidden, else a target id.</summary>
    public string Current { get; init; } = "";
    /// <summary>The main screen's target id (the first Main-role screen, else the first screen); "" with no rig.</summary>
    public string MainTargetId { get; init; } = "";
    public string MainTitle { get; init; } = "";
    public IReadOnlyList<MonitorChoice> Choices { get; init; } = Array.Empty<MonitorChoice>();

    public bool IsOff => Current.Equals("OFF", StringComparison.OrdinalIgnoreCase);
    public bool IsProgram => Current.Equals("PGM", StringComparison.OrdinalIgnoreCase);
    public bool IsMain => Current.Length == 0;

    /// <summary>The target the monitor draws now: the main screen for "", null for the programme or hidden.</summary>
    public string? ShownTargetId => IsOff || IsProgram ? null : IsMain ? MainTargetId : Current;

    /// <summary>What it shows, in words.</summary>
    public string ShowingWords => IsOff ? "hidden" : IsProgram ? "the programme (PGM)"
        : IsMain ? (MainTitle.Length > 0 ? $"the main screen — {MainTitle}" : "the main screen")
        : Choices.FirstOrDefault(c => c.TargetId == Current)?.Title ?? Current;
}

/// <summary>A video sting of the library as the NEXT TRANSITION drawer lists it (round 67.6).</summary>
public sealed record MenuSting(string Id, string Name);

/// <summary>Round 74: a screen or a canvas as a page's menu lists it — the wire's number ("" for a canvas), the target id, the title, a line of words, and whether it is live.</summary>
public sealed record MenuScreen(string Number, string TargetId, string Title, string Words, bool Live);

/// <summary>Round 74: a cue of the caller's stack as the Cues page's menu lists it.</summary>
public sealed record MenuCue(string Id, string Number, string Name, bool Standby, string Problem);

/// <summary>Round 74: a thing named by id and name — a track of the audio playlist, a break-music entry, a game of the arcade.</summary>
public sealed record MenuThing(string Id, string Name);

/// <summary>
/// Round 74: a page of the rail as its menu sees it — the header, the rail and the hue from the
/// desk's one table, whether the desk is on it and whether its settings column is there and open,
/// and the things on it that the desk's facts do not already carry (screens, cues, tracks, music,
/// games). Looks, designs, people, presets, media and kinds come with <see cref="DeskFacts"/>.
/// </summary>
public sealed record PageFacts(string Header)
{
    public string Rail { get; init; } = "";
    public string Hue { get; init; } = "";
    /// <summary>The desk is on this page now.</summary>
    public bool IsCurrent { get; init; }
    /// <summary>The page has a settings column for its selection (the Cues, Screens, Lower thirds and Machine pages).</summary>
    public bool HasSettings { get; init; }
    /// <summary>The column is open now.</summary>
    public bool SettingsOpen { get; init; }
    public IReadOnlyList<MenuScreen> Screens { get; init; } = Array.Empty<MenuScreen>();
    public IReadOnlyList<MenuCue> Cues { get; init; } = Array.Empty<MenuCue>();
    public IReadOnlyList<MenuThing> Tracks { get; init; } = Array.Empty<MenuThing>();
    public IReadOnlyList<MenuThing> Music { get; init; } = Array.Empty<MenuThing>();
    public IReadOnlyList<MenuThing> Games { get; init; } = Array.Empty<MenuThing>();
}

/// <summary>
/// The Stagewatch link's key held back from a certificate no person pinned (Show Bus 1.3 §13.6.8): the linked app's id as its card
/// and the Eye name it, its name, and the certificate (sha256:…) a person compares on its screen before pressing Trust.
/// </summary>
public sealed record MenuTrust(string AppId, string Name, string Fingerprint);

/// <summary>
/// Round 96 (Show Bus 1.3 §12): a window Stagewatch granted this desk, as the menus offer it — its name, whether its page is ready to
/// go on air here and why not, where the air shows it ("" when nowhere), and the words a line names it by (<see cref="Line"/>: its
/// name, or <c>&lt;node&gt;/&lt;window&gt;</c> when two Stagewatches grant a window of that name).
/// </summary>
public sealed record MenuWindow(string Name, bool Ready, string Why, string Shown, string Key = "")
{
    /// <summary>What a line names the window by.</summary>
    public string Line => Key.Length > 0 ? Key : Name;
}

/// <summary>
/// G34 (Show Bus 1.3 §13.16.6): the Stagewatch link as the menus read it. <see cref="LinkedId"/> is the app id of the Stagewatch the
/// link dials now ("" when none); <see cref="Heard"/> the ids of the Stagewatches heard on the show network it could be linked to by id;
/// <see cref="Pending"/> a changed certificate (sha256:…) waiting for ACCEPT; <see cref="Floor"/> a floor a verified link recorded;
/// <see cref="BindTarget"/> the target (<c>node:&lt;id&gt;</c> or <c>addr:…</c>) the key is held back from by its binding, with its name.
/// </summary>
public sealed record MenuStagewatch
{
    public static readonly MenuStagewatch Off = new();

    public bool On { get; init; }
    public string LinkedId { get; init; } = "";
    public string LinkedName { get; init; } = "";
    public bool Follow { get; init; } = true;
    public IReadOnlyList<string> Heard { get; init; } = Array.Empty<string>();
    public string Pending { get; init; } = "";
    public bool Floor { get; init; }
    public string BindTarget { get; init; } = "";
    public string BindName { get; init; } = "";

    /// <summary>
    /// Show Bus 1.3 §13.16.6: the id of the node that answered LINK in the linked Stagewatch's place — the link refused as another id
    /// and waits for a person's <i>Accept new id</i>; "" while none does.
    /// </summary>
    public string OtherId { get; init; } = "";
}

/// <summary>
/// Show Bus 1.3 §13.5: one app key's row on the Nodes page as its menu reads it — its kid, the connector it speaks for, its scope, how
/// it was made and whether it was seen in clear. Never the key: the menu holds nothing a press could leak.
/// </summary>
public sealed record MenuAppKey(string Kid, string Bound, string Scope, string Made, bool ClearSeen)
{
    /// <summary>The row's facts from the kept key.</summary>
    public static MenuAppKey Of(AppKey key) => new(key.Kid, key.Bound, key.Scope, key.Made, key.ClearSeen is not null);
}

/// <summary>
/// Show Bus 1.3 §13.16.5: one app link this desk accepted, as its row's menu reads it — its lid, its connector and name, what proved
/// it, the kid a revoke reaches ("" for a code's link), its scope and light, whether it has ended, and whether this desk has told it its
/// last word (closing). Never a key or a proof.
/// </summary>
public sealed record MenuAppLink(string Lid, string Client, string Label, string Verified, string KeyKid, string Scope, string Mark, bool Ended, bool Told = false)
{
    /// <summary>The row's facts from the acceptor's list.</summary>
    public static MenuAppLink Of(AppLinkRow row) => new(row.Lid, row.Client, row.Label, row.Verified, row.KeyKid, row.Scope, row.Mark, row.Ended, row.Told);

    /// <summary>The connector's node id (the part of its <c>t:id</c> after the colon): its card on the Eye is <c>app:&lt;Id&gt;</c>.</summary>
    public string Id => Client.IndexOf(':', StringComparison.Ordinal) is var at and > 0 ? Client[(at + 1)..] : "";
}

/// <summary>Another show app's card on the Nodes page, as its menu reads it.</summary>
/// <param name="AddAsDevice">Round 97: a heard PlayMap no device of this desk's drives yet — its menu offers <i>Add as a device…</i>.</param>
/// <param name="DeviceId">Round 97: the device that drives it, "" for none — its menu opens it.</param>
public sealed record MenuShowApp(string Id, string KindLabel, string Name, string Line, bool Linked, bool AddAsDevice = false, string DeviceId = "")
{
    /// <summary>The card's facts as its menu reads them.</summary>
    public static MenuShowApp Of(ShowAppCard card) => new(card.Id, card.KindLabel, card.Name, card.Line, card.Linked, card.AddAsDevice, card.DeviceId) { Kind = card.Kind };

    /// <summary>Its hello's kind (§8: <c>main</c>, <c>playmap</c>…), "" where none is known — what a key made for it is bound to, with its id.</summary>
    public string Kind { get; init; } = "";
}
