using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The list of a delivery package is the same bytes for the same package on every system, says back what was written, and is refused
/// by one code or another wherever two programs could read it two ways.
/// </summary>
public class PackageManifestTests
{
    private static byte[] Asset(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static readonly byte[] Kept = Asset("PackageManifest.json");

    private static readonly JsonElement Cases = JsonDocument.Parse(Asset("PackageCases.json")).RootElement;

    private static string H(char digit) => "sha256:" + new string(digit, 64);

    /// <summary>The kept file's package, its files and faces in an order of no kind.</summary>
    private static PackageManifest Same()
    {
        var outputs = new[] { "id-1042", "p0002" }.SelectMany(p => new ExportSize[] { new(64, 36), new(36, 64) }.Select(s => new PackageOutput(p, s))).ToList();
        var media = new PackageMedia(Still: false, new ExportRate(50, 1), 2, new PackageHold(0, 1), outputs);
        var files = outputs.SelectMany(o => new[] { (media.PictureOf(o, 0), 200L), (media.PictureOf(o, 1), 201) })
            .Concat(new[] { ("media/patterns-export.json", 2048L), ("media/people.csv", 61), ("sheet/sheet-001.png", 9000), ("desk/titles.json", 4120), ("desk/pictures/0001.png", 0), ("read-me.txt", 812) })
            .OrderBy(f => f.Item1, StringComparer.Ordinal).Select((f, i) => new PackageFile(f.Item1, f.Item2, H("0123456789abcdef"[i]))).Reverse().ToList();
        return new PackageManifest
        {
            Called = "clean",
            Release = 3,
            Media = media,
            Sheet = new PackageSheet(["sheet/sheet-001.png"], Shown: 1, HeldBack: 1),
            Fonts = [new PackageFont("Segoe UI", "Regular", H('f'), Ours: false), new PackageFont("Inter", "SemiBold", H('e'), Ours: true)],
            Notes = ["element 3 adds light to what is behind it"],
            Files = files,
        };
    }

    /// <summary>The bytes are the package's identity: no system, order of writing or line end of a checkout may change one of them.</summary>
    [Fact]
    public void TheListIsTheKeptFileByteForByte()
    {
        var (bytes, refusal) = Same().Write();
        Assert.Null(refusal);
        Assert.Equal(Encoding.UTF8.GetString(Kept), Encoding.UTF8.GetString(bytes));
        Assert.Equal(Kept, bytes);
        Assert.Equal(Kept, (Same() with { Files = Same().Files.Reverse().ToList(), Fonts = Same().Fonts.Reverse().ToList() }).Write().Bytes);
        Assert.DoesNotContain((byte)'\r', bytes);

        Assert.Equal("sha256:a2bff3a858f7e88c7a76887790fc32634deaf05932a22eab945a05c557d3bc06", PackageManifest.HashOf(bytes));
        Assert.Equal("a2bf f3a8 58f7", PackageManifest.Short(PackageManifest.HashOf(bytes)));
        Assert.Equal("", PackageManifest.Short("sha256:12"));

        // the hash is of the file as it lies there: the same list with one space more is another package
        byte[] spaced = [.. bytes, (byte)' '];
        Assert.Equal(PackageManifest.Read(bytes).Manifest!.Write().Bytes, PackageManifest.Read(spaced).Manifest!.Write().Bytes);
        Assert.NotEqual(PackageManifest.HashOf(bytes), PackageManifest.HashOf(spaced));
    }

    /// <summary>One file that another program can copy as it is: the kept list is in the table too.</summary>
    [Fact]
    public void TheTableNeedsNoOtherFile() => Assert.Equal(Encoding.UTF8.GetString(Kept), Cases.GetProperty("manifest").GetString());

    [Fact]
    public void WhatWasWrittenIsReadBack()
    {
        var same = Same();
        var still = same with
        {
            Called = "\U0001F600 \u0627\u0644\u0641\u0631\u064a\u0642 \u00e9<",
            Media = new PackageMedia(Still: true, null, 1, null, [new PackageOutput("p0001", new ExportSize(1920, 1080))]),
            Sheet = new PackageSheet(["sheet/sheet-001.png"], 0, 1),
            Ograf = new PackageOgraf(["ograf/p0001.ograf.json"]),
            Fonts = [],
            Notes = [],
            Files = [new PackageFile("media/p0001/1920x1080/p0001_1920x1080.png", 5, H('1')), new PackageFile("ograf/p0001.ograf.json", PackageLimits.Number, H('2')), .. same.Files.Where(f => !f.Path.StartsWith("media/id-", StringComparison.Ordinal) && !f.Path.StartsWith("media/p0", StringComparison.Ordinal))],
        };
        foreach (var written in new[] { same, still, same with { Media = same.Media with { Hold = null, Rate = new ExportRate(60000, 1001) } }, same with { Media = same.Media with { Hold = new PackageHold(null, 1) } } })
        {
            var (bytes, refusal) = written.Write();
            Assert.Null(refusal);
            var read = PackageManifest.Read(bytes);
            Assert.Empty(read.Unknown);
            var back = read.Manifest!;
            Assert.Equal((written.Called, written.Release), (back.Called, back.Release));
            Assert.Equal(written.Media with { Outputs = [] }, back.Media with { Outputs = [] });
            Assert.Equal(written.Media.Outputs, back.Media.Outputs);
            Assert.Equal((written.Sheet.Shown, written.Sheet.HeldBack), (back.Sheet.Shown, back.Sheet.HeldBack));
            Assert.Equal(written.Sheet.Pages, back.Sheet.Pages);
            Assert.Equal(written.Ograf?.Graphics, back.Ograf?.Graphics);
            Assert.Equal(written.Fonts.OrderBy(f => f.Family, StringComparer.Ordinal), back.Fonts);
            Assert.Equal(written.Notes, back.Notes);
            Assert.Equal(written.Files.OrderBy(f => f.Path, StringComparer.Ordinal), back.Files);
            Assert.Equal(bytes, back.Write().Bytes);
        }
    }

    /// <summary>What a reader would refuse is not written: the one who makes it is told, not the one it is brought to.</summary>
    [Fact]
    public void WhatNoReaderWouldTakeIsSaidToTheWriter()
    {
        var same = Same();
        Assert.Equal((PackageRefusal.Path, "files[2].path"), At((same with { Files = [.. same.Files.Skip(1), new PackageFile("media/con.png", 1, H('0'))] }).Write().Refusal));
        Assert.Equal((PackageRefusal.Value, "name"), At((same with { Called = new string('a', PackageLimits.Text + 1) }).Write().Refusal));
        Assert.Equal((PackageRefusal.Value, "media.rate"), At((same with { Media = same.Media with { Rate = new ExportRate(100, 2) } }).Write().Refusal));
        Assert.Equal((PackageRefusal.TooMany, "files"), At((same with { Files = Enumerable.Range(0, PackageLimits.Files + 1).Select(n => new PackageFile("a", n, "")).ToList() }).Write().Refusal));
    }

    private static (string, string) At(PackageRefusal? refusal) => (refusal?.Code ?? "", refusal?.At ?? "");

    [Fact]
    public void EveryPathOfTheTable()
    {
        var wrong = new List<string>();
        foreach (var row in Cases.GetProperty("paths").EnumerateArray())
        {
            var (path, ok) = (row.GetProperty("path").GetString()!, row.GetProperty("ok").GetBoolean());
            var trouble = PackagePath.Trouble(path);
            if (trouble.Length == 0 != ok) wrong.Add($"'{path}' ({(ok ? "allowed" : row.GetProperty("why").GetString())}): '{trouble}'");
            if (path.Length > 3) Assert.DoesNotContain(path, trouble, StringComparison.Ordinal);
        }
        Assert.Empty(wrong);
        foreach (var row in Cases.GetProperty("lists").EnumerateArray())
        {
            var paths = row.GetProperty("paths").EnumerateArray().Select(p => p.GetString()!).ToList();
            Assert.Equal((string.Join(' ', paths), row.GetProperty("code").GetString() ?? "", row.GetProperty("at").GetString() ?? ""),
                (string.Join(' ', paths), At(PackagePath.Trouble(paths, "files[].path")).Item1, At(PackagePath.Trouble(paths, "files[].path")).Item2));
        }
    }

    private static byte[] Changed(JsonElement row)
    {
        var text = Cases.GetProperty("manifest").GetString()!;
        if (row.TryGetProperty("change", out var changes))
        {
            foreach (var change in changes.EnumerateArray())
            {
                var (from, to) = (change[0].GetString()!, change[1].GetString()!);
                Assert.True(text.IndexOf(from, StringComparison.Ordinal) is >= 0 and var at && text.IndexOf(from, at + 1, StringComparison.Ordinal) < 0, $"{row}: not there exactly once");
                text = text.Replace(from, to, StringComparison.Ordinal);
            }
        }
        byte[] Round(string name) => row.TryGetProperty(name, out var hex) ? Convert.FromHexString(hex.GetString()!) : [];
        return [.. Round("before"), .. Encoding.UTF8.GetBytes(text), .. Round("after")];
    }

    /// <summary>Each odd number, text, field and value is refused by its code and place, and what is only unknown is passed over and named.</summary>
    [Fact]
    public void EveryManifestOfTheTable()
    {
        var wrong = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in Cases.GetProperty("cases").EnumerateArray())
        {
            var read = PackageManifest.Read(Changed(row));
            var (code, at) = (row.GetProperty("code").GetString() ?? "", row.GetProperty("at").GetString() ?? "");
            if (code != At(read.Refusal).Item1 || at != At(read.Refusal).Item2 || read.Manifest is null != code.Length > 0) wrong.Add($"{row.GetProperty("why")}: {code} at '{at}', and it was {read.Refusal}");
            var unknown = row.TryGetProperty("unknown", out var names) ? names.EnumerateArray().Select(n => n.GetString()).ToList() : [];
            if (code.Length == 0 && !unknown.SequenceEqual(read.Unknown)) wrong.Add($"{row.GetProperty("why")}: unknown {string.Join(", ", read.Unknown)}");
            seen.Add(code);
        }
        Assert.Empty(wrong);
        // these three are of a file's length, and of no file, and have tests of their own
        var codes = typeof(PackageRefusal).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);
        Assert.Equal([PackageRefusal.NoManifest, PackageRefusal.TooLong, PackageRefusal.TooMany], codes.Where(c => !seen.Contains(c)));
    }

    /// <summary>The words of a refusal and the names of unknown fields go to a page and a journal: nothing in them turns a line round, ends one or runs on.</summary>
    [Fact]
    public void WhatAStrangersFileSaysIsNotRepeated()
    {
        var text = Encoding.UTF8.GetString(Kept);
        var name = "x\u202e'\n" + new string('y', 100);
        var many = string.Concat(Enumerable.Range(0, 30).Select(n => string.Create(CultureInfo.InvariantCulture, $", \"u{n}\": {n}")));
        var read = PackageManifest.Read(Encoding.UTF8.GetBytes(text.Replace("\"release\": 3", $"\"release\": 3, {JsonSerializer.Serialize(name)}: 1{many}", StringComparison.Ordinal)));
        Assert.NotNull(read.Manifest);
        Assert.Equal(PackageLimits.Unknown, read.Unknown.Count);
        Assert.Equal("x___" + new string('y', 60), read.Unknown[0]);

        var refused = PackageManifest.Read(Encoding.UTF8.GetBytes(text.Replace("read-me.txt", "Quillfeather secret.txt", StringComparison.Ordinal))).Refusal!;
        Assert.Equal(PackageRefusal.Path, refused.Code);
        Assert.DoesNotContain("Quillfeather", refused.Words, StringComparison.Ordinal);
        Assert.Contains("'files[12].path'", refused.Words, StringComparison.Ordinal);
        Assert.Contains("version 7", PackageManifest.Read(Encoding.UTF8.GetBytes(text.Replace("\"version\": 1", "\"version\": 7", StringComparison.Ordinal))).Refusal!.Words, StringComparison.Ordinal);
    }

    /// <summary>The kept list with this many files, the paths as long as <paramref name="length"/>, and spaces to so many bytes.</summary>
    private static byte[] Long(int files, int length, int bytes)
    {
        const string list = "\"files\": [";
        var text = Encoding.UTF8.GetString(Kept);
        var at = text.IndexOf(list, StringComparison.Ordinal) + list.Length;
        var made = new byte[Math.Max(bytes, Kept.Length + files * (length + 120))];
        made.AsSpan().Fill((byte)' ');
        var used = Encoding.ASCII.GetBytes(text.AsSpan(0, at), made);
        var pad = string.Join('/', Enumerable.Repeat(new string('z', 48), 4))[..(length - 8)];
        for (var n = Same().Files.Count; n < files; n++)
        {
            used += Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{{\"path\":\"{pad}{n:D8}\",\"size\":{n},\"hash\":\"{H('a')}\"}},"), made.AsSpan(used));
        }
        Encoding.ASCII.GetBytes(text.AsSpan(at), made.AsSpan(used));
        return made;
    }

    /// <summary>The longest list there may be costs what it lists, not a tree of every word in it; one file or one byte more is refused.</summary>
    [Fact]
    public void TheLongestListIsReadInsideABound()
    {
        const int longest = 128 * 1024 * 1024;
        Assert.Equal((250_000, longest), (PackageLimits.Files, PackageLimits.Manifest));
        var bytes = Long(PackageLimits.Files, PackagePath.Longest, longest);
        Assert.Equal(longest, bytes.Length);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var read = PackageManifest.Read(bytes);
        var cost = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Null(read.Refusal);
        Assert.Equal(PackageLimits.Files, read.Manifest!.Files.Count);
        Assert.InRange(cost, 100_000_000, 500_000_000);

        Assert.Equal(PackageRefusal.TooLong, PackageManifest.Read([.. bytes, (byte)' ']).Refusal?.Code);
        Assert.Equal((PackageRefusal.TooMany, "files"), At(PackageManifest.Read(Long(PackageLimits.Files + 1, 8, 0)).Refusal));
    }

    /// <summary>An object with no end of fields is refused, and does not make a set of names without end.</summary>
    [Fact]
    public void AnObjectWithTooManyFieldsIsRefused()
    {
        var fields = string.Concat(Enumerable.Range(0, PackageLimits.Fields + 1).Select(n => string.Create(CultureInfo.InvariantCulture, $"\"u{n}\": 0, ")));
        var text = Encoding.UTF8.GetString(Kept).Replace("\"release\": 3", $"{fields}\"release\": 3", StringComparison.Ordinal);
        Assert.Equal(PackageRefusal.TooMany, PackageManifest.Read(Encoding.UTF8.GetBytes(text)).Refusal?.Code);
    }
}
