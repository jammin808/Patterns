using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Export;

namespace Patterns.App.Services;

/// <summary>
/// The desk's other work with whole folders of files, on the export's one thread and by its rules: one thing at a time, none
/// begun while the show is live, what is under way held until the show is over, and nothing of it on the desk's thread.
/// </summary>
public sealed partial class LowerThirdExportService
{
    /// <summary>What the page has a look at: the set, and the package of it. Each has its own latest question.</summary>
    internal const int OfASet = 0, OfAPackage = 1;

    private const int Subjects = 2;

    private Errand? _errand;

    /// <summary>The pictures the worker has opened before. For its own thread alone.</summary>
    internal ExportPictureSizes Sizes => _sizes;

    /// <summary>The desk is closing.</summary>
    internal bool Closed => _closed;

    /// <summary>One look for the page, off the desk's thread. What <see cref="Make"/> gives back is done on the desk's, if the look is still wanted then.</summary>
    private sealed record Look(int Subject, Func<CancellationToken, Action> Make, CancellationTokenSource Stop);

    /// <summary>One piece of other work. It is over once <see cref="Work"/> has returned; its fields are read and written under the service's gate.</summary>
    /// <param name="under">What is under way, as a refusal says it: "a package is being made".</param>
    /// <param name="work">The work, which throws <see cref="OperationCanceledException"/> or ends by itself when it is stopped, and never throws anything else.</param>
    /// <param name="changed">Called from any thread when it began to wait, went on, or is over.</param>
    internal sealed class Errand(string under, Action<Errand> work, Action changed)
    {
        public string Under { get; } = under;
        public CancellationTokenSource Stop { get; } = new();
        internal Action<Errand> Work { get; } = work;
        internal Action Changed { get; } = changed;
        internal bool Taken { get; set; }
        internal bool Over { get; set; }
        public bool Waiting { get; internal set; }
    }

    /// <summary>The errand that is not over, or null.</summary>
    internal Errand? Beside
    {
        get
        {
            lock (_gate) return _errand is { Over: false } ? _errand : null;
        }
    }

    /// <summary>Starts an errand; null when it did, else why not.</summary>
    internal string? Start(Errand errand)
    {
        if (Refusal() is { } refusal) return refusal;
        ForgetAll();
        lock (_gate)
        {
            _errand = errand;
            Wake();
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>For the errand's own thread: holds for as long as the show is live, and throws for a stop.</summary>
    internal void Hold(Errand errand) => Hold("A package of lower thirds", waiting =>
    {
        lock (_gate) errand.Waiting = waiting;
        errand.Changed();
    }, errand.Stop.Token);

    private void Run(Errand errand)
    {
        try
        {
            errand.Work(errand);
        }
        catch (OperationCanceledException)
        {
            // it was stopped, and has said so itself where there was something to say
        }
        lock (_gate) errand.Over = true;
        errand.Changed();
        UiThread.Post(() => Changed?.Invoke());                          // the page may ask again
    }

    /// <summary>A look may be taken: at the desk, with nothing under way and the show not live.</summary>
    internal bool MayLook => _desk && !_closed && !Live && !Busy;

    /// <summary>Asks for a look in place of any before it at the same subject.</summary>
    internal void Ask(int subject, Func<CancellationToken, Action> make)
    {
        lock (_gate)
        {
            _looks[subject] = new Look(subject, make, new CancellationTokenSource());
            Wake();
        }
    }

    /// <summary>The look at this subject that was asked for is wanted no more.</summary>
    internal void Forget(int subject)
    {
        lock (_gate)
        {
            _looks[subject] = null;
            _looking[subject]?.Stop.Cancel();
            _looking[subject] = null;
        }
    }

    private void ForgetAll()
    {
        Forget();
        Forget(OfAPackage);
    }

    private void Make(Look look)
    {
        Action done;
        try
        {
            done = look.Make(look.Stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;                                                      // another was asked for, or none is wanted
        }
        UiThread.Post(() =>
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_looking[look.Subject], look)) return;
                _looking[look.Subject] = null;
            }
            done();
            Changed?.Invoke();
        });
    }
}
