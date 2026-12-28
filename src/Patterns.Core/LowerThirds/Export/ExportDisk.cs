namespace Patterns.Core.LowerThirds.Export;

/// <summary>One thing found in a folder: its path inside it with '/', and its size when it is a file.</summary>
public readonly record struct ExportEntry(string Path, bool IsFolder, bool IsLink, long Size);

/// <summary>
/// What a set's folder asks of the disk, and nothing else touches it: one place where each write, flush, rename and
/// removal can be refused, by the disk or by whoever wants to see what a refusal leaves behind.
/// </summary>
public class ExportDisk
{
    /// <summary>The machine's own disk.</summary>
    public static readonly ExportDisk Real = new();

    /// <summary>Holds the lock file until it is disposed, which removes it; null while another export holds it, in this program or in another.</summary>
    public virtual IDisposable? Lock(string path)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException ex) when (IsHeld(ex))
        {
            return null;
        }
    }

    public virtual void MakeFolder(string path) => Directory.CreateDirectory(path);

    /// <summary>One whole new file. It is an error for it to be there already. <paramref name="written"/> is the time it is to say it was written at, for a file that is taken over from elsewhere.</summary>
    public void Write(string path, ReadOnlySpan<byte> bytes, DateTime? written = null)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
        Fill(file, bytes);
        if (written is { } at) File.SetLastWriteTimeUtc(file.SafeFileHandle, at);
        Flush(file);
    }

    /// <summary>All of a file, in a buffer that is the caller's and is made larger when it has to be, and when the file was last written.</summary>
    public virtual ReadOnlySpan<byte> Read(string path, ref byte[] buffer, out DateTime written)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
        var length = checked((int)Math.Min(file.Length, Array.MaxLength));
        if (buffer.Length < length) buffer = new byte[length];
        file.ReadExactly(buffer, 0, length);
        written = File.GetLastWriteTimeUtc(file.SafeFileHandle);
        return buffer.AsSpan(0, length);
    }

    /// <summary>
    /// One thing in a folder, or the folder itself by an empty path; null where nothing of that name is. A link is said to be one and not
    /// followed. A disk that does not answer is an error and never an absence.
    /// </summary>
    public virtual ExportEntry? At(string folder, string inside)
    {
        var path = Below(folder, inside);
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        if (attributes.HasFlag(FileAttributes.Directory)) return new ExportEntry(inside, IsFolder: true, IsLink(new DirectoryInfo(path)), 0);
        var file = new FileInfo(path);
        return IsLink(file) ? new ExportEntry(inside, IsFolder: false, IsLink: true, 0) : new ExportEntry(inside, IsFolder: false, IsLink: false, file.Length);
    }

    /// <summary>All that <see cref="Walk"/> finds.</summary>
    public virtual List<ExportEntry> Look(string folder) => Walk(folder);

    /// <summary>A file to be read from its beginning, while others may read it too.</summary>
    public virtual Stream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);

    protected virtual void Fill(FileStream file, ReadOnlySpan<byte> bytes) => file.Write(bytes);

    /// <summary>The bytes are on the disk, not on their way to it.</summary>
    protected virtual void Flush(FileStream file) => file.Flush(flushToDisk: true);

    /// <summary>Gives a folder another name beside itself.</summary>
    public virtual void Rename(string from, string to) => Directory.Move(from, to);

    public virtual void RemoveFile(string path) => File.Delete(path);

    /// <summary>A folder with nothing left in it.</summary>
    public virtual void RemoveEmptyFolder(string path) => Directory.Delete(path);

    /// <summary>The bytes free to this user where the path is; null when nobody can tell.</summary>
    public virtual long? FreeBytes(string path)
    {
        try
        {
            var at = path;
            while (!Directory.Exists(at) && Path.GetDirectoryName(at) is { Length: > 0 } above) at = above;
            return new DriveInfo(at).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;                                         // a share with no drive of its own, or one that is not there
        }
    }

    /// <summary>Everything in a folder and below it. A link is named and never gone into.</summary>
    public static List<ExportEntry> Walk(string folder)
    {
        var found = new List<ExportEntry>();
        void Into(DirectoryInfo dir, string inside)
        {
            foreach (var info in dir.EnumerateFileSystemInfos())
            {
                var path = inside + info.Name;
                var link = IsLink(info);
                found.Add(new ExportEntry(path, info is DirectoryInfo, link, info is FileInfo { } file && !link ? file.Length : 0));
                if (info is DirectoryInfo sub && !link) Into(sub, path + "/");
            }
        }
        Into(new DirectoryInfo(folder), "");
        return found;
    }

    /// <summary>When a file was last written.</summary>
    public static DateTime Written(string path) => File.GetLastWriteTimeUtc(path);

    /// <summary>A name that stands for something elsewhere.</summary>
    public static bool IsLink(FileSystemInfo info) => info.LinkTarget is not null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint));

    /// <summary>
    /// Where a folder that is a link leads in the end; null when it is none. The top of a drive or of a share is none, and is not asked: Windows
    /// looks a name up in the folder above it, and answers a name without one with an error.
    /// </summary>
    public static string? LeadsTo(string folder)
    {
        if (Path.GetDirectoryName(folder) is null || new DirectoryInfo(folder) is not { Exists: true } dir || !IsLink(dir)) return null;
#pragma warning disable RS0030 // the one place that asks, and not at the top of a drive
        return dir.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
#pragma warning restore RS0030
    }

    /// <summary>The disk has no room left, in Windows' numbers and in the others'.</summary>
    public static bool IsFull(IOException ex) => ex.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) or 28 or 122;

    /// <summary>Another handle holds the file.</summary>
    private static bool IsHeld(IOException ex) => ex.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021) or 11 or 35;

    /// <summary>A path below a folder, from the '/' of the set's own names.</summary>
    public static string Below(string folder, string inside) => Path.Combine(folder, inside.Replace('/', Path.DirectorySeparatorChar));
}
