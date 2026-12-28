using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.LowerThirds.Package;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>docs/PACKAGE.md is what somebody writes a reader from who has never seen this code: its examples are read here, and its words are the code's.</summary>
public class PackagePaperTests
{
    private static readonly string Paper = File.ReadAllText(Path.Combine(CompanionModuleContractTests.RepoRoot()!, "docs", "PACKAGE.md")).ReplaceLineEndings("\n");

    private static string Example(int n) => Paper.Split("```json\n")[n + 1].Split("\n```")[0];

    /// <summary>The first cell of every row under a table's heading, each word in ticks on its own.</summary>
    private static List<string> Firsts(string heading)
    {
        var rows = Paper[(Paper.IndexOf($"\n| {heading} | ", StringComparison.Ordinal) + 1)..].Split('\n').Skip(2).TakeWhile(l => l.StartsWith("| ", StringComparison.Ordinal));
        return rows.SelectMany(r => r.Split(" | ")[0].Split('`').Where((_, i) => i % 2 == 1)).ToList();
    }

    private static List<string> Codes(Type of) => of.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();

    [Fact]
    public void TheExampleIsAWholeListAndTheOneThatIsWritten()
    {
        var read = PackageManifest.Read(Encoding.UTF8.GetBytes(Example(0)));
        Assert.Null(read.Refusal);
        Assert.Empty(read.Unknown);
        var (written, refusal) = read.Manifest!.Write();
        Assert.Null(refusal);
        // the same fields with the same values, and in the same order
        Assert.Equal(JsonNode.Parse(Example(0))!.ToJsonString(), JsonNode.Parse(written)!.ToJsonString());

        // every field of it is told of, by its place or with the object it is in
        var fields = Firsts("Field");
        foreach (var (name, value) in JsonNode.Parse(written)!.AsObject())
        {
            if (name != "media") Assert.Contains(name, fields);
            else Assert.All(value!.AsObject(), f => Assert.Contains("media." + f.Key, fields));
        }
        Assert.All(fields, f => Assert.True(f.StartsWith("media.", StringComparison.Ordinal) ? JsonNode.Parse(written)!["media"]!.AsObject().ContainsKey(f[6..]) : JsonNode.Parse(written)!.AsObject().ContainsKey(f), f));
    }

    [Fact]
    public void TheApprovalIsOneThatIsRead()
    {
        var approval = PackageApproval.Read(Encoding.UTF8.GetBytes(Example(1)));
        Assert.Equal("Name as typed", approval!.By);
        Assert.Contains($"At most {PackageApproval.Longest} bytes", Paper, StringComparison.Ordinal);
        Assert.Contains($"`by` is 1 to {PackageApproval.LongestName} characters", Paper, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryStateFindingAndRefusalOfTheCodeIsThereAndNoOther()
    {
        Assert.Equal(Enum.GetNames<PackageState>().Order(), Firsts("State").Order());
        Assert.Equal(Codes(typeof(PackageFinding)).Order(), Firsts("Finding").Order());
        Assert.Equal(Codes(typeof(PackageRefusal)).Order(), Firsts("Refusal").Order());
    }

    [Fact]
    public void TheLimitsAndTheNamesAreTheCodes()
    {
        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);
        static string Kept(double machine) => N(MemoryBudget.TitlePixels(MemoryBudget.PictureCacheBytes(machine * 1024)) / 1_000_000);
        string[] said =
        [
            $"{N(PackageLimits.Files)} files, a list of {N(PackageLimits.Manifest)} bytes (128 MiB) and {N(PackageLimits.Depth)} levels deep, {N(ExportLimits.People)} people, {N(ExportLimits.Sizes)} sizes. A text that is no path has at most {N(PackageLimits.Text)} characters",
            $"has at most {N(PackageLimits.ListRoom)} bytes and {N(PackageLimits.ListRoomOfAFile)} more for each file listed here, and never more than this list may have; and at most {N(PackageLimits.Rows)} JSON tokens and {N(PackageLimits.ListTokensOfAFile)} more for each\nfile",
            $"at most {N(PackagePath.Parts)} parts and {N(PackagePath.Longest)} characters",
            $"has at most {N(PackagePath.LongestPart)} characters",
            $"| `name` | 1 to {N(ExportNames.SetNameLength)} characters",
            $"| `release` | 1 to {N(PackageLimits.Releases)} |",
            $"the pictures of each output, 1 to {N(PackageLimits.Frames)}.",
            $"## 2. The list, `{PackageManifest.Name}`",
            $"## 5. The approval, `{PackageManifest.Approval}`",
            $"## 6. The live titles, `{PackageManifest.TitlesFile}`",
            $"At most {N(PackageLimits.Titles / (1024 * 1024))} MB of titles and {N(PackageLimits.TitlePicture / (1024 * 1024))} MB for one picture's file; a design of at most {N(PackageLimits.Elements)} elements, {N(PackageLimits.Moving)} of them particles",
            $"opens at most {N(MemoryBudget.PictureCapacity)} pictures, and by the memory of the computer at most {Kept(7.9)} megapixels under 8 GB, {Kept(31.9)} under 32 GB and {Kept(32)} from there on",
            $"`{PackageManifest.Begin}`",
            $"`{ExportMarker.Begin}`",
            $"  {PackageReadMe.Name} ",
        ];
        Assert.All(said, s => Assert.Contains(s, Paper, StringComparison.Ordinal));
        foreach (var name in new[] { "Thumbs.db", "desktop.ini", ".DS_Store", "._" })
        {
            Assert.True(PackagePath.IsOfASystem(name));
            Assert.Contains($"`{name}`", Paper, StringComparison.Ordinal);
        }
    }
}
