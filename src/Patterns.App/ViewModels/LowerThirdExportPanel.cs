using System.Collections.ObjectModel;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>One person of a finished set and the folder their pictures are in.</summary>
public sealed record ExportedPerson(string Label, string Folder);

/// <summary>
/// The Lower thirds page's export: what is asked for, what it comes to, what stands against it, how far it is and where it
/// went. It decides nothing of an export: the plan and its words are <see cref="ExportPlan"/>'s, and START, CANCEL and the
/// wait for the show are <see cref="LowerThirdExportService"/>'s. The plan on the page is always of what the page asks for:
/// from a change until the next plan there is none, and START is off.
/// </summary>
public sealed class LowerThirdExportPanel : Observable
{
    /// <summary>How long the page is left alone before a plan is made of it.</summary>
    public static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(120);

    /// <summary>What the hold box starts at for a design that stays until hidden, in seconds.</summary>
    public const string DefaultHold = "5";

    /// <summary>The findings listed; past them a line says how many more.</summary>
    public const int MostFindings = 12;

    internal const string Working = "Working it out…";

    private static readonly string[] Sections = { nameof(ShowState.LowerThirds), nameof(ShowState.Brand) };
    private static readonly char[] BetweenSizes = { ',', ';', ' ' };

    private readonly MainViewModel _vm;
    private readonly AppServices _services;
    private readonly LowerThirdExportService _exports;
    private readonly DispatcherTimer _timer;
    private bool _isOpen;
    private int _opened;
    private string _person = "";
    private string _sizes = "1920x1080";
    private ExportRate _rate = ExportRate.Default;
    private bool _still;
    private string _hold = DefaultHold;
    private string _name = "";
    private string _folder;
    private string _trouble = "";
    private bool _busy;
    private IReadOnlyList<ExportedPerson> _people = Array.Empty<ExportedPerson>();

    public LowerThirdExportPanel(MainViewModel vm, AppServices services)
    {
        _vm = vm;
        _services = services;
        _exports = services.Exports;
        _folder = Path.Combine(services.Store.BaseDirectory, "exports");
        _timer = DeskTimers.Make(Settling);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (IsOpen && Request(out _trouble) is { } request) _exports.Ask(request);
            Tell();
        };
        ToggleCommand = new RelayCommand(() =>
        {
            if (IsOpen) Close();
            else Open(null, null);
        });
        StartCommand = new RelayCommand(Start, () => CanStart);
        CancelCommand = new RelayCommand(_exports.Cancel);
        BrowseCommand = new RelayCommand(() => _ = BrowseAsync());
        OpenFolderCommand = new RelayCommand(() => _vm.OpenFolder(_exports.Status.Result?.Folder ?? ""));
        OpenPersonCommand = new RelayCommand<ExportedPerson>(p =>
        {
            if (p is not null) _vm.OpenFolder(p.Folder);
        });
        Package = new TitlePackagePanel(vm, services, this);
        _exports.Changed += OnService;
        services.Bus.SectionsPublished += OnPublished;
    }

    /// <summary>The package of the set this page names, and the check of any.</summary>
    public TitlePackagePanel Package { get; }

    public RelayCommand ToggleCommand { get; }
    public RelayCommand StartCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand BrowseCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand<ExportedPerson> OpenPersonCommand { get; }

    /// <summary>Only the desk exports; the button is drawn there alone.</summary>
    public bool IsOffered => _services.IsDesk;

    public bool IsOpen { get => _isOpen; private set => Set(ref _isOpen, value); }

    /// <summary>How often it was opened: the page brings the panel into view each time this moves.</summary>
    public int Opened { get => _opened; private set => Set(ref _opened, value); }

    // ---- what is asked for ------------------------------------------------------------------------------

    internal LowerThirdDesign? Design => _vm.SelectedLowerThird is { } d && _vm.State.LowerThirds.Designs.Contains(d) ? d : null;

    public string Title => Design is { } d ? $"{NameChecks.Quoted(d.Name)} AS FILES" : "NO LOWER THIRD IS SELECTED";

    /// <summary>Everybody, or one person of the library; the list a number is of is the list as it stands.</summary>
    public ObservableCollection<PickItem> Who { get; } = new();

    public PickItem? PickedWho
    {
        get => Who.FirstOrDefault(p => p.Id == _person);
        set
        {
            if (value is null || value.Id == _person) return;              // a list being filled again takes nobody's choice away
            _person = value.Id;
            Asked();
        }
    }

    /// <summary>One size or more, with commas between: "1920x1080, 3072x3072".</summary>
    public string SizesText { get => _sizes; set { if (Set(ref _sizes, value ?? "")) Asked(); } }

    public IReadOnlyList<ExportRate> Rates => ExportRate.All;

    public ExportRate Rate { get => _rate; set { if (Set(ref _rate, value)) Asked(); } }

    public IReadOnlyList<string> Shapes { get; } = new[] { "Every frame, as a PNG sequence", "One still, on the hold" };

    public int Shape
    {
        get => _still ? 1 : 0;
        set
        {
            if (value < 0 || value == Shape) return;
            _still = value == 1;
            Raise();
            Asked();
        }
    }

    /// <summary>A design that stays until hidden has no last frame of its own: a sequence of it asks for one here.</summary>
    public bool AsksHold => !_still && Design is { EffectiveHoldMs: <= 0 };

    public string HoldText { get => _hold; set { if (Set(ref _hold, value ?? "")) Asked(); } }

    /// <summary>The set's name; empty is the design's.</summary>
    public string NameText { get => _name; set { if (Set(ref _name, value ?? "")) Asked(); } }

    public string FolderText { get => _folder; set { if (Set(ref _folder, value ?? "")) Asked(); } }

    // ---- what it comes to ----------------------------------------------------------------------------------

    /// <summary>Nothing under way, so what is asked for can be changed.</summary>
    public bool IsAsking => !_exports.Status.Running;

    /// <summary>The counts, or why there are none yet.</summary>
    public string Counts
    {
        get
        {
            if (!IsAsking) return "";
            if (_exports.Live) return LivePolicy.Refusal(LowerThirdExportService.LiveWords, armed: true, outputsLive: true)!;
            if (_trouble.Length > 0) return _trouble;
            if (_timer.IsEnabled || _exports.Looking) return Working;
            if (_exports.Beside is { } other) return $"{other.Under}…";
            if (_exports.Looked is not { } plan) return "It could not be worked out: the log says on what.";
            return ExportWords.Counts(plan);
        }
    }

    public string Needs => IsAsking && Plan is { } plan ? ExportWords.Needs(plan) : "";

    /// <summary>What stops it, then what is read and gone on past, each with its mark.</summary>
    public IReadOnlyList<string> Findings
    {
        get
        {
            if (!IsAsking || Plan is not { } plan) return Array.Empty<string>();
            return AtMost(plan.Refusals.Select(r => "✕ " + r.Words).Concat(plan.Notes.Select(n => "△ " + n.Words)).ToList());
        }
    }

    /// <summary>What an export would change in the set that is there, or what the one under way does, held by the show or not.</summary>
    private (ExportPlan Plan, ExportChanges Changes, bool Same)? Against
        => _exports.Status is { Running: true, Plan: { } plan, Changes: { } changes } ? (plan, changes, false)
            : IsAsking && Plan is { Ready: true, There: { Changes: { } looked } there } asked ? (asked, looked, there.Same) : null;

    /// <summary>The head of <see cref="Changes"/>: there is something to say of a set that is there, and nothing of a new one.</summary>
    public string ChangesTitle => Against is not { Changes.IsNew: false } a ? "" : a.Same ? "Nothing changed: START reads the set and writes nothing" : a.Changes.Make.Count > 0 ? "Will be made again" : "No picture is made again";

    /// <summary>The counts, then why, a line for each.</summary>
    public IReadOnlyList<string> Changes
        => Against is not { Changes.IsNew: false } a ? Array.Empty<string>() : AtMost(ExportList.Why(a.Plan, a.Changes, names: true)).Prepend(ExportList.Counts(a.Plan, a.Changes, a.Same)).ToList();

    internal static IReadOnlyList<string> AtMost(IReadOnlyList<string> all)
        => all.Count <= MostFindings ? all : all.Take(MostFindings).Append($"… and {ExportWords.Count(all.Count - MostFindings)} more").ToList();

    /// <summary>The set this page names, once it is there and is a set; else null with why there is nothing to package.</summary>
    internal string? SetToPackage(out string why)
    {
        why = "";
        if (!IsOpen) return null;
        if (!IsAsking) why = _exports.Refusal() ?? "";
        else if (_trouble.Length > 0) why = "A package is made of a set that is there: " + _trouble;
        else if (_timer.IsEnabled || _exports.Looking) why = Working;
        else if (Plan is not { Folder.Length: > 0 } plan) why = Counts;
        else if (plan.There is not { Against: null, Changes: { } there }) why = $"A package is made of a set that is there: {plan.There?.Against ?? (plan.Ready ? "nobody could tell what is in its place" : "mend what stands against the export first")}";
        else if (there.IsNew) why = $"A package is made of a finished set, and '{plan.SetName}' is not there yet: START makes it";
        else return Path.Combine(plan.Folder, plan.SetName);
        return null;
    }

    /// <summary>The plan on the page; another one each time something may have changed.</summary>
    internal ExportPlan? Shown => Plan;

    private ExportPlan? Plan => _timer.IsEnabled || _trouble.Length > 0 || _exports.Live ? null : _exports.Looked;

    /// <summary>START is on for a plan of what the page asks for now with nothing standing against it, and for nothing else.</summary>
    public bool CanStart => IsOpen && Plan is { Ready: true } && _exports.Refusal() is null;

    // ---- how far it is, and where it went ---------------------------------------------------------------------

    public bool IsRunning => _exports.Status.Running;

    /// <summary>0 to 100.</summary>
    public double Progress => _exports.Status is { ToMake: > 0 } s ? 100.0 * s.Done / s.ToMake : 0;

    public string ProgressWords
    {
        get
        {
            var s = _exports.Status;
            var far = s.ToMake > 0 ? $"{ExportWords.Count(s.Done)} of {ExportWords.Of(s.ToMake, "file", "files")}" : "";
            return s.Phase switch
            {
                ExportPhase.Planning => "Getting ready…",
                ExportPhase.Copying => s.Changes!.Kept.Count > 0 && s.Changes.Make.Count + s.Changes.Gone.Count > 0 ? "Copying what is unchanged…" : "Reading the set that is there…",
                ExportPhase.Drawing => far + (s.Left is { } left && s.Done < s.ToMake ? ", " + ExportWords.Left(left) : ""),
                ExportPhase.Waiting => $"Waiting: the show is live. It goes on after DISARM (or OUTPUTS OFF).{(far.Length > 0 ? " " + far : "")}",
                ExportPhase.Stopping => "Stopping after the picture under way…",
                _ => "",
            };
        }
    }

    public string ResultWords => _exports.Status.Result is { } r ? Mark(r.Outcome) + " " + r.Words : "";

    public bool HasFolder => _exports.Status.Result is { Folder.Length: > 0 };

    /// <summary>Whoever is in the finished set; given to the page whole, and never changed after.</summary>
    public IReadOnlyList<ExportedPerson> People { get => _people; private set => Set(ref _people, value); }

    private static string Mark(ExportOutcome outcome) => outcome switch
    {
        ExportOutcome.Done or ExportOutcome.Unchanged => "✓",
        ExportOutcome.Kept => "△",
        ExportOutcome.Cancelled => "○",
        _ => "✕",
    };

    // ---- opened, asked, started ----------------------------------------------------------------------------------

    /// <summary>
    /// The panel with this choice in it: a design and everybody, or one person and the design the page has, else the show's
    /// default. Nothing is exported.
    /// </summary>
    public void Open(LowerThirdDesign? design, LowerThirdEntry? person)
    {
        if (!IsOffered) return;
        var lowerThirds = _vm.State.LowerThirds;
        _vm.SelectedLowerThird = design ?? Design ?? lowerThirds.Designs.FirstOrDefault(d => d.Id == lowerThirds.DefaultDesignId) ?? lowerThirds.Designs.FirstOrDefault();
        _person = person?.Id ?? "";
        IsOpen = true;
        Asked();
        Opened++;
    }

    public void Close()
    {
        IsOpen = false;
        _timer.Stop();
        _exports.Forget();
        Package.Close();
        Tell();
    }

    /// <summary>The page has another design: the name typed was for the one before it.</summary>
    public void OnDesign()
    {
        if (!IsOpen) return;
        _name = "";
        Raise(nameof(NameText));
        Asked();
    }

    /// <summary>The desk is closing: nothing of the panel runs after it.</summary>
    public void StopTimers()
    {
        _timer.Stop();
        Package.StopTimers();
        _exports.Changed -= OnService;
        _services.Bus.SectionsPublished -= OnPublished;
    }

    private void OnPublished(ShowState root, HashSet<string>? dirty)
    {
        if (IsOpen && (dirty is null || dirty.Overlaps(Sections))) Asked();
    }

    /// <summary>What is asked for may have changed: the plan there was is of something else, and another is made once the page is still.</summary>
    private void Asked()
    {
        if (!IsOpen) return;
        FillWho();
        _exports.Forget();
        _timer.Stop();
        if (Request(out _trouble) is not null) _timer.Start();
        Tell();
    }

    private void FillWho()
    {
        var people = _vm.State.LowerThirds.Entries;
        var wanted = new List<PickItem>(people.Count + 1) { new("", $"Everybody ({ExportWords.Count(people.Count)})") };
        for (var i = 0; i < people.Count; i++) wanted.Add(new PickItem(people[i].Id, $"{ExportNames.PersonFolder(i + 1, people[i].SheetId)}, {people[i].Name}"));
        PickList.Fill(Who, wanted);
    }

    /// <summary>What the page asks for, or null with why: words that are no size or no hold, or a person who is gone.</summary>
    private ExportRequest? Request(out string trouble)
    {
        trouble = "";
        if (Design is not { } design)
        {
            trouble = "no lower third is selected: pick one under DESIGNS";
            return null;
        }
        var lowerThirds = _vm.State.LowerThirds;
        List<int>? chosen = null;
        if (_person.Length > 0)
        {
            var at = -1;
            for (var i = 0; i < lowerThirds.Entries.Count && at < 0; i++)
            {
                if (lowerThirds.Entries[i].Id == _person) at = i;
            }
            if (at < 0)
            {
                trouble = "the person chosen is no longer in the library: choose who to export";
                return null;
            }
            chosen = new List<int> { at + 1 };
        }
        var sizes = new List<ExportSize>();
        foreach (var words in _sizes.Split(BetweenSizes, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!ExportSize.TryParse(words, out var size))
            {
                trouble = "a size is a width and a height in pixels, as in 1920x1080, with commas between two";
                return null;
            }
            sizes.Add(size);
        }
        int? hold = null;
        if (AsksHold)
        {
            if (!ExportRequest.TryHold(_hold, out var ms, out trouble)) return null;
            hold = ms;
        }
        return new ExportRequest
        {
            Design = design,
            DesignPlace = lowerThirds.Designs.IndexOf(design) + 1,
            Brand = _vm.State.Brand,
            People = lowerThirds.Entries,
            Chosen = chosen,
            Sizes = sizes,
            Rate = _rate,
            Still = _still,
            HoldMs = hold,
            Folder = _folder.Trim(),
            Name = _name.Trim().Length > 0 ? _name.Trim() : null,
        };
    }

    private void Start()
    {
        if (!CanStart || Request(out _) is not { } request) return;
        if (_exports.Start(request) is { } refusal) _vm.StatusMessage = $"Not exported: {refusal}";
    }

    private void OnService()
    {
        var busy = _exports.Live || _exports.Busy;
        if (_busy && !busy) Asked();
        _busy = busy;
        FillPeople();
        if (_exports.Status.Result is { } result && !ReferenceEquals(result, _told))
        {
            _told = result;
            // the status line reaches the wire: it says what the journal says, and names nobody
            _vm.StatusMessage = $"Lower thirds as files, {result.Outcome}: {ExportWords.Row(_exports.Status.Plan, result, _exports.Status.Done)}";
        }
        Tell();
    }

    private ExportResult? _told;
    private ExportResult? _listed;

    /// <summary>Who is in which folder of the finished set; a set that was not made has nobody.</summary>
    private void FillPeople()
    {
        var (plan, result) = (_exports.Status.Plan, _exports.Status.Result);
        if (ReferenceEquals(result, _listed)) return;
        _listed = result;
        People = result is { Folder.Length: > 0 } && plan is not null
            ? plan.People.Select(p => new ExportedPerson($"{p.Folder}, {p.Name}", Path.Combine(result.Folder, p.Folder))).ToList()
            : Array.Empty<ExportedPerson>();
    }

    private void Tell()
    {
        foreach (var name in Told) Raise(name);
        StartCommand.RaiseCanExecuteChanged();
        if (IsOpen) Package.Follow();
        Package.Tell();
    }

    private static readonly string[] Told =
    {
        nameof(Title), nameof(PickedWho), nameof(AsksHold), nameof(IsAsking), nameof(Counts), nameof(Needs), nameof(Findings), nameof(CanStart),
        nameof(ChangesTitle), nameof(Changes),
        nameof(IsRunning), nameof(Progress), nameof(ProgressWords), nameof(ResultWords), nameof(HasFolder),
    };

    private async Task BrowseAsync()
    {
        if (_services.MainWindow is not { } window) return;
        try
        {
            var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "The folder the set is made in", AllowMultiple = false });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) FolderText = path;
        }
        catch (Exception ex)
        {
            Log.Error("The export's folder picker failed.", ex);
        }
    }
}
