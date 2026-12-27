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
    /// <summary>What a package that every byte agrees of has for this desk: its titles or why they are not taken, and the faces of its pictures that are not on this machine.</summary>
    private sealed record Titles(PackageTitlesFile? File, string Why, IReadOnlyList<PackageFont> NotHere)
    {
        public PackageStatus Into(PackageStatus s) => s with { Titles = File, TitlesWhy = Why, FacesNotHere = NotHere };
    }

    private static readonly Titles NoTitles = new(null, "", []);

    private Titles TitlesOf(string folder, PackageChecked? check, LowerThirdExportService.Errand errand)
    {
        if (check is not { State: PackageState.Valid, Manifest: { } manifest }) return NoTitles;
        try
        {
            lane.Hold(errand);
            var (titles, why) = PackageTitlesFile.Open(folder, manifest);
            return new Titles(titles, why, titles is null ? [] : TitlePackage.NotHere(manifest.Fonts));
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
                    why = taken.Refusal;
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
            return s => s with { Taken = why.Length > 0 ? null : taken, TakeTrouble = why, Said = said };
        });
    }

    private TitlesTaking OnTheDesk(Func<TitlesTaking> take, LowerThirdExportService.Errand errand)
    {
        while (true)
        {
            lane.Hold(errand);
            var asked = new Asked(() => lane.Live ? null : take());
            UiThread.Post(asked.Answer);
            if (asked.Wait(errand.Stop.Token) is { } taken) return taken;     // the show went live before the desk came to it: it is asked again afterwards
        }
    }

    /// <summary>One thing the desk's thread does for the worker, or never: a desk that closes gives it up, and it is not begun then.</summary>
    private sealed class Asked(Func<TitlesTaking?> work)
    {
        private readonly object _gate = new();
        private bool _begun, _over, _givenUp;
        private TitlesTaking? _answer;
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

        public TitlesTaking? Wait(CancellationToken stop)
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
