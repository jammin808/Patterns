using System.Globalization;
using Avalonia.Threading;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.Services;

/// <summary>
/// Keeps the desk's answer to "does every name draw and fit" level with the show. A publish that moved the
/// lower thirds, the brand kit or a cue stack, another design selected, the sandbox opening or closing, and
/// the air's lower third leaving by itself while the sandbox is open each ask for a read, a moment after the
/// last of them. A read asks only of the texts no read before it did, runs on a worker over the published
/// snapshots, one at a time, and one the show has overtaken is given up. The finished report is swapped on
/// the desk's thread; every reader takes it from here, with how it stands to the show, and none measures.
/// </summary>
public sealed class NameCheckService : IDisposable
{
    /// <summary>How long the show is left alone before it is read: a name being typed is read when the typing stops.</summary>
    public static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(120);

    /// <summary>How long one read may run before the log says so, once: past any show's, so it is a font lookup that hangs.</summary>
    public static readonly TimeSpan LateAfter = TimeSpan.FromMinutes(1);

    private static readonly string[] Sections = { nameof(ShowState.LowerThirds), nameof(ShowState.Brand), nameof(ShowState.Stacks) };

    private readonly SnapshotBus _bus;
    private readonly bool _reads;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _leaves;
    private readonly DispatcherTimer _late;
    private Func<TextAsk, TextVerdict>? _ask;
    private NameAnswers _answers = new();
    private string _selected = "";
    private bool _sandboxed;
    private bool _running;
    private bool _again;
    private bool _failed;
    private bool _threw;
    private int _wanted;
    private bool _closed;

    /// <param name="reads">Whether this role reads at all: one that keeps no lower thirds of its own has no report.</param>
    public NameCheckService(SnapshotBus bus, bool reads)
    {
        _bus = bus;
        _reads = reads;
        _timer = DeskTimers.Make(Settling);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            Start();
        };
        _leaves = DeskTimers.Make(Settling);
        _leaves.Tick += (_, _) =>
        {
            _leaves.Stop();
            Want();
        };
        _late = DeskTimers.Make(LateAfter);
        _late.Tick += (_, _) =>
        {
            _late.Stop();
            Log.Warn(string.Create(CultureInfo.InvariantCulture, $"The lower thirds' names have been read for {_late.Interval.TotalSeconds:0.#} s and the read has not come back — the Super Check does not say they draw until it does."));
        };
        if (!reads) return;
        _bus.SectionsPublished += OnPublished;
        Want();
    }

    /// <summary>The last finished read; null before the first, on a build with no probe, while the last one failed, and until another show has been read.</summary>
    public NameReport? Report { get; private set; }

    /// <summary>Raised on the desk's thread when a read has finished and <see cref="Report"/> is its answer.</summary>
    public event Action? Changed;

    /// <summary>Raised on the desk's thread when a read has been asked for: <see cref="Report"/> is of the show before it until <see cref="Changed"/>.</summary>
    public event Action? Asked;

    /// <summary>No read is waiting or running: the report is the show's as it stands.</summary>
    public bool Settled => !_timer.IsEnabled && !_running && !_again;

    /// <summary>How <see cref="Report"/> stands to the show; level on a role that never reads and on a build with no probe, which have nothing to wait for.</summary>
    public NameStanding Standing => !_reads || Ask is null ? NameStanding.Level : !Settled ? NameStanding.Reading : _failed ? NameStanding.Failed : NameStanding.Level;

    /// <summary>The time one read is given before the log speaks of it (<see cref="LateAfter"/>); a test's is shorter.</summary>
    public TimeSpan Late { get => _late.Interval; set => _late.Interval = value; }

    /// <summary>The probe; the render module's unless a test hands in its own, which asks for a read.</summary>
    public Func<TextAsk, TextVerdict>? Ask
    {
        get => _ask ?? TextProbe.Ask;
        set
        {
            _ask = value;
            _answers = new NameAnswers();                                              // another probe's answers are not this one's
            Want();
        }
    }

    /// <summary>The design the page has selected: everybody is read in it too.</summary>
    public string SelectedDesignId
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Want();
        }
    }

    /// <summary>The show under the desk is another one: what was found in the last is not said of it, and it is read.</summary>
    public void Forget()
    {
        Report = null;
        Want();
    }

    private void OnPublished(ShowState root, HashSet<string>? dirty)
    {
        var sandboxed = _bus.Sandbox is not null;
        if (sandboxed == _sandboxed && dirty is not null && !dirty.Overlaps(Sections)) return;
        _sandboxed = sandboxed;
        Want();
    }

    private void Want()
    {
        if (_closed || !_reads) return;
        Interlocked.Increment(ref _wanted);
        _leaves.Stop();
        _timer.Stop();
        _timer.Start();
        Asked?.Invoke();
    }

    private void Start()
    {
        if (_closed) return;
        if (_running)
        {
            _again = true;
            return;
        }
        _running = true;
        _again = false;
        _late.Start();
        // The pair is one generation of the programme and the sandbox; both are published copies nobody writes.
        var pair = _bus.Pair;
        var air = pair.Current.State;
        var edited = pair.Sandbox?.State ?? air;
        var (selected, ask, answers, mine, now) = (_selected, Ask, _answers, Volatile.Read(ref _wanted), ShowClock.UtcNow);
        // Apart, the air's own words are read while they are on screen; no publish marks the moment a timed design has left.
        var gone = pair.Sandbox is null ? null : LowerThirdClock.GoneAt(air.LowerThirds, now);
        _ = Task.Run(() =>
        {
            NameReport? report = null;
            Exception? fault = null;
            try
            {
                report = NameChecks.Read(edited, air, selected, now, ask, () => Volatile.Read(ref _wanted) != mine, answers);
            }
            catch (Exception ex)
            {
                fault = ex;
            }
            UiThread.Post(() => Finish(report, fault, mine, gone));
        });
    }

    private void Finish(NameReport? report, Exception? fault, int mine, DateTime? gone)
    {
        _running = false;
        _late.Stop();
        if (_closed) return;
        if (fault is not null && !_failed) Log.Warn("The lower thirds' names could not be checked — the desk says so until a read succeeds.", fault);
        _failed = fault is not null;
        if (mine == _wanted)
        {
            if (report?.Fault is { } thrown && !_threw) Log.Warn("A lower third's text could not be measured — it is named as one that could not be laid out.", thrown);
            _threw = report?.Fault is not null;
            if (gone is { } at)
            {
                var left = at - ShowClock.UtcNow + Settling;
                _leaves.Interval = left > Settling ? left : Settling;
                _leaves.Start();
            }
            Report = report;
            Changed?.Invoke();
        }
        if (_again) Start();
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        Interlocked.Increment(ref _wanted);
        _timer.Stop();
        _leaves.Stop();
        _late.Stop();
        _bus.SectionsPublished -= OnPublished;
        Changed = null;
        Asked = null;
    }
}
