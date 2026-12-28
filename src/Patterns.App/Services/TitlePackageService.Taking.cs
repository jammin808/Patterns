using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Services;
using Patterns.Rendering.LowerThirds.Package;

namespace Patterns.App.Services;

/// <summary>
/// A package's titles taken into the show: read and copied on the export's thread, and put into the show in one press on the desk's, which is
/// the only thread that writes it. Either all of it is there afterwards or nothing.
/// </summary>
public sealed partial class TitlePackageService
{
    /// <summary>What a package that every byte agrees of has for this desk: its titles or why they are not taken, the faces of its pictures that are not on this machine, and what taking them would do.</summary>
    private sealed record Titles(PackageTitlesFile? File, string Why, IReadOnlyList<PackageFont> NotHere, TitlesTaking? Taking = null)
    {
        public PackageStatus Into(PackageStatus s) => s with { Titles = File, TitlesWhy = Why, FacesNotHere = NotHere, Taking = Taking };
    }

    private static readonly Titles NoTitles = new(null, "", []);

    /// <summary>What taking them would do to the show as it is now. The desk's thread makes the copy it is worked out on, and nothing more: a list of a thousand people takes a second and longer.</summary>
    private TitlesTaking? WorkedOut(PackageTitlesFile titles, LowerThirdExportService.Errand errand, bool wait = true)
    {
        if (Into is not { } into) return null;
        var show = wait ? OnTheDesk(() => into.Show().Copy(), errand) : Once(() => into.Show().Copy(), errand);
        return show is null ? null : TitlesTaking.Of(titles, TitlePictures.Places(titles, into.Media), show);
    }

    private Titles TitlesOf(string folder, PackageChecked? check, LowerThirdExportService.Errand errand)
    {
        if (check is not { State: PackageState.Valid, Manifest: { } manifest, Hash: var hash }) return NoTitles;
        try
        {
            lane.Hold(errand);
            var (titles, why) = PackageTitlesFile.Open(folder, manifest, hash, stop: errand.Stop.Token);
            return new Titles(titles, why, titles is null ? [] : TitlePackage.NotHere(manifest.Fonts), titles is null ? null : WorkedOut(titles, errand));
        }
        catch (OperationCanceledException)
        {
            return new Titles(null, "it was stopped before the titles were read: check it again", []);
        }
        catch (Exception ex)
        {
            return new Titles(null, $"the titles ended on something it does not know: {ex.GetType().Name}", []);
        }
    }

    /// <summary>
    /// Copies the pictures of the package that was checked last into <paramref name="media"/> and then has <paramref name="take"/> put its titles into the
    /// show, on the desk's thread and never while the show is live. When it refuses, the pictures that were copied are taken away again.
    /// </summary>
    public string? Take(string media, Func<TitlesTaking> take, IEnumerable<string> people)
    {
        var (folder, seen, titles) = (Status.Folder, Status.Check, Status.Titles);
        if (seen is not { State: PackageState.Valid } || titles is null) return "check the package first, every byte of it";
        if (media.Length == 0) return "this show has no media folder to copy the pictures into";
        var names = people.ToList();
        return Begin(PackageWork.Taking, "a package's titles are being taken in", s => s with { Trouble = "", Taken = null }, errand =>
        {
            TitlePictures? pictures = null;
            TitlesTaking? taken = null;
            var (outcome, why) = ("Refused", "");
            try
            {
                pictures = TitlePackage.Pictures(folder, titles, media, () => lane.Hold(errand));
                why = pictures.Trouble;
                if (why.Length == 0)
                {
                    taken = OnTheDesk(take, errand);
                    why = taken.Nothing && pictures.Made == 0 ? $"all of it is here already, its title as {NameChecks.Quoted(taken.Design)}" : taken.Refusal;
                }
            }
            catch (OperationCanceledException)
            {
                (outcome, why) = ("Cancelled", "it was stopped");
            }
            catch (Exception ex)
            {
                why = $"it ended on something it does not know: {ex.GetType().Name}";
            }
            if (why.Length > 0) pictures?.Undo();
            else outcome = "Done";
            var said = Keep("PackageTake", PackageWords.Target(seen, names), outcome, $"{(why.Length > 0 ? "not taken in" : taken!.Counts(pictures!.Made))}, {PackageManifest.Short(seen.Hash)}");
            var again = Again(titles, errand);
            return s => s with { Taken = why.Length > 0 ? null : taken, TakeTrouble = why, Said = said, Taking = again.Known ? again.Taking : s.Taking };
        });
    }

    /// <summary>
    /// What another press would do; not known when this one was stopped, and then what was said before stands. It waits for no show: the edit is done, and
    /// the page says so though the show went live as it was made.
    /// </summary>
    private (bool Known, TitlesTaking? Taking) Again(PackageTitlesFile titles, LowerThirdExportService.Errand errand)
    {
        try
        {
            return (true, WorkedOut(titles, errand, wait: false));
        }
        catch (OperationCanceledException)
        {
            return (false, null);
        }
        catch (Exception ex)
        {
            Log.Warn($"What a package's titles would do to the show could not be worked out: {ex.GetType().Name}.");       // its message may hold a name
            return (true, null);
        }
    }

    private T OnTheDesk<T>(Func<T> work, LowerThirdExportService.Errand errand) where T : class
    {
        while (true)
        {
            lane.Hold(errand);
            if (Once(work, errand) is { } done) return done;               // the show went live before the desk came to it: it is asked again afterwards
        }
    }

    /// <summary>The same, and null where the show is live when the desk comes to it.</summary>
    private T? Once<T>(Func<T> work, LowerThirdExportService.Errand errand) where T : class
    {
        var asked = new Asked<T>(() => lane.Live ? null : work());
        UiThread.Post(asked.Answer);
        return asked.Wait(errand.Stop.Token);
    }

    /// <summary>One thing the desk's thread does for the worker, or never: a desk that closes gives it up, and it is not begun then.</summary>
    private sealed class Asked<T>(Func<T?> work) where T : class
    {
        private readonly object _gate = new();
        private bool _begun, _over, _givenUp;
        private T? _answer;
        private Exception? _failed;

        public void Answer()
        {
            lock (_gate)
            {
                if (_givenUp) return;
                _begun = true;
            }
            try
            {
                _answer = work();
            }
            catch (Exception ex)
            {
                _failed = ex;                                                  // the worker says it, as it does its own
            }
            lock (_gate)
            {
                _over = true;
                Monitor.PulseAll(_gate);
            }
        }

        public T? Wait(CancellationToken stop)
        {
            using var stopped = stop.Register(() =>
            {
                lock (_gate) Monitor.PulseAll(_gate);
            });
            lock (_gate)
            {
                while (!_over)
                {
                    if (stop.IsCancellationRequested && !_begun)
                    {
                        _givenUp = true;
                        throw new OperationCanceledException(stop);
                    }
                    Monitor.Wait(_gate);
                }
            }
            return _failed is null ? _answer : throw new InvalidOperationException(_failed.GetType().Name, _failed);
        }
    }
}
