using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

public enum PackageStage
{
    /// <summary>The set's files, each read, held to the set's list and written again.</summary>
    Copying,
    /// <summary>The titles, their pictures and the contact sheet.</summary>
    Drawing,
    /// <summary>Every byte that was written, read back.</summary>
    Checking,
}

public readonly record struct PackageStep(PackageStage Stage, long Done, long Of);

/// <summary>What became of a package. <paramref name="Why"/> is a failure's kind with nobody and no file named, for the rows that are kept.</summary>
/// <param name="Hash">The package's identity; "" where none was made.</param>
/// <param name="Check">What the reading back of every byte found, of the package that was made; null where none was.</param>
public sealed record PackageResult(ExportOutcome Outcome, string Folder, string Words, string Hash = "", long Files = 0, long Bytes = 0, string Why = "", PackageChecked? Check = null);

/// <summary>The contact sheet of a package, from its own files.</summary>
/// <param name="file">A file of the package by its path in it, as it lies on the disk.</param>
/// <param name="into">Where the pages go.</param>
/// <param name="before">To be called before each picture: it may hold there, or stop by throwing.</param>
public delegate PackageSheet PackageSheetWriter(Func<string, byte[]> file, IExportFiles into, Action before);

/// <summary>
/// Makes the folder of a package. It is made beside its place under a name that says it is under way, read back whole, and only then given
/// its own: a folder of that name was found to be as its list says, once. Nothing is replaced, nothing of the set is touched, and nothing
/// but what an earlier making of this same name left half done is ever removed.
/// </summary>
public sealed partial class PackageFolder : IExportFiles, IDisposable
{
    /// <summary>How many files go by between two looks at the room left: another program may be filling the disk.</summary>
    private const int RoomEvery = 50;

    private static readonly byte[] BeginWords = System.Text.Encoding.UTF8.GetBytes("Patterns was making a package here. The next making of this package removes this folder.\n");

    private readonly PackagePlan _plan;
    private readonly ExportDisk _disk;
    private readonly Action _before;
    private readonly Action<PackageStep>? _progress;
    private readonly string _part;
    private readonly List<PackageFile> _written = new();
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal);
    private readonly List<string> _left = new();
    private readonly List<string> _kept = new();
    private readonly ExportFilesHash _hash = new();
    private byte[] _buffer = [];
    private IDisposable? _lock;
    private bool _open;

    private PackageFolder(PackagePlan plan, ExportDisk disk, Action? before, Action<PackageStep>? progress)
    {
        _plan = plan;
        _disk = disk;
        _before = before ?? (() => { });
        _progress = progress;
        _part = ExportFolder.Beside(plan.Folder, plan.Name, "part");
    }

    /// <summary>
    /// Makes the package of a plan. <paramref name="png"/> gives a picture of the titles and <paramref name="sheet"/> writes the contact
    /// sheet. <paramref name="before"/> is asked before each file that is copied, drawn from or checked: it may hold the disk back, and it stops
    /// the making by throwing <see cref="OperationCanceledException"/>. Never throws for what a disk or a picture can do.
    /// </summary>
    public static PackageResult Make(PackagePlan plan, Func<string, byte[]> png, PackageSheetWriter sheet, ExportDisk? disk = null, Action? before = null, Action<PackageStep>? progress = null)
    {
        if (!plan.Ready) return new PackageResult(ExportOutcome.Refused, "", plan.Refusals[0].Words);
        using var folder = new PackageFolder(plan, disk ?? ExportDisk.Real, before, progress);
        try
        {
            if (folder.Refusal() is { } refusal) return folder.Ended(ExportOutcome.Refused, refusal);
            folder.Start();
            if (folder.Copy() is { } spoiled) return folder.Ended(ExportOutcome.Refused, spoiled);
            return folder.Finish(folder.Draw(png, sheet));
        }
        catch (OperationCanceledException)
        {
            return folder.Ended(ExportOutcome.Cancelled, "stopped");
        }
        catch (ExportDrawException ex)
        {
            return folder.Ended(ExportOutcome.Failed, ex.Message, "a picture did not open or draw whole");
        }
        catch (IOException ex)
        {
            var full = ExportDisk.IsFull(ex);
            return folder.Ended(ExportOutcome.Failed, full ? "the disk is full" : ex.Message, full ? "the disk is full" : "the disk did not take or give a file");
        }
        catch (UnauthorizedAccessException ex)
        {
            return folder.Ended(ExportOutcome.Failed, ex.Message, "the folder may not be written to");
        }
    }

    // ---- before ------------------------------------------------------------------------------------

    /// <summary>Takes the lock, clears what a crash left of this very package, and says why it cannot be made here; null when it can. The place is looked at before anything is made in it.</summary>
    private string? Refusal()
    {
        if (PackagePlace.Against(_plan.Folder) is { } inside) return inside;
        _disk.MakeFolder(_plan.Folder);
        if (ExportFolder.NotTheLock(_plan.Folder, _plan.Name) is { } other) return other;
        _lock = _disk.Lock(ExportFolder.LockOf(_plan.Folder, _plan.Name));
        if (_lock is null) return $"'{_plan.Name}' is being made by another program";
        foreach (var left in ExportFolder.Leftovers(_plan.Folder, _plan.Name, "part")) Remove(left);
        return Taken() ?? (_disk.FreeBytes(_plan.Folder) is { } free && free < ExportLimits.Room(_plan.Bytes) ? ExportPlan.NoRoom(_plan.Bytes, free) : null);
    }

    private string? Taken() => PackagePlace.Taken(PackagePlace.Releases(_plan.Folder, _plan.SetName), _plan.Release);

    private void Start()
    {
        _open = true;                                             // from here there may be something to remove
        _disk.MakeFolder(_part);
        _disk.Write(Path.Combine(_part, PackageManifest.Begin), BeginWords);
    }

    // ---- while it is made --------------------------------------------------------------------------------

    /// <summary>
    /// The set, file by file, as its list was when the plan was made. Each file is hashed from the bytes that are written, so a set that
    /// somebody else replaces or retouches meanwhile is found out and never mixed.
    /// </summary>
    private string? Copy()
    {
        var (told, done) = (_plan.Told!.Record, 0L);
        void Take(string path)
        {
            _before();
            var bytes = _disk.Read(ExportDisk.Below(_plan.Set, path), ref _buffer, out _);
            _hash.Add(path, bytes);
            Write($"{PackageMedia.Folder}/{path}", bytes);
            _progress?.Invoke(new PackageStep(PackageStage.Copying, ++done, told.Files.Count));
        }
        string? Spoiled(string hash, string what) => _hash.Taken() == hash ? null : $"{what} of '{_plan.SetName}' is not as it was written, or the set was made again meanwhile: export it again first";

        foreach (var (output, made) in told.Outputs)
        {
            foreach (var (path, _) in made.Pictures) Take(path);
            if (Spoiled(made.Files, $"a picture in '{output}'") is { } picture) return picture;
        }
        Take(ExportMarker.People);
        if (Spoiled(told.Sheet, $"'{ExportMarker.People}'") is { } people) return people;
        Write(PackageMedia.List, _plan.List);
        return null;
    }

    private PackageSheet Draw(Func<string, byte[]> png, PackageSheetWriter sheet)
    {
        var (of, done) = (_plan.Titles!.SourcePictures.Count + 1L, 0L);
        _progress?.Invoke(new PackageStep(PackageStage.Drawing, 0, of));
        Write(PackageReadMe.Name, PackageReadMe.Of(_plan.Media!, _plan.SetName, _plan.Release));
        _plan.Titles.Write(this, path =>
        {
            _before();
            var picture = png(path);
            _progress?.Invoke(new PackageStep(PackageStage.Drawing, ++done, of));
            return picture;
        });
        var pages = sheet(path => _disk.Read(ExportDisk.Below(_part, path), ref _buffer, out _).ToArray(), this, _before);
        _progress?.Invoke(new PackageStep(PackageStage.Drawing, of, of));
        return pages;
    }

    public void Write(string path, ReadOnlySpan<byte> bytes)
    {
        if (_written.Count % RoomEvery == 0 && _disk.FreeBytes(_part) is { } free && free - bytes.Length < ExportLimits.SpareBytes)
        {
            throw new IOException($"the disk has {ExportPlan.Megabytes(free)} MB free, and {ExportPlan.Megabytes(ExportLimits.SpareBytes)} MB is kept for the show");
        }
        for (var at = path.IndexOf('/'); at >= 0; at = path.IndexOf('/', at + 1))
        {
            if (_folders.Add(path[..at])) _disk.MakeFolder(ExportDisk.Below(_part, path[..at]));
        }
        _paths.Add(path);
        _disk.Write(ExportDisk.Below(_part, path), bytes);
        _written.Add(new PackageFile(path, bytes.Length, PackageManifest.HashOf(bytes)));
    }

    /// <summary>The manifest, the whole of it read back, and the package into its place.</summary>
    private PackageResult Finish(PackageSheet sheet)
    {
        var (bytes, refusal) = _plan.Manifest(sheet, _written).Write();
        if (refusal is not null) return Ended(ExportOutcome.Failed, $"no reader would take this package: {refusal.Words}", "the list of the package is none a reader takes");
        _disk.Write(Path.Combine(_part, PackageManifest.Name), bytes);
        _disk.RemoveFile(Path.Combine(_part, PackageManifest.Begin));
        var check = PackageCheck.Whole(_part, at =>
        {
            _before();
            _progress?.Invoke(new PackageStep(PackageStage.Checking, at.Files, at.OfFiles));
        }, _disk);
        if (check.State != PackageState.Valid || check.Hash != PackageManifest.HashOf(bytes)) return Ended(ExportOutcome.Failed, $"it does not read back as it was written ({PackageWords.Of(check)})", "the package did not read back as it was written");
        if (Taken() is { } meanwhile) return Ended(ExportOutcome.Refused, meanwhile);
        _disk.Rename(_part, _plan.Place);
        _open = false;
        var all = _written.Sum(f => f.Size) + bytes.Length;
        return new PackageResult(ExportOutcome.Done, _plan.Place, $"'{_plan.Name}' is made: {ExportWords.Of(_written.Count, "file", "files")}, {ExportPlan.Megabytes(all)} MB, written and read back{Left()}", check.Hash, _written.Count, all, Check: check);
    }

    // ---- after --------------------------------------------------------------------------------------------

    /// <summary>It ended with no package: what was written of it goes, and the words say what is left.</summary>
    private PackageResult Ended(ExportOutcome outcome, string words, string why = "")
    {
        Clear();
        return new PackageResult(outcome, "", (outcome == ExportOutcome.Refused ? words : $"{words}: no package is made") + Left(), Why: why);
    }

    private void Clear()
    {
        if (!_open) return;
        _open = false;
        Remove(_part);
    }

    private string Left()
    {
        static string Named(IEnumerable<string> folders) => string.Join(", ", folders.Select(l => $"'{l}'"));
        return (_left.Count == 0 ? "" : $"; still there and safe to remove: {Named(_left)}")
            + (_kept.Count == 0 ? "" : $"; left as it is, for something in it is not a package's: {Named(_kept)}");
    }

    /// <summary>What a making of a package left, and all in it, what says it is one last. One with anything in it that no making writes is somebody's too, and is left whole and said.</summary>
    private void Remove(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            var found = ExportDisk.Walk(folder);
            if (!found.TrueForAll(IsOfAMaking))
            {
                _kept.Add(Path.GetFileName(folder));
                return;
            }
            var last = new[] { PackageManifest.Name, PackageManifest.Begin };
            foreach (var e in found.Where(e => !e.IsFolder && !last.Contains(e.Path))) _disk.RemoveFile(ExportDisk.Below(folder, e.Path));
            foreach (var e in found.Where(e => e.IsFolder).OrderByDescending(e => e.Path.Length)) _disk.RemoveEmptyFolder(ExportDisk.Below(folder, e.Path));
            foreach (var name in last.Where(n => found.Exists(e => e.Path == n))) _disk.RemoveFile(Path.Combine(folder, name));
            _disk.RemoveEmptyFolder(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _left.Add(Path.GetFileName(folder));
        }
    }

    /// <summary>Something a making writes, by its name and place, or that a system leaves.</summary>
    private bool IsOfAMaking(ExportEntry e)
    {
        if (e.IsLink) return false;
        const string set = PackageMedia.Folder + "/";
        var inSet = e.Path.StartsWith(set, StringComparison.Ordinal) ? e.Path[set.Length..] : "";
        if (e.IsFolder) return e.Path is PackageMedia.Folder or PackageSheets.Folder or "desk" or PackageTitles.PicturesFolder || ExportNames.IsFolderOfASet(inSet);
        return e.Path is PackageManifest.Name or PackageManifest.Begin or PackageManifest.TitlesFile or PackageReadMe.Name || ExportNames.IsPicture(inSet) || inSet is ExportMarker.Name or ExportMarker.People
            || APicture().IsMatch(e.Path) || PackagePath.IsOfASystem(Path.GetFileName(e.Path)) || _paths.Contains(e.Path);
    }

    [GeneratedRegex(@"\A(" + PackageSheets.Folder + "/sheet-[0-9]{3,}|" + PackageTitles.PicturesFolder + @"/[0-9]{4,})\.png\z", RegexOptions.CultureInvariant)]
    private static partial Regex APicture();

    public void Dispose()
    {
        Clear();
        _hash.Dispose();
        _lock?.Dispose();
        _lock = null;
    }
}
