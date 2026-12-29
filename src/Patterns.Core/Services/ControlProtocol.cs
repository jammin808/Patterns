using Patterns.Core.Model;

namespace Patterns.Core.Services;

/// <summary>
/// What a wire line is once parsed: a show action — the one vocabulary the desk's keys and a cue's
/// steps speak, run by the one executor — or one of the few things a wire says that is not an
/// action: a handshake (PING, HELLO), a query (STATUS, CUE LIST), or a line nobody understands.
/// The wire has no vocabulary of its own: a verb is a spelling of a <see cref="ShowActionKind"/>.
/// </summary>
public enum RemoteCommandKind
{
    /// <summary>A line the parser does not know; Text carries it for the ERR reply.</summary>
    Unknown,
    /// <summary>A show action; <see cref="RemoteCommand.Action"/> carries it.</summary>
    Action,
    Ping,
    /// <summary>STATUS — the show's state as JSON.</summary>
    Status,
    /// <summary>"HELLO FOH deck" — the connection names itself (Text); history reads "GO from FOH deck". Nothing runs.</summary>
    Hello,
    /// <summary>"AUTH &lt;token&gt;" — the connection presents the show's pairing token (Text). Answered by the port that holds the connection, never the router; nothing runs. Round 87: from this machine only.</summary>
    Auth,
    /// <summary>Round 87: "AUTH-PROOF &lt;hex&gt;" — the token proved against the connection's nonce (Text): HMAC-SHA256(token, nonce + HELLO name). Answered by the port; nothing runs.</summary>
    AuthProof,
    /// <summary>Round 87: NONCE — a fresh nonce for this connection's next AUTH-PROOF. Answered by the port.</summary>
    Nonce,
    /// <summary>Round 87: CONTEXT — this desk in Show Bus 1.1's shared shape (docs/SHOWBUS.md §6), for another app's assistant or Eye.</summary>
    Context,
    /// <summary>CUE LIST — the caller's stack as JSON rows.</summary>
    CueList,
    /// <summary>TWIN STATUS — the twin link's role, phase and words as JSON.</summary>
    TwinStatus,
    /// <summary>SHOWLOCK STATUS — what the show lock holds, as JSON.</summary>
    ShowLockStatus,
    /// <summary>CALIBRATE STATUS — the camera calibration: running, progress, solved, applied, the solution, as JSON.</summary>
    CalibrationStatus,
    /// <summary>NODES — every other Patterns heard on the beacon and what is linked, as JSON.</summary>
    NodesStatus,
    /// <summary>STAGE STATUS — the stage timer and the messages with their receipts, as JSON.</summary>
    StageStatus,
    /// <summary>ARCADE STATUS / GAMES / SCORES: the arcade node's state, its catalogue, its board — from the node itself, or through the desk from the nodes it hears.</summary>
    ArcadeStatus,
    /// <summary>PLAY STATUS / RESULTS / QUEUE: the audience room — from the hub itself, or through the desk from the hub it hears.</summary>
    PlayStatus,
    /// <summary>ASSISTANT ASK &lt;words&gt;: the desk's assistant, one question, the reply as JSON — a node's way to the one key on the desk.</summary>
    AssistantAsk,
    /// <summary>RIGDAY STATUS / ALIGN STATUS: the show-ready bar, the alignment game, Blend Quest, the streak — as JSON.</summary>
    RigDayStatus,
    /// <summary>MENU SCREEN 2 · MENU CUE 03.020 · MENU LOOK Walk-in · MENU LT Neon · MENU LAYER 1 · MENU CLOCK · MENU PGM · MENU PREVIEW: the right-click menu the desk would show, as JSON with each entry's wire line.</summary>
    Menu,
    /// <summary>SCREEN 2 SIGNAL (round 65): the screen's signal truth — design, requested, observed, result and the lines — as JSON; Text carries the screen's number.</summary>
    ScreenSignal,
    /// <summary>SCREEN 2 EDID (round 65.8): the EDID the planned screen presents — the plan, the timing, the bytes as base64 and hex, the hash, whether the display presents it — as JSON; Text carries the screen's number.</summary>
    ScreenEdid,
    /// <summary>RIG STATUS / RIG (round 65.9): the machine as Windows describes it, the commissioned rig and the drift from it, as JSON.</summary>
    RigStatus,
    /// <summary>COMMISSION / COMMISSION STATUS (round 65.10): the commissioning flow's seven stages, each with its light and its next step, as JSON.</summary>
    CommissionStatus,
    /// <summary>EYE / EYE STATUS (round 66): the God's Eye — every thing of the show with its place, light and words, every link with its light, the headline, the counts, the problems, the focus and the lens — as JSON.</summary>
    EyeStatus,
    /// <summary>EYE AT &lt;time&gt; (round 84): the God's Eye as the record has it at that instant — the journal's rows and the metrics file's sample relit over the structure of now — as JSON; Text carries the time. The operator's view is untouched.</summary>
    EyeAt,
    /// <summary>MIDI / MIDI STATUS (round 73): the MIDI surfaces, every control bound and the line learn waits for, as JSON.</summary>
    MidiStatus,
    /// <summary>NAV / NAV STATUS (round 74): the rails and pages, the desk's page, the settings column, the decks' whereabouts — as JSON.</summary>
    NavStatus,
    /// <summary>NAV DECK &lt;words&gt; (round 74): the deck says where its navigator is (Text); the port that holds the connection keeps it; nothing runs.</summary>
    NavDeck,
    /// <summary>RECORD ON / OFF (round 74): the connection asks for the desk's actions as ACTION lines while a deck records a button (Text = ON / OFF); the port keeps it; nothing runs.</summary>
    Record,
    /// <summary>
    /// STAGEWATCH / STAGEWATCH STATUS (G34): the Stagewatch link as STATE's <c>bus.stagewatch</c> row carries it — on, state, the
    /// link's record, <c>follow</c>, <c>pending</c> and <c>keyFor</c> — as JSON. The key is no field of it.
    /// </summary>
    StagewatchStatus,
    /// <summary>
    /// Show Bus 1.3 §13.6.4: <c>LINK &lt;offer&gt; &lt;t&gt; &lt;id&gt; &lt;cnonce&gt; &lt;kid&gt;</c> and <c>LINK PROOF &lt;64 hex&gt;</c> — a connector
    /// proving a key or the pairing token as a code, mutually and bound to the certificate this connection shows. Answered by the
    /// wire's port, which holds the connection's one proof; nothing runs. Text is the line after its verb.
    /// </summary>
    Link,
    /// <summary>
    /// Show Bus 1.3 §6: <c>CONTEXT POST &lt;json&gt;</c> — another app gives this desk its context over a verified PeerLink (Text is
    /// the JSON). Taken by the wire's port alone, ahead of the router, on a connection LINK verified with a key of scope <c>post</c>
    /// or above for the node it names (<see cref="ContextPost"/>); every other door refuses it. It writes the posted table and nothing
    /// else: no air, no take, no setting.
    /// </summary>
    ContextPost,
}

/// <summary>
/// A parsed remote command (a TCP line, HTTP /api/cmd, OSC through its map, the Companion module,
/// a device of the Interactive area, the management server): an action, a handshake or a query, or
/// the line as Unknown.
/// </summary>
public readonly record struct RemoteCommand(RemoteCommandKind Kind, ShowAction Action, string Text = "")
{
    public bool IsAction => Kind == RemoteCommandKind.Action;

    public static RemoteCommand Of(ShowAction action) => new(RemoteCommandKind.Action, action);
}

/// <summary>
/// The text command protocol shared by the TCP port (Bitfocus Companion generic TCP and the
/// Patterns Companion module), the web remote, OSC (through its map) and the devices. One command
/// per line; responses are "OK", "OK &lt;json&gt;" or "ERR &lt;reason&gt;". Pure parsing — unit
/// tested — straight into the show's own vocabulary: every verb here is a <see cref="ShowAction"/>
/// with its target and value as the executor reads them, so nothing between the wire and the
/// executor translates.
/// </summary>
public static class ControlProtocol
{
    /// <summary>
    /// The words after FADE / FADE UP: the seconds and the scope in either order, or one of them, or
    /// nothing. "2 SCREEN 2" and "SCREEN 2 2" both read as two seconds on screen 2; "SCREEN 2" alone
    /// is the show's time on screen 2 (the scope is tried whole before its last word is read as
    /// seconds, so the screen's number is never mistaken for a time); "2" alone is the rig. False
    /// when neither reading makes sense ("slowly", "SCREEN", three words that mean nothing).
    /// </summary>
    public static bool TryParseFadeWords(string text, out int ms, out FadeScope scope)
    {
        ms = 0;
        scope = FadeScope.Everything;
        var t = text.Trim();
        if (t.Length == 0) return true;
        var words = t.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // Seconds first, the scope after.
        if (TryParseSeconds(words[0], out var first) && FadeScope.Parse(string.Join(' ', words.Skip(1))) is { } after)
        {
            ms = first;
            scope = after;
            return true;
        }
        // The scope whole (SCREEN 2, CANVAS A, GROUP CONFIDENCE, FOCUSED…), the show's own time.
        if (FadeScope.Parse(t) is { } whole && !(words.Length == 1 && TryParseSeconds(words[0], out _)))
        {
            scope = whole;
            return true;
        }
        // The scope, then the seconds.
        if (words.Length >= 2 && TryParseSeconds(words[^1], out var last) && FadeScope.Parse(string.Join(' ', words[..^1])) is { } before)
        {
            ms = last;
            scope = before;
            return true;
        }
        return false;
    }

    /// <summary>"2", "2.5", "0", "1500ms", "" (the show's own time, 0): seconds into milliseconds; false for words.</summary>
    public static bool TryParseSeconds(string text, out int ms)
    {
        ms = 0;
        var t = text.Trim();
        if (t.Length == 0) return true;
        var inMs = t.EndsWith("ms", StringComparison.OrdinalIgnoreCase);
        if (inMs) t = t[..^2].Trim();
        else if (t.EndsWith("s", StringComparison.OrdinalIgnoreCase)) t = t[..^1].Trim();
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v < 0 || v > 600_000) return false;
        ms = (int)Math.Round(inMs ? v : v * 1000);
        return true;
    }

    /// <summary>"on" / "off" / "toggle" from ON / SHOW / 1 / TRUE, OFF / HIDE / 0 / FALSE, or nothing (a bare verb toggles).</summary>
    public static string SwitchWord(string text) => OverlayControl.SwitchWord(text);

    /// <summary>
    /// Round 79: a switch verb's word as its action — on / off / toggle in any of their spellings, or no word (a bare
    /// verb toggles). Any other word is refused as unknown, never read as the toggle: round 72.5's rule for the
    /// latches, now at the four overlay sites (CLOCK SECONDS / DATE, MESSAGE SCROLL, TICKER) that still fell through,
    /// where a misspelt OFF from a deck flipped the ticker the other way.
    /// </summary>
    private static RemoteCommand Switched(ShowActionKind kind, string word, string line)
        => word.Length == 0 || OverlayControl.IsSwitchWord(word) ? Act(kind, "", SwitchWord(word)) : Unknown(line);

    /// <summary>"5", "2.5", "2:30" (minutes:seconds), "90s", "5m", "5 min": minutes as a decimal; false for words, nothing, zero or over a day.</summary>
    public static bool TryParseMinutes(string text, out double minutes)
    {
        minutes = 0;
        var t = text.Trim();
        if (t.Length == 0) return false;
        if (t.Contains(':'))
        {
            var parts = t.Split(':');
            if (parts.Length != 2
                || !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m)
                || !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sec)
                || sec >= 60) return false;
            minutes = m + sec / 60.0;
            return minutes > 0 && minutes <= 24 * 60;
        }
        var inSeconds = false;
        foreach (var (suffix, seconds) in new[] { ("mins", false), ("min", false), ("m", false), ("secs", true), ("sec", true), ("s", true) })
        {
            if (!t.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            t = t[..^suffix.Length].Trim();
            inSeconds = seconds;
            break;
        }
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v <= 0) return false;
        minutes = inSeconds ? v / 60.0 : v;
        return minutes <= 24 * 60;
    }

    /// <summary>Minutes as the wire carries them: "5", "2.5", "1.333".</summary>
    private static string Minutes(double minutes) => minutes.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A clip verb's words after the verb, split at the first word ON: what is before it is the verb's own argument, and
    /// everything after it — as it stands, spaces and all — is the clip's key. With no ON the whole is the verb's own and
    /// the key is "" (the clip on air). False when ON is there and no key follows it: a key is never guessed.
    /// </summary>
    private static bool TrySplitOnKey(string rest, out string own, out string key)
    {
        var i = 0;
        while (i < rest.Length)
        {
            while (i < rest.Length && rest[i] == ' ') i++;
            var start = i;
            while (i < rest.Length && rest[i] != ' ') i++;
            if (i - start != 2 || !rest.AsSpan(start, 2).Equals("ON", StringComparison.OrdinalIgnoreCase)) continue;
            own = rest[..start].Trim();
            key = rest[i..].Trim();
            return key.Length > 0;
        }
        own = rest.Trim();
        key = "";
        return true;
    }

    /// <summary>Milliseconds the parser read as the action's seconds ("2", "1.5"); none for the show's own time.</summary>
    private static string Seconds(int ms) => ms > 0 ? (ms / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "";

    private static RemoteCommand Act(ShowActionKind kind, string target = "", string value = "") => RemoteCommand.Of(new ShowAction(kind, target, value));

    private static RemoteCommand Act(ShowActionKind kind, int number, string value = "")
        => Act(kind, number.ToString(System.Globalization.CultureInfo.InvariantCulture), value);

    private static RemoteCommand Query(RemoteCommandKind kind, string text = "") => new(kind, ShowAction.None, text);

    /// <summary>
    /// The staged words after a screen number or on their own: "PVW LOOK x", "PVW PRESET x",
    /// "PVW PATTERN k", "PVW PROGRAM", "PVW RESET", bare "PVW" (PREVIEW is the same). Null when the
    /// words do not start with PVW; a PVW with words the desk does not know is Unknown, never a
    /// toggle. On the programme target ("") a look is the whole look into the preview
    /// (ApplyLookToPreview) and PROGRAM or bare is what is on air into the preview (ScreenToPreview).
    /// </summary>
    private static RemoteCommand? StagedWords(string rest, string target)
    {
        var words = rest.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        if (!words[0].Equals("PVW", StringComparison.OrdinalIgnoreCase) && !words[0].Equals("PREVIEW", StringComparison.OrdinalIgnoreCase)) return null;
        var after = words.Length > 1 ? words[1].Trim() : "";
        if (after.Length == 0) return Act(ShowActionKind.ScreenToPreview, target);
        var parts = after.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var what = parts[0].ToUpperInvariant();
        var value = parts.Length > 1 ? parts[1].Trim() : "";
        var program = target.Length == 0;
        return what switch
        {
            "LOOK" when value.Length > 0 => program ? Act(ShowActionKind.ApplyLookToPreview, value) : Act(ShowActionKind.ScreenStageLook, target, value),
            "PRESET" when value.Length > 0 => Act(ShowActionKind.ScreenStagePreset, target, value),
            "PATTERN" when value.Length > 0 => Act(ShowActionKind.ScreenStagePattern, target, value),
            "LIBRARY" or "LIB" when value.Length > 0 => Act(ShowActionKind.ScreenStageLibrary, target, value),   // round 73: a Library tile
            "WINDOW" when value.Length > 0 => Act(ShowActionKind.ScreenStageWindow, target, value),           // round 96: a window a Stagewatch granted
            "PROGRAM" or "PGM" or "FOLLOW" or "AIR" when value.Length == 0 => program ? Act(ShowActionKind.ScreenToPreview, target) : Act(ShowActionKind.ScreenStageProgram, target),
            "RESET" or "BACK" when value.Length == 0 => Act(ShowActionKind.ScreenStageReset, target),
            _ => Unknown(rest),
        };
    }

    private static bool ArcadeGameWord(string word) => word is "PONG" or "SNAKE" or "BREAKOUT" or "1" or "2" or "3";

    private static RemoteCommand Unknown(string line) => Query(RemoteCommandKind.Unknown, line);

    /// <summary>
    /// One line into the show's vocabulary. The grammar is the wire's — GO and STOP kept as the
    /// outputs' frozen aliases, MUSIC with SPOTIFY as its alias, a bare CLOCK toggling — and what
    /// comes out is a <see cref="ShowAction"/> exactly as the desk's keys and a cue's steps make
    /// them: a number as its digits, a fade's length in seconds, a page's name as the target.
    /// </summary>
    public static RemoteCommand Parse(string line)
    {
        var s = line.Trim();
        if (s.Length == 0) return Unknown("");
        var parts = s.Split(' ', 2, StringSplitOptions.TrimEntries);
        var verb = parts[0].ToUpperInvariant();
        var arg = parts.Length > 1 ? parts[1] : "";

        switch (verb)
        {
            // GO and STOP stay accepted for the outputs so existing Generic-TCP buttons keep
            // working; new integrations should send OUTPUTS ON / OFF. Bare GO never fires a cue.
            case "GO": return Act(ShowActionKind.OutputsOn);
            case "STOP": return Act(ShowActionKind.OutputsOff);
            case "OUTPUTS":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.OutputsOn),
                    "OFF" => Act(ShowActionKind.OutputsOff),
                    _ => Unknown(s),
                };
            case "IDENTIFY": return Act(ShowActionKind.Identify);
            case "NEXT": return Act(ShowActionKind.PresenterNext);
            case "PREV": case "BACK": return Act(ShowActionKind.PresenterPrev);
            case "STATUS": return Query(RemoteCommandKind.Status);
            // Round 87: "PING <t1>" is the clock exchange (ClockPing); a bare PING is answered as before.
            case "PING": return Query(RemoteCommandKind.Ping, arg);
            case "NONCE": return arg.Length == 0 ? Query(RemoteCommandKind.Nonce) : Unknown(s);
            case "AUTH-PROOF": return arg.Length == 0 ? Unknown(s) : Query(RemoteCommandKind.AuthProof, arg);
            case "CONTEXT":
                if (arg.Length == 0 || arg.Equals("STATUS", StringComparison.OrdinalIgnoreCase)) return Query(RemoteCommandKind.Context);
                // Show Bus 1.3 §6: the JSON after POST, whole; an unknown word after CONTEXT stays unknown.
                if (arg.Split(' ', 2)[0].Equals("POST", StringComparison.OrdinalIgnoreCase)) return Query(RemoteCommandKind.ContextPost, arg.Length > 4 ? arg[4..].Trim() : "");
                return Unknown(s);
            // "STOPALL" as one token: an older build parses "STOP ALL" as STOP and closes the outputs.
            case "STOPALL": return Act(ShowActionKind.StopAll);
            case "HELLO": return arg.Length == 0 ? Unknown(s) : Query(RemoteCommandKind.Hello, arg);
            case "AUTH": return arg.Length == 0 ? Unknown(s) : Query(RemoteCommandKind.Auth, arg);
            // Show Bus 1.3 §13.6.4: the port reads the line whole (PeerLink.ReadLinkLine), so a word it does not know refuses it there.
            case "LINK": return Query(RemoteCommandKind.Link, arg);

            // The caller's stack: GO through the gate (the standby id the sender saw fences a stale
            // press), the standby moved or set, HOLD, ARM (a remote arms only when the Remote page
            // allows it — the executor's rule), and the list as a query.
            case "CUE":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "GO": return Act(ShowActionKind.CueGo, rest);
                    case "STANDBY":
                        return rest.ToUpperInvariant() switch
                        {
                            "" => Unknown(s),
                            "NEXT" => Act(ShowActionKind.CueStandby, "next"),
                            "PREV" or "BACK" => Act(ShowActionKind.CueStandby, "prev"),
                            _ => Act(ShowActionKind.CueStandby, rest),
                        };
                    case "HOLD":
                        return rest.ToUpperInvariant() switch
                        {
                            "ON" => Act(ShowActionKind.CueHoldOn),
                            "OFF" => Act(ShowActionKind.CueHoldOff),
                            _ => Unknown(s),
                        };
                    case "ARM":
                        return rest.ToUpperInvariant() switch
                        {
                            "ON" => Act(ShowActionKind.ListArm, "caller"),
                            "OFF" => Act(ShowActionKind.ListDisarm, "caller"),
                            _ => Unknown(s),
                        };
                    case "LIST": return Query(RemoteCommandKind.CueList);
                    // Round 74, the build verbs: a cue after the standby (or at the end), named; a cue removed by number, name or id.
                    case "ADD": case "NEW": return Act(ShowActionKind.CueAdd, "", rest);
                    case "DELETE": case "REMOVE": return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.CueDelete, "", rest);
                    default: return Unknown(s);
                }
            }

            // MUSIC is canonical; SPOTIFY is a frozen alias for the same reason GO/STOP are aliases
            // for OUTPUTS ON/OFF — a saved button must keep working.
            case "MUSIC":
            case "SPOTIFY":
            {
                if (arg.Length == 0) return Unknown(s);
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "PLAY":
                    case "RESUME":
                        if (rest.Length == 0) return Act(ShowActionKind.SpotifyPlay);
                        return int.TryParse(rest, out var pick)
                            ? Act(ShowActionKind.SpotifyPlay, pick)
                            : Act(ShowActionKind.SpotifyPlay, rest);
                    case "PAUSE":
                    case "STOP":
                        return Act(ShowActionKind.SpotifyPause);
                    case "NEXT":
                    case "SKIP":
                        return Act(ShowActionKind.SpotifyNext);
                    case "VOL":
                    case "VOLUME":
                        // The level rides the value as words — MUSIC VOL 0 is a real request; the range is
                        // checked by the executor so the operator reads a sentence, not "unknown command".
                        return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.SpotifyVolume, "", rest);
                    default:
                        // "MUSIC 3" / "MUSIC Interval bed" — by number or name, like STINGER.
                        return int.TryParse(what, out var n)
                            ? Act(ShowActionKind.SpotifyPlay, n)
                            : Act(ShowActionKind.SpotifyPlay, arg);
                }
            }

            // Round 72: a latch toggles on the bare verb or TOGGLE alone — any other word is refused as unknown, so a
            // misspelt ON or OFF from a deck or a script never flips the latch the other way.
            case "BLACKOUT":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.BlackoutOn),
                    "OFF" => Act(ShowActionKind.BlackoutOff),
                    "" or "TOGGLE" => Act(ShowActionKind.BlackoutToggle),
                    _ => Unknown(s),
                };

            case "LOOK":
            {
                if (arg.Length == 0) return Unknown(s);
                // Round 74, the build verbs: "LOOK SAVE <name>" (the preview as a look — saved anew, or the look of that
                // name updated), "LOOK UPDATE [name]" (from the preview; the look on air when no name), "LOOK DELETE <name>".
                // A look literally named Save, Update or Delete is reached by #n.
                var build = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var buildWhat = build[0].ToUpperInvariant();
                var buildRest = build.Length > 1 ? build[1].Trim() : "";
                if (buildWhat is "SAVE" or "STORE") return buildRest.Length == 0 ? Unknown(s) : Act(ShowActionKind.LookSave, "", buildRest);
                if (buildWhat is "UPDATE") return Act(ShowActionKind.LookUpdate, "", buildRest);
                if (buildWhat is "DELETE" or "REMOVE" or "FORGET") return buildRest.Length == 0 ? Unknown(s) : Act(ShowActionKind.LookDelete, "", buildRest);
                // "LOOK #3": the third look in the show's order — a bank key that follows the list as
                // looks are made, whatever their names and F-keys. The executor counts; "#0" is a name.
                if (arg.StartsWith('#') && int.TryParse(arg[1..], out var index) && index > 0)
                {
                    return Act(ShowActionKind.ApplyLook, arg);
                }
                return int.TryParse(arg, out var slot)
                    ? Act(ShowActionKind.ApplyLookHotkey, slot)
                    : Act(ShowActionKind.ApplyLook, arg);
            }

            case "SCREEN":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (sub.Length < 1 || !int.TryParse(sub[0], out var n)) return Unknown(s);
                var rest = sub.Length > 1 ? sub[1] : "";
                // "SCREEN 2 LOOK Sponsor": the look on that screen alone; "SCREEN 2 PROGRAM": the program again.
                if (rest.StartsWith("LOOK ", StringComparison.OrdinalIgnoreCase))
                {
                    var look = rest[5..].Trim();
                    return look.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenLook, n, look);
                }
                // "SCREEN 2 PRESET Walk-in": a saved pattern on that screen alone, live.
                if (rest.StartsWith("PRESET ", StringComparison.OrdinalIgnoreCase))
                {
                    var preset = rest[7..].Trim();
                    return preset.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenPreset, n, preset);
                }
                // "SCREEN 2 ROLE confidence": what the screen is for; "SCREEN 2 LABEL Stage left": its name on the desk (bare LABEL clears it).
                if (rest.StartsWith("ROLE ", StringComparison.OrdinalIgnoreCase))
                {
                    var role = rest[5..].Trim();
                    return role.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenRole, n, role);
                }
                // "SCREEN 2 GROUP confidence" (round 67.7): the same verb — the desk calls the role the screen's group.
                if (rest.StartsWith("GROUP ", StringComparison.OrdinalIgnoreCase))
                {
                    var group = rest[6..].Trim();
                    return group.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenRole, n, group);
                }
                if (rest.StartsWith("LABEL ", StringComparison.OrdinalIgnoreCase) || rest.Equals("LABEL", StringComparison.OrdinalIgnoreCase))
                {
                    return Act(ShowActionKind.ScreenLabel, n, rest.Length > 6 ? rest[6..].Trim() : "");
                }
                // "SCREEN 2 AUDIO Info HDMI" / "SCREEN 2 SOUND NDI Stream" (round 69): the output that screen's sound leaves by — the
                // route itself follows the picture; "SCREEN 2 AUDIO OFF" names none. Bare "SCREEN 2 AUDIO" is unknown: an output has a name.
                if (rest.StartsWith("AUDIO ", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("SOUND ", StringComparison.OrdinalIgnoreCase))
                {
                    var output = rest[6..].Trim();
                    return output.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenAudio, n, output);
                }
                // "SCREEN 2 SIGNAL 3840x2160 50 RGB 8 SDR" (round 65): the link's contract in words; bare "SCREEN 2 SIGNAL" reads the signal truth as JSON.
                if (rest.Equals("SIGNAL", StringComparison.OrdinalIgnoreCase))
                {
                    return Query(RemoteCommandKind.ScreenSignal, n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                // "SCREEN 2 EDID" (round 65.8): the EDID the planned screen presents, as JSON with the bytes.
                if (rest.Equals("EDID", StringComparison.OrdinalIgnoreCase))
                {
                    return Query(RemoteCommandKind.ScreenEdid, n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                if (rest.StartsWith("SIGNAL ", StringComparison.OrdinalIgnoreCase))
                {
                    var words = rest[7..].Trim();
                    return words.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenSignal, n, words);
                }
                // "SCREEN 2 RECEIVED 3840x2160 50 RGB 8" (round 65.11): what the far end says its input carries, in the
                // contract's words — the engineer's reading of the processor's panel; "SCREEN 2 RECEIVED CLEAR" forgets it.
                if (rest.Equals("RECEIVED", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                if (rest.StartsWith("RECEIVED ", StringComparison.OrdinalIgnoreCase))
                {
                    var said = rest[9..].Trim();
                    return said.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenReceived, n, said);
                }
                // "SCREEN 2 TESTROUTE ON" / "SCREEN 2 TEST ROUTE OFF" / bare "SCREEN 2 TESTROUTE" toggles (round 65.10): the
                // diagnostic profile (1080p50 RGB 8-bit SDR) stands in for the contract while the path is proven.
                {
                    var route = rest.Replace("TEST ROUTE", "TESTROUTE", StringComparison.OrdinalIgnoreCase);
                    if (route.Equals("TESTROUTE", StringComparison.OrdinalIgnoreCase)) return Act(ShowActionKind.ScreenTestRoute, n, "");
                    if (route.StartsWith("TESTROUTE ", StringComparison.OrdinalIgnoreCase))
                    {
                        var word = route[10..].Trim().ToUpperInvariant();
                        return word is "ON" or "OFF" ? Act(ShowActionKind.ScreenTestRoute, n, word) : Unknown(s);
                    }
                }
                // "SCREEN 2 WINDOW lobby" (round 96, Show Bus 1.3 §12): a window a Stagewatch granted to this desk on that screen alone,
                // live — taken only when its page is ready here; bare "SCREEN 2 WINDOW" names no window and is unknown.
                if (rest.StartsWith("WINDOW ", StringComparison.OrdinalIgnoreCase))
                {
                    var window = rest[7..].Trim();
                    return window.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenWindow, n, window);
                }
                // "SCREEN 2 PATTERN Grid": a kind of picture on that screen alone, live.
                if (rest.StartsWith("PATTERN ", StringComparison.OrdinalIgnoreCase))
                {
                    var kind = rest[8..].Trim();
                    return kind.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenPattern, n, kind);
                }
                // "SCREEN 2 PVW LOOK Walk-in" (PREVIEW is the same word): staged on that screen's PVW in the
                // preview — the audience sees nothing until CUT or TAKE. Bare "SCREEN 2 PVW" is → PVW: its
                // picture into the preview to edit.
                if (StagedWords(rest, n.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } staged) return staged;
                var action = rest.ToUpperInvariant();
                return action switch
                {
                    "ON" => Act(ShowActionKind.ScreenOn, n),
                    "OFF" => Act(ShowActionKind.ScreenOff, n),
                    "PROGRAM" or "PGM" or "FOLLOW" => Act(ShowActionKind.ScreenProgram, n),
                    // "SCREEN 2 TAKE" / "SCREEN 2 CUT" (round 63): the desk's preview to that screen alone, as its own picture — the tile's own keys.
                    "TAKE" => Act(ShowActionKind.ScreenTake, n),
                    "CUT" => Act(ShowActionKind.ScreenCut, n),
                    "LOOK" or "PRESET" or "ROLE" or "GROUP" or "PATTERN" or "AUDIO" or "SOUND" or "WINDOW" => Unknown(s),
                    "" or "TOGGLE" => Act(ShowActionKind.ScreenToggle, n),
                    _ => Unknown(s),                                                                  // round 72: no other word toggles
                };
            }

            case "LOCK":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (sub.Length < 1 || !int.TryParse(sub[0], out var n)) return Unknown(s);
                var action = sub.Length > 1 ? sub[1].ToUpperInvariant() : "TOGGLE";
                return action switch
                {
                    "ON" => Act(ShowActionKind.ScreenLock, n),
                    "OFF" => Act(ShowActionKind.ScreenUnlock, n),
                    "TOGGLE" => Act(ShowActionKind.ScreenLockToggle, n),
                    _ => Unknown(s),                                                                  // round 72: no other word toggles
                };
            }

            case "CANVAS":   // round 81: a joined canvas is a canvas — CANVAS A ON / OFF; GROUP A stays readable for the sheets written before
            case "GROUP":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (sub.Length < 2 || sub[0].Length == 0) return Unknown(s);
                var letter = sub[0].ToUpperInvariant();
                return sub[1].ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.CanvasOn, letter),
                    "OFF" => Act(ShowActionKind.CanvasOff, letter),
                    _ => Unknown(s),
                };
            }

            // The audio playlist: "AUDIO PLAY", "AUDIO PLAY 3", "AUDIO PLAY Walk-in", "AUDIO NEXT", "AUDIO PREV", "AUDIO VOL 80", "AUDIO STOP".
            case "AUDIO":
            case "TRACK":
            {
                var words = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = words.Length > 0 ? words[0].ToUpperInvariant() : "";
                var rest = words.Length > 1 ? words[1] : "";
                switch (what)
                {
                    case "PLAY":
                    case "RESUME":
                    case "START":
                        if (rest.Length == 0) return Act(ShowActionKind.AudioPlay);
                        return int.TryParse(rest, out var track) && track > 0
                            ? Act(ShowActionKind.AudioPlay, track)
                            : Act(ShowActionKind.AudioPlay, rest);
                    case "STOP":
                    case "OFF":
                        return Act(ShowActionKind.AudioStop);
                    case "NEXT":
                    case "SKIP":
                        return Act(ShowActionKind.AudioNext);
                    case "PREV":
                    case "PREVIOUS":
                    case "BACK":
                        return Act(ShowActionKind.AudioPrev);
                    case "VOL":
                    case "VOLUME":
                    case "LEVEL":
                        return int.TryParse(rest, out var level) && level is >= 0 and <= 125
                            ? Act(ShowActionKind.AudioVolume, "", rest)
                            : Unknown(s);
                    // The routing matrix: "AUDIO ROUTING ON|OFF|TOGGLE", "AUDIO ROUTE music TO Info HDMI [AT -6]",
                    // "AUDIO UNROUTE music FROM Info HDMI", "AUDIO VOG Info HDMI REPLACE|DUCK|LEAVE".
                    case "ROUTING":
                    case "MATRIX":
                        return rest.ToUpperInvariant() is "ON" or "OFF" or "TOGGLE" ? Act(ShowActionKind.AudioRouting, "", rest.ToLowerInvariant()) : Unknown(s);
                    // "AUDIO FOLLOW ON|OFF|TOGGLE" (round 69): the sound follows the picture — each screen's named output carries what its picture is.
                    case "FOLLOW":
                    case "FOLLOWS":
                        return rest.ToUpperInvariant() is "ON" or "OFF" or "TOGGLE" ? Act(ShowActionKind.AudioFollow, "", rest.ToLowerInvariant()) : Unknown(s);
                    case "ROUTE":
                    {
                        var to = rest.IndexOf(" TO ", StringComparison.OrdinalIgnoreCase);
                        if (to <= 0) return Unknown(s);
                        var source = rest[..to].Trim();
                        var value = rest[(to + 4)..].Trim();
                        if (source.Length == 0 || value.Length == 0) return Unknown(s);
                        var (_, db) = AudioRouting.ParseRouteValue(value);
                        return double.IsNaN(db) ? Unknown(s) : Act(ShowActionKind.AudioRoute, source, value);
                    }
                    case "UNROUTE":
                    {
                        var from = rest.IndexOf(" FROM ", StringComparison.OrdinalIgnoreCase);
                        if (from <= 0) return Unknown(s);
                        var source = rest[..from].Trim();
                        var destination = rest[(from + 6)..].Trim();
                        return source.Length == 0 || destination.Length == 0 ? Unknown(s) : Act(ShowActionKind.AudioUnroute, source, destination);
                    }
                    case "VOG":
                    {
                        var cut = rest.LastIndexOf(' ');
                        if (cut <= 0) return Unknown(s);
                        var destination = rest[..cut].Trim();
                        var mode = rest[(cut + 1)..].Trim();
                        return AudioRouting.TryParseVogMode(mode, out _) ? Act(ShowActionKind.AudioVogMode, destination, mode.ToLowerInvariant()) : Unknown(s);
                    }
                    default:
                        return Unknown(s);
                }
            }

            case "TONE":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.ToneOn),
                    "OFF" => Act(ShowActionKind.ToneOff),
                    _ => Unknown(s),
                };

            // The live duck is a latch like BLACKOUT: ON / OFF are explicit, the bare verb or TOGGLE toggles, any other word is refused (round 72).
            case "DUCK":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.DuckOn),
                    "OFF" => Act(ShowActionKind.DuckOff),
                    "" or "TOGGLE" => Act(ShowActionKind.DuckToggle),
                    _ => Unknown(s),
                };

            // A lower third by number (Lower thirds page order) or name; OFF / HIDE takes the one on air off;
            // "LT <design> WITH <person>" fills it from the library first (the person is the value).
            // Round 73: a Library tile onto the desk's editing target's preview — exactly what a click
            // on the Library page does, from a deck's key; "SCREEN n PVW LIBRARY x" and "PVW LIBRARY x"
            // name the target instead. A bare LIBRARY is a question nobody asked: Unknown.
            case "LIBRARY":
            case "LIB":
                return arg.Length == 0 ? Unknown(s) : Act(ShowActionKind.ScreenStageLibrary, "FOCUSED", arg);

            case "LOWERTHIRD":
            case "LT":
            {
                if (arg.Length == 0) return Unknown(s);
                if (arg.Equals("OFF", StringComparison.OrdinalIgnoreCase) || arg.Equals("HIDE", StringComparison.OrdinalIgnoreCase))
                {
                    return Act(ShowActionKind.LowerThirdHide);
                }
                if (arg.Equals("TAKE", StringComparison.OrdinalIgnoreCase)) return Act(ShowActionKind.LowerThirdTake);
                if (arg.Equals("UPDATE", StringComparison.OrdinalIgnoreCase)) return Act(ShowActionKind.LowerThirdUpdate);
                // Round 74, the build verb: "LT NEW <name> [FROM <preset>]" — a design from a preset, named. A design called New is reached by number.
                if (arg.StartsWith("NEW ", StringComparison.OrdinalIgnoreCase))
                {
                    var made = arg[4..].Trim();
                    var from = made.IndexOf(" FROM ", StringComparison.OrdinalIgnoreCase);
                    var newName = from >= 0 ? made[..from].Trim() : made;
                    var preset = from >= 0 ? made[(from + 6)..].Trim() : "";
                    return newName.Length == 0 ? Unknown(s) : Act(ShowActionKind.LowerThirdNew, preset, newName);
                }
                if (arg.Equals("NEW", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                // "LT SWAP <title> WITH <release>": another release of the title's package in its place, by its number or that title's name. The last WITH parts the two: a title's name may hold the word. A design called Swap is reached by number.
                if (arg.StartsWith("SWAP ", StringComparison.OrdinalIgnoreCase) || arg.Equals("SWAP", StringComparison.OrdinalIgnoreCase))
                {
                    var said = arg[4..];
                    var at = said.LastIndexOf(" WITH ", StringComparison.OrdinalIgnoreCase);
                    var title = at < 0 ? "" : said[..at].Trim();
                    var release = at < 0 ? "" : said[(at + 6)..].Trim();
                    return title.Length == 0 || release.Length == 0 ? Unknown(s) : Act(ShowActionKind.LowerThirdSwap, title, release);
                }
                // The sign-off flow: "LT PREVIEW <design> [WITH <person>]", "LT PREVIEW WITH <person>", "LT PREVIEW OFF".
                var preview = arg.StartsWith("PREVIEW", StringComparison.OrdinalIgnoreCase) ? 7
                            : arg.StartsWith("PVW", StringComparison.OrdinalIgnoreCase) ? 3 : 0;
                if (preview > 0 && (arg.Length == preview || arg[preview] == ' '))
                {
                    var rest = arg[preview..].Trim();
                    if (rest.Length == 0) return Unknown(s);
                    if (rest.Equals("OFF", StringComparison.OrdinalIgnoreCase) || rest.Equals("CLEAR", StringComparison.OrdinalIgnoreCase) || rest.Equals("HIDE", StringComparison.OrdinalIgnoreCase))
                    {
                        return Act(ShowActionKind.LowerThirdPreviewOff);
                    }
                    if (rest.Equals("WITH", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                    if (rest.StartsWith("WITH ", StringComparison.OrdinalIgnoreCase))
                    {
                        var who = rest[5..].Trim();
                        return who.Length == 0 ? Unknown(s) : Act(ShowActionKind.LowerThirdPreview, "", who);
                    }
                    if (rest.EndsWith(" WITH", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                    var pw = rest.IndexOf(" WITH ", StringComparison.OrdinalIgnoreCase);
                    var pDesign = pw >= 0 ? rest[..pw].Trim() : rest;
                    var pPerson = pw >= 0 ? rest[(pw + 6)..].Trim() : "";
                    if (pDesign.Length == 0 || (pw >= 0 && pPerson.Length == 0)) return Unknown(s);
                    return int.TryParse(pDesign, out var pn)
                        ? Act(ShowActionKind.LowerThirdPreview, pn, pPerson)
                        : Act(ShowActionKind.LowerThirdPreview, pDesign, pPerson);
                }
                if (arg.EndsWith(" WITH", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                // Round 73, the timed forms: "LT <design> FOR <seconds>" (this run's hold; 0 or STAY = until hidden),
                // "LT <design> STAY" (this run stays), "LT <design> HOLD <seconds|STAY>" (the design's own hold, saved).
                var hold = arg.IndexOf(" HOLD ", StringComparison.OrdinalIgnoreCase);
                if (hold >= 0)
                {
                    var design = arg[..hold].Trim();
                    var words = arg[(hold + 6)..].Trim();
                    return design.Length == 0 || !Patterns.Core.LowerThirds.LowerThirdHolds.TryParse(words, out _) ? Unknown(s) : Act(ShowActionKind.LowerThirdHold, design, words);
                }
                var forAt = arg.IndexOf(" FOR ", StringComparison.OrdinalIgnoreCase);
                if (forAt >= 0)
                {
                    var design = arg[..forAt].Trim();
                    var words = arg[(forAt + 5)..].Trim();
                    return design.Length == 0 || !Patterns.Core.LowerThirds.LowerThirdHolds.TryParse(words, out _) ? Unknown(s) : Act(ShowActionKind.LowerThirdShowFor, design, words);
                }
                if (arg.EndsWith(" STAY", StringComparison.OrdinalIgnoreCase))
                {
                    var design = arg[..^5].Trim();
                    return design.Length == 0 ? Unknown(s) : Act(ShowActionKind.LowerThirdShowFor, design, "STAY");
                }
                var with = arg.IndexOf(" WITH ", StringComparison.OrdinalIgnoreCase);
                if (with >= 0)
                {
                    var design = arg[..with].Trim();
                    var person = arg[(with + 6)..].Trim();
                    return design.Length == 0 || person.Length == 0
                        ? Unknown(s)
                        : Act(ShowActionKind.LowerThirdShow, design, person);
                }
                return int.TryParse(arg, out var lower)
                    ? Act(ShowActionKind.LowerThirdShow, lower)
                    : Act(ShowActionKind.LowerThirdShow, arg);
            }

            // The web page on air — or the one "ON <page>" names (the target): a key chord or a page action, a click,
            // typed text, a reload, another address (the value). "WEB NEXT" is "WEB KEY NEXT"; PAGE is an alias of WEB.
            case "WEB":
            case "PAGE":
            {
                if (arg.Length == 0) return Unknown(s);
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "KEY":
                    case "PRESS":
                    case "ACTION":
                    {
                        var (value, page) = SplitOn(rest);
                        return value.Length == 0 ? Unknown(s) : Act(ShowActionKind.WebKey, page, value);
                    }
                    case "CLICK":
                    {
                        var (value, page) = SplitOn(rest);
                        return value.Length == 0 ? Unknown(s) : Act(ShowActionKind.WebClick, page, value);
                    }
                    case "TYPE":
                        // The text is the text, spaces and all — no "ON <page>" here: typing goes to the page on air.
                        return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.WebType, "", rest);
                    case "RELOAD":
                    case "REFRESH":
                    {
                        var page = rest.StartsWith("ON ", StringComparison.OrdinalIgnoreCase) ? rest[3..].Trim() : rest;
                        return Act(ShowActionKind.WebReload, page);
                    }
                    case "OPEN":
                    case "GO":
                    case "NAVIGATE":
                    {
                        var (value, page) = SplitOn(rest);
                        return value.Length == 0 ? Unknown(s) : Act(ShowActionKind.WebOpen, page, value);
                    }
                    // The armed web VT: "WEB ARM" (at the mark, else where the player is), "WEB ARM 1:23", "WEB ARM OFF",
                    // "WEB DISARM", "WEB MARK" (where the player is), "WEB MARK 1:23" — each "ON <page>" or the page on air.
                    case "ARM":
                    case "MARK":
                    {
                        var (value, page) = SplitOn(rest);
                        if (!WebVt.IsValidValue(value)) return Unknown(s);
                        return Act(what == "ARM" ? ShowActionKind.WebArm : ShowActionKind.WebMark, page, value);
                    }
                    case "DISARM":
                    {
                        var page = rest.StartsWith("ON ", StringComparison.OrdinalIgnoreCase) ? rest[3..].Trim() : rest;
                        return Act(ShowActionKind.WebArm, page, "off");
                    }
                    default:
                    {
                        // "WEB NEXT", "WEB PLAY ON youtube", "WEB Ctrl+Shift+F5": an action word or a key as the verb.
                        var (value, page) = SplitOn(arg);
                        return value.Length == 0 ? Unknown(s) : Act(ShowActionKind.WebKey, page, value);
                    }
                }
            }

            // The deck on air: "DECK NEXT", "DECK PREV", "DECK FIRST", "DECK LAST", "DECK PAGE 5", "DECK 5". PDF / SLIDES are aliases.
            case "DECK":
            case "PDF":
            case "SLIDES":
            {
                if (arg.Length == 0) return Unknown(s);
                var word = arg.StartsWith("PAGE ", StringComparison.OrdinalIgnoreCase) ? arg[5..].Trim() : arg;
                if (!Decks.TryParsePage(word, out var page, out var which)) return Unknown(s);
                return which switch
                {
                    "next" => Act(ShowActionKind.DeckNext),
                    "prev" => Act(ShowActionKind.DeckPrev),
                    "first" or "last" => Act(ShowActionKind.DeckPage, "", which),
                    _ => Act(ShowActionKind.DeckPage, "", page.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                };
            }

            // The clip on air: "VIDEO END", "VIDEO END 5", "VT END", "VIDEO RESTART", "CLIP START" — the rehearsal's skip and the top;
            // "VIDEO PLAY", "VIDEO PAUSE", "VIDEO SEEK 1:23", "VIDEO SEEK END 5", "VIDEO STOP" — the clip's transport.
            // VIDEO STOP is the clip's stop and nothing else: bare STOP stays OUTPUTS OFF.
            // "… ON <key>" names another clip the programme holds by its key from STATE videos[]: "VIDEO PAUSE ON vid:C:\clips\b roll.mp4",
            // "VIDEO SEEK 83 ON vid:…". The key is the rest of the line, as it stands — a path holds spaces — and is the action's target.
            case "VIDEO":
            case "VT":
            case "CLIP":
            {
                if (arg.Length == 0) return Unknown(s);
                var words = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (!TrySplitOnKey(words.Length > 1 ? words[1] : "", out var own, out var clip)) return Unknown(s);
                switch (words[0].ToUpperInvariant())
                {
                    case "END":
                    case "LAST":
                    case "OUT":
                    case "TAIL":
                    {
                        if (!TryParseSeconds(own, out var ms)) return Unknown(s);
                        return Act(ShowActionKind.VideoToEnd, clip, Seconds(ms));
                    }
                    case "RESTART":
                    case "START":
                    case "TOP":
                    case "BEGIN":
                    case "REWIND":
                        return own.Length == 0 ? Act(ShowActionKind.VideoRestart, clip) : Unknown(s);
                    case "PLAY":
                    case "RESUME":
                        return own.Length == 0 ? Act(ShowActionKind.VideoPlay, clip) : Unknown(s);
                    case "PAUSE":
                    case "HOLD":
                        return own.Length == 0 ? Act(ShowActionKind.VideoPause, clip) : Unknown(s);
                    case "STOP":
                        return own.Length == 0 ? Act(ShowActionKind.VideoStop, clip) : Unknown(s);
                    case "SEEK":
                    case "GOTO":
                    case "AT":
                    {
                        if (!VideoClock.TryParseSeek(own, out _, out _)) return Unknown(s);
                        return Act(ShowActionKind.VideoSeek, clip, own);
                    }
                    default:
                        return Unknown(s);
                }
            }

            // A line to a device of the Interactive area: "DEVICE Arduino RELAY 1", "DEVICE * PING", "SEND pi SHOW 3" — the device is the target, the line the value.
            case "DEVICE":
            case "SEND":
            {
                var split = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (split.Length < 2) return Unknown(s);
                return Act(ShowActionKind.DeviceSend, split[0], split[1]);
            }

            // The Install page: an announcement by name or as words, an advert by name, the schedule's switch.
            case "ANNOUNCE":
            case "ANNOUNCEMENT":
            {
                if (arg.Length == 0) return Unknown(s);
                return arg.ToUpperInvariant() is "OFF" or "STOP" or "END"
                    ? Act(ShowActionKind.AnnounceOff)
                    : Act(ShowActionKind.Announce, "", arg);
            }
            case "ADVERT":
            case "AD":
            {
                if (arg.Length == 0) return Unknown(s);
                if (arg.ToUpperInvariant() is "OFF" or "STOP" or "SKIP" or "END") return Act(ShowActionKind.AdvertOff);
                return int.TryParse(arg, out var advert)
                    ? Act(ShowActionKind.AdvertPlay, advert)
                    : Act(ShowActionKind.AdvertPlay, arg);
            }
            case "SCHEDULE":
                return arg.ToUpperInvariant() switch
                {
                    "ON" or "START" or "RUN" => Act(ShowActionKind.ScheduleOn),
                    "OFF" or "STOP" or "HOLD" => Act(ShowActionKind.ScheduleOff),
                    _ => Unknown(s),
                };

            // Remote administration: the passcode rides the line, the gate decides.
            case "UPDATE":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (sub[0].ToUpperInvariant() != "APPLY") return Unknown(s);
                return Act(ShowActionKind.UpdateApply, sub.Length > 1 ? sub[1] : "");
            }
            case "RESTART":
                return Act(ShowActionKind.Restart, arg);

            // The overlays from a remote — the clock, the message, the countdown, the logo, the PiP: ON / OFF explicit, a bare verb toggles.
            case "CLOCK":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "": case "TOGGLE": return Act(ShowActionKind.ClockToggle);
                    case "ON": case "SHOW": return Act(ShowActionKind.ClockOn);
                    case "OFF": case "HIDE": return Act(ShowActionKind.ClockOff);
                    case "12": case "12H": case "24": case "24H": return Act(ShowActionKind.ClockFormat, "", what[..2]);
                    case "SECONDS": case "SECS": return Switched(ShowActionKind.ClockSeconds, rest, s);
                    case "DATE": return Switched(ShowActionKind.ClockDate, rest, s);
                    default: return Unknown(s);
                }
            }
            case "MESSAGE":
            case "MSG":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "": case "TOGGLE": return Act(ShowActionKind.MessageToggle);
                    case "ON": case "SHOW": return Act(ShowActionKind.MessageOn, "", rest);
                    case "OFF": case "HIDE": return Act(ShowActionKind.MessageOff);
                    case "SCROLL": return Switched(ShowActionKind.MessageScroll, rest, s);
                    case "TEXT": return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.MessageOn, "", rest);
                    default: return Act(ShowActionKind.MessageOn, "", arg);   // "MESSAGE Doors open at 7": the words, and on
                }
            }
            case "TICKER":
                return Switched(ShowActionKind.MessageScroll, arg, s);
            case "COUNTDOWN":
            case "TIMER":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    // A bare COUNTDOWN flips it, the way a bare CLOCK, MESSAGE, LOGO or PIP does:
                    // one key on a phone or a Stream Deck turns it on and off again.
                    case "": case "TOGGLE": return Act(ShowActionKind.CountdownToggle);
                    case "STOP": case "OFF": case "HIDE": case "CLEAR": return Act(ShowActionKind.CountdownStop);
                    // The stage timer's own: a pause that keeps what is left, the resume, seconds either way, a flash.
                    case "PAUSE": case "HOLD": return Act(ShowActionKind.TimerPause);
                    case "RESUME": case "CONTINUE": case "UNPAUSE": return Act(ShowActionKind.TimerResume);
                    case "ADD": case "PLUS": return StageTimer.ParseSeconds(rest) is { } plus ? Act(ShowActionKind.TimerAdd, "", plus >= 0 ? $"+{plus:0}" : $"{plus:0}") : Unknown(s);
                    case "MINUS": case "SUB": case "LESS": return StageTimer.ParseSeconds(rest) is { } minus ? Act(ShowActionKind.TimerAdd, "", $"-{Math.Abs(minus):0}") : Unknown(s);
                    case "FLASH": case "BLINK": return Act(ShowActionKind.TimerFlash);
                    case "START": case "ON": case "GO":
                        return rest.Length == 0 ? Act(ShowActionKind.CountdownStart)
                             : TryParseMinutes(rest, out var started) ? Act(ShowActionKind.CountdownStart, "", Minutes(started))
                             : Unknown(s);
                    case "TO": case "AT": case "UNTIL":
                        return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.CountdownTo, "", rest);
                    case "LABEL": case "TEXT": case "TITLE":
                        return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.CountdownLabel, "", rest);
                    case "FOLLOW": case "PLAN":
                        return rest.ToUpperInvariant() switch
                        {
                            "" or "ON" or "1" or "PLAN" => Act(ShowActionKind.CountdownFollow, "", "on"),
                            "OFF" or "0" => Act(ShowActionKind.CountdownFollow, "", "off"),
                            _ => Unknown(s),
                        };
                    default:
                        // TIMER +60 / TIMER -30: seconds onto what is left; else a bare number of minutes starts it.
                        if (what.Length > 0 && (what[0] == '+' || what[0] == '-') && StageTimer.ParseSeconds(what) is { } nudge) return Act(ShowActionKind.TimerAdd, "", nudge >= 0 ? $"+{nudge:0}" : $"{nudge:0}");
                        return TryParseMinutes(arg, out var bare) ? Act(ShowActionKind.CountdownStart, "", Minutes(bare)) : Unknown(s);
                }
            }
            case "PLAN":
            {
                // PLAN SHIFT +2:00 / PLAN SHIFT -30 / PLAN RESUME / PLAN CATCHUP: the day's slip, as the Run surface's buttons do it.
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "SHIFT": case "SLIP": case "MOVE":
                        return CueTiming.ParseDelta(rest) is { } delta ? Act(ShowActionKind.PlanShift, "", CueTiming.FormatDeltaExact(delta)) : Unknown(s);
                    case "RESUME": case "NOW":
                        return Act(ShowActionKind.PlanResume);
                    case "CATCHUP": case "CATCH":
                        return Act(ShowActionKind.PlanCatchUp);
                    default:
                        return what.Length > 0 && (what[0] == '+' || what[0] == '-') && CueTiming.ParseDelta(arg) is { } bare ? Act(ShowActionKind.PlanShift, "", CueTiming.FormatDeltaExact(bare)) : Unknown(s);
                }
            }
            case "LOGO":
                return arg.ToUpperInvariant() switch
                {
                    "ON" or "SHOW" => Act(ShowActionKind.LogoOn),
                    "OFF" or "HIDE" => Act(ShowActionKind.LogoOff),
                    "" or "TOGGLE" => Act(ShowActionKind.LogoToggle),
                    _ => Unknown(s),
                };
            case "PIP":
                return arg.ToUpperInvariant() switch
                {
                    "ON" or "SHOW" => Act(ShowActionKind.PipOn),
                    "OFF" or "HIDE" => Act(ShowActionKind.PipOff),
                    "" or "TOGGLE" => Act(ShowActionKind.PipToggle),
                    _ => Unknown(s),
                };
            case "OVERLAYS":
                return arg.ToUpperInvariant() is "OFF" or "CLEAR" or "NONE" ? Act(ShowActionKind.OverlaysOff) : Unknown(s);
            // "PVW PATTERN Grid" / "PVW PRESET Walk-in" / "PVW RESET" / "PVW LOOK Walk-in" / "PVW PROGRAM" / bare "PVW":
            // the programme's picture in the preview — a kind, a preset, the look on air back, the whole look, or
            // what is on air to edit. Nothing here changes what the audience sees; CUT or TAKE does.
            case "PVW":
            case "PREVIEW":
                return StagedWords("PVW " + arg, "") ?? Unknown(s);
            // "PATTERN Grid" / "PATTERN LED wall": the kind of picture on air, by its name (spaces ignored).
            // "PRESET Walk-in": a pattern saved on the Pattern page, back into the picture being edited.
            case "PRESET":
            {
                if (arg.Length == 0) return Unknown(s);
                // Round 74: "PRESET SAVE <name>" — the editing target's picture into the Library; a preset named Save is reached through the Library.
                if (arg.StartsWith("SAVE ", StringComparison.OrdinalIgnoreCase)) return Act(ShowActionKind.PresetSave, "", arg[5..].Trim());
                if (arg.Equals("SAVE", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                return Act(ShowActionKind.PatternPreset, "", arg);
            }
            case "PATTERN":
                return arg.Trim().Length == 0 ? Unknown(s) : Act(ShowActionKind.PatternKind, "", arg.Trim());

            // The weather chip: ON / OFF / TOGGLE (a bare verb toggles), or a view — now, day, tomorrow. FORECAST is an alias.
            case "WEATHER":
            case "FORECAST":
            {
                var w = arg.Trim();
                return w.ToUpperInvariant() switch
                {
                    "ON" or "SHOW" => Act(ShowActionKind.WeatherOn),
                    "OFF" or "HIDE" => Act(ShowActionKind.WeatherOff),
                    "" or "TOGGLE" => Act(ShowActionKind.WeatherToggle),
                    _ => WeatherWords.ParseView(w) is not null ? Act(ShowActionKind.WeatherView, "", w.ToLowerInvariant()) : Unknown(w),
                };
            }

            // "RUN MONITOR 2" / "RUN MONITOR PGM" / "RUN MONITOR MAIN" (bare RUN MONITOR is the same) / "RUN MONITOR OFF":
            // the RUN surface's monitor — one screen drawn large between the wall and the history. The
            // desk's own eye, never the air.
            case "RUN":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (sub.Length == 0 || !sub[0].Equals("MONITOR", StringComparison.OrdinalIgnoreCase)) return Unknown(s);
                var what = sub.Length > 1 ? sub[1].Trim() : "";
                return what.ToUpperInvariant() switch
                {
                    "OFF" or "HIDE" or "NONE" => Act(ShowActionKind.RunMonitorOff),
                    "" or "MAIN" => Act(ShowActionKind.RunMonitor, "MAIN"),
                    "PGM" or "PROGRAM" or "PROGRAMME" => Act(ShowActionKind.RunMonitor, "PGM"),
                    _ => Act(ShowActionKind.RunMonitor, what),
                };
            }

            // The review latch: the preview full-frame on every multiview. ON / OFF explicit, the bare verb or TOGGLE toggles, any other word is refused (round 72).
            case "REVIEW":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.ReviewOn),
                    "OFF" => Act(ShowActionKind.ReviewOff),
                    "" or "TOGGLE" => Act(ShowActionKind.ReviewToggle),
                    _ => Unknown(s),
                };

            // The twin: the standby's own verbs, and the link's state.
            case "TWIN":
                return arg.ToUpperInvariant().Replace(" ", "") switch
                {
                    "TAKEOVER" => Act(ShowActionKind.TwinTakeOver),
                    "TAKEOVERFORCE" or "TAKEOVERANYWAY" or "FORCETAKEOVER" => Act(ShowActionKind.TwinTakeOver, "", "force"),
                    "STANDBY" => Act(ShowActionKind.TwinStandBy),
                    "TAKEBACK" => Act(ShowActionKind.TwinTakeBack),
                    "STATUS" or "" => Query(RemoteCommandKind.TwinStatus),
                    _ => Unknown(s),
                };

            // The show lock: the machine held for the show, released, or read.
            case "SHOWLOCK":
            case "SHOW-LOCK":
            case "MACHINELOCK":
                return arg.ToUpperInvariant() switch
                {
                    "ON" or "LOCK" => Act(ShowActionKind.ShowLockOn),
                    "OFF" or "UNLOCK" or "RELEASE" => Act(ShowActionKind.ShowLockOff),
                    "STATUS" or "" => Query(RemoteCommandKind.ShowLockStatus),
                    _ => Unknown(s),
                };

            // The stage: a message to the speaker's display (or the crew's), cleared, a flash, or the state.
            case "STAGE":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                switch (what)
                {
                    case "": case "STATUS": return Query(RemoteCommandKind.StageStatus);
                    case "MESSAGE": case "MSG": case "SAY": case "SPEAKER": return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.StageMessage, "speaker", rest);
                    case "CREW": return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.StageMessage, "crew", rest);
                    case "CLEAR": case "OFF": return Act(ShowActionKind.StageClear);
                    case "ACK": case "SEEN": return rest.Length == 0 ? Unknown(s) : Act(ShowActionKind.StageAck, "", rest);
                    case "FLASH": case "BLINK": return Act(ShowActionKind.TimerFlash);
                    default: return Act(ShowActionKind.StageMessage, "speaker", arg);      // "STAGE Wrap up": the words, to the speaker
                }
            }

            // The nodes: every other Patterns on the network, as the Nodes page lists them.
            // The arcade: a game started for its players, stopped, paused, the house playing itself, a
            // pad's key from a Stream Deck or a phone, the picture's size and its NDI, initials for the
            // board, and what it is doing. Run on an arcade node; the desk sends them to the arcade nodes it hears.
            case "ARCADE":
            case "GAME":
            {
                var sp = arg.IndexOf(' ');
                var sub = (sp < 0 ? arg : arg[..sp]).ToUpperInvariant();
                var tail = sp < 0 ? "" : arg[(sp + 1)..].Trim();
                switch (sub)
                {
                    case "": case "STATUS": return Query(RemoteCommandKind.ArcadeStatus);
                    case "GAMES": case "LIST": return Query(RemoteCommandKind.ArcadeStatus, "games");
                    case "SCORES": case "BOARD": case "LEADERBOARD": return Query(RemoteCommandKind.ArcadeStatus, "scores " + tail);
                    case "START": case "PLAY": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.ArcadeStart, "", tail);
                    case "STOP": case "OFF": case "END": return Act(ShowActionKind.ArcadeStop);
                    case "PAUSE": case "HOLD": return Act(ShowActionKind.ArcadePause);
                    case "RESUME": case "CONTINUE": case "UNPAUSE": return Act(ShowActionKind.ArcadeResume);
                    case "ATTRACT": case "DEMO": case "HOUSE": return Act(ShowActionKind.ArcadeAttract, "", tail);
                    case "KEY": case "PAD": case "PRESS": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.ArcadeKey, "", tail);
                    case "SIZE": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.ArcadeSize, "", tail);
                    case "NDI": return Act(ShowActionKind.ArcadeNdi, "", tail.Length == 0 ? "on" : tail);
                    case "NAME": case "INITIALS": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.ArcadeName, "", tail);
                    // "ARCADE WINDOW" opens the game's own window; "ARCADE WINDOW FULL 2" fills display 2; "ARCADE FULLSCREEN" is the same; "ARCADE WINDOW OFF" closes it.
                    case "WINDOW": case "POPOUT": case "POP": return Act(ShowActionKind.ArcadeWindow, "", tail.Length == 0 ? "on" : tail);
                    case "FULLSCREEN": case "FULL": return Act(ShowActionKind.ArcadeWindow, "", ("full " + tail).Trim());
                    default:
                        // "ARCADE pong 2": the game's own name starts it.
                        return ArcadeGameWord(sub) ? Act(ShowActionKind.ArcadeStart, "", arg.Trim()) : Unknown(s);
                }
            }

            // The audience room: questions added, opened, closed and revealed; the wall's picture;
            // messages back; the queue; the path and the draughts board; the room itself.
            case "PLAY":
            case "ROOM":
            {
                var sp = arg.IndexOf(' ');
                var sub = (sp < 0 ? arg : arg[..sp]).ToUpperInvariant();
                var tail = sp < 0 ? "" : arg[(sp + 1)..].Trim();
                switch (sub)
                {
                    case "": case "STATUS": return Query(RemoteCommandKind.PlayStatus);
                    case "RESULTS": return Query(RemoteCommandKind.PlayStatus, "results " + tail);
                    case "QUEUE": return Query(RemoteCommandKind.PlayStatus, "queue");
                    case "ADD": case "ASK": case "QUESTION": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.PlayAdd, "", tail);
                    case "OPEN": case "START": return Act(ShowActionKind.PlayOpen, "", tail);
                    case "NEXT": return Act(ShowActionKind.PlayOpen, "", "next");
                    case "CLOSE": case "STOP": return Act(ShowActionKind.PlayClose);
                    case "REVEAL": case "ANSWER": return Act(ShowActionKind.PlayReveal);
                    case "SHOW": case "WALL": return Act(ShowActionKind.PlayShow, "", tail.Length == 0 ? "results" : tail);
                    case "HIDE": return Act(ShowActionKind.PlayShow, "", "off");
                    case "MESSAGE": case "SAY": case "TELL": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.PlayMessage, "", tail);
                    case "APPROVE": case "OK": case "YES": return Act(ShowActionKind.PlayApprove, "", tail.Length == 0 ? "all" : tail);
                    case "REJECT": case "NO": return tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.PlayReject, "", tail);
                    case "AUTO": return Act(ShowActionKind.PlayAuto, "", tail.Length == 0 ? "on" : tail);
                    case "PATH": case "STORY": return Act(ShowActionKind.PlayPath, "", tail.Length == 0 ? "open" : tail);
                    case "DRAUGHTS": case "CHECKERS": return Act(ShowActionKind.PlayDraughts, "", tail.Length == 0 ? "reset" : tail);
                    case "NEW": case "RESET": case "CLEAR": return Act(ShowActionKind.PlayRoom, "", sub == "NEW" ? "new" : "reset");
                    case "EXPORT": case "SAVE": return Act(ShowActionKind.PlayExport);
                    default: return Unknown(s);
                }
            }

            // The audience listener: on (with a port), off, or its status.
            case "AUDIENCE":
            {
                var sp = arg.IndexOf(' ');
                var sub = (sp < 0 ? arg : arg[..sp]).ToUpperInvariant();
                var tail = sp < 0 ? "" : arg[(sp + 1)..].Trim();
                return sub switch
                {
                    "" or "STATUS" => Query(RemoteCommandKind.PlayStatus, "audience"),
                    "ON" or "OPEN" => Act(ShowActionKind.AudienceOn, "", tail),
                    "OFF" or "CLOSE" => Act(ShowActionKind.AudienceOff),
                    _ => Unknown(s),
                };
            }

            // Rig day, gamified: the games' switch and the show-ready bar; the alignment game's verbs.
            // "RIG SAVE first show" (round 65.9): the rig of the moment saved as the commissioned one; "RIG STATUS" / bare "RIG" reads the machine and the drift.
            case "RIG":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1] : "";
                return what switch
                {
                    "" or "STATUS" => Query(RemoteCommandKind.RigStatus),
                    "SAVE" or "KNOWNGOOD" or "COMMISSION" => Act(ShowActionKind.RigSaveKnownGood, "", rest),
                    _ => Unknown(s),
                };
            }

            case "TAKE":
            {
                // Round 67.6: TAKE NEXT <transition | STING name | CLEAR> — what the next TAKE alone arrives by.
                // Bare TAKE stays off the wire: a wire cannot take a half-built preview.
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                if (sub[0].Equals("NEXT", StringComparison.OrdinalIgnoreCase))
                {
                    var words = sub.Length > 1 ? sub[1].Trim() : "";
                    return Act(ShowActionKind.NextTransition, "", words.Length == 0 ? "CLEAR" : words);
                }
                return Unknown(s);
            }

            // "EYE" (round 66): the God's Eye — bare or STATUS reads the whole picture as JSON; FOCUS <words>, NEXT,
            // PREV, LENS <name> and RESET move the operator's eye (desk-only: a cue never moves what the desk looks at).
            // Round 84: REPLAY [ON | OFF | <time>] opens the record on the page or closes it; AT <time> reads the record
            // at an instant as JSON without moving the page. A bare AT is unknown: a time is a value, never defaulted.
            case "EYE":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1] : "";
                return what switch
                {
                    "" or "STATUS" or "GRAPH" => Query(RemoteCommandKind.EyeStatus),
                    "FOCUS" or "ON" => rest.Length > 0 ? Act(ShowActionKind.EyeFocus, "", rest) : Unknown(s),
                    "NEXT" => Act(ShowActionKind.EyeNext),
                    "PREV" or "PREVIOUS" or "BACK" => Act(ShowActionKind.EyePrev),
                    "LENS" or "PLANE" => rest.Length > 0 ? Act(ShowActionKind.EyeLens, "", rest) : Unknown(s),
                    "RESET" or "HOME" or "ALL" => Act(ShowActionKind.EyeReset),
                    "REPLAY" => Act(ShowActionKind.EyeReplay, "", rest.Length > 0 ? rest : "ON"),
                    "AT" => rest.Length > 0 ? Query(RemoteCommandKind.EyeAt, rest) : Unknown(s),
                    _ => Unknown(s),
                };
            }

            // "COMMISSION" / "COMMISSION STATUS" / "COMMISSIONING" (round 65.10): the flow's seven stages as JSON.
            case "COMMISSION":
            case "COMMISSIONING":
                return arg.ToUpperInvariant() is "" or "STATUS" ? Query(RemoteCommandKind.CommissionStatus) : Unknown(s);
            case "RIGDAY":
            case "RIG-DAY":
            case "GAMES":
                return arg.ToUpperInvariant() switch
                {
                    "" or "STATUS" => Query(RemoteCommandKind.RigDayStatus),
                    "ON" => Act(ShowActionKind.RigDayOn),
                    "OFF" => Act(ShowActionKind.RigDayOff),
                    _ => Unknown(s),
                };
            case "ALIGN":
            case "ALIGNMENT":
            {
                var sp = arg.IndexOf(' ');
                var sub = (sp < 0 ? arg : arg[..sp]).ToUpperInvariant();
                var tail = sp < 0 ? "" : arg[(sp + 1)..].Trim();
                return sub switch
                {
                    "" or "STATUS" => Query(RemoteCommandKind.RigDayStatus, "align"),
                    "START" or "PLAY" => Act(ShowActionKind.AlignStart, "", tail),
                    "STOP" or "END" => Act(ShowActionKind.AlignStop),
                    "NEXT" => Act(ShowActionKind.AlignNext),
                    "PREV" or "BACK" => Act(ShowActionKind.AlignPrev),
                    "NUDGE" or "MOVE" => tail.Length == 0 ? Unknown(s) : Act(ShowActionKind.AlignNudge, "", tail),
                    "SNAP" => Act(ShowActionKind.AlignSnap),
                    _ => Unknown(s),
                };
            }

            // The desk's assistant from a node: one ask, the reply as JSON.
            case "ASSISTANT":
            case "AI":
            {
                var sp = arg.IndexOf(' ');
                var sub = (sp < 0 ? arg : arg[..sp]).ToUpperInvariant();
                var tail = sp < 0 ? "" : arg[(sp + 1)..].Trim();
                return sub is "ASK" or "MODERATE" && tail.Length > 0 ? Query(RemoteCommandKind.AssistantAsk, (sub == "MODERATE" ? "moderate " : "") + tail) : Unknown(s);
            }

            // The right-click menus on the wire (round 60): the same menu the desk shows for a thing, as JSON,
            // each entry with the line that does it — a tablet or a script offers the desk's own choices.
            case "MENU":
                return Query(RemoteCommandKind.Menu, arg.Trim());

            // "NAV" (round 74): bare or STATUS reads the rails, the pages, the desk's page and the settings column as
            // JSON; HOME is the panel, BACK the page before, SETTINGS ON|OFF|TOGGLE the column beside the page;
            // DECK <words> is a deck saying where its navigator is (kept by the port, nothing runs); anything else
            // is a page (or a rail) and, after it, the thing to select there: "NAV Cues 03.020", "NAV Looks Walk-in",
            // "NAV Lower thirds Neon", "NAV plan". Desk-only: a running order never turns the pages.
            case "NAV":
            case "DESK":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1].Trim() : "";
                switch (what)
                {
                    case "" or "STATUS" or "PAGES" or "RAILS": return Query(RemoteCommandKind.NavStatus);
                    case "HOME" or "PANEL": return Act(ShowActionKind.NavHome);
                    case "BACK" or "PREV" or "PREVIOUS": return Act(ShowActionKind.NavBack);
                    case "SETTINGS" or "COLUMN" or "POPOUT":
                        return rest.ToUpperInvariant() switch
                        {
                            "ON" or "OPEN" or "SHOW" => Act(ShowActionKind.NavSettings, "", "ON"),
                            "OFF" or "CLOSE" or "HIDE" => Act(ShowActionKind.NavSettings, "", "OFF"),
                            "" or "TOGGLE" => Act(ShowActionKind.NavSettings, "", "TOGGLE"),
                            _ => Unknown(s),
                        };
                    case "DECK": return rest.Length == 0 ? Unknown(s) : Query(RemoteCommandKind.NavDeck, rest);
                    default:
                    {
                        var where = DeskPages.Resolve(arg.Trim());
                        return where is null ? Unknown(s) : Act(ShowActionKind.NavPage, where.Value.Page, where.Value.Item);
                    }
                }
            }

            // "RECORD ON" / "RECORD OFF" (round 74): the action feed for a deck recording a button — the port keeps it per connection.
            case "RECORD":
                return arg.ToUpperInvariant() switch
                {
                    "ON" or "START" => Query(RemoteCommandKind.Record, "ON"),
                    "OFF" or "STOP" => Query(RemoteCommandKind.Record, "OFF"),
                    _ => Unknown(s),
                };

            // "MIDI" (round 73): bare or STATUS reads the surfaces, every control bound and what learn waits
            // for, as JSON; LEARN <line> arms learn for a wire line (the next control moved on any open surface
            // is bound to it, saved with the show); LEARN OFF disarms; FORGET <line> unbinds every control bound
            // to the line. Desk-only: a running order never binds a control. A bare LEARN fails closed.
            case "MIDI":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries);
                var what = sub[0].ToUpperInvariant();
                var rest = sub.Length > 1 ? sub[1].Trim() : "";
                return what switch
                {
                    "" or "STATUS" or "BINDINGS" or "MAP" => Query(RemoteCommandKind.MidiStatus),
                    "LEARN" when rest.Length == 0 => Unknown(s),
                    "LEARN" when rest.ToUpperInvariant() is "OFF" or "CANCEL" or "STOP" => Act(ShowActionKind.MidiLearnOff),
                    "LEARN" => Act(ShowActionKind.MidiLearn, "", rest),
                    "FORGET" or "UNBIND" or "UNLEARN" => rest.Length > 0 ? Act(ShowActionKind.MidiForget, "", rest) : Unknown(s),
                    _ => Unknown(s),
                };
            }

            case "NODES":
            case "NODE":
            {
                // "NODES ASK WINDOW lobby" (round 96, Show Bus 1.3 §12.4): this desk asks its Stagewatch for a window, for itself.
                var ask = arg.Split(' ', 3, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (ask.Length > 0 && ask[0].Equals("ASK", StringComparison.OrdinalIgnoreCase))
                {
                    return ask.Length == 3 && ask[1].Equals("WINDOW", StringComparison.OrdinalIgnoreCase) ? Act(ShowActionKind.NodesAskWindow, "", ask[2]) : Unknown(s);
                }
                return arg.ToUpperInvariant() switch
                {
                    "" or "STATUS" or "LIST" => Query(RemoteCommandKind.NodesStatus),
                    _ => Unknown(s),
                };
            }

            // G34 (Show Bus 1.3 §13.16.6): the Stagewatch link set and followed from the wire as the Nodes page sets it — LINK
            // ON|OFF|AUTO|AGAIN|<host[:port]>|id:<id>, FOLLOW ON|OFF, FLOOR LOWER, RELEASE and the read; TRUST, ACCEPT and KEY are the
            // desk's, carried with nothing after them and refused there. Any other word is unknown, never defaulted.
            case "STAGEWATCH":
                return StagewatchVerbs.Parse(arg) ?? Unknown(s);

            // Show Bus 1.3 §13.5: KEY MAKE <t:id> [scope], KEY BIND <kid> <t:id> [scope], KEY REVOKE <kid> — the operator's on the
            // Nodes page; a line names them only to be refused in words (KeyVerbs.DeskOnlyWords). Any other word is unknown.
            case "KEY":
                return KeyVerbs.Parse(arg) ?? Unknown(s);

            // The camera calibration: a run through a camera, cancelled, the demo, applied, undone, or read.
            case "CALIBRATE":
            case "CALIBRATION":
            case "CAL":
            {
                var sub = arg.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var what = sub.Length > 0 ? sub[0].ToUpperInvariant() : "";
                var rest = sub.Length > 1 ? sub[1] : "";
                return what switch
                {
                    "RUN" or "START" => Act(ShowActionKind.CalibrateRun, "", rest),
                    "CANCEL" or "STOP" => Act(ShowActionKind.CalibrateCancel),
                    "DEMO" => Act(ShowActionKind.CalibrateDemo),
                    "APPLY" => Act(ShowActionKind.CalibrateApply),
                    "UNDO" => Act(ShowActionKind.CalibrateUndo),
                    "STATUS" or "" => Query(RemoteCommandKind.CalibrationStatus),
                    _ => Unknown(s),
                };
            }

            case "FREEZE":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.FreezeOn),
                    "OFF" => Act(ShowActionKind.FreezeOff),
                    "" or "TOGGLE" => Act(ShowActionKind.FreezeToggle),
                    _ => Unknown(s),                                                                  // round 72: no other word toggles
                };

            // "FADE", "FADE 2", "FADE 2.5", "FADE UP", "FADE UP 3", "FADEUP 3", "FADE DOWN 1": seconds, or the show's own time.
            // Where it lands comes after or before the seconds: "FADE 2 SCREEN 2", "FADE SCREEN 2 1.5", "FADE GROUP A",
            // "FADE FOCUSED", "FADE UP TICKED 2", "FADE GROUPS" — the scope's words are the target ("" = the rig), the seconds the value.
            case "FADE":
            case "FADEUP":
            case "FADEDOWN":
            {
                var up = verb == "FADEUP";
                var rest = arg;
                if (verb == "FADE" && rest.Length > 0)
                {
                    var words = rest.Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    var word = words[0].ToUpperInvariant();
                    if (word is "UP" or "IN") { up = true; rest = words.Length > 1 ? words[1] : ""; }
                    else if (word is "DOWN" or "OUT" or "BLACK") { rest = words.Length > 1 ? words[1] : ""; }
                }
                if (!TryParseFadeWords(rest, out var ms, out var scope)) return Unknown(s);
                return Act(up ? ShowActionKind.FadeUp : ShowActionKind.FadeToBlack, scope.Words, Seconds(ms));
            }

            case "LOOKBACK":
                return Act(ShowActionKind.LookBack, "", arg);

            // A person from the library into the lower third on air (else the first design), and on air.
            case "PERSON":
                return arg.Length == 0 ? Unknown(s) : Act(ShowActionKind.LowerThirdShow, "", arg);

            case "STREAM":
                return arg.ToUpperInvariant() switch
                {
                    "ON" => Act(ShowActionKind.StreamStart),
                    "OFF" => Act(ShowActionKind.StreamStop),
                    _ => Unknown(s),
                };

            case "SECTION":
                if (arg.Length == 0) return Unknown(s);
                return int.TryParse(arg, out var part)
                    ? Act(ShowActionKind.PlaylistPart, part)
                    : Act(ShowActionKind.PlaylistPart, arg);

            case "STINGER":
                if (arg.Length == 0) return Unknown(s);
                if (arg.Equals("STOP", StringComparison.OrdinalIgnoreCase))
                {
                    return Act(ShowActionKind.StingerStop);
                }
                return int.TryParse(arg, out var sting)
                    ? Act(ShowActionKind.StingerFire, sting)
                    : Act(ShowActionKind.StingerFire, arg);

            // VOG and STING name the same library by the same number — they only assert which kind
            // they expect (the value), so a button that says VOG can never fire a stinger. STINGER stays
            // kind-agnostic and untouched: every saved preset and phone bookmark keeps working.
            case "VOG":
                if (arg.Length == 0) return Unknown(s);
                if (arg.Equals("STOP", StringComparison.OrdinalIgnoreCase))
                {
                    return Act(ShowActionKind.StingerStop);
                }
                return int.TryParse(arg, out var vogN)
                    ? Act(ShowActionKind.StingerFire, vogN, "vog")
                    : Act(ShowActionKind.StingerFire, arg, "vog");

            case "STING":
                if (arg.Length == 0) return Unknown(s);
                if (arg.Equals("STOP", StringComparison.OrdinalIgnoreCase))
                {
                    return Act(ShowActionKind.StingerStop);
                }
                return int.TryParse(arg, out var stingN)
                    ? Act(ShowActionKind.StingerFire, stingN, "sting")
                    : Act(ShowActionKind.StingerFire, arg, "sting");

            default:
                return Unknown(s);
        }
    }

    /// <summary>"value ON page" → (value, page); no ON → (text, ""). The last ON wins, so a value with the word in it survives.</summary>
    private static (string Value, string Page) SplitOn(string text)
    {
        var t = text.Trim();
        var i = t.LastIndexOf(" ON ", StringComparison.OrdinalIgnoreCase);
        return i < 0 ? (t, "") : (t[..i].Trim(), t[(i + 4)..].Trim());
    }

    public static string Ok(string? payload = null) => payload is null ? "OK" : "OK " + payload;

    /// <summary>
    /// True for a line that reads and never writes — STATUS, PING, HELLO, AUTH, CUE LIST, the MENU
    /// and the other queries, and an unknown line, which only earns its "unknown command" answer.
    /// Every action is a mutating verb (round 65), and so are RECORD and NAV DECK (round 75) and CONTEXT POST, which writes the
    /// posted table (Show Bus 1.3 §6): RECORD
    /// subscribes the connection to the desk's action feed and NAV DECK writes the deck's whereabouts
    /// into STATE, the Remote page and the Eye. Whether a read may be asked before pairing is
    /// <see cref="OpenBeforePairing"/>'s, never this.
    /// </summary>
    public static bool IsQuery(RemoteCommand cmd) => cmd.Kind is not (RemoteCommandKind.Action or RemoteCommandKind.Record or RemoteCommandKind.NavDeck or RemoteCommandKind.ContextPost);

    /// <summary>
    /// ADR-016 (round 91, scope A): what a wire connection may ask before it pairs, by name — the handshake (HELLO, AUTH,
    /// AUTH-PROOF, NONCE, PING, and Show Bus 1.3's LINK and LINK PROOF) and the five reads the maintainer left open: NAV's read, MENU, CUE LIST, the arcade's road
    /// (ARCADE and PLAY status, which a desk asks of every arcade node it hears, unpaired) and ASSISTANT (a hub's
    /// moderation ask of a desk). An unknown line is on it only to earn its own "unknown command" answer. Every other
    /// kind — STATUS, EYE, CONTEXT and every other read, every verb, RECORD and NAV DECK — waits for the pairing; a kind
    /// the wire gains later waits for it too until it is named here.
    /// </summary>
    public static bool OpenBeforePairing(RemoteCommand cmd) => OpenKinds.Contains(cmd.Kind);

    /// <summary>The kinds <see cref="OpenBeforePairing"/> lets through, in the order ADR-016 names them.</summary>
    public static IReadOnlyList<RemoteCommandKind> OpenKinds { get; } = new[]
    {
        RemoteCommandKind.Hello, RemoteCommandKind.Auth, RemoteCommandKind.AuthProof, RemoteCommandKind.Nonce, RemoteCommandKind.Ping,
        RemoteCommandKind.NavStatus, RemoteCommandKind.Menu, RemoteCommandKind.CueList,
        RemoteCommandKind.ArcadeStatus, RemoteCommandKind.PlayStatus, RemoteCommandKind.AssistantAsk,
        RemoteCommandKind.Unknown, RemoteCommandKind.Link,
    };

    /// <summary>
    /// ADR-016: a read's line as the refusal's log line and the Super Check name it — the verb's words, built from the
    /// parsed kind and never from the line, so nothing a sender wrote reaches the log.
    /// </summary>
    public static string ReadName(RemoteCommand cmd) => cmd.Kind switch
    {
        RemoteCommandKind.Status => "STATUS",
        RemoteCommandKind.Context => "CONTEXT",
        RemoteCommandKind.EyeStatus => "EYE",
        RemoteCommandKind.EyeAt => "EYE AT",
        RemoteCommandKind.TwinStatus => "TWIN STATUS",
        RemoteCommandKind.ShowLockStatus => "SHOWLOCK STATUS",
        RemoteCommandKind.CalibrationStatus => "CALIBRATE STATUS",
        RemoteCommandKind.NodesStatus => "NODES",
        RemoteCommandKind.StageStatus => "STAGE STATUS",
        RemoteCommandKind.RigDayStatus => cmd.Text == "align" ? "ALIGN STATUS" : "RIGDAY STATUS",
        RemoteCommandKind.ScreenSignal => "SCREEN SIGNAL",
        RemoteCommandKind.ScreenEdid => "SCREEN EDID",
        RemoteCommandKind.RigStatus => "RIG STATUS",
        RemoteCommandKind.CommissionStatus => "COMMISSION",
        RemoteCommandKind.MidiStatus => "MIDI",
        RemoteCommandKind.NavStatus => "NAV",
        RemoteCommandKind.Menu => "MENU",
        RemoteCommandKind.CueList => "CUE LIST",
        RemoteCommandKind.ArcadeStatus => "ARCADE STATUS",
        RemoteCommandKind.PlayStatus => "PLAY STATUS",
        RemoteCommandKind.AssistantAsk => "ASSISTANT",
        RemoteCommandKind.StagewatchStatus => "STAGEWATCH STATUS",
        RemoteCommandKind.ContextPost => ContextPost.Verb,
        _ => cmd.Kind.ToString().ToUpperInvariant(),
    };

    /// <summary>
    /// Round 75: the version of the descriptor the wire answers a deck with — the NAV reply (the
    /// rails and pages) and every MENU reply (a thing's or a page's menu: groups of entries with a
    /// line, a tick, a tone, a reason, a route, a menu, a drawer). Companion is one client of it; a
    /// tablet, the assistant or a console read the same JSON and check this number before they
    /// lay it out. It moves only when a field changes meaning or goes; a field added keeps it.
    /// </summary>
    public const int DescriptorVersion = 1;

    /// <summary>The answer to a mutating verb from a connection that has not presented the token.</summary>
    public const string NotPaired = "not paired — this desk asks for its pairing token first: AUTH <token> on the wire, X-Patterns-Token on the web (Remote page, TRUST)";

    /// <summary>
    /// ADR-016: the answer to a read the allow-list does not name (<see cref="OpenBeforePairing"/>) from a connection that
    /// has not paired. It starts as <see cref="NotPaired"/> does, so a deck that asks for the token on "not paired" still does.
    /// </summary>
    public const string StateNotPaired = "not paired — this desk shows its state only to a paired connection: answer its NONCE with AUTH-PROOF first (the pairing token is on the desk's Remote page, TRUST)";

    /// <summary>
    /// ADR-016: the last line a connection that heard the show hears when the desk's pairing token changes under it and no
    /// longer pairs it, before the desk closes it. It starts as <see cref="NotPaired"/> does, so a deck that reads
    /// "not paired" says its token is not taken; reconnected, it hears NONCE and its proof is answered.
    /// </summary>
    public const string TokenChanged = "not paired — the desk's pairing token changed (NEW TOKEN on its Remote page, TRUST): this connection is closed; connect again and prove the new token";

    /// <summary>ADR-016: how many addresses the log names for a read refused unpaired, each once, before one line says it names no more.</summary>
    public const int UnpairedReadsNamedMost = 64;

    /// <summary>
    /// ADR-016: the log line for a read refused to a connection that has not paired, by what the wire's <see cref="SaidOnce"/>
    /// answered for the address — named once, at most <see cref="UnpairedReadsNamedMost"/> addresses, then one line that
    /// says no more are named, so a sender with many source addresses cannot grow a log that rotates only at start (OPEN
    /// L35). The read is named by its parsed kind (<see cref="ReadName"/>), never by the line.
    /// </summary>
    public static string? UnpairedReadLine(SaidOnceAnswer said, string address, string read) => said switch
    {
        SaidOnceAnswer.Say => $"Wire: {address} asked {read} before pairing — refused: this desk shows its state only to a paired connection (ADR-016); a deck or a link of yours needs the pairing token (Remote page, TRUST). Said once for this address.",
        SaidOnceAnswer.Full => $"Wire: reads refused unpaired from more than {UnpairedReadsNamedMost} addresses — no more addresses are named in this log; the Super Check's REMOTE row counts every refusal.",
        _ => null,
    };

    /// <summary>ADR-016: what the wire answers before pairing, in the readers' words — the Super Check's row and the log line name it.</summary>
    public const string OpenBeforePairingWords = "the handshake (LINK and LINK PROOF among it), NAV, MENU, CUE LIST, the arcade's and the room's status and ASSISTANT";

    /// <summary>
    /// Round 89: the web remote's answer when a request was this machine's or carried the pages' cookie, and its Host
    /// does not name this desk (<see cref="DeskNames"/>) — answered as another machine's, so it wants the token in its
    /// header. It starts as <see cref="NotPaired"/> does, so a page that asks for the token on "not paired" still does.
    /// </summary>
    public const string ForeignHost = "not paired — this request named the desk by a name that is not its own (its Host), so it is answered as another machine's: open the desk as localhost, by the machine's name or by one of its addresses, with its port, or send the pairing token in X-Patterns-Token (Remote page, TRUST)";

    /// <summary>
    /// Round 89: the web remote's answer when this machine's own trust or the pages' cookie would have paired a request that
    /// a page of another origin sent (<see cref="HttpHead.CrossSite"/>) — a site open in a browser on this machine is not
    /// this machine's own page. It starts as <see cref="NotPaired"/> does.
    /// </summary>
    public const string ForeignPage = "not paired — a page from another origin is not this desk's own page, so it is answered as another machine's: the desk's own pages are same-origin, and any client of yours sends the pairing token in X-Patterns-Token (Remote page, TRUST)";

    /// <summary>
    /// Round 89: an open desk's answer (no pairing token set) to a browser's request under a Host that does not name this
    /// desk (<see cref="DeskNames"/>) — what a page whose name was rebound to this desk sends. No token would pair it, so it
    /// does not start "not paired" and a page does not ask for one.
    /// </summary>
    public const string ForeignHostOpen = "not this desk's name — a browser named the desk by a name that is not its own (its Host), and with no pairing token set a page under another name is answered nothing (a page whose name was rebound to this desk does this): open the desk as localhost, by the machine's name or by one of its addresses, with its port, or set a pairing token (Remote page, TRUST)";

    /// <summary>
    /// Round 89: the wire's answer to an HTTP request line — what a browser's page sends first when it posts to the wire's
    /// port. Its headers and a body the page wrote would follow as lines, so the door closes before any of them is read.
    /// </summary>
    public const string HttpOnWire = "an HTTP request is not a line of the wire (a browser's page sends one): closed before anything after it was read — the desk's pages are on its web remote's port";

    /// <summary>
    /// Round 89: whether <paramref name="line"/> is an HTTP request line — a method of capital letters, a target and
    /// <c>HTTP/</c> with a version (<c>POST / HTTP/1.1</c>, <c>PRI * HTTP/2.0</c>). No verb of the wire has that shape.
    /// </summary>
    public static bool IsHttpRequestLine(string line)
    {
        var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || parts[0].Length is 0 or > 16 || !parts[0].All(char.IsAsciiLetterUpper)) return false;
        var version = parts[2];
        if (!version.StartsWith("HTTP/", StringComparison.Ordinal)) return false;
        var number = version["HTTP/".Length..];
        return number.Length is 1 or 3 && char.IsAsciiDigit(number[0]) && (number.Length == 1 || (number[1] == '.' && char.IsAsciiDigit(number[2])));
    }

    /// <summary>The answer to an AUTH whose token is not the show's.</summary>
    public const string WrongToken = "wrong token — the pairing token is on the desk's Remote page, TRUST";

    /// <summary>Round 83: a browser page from another origin posted to the desk — refused whatever the pairing, since the desk's own pages are same-origin and a deliberate client sends X-Patterns-Client.</summary>
    public const string CrossSite = "a page from another origin cannot run the show — the desk's own pages and any client of yours send X-Patterns-Client";

    public static string Err(string reason) => "ERR " + reason;
}

/// <summary>Presenter step arithmetic — pure so the clicker behaviour is unit tested.</summary>
public static class PresenterLogic
{
    /// <summary>Next index after a click; null = no move (empty list, or at an end without loop).</summary>
    public static int? Advance(int current, int count, int delta, bool loop)
    {
        if (count <= 0) return null;
        if (current < 0) return delta >= 0 ? 0 : loop ? count - 1 : null;
        var target = current + delta;
        if (target >= count) return loop ? 0 : null;
        if (target < 0) return loop ? count - 1 : null;
        return target;
    }
}
