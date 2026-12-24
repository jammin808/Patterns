using System.Globalization;
using System.Runtime.InteropServices;
using Patterns.Core.LowerThirds.Export;
using SkiaSharp;

namespace Patterns.LowerThirds;

/// <summary>
/// Two folders of pictures against each other, by file name, wherever in a folder a name is. It says how far apart two
/// pictures are and judges nothing. They are compared as they are laid over something: each colour times its own opacity, so
/// what a clear pixel would be if it were seen counts for nothing.
/// </summary>
internal static class Compare
{
    public const string Usage = "Patterns.LowerThirds compare <folder> <folder> [--box <x>,<y>,<w>,<h>]...";

    public static int Run(ToolOut output, IReadOnlyList<string> args, CancellationToken stop)
    {
        if (args.Count < 3) return Ended(output, 2, $"compare takes two folders — {Usage}");
        var folders = new[] { args[1], args[2] };
        var boxes = new List<SKRectI>();
        for (var i = 3; i < args.Count; i += 2)
        {
            if (args[i] != "--box") return Ended(output, 2, $"argument {ExportWords.Count(i + 1)} is not an option of compare — {Usage}");
            if (i + 1 >= args.Count || !TryBox(args[i + 1], out var box)) return Ended(output, 2, "--box takes a place and a size in pixels, as in 104,848,880,86");
            boxes.Add(box);
        }
        var named = new Dictionary<string, string>[2];
        for (var i = 0; i < 2; i++)
        {
            if (Named(folders[i], out var problem) is not { } names) return Ended(output, 2, $"the {(i == 0 ? "first" : "second")} folder {problem}");
            named[i] = names;
        }

        var both = named[0].Keys.Where(named[1].ContainsKey).Order(StringComparer.Ordinal).ToList();
        foreach (var name in both)
        {
            if (stop.IsCancellationRequested) return Ended(output, 4, "stopped");
            using var a = SKBitmap.Decode(named[0][name], Info(named[0][name]));
            using var b = SKBitmap.Decode(named[1][name], Info(named[1][name]));
            if (a is null || b is null) return Ended(output, 1, $"{name} cannot be read as a picture in the {(a is null ? "first" : "second")} folder");
            if (a.Info.Size != b.Info.Size)
            {
                output.Line($"{name}: {Size(a.Info.Size)} against {Size(b.Info.Size)}, not compared");
                continue;
            }
            foreach (var line in Lines(new Picture(a), new Picture(b), boxes)) output.Line(line.StartsWith(' ') ? line : $"{name}: {line}");
        }
        var alone = $"{ExportWords.Count(named[0].Count - both.Count)} only in the first folder, {ExportWords.Count(named[1].Count - both.Count)} only in the second";
        return both.Count == 0 ? Ended(output, 1, $"no picture is in both folders: {alone}") : Ended(output, 0, $"{ExportWords.Of(both.Count, "picture", "pictures")} in both folders, {alone}");
    }

    private static int Ended(ToolOut output, int code, string words)
    {
        output.Line((code == 0 ? "OK " : "ERR ") + words);
        return code;
    }

    private static string Size(SKSizeI s) => new ExportSize(s.Width, s.Height).ToString();

    private static bool TryBox(string words, out SKRectI box)
    {
        box = default;
        var parts = words.Split(',');
        var n = new int[4];
        if (parts.Length != 4) return false;
        for (var i = 0; i < 4; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i]) || n[i] > 100_000) return false;
        }
        box = SKRectI.Create(n[0], n[1], n[2], n[3]);
        return n[2] > 0 && n[3] > 0;
    }

    private static Dictionary<string, string>? Named(string folder, out string problem)
    {
        problem = "";
        if (!Directory.Exists(folder))
        {
            problem = "is not there";
            return null;
        }
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*.png", SearchOption.AllDirectories))
        {
            if (named.TryAdd(Path.GetFileName(file), file)) continue;
            problem = $"holds two pictures named {Path.GetFileName(file)}";
            return null;
        }
        return named;
    }

    private static SKImageInfo Info(string file)
    {
        var info = SKBitmap.DecodeBounds(file);
        return info.WithColorType(SKColorType.Rgba8888).WithAlphaType(SKAlphaType.Premul);
    }

    private readonly ref struct Picture(SKBitmap bitmap)
    {
        private readonly ReadOnlySpan<byte> _bytes = bitmap.GetPixelSpan();
        private readonly int _row = bitmap.RowBytes;

        public SKRectI Whole { get; } = SKRectI.Create(bitmap.Width, bitmap.Height);

        public uint At(int x, int y) => MemoryMarshal.Read<uint>(_bytes[(y * _row + x * 4)..]);
    }

    /// <summary>The largest difference of any of the four values of two pixels.</summary>
    private static int Apart(uint a, uint b)
    {
        var most = 0;
        for (var shift = 0; shift < 32; shift += 8) most = Math.Max(most, Math.Abs((int)((a >> shift) & 255) - (int)((b >> shift) & 255)));
        return most;
    }

    private static List<string> Lines(Picture a, Picture b, List<SKRectI> boxes)
    {
        var (largest, outside, seen, sum) = (0, 0, 0L, 0L);
        for (var y = 0; y < a.Whole.Height; y++)
        {
            for (var x = 0; x < a.Whole.Width; x++)
            {
                var (p, q) = (a.At(x, y), b.At(x, y));
                if (p == 0 && q == 0) continue;
                seen++;
                var apart = Apart(p, q);
                sum += apart;
                largest = Math.Max(largest, apart);
                if (apart > outside && !boxes.Exists(o => o.Contains(x, y))) outside = apart;
            }
        }
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"largest {largest}, mean {(seen == 0 ? 0 : (double)sum / seen):0.000} over {seen} pixels; drawn {Drawn(a, a.Whole, 0)} against {Drawn(b, b.Whole, 0)}")
            + (boxes.Count > 0 ? $"; outside the boxes {ExportWords.Count(outside)}" : ""),
        };
        foreach (var asked in boxes)
        {
            var box = SKRectI.Intersect(asked, a.Whole);
            lines.Add(box.Width <= 0 || box.Height <= 0 ? $"  {Words(asked)}: outside the picture" : $"  {Words(asked)}: {Ink(a, box)} against {Ink(b, box)}");
        }
        return lines;
    }

    private static string Words(SKRectI r) => string.Create(CultureInfo.InvariantCulture, $"{r.Left},{r.Top},{r.Width},{r.Height}");

    /// <summary>What stands on the box's own ground, which is the colour of its first pixel: everything that is a quarter as far from it as the farthest.</summary>
    private static string Ink(Picture p, SKRectI box)
    {
        var ground = p.At(box.Left, box.Top);
        var farthest = 0;
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++) farthest = Math.Max(farthest, Apart(p.At(x, y), ground));
        }
        return Drawn(p, box, ground, Math.Max(1, farthest / 4));
    }

    private static string Drawn(Picture p, SKRectI within, uint ground, int least = 1)
    {
        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        for (var y = within.Top; y < within.Bottom; y++)
        {
            for (var x = within.Left; x < within.Right; x++)
            {
                if (Apart(p.At(x, y), ground) < least) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x + 1));
                (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y + 1));
            }
        }
        return left == int.MaxValue ? "nothing" : Words(new SKRectI(left, top, right, bottom));
    }
}
