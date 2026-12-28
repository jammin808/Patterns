using Patterns.Core.LowerThirds.Export;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>
/// What a path in a package may be: one rule for whoever writes a package and whoever reads one, and the same on every system, so
/// that a package made on one opens on another. A path is trusted only after this: nothing it says is asked of a disk before.
/// </summary>
public static class PackagePath
{
    /// <summary>The most folders and file together.</summary>
    public const int Parts = 6;

    /// <summary>The longest path, and the longest part of one.</summary>
    public const int Longest = 200, LongestPart = 64;

    /// <summary>The package's own files that no manifest lists: itself, the approval, and what says that a package or a set is still being written.</summary>
    private static readonly string[] Reserved = { PackageManifest.Name, PackageManifest.Approval, PackageManifest.Begin, ExportMarker.Begin };

    /// <summary>What Windows and macOS leave in a folder somebody looked at.</summary>
    private static readonly string[] Shells = { "Thumbs.db", "desktop.ini", ".DS_Store" };

    private static readonly System.Buffers.SearchValues<char> Letters = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    /// <summary>A file a system leaves in a folder by itself, by its name alone.</summary>
    public static bool IsOfASystem(ReadOnlySpan<char> name) => name.StartsWith("._", StringComparison.Ordinal) || IsOne(Shells, name);

    private static bool IsOne(string[] names, ReadOnlySpan<char> name)
    {
        foreach (var n in names)
        {
            if (name.Equals(n, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>What is wrong with one path, or "". It never repeats the path: whoever wrote it is not trusted yet.</summary>
    public static string Trouble(string path)
    {
        if (path.Length > Longest) return $"longer than {Longest} characters";
        if (path.AsSpan().Count('/') >= Parts) return $"more than {Parts} parts deep";
        ReadOnlySpan<char> last = default, rest = path;
        for (var more = true; more;)
        {
            var end = rest.IndexOf('/');
            more = end >= 0;
            var part = last = more ? rest[..end] : rest;
            rest = more ? rest[(end + 1)..] : default;
            if (part.Length == 0) return "a path with an empty part: it begins or ends with '/', has two together, or is empty";
            if (part.Length > LongestPart) return $"a path with a part longer than {LongestPart} characters";
            if (!char.IsAsciiLetterOrDigit(part[0]) || part.ContainsAnyExcept(Letters)) return "a path with a part that is not of the letters A to Z, digits, '.', '_' and '-', or does not begin with a letter or a digit";
            if (part[^1] == '.') return "a path with a part that ends in a dot";
            if (ExportNames.IsDevice(part)) return "a path with the name of a device of Windows in it";
        }
        if (IsOne(Reserved, last)) return "the name of a file of the package's own, which no list has";
        return IsOfASystem(last) ? "the name of a file a system leaves by itself" : "";
    }

    /// <summary>
    /// The first thing wrong with a package's paths, or null: each on its own, then against each other. Two that differ by case
    /// alone, in the file or in a folder on the way, are one place on some disks and two on others.
    /// </summary>
    /// <param name="at">Where the list stands, with "[]" for a path's place in it.</param>
    public static PackageRefusal? Trouble(IReadOnlyList<string> paths, string at)
    {
        var (files, folders) = (new HashSet<string>(paths.Count, StringComparer.OrdinalIgnoreCase), new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        var beside = "";                                          // the folder of the path before, which is most often this one's
        PackageRefusal Refused(string code, int i, string words) => PackageRefusal.Of(code, at, i, words);
        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            if (Trouble(path) is { Length: > 0 } trouble) return Refused(PackageRefusal.Path, i, trouble);
            if (!files.Add(path)) return Refused(PackageRefusal.Twice, i, "there twice, or differs from another by case alone");
            var end = path.LastIndexOf('/');
            if (end <= 0 || path.AsSpan(0, end).SequenceEqual(beside)) continue;
            for (beside = path[..end]; end > 0; end = path.LastIndexOf('/', end - 1))
            {
                var above = path[..end];
                if (!folders.TryGetValue(above, out var written)) folders[above] = above;
                else if (above != written) return Refused(PackageRefusal.Twice, i, "in a folder that differs from another by case alone");
                else break;                                       // and so is every folder above it
            }
        }
        for (var i = 0; i < paths.Count; i++)
        {
            if (folders.ContainsKey(paths[i])) return Refused(PackageRefusal.Path, i, "a file, and a folder of another path");
        }
        return null;
    }
}
