using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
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
