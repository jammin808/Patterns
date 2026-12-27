using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// The pictures of a package's titles brought into a show's own media folder. Each is named after what is in it and hashed as it is copied:
/// the first picture of every package has the same name, and by that name one person's face could come under another's.
/// </summary>
public sealed class TitlePictures
{
    /// <summary>What a copy under way ends in. It has no meaning to anybody but the next copy, which takes its place.</summary>
    private const string Begun = ".part";

    private static ReadOnlySpan<byte> Png => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly ExportDisk _disk;
    private readonly List<string> _made = [];

    private TitlePictures(ExportDisk disk) => _disk = disk;

    /// <summary>Why not every picture is there; then none that was not there before is, or "".</summary>
    public string Trouble { get; private set; } = "";

    /// <summary>How many were not there before.</summary>
    public int Made => _made.Count;

    /// <summary>The name of a picture in the show's media folder.</summary>
    public static string NameOf(PackageFile file) => $"title-{file.Hash[^64..^48]}.png";

    /// <summary>Where each picture will be, by its path in the package.</summary>
    public static IReadOnlyDictionary<string, string> Places(PackageTitlesFile titles, string media) => titles.Pictures.ToDictionary(p => p.Path, p => Path.Combine(media, NameOf(p)), StringComparer.Ordinal);

    /// <summary>
    /// Copies every picture that is not there. It throws for a stop and for nothing else, and leaves nothing of its own behind then.
    /// <paramref name="before"/> is called before each, and may hold it there.
    /// </summary>
    public static TitlePictures Copy(string package, PackageTitlesFile titles, string media, Action? before = null, ExportDisk? disk = null)
    {
        var copy = new TitlePictures(disk ?? ExportDisk.Real);
        try
        {
            before?.Invoke();
            var bytes = titles.Pictures.Sum(p => p.Size);
            if (titles.Pictures.Count > 0)
            {
                if (copy._disk.FreeBytes(media) is { } free && free < ExportLimits.Room(bytes)) copy.Trouble = ExportPlan.NoRoom(bytes, free);
                else copy._disk.MakeFolder(media);
            }
            foreach (var picture in titles.Pictures)
            {
                if (copy.Trouble.Length > 0) break;
                before?.Invoke();
                copy.One(package, picture, media);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            copy.Trouble = ex is IOException full && ExportDisk.IsFull(full) ? "the disk is full" : "the disk did not give or take a picture";
        }
        catch (OperationCanceledException)
        {
            copy.Undo();
            throw;
        }
        if (copy.Trouble.Length > 0) copy.Undo();
        return copy;
    }

    /// <summary>Takes away again what this copy brought, and nothing that was there before.</summary>
    public void Undo()
    {
        foreach (var path in _made) Remove(path);
        _made.Clear();
    }

    private void One(string package, PackageFile picture, string media)
    {
        if (Read(package, picture, _disk) is not { } bytes)
        {
            Trouble = $"'{picture.Path}' is not the file it was when the package was checked: check it again";
            return;
        }
        if (!bytes.AsSpan().StartsWith(Png))
        {
            Trouble = $"'{picture.Path}' is no picture";
            return;
        }
        var name = NameOf(picture);
        if (_disk.At(media, name) is { } there)
        {
            if (there.IsLink || there.IsFolder || Read(media, picture with { Path = name }, _disk) is null) Trouble = $"the show's media folder has something else called '{name}': it is moved away by hand first";
            return;
        }
        var (begun, place) = (Path.Combine(media, name + Begun), Path.Combine(media, name));
        if (_disk.At(media, name + Begun) is not null) _disk.RemoveFile(begun);
        try
        {
            _disk.Write(begun, bytes);
            _disk.Rename(begun, place);
        }
        catch
        {
            Remove(begun);
            throw;
        }
        _made.Add(place);
    }

    /// <summary>A file held to its length and its hash; null when it is another one, or none.</summary>
    internal static byte[]? Read(string folder, PackageFile file, ExportDisk disk)
    {
        if (disk.At(folder, file.Path) is not { IsFolder: false, IsLink: false } there || there.Size != file.Size) return null;
        var buffer = Array.Empty<byte>();
        var bytes = disk.Read(ExportDisk.Below(folder, file.Path), ref buffer, out _);
        return PackageManifest.HashOf(bytes) == file.Hash ? bytes.ToArray() : null;
    }

    private void Remove(string path)
    {
        try
        {
            _disk.RemoveFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // it is named after what is in it, so it is in nobody's way: the next copy of the same picture finds it or takes its place
        }
    }
}
