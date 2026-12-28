using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Patterns.Core.LowerThirds.Package;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>How an export ended.</summary>
public enum ExportOutcome
{
    /// <summary>The set is in its place, whole.</summary>
    Done,
    /// <summary>The set is whole, and under another name: the one before it could not be moved out of its place.</summary>
    Kept,
    /// <summary>It stopped on the way. Whatever set was there is there still.</summary>
    Failed,
    /// <summary>A rule refused it before anything was written.</summary>
    Refused,
    /// <summary>It was told to stop.</summary>
    Cancelled,
    /// <summary>The set that is there is, to the byte, the one asked for: it was read, and nothing was written.</summary>
    Unchanged,
}

/// <summary>
/// How an export ended and where. <paramref name="Folder"/> is where the finished set is, "" when there is none.
/// <paramref name="Words"/> are the operator's and may name a person or a path; <paramref name="Why"/> says what stopped a
/// failed one and names neither.
/// </summary>
public sealed record ExportResult(ExportOutcome Outcome, string Folder, string Words, long Files = 0, long Bytes = 0, string Why = "")
{
    /// <summary>What it made, kept and left out against the set that was there; null when it was refused before that was known.</summary>
    public ExportChanges? Changes { get; init; }
}

/// <summary>
/// The folder a set goes into: whole or not at all, never half. Everything is written to a folder of its own beside the
/// final one and takes its place by a rename once the marker, which lists every file and its size, is on the disk. A folder
/// that is there is replaced only when all of it is ours, and a set stands aside, never away, until the new one is in its
/// place. What of it is still as asked for is copied over and never moved: until the new set stands, the old one is whole.
/// What a crash leaves is put right by the next export of that name, under the same lock.
/// </summary>
public sealed class ExportFolder : IExportFiles, IDisposable
{
    /// <summary>The free room is read before every this many pictures.</summary>
    public const int RoomEvery = 50;

    /// <summary>What Windows and macOS put into a folder somebody looked at. No part of a set, and no reason to keep one.</summary>
    private static readonly string[] Shells = { "Thumbs.db", "desktop.ini", ".DS_Store" };

    /// <summary>What a folder is, seen from an export that wants its name.</summary>
    private enum Standing
    {
        Absent,
        /// <summary>Nothing in it that counts.</summary>
        Empty,
        /// <summary>Exactly what its marker lists.</summary>
        Whole,
        /// <summary>Ours with files gone: a removal that did not end.</summary>
        Short,
        /// <summary>Not ours, or no longer only ours.</summary>
        Foreign,
    }

    private readonly ExportPlan _plan;
    private readonly ExportDisk _disk;
    private readonly Action? _beforeFile;
    private readonly string _part;
    private string _there;
    private readonly Dictionary<string, long> _written = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _read = new(StringComparer.Ordinal);
    private readonly ExportFilesHash _hash = new();
    private string _hashed = "";
    private byte[] _buffer = [];
    private ExportRecord? _record;
    private ExportChanges? _changes;
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal);
    private readonly List<string> _left = new();
    private readonly List<string> _kept = new();
    private readonly List<string> _aside = new();
    private IDisposable? _lock;
    private long _bytes;
    private bool _open;

    private ExportFolder(ExportPlan plan, ExportDisk disk, Action? beforeFile)
    {
        _plan = plan;
        _disk = disk;
        _beforeFile = beforeFile;
        _part = Beside("part");
        _there = plan.SetFolder;
    }

    /// <summary>
    /// Makes the set of a plan: <paramref name="draw"/> writes the pictures of the outputs it is given, and everything else about
    /// the folder is done here, what is kept of the set that is there too. <paramref name="found"/> hears what changes before
    /// anything is read or written. <paramref name="beforeFile"/> is asked before each file that is read or copied: it may hold
    /// the disk back, and it stops the export by throwing. Never throws for what a disk or a drawing can do; the words say what
    /// is there afterwards.
    /// </summary>
    public static ExportResult Make(ExportPlan plan, Action<IExportFiles, IReadOnlyList<ExportOutput>> draw, ExportDisk? disk = null, Action? beforeFile = null, Action<ExportChanges>? found = null)
    {
        if (!plan.Ready) return new ExportResult(ExportOutcome.Refused, "", plan.Refusals[0].Words);
        using var folder = new ExportFolder(plan, disk ?? ExportDisk.Real, beforeFile);
        try
        {
            if (folder.Refusal() is { } refusal) return new ExportResult(ExportOutcome.Refused, "", refusal);
            // compared here, with the place locked: whatever was looked at before may have changed since
            var changes = folder.Compare();
            found?.Invoke(changes);
            var same = folder.IsTheSame();
            if (!same && folder.NoRoom() is { } full) return new ExportResult(ExportOutcome.Refused, "", full) { Changes = changes };
            if (!same) folder.Start();
            if (folder.Bring() is { } spoiled) return folder.Stopped(ExportOutcome.Refused, spoiled);
            if (same) return folder.AsItWas();
            if (changes.Make.Count > 0) draw(folder, changes.Make.Select(c => c.Output).ToList());
            return folder.Finish();
        }
        catch (OperationCanceledException)
        {
            return folder.Stopped(ExportOutcome.Cancelled, "stopped");
        }
        catch (ExportDrawException ex)
        {
            return folder.Stopped(ExportOutcome.Failed, ex.Message, "a title did not draw whole");
        }
        catch (IOException ex)
        {
            var full = ExportDisk.IsFull(ex);
            return folder.Stopped(ExportOutcome.Failed, full ? "the disk is full" : ex.Message, full ? "the disk is full" : "the disk did not take or give a file");
        }
        catch (UnauthorizedAccessException ex)
        {
            return folder.Stopped(ExportOutcome.Failed, ex.Message, "the folder may not be written to");
        }
    }

    // ---- before ------------------------------------------------------------------------------------

    /// <summary>
    /// Why the set of a plan would be refused its place as things stand, or null: what <see cref="Make"/> finds before it
    /// writes, found by looking alone. Nothing is made, moved or locked, so an export under way there is not seen. The room on
    /// the disk is the plan's to say.
    /// </summary>
    public static string? Against(ExportPlan plan) => Looked(plan).Against;

    /// <summary>
    /// <see cref="Against"/>, and what the export would change. <paramref name="read"/> has every file of the set that is there read,
    /// as an export reads them, with <paramref name="beforeFile"/> before each; without it they are known by their names and sizes.
    /// Where the last export died with the set moved aside, that is the set: the next one puts it back first.
    /// </summary>
    public static ExportLook Looked(ExportPlan plan, bool read = false, Action? beforeFile = null)
    {
        if (plan.Folder.Length == 0) return new ExportLook(null);  // the plan is refused for having none
        try
        {
            for (var at = plan.Folder; at is not null && !Directory.Exists(at); at = Path.GetDirectoryName(at))
            {
                if (File.Exists(at)) return new ExportLook($"'{Path.GetFileName(at)}' is a file, and no folder can be made in it");
            }
            if ((PackagePlace.InAPackage(plan.SetFolder) ?? NotTheLock(plan) ?? NoPlace(plan)) is { } against) return new ExportLook(against);
            if (!plan.Ready) return new ExportLook(null);
            using var folder = new ExportFolder(plan, ExportDisk.Real, beforeFile);
            if (Directory.Exists(plan.Folder) && folder.Leftovers("old").Find(folder.GoesBack) is { } aside) folder._there = aside;
            folder.Compare();
            if (read && folder.Bring() is { } spoiled) return new ExportLook(spoiled);
            return new ExportLook(null, folder._changes, folder.IsTheSame());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ExportLook(ex.Message);
        }
    }

    private ExportChanges Compare()
    {
        _record = ExportMarker.Record(_there);
        return _changes = ExportChanges.Of(_plan, _record);
    }

    /// <summary>Takes the lock, puts right what a crash left, and says why the set cannot be made here; null when it can.</summary>
    private string? Refusal()
    {
        if (PackagePlace.InAPackage(_plan.SetFolder) is { } package) return package;   // before a folder or a lock is made there
        _disk.MakeFolder(_plan.Folder);
        if (NotTheLock(_plan) is { } other) return other;
        _lock = _disk.Lock(LockOf(_plan.Folder, _plan.SetName));
        if (_lock is null) return $"another export is writing '{_plan.SetName}'";
        PutRight();
        return NoPlace(_plan);
    }

    /// <summary>Why the disk is too full for the set, by what it is thought to need; null when it is not, or nobody can tell. Asked only where something will be written.</summary>
    private string? NoRoom()
        => _plan.Estimate is { } estimate && _disk.FreeBytes(_plan.Folder) is { } free && free < ExportLimits.Room(estimate.Bytes) ? ExportPlan.NoRoom(estimate.Bytes, free) : null;

    /// <summary>The lock of what is made in a folder under a name.</summary>
    internal static string LockOf(string folder, string name) => Path.Combine(folder, name + ".lock");

    private static string? NotTheLock(ExportPlan plan) => NotTheLock(plan.Folder, plan.SetName);

    /// <summary>Why the lock cannot be taken there whoever holds it: something else has its name.</summary>
    internal static string? NotTheLock(string folder, string name)
    {
        var file = new FileInfo(LockOf(folder, name));
        return Directory.Exists(file.FullName) || (file.Exists && (file.Length > 0 || ExportDisk.IsLink(file)))
            ? $"'{file.Name}' is there and is not the export's own: move it, or give the set another name"
            : null;
    }

    /// <summary>Why a folder is not one whole set and nothing else; null when it is.</summary>
    internal static string? NotWhole(string set) => Look(set, out var first) switch
    {
        Standing.Whole => null,
        Standing.Absent => "it is not there",
        Standing.Empty => "it is empty",
        _ => first,
    };

    private static string? NoPlace(ExportPlan plan) => Look(plan.SetFolder, out var first) is Standing.Foreign or Standing.Short ? NotOurs(plan, first) : null;

    private static string NotOurs(ExportPlan plan, string first) => $"the folder '{plan.SetName}' is not only an export's own: {first}. Nothing in it is touched: give the set another name, or move that folder";

    /// <summary>
    /// What an export of this name that died left beside the set: the set it had moved aside goes back when nothing is in
    /// its place, and is removed when a whole one is; a half-written one is removed. Only names that are exactly ours are
    /// looked at, and <see cref="Remove"/> takes away no folder with anything in it that no export writes.
    /// </summary>
    private void PutRight()
    {
        foreach (var old in Leftovers("old"))
        {
            if (GoesBack(old))
            {
                PutBack(old);
                continue;
            }
            var aside = Look(old, out _);
            if (aside == Standing.Empty || (Look(_plan.SetFolder, out _) == Standing.Whole && aside is Standing.Whole or Standing.Short)) Remove(old);
        }
        foreach (var part in Leftovers("part"))
        {
            if (File.Exists(Path.Combine(part, ExportMarker.Begin)) || Look(part, out _) is Standing.Empty or Standing.Whole or Standing.Short) Remove(part);
        }
    }

    /// <summary>The set the last export had moved aside when it died, whole, with nothing in its place: the next one goes by it.</summary>
    private bool GoesBack(string old) => Look(_plan.SetFolder, out _) == Standing.Absent && Look(old, out _) == Standing.Whole;

    private List<string> Leftovers(string what) => Leftovers(_plan.Folder, _plan.SetName, what);

    /// <summary>The folders in a folder named ".name.part-" or ".name.old-" and eight hex digits, and none else.</summary>
    internal static List<string> Leftovers(string folder, string name, string what)
    {
        var head = $".{name}.{what}-";
        var found = new List<string>();
        foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories())
        {
            var tail = dir.Name.StartsWith(head, StringComparison.Ordinal) ? dir.Name[head.Length..] : "";
            if (tail.Length == 8 && tail.All(char.IsAsciiHexDigitLower) && !ExportDisk.IsLink(dir)) found.Add(dir.FullName);
        }
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    /// <summary>What a folder is; <paramref name="first"/> says the first thing in it that is not as a set of ours has it.</summary>
    private static Standing Look(string folder, out string first)
    {
        first = "";
        var dir = new DirectoryInfo(folder);
        if (File.Exists(folder))
        {
            first = "it is a file";
            return Standing.Foreign;
        }
        if (ExportDisk.IsLink(dir))
        {
            first = "it is a link to another place";
            return Standing.Foreign;
        }
        if (!dir.Exists) return Standing.Absent;
        var found = ExportDisk.Walk(folder).Where(e => e.IsLink || e.IsFolder || !Shells.Contains(NameOf(e.Path), StringComparer.OrdinalIgnoreCase)).OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
        if (found.Count == 0) return Standing.Empty;
        var listed = ExportMarker.Read(folder);
        if (listed is null)
        {
            first = File.Exists(Path.Combine(folder, ExportMarker.Name)) ? $"its '{ExportMarker.Name}' is not one this Patterns wrote" : $"'{found[0].Path}' is in it, and no '{ExportMarker.Name}'";
            return Standing.Foreign;
        }
        var folders = listed.Keys.SelectMany(Above).ToHashSet(StringComparer.Ordinal);
        var seen = 0;
        foreach (var e in found)
        {
            if (e.IsLink) first = $"'{e.Path}' is a link to another place";
            else if (e.IsFolder && !folders.Contains(e.Path)) first = $"the folder '{e.Path}' is no part of the set";
            else if (!e.IsFolder && e.Path != ExportMarker.Name)
            {
                if (!listed.TryGetValue(e.Path, out var size)) first = $"'{e.Path}' is no part of the set";
                else if (size != e.Size) first = $"'{e.Path}' is not as it was written";
                else seen++;
            }
            if (first.Length > 0) return Standing.Foreign;
        }
        if (seen == listed.Count) return Standing.Whole;
        var there = found.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
        first = $"'{listed.Keys.Where(p => !there.Contains(p)).Order(StringComparer.Ordinal).First()}' is gone from it";
        return Standing.Short;
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>The folders a file of the set is in: "p0001" and "p0001/1920x1080".</summary>
    private static IEnumerable<string> Above(string path)
    {
        for (var at = path.IndexOf('/'); at >= 0; at = path.IndexOf('/', at + 1)) yield return path[..at];
    }

    // ---- while it is made --------------------------------------------------------------------------------

    private void Start()
    {
        _open = true;                                             // from here there may be something to remove
        _disk.MakeFolder(_part);
        _disk.Write(Path.Combine(_part, ExportMarker.Begin), ExportMarker.BeginWords);
    }

    /// <summary>Everything this plan makes is in the set that is there already, by what the set says of itself: every output, the list of the people and the marker.</summary>
    private bool IsTheSame()
    {
        if (_record is null || _changes!.Make.Count + _changes.Gone.Count > 0) return false;
        using var sheet = new ExportFilesHash();
        sheet.Add(ExportMarker.People, Encoding.UTF8.GetBytes(_plan.PeopleSheet()));
        if (sheet.Taken() != _record.Sheet) return false;
        var hashes = _record.Outputs.ToDictionary(o => o.Key, o => o.Value.Files, StringComparer.Ordinal);
        hashes[ExportMarker.People] = _record.Sheet;
        return _disk.Read(Path.Combine(_there, ExportMarker.Name), ref _buffer, out _).SequenceEqual(ExportMarker.Of(_plan, _record.Files, hashes));
    }

    private ExportResult AsItWas()
        => new(ExportOutcome.Unchanged, _plan.SetFolder, $"nothing changed: '{_plan.SetName}' is as it was", _plan.Files, _record!.Files.Values.Sum()) { Changes = _changes };

    /// <summary>
    /// Reads all of the set that is there and copies what is kept into the new one, before the first picture is drawn. Whoever
    /// changed a picture by hand hears of it whether it would be kept, made again or left out; null when nobody did.
    /// </summary>
    private string? Bring()
    {
        if (_record is null || _record.Outputs.Count == 0) return null;     // no set, or one that does not say what is in its files
        var kept = _open ? _changes!.Kept.Select(o => o.Folder).ToHashSet(StringComparer.Ordinal) : [];
        foreach (var (output, made) in _record.Outputs)
        {
            var copied = kept.Contains(output);
            foreach (var (path, _) in made.Pictures)
            {
                var bytes = Taken(path, out var written);
                if (copied) Put(path, bytes, written);
            }
            if (_hash.Taken() != made.Files) return NotOurs(_plan, $"a picture in '{output}' is not as it was written");
            if (copied) _hashes[output] = made.Files;
        }
        Taken(ExportMarker.People, out _);
        return _hash.Taken() == _record.Sheet ? null : NotOurs(_plan, $"'{ExportMarker.People}' is not as it was written");
    }

    /// <summary>A file of the set that is there, once whoever holds the disk back lets it, in the hash of what is read.</summary>
    private ReadOnlySpan<byte> Taken(string path, out DateTime written)
    {
        _beforeFile?.Invoke();
        var bytes = _disk.Read(ExportDisk.Below(_there, path), ref _buffer, out written);
        _hash.Add(path, bytes);
        _read[path] = written;
        return bytes;
    }

    /// <summary>
    /// What was read of the set that is there and is no longer so: drawing takes time, and a picture retouched meanwhile may
    /// have the size it had. A file is read again only where the time it was written has moved; null when all is as it was.
    /// </summary>
    private string? Retouched()
    {
        if (_read.Count == 0) return null;
        bool Moved(string path) => ExportDisk.Written(ExportDisk.Below(_plan.SetFolder, path)) != _read[path];
        var at = ExportMarker.People;
        try
        {
            foreach (var (output, made) in _record!.Outputs)
            {
                if (!made.Pictures.Any(p => Moved(p.Key))) continue;
                at = output;
                foreach (var (path, _) in made.Pictures) Taken(path, out _);
                if (_hash.Taken() != made.Files) return $"a picture in '{output}' is not as it was written";
            }
            at = ExportMarker.People;
            if (!Moved(at)) return null;
            Taken(at, out _);
            return _hash.Taken() == _record.Sheet ? null : $"'{at}' is not as it was written";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"something in '{at}' was written since it was read, and cannot be read now";
        }
    }

    public void Write(string path, ReadOnlySpan<byte> bytes)
    {
        Put(path, bytes, null);
        Hashed(path, bytes);
    }

    private void Put(string path, ReadOnlySpan<byte> bytes, DateTime? written)
    {
        if (_written.Count % RoomEvery == 0 && _disk.FreeBytes(_part) is { } free && free - bytes.Length < ExportLimits.SpareBytes)
        {
            throw new IOException($"the disk has {ExportPlan.Megabytes(free)} MB free, and {ExportPlan.Megabytes(ExportLimits.SpareBytes)} MB is kept for the show");
        }
        foreach (var above in Above(path))
        {
            if (_folders.Add(above)) _disk.MakeFolder(ExportDisk.Below(_part, above));
        }
        _disk.Write(ExportDisk.Below(_part, path), bytes, written);
        _written.Add(path, bytes.Length);
        _bytes += bytes.Length;
    }

    /// <summary>Takes a file into the hash of its output: the files of one come one after the other, in their order.</summary>
    private void Hashed(string path, ReadOnlySpan<byte> bytes)
    {
        var end = path.LastIndexOf('/');
        var output = end < 0 ? path : path[..end];
        if (output != _hashed) HashedWhole();
        _hashed = output;
        _hash.Add(path, bytes);
    }

    private void HashedWhole()
    {
        if (_hashed.Length > 0) _hashes[_hashed] = _hash.Taken();
        _hashed = "";
    }

    /// <summary>The list of the people, the marker, and the set into its place.</summary>
    private ExportResult Finish()
    {
        var made = _plan.Outputs.SelectMany(_plan.PicturesOf).LongCount(_written.ContainsKey);
        if (made != _plan.Files || _written.Count != made) throw new ExportDrawException($"{Count(made)} of {Count(_plan.Files)} pictures were made");
        Write(ExportMarker.People, Encoding.UTF8.GetBytes(_plan.PeopleSheet()));
        HashedWhole();
        _disk.Write(Path.Combine(_part, ExportMarker.Name), ExportMarker.Of(_plan, _written, _hashes));
        // the marker says from here that the folder is ours; the begin-file never reaches a finished set
        _disk.RemoveFile(Path.Combine(_part, ExportMarker.Begin));
        var final = _plan.SetFolder;
        var place = Look(final, out var first);                    // hours may have gone by since it was looked at
        var before = place == Standing.Whole && _changes is not { Kept.Count: > 0 } ? $", in place of a set of {Of(PeopleIn(final), "person", "people")}" : "";
        if (place is Standing.Foreign or Standing.Short) return KeptBeside(NotOurs(_plan, first));
        if (place == Standing.Whole && Retouched() is { } since) return KeptBeside(NotOurs(_plan, since));
        try
        {
            if (place == Standing.Absent) _disk.Rename(_part, final);
            else Replace(final);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return KeptBeside($"the folder '{_plan.SetName}' could not be moved: a window of files or a player has it open. Close it");
        }
        _open = false;
        return new ExportResult(ExportOutcome.Done, final, $"{Said()} into '{_plan.SetName}'{before}{Left()}", _plan.Files, _bytes) { Changes = _changes };
    }

    /// <summary>How many people a set of ours has: the folders its files are in.</summary>
    private static int PeopleIn(string set)
        => ExportMarker.Read(set) is { } listed ? listed.Keys.Where(p => p.Contains('/', StringComparison.Ordinal)).Select(p => p[..p.IndexOf('/', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal).Count() : 0;

    /// <summary>The set that is there stands aside, the new one takes its place, and only then is the one before it removed.</summary>
    private void Replace(string final)
    {
        var old = Beside("old");
        _disk.Rename(final, old);
        try
        {
            _disk.Rename(_part, final);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PutBack(old);
            throw;
        }
        Remove(old);
    }

    /// <summary>A finished set is not thrown away because its place is taken: it is kept under the next free name.</summary>
    private ExportResult KeptBeside(string why)
    {
        _open = false;
        for (var n = 1; n < 100; n++)
        {
            var name = _plan.SetName + (n == 1 ? " (new)" : $" (new {Count(n)})");
            var at = Path.Combine(_plan.Folder, name);
            if (Directory.Exists(at) || File.Exists(at)) continue;
            try
            {
                _disk.Rename(_part, at);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                break;
            }
            return new ExportResult(ExportOutcome.Kept, at, $"{why}. The finished set is in '{name}': {Said()}{Left()}", _plan.Files, _bytes) { Changes = _changes };
        }
        return new ExportResult(ExportOutcome.Kept, _part, $"{why}. The finished set is in '{Path.GetFileName(_part)}', and the next export of this name removes it: {Said()}{Left()}", _plan.Files, _bytes) { Changes = _changes };
    }

    // ---- after --------------------------------------------------------------------------------------------

    /// <summary>It ended before the set was whole: what was written of it goes, and the words say what is there.</summary>
    private ExportResult Stopped(ExportOutcome outcome, string words, string why = "")
    {
        if (!_open) return new ExportResult(outcome, "", words + Left(), Why: why) { Changes = _changes };
        _open = false;
        Remove(_part);
        var before = Directory.Exists(_plan.SetFolder) ? $"; the set '{_plan.SetName}' that was there is as it was" : "";
        if (outcome == ExportOutcome.Refused) return new ExportResult(outcome, "", words + Left(), Why: why) { Changes = _changes };
        var what = _kept.Contains(Path.GetFileName(_part)) ? "the set is not made" : "no file of this export is kept";
        return new ExportResult(outcome, "", $"{words}: {what}{before}{Left()}", Why: why) { Changes = _changes };
    }

    private string Left()
    {
        static string Named(IEnumerable<string> folders) => string.Join(", ", folders.Select(l => $"'{l}'"));
        var only = _aside.Count > 0 && !Directory.Exists(_plan.SetFolder);
        var left = only ? _left : _left.Concat(_aside).ToList();
        return (only ? $"; the set that was there stands in {Named(_aside)}, and the next export of this name puts it back" : "")
            + (left.Count == 0 ? "" : $"; still there and safe to remove: {Named(left)}")
            + (_kept.Count == 0 ? "" : $"; left as it is, for something in it is not an export's: {Named(_kept)}");
    }

    private string Said() => ExportList.Made(_plan, _changes);

    private static string Of(long n, string one, string many) => ExportWords.Of(n, one, many);

    private static string Count(long n) => ExportWords.Count(n);

    private string Beside(string what) => Beside(_plan.Folder, _plan.SetName, what);

    /// <summary>A name beside what is made that says whose it is and that no other making has.</summary>
    internal static string Beside(string folder, string name, string what)
        => Path.Combine(folder, $".{name}.{what}-{BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)).ToString("x8", CultureInfo.InvariantCulture)}");

    /// <summary>
    /// A folder of ours and all in it, what says it is ours last: a removal that does not end leaves a folder the next one
    /// still knows. One with anything in it that no export writes is somebody's too, and is left whole and said.
    /// </summary>
    private void Remove(string folder) => Try(() =>
    {
        if (!Directory.Exists(folder)) return;
        var found = ExportDisk.Walk(folder);
        if (!found.TrueForAll(IsOfAnExport))
        {
            _kept.Add(Path.GetFileName(folder));
            return;
        }
        var last = new[] { ExportMarker.Name, ExportMarker.Begin };
        foreach (var e in found.Where(e => !e.IsFolder && !last.Contains(e.Path))) _disk.RemoveFile(ExportDisk.Below(folder, e.Path));
        foreach (var e in found.Where(e => e.IsFolder).OrderByDescending(e => e.Path.Length)) _disk.RemoveEmptyFolder(ExportDisk.Below(folder, e.Path));
        foreach (var name in last.Where(n => found.Exists(e => e.Path == n))) _disk.RemoveFile(Path.Combine(folder, name));
        _disk.RemoveEmptyFolder(folder);
    }, folder);

    /// <summary>Something an export writes, by its name and place, or that this one wrote or a shell does.</summary>
    private bool IsOfAnExport(ExportEntry e)
        => !e.IsLink && (e.IsFolder ? ExportNames.IsFolderOfASet(e.Path)
            : ExportNames.IsPicture(e.Path) || e.Path is ExportMarker.Name or ExportMarker.Begin or ExportMarker.People || Shells.Contains(NameOf(e.Path), StringComparer.OrdinalIgnoreCase) || _written.ContainsKey(e.Path));

    /// <summary>What can fail without failing the export; the name of what is left is said.</summary>
    private void Try(Action act, string folder) => Try(act, folder, _left);

    /// <summary>The set that stood aside, into its place again. Where that fails it is all there is of it, for as long as no other set is in its place.</summary>
    private void PutBack(string old) => Try(() => _disk.Rename(old, _plan.SetFolder), old, _aside);

    private static void Try(Action act, string folder, List<string> failed)
    {
        try
        {
            act();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed.Add(Path.GetFileName(folder));
        }
    }

    public void Dispose()
    {
        if (_open)
        {
            _open = false;
            Remove(_part);
        }
        _hash.Dispose();
        _lock?.Dispose();
        _lock = null;
    }
}
