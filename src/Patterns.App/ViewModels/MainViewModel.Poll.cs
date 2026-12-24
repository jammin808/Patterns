using Patterns.App.Services;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

public sealed partial class MainViewModel
{
    // ---- the status poll: a second's work, guarded area by area, its budget kept ----------------

    private readonly Dictionary<string, DateTime> _pollFaultsLogged = new();
    private readonly Dictionary<string, object?> _pollSeen = new();
    private readonly TickScheduler _lanes = Lanes();
    private readonly List<TickScheduler.Area> _notRun = new();
    private Dictionary<string, Action>? _pollAreas;
    private (int Built, int Pauses, int LeftToDemand, int Pending) _pagesSeen = (-1, -1, -1, -1);
    private string _pagesText = "";
    private string _tickSlowestArea = "";
    private double _tickSlowestMs = -1;
    private string _deskTickText = "";
    private string _renderBudgetText = "";
    private string _startupText = "";
    private string _runtimeText = "";
    private string _qualityText = "";
    private string _memoryBudgetText = "";

    /// <summary>The QUALITY LADDER block's line: the mode, the level, why, and when it steps back.</summary>
    public string QualityText { get => _qualityText; private set => Set(ref _qualityText, value); }

    /// <summary>The MEMORY CEILINGS block's line: the app against its ceiling, the picture cache, the decoders, the held frames.</summary>
    public string MemoryBudgetText { get => _memoryBudgetText; private set => Set(ref _memoryBudgetText, value); }

    /// <summary>The ladder's second: the worst output's last complete second judged, the two lines refreshed.</summary>
    private void PollQuality()
    {
        _services.Quality.Tick();
        QualityText = _services.Quality.Describe();
        MemoryBudgetText = _services.Metrics.MemoryCeilingLine();
    }

    /// <summary>The STABILITY block's render line: the worst frame of the last minute, the stage that took it and the sink, every sink's average and rate.</summary>
    public string RenderBudgetText { get => _renderBudgetText; private set => Set(ref _renderBudgetText, value); }

    private string _goText = "";

    /// <summary>The STABILITY block's GO line: the press to the first frame every output drew with it, the worst of the last sixty and where its time went.</summary>
    public string GoText { get => _goText; private set => Set(ref _goText, value); }

    /// <summary>The STABILITY block's start-up line: how long this start took to become a desk, phase by phase.</summary>
    public string StartupText { get => _startupText; private set => Set(ref _startupText, value); }

    /// <summary>The STABILITY block's runtime line: the .NET in use and the collector's mode (sustained low latency while the outputs are live).</summary>
    public string RuntimeText { get => _runtimeText; private set => Set(ref _runtimeText, value); }

    private static readonly string RuntimeName = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;

    /// <summary>How often a failing area is logged and counted against the health line: once a minute, not once a second.</summary>
    public static readonly TimeSpan PollFaultLoggedEvery = TimeSpan.FromMinutes(1);

    /// <summary>Tests only: called with each area's name before it runs — a probe that throws proves the guard.</summary>
    public Action<string>? PollAreaProbe { get; set; }

    /// <summary>The STABILITY block's line: what the tick costs, its worst minute and the area that took it, what failed.</summary>
    public string DeskTickText { get => _deskTickText; private set => Set(ref _deskTickText, value); }

    private string _switchText = "";

    /// <summary>The line under the tick's: what a page switch costs from the press to the frame, the worst of the last sixty and where its time went.</summary>
    public string SwitchText { get => _switchText; private set => Set(ref _switchText, value); }

    private string _sideEffectsText = "";
    private string _filesText = "";

    /// <summary>The line under the side effects': what the show's files cost — the autosave's phases on their worker, the recovery record, a show loaded, a sheet imported — and whether anything held the desk.</summary>
    public string FilesText { get => _filesText; private set => Set(ref _filesText, value); }

    /// <summary>The line under the files': the pages built of the rail's, the slowest build, the warm-up's waits for headroom, and what a small machine left to the click.</summary>
    public string PagesText { get => _pagesText; private set => Set(ref _pagesText, value); }

    /// <summary>The tick's lanes: which areas run every tick first, which after them, and which take turns under the housekeeping budget.</summary>
    public TickScheduler PollLanes => _lanes;

    /// <summary>The line under the switch's: what the side effects after an edit cost — the passes, what the change mask let skip, the systems that took the time.</summary>
    public string SideEffectsText { get => _sideEffectsText; private set => Set(ref _sideEffectsText, value); }

    /// <summary>
    /// The status-timer body, callable directly (tests drive it without waiting on the clock). A
    /// tick asked for now reads the machine as it is now: the dashboard's facts memo, kept five
    /// ticks on the timer, is dropped first, so a budget or a tick reset before the call is what
    /// the poll reads — never the preview's first cold frames from a tick the clock ran earlier.
    /// </summary>
    public void PollNow()
    {
        _dashboardFacts = null;
        PollStatus();
    }

    /// <summary>
    /// The desk's second in lanes. The critical lane runs every tick, first, whatever the budget:
    /// the tallies, the health line with the twin and the stage, the screens' ownership beat, the
    /// run's timing, the install schedule's clock, the resources released, the cue schedule, the
    /// clock. The steady lane runs every tick after it: the desk's own surfaces that read once a
    /// second. The housekeeping lane — the metrics and the sparklines, the remote's words, the
    /// Install page, the pickers' enumeration, the web page's controls, the pages line — runs
    /// under a budget of a few milliseconds, in turn: what does not fit waits for the next tick
    /// and runs first then, so a slow enumeration never sits in the same second as a GO.
    /// </summary>
    private static TickScheduler Lanes() => new TickScheduler()
        .Add("tallies", TickLane.Critical)
        .Add("health", TickLane.Critical)
        .Add("screens", TickLane.Critical)
        .Add("run", TickLane.Critical)
        .Add("install", TickLane.Critical)
        .Add("sweep", TickLane.Critical)
        .Add("cues", TickLane.Critical)
        .Add("clock", TickLane.Critical)
        .Add("controls", TickLane.Steady)
        .Add("media", TickLane.Steady)
        .Add("audio", TickLane.Steady)
        .Add("quality", TickLane.Steady)
        .Add("inputs", TickLane.Steady)
        .Add("switcher", TickLane.Steady)
        .Add("devices", TickLane.Steady)
        .Add("desk", TickLane.Steady)
        .Add("playlist", TickLane.Steady)
        .Add("places", TickLane.Steady)
        .Add("machine", TickLane.Housekeeping)
        .Add("remote", TickLane.Housekeeping)
        .Add("install page", TickLane.Housekeeping)
        .Add("pickers", TickLane.Housekeeping)
        .Add("web", TickLane.Housekeeping)
        .Add("pages", TickLane.Housekeeping);

    /// <summary>Each area's work by the name the lanes and the budget know it by.</summary>
    private Dictionary<string, Action> PollAreasByName() => new(StringComparer.Ordinal)
    {
        ["tallies"] = RefreshTallies,
        ["health"] = PollHealth,
        ["screens"] = PollOwnership,
        ["run"] = PollRun,
        ["install"] = PollInstallSchedule,
        ["sweep"] = SweepRetired,
        ["cues"] = CheckCues,
        ["clock"] = PollClock,
        ["controls"] = PollControls,
        ["media"] = PollMedia,
        ["audio"] = PollAudio,
        ["quality"] = PollQuality,
        ["inputs"] = Media.RefreshActiveInputs,
        ["switcher"] = RefreshSwitcherTiles,
        ["devices"] = PollDevices,
        ["desk"] = PollDesk,
        ["playlist"] = PollPlaylist,
        ["places"] = PollPlaces,
        ["machine"] = PollAdmin,
        ["remote"] = PollRemote,
        ["install page"] = PollInstall,
        ["pickers"] = PollPickers,
        ["web"] = Media.RefreshWebControls,
        ["pages"] = PollPages,
    };

    /// <summary>
    /// One tick a second on the UI thread, lane by lane. Every area is guarded: a status read
    /// that throws is logged once a minute, counted as a fault, and the areas after it still run
    /// — the cue schedule, the tallies and the clock never wait on a broken probe. The whole tick
    /// is timed, with the slowest area inside it, and the housekeeping lane's cost and carry-over
    /// with it, all kept in the budget the Machine page and the super-check read.
    /// </summary>
    private void PollStatus()
    {
        _pollAreas ??= PollAreasByName();
        var began = _lanes.Time.GetTimestamp();
        _tickSlowestArea = "";
        _tickSlowestMs = -1;
        _statusTicks++;
        foreach (var area in _lanes.Critical) Guard(area.Name, _pollAreas[area.Name]);
        foreach (var area in _lanes.Steady) Guard(area.Name, _pollAreas[area.Name]);
        var spent = 0.0;
        _notRun.Clear();
        foreach (var area in _lanes.HousekeepingOrder())
        {
            if (!TickScheduler.Fits(spent, _lanes.BudgetMs))
            {
                _notRun.Add(area);                                                   // next tick, first
                continue;
            }
            spent += Guard(area.Name, _pollAreas[area.Name]);
        }
        var carried = _lanes.Settle(_notRun);
        _services.DeskTick.RecordHousekeeping(spent, carried);
        _services.DeskTick.Record(_lanes.Time.GetElapsedTime(began).TotalMilliseconds, _tickSlowestArea, _tickSlowestMs);
        DeskTickText = _services.DeskTick.Describe();
        SwitchText = _services.Switches.Describe();
        SideEffectsText = _services.Reconciles.Describe();
        FilesText = _services.Files.Describe();
        RenderBudgetText = FrameBudgets.Describe(ShowClock.Seconds);
        GoText = _services.CueStack.GoClock.Describe();
        StartupText = _services.Startup.Describe();
        RuntimeText = $"Runtime {RuntimeName} · garbage collector {ShowGc.Describe()}.";
    }

    /// <summary>
    /// Runs one area of the tick and times it; returns what it cost, ms. An area that throws is
    /// carried past: the fault is counted, and logged (with the health line told) once a minute
    /// per area so a probe that fails every second reads as one story, not three thousand lines
    /// an hour.
    /// </summary>
    private double Guard(string area, Action work)
    {
        var began = _lanes.Time.GetTimestamp();
        try
        {
            PollAreaProbe?.Invoke(area);
            work();
        }
        catch (Exception ex)
        {
            _services.DeskTick.RecordFault();
            var now = DateTime.UtcNow;
            if (!_pollFaultsLogged.TryGetValue(area, out var last) || now - last >= PollFaultLoggedEvery)
            {
                _pollFaultsLogged[area] = now;
                HealthMonitor.Record($"desk poll · {area}: {ex.Message}");
                Log.Warn($"The desk's poll failed in '{area}' — the other areas carried on.", ex);
            }
        }
        var ms = _lanes.Time.GetElapsedTime(began).TotalMilliseconds;
        if (ms > _tickSlowestMs)
        {
            _tickSlowestMs = ms;
            _tickSlowestArea = area;
        }
        return ms;
    }

    /// <summary>
    /// The pages line, remade only when a page was built or the warm-up moved: counting the
    /// window's pages walks its logical tree, which is not a thing to do every second.
    /// </summary>
    private void PollPages()
    {
        if (_services.MainWindow is not { } window) return;
        var key = (Views.Controls.LazyPage.BuildTimes.Count, Views.Controls.LazyPage.WarmUpPauses, Views.Controls.LazyPage.WarmUpLeftToDemand, Views.Controls.LazyPage.WarmUpPending);
        if (key == _pagesSeen) return;
        _pagesSeen = key;
        PagesText = Views.Controls.LazyPage.Words(window);
    }

    /// <summary>Raises a computed property only when its value moved since the last tick — a bound TextBlock re-reads nothing otherwise.</summary>
    private void RaiseIfChanged(string name, object? value)
    {
        if (_pollSeen.TryGetValue(name, out var seen) && Equals(seen, value)) return;
        _pollSeen[name] = value;
        Raise(name);
    }

    private void PollControls() => ShowControls?.Refresh();

    private void PollMedia()
    {
        var active = _services.Ndi.ActiveCount;
        foreach (var cfg in State.Ndi.Senders)
        {
            cfg.Status = _services.Ndi.StatusFor(cfg.Id);
        }
        NdiStatus = active > 0
            ? $"{active} sender{(active == 1 ? "" : "s")} active"
            : NdiRuntimeFound ? "Off" : "Runtime not found";
        Media.PollStatus();
        FeedStatus = _services.Feeds.Status;
        WeatherStatus = _services.Weather.Status;
        RaiseIfChanged(nameof(WeatherCoordinatesText), WeatherCoordinatesText);
        RaiseIfChanged(nameof(DirectOutputSummary), DirectOutputSummary);
        SyncVirtualScreens();
    }

    private void PollAudio()
    {
        Audio.Poll();
        Music.Poll();
    }

    private void PollHealth()
    {
        var watch = _services.Beacon.WatchText;
        _services.Twin.Poll(); // the marker a standby on this machine leaves when it takes the show
        PollNodes();           // the beacons onto the Nodes page and the rail's foot
        PollEye();             // the God's Eye's facts, rebuilt when they moved; the rail's EYE foot
        PollStage();           // the stage timer's line and the receipts
        PollArcade();          // the arcade node's words, its picture's status and its board
        PollPlay();            // the room's clock (a quiz closing itself), its queue to the assistant, its words
        var twin = _services.Twin.HealthWords;
        if (twin.Length > 0) watch = watch.Length > 0 ? twin + " · " + watch : twin;
        var missing = _services.HotPlug.HealthWords;   // a screen without its display leads the line: the room is short a picture
        if (missing.Length > 0) watch = watch.Length > 0 ? missing + " · " + watch : missing;
        var held = _services.ShowLock.HealthWords;
        if (held.Length > 0) watch = watch.Length > 0 ? held + " · " + watch : held;
        var device = _services.Devices.HealthWords;   // the last box that said no, until it answers again
        if (device.Length > 0) watch = watch.Length > 0 ? watch + " · " + device : device;
        PollRigDay();          // the show-ready facts every two seconds, the quest, the game's words — when the games are on
        var ready = _services.RigDay.ReadyWords;
        HealthText = watch.Length > 0 ? $"{HealthMonitor.Summary(DateTime.UtcNow)} · {watch}" : HealthMonitor.Summary(DateTime.UtcNow);
        if (ready.Length > 0) HealthText += " · " + ready;
        TwinStatus = _services.Twin.Status;
        _services.ShowLock.Tick();   // new audio sessions muted, the foreground watched, the pending restart read
        ShowLockStatus = _services.ShowLock.Status;
        StreamStatus = _services.Stream.Status;
        StreamHealth = _services.Stream.Health;
        var beacon = _services.Beacon;
        BeaconStatus = beacon.Sending || beacon.Listening
            ? $"{beacon.Status}{(beacon.Sent > 0 ? $" {beacon.Sent} sent." : "")}{(beacon.Listening ? " " + beacon.WatchText : "")}"
            : beacon.Status;
    }

    /// <summary>
    /// The screens' beat. While the outputs are live this desk's ownership record is refreshed
    /// every second — from this very tick on purpose, so a desk whose UI thread has stopped
    /// answering stops beating while its render windows play on, and the next start reads that
    /// silence as "still playing, nobody at the controls" and takes the screens back. The same
    /// tick answers another desk asking for them.
    /// </summary>
    private void PollOwnership()
    {
        _services.Ownership.Tick();
        _services.PollHandover();   // round 76: a replacement that never asked is given up on, and the desk says so
        _services.RetryListeners(); // round 77: a wire, twin or beacon port held at the start is asked for again
        _services.PollPrimary();    // round 78: a second desk on the folder takes it over the moment the first has gone
        var live = _services.Outputs.IsLive;
        var took = _services.Takeover;
        var trouble = _services.Ownership.Trouble;
        ScreensOwnedText = live
            ? $"The screens are this desk's: {OutputOwnership.TargetWords(_services.Outputs.LiveTargetNames())} live under pid {Environment.ProcessId}."
              + (trouble.Length > 0 ? " " + trouble : "")
            : took.Words.Length > 0
                ? took.Words
                : "The outputs are closed — no screen is this desk's.";
    }

    private void PollRun()
    {
        Run.Tick();
        Show.RefreshVideoClock();
        var progression = ProgressionText;
        if (progression != _progressionSeen)
        {
            _progressionSeen = progression;                                          // an auto-follow ticking, the playlist moving
            Raise(nameof(ProgressionText));
        }
    }

    private void PollRemote()
    {
        RemoteStatus = !State.Control.Enabled ? "Remote control off."
            : _services.Control.BindProblem.Length > 0 ? $"Remote: closed — {_services.Control.BindProblem}."     // round 85: never every interface by mistake
            : _services.Control.StartFault is { } fault ? $"Remote: closed — {fault.Words}"                      // never an address nothing answers on
            : $"Remote: {_services.Control.RemoteUrls().Skip(1).FirstOrDefault() ?? _services.Control.RemoteUrls()[0]}";
        OscStatus = _services.Osc.StatusLine;
        CompanionText = CompanionStrip();
        TlsText = TlsLine();
    }

    private string _tlsText = "";

    /// <summary>Round 88: the Remote page's HTTPS line — the certificate's fingerprint, how its key is kept, and the connections that used it, the wire's among them (Show Bus 1.3 §13.8.5).</summary>
    public string TlsText { get => _tlsText; private set => Set(ref _tlsText, value); }

    private string TlsLine()
    {
        var tls = _services.Kernel.Tls;
        if (tls.Fingerprint.Length == 0) return "HTTPS: off — " + (tls.Problem.Length > 0 ? tls.Problem : "no certificate yet.");
        // Show Bus 1.3 §13.8.5: the wire's port serves the same certificate — said only while the wire listens (remote control on,
        // its bind an address, its last start not failed), as the Super Check's Wire TLS row is.
        var wire = _services.Kernel.WireDoors;
        var wireListens = State.Control.Enabled && _services.Control.BindProblem.Length == 0 && !_services.Control.StartFailed;
        return $"HTTPS on the same port as the web remote · certificate {TlsFingerprint.Short(tls.Fingerprint)} ({tls.Protection}) · {_services.Control.TlsConnections} connection(s) over TLS since start · /tls says how to trust it"
               + (wireListens ? $" · the wire on port {State.Control.TcpPort} too, TLS or plain by the first byte: {wire.OverTls} over TLS, {wire.Plain} plain" : "");
    }

    private string _companionText = "";

    /// <summary>The Remote page's COMPANION strip: this desk on the network, the decks connected, the Companions heard.</summary>
    public string CompanionText { get => _companionText; private set => Set(ref _companionText, value); }

    private string CompanionStrip()
    {
        var mdns = _services.Kernel.Mdns;
        var instance = mdns.Advert?.InstanceLabel ?? mdns.Build().InstanceLabel;
        return string.Join("\n",
            CompanionWords.AnnounceLine(State.Control.Enabled, State.Control.Announce, mdns.Status, instance),
            CompanionWords.DecksLine(_services.Control.Decks),
            CompanionWords.HeardLine(mdns.Companions))
            // Show Bus 1.3 §13.16.5: the app links LINK verified are named apart from the decks, never counted among them.
            + (AcceptorWords.Line(_services.Control.AppLinkList) is { Length: > 0 } links ? "\n" + links + " (Nodes page, APP LINKS)" : "");
    }

    private void PollDesk()
    {
        if (_reviewSeen != _services.Bus.ReviewOnMultiview)
        {
            _reviewSeen = _services.Bus.ReviewOnMultiview; // a remote flipped it: the desk's toggles follow
            Raise(nameof(ReviewOnMultiview));
        }
        Screens.Poll();                                                               // a gap row edited in place: the words follow
        ObserveWalkChecks();                                                          // a walkthrough step ticks itself as the desk does the work
        if (_frozenSeen != _services.Bus.Frozen)
        {
            _frozenSeen = _services.Bus.Frozen;                                       // a remote froze or released: the desk's button follows
            Raise(nameof(IsFrozen));
        }
        var previous = PreviousLookName;
        if (previous != _previousLookSeen)
        {
            _previousLookSeen = previous;
            Raise(nameof(PreviousLookName));
            Raise(nameof(LookBackText));
        }
    }

    private void SweepRetired()
    {
        _services.Video.SweepRetired();
        _services.Video.ApplyResumes();   // round 76: a clip mounted again after a restart moves to where it would be by now
        _services.WritePlayhead();        // round 76: where every clip and the music are, for the next restart to resume from
        _services.NdiIn.SweepRetired();
        _services.WebIn.SweepRetired();
        _services.WebIn.Poll();
        _services.AudioGraph?.Poll();   // a show that loads with the matrix on gets its lanes without waiting for a press
        _services.ArcadeIn.SweepRetired();
    }

    private void PollPlaylist()
    {
        // Now-playing marker on explicit playlist rows.
        var nowPath = _services.Bus.PlaylistNow?.Path;
        foreach (var item in PlaylistSequencer.AllItems(ActivePattern.Media.Playlist))
        {
            item.IsNowPlaying = nowPath is not null && string.Equals(item.Path, nowPath, StringComparison.OrdinalIgnoreCase);
        }
        Media.RaisePlaylistSection(onlyOnChange: true);
    }

    private void PollPickers()
    {
        // Keep pick lists warm while their panels are in use (NDI discovery is push-based
        // and cheap to read; capture enumeration is COM, so on demand + first need only).
        Media.PollPickers();
        // The Format pickers follow their device; a refresh is free while the device is unchanged.
        if (ActivePattern.Media.Source == MediaSource.Capture) CaptureFormat.Refresh();
        if (State.Overlays.Pip.Enabled && State.Overlays.Pip.Source == PipSource.Capture) PipCaptureFormat.Refresh();
    }

    private void PollClock()
    {
        Raise(nameof(HeaderClock));
        RaiseIfChanged(nameof(CountdownPreview), CountdownPreview);
    }

    /// <summary>
    /// The overlay pages' pixel fields follow the picture: a drag, a nudge slider, a change of size
    /// or a canvas of another shape all move the box, and the pixels say where it ended up.
    /// </summary>
    private void PollPlaces()
    {
        foreach (var place in Places)
        {
            place.Refresh();
        }
    }

    /// <summary>How EDIT SAFE stood when the lower thirds' lines were last written for it; null before the first publish.</summary>
    private bool? _lowerThirdsSaidSandbox;

    /// <summary>How the remote's and OSC's switches stood when the Remote and Nodes pages' lines were last written for them; null before the first publish.</summary>
    private (bool On, bool Osc)? _remoteSaid;

    private void OnSnapshotPublished()
    {
        // The sandbox can open or close without going through the toggle (startup arming, the
        // re-arm after a send, a discard from a service) — keep the switcher honest about it.
        Raise(nameof(IsSandboxActive));
        Raise(nameof(CanvasInfo));
        Raise(nameof(ShowCanvasPanel));
        Media.RaiseInputNickname();
        RaiseArrangement();
        Raise(nameof(LowerThirdLayoutNote)); // the rig, a screen switched or a layout edited moved it
        Raise(nameof(IsBlackout)); // Space, Shift+F8, a remote or an output-window key moved it
        RefreshSwitcherTiles(); // tally: blackout, a screen switched, the sandbox opened or closed
        // A page's line that takes more rows of words or fewer when a switch moves is written as the switch moves: one that waited
        // for the next tick would move the page under whoever is typing on it by then.
        if (_lowerThirdsSaidSandbox != _services.Sandbox.Active)
        {
            _lowerThirdsSaidSandbox = _services.Sandbox.Active;
            _services.DeskEdit(() => RefreshLowerThirdTallies());
        }
        var remote = (State.Control.Enabled, State.Control.OscEnabled);
        if (_remoteSaid is null) _remoteSaid = remote;                                           // the start's own words are the first tick's
        else if (_remoteSaid != remote)
        {
            _remoteSaid = remote;
            _services.DeskEdit(() =>
            {
                PollRemote();                                                                    // the listeners have followed the switch already: the words are of what they are now
                _services.Nodes.Poll();
                SayNodesLines();
            });
        }
    }

    private void RefreshOutputsStatus()
    {
        // Planned screens are counted separately — an operator must never read "4 detected"
        // and believe four displays are plugged in.
        var detected = _services.Screens.Real.Count;
        var planned = PlannedScreenCount;
        var enabled = State.Output.Placements.Count(p => p.Enabled && !p.Planned && LiveInfo(p) is not null);
        var plannedText = planned > 0 ? $" · {planned} planned" : "";
        OutputsStatus = _services.Outputs.IsLive
            ? "LIVE — outputs running"
            : IsPrepMode
                ? $"PREP — {detected} display{(detected == 1 ? "" : "s")} detected{plannedText} · outputs held"
                : $"{detected} screen{(detected == 1 ? "" : "s")} detected{plannedText} · {enabled} enabled — press OUTPUTS ON";
        Raise(nameof(IsLive));

        // Every path that can change the mode or the planned set — a show load, a display
        // hot-plug, adoption — reaches here, so the mode UI is refreshed in one place.
        Raise(nameof(IsPrepMode));
        Raise(nameof(ModeBanner));
        Raise(nameof(PlannedScreenCount));
        Raise(nameof(VirtualScreenCount));
        Raise(nameof(PrepSummary));
        HotPlugStatus = _services.HotPlug.Status;
        Raise(nameof(HasHotPlug));
    }

    public bool IsLive => _services.Outputs.IsLive;
}
