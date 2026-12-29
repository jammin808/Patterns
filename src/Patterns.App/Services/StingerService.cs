using Patterns.Audio;
using Avalonia.Threading;
using Patterns.Rendering.Effects;
using Patterns.Core.Media;
using Patterns.Rendering.Media;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.Services;

/// <summary>
/// Fires VOGs and stingers — one press, no audio engineer needed. A VOG plays over the show: a
/// sound plays on the audio-track outputs while the music ducks underneath; a clip takes every
/// screen and, when it ends, the exact content that was playing before comes back (captured and
/// restored with the same machinery looks use). A stinger is a transition hit: the music fades
/// out instead of ducking, a clip dissolves in, and when it lands an after-policy runs — the
/// content comes back, the frame holds for the operator's take, the caller's next cue GOes
/// through the real gate, or a named look or cue lands. Any after-policy that cannot run puts
/// the show back and says so; an operator changing the content mid-clip always wins and no
/// revert happens. At most one library item owns the screens at a time — the last one fired —
/// so a superseded stinger never runs its after-policy.
/// </summary>
public sealed class StingerService : IDisposable
{
    /// <summary>The after-policy as it was at the moment of the press — editing the row mid-sting must not change what has already fired.</summary>
    private readonly record struct AfterPlan(string Name, StingerAfter After, string Target, bool MusicReturns, TakeTicket? Ticket = null);

    private readonly AppServices _services;
    private readonly DispatcherTimer _timer;

    private string? _savedLook;                                   // pre-clip content
    private List<(string ScreenId, bool WasCustom)>? _savedCustom; // per-screen pattern flags
    private IReadOnlyList<string>? _cover;                         // round 67.6: the screens a scoped cover holds; null = the whole rig
    private List<ScopedSave>? _savedScoped;                        // their own pictures before the clip, to put back
    private IReadOnlyList<string>? _coverTargets;                  // this firing's cover, while Fire runs
    private TakeTicket? _ticket;                                   // round 72: the take the press froze, while Fire runs
    private StingerAfter? _afterOverride;
    private string _takeScope = "";

    /// <summary>One covered screen before a scoped cover: no own picture (Before null), or the picture, the flag and the pin it had.</summary>
    private readonly record struct ScopedSave(string Target, PatternConfig? Before, bool WasCustom, bool WasPinned);
    private string _overrideKey = "";                              // content identity we set
    private string _clipPath = "";
    private DateTime _firedUtc;
    private bool _stingSoundActive;                                // the session is a sting sound (no clip)
    private string _sessionName = "";                              // the item that owns the session, "" = none
    private string _sessionId = "";
    private DateTime _sessionStartUtc;
    private StingerKind? _sessionKind;
    private bool _vogSoundActive;                                  // a VOG sound plays — alone, or over the session
    private string _vogSoundName = "";
    private string _vogSoundId = "";
    private DateTime _vogSoundStartUtc;
    private string _pulseId = "";                                  // the last effect sting fired (the channel says whether it still runs)
    private bool _vogSoundHasLabel;                                // it named the air (nothing else was on)
    private string _status = "Ready.";
    private string _ourLabel = "";                                 // the LIVE strip's label while something plays
    private string? _labelBefore;                                  // what it said before, given back at the end

    private AfterPlan? _after;                                     // non-null while a stinger session is open
    private bool _holding;
    private DateTime? _holdUntilUtc;
    private bool _resolving;                                       // the after-policy is not re-entrant
    private double _gainFrom = 1;
    private double _gainTo = 1;
    private DateTime _gainStartUtc;
    private int _gainMs;
    private double _duckFrom = 1;                                  // the live duck's own ramp
    private double _duckTo = 1;
    private DateTime _duckStartUtc;
    private int _duckMs;
    private double _blackFrom = 1;                                 // the fade to black's ramp on the programme's sound
    private double _blackTo = 1;
    private DateTime _blackStartUtc;
    private int _blackMs;

    // The show as it was before the last clip took the screens — what an orphaned clip (one
    // left on the screens with no session owning it) goes back to, and what a clip fired over
    // such an orphan saves as its content, so a dead clip is never "the previous content".
    private string? _lastGoodLook;
    private IVideoFrameSource? _mountAtFire;                       // the decoder the clip found already mounted at the press
    private bool _mountWasEndedAtFire;                             // …and it had ended: its "ended" is the old ending until it rolls
    private double _lastPosition = -1;                             // the stuck-clip watch: where the clip was last seen moving
    private DateTime _positionMovedUtc;
    private DateTime? _clipHeldSinceUtc;                           // an operator's hold on the clip (VIDEO PAUSE): the guards' clocks stand still from here
    private string? _statusBeforeHold;                             // the status line the hold's words replaced, put back at the release
    private DateTime _lastFaultLoggedUtc = DateTime.MinValue;

    /// <summary>A leftover decoder told to play again gets this long to roll before the clip counts as unplayable.</summary>
    public const double RestartGraceSeconds = 2;

    /// <summary>A clip whose position has not moved for this long while it says it plays is stuck: the show comes back.</summary>
    public const double StallSeconds = 15;

    /// <summary>Ticks that threw this session — carried past, never a reason to drop the session (see <see cref="Tick"/>).</summary>
    public int TickFaults { get; private set; }

    public StingerService(AppServices services)
    {
        _services = services;
        _timer = global::Patterns.App.Services.DeskTimers.Make(TimeSpan.FromMilliseconds(250));
        _timer.Tick += (_, _) => Tick(NowUtc());
        _timer.Start();
    }

    /// <summary>
    /// A sentence for the operator. Never carries a user-supplied name: the cue rows scan this
    /// line for failure words, and a look called "Missing person" must not flip a good cue.
    /// </summary>
    public string Status => _status;

    /// <summary>A clip is on the screens right now — including a stinger holding its last frame.</summary>
    public bool ClipActive => _clipPath.Length > 0;

    /// <summary>A stinger landed and is holding the screens until the operator takes them.</summary>
    public bool Holding => _holding;

    /// <summary>The input key of the clip on the screens, or null with none: the one clip whose reading is a stinger's.</summary>
    public string? ClipKey => ClipActive ? InputKeys.Video(_clipPath) : null;

    /// <summary>The clip on the screens is held by an operator's VIDEO PAUSE: it does not end, and its guards do not count the hold.</summary>
    public bool ClipHeld => ClipActive && _clipHeldSinceUtc is not null;

    /// <summary>What the status line reads while the clip is held: the two ways on, and no name (the cue rows scan the line).</summary>
    public const string ClipHeldStatus = "Clip held on screens — VIDEO PLAY runs it on; STINGER STOP puts the show back.";

    /// <summary>
    /// Holds or releases the stinger's clock with its clip (VIDEO PAUSE / VIDEO PLAY on a stinger's
    /// clip). While held, the guards that put the show back for a clip that will not roll or has
    /// stopped moving do not run — a held clip is still by an operator's hand, whatever its decoder
    /// says of itself — and at the release their instants move on by the held span, so the first
    /// tick after PLAY, with the position not yet moved, does not read the hold as a stall. The
    /// status line says the clip is held, and how it goes on, for as long as it is. A hold answers
    /// true when the clip is held after it; a release, true when it released a hold. False with no
    /// clip on the screens.
    /// </summary>
    public bool HoldClip(bool hold, DateTime? nowUtc = null)
    {
        if (!ClipActive) return false;
        var now = nowUtc ?? NowUtc();
        if (hold)
        {
            if (_clipHeldSinceUtc is not null) return true;
            _clipHeldSinceUtc = now;
            _statusBeforeHold = _status;
            _status = ClipHeldStatus;
            NotifyChanged();
            return true;
        }
        if (_clipHeldSinceUtc is not { } since) return false;
        var span = now > since ? now - since : TimeSpan.Zero;
        _positionMovedUtc += span;
        _firedUtc += span;
        _clipHeldSinceUtc = null;
        if (_statusBeforeHold is { } before && _status == ClipHeldStatus) _status = before;
        _statusBeforeHold = null;
        NotifyChanged();
        return true;
    }

    /// <summary>
    /// Round 75: the picture the running clip covers on a target — what a LOCK pressed during the clip pins in
    /// the edited state, so a lock keeps the show and never the transition: a scoped cover's saved own picture
    /// for the target (or the programme it followed, which a scoped cover leaves alone), a whole cover's saved
    /// look for it. Null when no clip covers the target — the air is then the truth, as ever.
    /// </summary>
    public PatternConfig? PictureUnder(string target)
    {
        if (!ClipActive) return null;
        var air = _services.AirState;
        if (!ContentTargets.IsInRig(air, target)) return null;
        if (_cover is not null)
        {
            if (!_cover.Contains(target, StringComparer.Ordinal)) return null;
            if (_savedScoped is { } scoped)
            {
                foreach (var s in scoped)
                {
                    if (s.Target != target) continue;
                    return s.WasCustom && s.Before is not null ? JsonUtil.ClonePattern(s.Before) : JsonUtil.ClonePattern(air.Pattern);
                }
            }
            return JsonUtil.ClonePattern(air.Pattern);
        }
        // A whole cover: a screen locked at the fire kept its own picture and has no clip over it.
        var shown = LookService.Shown(air, target);
        if (shown.Kind != PatternKind.Media || shown.Media.Source != MediaSource.Video || shown.Media.VideoPath != _clipPath) return null;
        return _savedLook is null ? null : LookService.PictureFor(_savedLook, target);
    }

    /// <summary>The held stinger's name, or "" when nothing is holding.</summary>
    public string HoldName => _holding ? _after?.Name ?? "" : "";

    /// <summary>What RunCue's blackout restore and the settings saver read: something momentary owns the screens.</summary>
    public bool OwnsScreens => ClipActive || _holding;

    /// <summary>The VOG on air by name, or "": a VOG sound (over anything), else a VOG clip that owns the screens.</summary>
    public string VogOnAir => _vogSoundName.Length > 0 ? _vogSoundName
        : _sessionKind == StingerKind.Vog ? _sessionName : "";

    /// <summary>The stinger on air by name, or "" — a sting keeps playing under a VOG sound, ducked.</summary>
    public string StingOnAir => _sessionKind == StingerKind.Sting ? _sessionName : "";

    /// <summary>A VOG sound playing right now, by name, or "" — over the show, or over a stinger it ducks.</summary>
    public string VogSoundOnAir => _vogSoundName;

    // ---- the tally: which library items are playing, by id ------------------------------------

    /// <summary>The item that owns the session (a clip, a held frame, a sting sound), by id; "" = none.</summary>
    public string SessionId => _sessionId;

    /// <summary>When the session's item was fired (UTC, the service's clock).</summary>
    public DateTime SessionStartUtc => _sessionStartUtc;

    /// <summary>The VOG sound playing, by id; "" = none.</summary>
    public string VogSoundId => _vogSoundId;

    public DateTime VogSoundStartUtc => _vogSoundStartUtc;

    /// <summary>The effect sting last fired, by id — <see cref="EffectImpulses.Current"/> says whether it is still running.</summary>
    public string PulseId => _pulseId;

    /// <summary>Raised on the UI thread whenever something starts or stops playing, so a tally can follow at once.</summary>
    public event Action? Changed;

    /// <summary>A tally listener that throws (a binding, a wall tile mid-rebuild) must never unwind the service's own step.</summary>
    private void NotifyChanged()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Warn("A stinger tally listener failed.", ex);
        }
    }

    /// <summary>A clip, a held frame or a sting sound owns the show's session (a VOG sound never does).</summary>
    private bool SessionOpen => ClipActive || _holding || _stingSoundActive;

    /// <summary>The timer body, callable directly (tests drive it with their own clock).</summary>
    public void Poll(DateTime? nowUtc = null) => Tick(nowUtc ?? NowUtc());

    // ---- the gains --------------------------------------------------------------------

    /// <summary>
    /// What a bus should be multiplied by right now (0–1), from the one rule table: a VOG sound
    /// ducks the music, a stinger sound and a clip's soundtrack a step; a stinger fades the music
    /// with a ramp. Both at once on the music: the quieter wins, so it never gets louder under
    /// something else.
    /// </summary>
    public double GainAt(AudioBus bus, DateTime nowUtc)
    {
        var ramp = MusicLevel.Gain(_gainFrom, _gainTo, MusicLevel.Progress(_gainStartUtc, nowUtc, _gainMs));
        return GainRules.For(bus, new GainInputs(_services.MusicDuckActive, _services.State.Stingers.DuckPct, ramp, DuckFactorAt(nowUtc), BlackFactorAt(nowUtc)));
    }

    /// <summary>The music bus — the file track and break music both read it.</summary>
    public double MusicGainAt(DateTime nowUtc) => GainAt(AudioBus.Music, nowUtc);

    /// <summary>
    /// The same, with the VOG's duck left out: with the routing matrix in charge each destination
    /// ducks, replaces or leaves a VOG as it says, so the players take the sting ramp, the live
    /// duck and the fade to black from here and the VOG's part from the matrix's plan.
    /// </summary>
    public double GainWithoutVogAt(AudioBus bus, DateTime nowUtc)
    {
        var ramp = MusicLevel.Gain(_gainFrom, _gainTo, MusicLevel.Progress(_gainStartUtc, nowUtc, _gainMs));
        return GainRules.For(bus, new GainInputs(false, _services.State.Stingers.DuckPct, ramp, DuckFactorAt(nowUtc), BlackFactorAt(nowUtc)));
    }

    /// <summary>The fade is moving: the music player polls faster while this is true.</summary>
    public bool MusicRamping(DateTime nowUtc)
        => (_gainMs > 0 && Math.Abs(_gainFrom - _gainTo) > 0.0001 && MusicLevel.Progress(_gainStartUtc, nowUtc, _gainMs) < 1)
        || (_duckMs > 0 && Math.Abs(_duckFrom - _duckTo) > 0.0001 && MusicLevel.Progress(_duckStartUtc, nowUtc, _duckMs) < 1)
        || (_blackMs > 0 && Math.Abs(_blackFrom - _blackTo) > 0.0001 && MusicLevel.Progress(_blackStartUtc, nowUtc, _blackMs) < 1);

    // ---- the fade to black's sound --------------------------------------------------------

    /// <summary>The fade to black's factor on the programme's sound — the music and a clip's soundtrack — (1 = lit; 0 = dark), ramping.</summary>
    public double BlackFactorAt(DateTime nowUtc)
        => MusicLevel.Gain(_blackFrom, _blackTo, MusicLevel.Progress(_blackStartUtc, nowUtc, _blackMs));

    /// <summary>The programme's sound is down (or going down) with a fade to black.</summary>
    public bool BlackAudioActive => _blackTo < 0.5;

    /// <summary>
    /// The sound goes with the picture: down to silence over the fade's milliseconds when the
    /// whole rig fades to black, back up the same way when any of it comes up — an anchored ramp
    /// from wherever the factor is now, so a fade up mid-fade never jumps. A VOG and a stinger's
    /// own sound are not the programme and play through it. Idempotent; runtime only.
    /// </summary>
    public void SetBlack(bool dark, int ms, DateTime? nowUtc = null)
    {
        var to = dark ? 0.0 : 1.0;
        if (Math.Abs(_blackTo - to) < 0.0001) return;
        var now = nowUtc ?? NowUtc();
        _blackFrom = BlackFactorAt(now);
        _blackTo = to;
        _blackStartUtc = now;
        _blackMs = Math.Max(0, ms);
        _services.AudioPlayer.ApplyGains(now);
        Log.Info(dark ? "Fade to black: the sound goes with it." : "Fade up: the sound comes back.");
    }

    /// <summary>The clock behind every ramp, so a test can read a fade at an exact instant instead of racing the wall clock.</summary>
    public Func<DateTime> NowUtc { get; set; } = () => ShowClock.UtcNow; // the master clock: a wall-clock step never stalls a fade

    // ---- the live duck ----------------------------------------------------------------

    /// <summary>The live duck is on: the room is making an announcement and everything but a VOG has made way.</summary>
    public bool DuckActive => _services.State.Stingers.DuckActive;

    /// <summary>The live duck as a factor on the music, a stinger sound and a clip's soundtrack (1 = off), ramping.</summary>
    public double DuckFactorAt(DateTime nowUtc)
        => MusicLevel.Gain(_duckFrom, _duckTo, MusicLevel.Progress(_duckStartUtc, nowUtc, _duckMs));

    /// <summary>
    /// Ducks everything but a VOG to the show's live-duck level, or lifts it — an anchored ramp
    /// from wherever the factor is now, so a quick on-off never jumps or clicks. A standing
    /// instruction about the room, not a programme source: STOP ALL leaves it, a look recall
    /// leaves it, only the operator (or a cue) lifts it. Idempotent.
    /// </summary>
    public void SetDuck(bool on, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? NowUtc();
        var cfg = _services.State.Stingers;
        if (cfg.DuckActive == on) return;
        _duckFrom = DuckFactorAt(now);
        _duckTo = on ? MusicLevel.Duck(cfg.DuckToPct) : 1.0;
        _duckStartUtc = now;
        _duckMs = cfg.DuckFadeMs;
        cfg.DuckActive = on;
        _services.AudioPlayer.ApplyGains(now);
        Log.Info(on ? "Live duck on." : "Live duck off.");
    }

    /// <summary>Ramps the music to a new level from wherever it is now — a reversal never jumps or clicks.</summary>
    private void StartGain(double to, DateTime now)
    {
        _gainFrom = MusicGainAt(now);   // the anchor is the level actually on air
        _gainTo = to;
        _gainStartUtc = now;
        _gainMs = _services.State.Stingers.FadeMs;
    }

    // ---- firing -----------------------------------------------------------------------

    /// <param name="afterOverride">Round 67.6: this firing's after-policy instead of the item's own — TAKE the preview when the clip ends, for a sting used as the next take's transition.</param>
    /// <param name="ticket">
    /// Round 72, with <see cref="StingerAfter.Take"/>: the take the press froze — its scope words ("" the wall's, "ID a" one
    /// screen, "TICKED", "TILE &lt;id&gt;" a tile's own), the targets it promised (the clip covers those alone when they are
    /// not the whole rig — the programme and every other screen are untouched), where it lands and when it was pressed.
    /// The landing runs that ticket, never a fresh plan. Null: a sting fired from the library over the whole rig.
    /// </param>
    public bool Fire(StingerItemConfig item, DateTime? nowUtc = null, StingerAfter? afterOverride = null, TakeTicket? ticket = null)
    {
        try
        {
            _afterOverride = afterOverride;
            _ticket = ticket;
            _takeScope = ticket?.Scope ?? "";
            _coverTargets = ticket?.Taken;
            return FireCore(item, nowUtc ?? NowUtc());
        }
        finally
        {
            _afterOverride = null;
            _ticket = null;
            _takeScope = "";
            _coverTargets = null;
            NotifyChanged();
        }
    }

    /// <summary>
    /// Round 72: the show was replaced under an open session. The clip, the saved pictures and the ticket are
    /// the last show's — nothing of them may be put back over, or landed on, the show that replaced it — so
    /// the session is forgotten without a restore: the clip's sound released, the after-policy dropped, the
    /// label given back, the recovery pin lifted. A VOG announcement in progress is sound alone and goes on.
    /// </summary>
    public void ForgetSession()
    {
        if (_after is null && !ClipActive && !_stingSoundActive && !_holding) return;
        _services.AudioPlayer.ReleaseStingers();
        _stingSoundActive = false;
        GiveLabelBack();
        Abandon("Show replaced — the sting's session was the last show's and lands nothing.", NowUtc());
        Journal(ActionStatus.Refused, _status);
    }

    /// <summary>The open session's after-policy (the override when the firing carried one), null with no session.</summary>
    public StingerAfter? SessionAfter => _after?.After;

    /// <summary>The take scope the open session will run its TAKE with, "" for the wall's.</summary>
    public string SessionTakeScope => _after is { After: StingerAfter.Take } plan ? plan.Target : "";

    /// <summary>Round 72: the ticket the open session will land — what the press promised — or null with no take waiting.</summary>
    public TakeTicket? SessionTicket => _after is { After: StingerAfter.Take } plan ? plan.Ticket : null;

    private bool FireCore(StingerItemConfig item, DateTime now)
    {
        var name = item.DisplayName;
        if (item.Source == StingerSource.EffectPulse)
        {
            // A pulse is a surge through whatever is on screen: no session, no label, no revert,
            // no after-policy, no change to the music. It fires over anything, and anything fires
            // over it; a re-press restarts the surge from its own rise.
            EffectImpulses.Fire(item.PulsePreset, ShowClock.Seconds, item.PulseMs / 1000.0);
            _pulseId = item.Id;
            _status = $"Pulse: {name}";
            Log.Info($"Effect pulse fired: {name}");
            return true;
        }
        if (string.IsNullOrWhiteSpace(item.Path) || !File.Exists(item.Path))
        {
            _status = $"File missing: {name}";
            return false;
        }
        var isAudio = PlaylistSequencer.IsAudioPath(item.Path);
        var isVideo = !isAudio && PlaylistSequencer.IsVideoPath(item.Path);
        if (!isAudio && !isVideo)
        {
            _status = "VOGs and stingers are sounds or video clips.";
            return false;
        }
        if (_resolving)
        {
            // A stinger's after-policy fired a cue that fires a stinger: the show would run on by
            // itself. The cue fails at this action and the first stinger falls back to Return.
            _status = "A stinger cannot fire from another stinger's after-policy.";
            return false;
        }

        if (isAudio && item.Kind == StingerKind.Vog)
        {
            return FireVogSound(item, now);
        }

        if (isAudio)
        {
            // A sting sound is a transition hit: it replaces whatever owns the screens — a running
            // clip or a held frame — and the previous content comes back (a no-op when nothing is
            // up); an announcement in progress leaves under it.
            _holding = false;
            _holdUntilUtc = null;
            StopClipIfAny(restore: true);
            ReleaseVogSound();
            if (!_services.AudioPlayer.PlayStinger(item.Path, item.VolumePct, StingerKind.Sting))
            {
                _status = "Audio stingers need Windows audio.";
                return false; // nothing opened: no fade, no label, no name
            }
            _stingSoundActive = true;
            OpenSession(item, now);
            _status = $"On air: {name}";
            return true;
        }

        // A clip takes the air and reverts to the air — it works the same whether the operator is
        // programming in the sandbox or driving the program directly. Chained clips keep the
        // original pre-sting content as the revert target, and a hold is released without
        // restoring because the incoming clip is about to own the screens; StopClipIfAny is not
        // called on this path, because it would drop that saved content. A VOG sound in progress
        // leaves: a new VOG replaces the old one, and a transition hit ends an announcement.
        _holding = false;
        _holdUntilUtc = null;
        ReleaseVogSound();
        var state = _services.AirState;
        if (_savedLook is null)
        {
            // The content to come back to. A clip nobody owns any more — an orphan a fault left on
            // the screens — is never it: the last show that was on before a clip is, so a press over
            // a dead clip still comes back to the show, and a crash mid-clip never pins a clip as the
            // show to restore.
            if (StingerLibrary.IsClipOnAir(state) && BestKnownShow() is { } known)
            {
                _savedLook = known;
            }
            else
            {
                _savedLook = LookService.Capture(state);
                if (!StingerLibrary.IsClipOnAir(state)) _lastGoodLook = _savedLook;
            }
            _savedCustom = state.Output.Placements.Select(p => (p.ScreenId, p.UseCustomPattern))
                .Concat(state.Output.CanvasNames.Select(c => (c.MemberKey, c.UseCustomPattern)))
                .ToList();
        }
        // A decoder for this file that is already open — the same clip pressed again while it plays,
        // or a leftover the preview still references — is told to play from the top once the air
        // carries the clip; until it rolls, its "ended" is the old ending, not this one.
        var clipKey = InputKeys.Video(item.Path);
        var before = InputBus.For(clipKey);
        _mountAtFire = before;
        _mountWasEndedAtFire = before is { IsEnded: true };
        _lastPosition = -1;
        _positionMovedUtc = now;
        _clipHeldSinceUtc = null; // a hold is one firing's: this clip starts running
        _statusBeforeHold = null;

        // Blackout is transport, never sandboxed: PublishBoth copies the live flag onto the
        // frozen program, so lifting it has to happen on the live state or it is overwritten.
        _services.State.Blackout = false;
        if (item.Kind == StingerKind.Sting)
        {
            // The picture dissolves into the clip over the sting fade; 0 is a hard cut, which is a
            // property of the snapshot, not of the show's transition setting.
            var ms = _services.State.Stingers.FadeMs;
            if (ms > 0) _services.Bus.FadeOnNextPublish(ms);
            else _services.Bus.CutOnNextPublish();
        }
        var scoped = ScopedCover(state, _coverTargets);
        _services.EditAir(air =>
        {
            air.Blackout = false;
            if (scoped is not null)
            {
                // Round 67.6: a sting that is one take's transition covers that take's screens alone. The clip
                // becomes each one's own picture — pinned as a take pins, so a full send lifts it — and the
                // programme and every other screen are untouched; what each showed before is kept to put back.
                _savedScoped = new List<ScopedSave>(scoped.Count);
                foreach (var target in scoped)
                {
                    var had = air.Independent.FirstOrDefault(x => x.ScreenId == target);
                    _savedScoped.Add(new ScopedSave(target, had is null ? null : JsonUtil.ClonePattern(had.Pattern), ContentTargets.UsesOwnPattern(air, target), had?.PinnedByTake ?? false));
                    var assignment = ContentTargets.EnsureAssignment(air, target);
                    assignment.Pattern.Kind = PatternKind.Media;
                    var own = assignment.Pattern.Media;
                    own.Source = MediaSource.Video;
                    own.VideoPath = item.Path;
                    own.Loop = false;
                    own.Mute = false;
                    own.VolumePct = item.VolumePct;
                    assignment.PinnedByTake = true;
                    ContentTargets.SetOwnPattern(air, target, true);
                }
                return;
            }
            air.Pattern.Kind = PatternKind.Media;
            var media = air.Pattern.Media;
            media.Source = MediaSource.Video;
            media.VideoPath = item.Path;
            media.Loop = false;
            media.Mute = false;
            media.VolumePct = item.VolumePct;
            foreach (var p in air.Output.Placements)
            {
                if (!p.FollowsCues) continue;   // a locked monitor keeps its picture through the clip
                p.UseCustomPattern = false;     // the clip owns every other screen
            }
            foreach (var c in air.Output.CanvasNames)
            {
                if (ScreenRoles.IsLocked(air, c.MemberKey)) continue;
                c.UseCustomPattern = false;     // and every joined canvas
            }
        });
        _cover = scoped;
        _overrideKey = ContentKey(_services.AirState);
        _clipPath = item.Path;
        _firedUtc = now;
        // A decoder an earlier hold left paused would sit on its first frame with a session that
        // never ends: this firing plays it.
        if (before is { IsPaused: true } && !before.SetPaused(false))
        {
            Log.Warn($"The decoder already open for '{name}' was left paused and could not be told to play on.");
        }
        if (before is not null && !_services.Video.RestartIfMounted(clipKey))
        {
            Log.Warn($"The decoder already open for '{name}' could not be told to play from the top.");
        }
        _services.PinAirLook(_savedLook); // a crash must come back to the show, never to the clip
        OpenSession(item, now);
        _status = $"Clip on screens: {name}";
        Log.Info($"{StingerLibrary.KindWord(item.Kind)} fired: {name}");
        return true;
    }

    /// <summary>
    /// The show to put back when the content on the screens is a clip nobody owns: the content the
    /// last clip was fired over, else the look recorded as on air, else the one before it. Null
    /// when nothing is known — the desk then says so rather than guessing a picture.
    /// </summary>
    private string? BestKnownShow()
    {
        if (_lastGoodLook is { Length: > 0 }) return _lastGoodLook;
        var state = _services.State;
        foreach (var id in new[] { _services.AirLookId, _services.PreviousAirLookId })
        {
            if (id.Length == 0) continue;
            if (LookService.Find(state, id) is { Json.Length: > 0 } look && !StingerLibrary.IsClipLook(state, look.Json)) return look.Json;
        }
        return null;
    }

    /// <summary>
    /// A VOG sound is an announcement: it plays over whatever is on — the show, a sting clip, a
    /// held frame, a sting sound, a VOG clip — and ducks all of it rather than stopping any of it.
    /// It never touches the screens, the session or the label of something that owns them; with
    /// nothing else on, it names the air as before. One announcement at a time: a new VOG sound
    /// releases the old one.
    /// </summary>
    private bool FireVogSound(StingerItemConfig item, DateTime now)
    {
        var name = item.DisplayName;
        ReleaseVogSound();
        if (!_services.AudioPlayer.PlayStinger(item.Path, item.VolumePct, StingerKind.Vog))
        {
            _status = "Audio stingers need Windows audio.";
            return false; // nothing opened: no duck, no label, no name
        }
        _vogSoundActive = true;
        _vogSoundName = name;
        _vogSoundId = item.Id;
        _vogSoundStartUtc = now;
        if (!SessionOpen)
        {
            TakeLabel($"VOG: {name}");
            _vogSoundHasLabel = true;
        }
        RefreshNames();
        _services.AudioPlayer.ApplyGains(now); // the duck lands now, not at the next poll
        _status = $"On air: {name}";
        return true;
    }

    /// <summary>The announcement leaves — a fade to silence over the stop fade — and gives back what it took.</summary>
    private void ReleaseVogSound()
    {
        if (!_vogSoundActive) return;
        _services.AudioPlayer.ReleaseStingers(StingerKind.Vog);
        EndVogSound();
    }

    private void EndVogSound()
    {
        _vogSoundActive = false;
        _vogSoundName = "";
        _vogSoundId = "";
        NotifyChanged();
        if (_vogSoundHasLabel)
        {
            _vogSoundHasLabel = false;
            GiveLabelBack();
        }
        RefreshNames();
    }

    /// <summary>What the desk, the wire and the journal call "on air": the session's item, else the announcement.</summary>
    private void RefreshNames()
        => _services.State.Stingers.PlayingName = _sessionName.Length > 0 ? _sessionName : _vogSoundName;

    /// <summary>The fade opens only here, after the fire has committed — a failed press leaves the music alone.</summary>
    private void OpenSession(StingerItemConfig item, DateTime now)
    {
        StartGain(item.Kind == StingerKind.Sting ? 0 : 1, now);
        _after = item.Kind == StingerKind.Sting
            ? new AfterPlan(item.DisplayName, _afterOverride ?? item.After, _afterOverride == StingerAfter.Take ? _takeScope : item.AfterTarget, item.MusicReturns,
                            _afterOverride == StingerAfter.Take ? _ticket : null)
            : null;
        _sessionName = item.DisplayName;
        _sessionId = item.Id;
        _sessionStartUtc = now;
        _sessionKind = item.Kind;
        RefreshNames();
        TakeLabel(item.Kind == StingerKind.Sting ? $"STING: {item.DisplayName}" : $"VOG: {item.DisplayName}");
    }

    /// <summary>
    /// Stops whatever is on air. A clip, or a held frame, reverts to the previous content; an
    /// after-policy is cancelled, never fired — STOP means stop. Sounds fade out over the stop
    /// fade, never a cut. The music always comes back.
    /// </summary>
    public void Stop(DateTime? nowUtc = null)
    {
        try
        {
            StopCore(nowUtc ?? NowUtc());
        }
        finally
        {
            NotifyChanged();
        }
    }

    private void StopCore(DateTime now)
    {
        var ownedTheScreens = ClipActive || _holding;
        _services.AudioPlayer.ReleaseStingers();
        _stingSoundActive = false;
        _vogSoundActive = false;
        _vogSoundName = "";
        _vogSoundId = "";
        _vogSoundHasLabel = false;       // the session's close gives the label back below
        _holding = false;
        _holdUntilUtc = null;
        _after = null;                   // cancelled before anything can read it
        StopClipIfAny(restore: true);    // a hold kept the saved content, so this is the Return path
        StartGain(1, now);
        CloseSession(giveLabelBack: true);
        _status = "Ready.";
        if (!ownedTheScreens) PutBackOrphan();
    }

    /// <summary>
    /// STOP means stop, session or no session. A clip on the screens that nothing owns — a fault
    /// left it there, a relaunch put it back — goes: the last show that was on comes back, and the
    /// journal says so. With no show known the desk says that too, rather than guess a picture.
    /// </summary>
    private void PutBackOrphan()
    {
        var air = _services.AirState;
        if (StingerLibrary.ClipOnAir(air) is not { } orphan) return;
        if (BestKnownShow() is { } show)
        {
            _services.EditAir(target => LookService.Apply(show, target, lowerThird: false));
            _status = $"'{orphan.DisplayName}' was on the screens with nothing owning it — previous content back.";
            Journal(ActionStatus.Done, _status);
            Log.Warn(_status);
            return;
        }
        _status = $"'{orphan.DisplayName}' is on the screens with no previous content known — recall a look to move on.";
        Log.Warn(_status);
    }

    // ---- the poll ---------------------------------------------------------------------

    private void Tick(DateTime now)
    {
        try
        {
            // 1. An announcement reached its natural end: the duck lifts (the gains re-apply on
            //    the player's poll), the name clears, and the label goes back if it was the VOG's.
            if (_vogSoundActive && !_services.AudioPlayer.VogSoundPlaying)
            {
                EndVogSound();
                _services.AudioPlayer.ApplyGains(now);
            }

            //    A sting sound reached its natural end: the session closes here — its after-policy
            //    runs — unless a clip or a hold still owns the screens.
            if (_stingSoundActive && !_services.AudioPlayer.StingSoundPlaying)
            {
                _stingSoundActive = false;
                if (!ClipActive && !_holding)
                {
                    EndSession(now);
                    return;
                }
            }

            // 2. A held stinger: only the operator, the hold limit or STOP moves it.
            if (_holding)
            {
                if (CoverMoved(_services.AirState))
                {
                    // Their TAKE / GO / look recall is the release. Their choice stands, no revert.
                    Abandon("Operator took over — the sting hold is released.", now);
                    return;
                }
                if (_holdUntilUtc is { } deadline && now > deadline) TimeOutHold(now);
                return;
            }

            if (!ClipActive) return;

            var state = _services.AirState;
            if (CoverMoved(state))
            {
                // The operator changed the content mid-clip — their choice stands.
                // (Knob tweaks like fit or volume don't count, only what is on screen.)
                Abandon("Operator took over — no revert.", now);
                return;
            }

            var video = InputBus.For(InputKeys.Video(_clipPath));
            if (video is { IsEnded: true })
            {
                // A leftover decoder was ended at the press and told to play again: until it rolls
                // — or for a couple of seconds — its "ended" is the old ending. A player that will
                // not roll again is a clip that could not play, and the show comes back.
                if (ReferenceEquals(video, _mountAtFire) && _mountWasEndedAtFire && !video.IsPlaying)
                {
                    if ((now - _firedUtc).TotalSeconds > RestartGraceSeconds) FailedClip(now, "Clip could not play again — previous content back.");
                    return;
                }
                EndSession(now);
                return;
            }
            if (video is { IsPlaying: true }) _mountWasEndedAtFire = false; // it rolled: any ending from here is this one

            // Held by an operator: the clip is still by their hand, not stuck. Neither guard below
            // counts the hold, whether the decoder says it plays under a pause or not.
            if (_clipHeldSinceUtc is not null) return;

            // No decode after a while (libVLC missing, unreadable file): put the show back. A
            // stuck stinger never runs its after-policy — the clip never played, so moving the
            // show on would be a lie.
            var stuck = video is null || (!video.IsPlaying && video.DurationSeconds <= 0);
            if (stuck && (now - _firedUtc).TotalSeconds > 12)
            {
                FailedClip(now, "Clip could not play — previous content back.");
                return;
            }

            // A clip that says it plays but whose position has not moved for a good while is stuck
            // in its decoder (a hardware decoder that gave up, a file that stopped reading): it would
            // otherwise hold the screens for ever with a session the desk cannot end. The show comes
            // back; the after-policy never runs, because the clip never landed.
            if (video is { IsPlaying: true } && video.DurationSeconds > 0)
            {
                var position = video.PositionSeconds;
                if (_lastPosition < 0 || Math.Abs(position - _lastPosition) > 0.05)
                {
                    _lastPosition = position;
                    _positionMovedUtc = now;
                }
                else if ((now - _positionMovedUtc).TotalSeconds > StallSeconds)
                {
                    FailedClip(now, "Clip stalled — previous content back.");
                }
            }
        }
        catch (Exception ex)
        {
            // A probe that throws — a decoder mid-dispose, a device gone, a tally listener — must
            // never end the session: the clip would stay on the screens with nothing owning it and
            // STOP unable to bring the show back (the orphan of the round-14 report). The session is
            // kept exactly as it is and the next tick reads again; the fault is counted and told
            // once a minute.
            TickFaults++;
            var at = NowUtc();
            if ((at - _lastFaultLoggedUtc).TotalSeconds >= 60)
            {
                _lastFaultLoggedUtc = at;
                Log.Error("Stinger tick failed — the session is kept and the next tick reads again.", ex);
            }
        }
    }

    // ---- the end of a session ---------------------------------------------------------

    /// <summary>What happens when the item lands: a VOG puts the content back; a stinger runs its after-policy.</summary>
    private void EndSession(DateTime now)
    {
        if (_after is not { } plan)
        {
            var wasClip = ClipActive;
            StopClipIfAny(restore: true);
            _status = wasClip ? "Clip finished — previous content back." : "Ready.";
            if (wasClip) Journal(ActionStatus.Done, _status);
            CloseSession(giveLabelBack: true);
            return;
        }

        switch (plan.After)
        {
            case StingerAfter.Manual when ClipActive:
            {
                // The clip's last frame stays on air. The session, the saved content and the
                // music stay as they are until the operator takes the screens, the hold limit
                // passes, or STOP puts the show back.
                _holding = true;
                _holdUntilUtc = _services.State.Stingers.HoldSeconds > 0
                    ? now.AddSeconds(_services.State.Stingers.HoldSeconds)
                    : null;
                _status = "Holding on the sting — TAKE the preview or GO the next cue.";
                _ourLabel = $"STING HOLD: {plan.Name}";
                _services.AirLabel = _ourLabel;
                _services.Journal.Record(ActionOrigin.Stinger.Label, "StingerHold", plan.Name,
                    ActionStatus.Requested.ToString(), _status);
                return;
            }

            case StingerAfter.Take:
            {
                // Round 67.6: the sting was a take's transition. The pictures before the clip come back first —
                // inside the one edit, never on a frame — so the take reads the screens as they were, lands its
                // preview on its scope and keeps everything outside it; the label goes back first too, so the take
                // names the air after the show it was fired over. A take that cannot run leaves the show back.
                var moved = false;
                var detail = "";
                _services.BulkEdit(() =>
                {
                    StopClipIfAny(restore: true);
                    GiveLabelBack();
                    moved = RunAfter(plan, out _, out detail);
                });
                _status = moved
                    ? "Sting done — the show moved on."
                    : "Sting could not move the show on — previous content back.";
                Journal(moved ? ActionStatus.Done : ActionStatus.Failed,
                        detail.Length > 0 ? $"{_status} {detail}" : _status);
                SettleMusic(plan, now);
                CloseSession(giveLabelBack: false);
                return;
            }

            case StingerAfter.Next:
            case StingerAfter.Custom:
            {
                var moved = false;
                var afterLabel = "";
                var detail = "";
                _services.BulkEdit(() =>
                {
                    // The follow-on runs while the saved content is still held, so a follow-on
                    // that cannot run — or that changes nothing on the screens — is a Return.
                    moved = RunAfter(plan, out afterLabel, out detail);
                    var pictureMoved = CoverMoved(_services.AirState);
                    StopClipIfAny(restore: !moved || !pictureMoved);
                });
                _status = moved
                    ? "Sting done — the show moved on."
                    : "Sting could not move the show on — previous content back.";
                Journal(moved ? ActionStatus.Done : ActionStatus.Failed,
                        detail.Length > 0 ? $"{_status} {detail}" : _status);
                SettleMusic(plan, now);
                CloseSession(giveLabelBack: !moved, afterLabel);
                return;
            }

            default:
            {
                // Return, Manual on a sound (nothing on the screens to hold), and any value this
                // build does not understand: the show comes back.
                var wasClip = ClipActive;
                StopClipIfAny(restore: true);
                _status = wasClip ? "Sting done — previous content back." : "Sting done.";
                Journal(ActionStatus.Done, _status);
                SettleMusic(plan, now);
                CloseSession(giveLabelBack: true);
                return;
            }
        }
    }

    /// <summary>Runs Next / Custom. False, with a reason, rather than ever leaving the clip up.</summary>
    private bool RunAfter(in AfterPlan plan, out string afterLabel, out string detail)
    {
        afterLabel = "";
        detail = "";
        if (_resolving)
        {
            detail = "A sting was already moving the show on.";
            return false;
        }
        _resolving = true;
        try
        {
            if (plan.After == StingerAfter.Take)
            {
                // Round 67.6: the sting was the next take's transition — the preview lands as the clip ends,
                // through the same verb the key runs (the wall's scope, or one tile's own take). Round 72: on
                // the ticket the press froze — what it promised, less a lock since, never more — when the
                // press left one; the scope words alone are an item's own after-policy.
                var take = plan.Ticket is { } ticket
                    ? _services.Actions.Land(ticket)
                    : plan.Target.StartsWith("TILE ", StringComparison.Ordinal)
                        ? _services.Actions.Execute(ShowActionKind.ScreenTake, ActionOrigin.Stinger, plan.Target[5..])
                        : _services.Actions.Execute(ShowActionKind.Take, ActionOrigin.Stinger, plan.Target);
                if (!take.Ok)
                {
                    detail = take.Message;
                    return false;
                }
                afterLabel = "";
                return true;
            }
            if (plan.After == StingerAfter.Next)
            {
                var caller = CueStacks.Caller(_services.State);
                var stack = plan.Target.Length == 0 ? caller : CueStacks.Find(_services.State, plan.Target);
                if (stack is null)
                {
                    detail = $"No cue list '{plan.Target}'.";
                    return false;
                }

                if (ReferenceEquals(stack, caller))
                {
                    // The caller's own next cue, through the one gate a caller's GO uses: not
                    // armed, HOLD, blackout, executing, no standby and the lockout all still
                    // refuse. A sting must never open a confirm window on the caller's behalf, so
                    // a cue that asks for one is refused here rather than half-started.
                    if (_services.CueStack.StandbyCue is { RequireConfirm: true })
                    {
                        detail = "The next cue asks for a confirm — press GO.";
                        return false;
                    }
                    var r = _services.CueStack.Go(ActionOrigin.Stinger);
                    detail = r.Message;
                    if (r.Ok) afterLabel = _services.AirLabel;
                    return r.Ok;
                }

                // Any other list (typically the clicker list) uses the verb a cue already uses to
                // hand the room to a list: it skips disabled and broken cues and says what it skipped.
                var lr = _services.Actions.Execute(ShowActionKind.ListGo, ActionOrigin.Stinger, stack.Id);
                detail = lr.Message;
                if (lr.Ok)
                {
                    var rt = _services.Cues.For(stack);
                    if (rt.CurrentIndex >= 0 && rt.CurrentIndex < stack.Cues.Count)
                    {
                        var c = stack.Cues[rt.CurrentIndex];
                        afterLabel = $"{c.Number} {c.Name}";
                    }
                }
                return lr.Ok;
            }

            var target = StingerLibrary.ResolveAfter(_services.State, plan.Target);
            switch (target.Kind)
            {
                case AfterTargetKind.Look:
                {
                    var r = _services.Actions.Execute(ShowActionKind.ApplyLook, ActionOrigin.Stinger, target.Id);
                    detail = r.Message;
                    return r.Ok; // the look recall already named the air
                }
                case AfterTargetKind.Cue:
                {
                    var r = _services.Actions.Execute(ShowActionKind.CueFire, ActionOrigin.Stinger, target.Id);
                    detail = r.Message;
                    if (r.Ok) afterLabel = target.Label;
                    return r.Ok;
                }
                default:
                    detail = plan.Target.Length == 0 ? "No look or cue is chosen." : $"No look or cue '{plan.Target}'.";
                    return false;
            }
        }
        finally
        {
            _resolving = false;
        }
    }

    private void TimeOutHold(DateTime now)
    {
        var plan = _after;
        _holding = false;
        _holdUntilUtc = null;
        StopClipIfAny(restore: true);
        _status = "Sting hold timed out — previous content back.";
        Journal(ActionStatus.Done, _status);
        if (plan is { } p) SettleMusic(p, now);
        CloseSession(giveLabelBack: true);
    }

    /// <summary>The clip never played (or stopped playing): the show comes back, the music comes back, and no after-policy runs.</summary>
    private void FailedClip(DateTime now, string status)
    {
        StopClipIfAny(restore: true);
        _status = status;
        Journal(ActionStatus.Failed, _status);
        Log.Warn(_status);
        StartGain(1, now);
        CloseSession(giveLabelBack: true);
    }

    private void SettleMusic(in AfterPlan plan, DateTime now)
    {
        if (plan.MusicReturns)
        {
            StartGain(1, now);
            return;
        }
        // The track stops for good and the next ▶ Play comes up at full. The live model, never
        // EditAir: the track is not in the snapshot and the player reads the model every poll.
        _gainFrom = _gainTo = 1;
        _gainMs = 0;
        _services.State.AudioPlayer.Playing = false;
    }

    private void CloseSession(bool giveLabelBack, string afterLabel = "")
    {
        _after = null;
        _sessionName = "";
        _sessionId = "";
        _sessionKind = null;
        RefreshNames();
        _services.PinAirLook(null);
        NotifyChanged();
        if (giveLabelBack)
        {
            GiveLabelBack();
            return;
        }
        // A cue the sting moved on to names the air the way a caller's GO does — "01.010 Sponsor",
        // whatever its actions said in between; a look names itself.
        if (afterLabel.Length > 0) _services.AirLabel = afterLabel;
        _labelBefore = null;
        _ourLabel = "";
    }

    private void Journal(ActionStatus status, string detail)
        => _services.Journal.Record(ActionOrigin.Stinger.Label, ShowActionKind.StingerStop.ToString(),
            _services.State.Stingers.PlayingName, status.ToString(), detail);

    /// <summary>What is on screen, ignoring knobs: pattern kind, media source and file.</summary>
    private static string ContentKey(ShowState state)
        => $"{state.Pattern.Kind}|{state.Pattern.Media.Source}|{state.Pattern.Media.VideoPath}";

    /// <summary>
    /// The screens a scoped cover holds (round 67.6): the take's targets that are in the rig — or null when
    /// they are every unlocked screen the whole cover takes anyway, so a full take under a sting is the
    /// sting as it always was.
    /// </summary>
    private IReadOnlyList<string>? ScopedCover(ShowState state, IReadOnlyList<string>? targets)
    {
        if (targets is null) return null;
        var rig = Rig.Targets(state, _services.Screens.All).Where(t => !ScreenRoles.IsLocked(state, t)).ToList();
        var set = new HashSet<string>(targets, StringComparer.Ordinal);
        return rig.All(set.Contains) ? null : rig.Where(set.Contains).ToList();
    }

    /// <summary>The operator moved what the clip covers: the programme under a whole cover; any covered screen's own picture under a scoped one.</summary>
    private bool CoverMoved(ShowState state)
    {
        if (_cover is null) return ContentKey(state) != _overrideKey;
        foreach (var target in _cover)
        {
            var shown = LookService.Shown(state, target);
            if (shown.Kind != PatternKind.Media || shown.Media.Source != MediaSource.Video || shown.Media.VideoPath != _clipPath) return true;
        }
        return false;
    }

    private void StopClipIfAny(bool restore)
    {
        if (!ClipActive) return;
        var saved = _savedLook;
        var savedCustom = _savedCustom;
        var scoped = _savedScoped;
        _clipPath = "";
        _savedLook = null;
        _savedCustom = null;
        _savedScoped = null;
        _cover = null;
        _overrideKey = "";
        if (!restore) return;
        if (scoped is not null)
        {
            // A scoped cover touched its screens alone: their own pictures before the clip come back — the
            // picture, the flag and the pin each had, or no own picture at all — and nothing else moves.
            _services.EditAir(air =>
            {
                foreach (var s in scoped)
                {
                    var assignment = air.Independent.FirstOrDefault(x => x.ScreenId == s.Target);
                    if (s.Before is null)
                    {
                        if (assignment is not null) air.Independent.Remove(assignment);
                    }
                    else if (assignment is not null)
                    {
                        ModelCopier.Copy(s.Before, assignment.Pattern);
                        assignment.PinnedByTake = s.WasPinned;
                    }
                    ContentTargets.SetOwnPattern(air, s.Target, s.WasCustom);
                }
            });
            return;
        }
        if (saved is null) return;

        var blackoutNow = _services.State.Blackout; // an operator blackout during the clip stands (live flag)
        _services.EditAir(air =>
        {
            LookService.Apply(saved, air, lowerThird: false);   // whoever took it off or put another up during the clip meant it
            air.Blackout = blackoutNow;
            foreach (var (target, wasCustom) in savedCustom ?? new())
            {
                ContentTargets.SetOwnPattern(air, target, wasCustom);
            }
        });
    }

    /// <summary>The operator took the show: nothing reverts, no after runs, the music comes back — leaving it silent would be a trap.</summary>
    private void Abandon(string status, DateTime now)
    {
        _clipPath = "";
        _savedLook = null;
        _savedCustom = null;
        _savedScoped = null;
        _cover = null;
        _overrideKey = "";
        _holding = false;
        _holdUntilUtc = null;
        _after = null;
        _sessionName = "";
        _sessionId = "";
        _sessionKind = null;
        RefreshNames();    // an announcement still playing keeps its name
        _status = status;
        StartGain(1, now);
        _services.PinAirLook(null);
        NotifyChanged();
        _labelBefore = null; // the operator's own action named what is on air now
        _ourLabel = "";
        _vogSoundHasLabel = false;
    }

    /// <summary>The LIVE strip says what plays; a chain keeps the original label to give back.</summary>
    private void TakeLabel(string label)
    {
        _labelBefore ??= _services.AirLabel;
        _ourLabel = label;
        _services.AirLabel = _ourLabel;
    }

    /// <summary>The strip goes back to what it said — unless a look or a cue claimed it meanwhile: that claim stands.</summary>
    private void GiveLabelBack()
    {
        if (_labelBefore is { } before && _services.AirLabel == _ourLabel) _services.AirLabel = before;
        _labelBefore = null;
        _ourLabel = "";
    }

    /// <summary>Stops first, so a clip or a hold is never left for the settings saver to write as the show.</summary>
    public void Dispose()
    {
        Stop();
        _timer.Stop();
    }
}
