using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Package;

namespace Patterns.App.Services;

/// <summary>What the desk is doing with a package.</summary>
public enum PackageWork
{
    None,
    Making,
    Checking,
    Approving,
    Taking,
}

/// <summary>The desk's packages as they stand: what is under way, what was made last and what was looked at last.</summary>
public sealed record PackageStatus
{
    public static readonly PackageStatus None = new();

    public PackageWork Work { get; init; }

    /// <summary>The show is live, and what is under way holds until it is over.</summary>
    public bool Waiting { get; init; }

    public bool Stopping { get; init; }

    /// <summary>How far a making is.</summary>
    public PackageStep? Step { get; init; }

    /// <summary>How far a check is.</summary>
    public PackageProgress? Reading { get; init; }

    /// <summary>What was made last, or why it was not.</summary>
    public PackageResult? Result { get; init; }

    /// <summary>The folder that was looked at, and what was found there; null until it was.</summary>
    public string Folder { get; init; } = "";

    public PackageChecked? Check { get; init; }

    /// <summary>The set's words for whoever is held back from the contact sheet of a package that was made here.</summary>
    public IReadOnlyList<string> HeldBack { get; init; } = [];

    /// <summary>Why the last approval was not given. The words may hold a path, and are for the page alone.</summary>
    public string Trouble { get; init; } = "";

    /// <summary>The titles of the package that was read whole last, for this show; null when there is none, or for <see cref="TitlesWhy"/>.</summary>
    public PackageTitlesFile? Titles { get; init; }

    /// <summary>Why the titles of a package that is good cannot be taken in.</summary>
    public string TitlesWhy { get; init; } = "";

    /// <summary>The faces its pictures are set in that are not on this machine.</summary>
    public IReadOnlyList<PackageFont> FacesNotHere { get; init; } = [];

    /// <summary>What taking them would do to this show, as it was when they were read or taken last; null when there are none, or it could not be worked out.</summary>
    public TitlesTaking? Taking { get; init; }

    /// <summary>What the last taking did to the show, or null; and why it did nothing.</summary>
    public TitlesTaking? Taken { get; init; }

    public string TakeTrouble { get; init; } = "";

    /// <summary>What became of the last work, as the journal and the log say it: nobody and no path is named. "" before the first.</summary>
    public string Said { get; init; } = "";

    public bool Running => Work != PackageWork.None;
}

/// <summary>
/// The desk's delivery packages: made of a finished set, checked byte by byte, and approved by a person at the desk, its titles taken into this show. All of it goes on the
/// export's one thread and by its rules (<see cref="LowerThirdExportService"/>): one thing at a time, none begun while the show is live, and
/// what is under way held until the show is over. No wire verb, deck key or proposal reaches any of it.
/// </summary>
public sealed partial class TitlePackageService(LowerThirdExportService lane, ShowLog journal)
{
    /// <summary>What a package would do to a live show.</summary>
    public const string LiveWords = "a package is read and written on the machine that runs it";

    private readonly object _gate = new();
    private PackageStatus _now = PackageStatus.None;
    private LowerThirdExportService.Errand? _errand;
    private int _posted;

    /// <summary>Swapped on the desk's thread.</summary>
    public PackageStatus Status { get; private set; } = PackageStatus.None;

    /// <summary>The last plan asked for; null until it is made, and when it could not be.</summary>
    public PackagePlan? Looked { get; private set; }

    /// <summary>A plan was asked for and is not made.</summary>
    public bool Looking { get; private set; }

    /// <summary>The show a package's titles would be taken into, asked for on the desk's thread, and its media folder; null where there is no desk to take any.</summary>
    public (Func<TitlesShow> Show, string Media)? Into { get; set; }

    /// <summary>Raised on the desk's thread when any of the above changed.</summary>
    public event Action? Changed;

    /// <summary>Why nothing is begun now, or null.</summary>
    public string? Refusal() => lane.Refusal(LiveWords);

    // ---- the plan for the page -------------------------------------------------------------------------------------

    /// <summary>Asks for the plan of a package, in place of any before it. Nothing is written.</summary>
    public void Ask(PackageRequest request)
    {
        Forget();
        if (!lane.MayLook) return;
        var asked = request.Copy();
        Looking = true;
        lane.Ask(LowerThirdExportService.OfAPackage, stop =>
        {
            var plan = PlanOf(asked, stop);
            return () =>
            {
                Looked = plan;
                Looking = false;
                Changed?.Invoke();
            };
        });
        Changed?.Invoke();
    }

    public void Forget()
    {
        lane.Forget(LowerThirdExportService.OfAPackage);
        Looking = false;
        Looked = null;
    }

    private PackagePlan? PlanOf(PackageRequest request, CancellationToken stop)
    {
        try
        {
            return TitlePackage.Plan(request, lane.Sizes, stop.ThrowIfCancellationRequested, look: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"A package of lower thirds could not be planned: {ex.GetType().Name}.");       // its message may hold a path
            return null;
        }
    }

    // ---- the work ---------------------------------------------------------------------------------------------------

    /// <summary>Makes the package of a set, of the show as it is at this moment. Null when it began, else why not; the plan's own refusals are the ended package's.</summary>
    public string? Make(PackageRequest request)
    {
        var asked = request.Copy();
        return Begin(PackageWork.Making, "a package is being made", Afresh, errand =>
        {
            PackagePlan? plan = null;
            PackageResult result;
            try
            {
                plan = TitlePackage.Plan(asked, lane.Sizes, () => lane.Hold(errand));
                result = TitlePackage.Run(plan, step => Now(s => s with { Step = step }), _ => lane.Hold(errand), errand.Stop.Token);
            }
            catch (OperationCanceledException)
            {
                result = new PackageResult(ExportOutcome.Cancelled, "", "stopped before a file was copied");
            }
            catch (Exception ex)
            {
                result = new PackageResult(ExportOutcome.Failed, "", $"it ended on something it does not know: {ex.GetType().Name}", Why: ex.GetType().Name);
            }
            var titles = TitlesOf(result.Folder, result.Check, errand);
            var said = Keep("PackageMake", PackageWords.Target(plan), result.Outcome.ToString(), PackageWords.Made(plan, result));
            return s => titles.Into(s) with
            {
                Result = result,
                Folder = result.Folder,
                Check = result.Check,
                HeldBack = result.Check is null ? [] : plan!.HeldBack.Order(StringComparer.Ordinal).ToList(),
                Said = said,
            };
        });
    }

    /// <summary>Looks at any folder. <paramref name="whole"/> reads every byte; without it the names and sizes alone, which is never enough to approve by.</summary>
    /// <param name="folder">The folder, as it was typed.</param>
    /// <param name="whole">Every byte.</param>
    /// <param name="people">The names of this show's people: a package named after one of them is not named in what is kept.</param>
    public string? Check(string folder, bool whole, IEnumerable<string> people)
    {
        var names = people.ToList();
        return Begin(PackageWork.Checking, "a package is being checked", s => Afresh(s) with { Folder = folder }, errand =>
        {
            var check = Look(folder, whole, errand);
            var titles = TitlesOf(folder, check, errand);
            var said = Keep("PackageCheck", PackageWords.Target(check, names), check.State.ToString(), PackageWords.Checked(check));
            return s => titles.Into(s) with { Check = check, Said = said };
        });
    }

    private PackageChecked Look(string folder, bool whole, LowerThirdExportService.Errand errand)
    {
        try
        {
            lane.Hold(errand);
            return !whole ? PackageCheck.Quick(folder) : PackageCheck.Whole(folder, Far(errand), stop: errand.Stop.Token);
        }
        catch (OperationCanceledException)
        {
            return new PackageChecked { State = PackageState.Stopped };
        }
        catch (Exception ex)
        {
            return new PackageChecked { State = PackageState.Unread, Unread = $"anything it knows: {ex.GetType().Name}" };
        }
    }

    /// <summary>Told between two pieces of a file: the page says how far it is, and it goes no further while the show is live.</summary>
    private Action<PackageProgress> Far(LowerThirdExportService.Errand errand) => far =>
    {
        Now(s => s with { Reading = far });
        lane.Hold(errand);
    };

    /// <summary>Puts somebody's name to the package that was checked last, and only when that read every byte of it. Every byte is read again before the name is written.</summary>
    public string? Approve(string by, IEnumerable<string> people)
    {
        if (PackageApproval.Trouble(by) is { } trouble) return trouble;
        var (folder, seen) = (Status.Folder, Status.Check);
        if (seen is not { State: PackageState.Valid }) return "check the package first, every byte of it";
        var names = people.ToList();
        return Begin(PackageWork.Approving, "a package is being approved", s => s with { Trouble = "" }, errand =>
        {
            PackageApproved done;
            try
            {
                lane.Hold(errand);
                done = PackageApproval.Give(folder, seen, by, () => DateTime.UtcNow, progress: Far(errand), stop: errand.Stop.Token);
            }
            catch (OperationCanceledException)
            {
                done = PackageApproved.WasStopped;
            }
            catch (Exception ex)
            {
                done = new PackageApproved(null, $"not approved: it ended on something it does not know: {ex.GetType().Name}");
            }
            var given = done.Check is not null;
            var said = Keep("PackageApprove", PackageWords.Target(seen, names), given ? "Approved" : "Refused", given ? PackageWords.Approved(seen) : "not approved");
            // one that is refused was not as it was seen, or could not be written beside: whoever wants to go on looks again. One that was stopped before
            // it found anything leaves what was seen, and every byte is read again by the next press anyhow
            return s => s with { Check = done.Stopped ? s.Check : done.Check, Trouble = done.Why, Said = said };
        });
    }

    /// <summary>Stops what is under way, waiting or not. Of a package that was not finished nothing is kept.</summary>
    public void Cancel()
    {
        if (!Status.Running) return;
        LowerThirdExportService.Errand? errand;
        lock (_gate)
        {
            errand = _errand;
            _now = _now with { Stopping = true };
        }
        errand?.Stop.Cancel();
        Show();
    }

    /// <summary>Another folder was chosen: what was seen of the one before says nothing of it.</summary>
    public void Leave()
    {
        if (Status.Running || (Status.Check is null && Status.Result is null && Status.Trouble.Length == 0)) return;
        lock (_gate) _now = Afresh(_now);
        Show();
    }

    /// <summary>What is known of the last package is of that one alone.</summary>
    private static PackageStatus Afresh(PackageStatus s) => NoTitles.Into(s) with { Result = null, Folder = "", Check = null, HeldBack = [], Trouble = "", Taken = null, TakeTrouble = "" };

    /// <summary>Begins a piece of work. <paramref name="work"/> runs on the export's thread and gives back what it comes to.</summary>
    private string? Begin(PackageWork kind, string under, Func<PackageStatus, PackageStatus> first, Func<LowerThirdExportService.Errand, Func<PackageStatus, PackageStatus>> work)
    {
        if (Refusal() is { } refusal) return refusal;
        Forget();
        var errand = new LowerThirdExportService.Errand(under, own =>
        {
            var end = work(own);
            Now(s => end(s) with { Work = PackageWork.None, Waiting = false, Stopping = false, Step = null, Reading = null });
        }, Say);
        lock (_gate)
        {
            _errand = errand;
            _now = first(_now) with { Work = kind };
        }
        lane.Start(errand);                                            // asked above, on the thread everything is begun on
        Show();
        return null;
    }

    /// <summary>One row in the journal and one line in the log, which are the words the desk's status line has too.</summary>
    private string Keep(string kind, string target, string outcome, string words)
    {
        journal.Record(ActionOrigin.Desk.Label, kind, target, outcome, words);
        var said = $"Lower thirds as a package, {target}: {words}";
        Log.Info(said + ".");
        return said;
    }

    private void Now(Func<PackageStatus, PackageStatus> change)
    {
        lock (_gate) _now = change(_now);
        Say();
    }

    private void Say()
    {
        if (Interlocked.Exchange(ref _posted, 1) == 1) return;
        UiThread.Post(() =>
        {
            Interlocked.Exchange(ref _posted, 0);
            Show();
        });
    }

    private void Show()
    {
        if (lane.Closed) return;
        lock (_gate) Status = _now.Running ? _now with { Waiting = _errand!.Waiting } : _now;
        Changed?.Invoke();
    }
}
