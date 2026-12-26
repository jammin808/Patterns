using System.Collections.ObjectModel;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>One cue as the caller's list shows it: standby, last run, next, or the rest.</summary>
public sealed class RunRow : Observable
{
    private bool _isStandby;
    private bool _isLast;
    private bool _isNext;
    private string _problem = "";
    private string _plan = "";
    private string _summary = "";

    private bool _isEditingNotes;

    public RunRow(RunCueConfig cue, string summary, RunViewModel? owner = null)
    {
        Owner = owner;
        Cue = cue;
        _summary = summary;
    }

    /// <summary>"10:35 → 10:42 · 12:00": planned start, expected start, planned length — whichever the cue has.</summary>
    public string Plan { get => _plan; set { if (Set(ref _plan, value)) Raise(nameof(HasPlan)); } }

    public bool HasPlan => _plan.Length > 0;

    public bool HasFollow => Cue.FollowSeconds is not null;

    public string FollowTag => Cue.FollowSeconds is { } f ? (f == 0 ? "AUTO" : $"AUTO {CueTiming.FormatDuration(f)}") : "";

    public string MarkTag => Cue.Mark switch
    {
        CueMark.Break => "BREAK",
        CueMark.Lunch => "LUNCH",
        CueMark.End => "END",
        _ => "",
    };

    public bool HasMark => Cue.Mark != CueMark.None;

    public RunCueConfig Cue { get; }
    public string Number => Cue.Number;
    public string Name => Cue.Name;
    public string Summary { get => _summary; set => Set(ref _summary, value); }
    public string Notes => Cue.Notes;
    public bool HasNotes => Cue.Notes.Length > 0;

    /// <summary>The Run surface this row belongs to — the right-click menu's commands are reached through it, since a popup has no parent control to climb.</summary>
    public RunViewModel? Owner { get; }

    /// <summary>The caller's in-show note: shown on the row, edited in place.</summary>
    public string LiveNotes => Cue.LiveNotes;
    public bool HasLiveNotes => Cue.LiveNotes.Length > 0;

    /// <summary>The row's note is open for typing.</summary>
    public bool IsEditingNotes { get => _isEditingNotes; set => Set(ref _isEditingNotes, value); }

    /// <summary>The menu's word for the enabled flip: a cue that is on can be skipped, one that is off put back.</summary>
    public string SkipLabel => Cue.Enabled ? "SKIP THIS CUE" : "UNSKIP — BACK IN THE RUN";
    public bool Enabled => Cue.Enabled;
    public bool RequireConfirm => Cue.RequireConfirm;

    public bool IsStandby { get => _isStandby; set { if (Set(ref _isStandby, value)) Raise(nameof(Tag)); } }
    public bool IsLast { get => _isLast; set { if (Set(ref _isLast, value)) Raise(nameof(Tag)); } }
    public bool IsNext { get => _isNext; set { if (Set(ref _isNext, value)) Raise(nameof(Tag)); } }
    public string Problem { get => _problem; set { if (Set(ref _problem, value)) Raise(nameof(IsBroken)); } }
    public bool IsBroken => _problem.Length > 0;

    public string Tag => IsStandby ? "STANDBY" : IsLast ? "LAST" : IsNext ? "NEXT" : "";

    /// <summary>The cue was edited in place: everything that reads through to it is raised.</summary>
    public void RaiseCue()
    {
        Raise(nameof(Number));
        Raise(nameof(Name));
        Raise(nameof(Notes));
        Raise(nameof(HasNotes));
        Raise(nameof(LiveNotes));
        Raise(nameof(HasLiveNotes));
        Raise(nameof(SkipLabel));
        Raise(nameof(Enabled));
        Raise(nameof(RequireConfirm));
        Raise(nameof(HasFollow));
        Raise(nameof(FollowTag));
        Raise(nameof(MarkTag));
        Raise(nameof(HasMark));
    }
}

/// <summary>
/// The Run surface: what a caller reads from a metre — the LIVE strip, the list with standby /
/// last / next, the transport row — over the cue stack service. Everything a key or a button
/// does here goes through that service and the action layer. Built on <see cref="IRunHost"/>:
/// the desk's, with the wall, the clips and the music behind the chips; a caller node's, with the
/// stack alone and every verb going to the desk it follows.
/// </summary>
public sealed class RunViewModel : Observable
{
    private readonly IRunHost _s;
    private readonly IRunPageOwner _vm;
    private readonly DispatcherTimer _refresh;
    private CueValidationReport? _report;
    private DateTime? _lastEscUtc;
    private string _banner = "";

    public RunViewModel(IRunHost services, IRunPageOwner vm)
    {
        _s = services;
        _vm = vm;
        _refresh = global::Patterns.App.Services.DeskTimers.Make(TimeSpan.FromMilliseconds(300));
        _refresh.Tick += (_, _) =>
        {
            _refresh.Stop();
            Refresh();
        };

        ArmCommand = new RelayCommand(() =>
        {
            _s.Actions.Execute(_s.CueStack.Armed ? ShowActionKind.ListDisarm : ShowActionKind.ListArm, ActionOrigin.Desk, "caller");
            _vm.StatusMessage = _s.CueStack.Armed
                ? "ARMED — GO fires the standby cue. The schedule, part start times and plain F-keys wait."
                : "Disarmed — GO is off; the schedule and F-keys are live again.";
        });
        GoCommand = new RelayCommand(() => Go(ActionOrigin.Desk));
        HoldCommand = new RelayCommand(() => _s.Actions.Execute(_s.CueStack.Runtime.Hold ? ShowActionKind.CueHoldOff : ShowActionKind.CueHoldOn, ActionOrigin.Desk));
        StopAllCommand = new RelayCommand(() => _s.Actions.Execute(ShowActionKind.StopAll, ActionOrigin.Desk));
        StandbyUpCommand = new RelayCommand(() => _s.Actions.Execute(ShowActionKind.CueStandby, ActionOrigin.Desk, "prev"));
        StandbyDownCommand = new RelayCommand(() => _s.Actions.Execute(ShowActionKind.CueStandby, ActionOrigin.Desk, "next"));
        SelectRowCommand = new RelayCommand<RunRow>(row => { if (row is not null) _s.Actions.Execute(ShowActionKind.CueStandby, ActionOrigin.Desk, row.Cue.Id); });
        DismissBannerCommand = new RelayCommand(() => Banner = "");
        ShiftLaterCommand = new RelayCommand(() => _vm.StatusMessage = _s.CueStack.ShiftPlan(TimeSpan.FromMinutes(1), ActionOrigin.Desk));
        ShiftEarlierCommand = new RelayCommand(() => _vm.StatusMessage = _s.CueStack.ShiftPlan(TimeSpan.FromMinutes(-1), ActionOrigin.Desk));
        ResumeNowCommand = new RelayCommand(() => _vm.StatusMessage = _s.CueStack.ResumeNow(ActionOrigin.Desk));
        CatchUpCommand = new RelayCommand(() => _vm.StatusMessage = _s.CueStack.CatchUp(ActionOrigin.Desk));
        CancelFollowCommand = new RelayCommand(() =>
        {
            _s.CueStack.CancelFollow();
            _vm.StatusMessage = "Auto-follow cancelled — the next cue waits for GO.";
            RefreshTiming();
        });

        // The row's own menu — right-click, or the ✎ chip for a touch screen: the same verbs either way.
        EditNotesCommand = new RelayCommand<RunRow>(row =>
        {
            if (row is null) return;
            foreach (var r in Rows) r.IsEditingNotes = ReferenceEquals(r, row) && !r.IsEditingNotes;
        });
        CloseNotesCommand = new RelayCommand<RunRow>(row =>
        {
            if (row is not null) row.IsEditingNotes = false;
            RaiseNotes();
        });
        FireRowCommand = new RelayCommand<RunRow>(row =>
        {
            if (row is null) return;
            var result = _s.Actions.FireCue(row.Cue, ActionOrigin.Desk);
            if (result.Message.Length > 0) _vm.StatusMessage = result.Message;
        });
        ToggleSkipCommand = new RelayCommand<RunRow>(row =>
        {
            if (row is null) return;
            row.Cue.Enabled = !row.Cue.Enabled;
            _vm.StatusMessage = row.Cue.Enabled ? $"{row.Number} {row.Name} is back in the run." : $"{row.Number} {row.Name} is skipped — GO passes over it.";
            row.RaiseCue();
        });
        OpenInEditorCommand = new RelayCommand<RunRow>(row =>
        {
            if (row is null) return;
            _vm.OpenCueInEditor(row.Cue);
        });
        TogglePadCommand = new RelayCommand(() => IsPadOpen = !IsPadOpen);

        _s.CueStack.Changed += OnRuntimeChanged;
        _s.AirLabelChanged += () => Raise(nameof(LiveLabel));
        _s.SnapshotPublished += ScheduleRefresh; // stack edits, blackout, a show load
        Refresh();
    }

    public ObservableCollection<RunRow> Rows { get; } = new();

    public ObservableCollection<CueExecutionRecord> History => _s.CueStack.History;

    // ---- the LIVE strip ---------------------------------------------------------

    public string ShowName => _s.State.Name.Length > 0 ? _s.State.Name : "Untitled show";
    public string LiveLabel => _s.AirLabel;
    public bool IsArmed => _s.CueStack.Armed;
    public bool IsHold => _s.CueStack.Runtime.Hold;
    public bool IsBlackout => _s.State.Blackout;

    /// <summary>A stinger landed and is holding the screens for the caller's take.</summary>
    public bool IsStingHolding => _s.StingHold.Holding;

    public string StingHoldText => _s.StingHold.Holding ? $"STING HOLD: {_s.StingHold.Name}" : "";

    /// <summary>The chip: break music is on and asked to play. Sound, so never the label — the label is the picture.</summary>
    public bool IsMusicPlaying => _s.State.Spotify.Enabled && _s.State.Spotify.Playing;

    /// <summary>The chip: the live duck is on — the room is speaking and everything but a VOG has made way.</summary>
    public bool IsDucked => _s.State.Stingers.DuckActive;

    public string DuckTip => $"Live duck: music, stinger sounds and clip audio held at {_s.State.Stingers.DuckToPct:0}% for an announcement — press D or DUCK again to lift it; STOP ALL leaves it";

    public string MusicTip => _s.BreakMusicWords.Length > 0
        ? $"Break music: {_s.BreakMusicWords} — STOP ALL pauses it"
        : "Break music playing — STOP ALL pauses it";
    public string NextAutoText => _s.CueStack.NextAutoText(_s.Clock.Now);

    /// <summary>"Restored after restart — last GO 03.020 at 19:41:58 — press ARM to continue".</summary>
    public string Banner
    {
        get => _banner;
        set
        {
            if (Set(ref _banner, value)) Raise(nameof(HasBanner));
        }
    }

    public bool HasBanner => _banner.Length > 0;

    // ---- the cards ----------------------------------------------------------------

    public string StandbyText => _s.CueStack.StandbyCue is { } cue ? $"{cue.Number}  {cue.Name}" : "No cue on standby";

    /// <summary>The cue after standby — the one GO lands on next: "04  Sponsor loop" or "" at the end of the list.</summary>
    public string NextText => Rows.FirstOrDefault(r => r.IsNext) is { } next ? $"{next.Number}  {next.Name}" : "";
    public bool HasNext => NextText.Length > 0;
    public bool HasStandbyPlan => StandbyPlanText.Length > 0;
    public bool HasValidationSummary => ValidationSummary.Length > 0;
    public string StandbyNotes => _s.CueStack.StandbyCue?.Notes ?? "";
    public string StandbyProblem => _s.CueStack.StandbyCue is { } cue && _report?.ReasonFor(cue.Id) is { } r ? $"BROKEN — {r}" : "";
    public bool StandbyIsBroken => StandbyProblem.Length > 0;
    public string StandbyReadyText => _s.CueStack.StandbyCue is { Ready: false, Actions.Count: > 0 } ? "NOT MARKED READY" : "";

    /// <summary>The standby cue's clips in the pool, the green chip: PRE-ROLLED (held on their first frame) or CLIP ON AIR; "" with no clip.</summary>
    public string StandbyPreRollGood => PreRollWords().Good;

    /// <summary>The amber chip: PRE-ROLLING… while a clip opens, CLIP NOT OPEN when one could not be mounted; "" otherwise.</summary>
    public string StandbyPreRollWait => PreRollWords().Wait;

    public string StandbyPreRollTip =>
        "The standby cue's clips are opened before GO and held on their first frame, silent, so the cut lands on a picture rather than on a decoder opening. " +
        "PRE-ROLLING… while one opens; CLIP NOT OPEN when the decoder limit is reached by live sources, the file will not open, or this machine has no decoder — GO still works, the clip just opens at the press.";

    private (string Good, string Wait) PreRollWords()
    {
        var wants = PreRoll.WantedFor(_s.State, _s.CueStack.StandbyCue);
        return PreRoll.Words(_s.PreRollStates(wants));
    }

    public string RunningText
    {
        get
        {
            var cue = _s.CueStack.LastCue;
            if (cue is null) return "";
            var since = _s.CueStack.Runtime.LastGoUtc is { } at ? _s.Clock.UtcNow - at : TimeSpan.Zero;
            var elapsed = $"{(int)since.TotalMinutes}:{since.Seconds:00}";
            var planned = cue.PlannedSeconds is { } p ? $" / {p / 60}:{p % 60:00}" : "";
            return $"{cue.Number}  {cue.Name}  ·  {elapsed}{planned}";
        }
    }

    public bool RunningOverPlanned
        => _s.CueStack.LastCue is { PlannedSeconds: { } p } && _s.CueStack.Runtime.LastGoUtc is { } at && (_s.Clock.UtcNow - at).TotalSeconds > p;

    // ---- the day's clock -------------------------------------------------------------

    private TimingReport _timing = TimingReport.Empty;

    /// <summary>Where the day stands, refreshed every second and on every GO.</summary>
    public TimingReport Timing => _timing;

    /// <summary>"ON TIME", "3 MIN LATE", "2 MIN EARLY" — empty until something is planned.</summary>
    public string OffsetText => _timing.OffsetText;

    public bool IsLate => _timing.IsLate;

    public bool IsOnPlan => _timing.OffsetText.Length > 0 && !_timing.IsLate;

    /// <summary>
    /// The one line a caller and an operator both trust, under the LIVE strip: each output's frame
    /// rate, p95 and drops, the twin, the screens the room is short, the last box that said no, where
    /// the day stands, the lock. A node's line is the link and the plan alone.
    /// </summary>
    public string GlanceText => Glance.Line(FrameBudgets.Readings(ShowClock.Seconds), _s.GlanceWords, "", "", Glance.PlanWords(_timing.OffsetText, _timing.IsLate), "", _s.CueStack.GoClock.GlanceWords);

    public bool HasGlance => GlanceText.Length > 0;

    /// <summary>"Next break ≈ 10:42 (planned 10:35, +7 min) · Lunch … · End …".</summary>
    public string ScheduleSummary => _timing.Summary;

    /// <summary>The list carries a running order: planned starts or lengths, or a break, lunch or end.</summary>
    public bool HasPlan => _s.CueStack.Stack.Cues.Any(c => c.PlannedStart.Length > 0 || c.PlannedSeconds is not null || c.Mark != CueMark.None);

    /// <summary>The standby cue's plan: "planned 10:35 · expected 10:42 (+7 min) · 12:00".</summary>
    public string StandbyPlanText
    {
        get
        {
            if (_s.CueStack.StandbyCue is not { } cue) return "";
            var e = _timing.For(cue.Id);
            var parts = new List<string>();
            if (e?.PlannedAt is { } p) parts.Add($"planned {CueTiming.FormatClock(p)}");
            if (e is { Past: false })
            {
                var expected = $"expected {(e.Uncertain ? "≥ " : "")}{CueTiming.FormatClock(e.EstimatedAt)}";
                if (e.Delta is { } d && Math.Abs(d.TotalSeconds) >= 30) expected += $" ({CueTiming.FormatDelta(d)})";
                parts.Add(expected);
            }
            if (cue.PlannedSeconds is { } len) parts.Add(CueTiming.FormatDuration(len));
            return string.Join("  ·  ", parts);
        }
    }

    /// <summary>"AUTO 01.030 in 0:07" while the next cue is going to fire by itself.</summary>
    public string FollowText => _s.CueStack.FollowText();

    public bool HasFollow => FollowText.Length > 0;

    // ---- the caller's VT clock ----------------------------------------------------------

    private string _videoChip = "";
    private string _videoTip = "";
    private bool _videoOut;

    /// <summary>The LIVE strip's chip: "VT 2:28" — what is left of the clip on air; "VT ENDED"; "VT LOOP 1:02".</summary>
    public string VideoChip => _videoChip;

    public bool HasVideo => _videoChip.Length > 0;

    /// <summary>The clip is in its last ten seconds and will end: the chip goes red.</summary>
    public bool VideoOut => _videoOut;

    public string VideoTip => _videoTip;

    private string _windowChip = "";
    private string _windowTip = "";
    private bool _windowAmber;

    /// <summary>
    /// Round 96 (Show Bus 1.3 §12): the LIVE strip's chip for the windows Stagewatch grants this desk — "▣ SW lobby · ON AIR 2" when one is
    /// on the air with the outputs live, "△ SW lobby · PVW ONLY" or "△ SW lobby · OUTPUTS CLOSED" otherwise; "" when none is placed.
    /// Read from the air alone: a window staged in the preview is never said shown.
    /// </summary>
    public string WindowChip => _windowChip;

    public bool HasWindowChip => _windowChip.Length > 0;

    /// <summary>A placed window is not on the air with the outputs live: the chip is amber, its shape △.</summary>
    public bool WindowAmber => _windowAmber;

    public string WindowTip => _windowTip;

    private void RefreshWindows()
    {
        var rows = _s.StagewatchWindowRows().Where(r => r.Shown.Length > 0).ToList();
        var lead = rows.FirstOrDefault(r => r.Shown == Patterns.Core.Services.StagewatchGrants.OnAir) ?? rows.FirstOrDefault();
        var chip = lead is null ? "" : lead.Shown switch
        {
            Patterns.Core.Services.StagewatchGrants.OnAir => $"▣ SW {lead.Name} · ON AIR {string.Join(" ", lead.Screens)}",
            Patterns.Core.Services.StagewatchGrants.OutputsClosed => $"△ SW {lead.Name} · OUTPUTS CLOSED",
            _ => $"△ SW {lead.Name} · PVW ONLY",
        } + (rows.Count > 1 ? $" +{rows.Count - 1}" : "");
        var amber = lead is not null && lead.Shown != Patterns.Core.Services.StagewatchGrants.OnAir;
        var tip = rows.Count == 0 ? "" : string.Join("\n", rows.Select(StagewatchWindows.RowWords)) + "\nShown is read from the air: the preview is never on air until TAKE.";
        Track(ref _windowChip, chip, nameof(WindowChip), nameof(HasWindowChip));
        Track(ref _windowTip, tip, nameof(WindowTip), null);
        if (amber != _windowAmber)
        {
            _windowAmber = amber;
            Raise(nameof(WindowAmber));
        }
    }

    private void Track(ref string field, string value, string name, string? has)
    {
        if (value == field) return;
        var had = field.Length > 0;
        field = value;
        Raise(name);
        if (has is not null && had != (value.Length > 0)) Raise(has);
    }

    private void RefreshVideo()
    {
        var r = _s.VideoOnAir();
        var chip = r is null ? "" : VideoClock.Chip(r);
        var outNow = r is not null && r.InLast(VideoClock.OutWarningSeconds);
        var tip = r is null ? "" : $"{VideoClock.Words(r)} — the panel's ⏭ LAST 10 s and ⟲ RESTART move it; VIDEO END / VIDEO RESTART on the wire";
        if (chip != _videoChip)
        {
            var had = HasVideo;
            _videoChip = chip;
            Raise(nameof(VideoChip));
            if (had != HasVideo) Raise(nameof(HasVideo));
        }
        if (outNow != _videoOut)
        {
            _videoOut = outNow;
            Raise(nameof(VideoOut));
        }
        if (tip != _videoTip)
        {
            _videoTip = tip;
            Raise(nameof(VideoTip));
        }
    }

    private readonly Dictionary<string, object?> _seen = new();

    /// <summary>
    /// Raises a computed property only when its value moved since it was last raised from here:
    /// the strip's chips and the cards re-read nothing on a quiet second. An event-driven raise
    /// elsewhere is never blocked by this — at worst it is repeated once.
    /// </summary>
    private void RaiseIfChanged(string name, object? value)
    {
        if (_seen.TryGetValue(name, out var seen) && Equals(seen, value)) return;
        _seen[name] = value;
        Raise(name);
    }

    private void RefreshTiming()
    {
        _timing = _s.CueStack.Timing();
        foreach (var row in Rows)
        {
            var e = _timing.For(row.Cue.Id);
            var parts = new List<string>();
            if (e?.PlannedAt is { } p) parts.Add(CueTiming.FormatClock(p));
            if (e is { Past: false } && (e.PlannedAt is null || Math.Abs(e.Delta!.Value.TotalSeconds) >= 30))
            {
                parts.Add($"{(e.PlannedAt is null ? "≈ " : "→ ")}{(e.Uncertain ? "≥ " : "")}{CueTiming.FormatClock(e.EstimatedAt)}");
            }
            if (row.Cue.PlannedSeconds is { } len) parts.Add(CueTiming.FormatDuration(len));
            row.Plan = string.Join("  ", parts);
        }
        // The report is new every second; what is drawn from it mostly is not.
        var offset = _timing.OffsetText;
        var summary = _timing.Summary;
        RaiseIfChanged(nameof(OffsetText), offset);
        RaiseIfChanged(nameof(IsLate), _timing.IsLate);
        RaiseIfChanged(nameof(IsOnPlan), IsOnPlan);
        RaiseIfChanged(nameof(ScheduleSummary), summary);
        RaiseIfChanged(nameof(HasPlan), HasPlan);
        RaiseIfChanged(nameof(StandbyPlanText), StandbyPlanText);
        var follow = FollowText;
        RaiseIfChanged(nameof(FollowText), follow);
        RaiseIfChanged(nameof(HasFollow), follow.Length > 0);
        RaiseIfChanged(nameof(Timing), $"{offset}|{summary}");
    }

    public string GoText => _s.CueStack.ConfirmText ?? (_s.CueStack.StandbyCue is { } cue ? $"GO  {cue.Number}" : "GO");
    public bool IsConfirming => _s.CueStack.ConfirmText is not null;
    public string ArmText => IsArmed ? "DISARM" : "ARM";
    public bool CanExit => !IsArmed;
    public string ValidationSummary
    {
        get
        {
            var total = _s.CueStack.Stack.Cues.Count;
            var broken = _report?.BrokenCount ?? 0;
            var cues = total == 0 ? "No cues — build the stack on the Cues page." : broken == 0 ? $"{total} cues, all can run" : $"{broken} of {total} broken";
            return (_report?.DeviceNotes.Count ?? 0) switch
            {
                0 => cues,
                1 => $"{cues} · a device's line names nobody",
                var lines => $"{cues} · {lines} devices' lines name nobody",
            };
        }
    }

    public RelayCommand ArmCommand { get; }
    public RelayCommand GoCommand { get; }
    public RelayCommand HoldCommand { get; }
    public RelayCommand StopAllCommand { get; }
    public RelayCommand StandbyUpCommand { get; }
    public RelayCommand StandbyDownCommand { get; }
    public RelayCommand<RunRow> SelectRowCommand { get; }
    public RelayCommand DismissBannerCommand { get; }
    public RelayCommand ShiftLaterCommand { get; }
    public RelayCommand ShiftEarlierCommand { get; }
    public RelayCommand ResumeNowCommand { get; }
    public RelayCommand CatchUpCommand { get; }
    public RelayCommand CancelFollowCommand { get; }
    public RelayCommand<RunRow> EditNotesCommand { get; }
    public RelayCommand<RunRow> CloseNotesCommand { get; }
    public RelayCommand<RunRow> FireRowCommand { get; }
    public RelayCommand<RunRow> ToggleSkipCommand { get; }
    public RelayCommand<RunRow> OpenInEditorCommand { get; }
    public RelayCommand TogglePadCommand { get; }

    // ---- the caller's pad and the in-show notes ---------------------------------------------

    /// <summary>The show caller's pad: free words for the day beside the stack, saved with the show.</summary>
    public string Scratchpad
    {
        get => CueStacks.Caller(_s.State).Scratchpad;
        set
        {
            var stack = CueStacks.Caller(_s.State);
            if (stack.Scratchpad == value) return;
            stack.Scratchpad = value;
            Raise(nameof(Scratchpad));
        }
    }

    /// <summary>Whether the pad is open — the show remembers it; a pad with words on it opens by itself.</summary>
    public bool IsPadOpen
    {
        get => _s.State.Desk.RunPadOpen;
        set
        {
            if (_s.State.Desk.RunPadOpen == value) return;
            _s.State.Desk.RunPadOpen = value;
            Raise(nameof(IsPadOpen));
            Raise(nameof(PadToggleText));
        }
    }

    public string PadToggleText => IsPadOpen ? "▾ PAD" : "▸ PAD";

    /// <summary>The standby cue's in-show note, under its name on the standby card.</summary>
    public string StandbyLiveNotes => _s.CueStack.StandbyCue?.LiveNotes ?? "";

    /// <summary>A note changed on a row: the standby card and the row's own words follow.</summary>
    public void RaiseNotes()
    {
        Raise(nameof(StandbyLiveNotes));
        foreach (var r in Rows) r.RaiseCue();
    }

    /// <summary>GO from the desk or the Enter key: the standby the sender sees is the one right now.</summary>
    public ActionResult Go(ActionOrigin origin)
    {
        var seen = _s.CueStack.Runtime.StandbyCueId;
        var result = _s.Actions.Execute(ShowActionKind.CueGo, origin, seen ?? "");
        if (!result.Ok) Refresh(); // the caller reads the reason on the standby card at once
        return result;
    }

    /// <summary>Esc on the Run surface: cancels a pending confirm; a second Esc within a second is STOP ALL.</summary>
    public void EscapePressed()
    {
        var now = _s.Clock.UtcNow;
        if (_s.CueStack.Runtime.ConfirmPendingCueId is not null)
        {
            _s.CueStack.CancelConfirm();
            _vm.StatusMessage = "Confirm cancelled.";
            _lastEscUtc = null;
            return;
        }
        if (_lastEscUtc is { } last && now - last < TimeSpan.FromSeconds(1))
        {
            _lastEscUtc = null;
            _s.Actions.Execute(ShowActionKind.StopAll, ActionOrigin.Keyboard);
            return;
        }
        _lastEscUtc = now;
        _vm.StatusMessage = "Press Esc again within a second to STOP ALL (audio, break music, VOGs, stingers, tone — never outputs or blackout).";
    }

    /// <summary>
    /// Each second: the running clock, confirm expiry and asynchronous settling. Only what moved
    /// is raised — the running cue's elapsed seconds every tick, the chips when they flip.
    /// </summary>
    public void Tick()
    {
        _s.CueStack.Poll();
        RefreshTiming();
        RefreshVideo();
        RefreshWindows();
        RaiseIfChanged(nameof(RunningText), RunningText);
        RaiseIfChanged(nameof(StandbyPreRollGood), StandbyPreRollGood);
        RaiseIfChanged(nameof(StandbyPreRollWait), StandbyPreRollWait);
        RaiseIfChanged(nameof(RunningOverPlanned), RunningOverPlanned);
        RaiseIfChanged(nameof(NextAutoText), NextAutoText);
        RaiseIfChanged(nameof(GlanceText), GlanceText);
        RaiseIfChanged(nameof(HasGlance), HasGlance);
        RaiseIfChanged(nameof(IsMusicPlaying), IsMusicPlaying);
        RaiseIfChanged(nameof(MusicTip), MusicTip);     // follows the track
        RaiseIfChanged(nameof(IsStingHolding), IsStingHolding);
        RaiseIfChanged(nameof(StingHoldText), StingHoldText);
        RaiseIfChanged(nameof(IsDucked), IsDucked);
        RaiseIfChanged(nameof(DuckTip), DuckTip);
    }

    private void OnRuntimeChanged()
    {
        RefreshFlags();
        RefreshTiming();
        RaiseLive();
    }

    private void RaiseLive()
    {
        Raise(nameof(IsArmed));
        Raise(nameof(IsHold));
        Raise(nameof(IsBlackout));
        Raise(nameof(IsMusicPlaying));
        Raise(nameof(MusicTip));
        Raise(nameof(IsStingHolding));
        Raise(nameof(StingHoldText));
        Raise(nameof(IsDucked));
        Raise(nameof(DuckTip));
        Raise(nameof(ArmText));
        Raise(nameof(CanExit));
        Raise(nameof(GoText));
        Raise(nameof(IsConfirming));
        Raise(nameof(StandbyText));
        Raise(nameof(StandbyPreRollGood));
        Raise(nameof(StandbyPreRollWait));
        Raise(nameof(NextText));
        Raise(nameof(HasNext));
        Raise(nameof(HasStandbyPlan));
        Raise(nameof(HasValidationSummary));
        Raise(nameof(StandbyNotes));
        Raise(nameof(StandbyLiveNotes));
        Raise(nameof(Scratchpad));
        Raise(nameof(IsPadOpen));
        Raise(nameof(PadToggleText));
        Raise(nameof(StandbyProblem));
        Raise(nameof(StandbyIsBroken));
        Raise(nameof(StandbyReadyText));
        Raise(nameof(RunningText));
        Raise(nameof(NextAutoText));
        Raise(nameof(LiveLabel));
        Raise(nameof(ShowName));
        Raise(nameof(ValidationSummary));
    }

    private void ScheduleRefresh()
    {
        if (_closed) return;                                                // a publish after the close arms nothing: a running timer would root the desk
        _refresh.Stop();
        _refresh.Start();
    }

    private bool _closed;

    /// <summary>The window closed: a refresh still pending is dropped, and none is scheduled again (round 64).</summary>
    public void StopTimers()
    {
        _closed = true;
        _refresh.Stop();
    }

    /// <summary>
    /// Brings the rows to the caller's stack and re-validates it. The rows follow the cues in
    /// place: a cue still in the list keeps its row — its container, its selection, the caller's
    /// place in the list — takes its words afresh and raises what reads through; a cue gone goes;
    /// a new one comes in where it sits. Every publish used to clear the list and remake every row.
    /// </summary>
    public void Refresh()
    {
        _refresh.Stop();
        var stack = _s.CueStack.Stack;
        _report = CueValidator.Validate(_s.State, stack, _s.ValidationContext);
        var byCue = new Dictionary<RunCueConfig, RunRow>(ReferenceEqualityComparer.Instance);
        foreach (var row in Rows) byCue[row.Cue] = row;
        var wanted = new List<RunRow>(stack.Cues.Count);
        foreach (var cue in stack.Cues)
        {
            var summary = CueSummary.Describe(_s.State, cue);
            var problem = _report.ReasonFor(cue.Id) ?? "";
            if (byCue.TryGetValue(cue, out var row))
            {
                row.Summary = summary;
                row.Problem = problem;
                row.RaiseCue();
            }
            else
            {
                row = new RunRow(cue, summary, this) { Problem = problem };
            }
            wanted.Add(row);
        }
        ObservableSync.Sync(Rows, wanted);
        RefreshFlags();
        RefreshTiming();
        RaiseLive();
    }

    private void RefreshFlags()
    {
        var rt = _s.CueStack.Runtime;
        var standbyIndex = -1;
        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            row.IsStandby = row.Cue.Id == rt.StandbyCueId;
            row.IsLast = row.Cue.Id == rt.LastCueId;
            if (row.IsStandby) standbyIndex = i;
        }
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].IsNext = standbyIndex >= 0 && i > standbyIndex && Rows[i].Enabled && Rows.Skip(standbyIndex + 1).Take(i - standbyIndex - 1).All(r => !r.Enabled);
        }
    }
}
