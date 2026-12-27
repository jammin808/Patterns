using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// The fonts a text is set in, each by all that is in its file and never by its name: another file under the same name is
/// another font, and a letter is borrowed from whatever this machine has. Each file is read once by one of these.
/// </summary>
public sealed class ExportFaces(PaintCache paints)
{
    private readonly Dictionary<SKTypeface, string?> _known = new(ReferenceEqualityComparer.Instance);

    /// <summary>The faces the lines of a text are drawn in, borrowed ones too; null when one of them cannot be read.</summary>
    public IReadOnlyCollection<string>? Of(TextAsk asked)
    {
        var font = paints.FontFor(asked.Family, asked.Bold);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var line in TextFit.LinesOf(paints, asked.Text, font, (float)asked.SizePx, MathF.Max(1, (float)asked.WidthPx), asked.Shrink, (float)asked.HeightPx, asked.Lines))
        {
            foreach (var face in paints.FacesOf(line, font))
            {
                if (!_known.TryGetValue(face, out var hash)) _known[face] = hash = Read(face);
                if (hash is null) return null;
                found.Add(hash);
            }
        }
        return found;
    }

    /// <summary>The font files inside this program, whose licence is known, by what is in them: a file of the same name on a machine is another font.</summary>
    private static readonly Lazy<HashSet<string>> Ours = new(() =>
    {
        var files = typeof(Typefaces).Assembly;
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in files.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
        {
            using var file = files.GetManifestResourceStream(name)!;
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            found.Add(ExportHash.Of(bytes.ToArray()));
        }
        return found;
    });

    /// <summary>Every face that was asked for so far, as somebody who has to find the font reads it.</summary>
    public IReadOnlyList<PackageFont> Named()
        => _known.Where(f => f.Value is not null).Select(f =>
        {
            var hash = f.Value![..ExportHash.Length];
            return new PackageFont(f.Key.FamilyName is { Length: > 0 } family ? family : "without a name", StyleOf(f.Key), PackageManifest.HashOf(hash), Ours.Value.Contains(hash));
        }).Distinct().ToList();

    /// <summary>The faces that are neither inside this program nor on this machine with the same bytes.</summary>
    public static IReadOnlyList<PackageFont> NotHere(IReadOnlyList<PackageFont> fonts)
    {
        var here = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        return fonts.Where(f => !Ours.Value.Contains(f.Hash[^ExportHash.Length..]) && !Installed(f.Family, here).Contains(f.Hash)).ToList();
    }

    private static HashSet<string> Installed(string family, Dictionary<string, HashSet<string>> known)
    {
        if (known.TryGetValue(family, out var hashes)) return hashes;
        hashes = new HashSet<string>(StringComparer.Ordinal);
        using var styles = SKFontManager.Default.GetFontStyles(family);
        for (var i = 0; i < styles.Count; i++)
        {
            using var face = styles.CreateTypeface(i);
            if (face is not null && Read(face) is { } read) hashes.Add(PackageManifest.HashOf(read[..ExportHash.Length]));
        }
        return known[family] = hashes;
    }

    /// <summary>"SemiBold", "Regular Italic", "Bold Condensed"; a weight between two that have names is its number.</summary>
    private static string StyleOf(SKTypeface face)
    {
        var weight = face.FontWeight switch
        {
            100 => "Thin",
            200 => "ExtraLight",
            300 => "Light",
            400 => "Regular",
            500 => "Medium",
            600 => "SemiBold",
            700 => "Bold",
            800 => "ExtraBold",
            900 => "Black",
            var n => n.ToString(CultureInfo.InvariantCulture),
        };
        return weight + (face.FontWidth < (int)SKFontStyleWidth.Normal ? " Condensed" : face.FontWidth > (int)SKFontStyleWidth.Normal ? " Expanded" : "") + (face.FontSlant == SKFontStyleSlant.Upright ? "" : " Italic");
    }

    private static string? Read(SKTypeface face)
    {
        using var stream = face.OpenStream(out var index);
        if (stream is null || stream.Length <= 0) return null;
        var bytes = new byte[stream.Length];
        if (stream.Read(bytes, bytes.Length) != bytes.Length) return null;
        // one file may hold several faces, and one face several weights
        return string.Create(CultureInfo.InvariantCulture, $"{ExportHash.Of(bytes)} {index} {face.FontWeight} {face.FontWidth} {(int)face.FontSlant}");
    }
}

/// <summary>
/// Everything of this program and this machine that a picture hangs on and no show holds: which build drew it, with which
/// build of the drawing library, on which system. Read from the program itself, so nobody has to remember to raise it. Another
/// build of the same code is another maker.
/// </summary>
public static class ExportMaker
{
    public static string Here { get; } = string.Join('\n',
        Of(typeof(ExportPlan)), Of(typeof(LowerThirdExport)), Of(typeof(SKTypeface)), Of(typeof(HarfBuzzSharp.Buffer)),
        Environment.Version.ToString(), Environment.OSVersion.ToString(), System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString());

    private static string Of(Type type) => type.Module.ModuleVersionId.ToString("N");
}
