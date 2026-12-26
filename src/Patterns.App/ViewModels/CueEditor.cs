using Patterns.Devices;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>A choice in a target picker: the id the model stores and the label the operator reads.</summary>
public sealed record PickItem(string Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Puts a picker's items where they should be — and leaves the picker completely alone when they
/// are already there.
///
/// This matters more than it looks. Clearing and refilling a collection that is a live
/// <c>ItemsSource</c> closes an open dropdown, drops the selection for a frame and takes the focus
/// with it. The Cues page revalidates after every snapshot the desk publishes, so a picker that
/// rebuilt itself each time was a picker an operator could not use at all: the list closed under
/// the pointer before they could click a row.
/// </summary>
internal static class PickList
{
    /// <summary>True when something actually moved — the only case a picker needs telling about.</summary>
    public static bool Fill(ObservableCollection<PickItem> into, IReadOnlyList<PickItem> wanted)
    {
        if (Same(into, wanted)) return false;
        into.Clear();
        foreach (var item in wanted) into.Add(item);
        return true;
    }

    private static bool Same(ObservableCollection<PickItem> into, IReadOnlyList<PickItem> wanted)
    {
        if (into.Count != wanted.Count) return false;
        for (var i = 0; i < wanted.Count; i++)
        {
            if (into[i] != wanted[i]) return false; // PickItem is a record: the id and the label
        }
        return true;
    }
}

/// <summary>One cue as the list shows it: the model row plus what validation says about it.</summary>
public sealed class CueRow : Observable
{
    private string _summary = "";
    private string _problem = "";
    private string _warning = "";
    private bool _isSelected;
    private bool _isCurrent;

    public CueRow(RunCueConfig cue)
    {
        Cue = cue;
        cue.PropertyChanged += OnCueChanged;
    }

    public RunCueConfig Cue { get; }

    public string Number => Cue.Number;
    public string Name => Cue.Name;
    public string Track => Cue.Track;
    public bool HasTrack => Cue.Track.Length > 0;

    public bool Enabled
    {
        get => Cue.Enabled;
        set => Cue.Enabled = value;
    }

    public bool Ready
    {
        get => Cue.Ready;
        set => Cue.Ready = value;
    }

    /// <summary>"Apply 'Walk-in' + Play audio".</summary>
    public string Summary { get => _summary; set => Set(ref _summary, value); }

    /// <summary>Why the cue cannot run (empty = it can). GO refuses a broken cue; the rest of the list runs.</summary>
    public string Problem { get => _problem; set { if (Set(ref _problem, value)) Raise(nameof(IsBroken)); } }

    public bool IsBroken => _problem.Length > 0;

    public string Warning { get => _warning; set { if (Set(ref _warning, value)) Raise(nameof(HasWarning)); } }

    public bool HasWarning => _warning.Length > 0;

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    /// <summary>The cue this list ran last (the clicker's place).</summary>
    public bool IsCurrent { get => _isCurrent; set => Set(ref _isCurrent, value); }

    private void OnCueChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(RunCueConfig.Number): Raise(nameof(Number)); break;
            case nameof(RunCueConfig.Name): Raise(nameof(Name)); break;
            case nameof(RunCueConfig.Track): Raise(nameof(Track)); Raise(nameof(HasTrack)); break;
            case nameof(RunCueConfig.Enabled): Raise(nameof(Enabled)); break;
            case nameof(RunCueConfig.Ready): Raise(nameof(Ready)); break;
        }
    }

    public void Detach() => Cue.PropertyChanged -= OnCueChanged;
}

/// <summary>One action of the selected cue, with the pickers the spec table says it needs.</summary>
public sealed class ActionRow : Observable
{
    private readonly CueEditor _editor;

    /// <summary>The Person picker's first row: the design shows the fields it carries.</summary>
    public static readonly PickItem AsDesigned = new("", "As designed — the fields the design carries");

    public ActionRow(CueEditor editor, CueActionConfig action)
    {
        _editor = editor;
        Action = action;
        TargetChoices = new ObservableCollection<PickItem>();
        PersonChoices = new ObservableCollection<PickItem>();
        RefreshChoices();
    }

    public CueActionConfig Action { get; }

    /// <summary>
    /// How long this step waits after the one above it. 0 — the default — means it goes with the
    /// GO, inside the cue's one edit and one publish, exactly as every step did before delays
    /// existed.
    /// </summary>
    public double Delay
    {
        get => Action.DelaySeconds;
        set
        {
            if (Math.Abs(Action.DelaySeconds - value) < 0.001) return;
            Action.DelaySeconds = value;
            Raise();
            _editor.OnTimingEdited();
        }
    }

    /// <summary>"+8 s" — how far into the cue this step runs; "" for one that goes with the GO.</summary>
    public string AtWords => CueSteps.AtWords(_editor.AtSecondsOf(Action));

    public bool IsDelayed => _editor.AtSecondsOf(Action) > 0;

    /// <summary>
    /// Where this step falls in the cue has moved — an edit to a wait above it. The step's own
    /// wait has not changed, and is deliberately not raised: the operator may be halfway through
    /// typing it, and re-pushing the model's number into the box under their hands would rewrite
    /// what they are typing.
    /// </summary>
    public void RefreshTiming()
    {
        Raise(nameof(AtWords));
        Raise(nameof(IsDelayed));
    }

    /// <summary>A reorder: the step took its new position's wait, so its own number changed too.</summary>
    public void RefreshWait()
    {
        Raise(nameof(Delay));
        RefreshTiming();
    }

    public IReadOnlyList<PickItem> KindChoices => CueEditor.KindChoices;

    public PickItem SelectedKind
    {
        get => KindChoices.FirstOrDefault(k => k.Id == Action.Kind.ToString())
               ?? new PickItem(Action.Kind.ToString(), ActionSpec.Label(Action.Kind));
        set
        {
            if (value is null || !Enum.TryParse<ShowActionKind>(value.Id, out var kind) || kind == Action.Kind) return;
            Action.Kind = kind;
            Action.Target = "";
            Action.Value = "";
            RefreshChoices();
            Raise(nameof(SelectedKind));
            Raise(nameof(HasTarget));
            Raise(nameof(HasValue));
            Raise(nameof(HasPersonValue));
            Raise(nameof(HasLookValue));
            Raise(nameof(HasTextValue));
            Raise(nameof(HasAddressValue));
            Raise(nameof(AddressValue));
            Raise(nameof(PickHint));
            Raise(nameof(TargetHint));
            Raise(nameof(ValueHint));
            Raise(nameof(SelectedTarget));
            Raise(nameof(SelectedPerson));
            Raise(nameof(Value));
            _editor.OnCueEdited();
        }
    }

    public ObservableCollection<PickItem> TargetChoices { get; }

    /// <summary>The library for a Person value: as designed first, then every entry in page order.</summary>
    public ObservableCollection<PickItem> PersonChoices { get; }

    public bool HasTarget => ActionSpec.For(Action.Kind).Target != TargetKind.None;

    public bool HasValue => ActionSpec.For(Action.Kind).Value != ValueKind.None;

    /// <summary>
    /// The value is picked from a library — a person from the lower-thirds library, or a look for a
    /// screen's own send — so it is a picker, not a text box.
    /// </summary>
    public bool HasPersonValue => ActionSpec.For(Action.Kind).Value is ValueKind.Person or ValueKind.Look;

    /// <summary>The value is a look: the picker lists the looks and has no "as designed" row.</summary>
    public bool HasLookValue => ActionSpec.For(Action.Kind).Value == ValueKind.Look;

    public bool HasTextValue => HasValue && !HasPersonValue && !HasAddressValue;

    /// <summary>Round 89: the value is a page's address (Web page — open an address): its own box, secured when it is left.</summary>
    public bool HasAddressValue => ActionSpec.For(Action.Kind).Value == ValueKind.Address;

    /// <summary>
    /// Round 89: the address a step opens, as the show holds it. Set once the box is left (never a keystroke at a time):
    /// a private address — a Stagewatch window's, one with a pass — is kept on this machine and the step holds
    /// kept://…, never the pass. The box then shows the held address.
    /// </summary>
    public string AddressValue
    {
        get => Action.Value;
        set
        {
            var held = _editor.SecureAddress(value ?? "");
            if (Action.Value == held)
            {
                Raise(nameof(AddressValue));      // the box shows what the step holds, not what was typed
                return;
            }
            Action.Value = held;
            Raise(nameof(AddressValue));
            Raise(nameof(Value));
            _editor.OnCueEdited();
        }
    }

    /// <summary>The picker's placeholder — what a blank value means depends on what is being picked.</summary>
    public string PickHint => HasLookValue ? "Which look…" : "Who… (blank = as designed)";

    public PickItem? SelectedPerson
    {
        get
        {
            if (Action.Value.Length == 0)
            {
                return HasLookValue ? null : PersonChoices.FirstOrDefault(p => p.Id.Length == 0) ?? AsDesigned;
            }
            return PersonChoices.FirstOrDefault(p => p.Id == Action.Value)
                   ?? PersonChoices.FirstOrDefault(p => string.Equals(p.Label, Action.Value, StringComparison.OrdinalIgnoreCase))
                   ?? new PickItem(Action.Value, HasLookValue ? $"{Action.Value} (not found)" : $"{Action.Value} (not in the library)");
        }
        set
        {
            if (value is null || value.Id == Action.Value) return;
            Action.Value = value.Id;
            Raise(nameof(SelectedPerson));
            Raise(nameof(Value));
            _editor.OnCueEdited();
        }
    }

    public string TargetHint => ActionSpec.For(Action.Kind).Target switch
    {
        TargetKind.Look => Action.Kind == ShowActionKind.ApplyLookToPreview ? "Which look… (into the preview)" : "Which look…",
        TargetKind.Stinger => "Which VOG or stinger…",
        TargetKind.Part => "Which playlist part…",
        TargetKind.Screen => "Which screen…",
        TargetKind.Stage => "Where on the preview… (PGM, a screen or a canvas)",
        TargetKind.Canvas => "Which canvas…",
        TargetKind.Stack => "Which list…",
        TargetKind.Music => "Which break music… (blank = resume)",
        TargetKind.LowerThird => "Which lower third…",
        TargetKind.Page => "Which page… (blank = the page on air)",
        TargetKind.Device => "Which device… (blank = the first)",
        TargetKind.Slot => Action.Kind == ShowActionKind.Announce ? "Which announcement… (blank = the words below)" : "Which advert…",
        TargetKind.Track => "Which track… (blank = play or resume the list)",
        TargetKind.Place => "Where… (blank = every screen)",
        TargetKind.AudioSource => "Which sound…",
        TargetKind.AudioDestination => "Which destination…",
        TargetKind.DeskPage => "Which page or rail… (Cues, Looks, Screens, SHOW, PLAN…)",
        TargetKind.Preset => "Which lower-thirds preset… (blank = plain)",
        TargetKind.Clip => "Which clip… (blank = the clip on air)",
        _ => "",
    };

    public string ValueHint => ActionSpec.For(Action.Kind).Value switch
    {
        ValueKind.Transition => "blank = show default · cut · fade in ms (e.g. 800)",
        ValueKind.Minutes => "minutes, e.g. 5",
        ValueKind.Text => Action.Kind switch
        {
            ShowActionKind.WebType => "the text typed into the field that has the page's focus",
            ShowActionKind.DeviceSend => "the device's words — a board: RELAY 1 · a projector: POWER ON, INPUT HDMI 1, SHUTTER ON · Disguise: PLAY, CUE 1.2, TRACK name · Pixera: TIMELINE Main PLAY · OSC: /cue/1/start · HTTP: GET /api/play",
            ShowActionKind.Announce => "the words on screen (when no announcement is chosen above)",
            _ => "the message text",
        },
        ValueKind.Percent => "percent, 0–125 (100 = as recorded)",
        ValueKind.Level => "percent, 0–100 (the Spotify device's own volume)",
        ValueKind.Person => "who: a library entry (blank = as designed)",
        ValueKind.Look => "which look's picture lands on that screen alone",
        ValueKind.WebKey => "an action — next · prev · first · last · present · exit · play · pause · mute · restart · black · white — or a key: ArrowRight · Space · k · Ctrl+Shift+F5",
        ValueKind.VideoTime => "a point in the video — 1:23 · 83 · 1m23s · 0 for the top — empty for the mark set (or where the player is now); off disarms",
        ValueKind.ClipPoint => "a point in the clip — 1:23 · 83 from the top, END or END 5 from its end",
        ValueKind.AudioRouteTo => "the destination — an output's name or its label, NDI <send>, computer — with AT <dB> for a level: Info HDMI AT -6",
        ValueKind.VogMode => "duck · replace · leave",
        ValueKind.Point => "x y in percent of the page, e.g. 50 50",
        ValueKind.Seconds => Action.Kind is ShowActionKind.FadeToBlack or ShowActionKind.FadeUp
            ? "seconds for the fade, e.g. 2 or 1.5 (blank = the show's transition time)"
            : Action.Kind is ShowActionKind.LowerThirdShowFor or ShowActionKind.LowerThirdHold
                ? "seconds on screen, e.g. 8 or 7.5 — or STAY (until hidden)"
                : "seconds before the end, e.g. 10 (blank = 10)",
        ValueKind.WeatherView => "now · day (the rest of today) · tomorrow",
        ValueKind.Switch => "on · off · toggle",
        ValueKind.Hours => "12 or 24",
        ValueKind.Role => "main · confidence · info · repeater",
        ValueKind.ClockTime => "a time of day, HH:mm (24-hour), e.g. 14:00",
        ValueKind.PatternKind => "Grid · ColorBars · Media · Particles · Fractal … (the Pattern page's kinds)",
        ValueKind.Address => "https://… or a local HTML file",
        _ => "",
    };

    public PickItem? SelectedTarget
    {
        get
        {
            // A fade with no place is every screen — the picker's first row, not an empty picker.
            if (Action.Target.Length == 0) return ActionSpec.For(Action.Kind).Target is TargetKind.Place or TargetKind.Clip ? TargetChoices.FirstOrDefault(t => t.Id.Length == 0) : null;
            // A reference by name (an older show, a hand-typed target) resolves like the validator resolves it.
            return TargetChoices.FirstOrDefault(t => t.Id == Action.Target)
                   ?? TargetChoices.FirstOrDefault(t => string.Equals(t.Label, Action.Target, StringComparison.OrdinalIgnoreCase))
                   ?? new PickItem(Action.Target, $"{Action.Target} (not found)");
        }
        set
        {
            if (value is null || value.Id == Action.Target) return;
            Action.Target = value.Id;
            Raise(nameof(SelectedTarget));
            _editor.OnCueEdited();
        }
    }

    public string Value
    {
        get => Action.Value;
        set
        {
            if (Action.Value == value) return;
            Action.Value = value;
            Raise(nameof(Value));
            _editor.OnCueEdited();
        }
    }

    /// <summary>
    /// The pickers this step's kind needs, from the live show. Built into a list first and only
    /// then put into the bound collections, and only when they differ — the desk revalidates after
    /// every publish, and a picker that empties and refills itself that often cannot be clicked.
    /// </summary>
    public void RefreshChoices()
    {
        var target = Action.Target;
        var targets = new List<PickItem>(_editor.ChoicesFor(ActionSpec.For(Action.Kind).Target));
        if (target.Length > 0 && targets.All(t => t.Id != target && !string.Equals(t.Label, target, StringComparison.OrdinalIgnoreCase)))
        {
            targets.Add(new PickItem(target, $"{target} (not found)"));
        }
        if (PickList.Fill(TargetChoices, targets)) Raise(nameof(SelectedTarget));

        var people = new List<PickItem>();
        if (HasPersonValue)
        {
            if (HasLookValue)
            {
                people.AddRange(_editor.ChoicesFor(TargetKind.Look));
            }
            else
            {
                people.Add(AsDesigned);
                people.AddRange(_editor.PeopleChoices());
            }
            var value = Action.Value;
            if (value.Length > 0 && people.All(p => p.Id != value && !string.Equals(p.Label, value, StringComparison.OrdinalIgnoreCase)))
            {
                people.Add(new PickItem(value, HasLookValue ? $"{value} (not found)" : _editor.PersonLabel(value)));
            }
        }
        if (PickList.Fill(PersonChoices, people)) Raise(nameof(SelectedPerson));
    }
}

/// <summary>
/// The Cues page: the caller's stack and the speaker's clicker list, edited in place, validated
/// as you build (debounced), each cue with its readable summary and its Broken reason.
/// </summary>
public sealed class CueEditor : Observable
{
    public static readonly IReadOnlyList<PickItem> KindChoices =
        ActionSpec.CueKinds.Select(k => new PickItem(k.ToString(), ActionSpec.Label(k))).ToList();

    private readonly IRunHost _s;
    private readonly Action<string> _status;
    private readonly DispatcherTimer _revalidate;
    private CueStackConfig? _selectedStack;
    private RunCueConfig? _selectedCue;
    private CueValidationReport? _report;
    private string _validationSummary = "";
    private string _stackNotesText = "";
    private ObservableCollection<CueActionConfig>? _watchedActions;

    /// <summary>Round 89: a step's address as the show holds it — a private one kept on this machine (kept://…), never its pass.</summary>
    internal string SecureAddress(string address) => _s.WebPasses.Secure(address);

    public CueEditor(IRunHost services, Action<string> status)
    {
        _s = services;
        _status = status;
        _revalidate = global::Patterns.App.Services.DeskTimers.Make(TimeSpan.FromMilliseconds(300));
        _revalidate.Tick += (_, _) =>
        {
            _revalidate.Stop();
            Refresh();
        };

        AddCueCommand = new RelayCommand(() => AddCue());
        RemoveCueCommand = new RelayCommand<CueRow>(row => { if (row is not null) RemoveCue(row.Cue); });
        RemoveSelectedCommand = new RelayCommand(() => { if (SelectedCue is not null) RemoveCue(SelectedCue); });
        MoveCueUpCommand = new RelayCommand(() => MoveCue(-1));
        MoveCueDownCommand = new RelayCommand(() => MoveCue(+1));
        RenumberCommand = new RelayCommand(() =>
        {
            if (SelectedStack is null) return;
            _s.BulkEdit(() => CueNumber.Renumber(SelectedStack.Cues));
            Refresh();
            _status($"{SelectedStack.Name} renumbered.");
        });
        SelectCueCommand = new RelayCommand<CueRow>(row => { if (row is not null) SelectedCue = row.Cue; });
        FireCueCommand = new RelayCommand<CueRow>(row =>
        {
            if (row is null) return;
            _s.Actions.FireCue(row.Cue, ActionOrigin.Desk);
            Refresh();
        });
        FireSelectedCommand = new RelayCommand(() =>
        {
            if (SelectedCue is null) return;
            _s.Actions.FireCue(SelectedCue, ActionOrigin.Desk);
            Refresh();
        });
        AddActionCommand = new RelayCommand(() =>
        {
            if (SelectedCue is null) return;
            SelectedCue.Actions.Add(new CueActionConfig { Kind = ShowActionKind.ApplyLook });
            OnCueEdited();
        });
        RemoveActionCommand = new RelayCommand<ActionRow>(row =>
        {
            if (row is null || SelectedCue is null) return;
            SelectedCue.Actions.Remove(row.Action);
            OnCueEdited();
        });
        MoveActionUpCommand = new RelayCommand<ActionRow>(row => MoveAction(row, -1));
        MoveActionDownCommand = new RelayCommand<ActionRow>(row => MoveAction(row, +1));
        QuickActionCommand = new RelayCommand<string>(name =>
        {
            if (SelectedCue is null || name is null || !Enum.TryParse<ShowActionKind>(name, out var kind)) return;
            SelectedCue.Actions.Add(new CueActionConfig { Kind = kind });
            OnCueEdited();
            var needsTarget = ActionSpec.For(kind).Target is not (TargetKind.None or TargetKind.Page or TargetKind.Device or TargetKind.Place or TargetKind.Clip) && kind != ShowActionKind.Announce;
            _status($"{SelectedCue.Number}: {ActionSpec.Label(kind)} added{(needsTarget ? " — pick its target below" : "")}.");
        });

        _s.SnapshotPublished += ScheduleRevalidate; // any edit anywhere can change what resolves
        _s.Cues.Changed += RefreshMarkers;
        OnShowLoaded();
    }

    public ObservableCollection<CueStackConfig> Stacks => _s.State.Stacks;

    public ObservableCollection<CueRow> Rows { get; } = new();

    public ObservableCollection<ActionRow> ActionRows { get; } = new();

    public CueStackConfig? SelectedStack
    {
        get => _selectedStack;
        set
        {
            if (value is null || ReferenceEquals(_selectedStack, value)) return;
            _selectedStack = value;
            Raise(nameof(SelectedStack));
            Raise(nameof(IsClickerSelected));
            Raise(nameof(LoopAtEnd));
            Raise(nameof(SuspendAutomation));
            SelectedCue = value.Cues.FirstOrDefault();
            Refresh();
        }
    }

    public bool IsClickerSelected => _selectedStack?.IsClicker == true;

    public bool LoopAtEnd
    {
        get => _selectedStack?.LoopAtEnd ?? false;
        set
        {
            if (_selectedStack is null) return;
            _selectedStack.LoopAtEnd = value;
            Raise(nameof(LoopAtEnd));
        }
    }

    public bool SuspendAutomation
    {
        get => _selectedStack?.SuspendAutomationWhileArmed ?? true;
        set
        {
            if (_selectedStack is null) return;
            _selectedStack.SuspendAutomationWhileArmed = value;
            Raise(nameof(SuspendAutomation));
        }
    }

    public RunCueConfig? SelectedCue
    {
        get => _selectedCue;
        set
        {
            if (ReferenceEquals(_selectedCue, value)) return;
            _selectedCue = value;
            WatchActions(value?.Actions);
            RebuildActionRows();
            Raise(nameof(SelectedCue));
            Raise(nameof(HasSelection));
            RaisePlan();
            RefreshMarkers();
        }
    }

    public bool HasSelection => _selectedCue is not null;

    // ---- the running order: the selected cue's plan --------------------------------------

    public static readonly IReadOnlyList<PickItem> MarkChoices = new[]
    {
        new PickItem(nameof(CueMark.None), "—"),
        new PickItem(nameof(CueMark.Break), "Break"),
        new PickItem(nameof(CueMark.Lunch), "Lunch"),
        new PickItem(nameof(CueMark.End), "End of the day"),
    };

    public IReadOnlyList<PickItem> Marks => MarkChoices;

    /// <summary>"10:35" — the planned start; blank clears it; a time in any usual spelling is tidied, anything else is kept and flagged.</summary>
    public string SelectedStartText
    {
        get => _selectedCue?.PlannedStart ?? "";
        set
        {
            if (_selectedCue is null) return;
            var text = (value ?? "").Trim();
            _selectedCue.PlannedStart = text.Length > 0 && CueTiming.ParseClock(text) is { } at ? CueTiming.FormatClock(at) : text;
            Raise(nameof(SelectedStartText));
            OnCueEdited();
        }
    }

    /// <summary>"12:00" — the planned length; blank clears it.</summary>
    public string SelectedDurationText
    {
        get => _selectedCue?.PlannedSeconds is { } p ? CueTiming.FormatDuration(p) : "";
        set
        {
            if (_selectedCue is null) return;
            var text = (value ?? "").Trim();
            if (text.Length == 0)
            {
                _selectedCue.PlannedSeconds = null;
            }
            else if (CueTiming.ParseDuration(text) is { } seconds)
            {
                _selectedCue.PlannedSeconds = seconds;
            }
            else
            {
                _status($"'{text}' is not a length — use mm:ss, 5 min or 90 s.");
                Raise(nameof(SelectedDurationText));
                return;
            }
            Raise(nameof(SelectedDurationText));
            OnCueEdited();
        }
    }

    /// <summary>Blank = the caller presses GO; "0" = the next cue fires at once; "5 s" or "1:30" = after that long.</summary>
    public string SelectedFollowText
    {
        get => _selectedCue?.FollowSeconds is { } f ? (f == 0 ? "0" : CueTiming.FormatDuration(f)) : "";
        set
        {
            if (_selectedCue is null) return;
            var text = (value ?? "").Trim();
            if (text.Length == 0)
            {
                _selectedCue.FollowSeconds = null;
            }
            else if (CueTiming.ParseDuration(text) is { } seconds)
            {
                _selectedCue.FollowSeconds = seconds;
            }
            else
            {
                _status($"'{text}' is not a delay — blank, 0, 5 s or 1:30.");
                Raise(nameof(SelectedFollowText));
                return;
            }
            Raise(nameof(SelectedFollowText));
            OnCueEdited();
        }
    }

    public PickItem SelectedMark
    {
        get => MarkChoices.First(m => m.Id == (_selectedCue?.Mark ?? CueMark.None).ToString());
        set
        {
            if (value is null || _selectedCue is null || !Enum.TryParse<CueMark>(value.Id, out var mark) || mark == _selectedCue.Mark) return;
            _selectedCue.Mark = mark;
            Raise(nameof(SelectedMark));
            OnCueEdited();
        }
    }

    // ---- quick: a look or an action in one pick ----------------------------------------------

    /// <summary>
    /// The looks the Quick row offers, as one collection kept level with the show rather than a
    /// fresh list on every read: the picker is only told when the looks themselves change.
    /// </summary>
    public ObservableCollection<PickItem> QuickLooks { get; } = new();

    /// <summary>The selected cue's look — its first Apply look action; picking one sets it, or adds it ahead of the other actions.</summary>
    public PickItem? QuickLook
    {
        get
        {
            var a = _selectedCue?.Actions.FirstOrDefault(x => x.Kind == ShowActionKind.ApplyLook);
            if (a is null) return null;
            return QuickLooks.FirstOrDefault(l => l.Id == a.Target) ?? new PickItem(a.Target, $"{a.Target} (not found)");
        }
        set
        {
            if (value is null || _selectedCue is null) return;
            SetLook(_selectedCue, value.Id);
            Raise(nameof(QuickLook));
            OnCueEdited();
            _status($"{_selectedCue.Number} applies '{value.Label}'.");
        }
    }

    /// <summary>Gives a cue a look: its first Apply look action retargeted, else one added ahead of the rest.</summary>
    public static void SetLook(RunCueConfig cue, string lookId)
    {
        var existing = cue.Actions.FirstOrDefault(a => a.Kind == ShowActionKind.ApplyLook);
        if (existing is not null) existing.Target = lookId;
        else cue.Actions.Insert(0, new CueActionConfig { Kind = ShowActionKind.ApplyLook, Target = lookId });
    }

    private void RaisePlan()
    {
        Raise(nameof(SelectedStartText));
        Raise(nameof(SelectedDurationText));
        Raise(nameof(SelectedFollowText));
        Raise(nameof(SelectedMark));
        Raise(nameof(QuickLook));
        Raise(nameof(CueShapeWords));
    }

    // ---- a running order in and out ------------------------------------------------------------

    private string _lastImportReport = "";

    /// <summary>What the last import made of its sheet, with the notes an operator should read.</summary>
    public string LastImportReport { get => _lastImportReport; private set => Set(ref _lastImportReport, value); }

    /// <summary>
    /// A sheet's rows into the selected list — replacing it, or appended after its last cue with
    /// the numbering continued. A replaced caller's stack loses its place (standby, last cue, a
    /// pending follow): the old cues are gone. Returns the report (first line = the summary).
    /// </summary>
    public string ImportRows(TableData table, bool append)
    {
        var stack = SelectedStack ?? CueStacks.Caller(_s.State);
        var previous = append && stack.Cues.Count > 0 ? stack.Cues[^1].Number : null;
        var result = CueSheet.Import(table, _s.State, previous);
        var lines = new List<string>();
        if (result.Cues.Count == 0)
        {
            lines.Add("Nothing imported — " + (result.Notes.Count > 0 ? result.Notes[0] : "the sheet has no rows under its header."));
            lines.AddRange(result.Notes.Skip(1));
            LastImportReport = string.Join("\n", lines);
            return LastImportReport;
        }
        _s.BulkEdit(() =>
        {
            if (!append) stack.Cues.Clear();
            foreach (var cue in result.Cues) stack.Cues.Add(cue);
            _s.WebPasses.SecureShow(_s.State);   // round 89: a sheet's page addresses land as the show holds them — a pass kept on this machine
        });
        if (!append)
        {
            var rt = _s.Cues.For(stack);
            rt.StandbyCueId = null;
            rt.LastCueId = null;
            rt.CurrentIndex = -1;
            rt.FollowDueUtc = null;
            rt.FollowCueId = null;
        }
        SelectedCue = result.Cues[0];
        Refresh();
        lines.Add($"{(append ? "Appended" : "Imported")} {result.Summary} into {stack.Name}.");
        lines.AddRange(result.Notes);
        LastImportReport = string.Join("\n", lines);
        return LastImportReport;
    }

    /// <summary>The selected list as a sheet.</summary>
    public string ExportCsv() => CueSheet.Export(_s.State, SelectedStack ?? CueStacks.Caller(_s.State));

    /// <summary>"All 12 cues can run." or "2 of 12 cues are broken."</summary>
    public string ValidationSummary { get => _validationSummary; private set => Set(ref _validationSummary, value); }

    public string StackNotesText { get => _stackNotesText; private set { if (Set(ref _stackNotesText, value)) Raise(nameof(HasStackNotes)); } }

    public bool HasStackNotes => _stackNotesText.Length > 0;

    public CueValidationReport? Report => _report;

    public RelayCommand AddCueCommand { get; }
    public RelayCommand<CueRow> RemoveCueCommand { get; }
    public RelayCommand RemoveSelectedCommand { get; }
    public RelayCommand MoveCueUpCommand { get; }
    public RelayCommand MoveCueDownCommand { get; }
    public RelayCommand RenumberCommand { get; }
    public RelayCommand<CueRow> SelectCueCommand { get; }
    public RelayCommand<CueRow> FireCueCommand { get; }
    public RelayCommand FireSelectedCommand { get; }
    public RelayCommand AddActionCommand { get; }
    public RelayCommand<ActionRow> RemoveActionCommand { get; }
    public RelayCommand<ActionRow> MoveActionUpCommand { get; }
    public RelayCommand<ActionRow> MoveActionDownCommand { get; }
    public RelayCommand<string> QuickActionCommand { get; }

    /// <summary>A show was loaded (or the app booted): both lists exist; start on the caller's stack.</summary>
    public void OnShowLoaded()
    {
        CueStacks.Caller(_s.State);
        CueStacks.Clicker(_s.State);
        _selectedStack = null;
        Raise(nameof(Stacks));
        SelectedStack = CueStacks.Caller(_s.State);
    }

    /// <summary>Adds a cue after the selected one (numbered to fit) and selects it.</summary>
    public RunCueConfig AddCue()
    {
        var stack = SelectedStack ?? CueStacks.Caller(_s.State);
        var index = SelectedCue is null ? stack.Cues.Count : stack.Cues.IndexOf(SelectedCue) + 1;
        if (index < 0) index = stack.Cues.Count;
        var previous = index > 0 ? stack.Cues[index - 1].Number : null;
        var next = index < stack.Cues.Count ? stack.Cues[index].Number : null;
        var cue = new RunCueConfig { Number = CueNumber.Between(previous, next) };
        stack.Cues.Insert(index, cue);
        SelectedCue = cue;
        Refresh();
        return cue;
    }

    public void RemoveCue(RunCueConfig cue)
    {
        var stack = SelectedStack;
        if (stack is null) return;
        var index = stack.Cues.IndexOf(cue);
        if (index < 0) return;
        stack.Cues.RemoveAt(index);
        if (ReferenceEquals(SelectedCue, cue))
        {
            SelectedCue = stack.Cues.Count == 0 ? null : stack.Cues[Math.Min(index, stack.Cues.Count - 1)];
        }
        Refresh();
    }

    public void MoveCue(int delta)
    {
        var stack = SelectedStack;
        if (stack is null || SelectedCue is null) return;
        var index = stack.Cues.IndexOf(SelectedCue);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= stack.Cues.Count) return;
        stack.Cues.Move(index, target);
        Refresh();
    }

    private void MoveAction(ActionRow? row, int delta)
    {
        if (row is null || SelectedCue is null) return;
        MoveActionTo(row, SelectedCue.Actions.IndexOf(row.Action) + delta);
    }

    /// <summary>
    /// Moves a step to a place in the running order and leaves the cue's timing where it was: the
    /// waits stay with the positions, so a cue an operator shaped keeps its shape and only the
    /// content moves. Carrying the wait with the step would leave a list whose order is not the
    /// order it runs in — which is the one thing "ACTIONS (RUN IN ORDER)" promises.
    ///
    /// The rows move rather than being rebuilt, so a drag keeps hold of the row it is dragging.
    /// </summary>
    public void MoveActionTo(ActionRow? row, int to)
    {
        if (row is null || SelectedCue is null) return;
        var actions = SelectedCue.Actions;
        var from = actions.IndexOf(row.Action);
        if (from < 0 || to < 0 || to >= actions.Count || from == to) return;
        if (!CueSteps.Move(actions, from, to)) return;
        var rowAt = ActionRows.IndexOf(row);
        if (rowAt >= 0 && to < ActionRows.Count) ActionRows.Move(rowAt, to);
        foreach (var r in ActionRows) r.RefreshWait(); // the waits stayed with the positions
        ScheduleRevalidate();
        RaisePlan();
    }

    /// <summary>What a cue's own word for a person reads as beside the library: whom it shows, or that it shows nobody.</summary>
    public string PersonLabel(string word)
        => _s.State.LowerThirds.FindEntry(word) is { } who ? $"{LostPerson.Read(word)} — shows {_s.State.LowerThirds.Called(who)}" : $"{LostPerson.Read(word)} (not in the library)";

    /// <summary>The lower-thirds library for a Person value, in page order: the id, the name and what the row says.</summary>
    public IEnumerable<PickItem> PeopleChoices()
        => _s.State.LowerThirds.Entries.Select(e => new PickItem(e.Id, e.Summary.Length > 0 ? $"{e.Name} — {e.Summary}" : e.Name));

    /// <summary>The pickers for one target kind, from the live show.</summary>
    public IEnumerable<PickItem> ChoicesFor(TargetKind kind)
    {
        var state = _s.State;
        switch (kind)
        {
            case TargetKind.Look:
                return state.LooksAndCues.Looks.Select(l => new PickItem(l.Id, l.Name));
            case TargetKind.Stinger:
                // Everything, in library order and kind-labelled: a cue written before the split still finds its item.
                return state.Stingers.Items.Select(s => new PickItem(s.Id, $"{s.KindLabel} · {s.DisplayName}"));
            case TargetKind.Part:
            {
                var names = new List<string>();
                foreach (var section in state.Pattern.Media.Playlist.Sections) names.Add(section.Name);
                foreach (var a in state.Independent)
                {
                    foreach (var section in a.Pattern.Media.Playlist.Sections) names.Add(section.Name);
                }
                return names.Distinct(StringComparer.OrdinalIgnoreCase).Select(n => new PickItem(n, n));
            }
            case TargetKind.Screen:
            {
                var known = _s.Screens;
                return Rig.OrderedLivePlacements(state, known)
                    .Select((x, i) => new PickItem(x.Placement.ScreenId, $"{i + 1} · {Rig.LabelFor(x.Placement, x.Info)}"));
            }
            case TargetKind.Stage:
            {
                // The programme first — the tile most often staged on — then every screen and canvas.
                var items = new List<PickItem> { new("PGM", "PGM · the programme") };
                items.AddRange(ChoicesFor(TargetKind.Screen));
                items.AddRange(ChoicesFor(TargetKind.Canvas));
                return items;
            }
            case TargetKind.Canvas:
            {
                var groups = Rig.CanvasGroups(state, _s.Screens);
                var items = new List<PickItem>();
                for (var i = 0; i < groups.Count; i++)
                {
                    var key = CanvasNameConfig.KeyFor(groups[i].Select(m => m.ScreenId));
                    var letter = ((char)('A' + i)).ToString();
                    var name = state.Output.CanvasNames.FirstOrDefault(c => c.MemberKey == key)?.Name;
                    items.Add(new PickItem(key, $"{letter} · {(string.IsNullOrWhiteSpace(name) ? $"Canvas {letter}" : name)}"));
                }
                return items;
            }
            case TargetKind.Stack:
                return state.Stacks.Select(s => new PickItem(s.Id, s.Name));
            case TargetKind.Music:
                return state.Spotify.Items.Select(m => new PickItem(m.Id, m.DisplayName));
            case TargetKind.Track:
                // A cue names a row by its id, so a rename or a re-order never breaks it; the folders' files are reached by number on the wire.
                return state.AudioPlayer.Items.Where(t => t.Path.Length > 0).Select((t, i) => new PickItem(t.Id, $"{i + 1} · {t.DisplayName}"));
            case TargetKind.LowerThird:
                return state.LowerThirds.Designs.Select(d => new PickItem(d.Id, d.Name));
            case TargetKind.Device:
                // A cue names a device by its name, so a sheet reads "Arduino: RELAY 1" and survives a re-add.
                return state.Interactive.Devices.Select(d => new PickItem(d.Name, $"{d.Name} · {DeviceAddress.Describe(d)}"));
            case TargetKind.Slot:
                // Announcements and adverts of the Install page, by name — never a programme (the clock owns those).
                return state.Install.Slots.Where(s => s.Kind != SlotKind.Programme)
                    .Select(s => new PickItem(s.Name, $"{(s.Kind == SlotKind.Advert ? "ADVERT" : "ANNOUNCEMENT")} · {s.Name} — {Schedule.DetailOf(s)}"));
            case TargetKind.Place:
            {
                // Where a fade lands: every screen, the desk's focus and ticks, then every screen and group of the rig by the words the wire takes.
                var items = new List<PickItem>
                {
                    new("", "Every screen (the blackout, faded)"),
                    new(FadeScope.Focused.Words, "The focused wall tile"),
                    new(FadeScope.Ticked.Words, "The ticked wall tiles"),
                    new(FadeScope.Groups.Words, "The ticked tiles' groups (main, confidence, info)"),
                    new(FadeScope.GroupOf(ScreenRole.Main).Words, "The main screens"),
                    new(FadeScope.GroupOf(ScreenRole.Confidence).Words, "The confidence screens"),
                    new(FadeScope.GroupOf(ScreenRole.Info).Words, "The info screens"),
                    new(FadeScope.Canvases.Words, "The ticked joined canvases"),
                };
                var known = _s.Screens;
                var groups = Rig.CanvasGroups(state, known);
                for (var i = 0; i < groups.Count; i++)
                {
                    var key = CanvasNameConfig.KeyFor(groups[i].Select(m => m.ScreenId));
                    var letter = ((char)('A' + i)).ToString();
                    var name = state.Output.CanvasNames.FirstOrDefault(c => c.MemberKey == key)?.Name;
                    items.Add(new PickItem($"CANVAS {letter}", $"Canvas {letter} · {(string.IsNullOrWhiteSpace(name) ? $"Canvas {letter}" : name)}"));   // round 81: a joined canvas is a canvas, never a group
                }
                var n = 0;
                foreach (var (placement, info) in Rig.OrderedLivePlacements(state, known))
                {
                    n++;
                    items.Add(new PickItem($"SCREEN {n}", $"Screen {n} · {Rig.LabelFor(placement, info)}"));
                }
                return items;
            }
            case TargetKind.AudioSource:
                return AudioRouting.Sources(state).Select(src => new PickItem(src.Id, src.Label));
            case TargetKind.AudioDestination:
                // The show's own rows first, then what this machine has: a cue names a destination by its key, its label reads the same on the wire.
                return AudioRouting.Destinations(state, _s.OutputDeviceNames)
                    .Select(d => new PickItem(d.Key, d.Configured ? d.Label : $"{d.Label} (not routed yet)"));
            case TargetKind.Clip:
            {
                // The clip on air first — what a clip verb means with no key — then the Library's clips by the key STATE videos[] gives each once it is mounted.
                var items = new List<PickItem> { new("", "The clip on air") };
                items.AddRange(state.MediaLibrary.Where(m => m.IsVideo && m.Path.Length > 0)
                    .Select(m => new PickItem(Patterns.Core.Media.InputKeys.Video(m.Path), m.Name.Length > 0 ? $"{m.Name} · {VideoClock.NameOfKey(m.Path)}" : VideoClock.NameOfKey(m.Path))));
                return items;
            }
            case TargetKind.Page:
            {
                // The pages the show has now, then the remembered ones: a cue names a page by its address (its nickname or a word of it reads the same).
                var items = new List<PickItem>();
                foreach (var (key, url) in WebPresets.PagesIn(state))
                {
                    var nickname = state.InputLabel(key, "");
                    items.Add(new PickItem(url, nickname.Length > 0 ? $"{nickname} · {WebAddress.ShortName(url)}" : $"{WebAddress.ShortName(url)} · {url}"));
                }
                foreach (var saved in state.Web.SavedUrls)
                {
                    var url = WebAddress.Normalize(saved);
                    if (url.Length > 0 && items.All(i => i.Id != url)) items.Add(new PickItem(url, $"{WebAddress.ShortName(url)} · {url}"));
                }
                return items;
            }
            default:
                return Array.Empty<PickItem>();
        }
    }

    /// <summary>
    /// An action or field changed: the rows re-read what depends on it and the checks run soon
    /// (debounced). In place, never a rebuild: the rows are the cue's own steps, one each, and
    /// rebuilding them tore the TextBox the operator was typing a value into out from under the
    /// hand on every keystroke — one character per click. The row that changed has already raised
    /// its own properties; what the others share is their timing and their choices.
    /// </summary>
    public void OnCueEdited()
    {
        SyncActionRows();
        foreach (var row in ActionRows)
        {
            row.RefreshChoices();
            row.RefreshTiming();
        }
        ScheduleRevalidate();
    }

    /// <summary>
    /// The rows brought level with the cue's steps: a step added gets a row at its place, a step
    /// removed loses its row, a step moved takes its row with it — and every row whose step is still
    /// there is the same object, so the box the operator is typing into stays under the hand.
    /// </summary>
    private void SyncActionRows()
    {
        if (SelectedCue is null)
        {
            ActionRows.Clear();
            return;
        }
        var actions = SelectedCue.Actions;
        for (var i = ActionRows.Count - 1; i >= 0; i--)
        {
            if (!actions.Contains(ActionRows[i].Action)) ActionRows.RemoveAt(i);
        }
        for (var i = 0; i < actions.Count; i++)
        {
            var at = -1;
            for (var j = 0; j < ActionRows.Count; j++)
            {
                if (ReferenceEquals(ActionRows[j].Action, actions[i]))
                {
                    at = j;
                    break;
                }
            }
            if (at < 0) ActionRows.Insert(i, new ActionRow(this, actions[i]));
            else if (at != i) ActionRows.Move(at, i);
        }
    }

    /// <summary>A wait changed: every row below it now runs at a different second.</summary>
    public void OnTimingEdited()
    {
        foreach (var row in ActionRows) row.RefreshTiming();
        ScheduleRevalidate();
        RaisePlan();
    }

    /// <summary>How far into the selected cue one of its steps runs — the sum of the waits above it and its own.</summary>
    public double AtSecondsOf(CueActionConfig action)
    {
        if (SelectedCue is null) return 0;
        var at = 0.0;
        foreach (var a in SelectedCue.Actions)
        {
            at += Math.Max(0, a.DelaySeconds);
            if (ReferenceEquals(a, action)) return at;
        }
        return 0;
    }

    /// <summary>"over 8 s" under the ACTIONS list, or "" when every step goes with the GO.</summary>
    public string CueShapeWords
    {
        get
        {
            if (SelectedCue is null) return "";
            var tail = CueSteps.TailSeconds(SelectedCue.Actions);
            return tail <= 0
                ? "Every step goes with the GO — one edit, one change on the screens."
                : $"This cue runs over {CueSteps.AtWords(tail).TrimStart('+')}. The next GO on this list drops whatever is still to come, and so does STOP ALL.";
        }
    }

    /// <summary>Something the checks read has moved without an edit to the show: they run again shortly, as after an edit.</summary>
    public void Recheck() => ScheduleRevalidate();

    private void ScheduleRevalidate()
    {
        if (_closed) return;                                                // a change after the close arms nothing: a running timer would root the desk
        _revalidate.Stop();
        _revalidate.Start();
    }

    private bool _closed;

    /// <summary>The window closed: a revalidation still pending is dropped, and none is scheduled again (round 64).</summary>
    public void StopTimers()
    {
        _closed = true;
        _revalidate.Stop();
    }

    /// <summary>How many of the devices' lines are named before the rest are counted.</summary>
    private const int DeviceNotesNamed = 3;

    private static IEnumerable<string> DeviceNotes(List<string> notes)
        => notes.Take(DeviceNotesNamed).Select(n => "Device " + n).Concat(notes.Count > DeviceNotesNamed ? [$"{notes.Count - DeviceNotesNamed} more devices' lines name nobody."] : []);

    /// <summary>Brings the rows level with the list and runs the validator now.</summary>
    public void Refresh()
    {
        _revalidate.Stop();
        var stack = SelectedStack;
        if (stack is null)
        {
            foreach (var row in Rows) row.Detach();
            Rows.Clear();
            _report = null;
            ValidationSummary = "";
            StackNotesText = "";
            return;
        }
        _report = CueValidator.Validate(_s.State, stack, _s.ValidationContext);
        SyncRows(stack);
        var total = stack.Cues.Count;
        var broken = _report.BrokenCount;
        ValidationSummary = total == 0
            ? "No cues yet — add one."
            : broken == 0
                ? $"All {total} cue{(total == 1 ? "" : "s")} can run."
                : $"{broken} of {total} cue{(total == 1 ? "" : "s")} broken — the rest still run.";
        StackNotesText = string.Join("  ", _report.StackNotes.Concat(DeviceNotes(_report.DeviceNotes)));
        RefreshMarkers();
        foreach (var row in ActionRows) row.RefreshChoices();
        if (PickList.Fill(QuickLooks, _s.State.LooksAndCues.Looks.Select(l => new PickItem(l.Id, l.Name)).ToList()))
        {
            Raise(nameof(QuickLook));
        }
        RaisePlan();
    }

    /// <summary>
    /// The rows follow the list rather than being rebuilt from it: a row is found by the cue it is
    /// for and updated in place, and only a cue that has actually appeared, gone or moved touches
    /// the collection at all.
    ///
    /// This runs after every snapshot the desk publishes. Rebuilding it each time threw away every
    /// container the page had laid out, which the operator sees as the row under the pointer
    /// flashing once a second — and, worse, as a settings column whose pickers close and whose text
    /// boxes lose what is being typed into them. A list that has not changed now costs nothing but
    /// the reads.
    /// </summary>
    private void SyncRows(CueStackConfig stack)
    {
        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (stack.Cues.Contains(Rows[i].Cue)) continue;
            Rows[i].Detach();
            Rows.RemoveAt(i);
        }
        for (var i = 0; i < stack.Cues.Count; i++)
        {
            var cue = stack.Cues[i];
            var at = RowOf(cue);
            if (at < 0) Rows.Insert(i, new CueRow(cue));
            else if (at != i) Rows.Move(at, i);
            var row = Rows[i];
            row.Summary = CueSummary.Describe(_s.State, cue);
            row.Problem = _report!.ReasonFor(cue.Id) ?? "";
            row.Warning = _report.SoftFor(cue.Id);
        }
    }

    private int RowOf(RunCueConfig cue)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (ReferenceEquals(Rows[i].Cue, cue)) return i;
        }
        return -1;
    }

    private void RefreshMarkers()
    {
        var stack = SelectedStack;
        var current = stack is null ? -1 : _s.Cues.For(stack).CurrentIndex;
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].IsSelected = ReferenceEquals(Rows[i].Cue, SelectedCue);
            Rows[i].IsCurrent = i == current;
        }
    }

    private void RebuildActionRows()
    {
        ActionRows.Clear();
        if (SelectedCue is null) return;
        foreach (var a in SelectedCue.Actions) ActionRows.Add(new ActionRow(this, a));
    }

    private void WatchActions(ObservableCollection<CueActionConfig>? actions)
    {
        if (_watchedActions is not null) _watchedActions.CollectionChanged -= OnActionsChanged;
        _watchedActions = actions;
        if (_watchedActions is not null) _watchedActions.CollectionChanged += OnActionsChanged;
    }

    private void OnActionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleRevalidate();
}
