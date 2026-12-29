using Patterns.Audience;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Threading;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Platform.Windows;

namespace Patterns.App.Services;

/// <summary>
/// Answers the wire (TCP, the web remote, OSC, Companion, the devices) on the UI thread. A parsed
/// line is a show action already — the same typed verb the operator's own keys use — so the router
/// has nothing to translate: it runs the action through <see cref="ShowActions"/>, shapes the
/// reply, answers the handshakes and queries itself, and builds the state JSON remotes display.
/// Needs no window.
/// </summary>
public sealed class CommandRouter : IRouter
{
    private readonly AppServices _services;

    public CommandRouter(AppServices services)
    {
        _services = services;
    }

    /// <summary>
    /// Round 83: the seam the wire's fault tests use — a predicate that makes a command throw before the router's own
    /// catch can see it, the way a parser or a greeting throws outside it, so a handler can be shown to answer ERR and
    /// carry on. Null on a desk.
    /// </summary>
    public static Func<RemoteCommand, bool>? FaultOn { get; set; }

    /// <summary>Runs one command on the UI thread; returns the protocol response line.</summary>
    public Task<string> ExecuteAsync(RemoteCommand cmd, ActionOrigin? origin = null) => ExecuteAsync(cmd, origin, null);

    /// <summary>
    /// Runs one command on the UI thread, <paramref name="started"/> called there as it takes it — before any part handed to the network,
    /// a model or a worker, whose time is no wait of that thread; first call counts — and returns the protocol response line.
    /// </summary>
    public async Task<string> ExecuteAsync(RemoteCommand cmd, ActionOrigin? origin, Action? started)
    {
        if (FaultOn?.Invoke(cmd) == true) throw new InvalidOperationException("a fault injected at the router's seam");
        try
        {
            // The arcade's status from a desk is the arcade nodes' — asked on their wires, off the UI thread.
            if (cmd.Kind is RemoteCommandKind.ArcadeStatus or RemoteCommandKind.PlayStatus && _services.Profile != NodeKind.Arcade
                && await UiThread.InvokeAsync(() =>
                {
                    started?.Invoke();                                                          // the desk's thread's part: the arcade list
                    return _services.Nodes.Arcades().Count;
                }) > 0)
            {
                var head = cmd.Kind == RemoteCommandKind.ArcadeStatus ? "ARCADE " : "PLAY ";
                return ControlProtocol.Ok(await _services.Nodes.AskArcadesAsync(head + (cmd.Text.Length == 0 ? "STATUS" : cmd.Text)));
            }
            if (cmd.Kind == RemoteCommandKind.AssistantAsk)
            {
                // The key is the desk's alone unless the desk said a node may ask — Remote page, or the setting.
                if (!_services.State.Control.AssistantOnWire) return ControlProtocol.Err("the assistant is not on the wire — Remote page, 'Nodes may ask the assistant'");
                // The desk's assistant for a node (a hub's queue, a caller's brief): one ask, the reply as JSON, the network off the UI thread.
                var question = cmd.Text.StartsWith("moderate ", StringComparison.OrdinalIgnoreCase) ? PlayService.ModerationQuestion(cmd.Text[9..].Trim()) : cmd.Text;
                var answer = await UiThread.InvokeAsync(() =>
                {
                    started?.Invoke();                                                          // the model's answer is not the desk's thread's wait
                    return _services.Assistant.AskAsync(question);
                });
                return ControlProtocol.Ok(JsonUtil.SerializeCompact(new { sent = answer.Sent, status = answer.Status, inScope = answer.Reply?.InScope ?? false, reply = answer.Reply?.Reply ?? "" }));
            }
            if (cmd.Kind == RemoteCommandKind.EyeAt)
            {
                // The record at an instant, the page untouched: the journal and the metrics file are read on a worker,
                // never on the UI thread, and the reply waits for that read.
                return await UiThread.InvokeAsync(() =>
                {
                    started?.Invoke();                                                          // the worker's read is not the desk's thread's wait
                    return _services.Eye.JsonAtAsync(cmd.Text);
                });
            }
            return await UiThread.InvokeAsync(() =>
            {
                started?.Invoke();
                return Execute(cmd, origin ?? new ActionOrigin(OriginKind.Tcp));
            });
        }
        catch (Exception ex)
        {
            Log.Error("Remote command failed.", ex);
            return ControlProtocol.Err(ex.Message);
        }
    }

    /// <summary>The answer CONTEXT POST hears from every door but the wire's port (Show Bus 1.3 §6).</summary>
    public const string ContextPostElsewhere = "CONTEXT POST is taken on the wire (TCP) alone, from a link LINK verified with a key of scope post for the node it names";

    /// <summary>A revision the tablet long-polls on: bumped by the control service on every push-worthy change.</summary>
    public Func<long>? Rev { get; set; }

    /// <summary>
    /// A handshake or a query is answered here; an action — every verb of the wire is one, parsed
    /// straight into the show's vocabulary — goes through the one executor, and the reply carries
    /// what a controller wants to know about it.
    /// </summary>
    private string Execute(RemoteCommand cmd, ActionOrigin origin)
    {
        switch (cmd.Kind)
        {
            case RemoteCommandKind.Ping:
                // Round 87: "PING <t1>" from the web or OSC is the clock exchange too (t2 = t3: no line to read apart from its answer).
                if (ClockPing.Stamp(cmd.Text) is { } t1)
                {
                    var now = ClockPing.Ms(ShowClock.UtcNow);
                    return ClockPing.Pong(t1, now, now);
                }
                return ControlProtocol.Ok("PONG");
            case RemoteCommandKind.Auth:
            case RemoteCommandKind.AuthProof:
            case RemoteCommandKind.Nonce:
                // Round 87: pairing is a connection's, and only the wire has connections — the web sends X-Patterns-Token on each request.
                return ControlProtocol.Err("AUTH, AUTH-PROOF and NONCE are the wire's (TCP); the web sends X-Patterns-Token with each request");
            case RemoteCommandKind.Link:
                // Show Bus 1.3 §13.6.4: a PeerLink proves itself on a connection — the wire's (TCP), whose port holds its one proof.
                return ControlProtocol.Err("the PeerLink handshake is the wire's (TCP); the web sends X-Patterns-Token with each request");
            case RemoteCommandKind.Context:
                return ControlProtocol.Ok(ContextJson());
            case RemoteCommandKind.ContextPost:
                // Show Bus 1.3 §6: taken by the wire's port alone, from a link LINK verified — never from the web, OSC, a deck's
                // line through the router, a running order or an assistant; the JSON is never echoed.
                return ControlProtocol.Err(ContextPostElsewhere);
            case RemoteCommandKind.Status:
                return ControlProtocol.Ok(StateJson());
            case RemoteCommandKind.Unknown:
                return ControlProtocol.Err($"unknown command '{cmd.Text}'");
            case RemoteCommandKind.Hello:
                return ControlProtocol.Ok(); // the connection renamed its origin; nothing to run
            case RemoteCommandKind.CueList:
                return ControlProtocol.Ok(CueListJson());
            case RemoteCommandKind.TwinStatus:
                return ControlProtocol.Ok(_services.Twin.StatusJson());
            case RemoteCommandKind.ShowLockStatus:
                return ControlProtocol.Ok(_services.ShowLock.StatusJson());
            case RemoteCommandKind.CalibrationStatus:
                return ControlProtocol.Ok(_services.Calibration.StatusJson());
            case RemoteCommandKind.NodesStatus:
                return ControlProtocol.Ok(_services.Nodes.StatusJson());
            case RemoteCommandKind.StagewatchStatus:
                return ControlProtocol.Ok(JsonSerializer.Serialize(StagewatchRow(_services.Apps(DateTime.UtcNow))));   // G34: STATE's bus.stagewatch row, one projection
            case RemoteCommandKind.StageStatus:
                return ControlProtocol.Ok(_services.Stage.StatusJson());
            case RemoteCommandKind.ArcadeStatus:
                return ControlProtocol.Ok(_services.Arcade.StatusJson(cmd.Text));
            case RemoteCommandKind.PlayStatus:
                return ControlProtocol.Ok(_services.Play.StatusJson(cmd.Text));
            case RemoteCommandKind.RigDayStatus:
                return ControlProtocol.Ok(_services.RigDay.StatusJson(cmd.Text));
            case RemoteCommandKind.Menu:
                return MenuQuery.Answer(_services, cmd.Text);
            case RemoteCommandKind.ScreenSignal:
                return ControlProtocol.Ok(_services.Actions.SignalJson(cmd.Text));
            case RemoteCommandKind.ScreenEdid:
                return ControlProtocol.Ok(_services.Actions.EdidJson(cmd.Text));
            case RemoteCommandKind.RigStatus:
                return ControlProtocol.Ok(_services.Actions.RigJson());
            case RemoteCommandKind.CommissionStatus:
                return ControlProtocol.Ok(_services.Actions.CommissionJson());
            case RemoteCommandKind.EyeStatus:
                return ControlProtocol.Ok(_services.Eye.Json());
            case RemoteCommandKind.MidiStatus:
                return ControlProtocol.Ok(_services.MidiLearn.Json());
            case RemoteCommandKind.NavStatus:
                return ControlProtocol.Ok(_services.Actions.NavJson());                         // round 74: the rails, the pages, where the desk is
            case RemoteCommandKind.NavDeck:
            case RemoteCommandKind.Record:
                return ControlProtocol.Ok();   // round 74: the wire's port keeps these per connection; from the web remote or OSC there is no connection to keep them for
        }

        var action = cmd.Action;
        var result = _services.Actions.Execute(action, origin);
        var stack = _services.CueStack;
        switch (action.Kind)
        {
            case ShowActionKind.CueGo:
            {
                // The OK payload carries the record, so a controller knows what happened, not just that it was heard.
                if (result.Status == ActionStatus.Requested && result.Message.StartsWith("CONFIRM", StringComparison.Ordinal))
                {
                    return ControlProtocol.Ok(JsonSerializer.Serialize(new { outcome = "Confirm", confirm = stack.ConfirmText, standby = StandbyRow(stack.StandbyCue) }));
                }
                return result.Ok
                    ? ControlProtocol.Ok(JsonSerializer.Serialize(new { outcome = result.Status.ToString(), last = LastRow(stack), standby = StandbyRow(stack.StandbyCue), execution = result.Execution?.Id ?? "" }))
                    : ControlProtocol.Err(result.Message);
            }
            case ShowActionKind.CueStandby:
                return result.Ok
                    ? ControlProtocol.Ok(JsonSerializer.Serialize(new { standby = StandbyRow(stack.StandbyCue) }))
                    : ControlProtocol.Err(result.Message);
            // Round 74: the navigator's and the build verbs answer with their words — a deck shows "Look 'Walk-in' saved" on the key it pressed.
            case ShowActionKind.NavPage:
            case ShowActionKind.NavBack:
            case ShowActionKind.NavHome:
            case ShowActionKind.NavSettings:
            case ShowActionKind.LookSave:
            case ShowActionKind.LookUpdate:
            case ShowActionKind.LookDelete:
            case ShowActionKind.CueAdd:
            case ShowActionKind.CueDelete:
            case ShowActionKind.PresetSave:
            case ShowActionKind.LowerThirdNew:
            case ShowActionKind.LowerThirdSwap:
            case ShowActionKind.EyeReplay:                                                       // round 84: the moment's words — a controller shows where the replay stands
            // The clip's transport answers with what the clip did — and what held or ran on with it: "'opener.mp4' paused at
            // 1:02 — the playlist holds with it; VIDEO PLAY runs both on" tells another app the pause was the playlist's too.
            case ShowActionKind.VideoToEnd:
            case ShowActionKind.VideoRestart:
            case ShowActionKind.VideoPlay:
            case ShowActionKind.VideoPause:
            case ShowActionKind.VideoStop:
            case ShowActionKind.VideoSeek:
                return result.Ok ? ControlProtocol.Ok(result.Message.Length > 0 ? result.Message : null) : ControlProtocol.Err(result.Message);
            default:
                return result.Ok ? ControlProtocol.Ok() : ControlProtocol.Err(result.Message);
        }
    }

    /// <summary>The deck the program shows — the click-through's pages — or null when none is on air.</summary>
    private object? DeckRow()
    {
        var wanted = MediaLocator.FindWantedInputs(_services.Bus.Current).FirstOrDefault(w => w.Kind == MediaLocator.WantedKind.Deck);
        if (wanted is null) return null;
        var deck = Patterns.Rendering.Media.InputBus.For(wanted.Key) as Patterns.Rendering.Media.IDeckSource;
        var ends = MediaLocator.FindActiveMedia(_services.AirState, MediaSource.Deck)?.DeckEndsWithGo ?? true;
        return new
        {
            file = System.IO.Path.GetFileName(wanted.Target),
            kind = DeckConversion.KindOf(wanted.Target),                    // PDF, PowerPoint, Keynote, Impress
            page = deck?.Page ?? 0,
            count = deck?.PageCount ?? 0,
            ended = deck is { PageCount: > 0 } d && d.AtEnd,
            endsWithGo = ends,
            converting = deck is PendingDeckSource { Failed: false },        // LibreOffice is still making the PDF
            status = deck?.StatusText ?? "Opening the deck…",
        };
    }

    /// <summary>The audio playlist for remotes: playing, the track on (or up next when stopped), its place and the count, the next, the clock, the rows by place.</summary>
    private object AudioRow(ShowState s)
    {
        var p = _services.AudioPlayer;
        var length = p.LengthSeconds;
        var position = p.PositionSeconds;
        return new
        {
            playing = s.AudioPlayer.Playing,
            track = p.CurrentName,
            n = p.NowIndex + 1,
            count = p.Count,
            next = p.NextName,
            position = (int)Math.Round(position),
            length = (int)Math.Round(length),
            remaining = length > 0 ? (int)Math.Round(Math.Max(0, length - position)) : 0,
            positionText = VideoClock.Format(position),
            lengthText = length > 0 ? VideoClock.Format(length) : "",
            remainingText = length > 0 ? VideoClock.Format(Math.Max(0, length - position)) : "",
            shuffle = s.AudioPlayer.Shuffle,
            loop = s.AudioPlayer.Loop,
            level = (int)Math.Round(s.AudioPlayer.VolumePct),
            status = p.Status,
            items = p.Names().Select((name, i) => new { n = i + 1, name }).ToArray(),
        };
    }

    /// <summary>The clip on air — the caller's VT clock: the file, where it is, what is left, the ten-second word — or null when none.</summary>
    private object? VideoRow()
    {
        var r = _services.VideoOnAir();
        var seq = _services.VideoSeq(r);
        if (r is null) return null;
        return new
        {
            file = r.Name,
            role = r.Role.ToString().ToLowerInvariant(),                   // program, playlist, stinger, layer
            tag = VideoClock.Tag(r),                                       // VT, AUDIO, STINGER CLIP, PLAYLIST
            position = (int)Math.Round(r.PositionSeconds),
            length = (int)Math.Round(r.LengthSeconds),                     // 0 while the decoder has not said
            remaining = (int)Math.Round(r.RemainingSeconds),
            positionText = VideoClock.Format(r.PositionSeconds),
            lengthText = r.HasLength ? VideoClock.Format(r.LengthSeconds) : "",
            remainingText = r.HasLength && !r.Loops ? VideoClock.Format(r.RemainingSeconds) : "",
            text = VideoClock.Describe(r),                                 // "VT sponsor.mp4 · 1:02 / 3:30 · 2:28 left"
            chip = VideoClock.Chip(r),                                     // "VT 2:28"
            playing = r.Playing,
            ended = r.Ended,
            loops = r.Loops,                                               // a loop never comes out
            @out = r.InLast(VideoClock.OutWarningSeconds),                 // the last ten seconds
            call = VideoClock.Call(r),                                     // "OUT IN 7"
            // Round 86: the precise clock for another app counting the clip down by itself (Stagewatch's VT countdown) —
            // milliseconds, null where there is no honest number, and seq to know when to resync.
            key = r.Key,
            positionMs = (long)Math.Round(r.PositionSeconds * 1000),
            lengthMs = r.HasLength ? (long)Math.Round(r.LengthSeconds * 1000) : (long?)null,                 // null until the decoder says
            remainingMs = r.HasLength && !r.Loops ? (long)Math.Round(r.RemainingSeconds * 1000) : (long?)null, // null for a loop or an unknown length
            paused = r.Paused,                                             // an operator's VIDEO PAUSE / STOP
            rate = Math.Round(r.Rate, 3),                                  // what is left in wall time is remainingMs / rate
            seekable = r.CanSeek,
            seq,                                                           // moves on every discontinuity: a new clip, a pause, a seek, the end
            // What VIDEO PAUSE and VIDEO STOP do to this clip, for another app to read before it asks: a playlist item
            // true and true (the playlist holds with it), a stinger's clip true and false (STINGER STOP is its stop),
            // a live source or a decoder not open false and false.
            pausable = r.Pausable,
            stoppable = r.Stoppable,
        };
    }

    /// <summary>
    /// Round 86: every mounted clip with a timeline, the one on air first marked — STATE videos[]. The
    /// program can show one clip while a layer, a screen of its own or the standby's pre-roll holds others.
    /// `air` (last in the row) is true for a clip the programme holds — the keys VIDEO … ON &lt;key&gt; accepts;
    /// a clip mounted for the preview alone under EDIT SAFE, and the standby's pre-roll, read false.
    /// </summary>
    private object[] VideosRow()
    {
        var onAir = _services.VideoOnAir()?.Key;
        var air = _services.VideosOnAir().Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        return _services.Video.Clips().Select(c =>
        {
            var length = c.Source.DurationSeconds;
            var position = c.Source.PositionSeconds;
            return (object)new
            {
                key = c.Key,
                onAir = c.Key == onAir,
                preRoll = c.PreRoll,
                positionMs = (long)Math.Round(position * 1000),
                lengthMs = length > 0 ? (long)Math.Round(length * 1000) : (long?)null,
                remainingMs = length > 0 && !c.Loops ? (long)Math.Round(Math.Max(0, length - position) * 1000) : (long?)null,
                playing = c.Source.IsPlaying,
                paused = c.Source.IsPaused,
                ended = c.Source.IsEnded,
                loops = c.Loops,
                rate = Math.Round(c.Source.Rate, 3),
                air = air.Contains(c.Key),
            };
        }).ToArray();
    }

    /// <summary>The web page the program shows — what WEB KEY / CLICK / TYPE reach with no page named — with its service's actions; null when none.</summary>
    private object? WebRow()
    {
        // The page on air: the browser's, or (round 68.6) the stream that stands in for it under the page's own key.
        var wanted = MediaLocator.FindWantedInputs(_services.Bus.Current).FirstOrDefault(w => w.Key.StartsWith("web:", StringComparison.Ordinal));
        if (wanted is null) return null;
        var pageUrl = wanted.Origin.Length > 0 ? wanted.Origin : wanted.Target;
        var page = Patterns.Rendering.Media.InputBus.For(wanted.Key) as Patterns.Rendering.Media.IWebSource;
        // Round 89: the address in public — a held page by its held address (kept://host[:port]/<id>), any other private
        // address as scheme://host[:port], never with its pass — and a held page named by its host and what this machine
        // can do with it ("10.0.0.5 (private address, kept)", "… kept on another machine").
        var url = WindowAddresses.PublicForm(page?.CurrentUrl is { Length: > 0 } current ? current : pageUrl);
        var preset = WebPresets.For(url);
        return new
        {
            page = _services.State.InputLabel(wanted.Key, WindowAddresses.IsHeld(url) ? _services.WebPasses.Label(url) : WebAddress.ShortName(url)),
            url,
            title = WindowAddresses.RedactText(page?.Title ?? ""),                      // the source says it in public; said again here, whoever the source is
            service = preset.Service == PageService.Page ? "" : preset.Name,
            fps = (int)Math.Round(page?.FrameRate ?? 0),                    // frames the page delivered in the last second: a video's rate, 0 for a still page
            actions = preset.Actions.Select(a => new { id = a.Id, label = a.Label }).ToArray(),
            player = PlayerRow(wanted.Key),                                   // the page's video: where it is, paused, an advert; null with no player
            arm = ArmRow(wanted.Key),                                         // the armed VT on this page; null with none
            path = page is null ? null : PathRow(page),                       // round 68: how the picture reaches the glass — the buffer, the delay, the decode, the rates
            via = wanted.Kind == MediaLocator.WantedKind.Web ? "browser" : "native player",   // round 68.6: who plays the page's video
            native = NativeRow(pageUrl),                                      // the native player's story for this page, or null when it was never asked
        };
    }

    /// <summary>Round 68.6: what the native player is doing for a page — resolving, ready (with the stream's host), failed, no tool — and its words; null for a page that never asked.</summary>
    private object? NativeRow(string pageUrl)
    {
        var e = _services.WebVideo.EntryFor(pageUrl);
        if (e is null) return null;
        return new
        {
            phase = e.Phase.ToString().ToLowerInvariant(),
            words = e.Words,
            stream = e.Phase == WebVideoService.Phase.Ready && Uri.TryCreate(e.Stream.VideoUrl, UriKind.Absolute, out var u) ? u.Host : "",
            separateAudio = e.Phase == WebVideoService.Phase.Ready && e.Stream.HasSeparateAudio,
        };
    }

    /// <summary>
    /// Round 68: a page's frame path as the desk's pipeline reports it — the smoothing and its
    /// depth, the delay it adds, the measured jitter, the decode time, the frames delivered and
    /// presented a second, the stalls, the frames dropped or skipped as duplicates, the pool — and
    /// what the browser is asked to hand over. Null for a source with no pipeline (a test's stand-in).
    /// </summary>
    private static object? PathRow(Patterns.Rendering.Media.IWebSource page)
    {
        var r = page.FrameReport;
        var capture = page.CaptureWords;
        if (r.Smoothing.Length == 0 && capture.Length == 0) return null;
        return new
        {
            words = r.Words,
            smoothing = r.Smoothing,
            depth = r.Depth,
            latencyMs = Math.Round(r.LatencyMs, 1),
            jitterMs = Math.Round(r.JitterMs, 1),
            decodeMs = Math.Round(r.DecodeMs, 2),
            deliveredFps = Math.Round(r.DeliveredFps, 1),
            presentedFps = Math.Round(r.PresentedFps, 1),
            underruns = r.Underruns,
            dropped = r.Dropped,
            duplicates = r.Duplicates,
            held = r.Held,
            poolStarved = r.PoolStarved,
            poolBytes = r.PoolBytes,
            capture,
        };
    }

    /// <summary>
    /// The routing matrix as the remotes read it: whether it is in charge, the sources the show has,
    /// and each destination with its rows — the sources on it at their levels, the live gain the
    /// lane runs at (the VOG's duck folded in), its delay, its mute, its VOG mode and its meter.
    /// </summary>
    private object AudioRoutingRow()
    {
        var s = _services.State;
        var air = _services.AirState;   // round 72: what a screen's sound is comes from the picture the audience has
        var graph = _services.AudioGraph;
        var vog = _services.AudioPlayer.VogSoundPlaying;
        var plan = AudioRouting.Resolve(s, air, vog);
        var effective = AudioRouting.EffectiveRoutes(s, air);
        // The destinations: the rows in their order, then any output the picture alone routes to (round 69) — no row, the defaults.
        var keys = s.AudioRouting.Destinations.Where(d => d.Key.Length > 0).Select(d => d.Key).ToList();
        foreach (var p in plan)
        {
            if (!keys.Any(k => string.Equals(k, p.Key, StringComparison.OrdinalIgnoreCase))) keys.Add(p.Key);
        }
        return new
        {
            on = s.AudioRouting.Enabled,
            words = AudioRouting.Words(s),
            status = graph?.Status ?? "",
            vog,
            follow = s.AudioRouting.FollowPicture,                                          // round 69: the sound follows the picture
            followWords = AudioRouting.FollowWords(s, air),
            followed = AudioRouting.FollowedRoutes(s, air).Select(f => new { screen = f.ScreenId, source = f.Source, destination = f.Destination, label = AudioRouting.DestinationLabel(s, f.Destination), what = AudioRouting.SourceOfScreenWords(air, f.ScreenId) }).ToArray(),
            sources = AudioRouting.Sources(s).Select(src => new { id = src.Id, label = src.Label, kind = src.Kind.ToString().ToLowerInvariant() }).ToArray(),
            destinations = keys.Select(key =>
            {
                var d = AudioRouting.Row(s, key);
                var p = plan.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
                return new
                {
                    key,
                    label = AudioRouting.DestinationLabel(s, key),
                    kind = AudioRouting.IsNdi(key) ? "ndi" : "device",
                    row = d is not null,                                                    // false: the picture alone routes here, with the defaults
                    delayMs = d?.DelayMs ?? 0,
                    trimDb = d?.TrimDb ?? 0,
                    mute = d?.Mute ?? false,
                    vogMode = (d?.VogMode ?? AudioVogMode.Duck).ToString().ToLowerInvariant(),
                    peakDb = Math.Round(graph?.PeakDb(key) ?? Db.Floor, 1),
                    error = graph?.LaneError(key) ?? "",
                    lanes = effective.Where(r => r.Enabled && string.Equals(r.Destination, key, StringComparison.OrdinalIgnoreCase)).Select(r => new
                    {
                        source = r.Source,
                        db = r.LevelDb,
                        gain = Math.Round(p?.GainFor(r.Source) ?? 0, 4),   // the plan's gain now: the level, the trim, the mute and the VOG mode
                        liveDb = Math.Round(graph?.LiveDb(key, r.Source) ?? Db.Floor, 1),
                        followed = r.Followed,                            // the picture made this route; a row of the operator's would replace it
                        screen = r.ScreenId,
                    }).ToArray(),
                };
            }).ToArray(),
            pages = _services.WebIn.AudioRouteNotes().Select(n => new { page = _services.State.InputLabel(n.Key, WebAddress.ShortName(n.Key[4..])), device = n.Device, note = n.Note }).ToArray(),
        };
    }

    /// <summary>What a page's player last said — its clock, paused, an advert over it — or null with no player answering.</summary>
    private object? PlayerRow(string key)
    {
        var r = _services.WebIn.ReadingOf(key);
        if (!r.Ok) return null;
        return new
        {
            pos = Math.Round(r.Position, 1),
            dur = Math.Round(r.Duration, 1),
            text = r.ClockText,
            paused = r.Paused,
            ad = r.AdShowing,
            muted = r.Muted,
        };
    }

    /// <summary>The arm on a page: where it plays from and whether the look put it there; null with nothing armed and nothing played.</summary>
    private object? ArmRow(string key)
    {
        var arm = _services.WebIn.ArmOf(key);
        if (!arm.Armed && arm.PlayedUtc is null) return null;
        return new
        {
            armed = arm.Armed,
            at = Math.Round(arm.StartSeconds, 1),
            atText = WebVt.TimeText(arm.StartSeconds),
            byLook = arm.ByLook,
            played = arm.PlayedUtc is not null,
            phase = _services.WebIn.PhaseOf(key).ToString(),                                        // observed: PreparedObserved, PlayingObserved, Failed — never what was sent
            words = WebVt.Words(arm, _services.WebIn.ReadingOf(key), ShowClock.UtcNow, _services.WebIn.PhaseOf(key)),
        };
    }

    /// <summary>
    /// The armed web VT anywhere on the desk — a page in the preview, one opened for a cue ahead,
    /// the page on air — as the phone, the deck and the Show page read it: its name, its mark,
    /// its words. Null with nothing armed.
    /// </summary>
    private object? WebArmedRow()
    {
        foreach (var (key, arm, reading) in _services.WebIn.Armed())
        {
            return new
            {
                page = _services.State.InputLabel(key, WebAddress.ShortName(key[4..])),
                key,
                at = Math.Round(arm.StartSeconds, 1),
                atText = WebVt.TimeText(arm.StartSeconds),
                byLook = arm.ByLook,
                preRolled = _services.WebIn.IsPreRolled(key),
                phase = _services.WebIn.PhaseOf(key).ToString(),
                words = WebVt.Words(arm, reading, ShowClock.UtcNow, _services.WebIn.PhaseOf(key)),
                @short = WebVt.ShortWords(arm, reading, _services.WebIn.PhaseOf(key)),
            };
        }
        return null;
    }

    /// <summary>The lower third on screen (arriving, holding or leaving), by name; "" when none.</summary>
    private string LowerThirdOnAir()
    {
        var air = _services.AirState.LowerThirds;
        return Patterns.Core.LowerThirds.LowerThirdClock.IsLive(air, ShowClock.UtcNow) ? air.Active?.Name ?? "" : "";
    }

    /// <summary>Round 73: seconds before the lower third on screen starts to leave by itself, to a tenth; null when none is on, or it stays until hidden.</summary>
    private double? LowerThirdLeavesIn()
    {
        var air = _services.AirState.LowerThirds;
        return Patterns.Core.LowerThirds.LowerThirdClock.LeavesIn(air, ShowClock.UtcNow) is { } s ? Math.Round(s, 1) : null;
    }

    /// <summary>Round 73: the hold the run on screen really has, in milliseconds; 0 = until hidden, or none on.</summary>
    private int LowerThirdHoldMs()
    {
        var air = _services.AirState.LowerThirds;
        if (air.Active is not { } design || !Patterns.Core.LowerThirds.LowerThirdClock.IsLive(air, ShowClock.UtcNow)) return 0;
        return Patterns.Core.LowerThirds.LowerThirdClock.HoldMsOf(design, air.RunHoldMs);
    }

    /// <summary>
    /// A design's row: its number, its name, the shapes it has a layout of its own for, left out when it has none, and for one that came in a
    /// package, which release of which it is and the releases LT SWAP would put in its place now, none while it would be refused.
    /// </summary>
    private sealed record LowerThirdRow(
        [property: JsonPropertyName("n")] int N,
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("layouts"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Layouts,
        [property: JsonPropertyName("package"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Package,
        [property: JsonPropertyName("release"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Release,
        [property: JsonPropertyName("swaps"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Swaps);

    private string[]? SwapsOf(Patterns.Core.LowerThirds.LowerThirdDesign design)
        => design.Origin is null ? null
            : _services.Stingers.OwnsScreens || _services.LowerThirdShown(design).Length > 0 ? Array.Empty<string>()
            : _services.State.LowerThirds.OtherReleasesOf(design).Where(o => _services.LowerThirdShown(o.Design).Length == 0).Select(o => o.Word).ToArray();

    /// <summary>The library's rows. A key that prints a name sends the row's word: the place is somebody else's when the list is sorted or added to above.</summary>
    private static object[] PeopleRows(ShowState s)
    {
        var words = s.LowerThirds.Words();
        return s.LowerThirds.Entries.Select((e, i) => (object)new { n = i + 1, name = e.Name, role = e.Role, word = words[i] }).ToArray();
    }

    /// <summary>What the desk says of how the lower third on screen sits on the outputs that are on, read from the air and never from the edit; "" when none is on or it is where it should be.</summary>
    private string LowerThirdNote()
    {
        var air = _services.AirState.LowerThirds;
        return LowerThirdOnAir().Length > 0 && air.Active is { } on ? _services.Layouts.Report.OnAir(on.Id) : "";
    }

    /// <summary>The name the lower third on screen carries (a library entry's, or the design's own); "" when none is on.</summary>
    private string LowerThirdPersonOnAir()
    {
        var air = _services.AirState.LowerThirds;
        return Patterns.Core.LowerThirds.LowerThirdClock.IsLive(air, ShowClock.UtcNow) ? air.Active?.PersonName ?? "" : "";
    }

    /// <summary>The lower third in the preview (EDIT SAFE open, a design showing in the edited state), by name; "" when none.</summary>
    private string LowerThirdInPreview()
    {
        if (!_services.LowerThirdInPreview()) return "";
        var preview = _services.State.LowerThirds;
        return Patterns.Core.LowerThirds.LowerThirdClock.IsLive(preview, ShowClock.UtcNow) ? preview.Active?.Name ?? "" : "";
    }

    private string LowerThirdPersonInPreview()
    {
        if (!_services.LowerThirdInPreview()) return "";
        var preview = _services.State.LowerThirds;
        return Patterns.Core.LowerThirds.LowerThirdClock.IsLive(preview, ShowClock.UtcNow) ? preview.Active?.PersonName ?? "" : "";
    }

    /// <summary>How many of the names' findings STATE lists; its words count them all.</summary>
    public const int NameRowsSent = 32;

    /// <summary>
    /// Whether the lower thirds' names draw and fit on this machine: the counts and rows of the last finished read, the
    /// page's own words, and how that read stands to the show — level, reading (the show has moved since), failed, or none
    /// where nothing reads. The rows are clean only while it is level. <c>n</c> is the person's number in the library, 0
    /// for words that are a design's, and <c>name</c> is theirs, blank when theirs is, and the design's only with nobody's; <c>why</c> is the trouble's own word.
    /// </summary>
    private object NamesRow()
    {
        var entries = _services.State.LowerThirds.Entries;
        var (report, standing) = (_services.Names.Report, _services.Names.Standing);
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        if (report is { Findings.Count: > 0 })
        {
            for (var i = 0; i < entries.Count; i++) numbers.TryAdd(entries[i].Id, i + 1);
        }
        return new
        {
            @checked = report?.Checked ?? 0,
            trouble = report?.InTrouble ?? 0,
            standing = Patterns.Core.LowerThirds.NameBand.StandingWord(report, standing),
            words = Patterns.Core.LowerThirds.NameBand.Of(report, standing, entries.Count > 0).Words,
            rows = (report?.Findings.Take(NameRowsSent) ?? Enumerable.Empty<Patterns.Core.LowerThirds.NameFinding>())
                .Select(f => new { n = numbers.GetValueOrDefault(f.PersonId), name = f.PersonId.Length > 0 || f.Person.Length > 0 ? f.Person : f.Design, why = f.Trouble.ToString(), words = f.Words }).ToArray(),
        };
    }

    /// <summary>The targets faded to black on their own (FADE with a scope): the count, the wall's names for them, and whether the sound is down with the picture.</summary>
    private object BlackRow()
    {
        var targets = _services.Bus.BlackTargets;
        var geometry = Rig.Geometry(_services.State, _services.Screens.All);
        var names = targets.Select(t => geometry.LabelFor(_services.State, t)).ToArray();
        return new
        {
            count = names.Length,
            text = string.Join(" · ", names),
            audio = _services.Stingers.BlackAudioActive,
            targets = names,
        };
    }

    /// <summary>State summary for remotes. UI thread only.</summary>
    public string StateJson()
    {
        var s = _services.State;
        var airLook = LookService.Find(s, _services.AirLookId)?.Name ?? "";
        var previewLook = _services.Sandbox.Active ? LookService.Find(s, _services.PreviewLookId)?.Name ?? "" : "";
        // One reading of "is the look on air still what is on the screens", shared with the Looks
        // page and the Show panel — the page said PROGRAM · EDITED for rounds while every remote
        // saw a plain green, and two surfaces disagreeing about a fact is worse than neither having it.
        var lookEdited = _services.LookTally.AirEdited();
        var offLook = _services.LookTally.TargetsOffLook();
        var masterRate = Rig.MasterRate(s, _services.Screens.All);   // round 80
        var payload = new
        {
            show = s.Name,
            rev = Rev?.Invoke() ?? 0,
            version = AppVersion.Current,                                  // this build, so a deck can say which desk it is on
            decks = _services.Control.DeckRows(),                         // every deck that said HELLO (round 74: where its navigator is), then the app links LINK verified (Show Bus 1.3 §13.16.5: level, t, id, verified, scope appended)
            airLabel = _services.AirLabel,
            cuestack = CueStackJson(),
            blackout = s.Blackout,
            black = BlackRow(),                                            // the screens faded to black on their own: how many, their names, whether the sound went with the picture
            live = _services.Outputs.IsLive,
            review = _services.Bus.ReviewOnMultiview,                      // the preview fills every multiview
            runMonitor = DeskMenuFacts.MonitorWord(_services),             // the RUN surface's monitor: MAIN, PGM, OFF, a screen's number or a canvas key
            monitorFps = s.Desk.MonitorFps,                                // round 79: the rate the desk's monitors present at; 0 every beat
            frozen = _services.Bus.Frozen,                                 // every output holds its frame
            editSafe = _services.Sandbox.Active,                           // EDIT SAFE open: there is a preview, and a TAKE to come
            previousLook = LookService.Find(s, _services.PreviousAirLookId)?.Name ?? "",   // what LOOKBACK returns to
            airLook = airLook,                                             // the look on air, by name ("" = none recorded, or the picture moved on)
            previewLook = previewLook,                                     // the look loaded into the preview, by name
            pattern = _services.AirState.Pattern.Kind.ToString(),          // what kind of picture is on air: Media, LedWall, ProjectionBlend…
            patternKinds = Enum.GetNames<PatternKind>(),                    // every kind a PATTERN key can ask for, in the desk's order
            adjustments = _services.AirState.Pattern is { Kind: PatternKind.Media } airPicture ? airPicture.Media.AdjustmentWords() : "",   // round 77: "mirrored, turned 90°" — "" for a picture as it came

            // The show's looks in order — a bank of keys labels itself from these: n, the name, the F-key, on air, in the preview.
            // The show's looks in order — a bank of keys labels itself from these: n, the name, the
            // F-key, on air, in the preview. Whether that look has been changed since it was
            // recalled is lookEdited below, once, rather than repeated on every row: on a
            // sixteen-look show a per-row copy is thirty-two redundant fields on the hottest JSON
            // on the wire, pushed four times a second to every controller and to the phone, and a
            // row can only be edited if it is the row that is on air.
            looks = s.LooksAndCues.Looks.Select((l, i) => new
            {
                n = i + 1,
                name = l.Name,
                slot = l.Hotkey,
                air = l.Name == airLook && airLook.Length > 0,
                preview = l.Name == previewLook && previewLook.Length > 0,
            }).ToArray(),
            lookEdited = lookEdited,                                       // the picture has moved since the look was recalled
            lookScreensOff = offLook.Count,                                // and on how many screens
            presenter = PresenterState(s),
            screens = _services.Actions.RemoteScreens(),
            audio = AudioRow(s),                                           // the audio playlist: the track on, its place, what is left, the rows
            music = new
            {
                on = s.Spotify.Enabled,
                playing = s.Spotify.Playing,
                level = (int)Math.Round(s.Spotify.LevelPct),
                now = _services.Spotify.NowPlaying,
                device = _services.Spotify.DeviceLabel,
                status = _services.Spotify.Status,
                items = s.Spotify.Items.Select((i, n) => new { n = n + 1, name = i.DisplayName }).ToArray(),
            },
            tone = s.Tone.Enabled,
            lowerThirds = s.LowerThirds.Designs.Select((d, n) => new LowerThirdRow(n + 1, d.Name, Patterns.Core.LowerThirds.LowerThirdLayouts.ShapesOf(d)?.Select(Patterns.Core.LowerThirds.LowerThirdShapes.Word).ToArray(), d.Origin?.Package, d.Origin?.Release, SwapsOf(d))).ToArray(),
            lowerThird = LowerThirdOnAir(),                                // the design on screen right now, or ""
            people = PeopleRows(s),                                        // the library in the page's order: n is a place, whoever stands there; word is the person's, whom PERSON finds by it wherever they stand
            lowerThirdPerson = LowerThirdPersonOnAir(),                    // the name on screen right now, or ""
            lowerThirdPreview = LowerThirdInPreview(),                     // the design in the preview for a sign-off, or ""
            lowerThirdPreviewPerson = LowerThirdPersonInPreview(),
            lowerThirdDefault = s.LowerThirds.DefaultDesign?.Name ?? "",   // the show's ★ design — where a person goes with none on air
            lowerThirdEdited = _services.LowerThirdAirEdited(),            // the design on air differs from the edited one: LT UPDATE
            lowerThirdTimed = LowerThirdLeavesIn() is not null,            // round 73: the design on screen leaves by itself
            lowerThirdLeavesIn = LowerThirdLeavesIn(),                     // round 73: seconds before it starts to leave; null when it stays until hidden, or none is on
            lowerThirdHoldMs = LowerThirdHoldMs(),                         // round 73: this run's hold in ms (0 = until hidden)
            lowerThirdNote = LowerThirdNote(),                             // where the design on screen has no layout for a screen's shape, or runs past its side; "" when neither
            web = WebRow(),                                                // the web page on air and its service's actions, or null
            webArmed = WebArmedRow(),                                      // the armed web VT anywhere on the desk (its page, its mark, its words), or null
            audioRouting = AudioRoutingRow(),                              // the routing matrix: on/off, the sources, each destination with its lanes and live gains
            deck = DeckRow(),                                              // the deck on air: file, page, count, ended — or null
            video = VideoRow(),                                            // the clip on air: file, where it is, what is left, the ten-second word — or null
            weather = WeatherRow(),                                        // the weather chip: on air, its view, the place, the line and the figure
            overlays = OverlaysRow(),                                      // the clock, the message, the countdown, the logo and the PiP: on air, their settings, what is left, and the line
            interactive = s.Interactive.Enabled,                           // the Interactive area is on: devices open
            devices = _services.Devices.Rows(),                            // every device: name, link, address, open, status, the last lines
            install = _services.Install.StateRow(DateTime.Now),            // the install: the schedule's switch, the programme on, the override on, the next change, the rows, the update

            stingers = s.Stingers.Items.Select((i, n) => new
            {
                n = n + 1,
                name = i.DisplayName,
                kind = i.Kind == StingerKind.Sting ? "sting" : "vog",
                source = i.Source == StingerSource.EffectPulse ? "pulse" : "file",
            }).ToArray(),
            stingerPlaying = s.Stingers.PlayingName,                       // whatever owns the show right now, either kind
            stingerKind = _services.Stingers.StingOnAir.Length > 0 ? "sting"
                        : _services.Stingers.VogOnAir.Length > 0 ? "vog" : "",
            vogSound = _services.Stingers.VogSoundOnAir,                   // a VOG sound over the show — over a stinger too
            stingHold = _services.Stingers.HoldName,                       // "" = not holding
            duck = s.Stingers.DuckActive,                                  // the live duck for an announcement from the room
            sections = SectionRows(s),
            playlist = _services.Playlist.Status,
            nextCue = ShowActions.NextScheduledText(s, DateTime.Now),
            // The stream's health rides with its state everywhere: the phone's SHOW tab, an OSC
            // feedback bundle, a Stream Deck's colour. One reading, so nothing can disagree.
            stream = new
            {
                active = s.Stream.Active,
                status = _services.Stream.Status,
                word = _services.Stream.Health.Word,
                health = _services.Stream.Health.Line,
                light = _services.Stream.Health.Light.ToString(),
                hue = _services.Stream.Health.Hue,
                up = _services.Stream.Health.Uptime,
                fps = Math.Round(_services.Stream.Health.Facts.Fps, 1),
                trouble = _services.Stream.Health.IsTrouble,
                destinations = _services.Stream.Health.Facts.Destinations,
            },
            health = HealthMonitor.Summary(DateTime.UtcNow),
            continuity = new                                                 // round 76: the show across a restart and a hot-plug
            {
                primary = _services.IsPrimaryInstance,                      // round 78: this desk owns the show folder — it saves, keeps the recovery record, runs the break music; false on a second desk until the first leaves
                handingOver = _services.HandingOver,                         // this desk asked to be replaced and keeps its outputs until the replacement asks for the screens
                claimDeferred = _services.Takeover.Deferred,                 // the screens are another run's until this desk's picture is over them and it has asked
                takeover = _services.Takeover.Words,                         // what this start found on the screens, and what it did about it
                carriedOver = _services.Outputs.CarriedOver,                 // output windows carried onto re-identified displays after a hot-plug rather than closed and reopened
                pendingResumes = _services.Video.PendingResumes,             // clips still to be moved to where they would be by now, after a restart
            },
            quality = new                                                    // the effects' ladder: the mode, the level (0 full … 3), its factor, the Machine page's words
            {
                mode = _services.Quality.Ladder.Mode.ToString(),
                level = _services.Quality.Ladder.Level,
                factor = Math.Round(_services.Quality.Ladder.Factor, 2),
                text = _services.Quality.Describe(),
            },
            census = DeskCensus.Take(_services).ToDictionary(),           // round 64: what the process holds that closing releases — desks, nodes, pipelines, budgets, pools, frames, pictures, owners, mounts
            memory = new                                                     // the memory ceilings: the app's working set against its ceiling, and the line
            {
                appMB = Math.Round(_services.Metrics.Current?.RamAppMB ?? -1),
                ceilingMB = Math.Round(MemoryBudget.For(_services.Metrics.Current?.RamTotalMB ?? -1, Patterns.Rendering.Media.ImageCache.Capacity, VideoEngine.MaxMounts).AppCeilingMB),
                privateMB = Math.Round(_services.Metrics.Current?.PrivateMB ?? -1),
                managedMB = Math.Round(_services.Metrics.Current?.ManagedMB ?? -1),
                pictureMB = Math.Round(Patterns.Rendering.Media.ImageCache.Bytes / (1024.0 * 1024.0)),
                framePoolMB = Math.Round(Patterns.Rendering.Media.FramePools.Bytes / (1024.0 * 1024.0)),
                retiringMB = Math.Round((Patterns.Rendering.Media.RetiredFrames.Bytes + Patterns.Rendering.Media.FramePools.RetiringBytes) / (1024.0 * 1024.0)),   // behind the render fence: frames, pictures and pools let go, waiting for the sinks that drew them
                starved = Patterns.Rendering.Media.FramePools.Starved,
                pendingFree = Patterns.Rendering.Media.FramePools.PendingFree,
                fenceOldestMs = Math.Round(Math.Max(Patterns.Rendering.Media.FramePools.OldestRetiredMs, Patterns.Rendering.Media.RetiredFrames.OldestMs)),
                liveSinks = Patterns.Rendering.Media.RenderFence.LiveSinks,
                openFrames = Patterns.Rendering.Media.RenderFence.OpenFrames,
                hungNow = Patterns.Rendering.Media.RenderFence.HungSinks,                                 // frames open past two seconds right now: in quarantine, never freed under them
                hungFrames = Patterns.Rendering.Media.RenderFence.HungFrames,                             // this session — the gate a soak reads: nought
                quarantinedMB = Math.Round((Patterns.Rendering.Media.RetiredFrames.QuarantinedBytes + Patterns.Rendering.Media.FramePools.QuarantinedBytes) / (1024.0 * 1024.0)),
                fenceRefused = Patterns.Rendering.Media.RenderFence.Refused,
                fenceFaults = Patterns.Rendering.Media.RenderFence.Faults.Select(x => x.ToString()).ToArray(),
                mediaMB = Math.Round((_services.Metrics.Pressure.Reading?.Total ?? MediaMemory.Read(MemoryBudget.MachineMB).Total) / (1024.0 * 1024.0)),
                mediaBudgetMB = Math.Round(MediaMemory.BudgetBytes(MemoryBudget.MachineMB) / (1024.0 * 1024.0)),
                residency = new                                              // round 69: every held thing with the reason it stays, the grace an idle one gets, what was let go
                {
                    grace = Math.Round(_services.Residency.Grace.TotalSeconds),
                    words = _services.Residency.Words,
                    letGo = _services.Residency.PicturesLetGo,
                    holds = _services.Residency.Holds.Select(h => new
                    {
                        key = h.Key,
                        kind = h.Kind,
                        label = h.Label,
                        reason = Residency.Word(h.Reason),
                        bytesMB = Math.Round(h.Bytes / (1024.0 * 1024.0), 1),
                        idleS = Math.Round(h.IdleSeconds),
                        status = h.Status,
                    }).ToArray(),
                },
                pressure = MediaMemory.Word(_services.Metrics.Pressure.Level),                            // none / elevated / high / critical: the ladder's rung
                pressureSteps = MediaMemory.Steps(_services.Metrics.Pressure.Level),
                placed = MemoryLedger.Describe(),
                text = _services.Metrics.MemoryCeilingLine(),
            },
            inputs = new                                                     // the decoders: mounted, fading, the limit, and the reopens staged under a source on air
            {
                mounted = _services.Video.MountCount,
                retiring = _services.Video.RetiredCount,
                limitNote = _services.Video.LimitNote,
                pendingNote = _services.Video.PendingNote,
                pending = _services.Video.PendingChanges.Select(p => new { key = p.Key, target = p.Target, what = TopologyPolicy.Name(p.Edit), words = p.Words }).ToArray(),
            },
            machine = MachineRow(),
            commissioning = _services.Actions.CommissioningRow(),                                 // round 65.10: where the commissioning flow is
            eye = _services.Eye.Row(),                                                            // round 66: the God's Eye's headline, worst light and counts
            take = _services.Actions.TakeRow(),                                                   // round 67: the wall's scope, its plan, the next take's one-shot
            editing = _services.Actions.EditingRow(),                                             // round 73: what the desk's editors are on, and the Library tile last put there
            midi = _services.MidiLearn.Row(),                                                    // round 73: MIDI learn — the line it waits for, the surfaces, every control bound
            nav = _services.Actions.NavRow(),                                                    // round 74: the desk's page, its settings column, the page before, each deck's whereabouts
            modules = Modules.Rows().Select(r => new { name = r.Name, version = r.Version, native = r.Native, loaded = r.Loaded }).ToArray(),   // the build's assemblies, and which this process loaded
            beacon = new { sending = _services.Beacon.Sending, listening = _services.Beacon.Listening, main = _services.Beacon.WatchText },
            // The room around the desk, for a deck's keys: every node heard, the callers linked, the twin, the stage.
            linked = _services.Nodes.Linked,
            nodes = _services.Nodes.Rows(),
            twin = _services.Twin.DeckBlock(),
            stage = _services.Stage.Block(),
            // Round 80: the master rate as the show runs it — the setting, the follow, the rate in force (0 unlimited) and the words.
            masterFps = s.Output.MasterFps,
            masterFollows = s.Output.FollowDisplays,
            masterFpsEffective = masterRate.Effective,
            masterRate = masterRate.Words,
            videos = VideosRow(),                                          // round 86: every mounted clip with a timeline (video is the one on air)
            bus = ShowBusRow(),                                            // round 87: the show network — the other apps heard, the Stagewatch link
            control = _services.Control.ControlRow(),                      // round 89: the machines the pairing token arrived from in clear, and the words — appended at the end
            names = NamesRow(),                                            // whether every name on the lower thirds draws and fits on this machine
        };
        return JsonSerializer.Serialize(payload);
    }

    /// <summary>Round 87: the show network for a deck's keys — the apps heard, and the Stagewatch the stage timer follows.</summary>
    private object ShowBusRow()
    {
        var now = DateTime.UtcNow;
        // The apps a hello or a link names (a node device no hello names is this desk's own device, read in its devices row); Peers
        // keeps their order, one row each: a row's conflict is its app's.
        var apps = ShowBusView.Published(_services.Apps(now));
        var rows = ShowBusView.StateRows(apps);                                          // the show network's one projection of lights
        return new
        {
            heard = apps.Count(ShowBusView.HeardLive),                                   // heard, never an app live only by a link this desk's wire accepted
            // Round 97: the device that drives a node, at the row's end ("" for none).
            // Round 99: the light's shape and the state of the link this desk holds to it ("" for none), at the row's end.
            // Round 100: whether what it says of itself came by CONTEXT POST (§6), at the row's end.
            apps = rows.Select(r => new { kind = r.Kind, id = r.Id, name = r.Name, light = r.Light, headline = r.Headline, conflict = r.Conflict, device = r.Device, mark = r.Mark, link = r.Link, posted = r.Posted }).ToArray(),
            stagewatch = StagewatchRow(apps),
            dropped = _services.Beacon.ShowBus.Dropped,                                  // Show Bus 1.3 §2: apps the full hello table put out to make room since start — appended at the row's end
            // Show Bus 1.3 §6: the contexts other apps posted and this desk keeps now, each by kind, id, age and size — never its text; and
            // the posts refused in the minute now open, by reason — appended at the row's end.
            posted = _services.Control.Posted.Select(p => new { kind = p.T, id = p.Id, ageMs = p.AgeMs(_services.Control.PostedNowMs()), bytes = p.Bytes }).ToArray(),
            postRefused = _services.Control.PostRefusals.Values.Sum(),
        };
    }

    /// <summary>
    /// The Stagewatch link as STATE's <c>bus.stagewatch</c> carries it and STAGEWATCH STATUS answers it — one projection. G34 appends, at
    /// the row's end, <c>follow</c> (the stage follows the Stagewatch's timer), <c>pending</c> (the short fingerprint of a changed
    /// certificate waiting for ACCEPT, "" when none) and <c>keyFor</c> (where the key goes: <c>node:&lt;id&gt;</c>, <c>addr:…</c>,
    /// <c>none</c>, or "" for the target this desk's settings name) — where, never what: no field carries the key. Round 96 appends
    /// <c>windows</c>: the windows Stagewatch grants this desk (Show Bus 1.3 §12), each by its held form, never its address.
    /// </summary>
    private object StagewatchRow(IReadOnlyList<EyeShowApp> apps)
    {
        var link = _services.Kernel.Stagewatch;
        var config = _services.State.Control.Stagewatch;
        // The record and the key's standing come from one read: the linked card's, or this sight's when no card is the link's.
        var sight = link.SightWithLink;
        var linked = apps.FirstOrDefault(ShowBusView.LinkedApp);                              // the link's own card, whatever kind LINK proved it is, never one of this desk's nodes
        // Round 89: a stuck show — the link live and amber, no time from it (profile 13.10.5, 13.16.1).
        var stuck = sight.StuckLive;
        // Show Bus 1.3 §2, 13.15.3: the link held off an id two running nodes say, with nothing live linked — amber, and the
        // words naming both machines in the headline, so a deck that reads only the light and the headline sees the hold.
        var held = link.Held;
        var heldLeads = held.Length > 0 && linked is not { State: ShowBusState.Live };
        return new
        {
            on = config.Enabled,
            state = sight.Name.Length == 0 && sight.Address.Length == 0 ? "off" : sight.State.ToString().ToLowerInvariant(),
            name = sight.Name,
            following = _services.Stage.Following.Length > 0,
            title = sight.Frame?.Title ?? "",
            text = sight.State == ShowBusState.Live && sight.Frame is { Live: true } frame ? frame.Text : "",
            // The light every reader draws for the linked app (ShowBusView.Light: its record's when the link is not live, amber over green
            // at level 0), amber over green while the link is held off an id two machines say.
            light = ShowBusView.StagewatchLight(linked, heldLeads),
            // The headline every one-headline reader says of the linked app (ShowBusView.Light, as its bus.apps row says it): a stuck
            // show, this desk's key refused, an id two machines say, its own while it is there, its record's words while the link is not
            // live — never a count from a link that is not live (13.10.6); the hold's words while the link is held off an id.
            headline = ShowBusView.StagewatchHeadline(linked, heldLeads, held),
            clock = link.ClockOffset is { } o ? LinkClock.Note(o, "its") : "",
            words = link.Status,
            stuck,                                                                   // round 89: appended at the row's end
            carrier = link.Carrier,                                                  // round 89: "tls", "plain", "keyless" (not loopback and no TLS: read without the key) or ""
            key = (linked is { Link: not null } ? linked.Key : sight.Key).Word,     // round 91: "key", "operator", "none", "refused" or "" — appended at the row's end
            held,                                                                    // Show Bus 1.3 §2: the conflict the link is held off for ("" when none) — appended at the row's end
            link = (linked?.Link ?? sight.Link ?? link.Record).ToElement(),          // Show Bus 1.3 §13.16.3: the link's record, one object — appended at the row's end
            follow = config.FollowStage,                                             // G34: the stage follows its timer — appended at the row's end
            pending = TlsFingerprint.Short(link.PendingFingerprint),                 // G34: a changed certificate waiting for a person's ACCEPT, "" when none
            keyFor = config.KeyFor,                                                  // G34: where the key goes, never the key
            // Round 96 (Show Bus 1.3 §12): the windows this Stagewatch grants this desk — the held form, never an address; ready, and
            // shown as the air says it (on air, in the preview — not on air, outputs closed) — appended at the row's end.
            windows = _services.StagewatchWindows.Rows().Select(r => new
            {
                window = r.Window, name = r.Name, how = r.How, held = r.Held, granted = r.Granted, cannot = r.Cannot, link = r.Link,
                ready = r.Ready, why = r.ReadyWhy, shown = r.Shown, screens = r.Screens, staged = r.Staged,
            }).ToArray(),
        };
    }

    /// <summary>The weather chip for remotes: on air, the view, the place, the line the desk reads, the figure alone, the source and the status.</summary>
    private object WeatherRow()
    {
        var overlay = _services.AirState.Overlays.Weather;
        var settings = _services.State.Weather;
        var report = _services.Bus.Weather;
        var now = DateTime.Now;
        var card = report is null ? null : WeatherWords.Card(report, overlay.View, now, settings.Units);
        return new
        {
            on = overlay.Enabled,
            view = overlay.View switch { WeatherView.RestOfDay => "day", WeatherView.Tomorrow => "tomorrow", _ => "now" },
            place = settings.Place,
            text = WeatherWords.Line(report, overlay.View, now, settings.Units, settings.Place),
            figure = card?.Figure ?? "",
            sky = card?.Sky.ToString() ?? "",
            source = report?.Source ?? "",
            status = _services.Weather.Status,
        };
    }

    /// <summary>
    /// The overlays for remotes: the clock (on, its hours, seconds, date, what it reads now), the
    /// message (on, the words, scrolling), the countdown (on, its phase, label, target, what is
    /// left), the logo (on, and whether a file is set), the PiP, and the line the phone shows.
    /// </summary>
    private object OverlaysRow()
    {
        var air = _services.AirState;
        var now = DateTime.Now;
        var utc = DateTime.UtcNow;
        var (phase, remaining, text) = OverlayControl.CountdownWords(air.Countdown, now, utc);
        return new
        {
            clock = new
            {
                on = air.Overlays.Clock.Enabled,
                hours = air.Overlays.Clock.TwentyFourHour ? 24 : 12,
                seconds = air.Overlays.Clock.ShowSeconds,
                date = air.Overlays.Clock.ShowDate,
                text = OverlayControl.ClockText(air.Overlays.Clock, now),
            },
            message = new { on = air.Overlays.Message.Enabled, text = air.Overlays.Message.Text, scroll = air.Overlays.Message.Scroll },
            countdown = new
            {
                on = air.Countdown.Enabled,
                phase,
                label = air.Countdown.Label,
                target = OverlayControl.CountdownTarget(air.Countdown),
                remaining,
                text,
            },
            logo = new { on = air.Overlays.Logo.Enabled, file = _services.State.Brand.LogoPath.Length > 0 },
            pip = new { on = air.Overlays.Pip.Enabled },
            text = OverlayControl.Line(air.Overlays, air.Countdown, now, utc),
        };
    }

    /// <summary>Playlist parts for remotes; empty when the playlist has a single unnamed flow.</summary>
    private static object[] SectionRows(ShowState s)
    {
        var options = MediaLocator.FindActivePlaylist(s)?.Playlist ?? s.Pattern.Media.Playlist;
        if (options.Sections.Count <= 1) return Array.Empty<object>();
        var active = Math.Clamp(options.ActiveSection, 0, options.Sections.Count - 1);
        return options.Sections
            .Select((x, i) => (object)new { n = i + 1, name = x.Name, active = i == active })
            .ToArray();
    }

    /// <summary>
    /// Machine health for remotes: rounded numbers plus how many advisor lines want attention —
    /// and the render faults: frames whose draw threw in the last minute across the sinks, and
    /// whether a sink is faulting right now (its last frames threw in a row), so a deck can show
    /// a red key while the room is looking at the last good picture.
    /// </summary>
    private object MachineRow()
    {
        var m = _services.Metrics.Current;
        var advice = _services.Metrics.Suggestions.Count(x => x.Severity >= HealthSeverity.Advice);
        var sinks = FrameBudgets.Readings(ShowClock.Seconds);
        var renderFaults = sinks.Sum(r => r.Faults);
        var faulting = sinks.Any(r => r.ConsecutiveFaults > 0);
        var liveAgeMs = Math.Round(sinks.Where(r => r.Kind == SinkKind.Output).Select(r => r.LiveAgeMs).DefaultIfEmpty(-1).Max(), 0);   // the oldest camera or feed picture an output drew in the last minute, decoder to frame; -1 none
        var renderClockHz = Math.Round(FrameBudgets.ClockHz(sinks), 1);                                  // the platform's render clock as measured; -1 not measured (round 64)
        var clockLimited = FrameBudgets.ClockLimited(sinks);                                             // the outputs it limits, in words — empty when none
        var facts = MachineProbe.Read();                                                                 // round 65.9: the machine as Windows describes it, the kept reading
        var inventory = facts.IsEmpty ? "" : facts.Summary;                                              // "RTX A4000 · driver 560.94 · 2 displays · 3 audio outputs · High performance"
        var rig = _services.Kernel.KnownGood.Words;                                                       // "not saved", or the drift from the commissioned rig
        // Round 69: the GPU cache as governed and the collector's facts — the numbers behind "memory swaps" and "old memory disposed".
        var gpuFacts = Patterns.App.Rendering.GpuCacheGovernor.Facts;
        var gpuCache = new
        {
            hasContext = gpuFacts.HasContext,
            limitMB = gpuFacts.LimitBytes > 0 ? Math.Round(gpuFacts.LimitBytes / (1024.0 * 1024.0)) : -1,
            usedMB = gpuFacts.HasContext ? Math.Round(gpuFacts.UsedBytes / (1024.0 * 1024.0), 1) : -1,
            resources = gpuFacts.Resources,
            purges = gpuFacts.Purges,
            rung = MediaMemory.Word(_services.Metrics.GpuRung),
            words = Patterns.App.Rendering.GpuCacheGovernor.Words,
        };
        var gcFacts = ShowGc.Facts();
        var gc = new { mode = gcFacts.Mode, gen0 = gcFacts.Gen0, gen1 = gcFacts.Gen1, gen2 = gcFacts.Gen2, lohMB = gcFacts.LohMB, pohMB = gcFacts.PohMB, lastPauseMs = gcFacts.LastPauseMs, pausePct = gcFacts.PausePct, compactions = gcFacts.Compactions, words = gcFacts.Words };
        return m is null
            ? new { cpu = -1.0, ram = -1.0, fps = 0.0, battery = false, advice, renderFaults, faulting, liveAgeMs, renderClockHz, clockLimited, inventory, rig, gpuCache, gc }
            : new
            {
                cpu = Math.Round(m.CpuSystemPct, 0),
                ram = Math.Round(m.RamSystemPct, 0),
                fps = Math.Round(m.OutputWindows > 0 ? m.OutputFps : m.PreviewFps, 0),
                battery = m.OnBattery,
                advice,
                renderFaults,
                faulting,
                liveAgeMs,
                renderClockHz,
                clockLimited,
                inventory,
                rig,
                gpuCache,
                gc,
            };
    }

    /// <summary>Builds StateJson from any thread.</summary>
    public Task<string> StateJsonAsync() => UiThread.InvokeAsync(StateJson).GetTask();

    /// <summary>Round 87 (Show Bus 1.1 §6): this desk in the shared shape — the Eye's picture, the journal's last lines, the verbs with their risk, the peers one hop away.</summary>
    public string ContextJson() => _services.ContextJson();

    /// <summary>Builds ContextJson from any thread.</summary>
    public Task<string> ContextJsonAsync() => UiThread.InvokeAsync(ContextJson).GetTask();

    /// <summary>The caller's whole list with notes — GET /api/cues and CUE LIST, refetched when listRev changes.</summary>
    public string CueListJson()
    {
        var stack = _services.CueStack;
        var report = CueValidator.Validate(_services.State, stack.Stack, _services.ValidationContext);
        var rows = stack.Stack.Cues.Select(c => new
        {
            id = c.Id,
            number = c.Number,
            name = c.Name,
            enabled = c.Enabled,
            requireConfirm = c.RequireConfirm,
            ready = c.Ready,
            track = c.Track,
            notes = c.Notes,
            plannedStart = c.PlannedStart,
            plannedSeconds = c.PlannedSeconds,
            followSeconds = c.FollowSeconds,
            mark = c.Mark == CueMark.None ? "" : c.Mark.ToString().ToLowerInvariant(),
            summary = CueSummary.Describe(_services.State, c),
            broken = report.ReasonFor(c.Id),
        }).ToArray();
        return JsonSerializer.Serialize(new { name = stack.Stack.Name, listRev = ListRev(), cues = rows });
    }

    /// <summary>Where the day stands — the block a remote shows beside the standby card.</summary>
    private object TimingJson()
    {
        var stack = _services.CueStack;
        var t = stack.Timing();
        return new
        {
            offsetSeconds = t.Offset is { } o ? (int?)Math.Round(o.TotalSeconds) : null,
            offset = t.OffsetText,
            nextBreak = MarkJson(t.NextBreak),
            lunch = MarkJson(t.Lunch),
            end = MarkJson(t.End),
            follow = stack.FollowText(),
        };
    }

    private static object? MarkJson(MarkEstimate? m) => m is null ? null : new
    {
        number = m.Cue.Number,
        name = m.Cue.Name,
        expected = CueTiming.FormatClock(m.EstimatedAt),
        planned = m.PlannedAt is { } p ? CueTiming.FormatClock(p) : null,
        deltaSeconds = m.Delta is { } d ? (int?)Math.Round(d.TotalSeconds) : null,
        atLeast = m.Uncertain,
        text = m.Text,
    };

    public Task<string> CueListJsonAsync() => UiThread.InvokeAsync(CueListJson).GetTask();

    /// <summary>The compact block every STATE push carries; the full list rides /api/cues.</summary>
    private object CueStackJson()
    {
        var stack = _services.CueStack;
        var rt = stack.Runtime;
        var cues = stack.Stack.Cues;
        var standby = stack.StandbyCue;
        var standbyIndex = standby is null ? -1 : cues.IndexOf(standby);
        var next = new List<object>();
        for (var i = standbyIndex + 1; i < cues.Count && next.Count < 6; i++)
        {
            if (cues[i].Enabled) next.Add(new { id = cues[i].Id, number = cues[i].Number, name = cues[i].Name });
        }
        var previous = stack.LastCue;
        return new
        {
            armed = rt.Armed,
            hold = rt.Hold,
            seq = rt.Seq,
            listRev = ListRev(),
            confirm = stack.ConfirmText,
            program = new { label = _services.AirLabel },
            previous = previous is null ? null : new { id = previous.Id, number = previous.Number, name = previous.Name },
            standby = StandbyRow(standby),
            next = next.ToArray(),
            last = LastRow(stack),
            history = stack.History.Take(8).Select(RowJson).ToArray(),
            timing = TimingJson(),
        };
    }

    private static object? StandbyRow(RunCueConfig? cue)
        => cue is null ? null : new { id = cue.Id, number = cue.Number, name = cue.Name, requireConfirm = cue.RequireConfirm, notes = cue.Notes, plannedStart = cue.PlannedStart, followSeconds = cue.FollowSeconds };

    private static object? LastRow(CueStackService stack) => stack.History.Count == 0 ? null : RowJson(stack.History[0]);

    private static object RowJson(CueExecutionRecord r) => new
    {
        id = r.CueId,
        number = r.Number,
        name = r.Name,
        outcome = r.Outcome.ToString(),
        execution = r.ExecutionId,            // this run of the cue: what a later receipt settled, or will
        pending = r.Pending,                  // device receipts the row still waits for
        error = r.IsFailure ? r.Detail : "",
        at = r.AtUtc,
        origin = r.Origin,
        actionsDone = r.ActionsDone,
        actionsTotal = r.ActionsTotal,
    };

    /// <summary>Changes when the list's shape does (ids, numbers, names, flags) — remotes refetch /api/cues on it.</summary>
    private long ListRev()
    {
        unchecked
        {
            long h = 1469598103934665603;
            foreach (var c in _services.CueStack.Stack.Cues)
            {
                foreach (var ch in $"{c.Id}|{c.Number}|{c.Name}|{c.Enabled}|{c.RequireConfirm}|{c.Ready}|{c.PlannedStart}|{c.PlannedSeconds}|{c.FollowSeconds}|{c.Mark}|")
                {
                    h = (h ^ ch) * 1099511628211;
                }
            }
            return h & 0x7FFFFFFFFFFF;
        }
    }

    /// <summary>The clicker list as the remotes have always seen the presenter: armed, index, count, step names.</summary>
    private object PresenterState(ShowState s)
    {
        var clicker = CueStacks.Clicker(s);
        var rt = _services.Cues.For(clicker);
        return new
        {
            armed = rt.Armed,
            index = rt.CurrentIndex,
            count = clicker.Cues.Count,
            steps = clicker.Cues.Select(c => c.Name).ToArray(),
        };
    }
}
