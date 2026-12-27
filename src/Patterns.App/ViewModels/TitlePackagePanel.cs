using System.Globalization;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>
/// The export panel's part below its result: the delivery package of the set the page names, the check and the approval of any package, and its titles taken into this show.
/// It decides nothing of a package: the plan and its words are <see cref="PackagePlan"/>'s, a check's are <see cref="PackageWords"/>', and the
/// work is <see cref="TitlePackageService"/>'s. MAKE is on for a plan of what the page asks for now and for nothing else; APPROVE only for the
/// folder that is written here, once every byte of it was read, with a name typed for it.
/// </summary>
public sealed class TitlePackagePanel : Observable
{
    /// <summary>What an approval is, and what it is not.</summary>
    public const string Note = "Your name for these exact files. It is a note, not a signature.";

    /// <summary>What a package holds. The mark that keeps somebody off the sheet keeps them out of nothing else.</summary>
    public const string Confidential = "A package has everybody's pictures, names and faces in it: only its contact sheet is for showing round. Whoever is held back is left out of the sheet alone, and is still in the package, in the show and on the phone page.";

    /// <summary>What taking the titles in does not do, and what it cannot take back.</summary>
    public const string TakeNote = "Nothing goes on air, the ★ stays, and this show keeps its own brand kit. It cannot be undone: the design can be deleted, the people are mended by hand.";

    private readonly MainViewModel _vm;
    private readonly AppServices _services;
    private readonly LowerThirdExportPanel _export;
    private readonly TitlePackageService _packages;
    private readonly DispatcherTimer _timer;
    private string _release = "";
    private string _folder;
    private string _looked = "";
    private string _by = "";
    private string _trouble = "";
    private string? _set;
    private ExportPlan? _of;
    private string _told = "";
    private PackageTitlesFile? _titles;
    private TitlesTaking? _taking;
    private TitlesTaking? _taken;

    internal TitlePackagePanel(MainViewModel vm, AppServices services, LowerThirdExportPanel export)
    {
        _vm = vm;
        _services = services;
        _export = export;
        _packages = services.Packages;
        _folder = Path.Combine(services.Store.BaseDirectory, "packages");
        _timer = DeskTimers.Make(LowerThirdExportPanel.Settling);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (Request(out _trouble) is { } request) _packages.Ask(request);
            Tell();
        };
        MakeCommand = new RelayCommand(Make, () => CanMake);
        StopCommand = new RelayCommand(_packages.Cancel);
        CheckCommand = new RelayCommand(() => Look(whole: true), () => CanLook);
        QuickCommand = new RelayCommand(() => Look(whole: false), () => CanLook);
        ApproveCommand = new RelayCommand(Approve, () => CanApprove);
        TakeCommand = new RelayCommand(Take, () => CanTake);
        BrowseCommand = new RelayCommand(() => _ = BrowseAsync("The folder the package is made in", path => FolderText = path));
        BrowseLookedCommand = new RelayCommand(() => _ = BrowseAsync("The package to look at", path => LookedText = path));
        OpenFolderCommand = new RelayCommand(() => _vm.OpenFolder(Check is null ? "" : _packages.Status.Folder));
        OpenSheetCommand = new RelayCommand(() => _vm.OpenFolder(HasSheet ? Path.Combine(_packages.Status.Folder, PackageSheets.Folder) : ""));
        _packages.Changed += OnService;
    }

    public RelayCommand MakeCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand CheckCommand { get; }
    public RelayCommand QuickCommand { get; }
    public RelayCommand ApproveCommand { get; }
    public RelayCommand TakeCommand { get; }
    public RelayCommand BrowseCommand { get; }
    public RelayCommand BrowseLookedCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand OpenSheetCommand { get; }

    /// <summary>Nothing of a package is under way, so what is asked for can be changed.</summary>
    public bool IsAsking => !_packages.Status.Running;

    // ---- making one -------------------------------------------------------------------------------------------------

    /// <summary>The release's number; empty is the next that is free.</summary>
    public string ReleaseText { get => _release; set { if (Set(ref _release, value ?? "")) Asked(); } }

    public string FolderText { get => _folder; set { if (Set(ref _folder, value ?? "")) Asked(); } }

    /// <summary>What would be made, or why there is nothing to make.</summary>
    public string Counts
    {
        get
        {
            if (!IsAsking) return "";
            if (_services.Exports.Live) return _packages.Refusal() ?? "";
            if (_export.SetToPackage(out var why) is null) return why;
            if (_trouble.Length > 0) return _trouble;
            if (_timer.IsEnabled || _packages.Looking) return LowerThirdExportPanel.Working;
            if (_packages.Refusal() is { } refusal) return refusal;
            if (_packages.Looked is not { } plan) return "It could not be worked out: the log says on what.";
            return plan.Ready ? $"'{plan.Name}': {ExportWords.Of(plan.Title!.People.Count, "person", "people")}, {ExportWords.Of(plan.Files.Count, "file", "files")}, about {ExportPlan.Megabytes(plan.Bytes)} MB" : $"No package: {ExportWords.Of(plan.Refusals.Count, "thing", "things")} to mend";
        }
    }

    public IReadOnlyList<string> Findings
        => !IsAsking || Plan is not { } plan ? [] : LowerThirdExportPanel.AtMost(plan.Refusals.Select(r => "✕ " + r.Words).Concat(plan.Notes.Select(n => "△ " + n.Words)).ToList());

    private PackagePlan? Plan => _timer.IsEnabled || _trouble.Length > 0 || _set is null || _services.Exports.Live ? null : _packages.Looked;

    public bool CanMake => _export.IsOpen && Plan is { Ready: true } && _packages.Refusal() is null;

    // ---- how far ----------------------------------------------------------------------------------------------------

    public bool IsRunning => _packages.Status.Running;

    /// <summary>0 to 100, of the step it is in.</summary>
    public double Progress => _packages.Status switch
    {
        { Step: { Of: > 0 } s } => 100.0 * s.Done / s.Of,
        { Reading: { OfBytes: > 0 } r } => 100.0 * r.Bytes / r.OfBytes,
        _ => 0,
    };

    public string ProgressWords
    {
        get
        {
            var s = _packages.Status;
            var far = s.Step is { } step ? $"{ExportWords.Count(step.Done)} of {ExportWords.Count(step.Of)}"
                : s.Reading is { } r ? $"{ExportPlan.Megabytes(r.Bytes)} of {ExportPlan.Megabytes(r.OfBytes)} MB" : "";
            if (!s.Running) return "";
            if (s.Stopping) return "Stopping…";
            if (s.Waiting) return $"Waiting: the show is live. It goes on after DISARM (or OUTPUTS OFF).{(far.Length > 0 ? " " + far : "")}";
            var words = s.Work switch
            {
                PackageWork.Approving => "Reading every byte once more… " + far,
                PackageWork.Taking => "Copying the pictures into the show…",
                PackageWork.Checking => "Reading every byte… " + far,
                _ => s.Step?.Stage switch
                {
                    null => "Getting ready…",
                    PackageStage.Copying => $"Copying the set… {far} files",
                    PackageStage.Drawing => "Writing the titles and the contact sheet… " + far,
                    _ => $"Reading it back… {far} files",
                },
            };
            return words.TrimEnd();
        }
    }

    /// <summary>What became of the last making; a package that was made is looked at below.</summary>
    public string ResultWords => _packages.Status.Result is { } r ? (r.Outcome switch
    {
        ExportOutcome.Done => "✓ ",
        ExportOutcome.Cancelled => "○ ",
        _ => "✕ ",
    }) + r.Words : "";

    // ---- looking at one, and approving it ------------------------------------------------------------------------------

    /// <summary>The package that is looked at. Another folder has been neither checked nor approved, and the name typed was for the one before.</summary>
    public string LookedText
    {
        get => _looked;
        set
        {
            if (!Set(ref _looked, value ?? "")) return;
            _packages.Leave();
            ByText = "";
            Tell();
        }
    }

    /// <summary>What was found in the folder that is written here, and in no other.</summary>
    private PackageChecked? Check => IsAsking && _packages.Status is { Check: { } check, Folder: var at } && at == _looked.Trim() ? check : null;

    public bool CanLook => _looked.Trim().Length > 0 && _packages.Refusal() is null;

    public string CheckWords => Check is not { } c ? "" : (c.State switch
    {
        PackageState.Valid => "✓ ",
        PackageState.Complete or PackageState.Unfinished => "△ ",
        PackageState.Stopped => "○ ",
        _ => "✕ ",
    }) + PackageWords.Of(c);

    public IReadOnlyList<string> CheckFindings => Check is { } c ? PackageWords.Findings(c) : [];

    /// <summary>"1a2b 3c4d 5e6f": what two people read to each other to know they have the same package.</summary>
    public string Digits => Check is { Hash: { Length: > 0 } hash, Manifest: not null } ? PackageManifest.Short(hash) : "";

    public bool HasDigits => Digits.Length > 0;

    public bool HasSheet => Check?.Manifest is { Sheet.Pages.Count: > 0 };

    /// <summary>Whom the sheet does not show, for the one who approves.</summary>
    public string HeldBack
    {
        get
        {
            if (Check?.Manifest is not { Sheet.HeldBack: > 0 and var n }) return "";
            var named = _packages.Status.HeldBack;
            var one = n == 1;
            return named.Count == n
                ? $"{string.Join(", ", LowerThirdExportPanel.AtMost(named))} {(one ? "is" : "are")} held back from the contact sheet: look at {(one ? "it" : "them")} yourself, in 'media'"
                : $"{ExportWords.Of(n, "person is", "people are")} held back from the contact sheet: look for whoever is in 'media' and not on it";
        }
    }

    public string ApprovalWords => Check is { Standing: not null } c && c.State is not PackageState.Refused ? PackageWords.OfApproval(c) : "";

    /// <summary>A package that was read whole and has no approval is waiting for a name.</summary>
    public bool AsksName => Check is { State: PackageState.Valid, Standing: ApprovalStanding.None };

    /// <summary>Whoever approves, as they type it for this package: nothing fills it in for them.</summary>
    public string ByText { get => _by; set { if (Set(ref _by, value ?? "")) Tell(); } }

    public bool CanApprove => AsksName && PackageApproval.Trouble(_by) is null && _packages.Refusal() is null;

    /// <summary>Why APPROVE is off, or why the last press of it wrote nothing.</summary>
    public string ApproveWhy
    {
        get
        {
            if (!IsAsking) return "";
            if (_packages.Status.Trouble is { Length: > 0 } trouble && _packages.Status.Folder == _looked.Trim()) return trouble;
            if (Check is not { } c) return "";
            if (c.State == PackageState.Complete) return "To approve it, CHECK it: a quick look reads no picture.";
            if (!AsksName) return "";
            return PackageApproval.Trouble(_by) ?? _packages.Refusal() ?? "";
        }
    }

    // ---- its titles, into this show -------------------------------------------------------------------------------------

    /// <summary>The package was read whole, and has titles this Patterns can take in, or says why not.</summary>
    public bool HasTitles => Check is { State: PackageState.Valid };

    /// <summary>What a press would do to this show, before it is pressed.</summary>
    public string TakeWords => !HasTitles ? "" : _packages.Status.TitlesWhy is { Length: > 0 } why ? $"Its titles cannot be taken into this show: {why}"
        : _taking is not { } t ? ""
        : t.Refusal.Length > 0 ? t.Refusal
        : $"Its title joins this show as {NameChecks.Quoted(t.Design)}. {ExportWords.Of(t.New, "person is", "people are")} new, {ExportWords.Count(t.Changed)} changed:";

    public IReadOnlyList<string> TakeChanges => HasTitles && _taking is { Refusal.Length: 0 } t ? t.Changes.Count == 0 ? ["nobody in the list changes"] : t.Changes : [];

    public IReadOnlyList<string> TakeNotes => HasTitles && _taking is { Refusal.Length: 0 } t
        ? LowerThirdExportPanel.AtMost(_packages.Status.FacesNotHere.Select(f => $"△ the pictures are set in '{f.Family} {f.Style}', and that font is not on this machine: the title draws in another here").Concat(t.Notes.Select(n => "△ " + n)).ToList())
        : [];

    public bool HasTaking => HasTitles && _taking is { Refusal.Length: 0 };

    public bool CanTake => HasTaking && _packages.Refusal() is null;

    /// <summary>What the last press did, or why it did nothing.</summary>
    public string TakeResult => !HasTitles ? "" : _packages.Status switch
    {
        { TakeTrouble: { Length: > 0 } why } => "✕ Not taken in: " + why,
        { Taken: { } t } => $"✓ {NameChecks.Quoted(t.Design)} is in this show, with {ExportWords.Of(t.New, "new person", "new people")} and {ExportWords.Count(t.Changed)} changed: {TitlesTaking.Late}",
        _ => "",
    };

    private IReadOnlyDictionary<string, string> Places(PackageTitlesFile titles) => TitlePictures.Places(titles, _services.Store.MediaDirectory);

    /// <summary>Works out again what a press would do: once for each package, and after each press.</summary>
    private void WorkOut()
    {
        _titles = _packages.Status.Titles;
        _taken = _packages.Status.Taken;
        _taking = _titles is { } titles ? TitlesTaking.Of(titles, Places(titles), _vm.TitlesInto) : null;
    }

    private void Take()
    {
        if (!CanTake || _packages.Status.Titles is not { } titles || _taking is not { } said) return;
        var places = Places(titles);
        Say(_packages.Take(_services.Store.MediaDirectory, () => _vm.TakeTitles(titles, places, said), Names), "Not taken in");
    }

    // ---- asked, begun ----------------------------------------------------------------------------------------------------

    /// <summary>The export's panel has another plan, or none: the package is of the set that one names.</summary>
    internal void Follow()
    {
        var set = _export.SetToPackage(out _);
        if (set == _set && ReferenceEquals(_export.Shown, _of)) return;
        (_set, _of) = (set, _export.Shown);
        Asked();
    }

    /// <summary>Nothing of the panel runs once it is closed; what is under way goes on.</summary>
    internal void Close()
    {
        (_set, _of) = (null, null);
        _timer.Stop();
        _packages.Forget();
        ByText = "";
        Tell();
    }

    internal void StopTimers()
    {
        _timer.Stop();
        _packages.Changed -= OnService;
    }

    private void Asked()
    {
        _packages.Forget();
        _timer.Stop();
        _trouble = "";
        if (_set is not null && Request(out _trouble) is not null) _timer.Start();
        Tell();
    }

    private PackageRequest? Request(out string trouble)
    {
        trouble = "";
        if (_set is not { } set || _export.Design is not { } design) return null;
        int? release = null;
        if (_release.Trim() is { Length: > 0 } words)
        {
            if (!int.TryParse(words, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n is < 1 or > PackageLimits.Releases)
            {
                trouble = $"a release is a number from 1 to {ExportWords.Count(PackageLimits.Releases)}, or empty for the next";
                return null;
            }
            release = n;
        }
        if (_folder.Trim().Length == 0)
        {
            trouble = "no folder is given to make the package in";
            return null;
        }
        var lowerThirds = _vm.State.LowerThirds;
        return new PackageRequest
        {
            Set = set,
            Design = design,
            DesignPlace = lowerThirds.Designs.IndexOf(design) + 1,
            Brand = _vm.State.Brand,
            People = lowerThirds.Entries,
            Folder = _folder.Trim(),
            Release = release,
        };
    }

    private void Make()
    {
        if (!CanMake || Request(out _) is not { } request) return;
        Say(_packages.Make(request), "Not made");
    }

    private void Look(bool whole)
    {
        if (!CanLook) return;
        ByText = "";
        Say(_packages.Check(_looked.Trim(), whole, Names), "Not checked");
    }

    private void Approve()
    {
        if (!CanApprove) return;
        var by = _by;
        ByText = "";                                                       // typed each time: the next package is another one
        Say(_packages.Approve(by, Names), "Not approved");
    }

    private IEnumerable<string> Names => _vm.State.LowerThirds.Entries.Select(e => e.Name).Concat(_vm.State.LowerThirds.Designs.Select(d => d.PersonName));

    private void Say(string? refusal, string what)
    {
        if (refusal is not null) _vm.StatusMessage = $"{what}: {refusal}";
        Tell();
    }

    private void OnService()
    {
        var s = _packages.Status;
        if (s is { Running: false, Result.Outcome: ExportOutcome.Done } && _looked != s.Folder)
        {
            _looked = s.Folder;                                            // what was made was read back whole: it is the one that is looked at
            _by = "";
        }
        if (!s.Running && (!ReferenceEquals(s.Titles, _titles) || !ReferenceEquals(s.Taken, _taken) || s.TakeTrouble.Length > 0)) WorkOut();
        if (!s.Running && s.Said != _told)
        {
            _told = s.Said;
            _vm.StatusMessage = s.Said;                                    // the status line reaches the wire: it is what the journal says
        }
        Tell();
    }

    internal void Tell()
    {
        foreach (var name in Told) Raise(name);
        MakeCommand.RaiseCanExecuteChanged();
        CheckCommand.RaiseCanExecuteChanged();
        QuickCommand.RaiseCanExecuteChanged();
        ApproveCommand.RaiseCanExecuteChanged();
        TakeCommand.RaiseCanExecuteChanged();
    }

    private static readonly string[] Told =
    {
        nameof(IsAsking), nameof(Counts), nameof(Findings), nameof(IsRunning), nameof(Progress), nameof(ProgressWords), nameof(ResultWords),
        nameof(LookedText), nameof(CheckWords), nameof(CheckFindings), nameof(Digits), nameof(HasDigits), nameof(HasSheet), nameof(HeldBack), nameof(ApprovalWords),
        nameof(AsksName), nameof(ByText), nameof(ApproveWhy),
        nameof(HasTitles), nameof(TakeWords), nameof(TakeChanges), nameof(TakeNotes), nameof(HasTaking), nameof(TakeResult),
    };

    private async Task BrowseAsync(string title, Action<string> take)
    {
        if (_services.MainWindow is not { } window) return;
        try
        {
            var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) take(path);
        }
        catch (Exception ex)
        {
            Log.Error($"The package's folder picker failed: {ex.GetType().Name}.");
        }
    }
}
