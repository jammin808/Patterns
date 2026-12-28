using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// The pictures of a package's titles brought into a show's own media folder. Each is named after what is in it and hashed as it is copied:
/// the first picture of every package has the same name, and by that name one person's face could come under another's. Each is opened here first,
/// whole: what a file of a stranger's opens to is found on the package's own thread, and never on the one that draws.
/// </summary>
public sealed class TitlePictures
{
    /// <summary>What a copy under way ends in. It has no meaning to anybody but the next copy, which takes its place.</summary>
    private const string Begun = ".part";

    private static ReadOnlySpan<byte> Png => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly ExportDisk _disk;
    private readonly List<string> _made = [];
    private long _most;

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
    /// Copies every picture that is not there, once all of them were opened. It throws for a stop and for nothing else, and leaves nothing of its own behind then.
    /// <paramref name="before"/> is called before each is opened and before each is copied, and may hold it there.
    /// </summary>
    /// <param name="package">The package's folder.</param>
    /// <param name="titles">What was read of it.</param>
    /// <param name="media">The show's media folder.</param>
    /// <param name="sizeOf">The size of the picture these bytes are, null when they do not open whole or hold more than a picture; one larger than any title opens is not opened, and only its size is said.</param>
    /// <param name="before">Called before each.</param>
    /// <param name="disk">The disk.</param>
    /// <param name="most">The pixels one title may open here: what is kept for the air, whatever else is up.</param>
    public static TitlePictures Copy(string package, PackageTitlesFile titles, string media, Func<ReadOnlyMemory<byte>, ExportSize?> sizeOf, Action? before = null, ExportDisk? disk = null, long most = ExportLimits.PicturePixels)
    {
        var copy = new TitlePictures(disk ?? ExportDisk.Real) { _most = most };
        try
        {
            before?.Invoke();
            var pixels = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var picture in titles.Pictures)
            {
                before?.Invoke();
                if (copy.Opened(package, picture, sizeOf) is not { } size) break;
                pixels[picture.Path] = size.Pixels;
            }
            if (copy.Trouble.Length == 0)
            {
                var (count, together, _) = Heaviest(titles.Design, titles.People.Select(p => p.Photo), path => pixels[path]);
                if (count > MemoryBudget.PictureCapacity) copy.Trouble = $"one title of it opens {ExportWords.Count(count)} pictures, and at most {ExportWords.Count(MemoryBudget.PictureCapacity)} are kept for the air: ask whoever made it for fewer";
                else if (together > most) copy.Trouble = $"one title of it opens {copy.Past(together)}";
            }
            if (copy.Trouble.Length > 0) return copy;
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

    /// <summary>The file as the check read it; null when it is another one by now, which is said.</summary>
    private byte[]? Checked(string package, PackageFile picture)
    {
        var bytes = Read(package, picture, _disk);
        if (bytes is null) Trouble = $"'{picture.Path}' is not the file it was when the package was checked: check it again";
        return bytes;
    }

    private ExportSize? Opened(string package, PackageFile picture, Func<ReadOnlyMemory<byte>, ExportSize?> sizeOf)
    {
        if (Checked(package, picture) is not { } bytes) return null;
        if (!bytes.AsSpan().StartsWith(Png) || sizeOf(bytes) is not { } size)
        {
            Trouble = $"'{picture.Path}' is no picture, or holds more than its pixels";
            return null;
        }
        if (size.Pixels <= _most) return size;
        Trouble = $"'{picture.Path}' is {size}, {Past(size.Pixels)}";
        return null;
    }

    /// <summary>"96 megapixels, and this machine keeps at most 67 of a title for the air". Whoever reads it has the package and not the pictures it was made of.</summary>
    private string Past(long pixels) => $"{Megapixels(pixels)} megapixels, and this machine keeps at most {ExportWords.Count(_most / 1_000_000)} of a title for the air: ask whoever made it for smaller pictures";

    /// <summary>Counted up, so that what is past a limit reads so.</summary>
    internal static string Megapixels(long pixels) => ExportWords.Count((pixels + 999_999) / 1_000_000);

    /// <summary>
    /// How many pictures and pixels the one title opens that opens the most, and the largest picture of it: the design's own, and the photograph of whoever is in
    /// it. The show's logo is its own. The design's are added up once, however many people there are.
    /// </summary>
    internal static (int Count, long Pixels, string Largest) Heaviest(LowerThirdDesign design, IEnumerable<string> photographs, Func<string, long> pixels)
    {
        var photo = LowerThirdsConfig.PhotoElement(design);
        var open = design.Elements.Where(e => e != photo && e.Path.Length > 0).Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
        var face = photo is null ? null : photographs.Append(photo.Path).Where(path => path.Length > 0 && !open.Contains(path)).MaxBy(pixels);
        if (face is not null) open.Add(face);
        return (open.Count, open.Sum(pixels), open.MaxBy(pixels) ?? "");
    }

    private void One(string package, PackageFile picture, string media)
    {
        if (Checked(package, picture) is not { } bytes) return;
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
