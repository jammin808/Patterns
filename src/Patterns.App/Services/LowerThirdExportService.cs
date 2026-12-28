using System.Diagnostics;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Export;

namespace Patterns.App.Services;

/// <summary>Where the desk's export is.</summary>
public enum ExportPhase
{
    /// <summary>None has been started since the desk opened.</summary>
    None,
    Planning,
    /// <summary>The set that is there is read, and what is unchanged copied out of it.</summary>
    Copying,
    Drawing,
    /// <summary>The show is live: it holds between two pictures until the stack is disarmed or the outputs are off.</summary>
    Waiting,
    /// <summary>It was told to stop and the picture under way is being finished.</summary>
    Stopping,
    Ended,
}

/// <summary>The desk's export as it stands. <paramref name="Left"/> is null until there is something to tell it by; <paramref name="Result"/> until it has ended.</summary>
public sealed record ExportStatus(ExportPhase Phase, ExportPlan? Plan = null, long Done = 0, TimeSpan? Left = null, ExportResult? Result = null)
{
    /// <summary>What it makes, keeps and leaves out; null until it has the set's place.</summary>
    public ExportChanges? Changes { get; init; }

    /// <summary>The pictures it draws: <see cref="Done"/> is out of these.</summary>
    public long ToMake => Plan is null ? 0 : ExportList.ToMake(Plan, Changes);

    public static readonly ExportStatus None = new(ExportPhase.None);

    public bool Running => Phase is not (ExportPhase.None or ExportPhase.Ended);
}

/// <summary>
/// The desk's lower thirds as files: one export at a time, on a thread of its own at the lowest priority that lives while
/// there is work and never on the desk's. What it draws is a copy taken at <see cref="Start"/>. Pictures
/// are read from the disk as they are drawn, and one that is another file than at the start ends the export. While the
/// stack is armed and the outputs are live none starts, and one under way holds between two pictures. Closing the desk
/// stops it, within a bound. Its plans for the page are made on the same thread, the latest asked for and no other. The
/// desk's other work with whole folders of files, a package, goes the same way (<see cref="Errand"/>): one at a time with the exports.
/// </summary>
public sealed partial class LowerThirdExportService : IDisposable
{
    /// <summary>How long the desk's exit waits for the picture under way. A large one can take longer: the thread ends with the process then, and the next export of that name removes what is left.</summary>
    public static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(2);

    /// <summary>What an export would do to a live show, in the words every such refusal is made of.</summary>
    public const string LiveWords = "an export draws and writes on the machine that runs it";

    /// <summary>How long an export draws before its own pace tells the time left better than the plan's guess.</summary>
    private static readonly TimeSpan PaceAfter = TimeSpan.FromSeconds(1);

    private readonly ShowLog _journal;
    private readonly bool _desk;
    private readonly Func<bool> _isLive;
    private readonly ManualResetEventSlim _clear = new(true);
    private readonly ExportPictureSizes _sizes = new();                  // the worker's alone
    private readonly object _gate = new();
    private Thread? _worker;
    private readonly Look?[] _looks = new Look?[Subjects];       // asked for and not begun, one of each subject
    private readonly Look?[] _looking = new Look?[Subjects];     // begun, and still wanted
    private Job? _job;
    private bool _closed;
    private int _posted;

    /// <summary>One export: written by the worker and read by the desk, both under the gate.</summary>
    private sealed class Job(ExportRequest request)
    {
        public ExportRequest Request { get; } = request;
        public CancellationTokenSource Stop { get; } = new();
        public Stopwatch Drawing { get; } = new();
        public bool Taken { get; set; }
        public bool Waiting { get; set; }
        public ExportPlan? Plan { get; set; }
        public ExportChanges? Changes { get; set; }
        public bool Drew { get; set; }
        public long Done { get; set; }
        public ExportResult? Result { get; set; }
    }

    public LowerThirdExportService(ShowLog journal, bool desk, Func<bool> isLive)
    {
        _journal = journal;
        _desk = desk;
        _isLive = isLive;
    }

    /// <summary>The export as it stands; swapped on the desk's thread.</summary>
    public ExportStatus Status { get; private set; } = ExportStatus.None;

    /// <summary>The last plan asked for with <see cref="Ask"/>, with what stands in the set's place; null until it is made, and when it could not be.</summary>
    public ExportPlan? Looked { get; private set; }

    /// <summary>A plan has been asked for and is not made.</summary>
    public bool Looking { get; private set; }

    /// <summary>An export or an errand is under way.</summary>
    public bool Busy => Status.Running || Beside is not null;

    /// <summary>The show is live: no export starts, one under way holds, and no plan is made.</summary>
    public bool Live { get; private set; }

    /// <summary>There is no work and no thread for it.</summary>
    public bool Idle
    {
        get
        {
            lock (_gate) return _worker is null;
        }
    }

    /// <summary>Raised on the desk's thread when any of the above but the thread changed.</summary>
    public event Action? Changed;

    /// <summary>Reads whether the show is live again: called whenever the stack or the outputs may have changed.</summary>
    public void Follow()
    {
        if (_closed) return;
        var live = _isLive();
        if (live == Live) return;
        Live = live;
        if (live)
        {
            _clear.Reset();
            ForgetAll();
        }
        else
        {
            _clear.Set();
        }
        Changed?.Invoke();
    }

    /// <summary>Why no export starts now, or null. <paramref name="live"/> says what the work would do to a live show.</summary>
    public string? Refusal(string live = LiveWords)
    {
        if (!_desk) return "only the desk exports";
        if (_closed) return "the desk is closing";
        if (Status.Running) return "an export is under way: wait for it, or cancel it";
        if (Beside is { } other) return $"{other.Under}: wait for it, or stop it";
        return _isLive() ? LivePolicy.Refusal(live, armed: true, outputsLive: true) : null;
    }

    /// <summary>Starts an export of the show as it is at this moment. Null when it started, else why not; the plan's own refusals are the ended export's.</summary>
    public string? Start(ExportRequest request)
    {
        if (Refusal() is { } refusal) return refusal;
        ForgetAll();
        lock (_gate)
        {
            _job = new Job(request.Copy());
            Wake();
        }
        Show();
        return null;
    }

    /// <summary>Stops the export under way between two pictures, waiting or not. Nothing of it is kept.</summary>
    public void Cancel()
    {
        if (!Status.Running) return;
        Job? job;
        lock (_gate) job = _job;
        job?.Stop.Cancel();
        Show();
    }

    /// <summary>Asks for the plan of a request, in place of any asked for before it. Nothing is written. It is not made while the show is live or anything is under way.</summary>
    public void Ask(ExportRequest request)
    {
        Forget();
        if (!MayLook) return;
        var asked = request.Copy();
        Looking = true;
        Ask(OfASet, stop =>
        {
            var plan = PlanOf(asked, stop);
            return () =>
            {
                Looked = plan;
                Looking = false;
            };
        });
        Changed?.Invoke();
    }

    /// <summary>The plan asked for is wanted no more, and the last one made is of something else.</summary>
    public void Forget()
    {
        Forget(OfASet);
        Looking = false;
        Looked = null;
    }

    // ---- the worker ----------------------------------------------------------------------------------

    /// <summary>Under the gate: the thread is started when there is none.</summary>
    private void Wake()
    {
        if (_worker is not null) return;
        _worker = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "lower-third-export" };
        _worker.Start();
    }

    private void Work()
    {
        while (true)
        {
            Job? job;
            Errand? errand;
            Look? look = null;
            lock (_gate)
            {
                job = _job is { Taken: false } ? _job : null;
                errand = job is null && _errand is { Taken: false } ? _errand : null;
                if (job is not null) job.Taken = true;
                else if (errand is not null) errand.Taken = true;
                else if (Array.FindIndex(_looks, l => l is not null) is >= 0 and var subject)
                {
                    look = _looking[subject] = _looks[subject];
                    _looks[subject] = null;
                }
                else
                {
                    _worker = null;
                    return;
                }
            }
            if (job is not null) Export(job);
            else if (errand is not null) Run(errand);
            else Make(look!);
        }
    }

    private ExportPlan? PlanOf(ExportRequest request, CancellationToken stop)
    {
        try
        {
            var plan = LowerThirdExport.Plan(request, _sizes, stop.ThrowIfCancellationRequested, look: true);
            return plan.There?.Against is { } against ? plan.Refused(ExportMatter.Place, against) : plan;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"An export of lower thirds could not be planned: {ex.GetType().Name}.");       // its message may hold a path
            return null;
        }
    }

    private void Export(Job job)
    {
        ExportResult result;
        var stop = job.Stop.Token;
        try
        {
            var plan = LowerThirdExport.Plan(job.Request, _sizes, () => Hold(job, stop));
            lock (_gate) job.Plan = plan;
            Say();
            result = LowerThirdExport.Run(plan, new Progress(this, job), token =>
            {
                Hold(job, token);
                job.Drawing.Start();
                if (job.Drew) return;
                lock (_gate) job.Drew = true;
                Say();
            }, stop, beforeFile: token => Hold(job, token), found: changes =>
            {
                lock (_gate) job.Changes = changes;
                Say();
            });
        }
        catch (OperationCanceledException)
        {
            result = new ExportResult(ExportOutcome.Cancelled, "", "stopped before a picture was drawn");
        }
        catch (Exception ex)
        {
            result = new ExportResult(ExportOutcome.Failed, "", $"it ended on something it does not know: {ex.GetType().Name}", Why: ex.GetType().Name);
        }
        // here and not on the desk's thread: an export the desk's exit stops has its row too
        var words = ExportWords.Row(job.Plan, result, job.Done);
        _journal.Record(ActionOrigin.Desk.Label, "LowerThirdExport", ExportWords.Target(job.Plan), result.Outcome.ToString(), words);
        Log.Info($"Lower thirds as files, {result.Outcome}: {words}.");
        lock (_gate) job.Result = result;
        Say();
    }

    /// <summary>Holds for as long as the show is live; a stop ends the wait.</summary>
    private void Hold(Job job, CancellationToken stop)
    {
        Hold("Lower thirds as files", waiting =>
        {
            if (waiting) job.Drawing.Stop();
            lock (_gate) job.Waiting = waiting;
            Say();
        }, stop);
    }

    /// <summary>The one wait for the show: <paramref name="told"/> hears its beginning and its end, and nothing where the show is not live.</summary>
    private void Hold(string what, Action<bool> told, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (_clear.IsSet) return;
        told(true);
        Log.Info($"{what}: waiting, the show is live.");
        try
        {
            while (!_clear.IsSet) _clear.Wait(stop);
        }
        finally
        {
            told(false);
        }
    }

    private sealed class Progress(LowerThirdExportService service, Job job) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            lock (service._gate) job.Done = value.Done;
            service.Say();
        }
    }

    /// <summary>Asks the desk's thread to read the export: one read on its way at a time, however much there is to say.</summary>
    private void Say()
    {
        if (Interlocked.Exchange(ref _posted, 1) == 1) return;
        UiThread.Post(() =>
        {
            Interlocked.Exchange(ref _posted, 0);
            Show();
        });
    }

    // ---- the desk's thread -----------------------------------------------------------------------------

    private void Show()
    {
        if (_closed) return;
        lock (_gate)
        {
            if (_job is not { } job) return;
            var phase = job.Result is not null ? ExportPhase.Ended
                : job.Stop.IsCancellationRequested ? ExportPhase.Stopping
                : job.Waiting ? ExportPhase.Waiting
                : job.Plan is null ? ExportPhase.Planning
                : job.Drew || job.Changes is null or { IsNew: true } ? ExportPhase.Drawing : ExportPhase.Copying;
            Status = new ExportStatus(phase, job.Plan, job.Done, LeftOf(job), job.Result) { Changes = job.Changes };
        }
        Changed?.Invoke();
    }

    private static TimeSpan? LeftOf(Job job)
    {
        if (job.Plan is not { } plan || job.Result is not null) return null;
        var left = ExportList.ToMake(plan, job.Changes) - job.Done;
        var drawing = job.Drawing.Elapsed;
        if (job.Done > 0 && drawing >= PaceAfter) return drawing / job.Done * left;
        // by the picture: the set may have changed between the plan's look and the lock
        return plan.Estimate is { Files: > 0 } estimate ? TimeSpan.FromSeconds(estimate.Seconds / estimate.Files * left) : null;
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        ForgetAll();
        Thread? worker;
        lock (_gate)
        {
            _job?.Stop.Cancel();
            _errand?.Stop.Cancel();
            worker = _worker;
        }
        Changed = null;
        if (worker is not null && !worker.Join(CloseWait))
        {
            Log.Warn("The desk closed while a picture of an export or a package was being made: the next of that name removes what is left of it.");
            return;                                                    // the thread still looks at the signal
        }
        _clear.Dispose();
    }
}
