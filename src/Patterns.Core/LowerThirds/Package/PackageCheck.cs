using System.Buffers;
using System.Security.Cryptography;
using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

public enum PackageState
{
    /// <summary>Every file listed is there, every byte of it was read and agrees, and nothing else is there.</summary>
    Valid,
    /// <summary>The names and the sizes agree. No byte was read.</summary>
    Complete,
    /// <summary>It is still being written, or the end of a copy has not arrived: there is no manifest.</summary>
    Unfinished,
    Differs,
    /// <summary>The manifest cannot be trusted as a list.</summary>
    Refused,
    /// <summary>The disk did not answer, which says nothing of the package.</summary>
    Unread,
    Stopped,
}

/// <summary>One thing in the folder that is not as the manifest has it.</summary>
/// <param name="Path">Inside the package, with every mark that could turn a line round a '_'.</param>
public sealed record PackageFinding(string Code, string Path, string Words)
{
    public const string
        Missing = "missing",
        Extra = "extra",
        Size = "size",
        Hash = "hash",
        /// <summary>A name that stands for something elsewhere: named, and never followed.</summary>
        Link = "link",
        /// <summary>Its length or its time changed while the package was read.</summary>
        Moved = "moved";
}

/// <summary>How far a check is.</summary>
public readonly record struct PackageProgress(int Files, int OfFiles, long Bytes, long OfBytes);

/// <summary>What a check found.</summary>
public sealed record PackageChecked
{
    public required PackageState State { get; init; }

    /// <summary>The package's identity: of the manifest's bytes as they were read, whatever they say; "" where none were.</summary>
    public string Hash { get; init; } = "";

    /// <summary>Null where it could not be read or was refused.</summary>
    public PackageManifest? Manifest { get; init; }

    public PackageRefusal? Refusal { get; init; }

    /// <summary>The first of them, no more than <see cref="PackageCheck.Named"/>.</summary>
    public IReadOnlyList<PackageFinding> Findings { get; init; } = [];

    /// <summary>All of them, those not named with them.</summary>
    public int Found { get; init; }

    /// <summary>The bytes of all the files listed, and how many of them were read.</summary>
    public long Bytes { get; init; }

    public long BytesRead { get; init; }

    /// <summary>The fields of the manifest this Patterns does not know.</summary>
    public IReadOnlyList<string> Unknown { get; init; } = [];

    /// <summary>What Windows or a Mac left in the folder, each name once. No difference.</summary>
    public IReadOnlyList<string> OfASystem { get; init; } = [];

    /// <summary>Null where the check ended before it looked.</summary>
    public ApprovalStanding? Standing { get; init; }

    /// <summary>Who and when, where there is a whole approval of this package or of another.</summary>
    public PackageApproval? Approval { get; init; }

    /// <summary>The file the disk did not give and what the system said; "" where it gave all it was asked.</summary>
    public string Unread { get; init; } = "";
}

/// <summary>
/// Whether a folder is the package its manifest says, byte for byte. Nothing is written, no link is followed, and no path is asked of
/// the disk before it was found to be one a package may have. It does not prove that the pictures are right, nor that nobody made a
/// new manifest round changed ones: only the hash told by another way does that.
/// </summary>
public sealed class PackageCheck
{
    /// <summary>The most findings that are named.</summary>
    public const int Named = 20;

    /// <summary>What is read at once: a stop and the progress wait no longer than this.</summary>
    private const int Piece = 1024 * 1024;

    /// <summary>One piece of a file, good until the next is read.</summary>
    private delegate void Took(ReadOnlySpan<byte> piece);

    private readonly string _folder;
    private readonly ExportDisk _disk;
    private readonly Action<PackageProgress>? _progress;
    private readonly CancellationToken _stop;
    private readonly List<PackageFinding> _found = [];
    private readonly Dictionary<string, DateTime?> _read = new(StringComparer.Ordinal);      // when each file that was read was last written; null for one that did not hold still
    private List<ExportEntry> _there = [];                        // the folder as it was first looked at
    private int _count;
    private string _at = "";                                      // the file the disk is being asked for

    private PackageCheck(string folder, ExportDisk disk, Action<PackageProgress>? progress, CancellationToken stop)
    {
        _folder = folder;
        _disk = disk;
        _progress = progress;
        _stop = stop;
    }

    /// <summary>The names and the sizes alone: no file is opened but the manifest and the approval, and the answer is never <see cref="PackageState.Valid"/>.</summary>
    public static PackageChecked Quick(string folder, ExportDisk? disk = null) => new PackageCheck(folder, disk ?? ExportDisk.Real, null, CancellationToken.None).Run(whole: false);

    /// <summary>Every byte.</summary>
    public static PackageChecked Whole(string folder, Action<PackageProgress>? progress = null, ExportDisk? disk = null, CancellationToken stop = default)
        => new PackageCheck(folder, disk ?? ExportDisk.Real, progress, stop).Run(whole: true);

    private PackageChecked Run(bool whole)
    {
        var result = new PackageChecked { State = PackageState.Unread };
        try
        {
            _stop.ThrowIfCancellationRequested();
            return Look(whole, ref result);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return Ended(result, PackageState.Stopped);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException)
        {
            return Ended(result, PackageState.Unread) with { Unread = _at.Length == 0 ? ex.Message : $"'{_at}': {ex.Message}" };
        }
    }

    /// <summary>What is known so far, with the state it ends in. An approval that names the package is of files somebody read to their end, and of no others.</summary>
    private PackageChecked Ended(PackageChecked result, PackageState state) => result with
    {
        State = state,
        Findings = _found,
        Found = _count,
        Standing = result.Standing == ApprovalStanding.Unproved && state == PackageState.Valid ? ApprovalStanding.Approved : result.Standing,
    };

    private PackageChecked Look(bool whole, ref PackageChecked result)
    {
        if (_disk.At(_folder, "") is not { IsFolder: true }) return Ended(result, PackageState.Unread) with { Unread = "the folder: there is none here of that name" };
        if (Ask(PackageManifest.Begin) is not null) return Ended(result, PackageState.Unfinished);
        if (Ask(PackageManifest.Name) is not { } own) return Ended(result with { Refusal = PackageManifest.None }, PackageState.Unfinished);
        if (own.IsLink || own.IsFolder)
        {
            Find(own.IsLink ? PackageFinding.Link : PackageFinding.Extra, own.Path, own.IsLink ? "a link, which is not followed" : "a folder, where the list should be");
            return Ended(result, PackageState.Differs);
        }
        if (own.Size > PackageLimits.Manifest) return Ended(result with { Refusal = PackageManifest.TooLong }, PackageState.Refused);
        var bytes = Bytes(own, out _);
        var read = PackageManifest.Read(bytes);
        result = result with { Hash = PackageManifest.HashOf(bytes), Manifest = read.Manifest, Refusal = read.Refusal, Unknown = read.Unknown };
        result = Approval(result);
        if (read.Manifest is not { } manifest) return Ended(result, PackageState.Refused);

        var good = Walk(manifest, ref result);
        if (!whole) return Ended(result, _count == 0 ? PackageState.Complete : PackageState.Differs);

        var listed = manifest.Files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        var list = listed[PackageMedia.List];
        // the list goes first: what plays the pictures goes by it, and no speed of a picture is worth reading them for when the two disagree
        if (list.Size > PackageLimits.ListBytes(manifest.Files.Count)) return Ended(result with { Refusal = PackageAgainstSet.NoList }, PackageState.Refused);
        if (good.Remove(list.Path))
        {
            var said = Bytes(new ExportEntry(list.Path, IsFolder: false, IsLink: false, list.Size), out var held);
            result = result with { BytesRead = said.Length };
            if (Agrees(list, held ? PackageManifest.HashOf(said) : null) && PackageAgainstSet.Trouble(manifest, said, _stop) is { } other) return Ended(result with { Refusal = other }, PackageState.Refused);
        }
        var (done, total) = (manifest.Files.Count - good.Count, result.Bytes);
        foreach (var file in manifest.Files.Where(f => good.Contains(f.Path)))
        {
            Agrees(file, HashOf(file, done++, ref result));
        }
        var all = new PackageProgress(manifest.Files.Count, manifest.Files.Count, result.BytesRead, total);
        Meanwhile(all);
        // an approval is no file of the package: one that came or went while the files were read is no difference, and what is said is how it stands at the end
        var (count, found) = (_count, _found.Count);
        result = Approval(result);
        _count = count;
        _found.RemoveRange(found, _found.Count - found);
        // whoever is told how far it is may hold it there while a show is on, and what was seen would be old when it is said: after the last look it is only asked whether it goes on
        _stop.ThrowIfCancellationRequested();
        return Ended(result, _count == 0 ? PackageState.Valid : PackageState.Differs);
    }

    /// <summary>Asked between two looks at the disk: whether it goes on, by the one who stops it and the one who is told how far it is and may hold it.</summary>
    private void Going(PackageProgress far)
    {
        _stop.ThrowIfCancellationRequested();
        _progress?.Invoke(far);
        _stop.ThrowIfCancellationRequested();
    }

    private ExportEntry? Ask(string path)
    {
        _at = path;
        return _disk.At(_folder, path);
    }

    private void Find(string code, string path, string words)
    {
        _count++;
        if (_found.Count < Named) _found.Add(new PackageFinding(code, Clean(path), words));
    }

    /// <summary>A name off a disk as words can say it.</summary>
    private static string Clean(string path)
    {
        var clean = new string(path.Select(c => char.IsControl(c) || ExportNames.Turns(c) ? '_' : c).ToArray());
        return clean.Length <= PackagePath.Longest ? clean : clean[..(PackagePath.Longest - 1)] + "…";
    }

    /// <summary>What stands beside the manifest. It is only good for a package of which every byte agrees, which is not known yet.</summary>
    private PackageChecked Approval(PackageChecked result)
    {
        if (Ask(PackageManifest.Approval) is not { } own) return result with { Approval = null, Standing = ApprovalStanding.None };
        var approval = own.IsLink || own.IsFolder || own.Size > PackageApproval.Longest ? null : PackageApproval.Read(Bytes(own, out _));
        return result with
        {
            Approval = approval,
            Standing = approval is null ? ApprovalStanding.Unreadable : approval.Package == result.Hash ? ApprovalStanding.Unproved : ApprovalStanding.ForAnother,
        };
    }

    /// <summary>All that is in the folder against all that is listed, by name and size; the paths whose bytes can still agree.</summary>
    private HashSet<string> Walk(PackageManifest manifest, ref PackageChecked result)
    {
        _at = "";
        var entries = _there = _disk.Look(_folder);
        var listed = manifest.Files.ToDictionary(f => f.Path, f => f.Size, StringComparer.Ordinal);
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in listed.Keys)
        {
            var end = path.LastIndexOf('/');
            while (end > 0 && folders.Add(path[..end])) end = path.LastIndexOf('/', end - 1);
        }
        var (good, there, systems) = (new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal), new SortedSet<string>(StringComparer.OrdinalIgnoreCase));
        var found = new List<(string Code, string Path, string Words)>();
        foreach (var e in entries)
        {
            var name = e.Path[(e.Path.LastIndexOf('/') + 1)..];
            if (listed.TryGetValue(e.Path, out var size) && (e.IsLink || !e.IsFolder)) there.Add(e.Path);
            else size = -1;
            if (e.IsLink) found.Add((PackageFinding.Link, e.Path, "a link, which is not followed"));
            else if (e.IsFolder)
            {
                if (!folders.Contains(e.Path)) found.Add((PackageFinding.Extra, e.Path, "a folder nothing listed is in"));
            }
            else if (size >= 0)
            {
                if (e.Size == size) good.Add(e.Path);
                else found.Add((PackageFinding.Size, e.Path, $"{ExportWords.Of(e.Size, "byte", "bytes")}, and {ExportWords.Count(size)} are listed"));
            }
            else if (PackagePath.IsOfASystem(name)) systems.Add(Clean(name));
            else if (e.Path is not (PackageManifest.Name or PackageManifest.Approval)) found.Add((PackageFinding.Extra, e.Path, "not listed"));
        }
        found.AddRange(listed.Keys.Where(p => !there.Contains(p)).Select(p => (PackageFinding.Missing, p, "listed, and not there")));
        foreach (var (code, path, words) in found.OrderBy(f => f.Path, StringComparer.Ordinal)) Find(code, path, words);
        var bytes = manifest.Files.Aggregate(Int128.Zero, (sum, f) => sum + f.Size);
        result = result with { Bytes = bytes > long.MaxValue ? long.MaxValue : (long)bytes, OfASystem = systems.ToList() };
        return good;
    }

    /// <summary>What came, went or changed in the folder while the files were read: a file is read once, and what is said is of the folder as it is at the end.</summary>
    private void Meanwhile(PackageProgress all)
    {
        _at = "";
        Going(all);
        static bool Counts(ExportEntry e) => e.Path != PackageManifest.Approval && (e.IsFolder || e.IsLink || !PackagePath.IsOfASystem(e.Path.AsSpan(e.Path.LastIndexOf('/') + 1)));
        var before = _there.Where(Counts).ToDictionary(e => e.Path, StringComparer.Ordinal);
        foreach (var e in _disk.Look(_folder).Where(Counts).OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            Going(all);
            var read = _read.TryGetValue(e.Path, out var written);
            var said = read && written is null;           // it did not hold still, and that was said then
            if (!before.Remove(e.Path, out var was)) Find(e.IsLink ? PackageFinding.Link : PackageFinding.Extra, e.Path, "it came while the files were read");
            else if (!said && (e != was || (read && ExportDisk.Written(ExportDisk.Below(_folder, e.Path)) != written))) Find(PackageFinding.Moved, e.Path, "it changed while the files were read");
        }
        foreach (var path in before.Keys.Order(StringComparer.Ordinal)) Find(PackageFinding.Missing, path, "it went while the files were read");
    }

    /// <summary>The file's bytes are those listed; <paramref name="hash"/> is null for one that did not hold still, which is said already.</summary>
    private bool Agrees(PackageFile file, string? hash)
    {
        if (hash is null || hash == file.Hash) return hash is not null;
        Find(PackageFinding.Hash, file.Path, "other bytes than those listed, of the same length");
        return false;
    }

    /// <summary>All of a small file. What it holds past the size it was seen with is not taken.</summary>
    private byte[] Bytes(ExportEntry own, out bool held)
    {
        var bytes = new byte[own.Size];
        var at = 0;
        held = Read(own.Path, own.Size, piece =>
        {
            piece.CopyTo(bytes.AsSpan(at));
            at += piece.Length;
        });
        return at == bytes.Length ? bytes : bytes[..at];
    }

    /// <summary>The hash of a file's bytes, or null when it did not hold still.</summary>
    private string? HashOf(PackageFile file, int done, ref PackageChecked result)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var (before, read, of, total) = (result.BytesRead, 0L, result.Manifest!.Files.Count, result.Bytes);
        var held = Read(file.Path, file.Size, piece =>
        {
            hash.AppendData(piece);
            read += piece.Length;
            _progress?.Invoke(new PackageProgress(done, of, before + read, total));
        });
        result = result with { BytesRead = before + read };
        return held ? PackageManifest.HashOf(Convert.ToHexStringLower(hash.GetHashAndReset())) : null;
    }

    /// <summary>Reads a file piece by piece; false, and a finding, when its length or its time is not what it was.</summary>
    private bool Read(string path, long size, Took take)
    {
        _at = path;
        var full = ExportDisk.Below(_folder, path);
        var buffer = ArrayPool<byte>.Shared.Rent(Piece);
        try
        {
            var written = ExportDisk.Written(full);
            var left = size;
            using (var file = _disk.Open(full))
            {
                while (true)
                {
                    _stop.ThrowIfCancellationRequested();
                    var n = file.Read(buffer, 0, Piece);
                    if (n == 0) break;
                    if (n > left)
                    {
                        left = -1;                                // it is longer now than when it was looked at
                        break;
                    }
                    left -= n;
                    take(buffer.AsSpan(0, n));
                }
            }
            if (left == 0 && ExportDisk.Written(full) == written)
            {
                _read[path] = written;
                return true;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        _read[path] = null;
        Find(PackageFinding.Moved, path, "it changed while it was read");
        return false;
    }
}
