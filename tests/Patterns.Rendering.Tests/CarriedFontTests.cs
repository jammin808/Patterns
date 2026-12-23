using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Patterns.Rendering;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The fonts that travel with the app are the ones that were read and licensed: each embedded file is held to its bytes, for
/// the place they come from moves, and each one loads as the family and the weight the shaper asks it for.
/// </summary>
public class CarriedFontTests
{
    private const string Folder = "Patterns.Rendering.Assets.Noto.";

    [Theory]
    [InlineData("NotoSansArabic-Regular.ttf", 234_892, "bdff3e5659d67e67def05b33f749683b9376ae819d65d3dd62ac4640b3aaef48")]
    [InlineData("NotoSansArabic-SemiBold.ttf", 250_512, "c3fba0d014108e86247cf19ea2fd7f28e53b13f0f6180c755a2b4d7da404d18e")]
    [InlineData("NotoSansHebrew-Regular.ttf", 26_860, "cdefaf8efd47045f6820928eba84db5bed7557539328952b5f828315485e02ee")]
    [InlineData("NotoSansHebrew-SemiBold.ttf", 27_100, "1554039810a7059296f4eea651927e32f7219dc6f220ab70e449c69906769c95")]
    [InlineData("NotoSansDevanagari-Regular.ttf", 243_520, "4e3c66638958c3e2ab5d37f47a8deb89fffeb7be9985c665a519bbc7ba762313")]
    [InlineData("NotoSansDevanagari-SemiBold.ttf", 245_988, "943a11e02d0d282bed619951ab4dc9a4912e9fceb00441bf4aacd54fa57b6e63")]
    [InlineData("NotoSansThai-Regular.ttf", 37_780, "61cf814eec46b294d6ea4401ac295d0cecd5207bd2331dcc5a15e7301d30ee44")]
    [InlineData("NotoSansThai-SemiBold.ttf", 38_520, "d19ec702c2ddc26f74ccf934342147afd8bce43eb1435fa46a06ab93e368011b")]
    public void ACarriedFontIsTheFileThatWasTaken(string file, int bytes, string sha256)
    {
        using var stream = typeof(FontBook).Assembly.GetManifestResourceStream(Folder + file);
        Assert.NotNull(stream);
        using var data = SKData.Create(stream);
        Assert.Equal(bytes, data.Size);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(data.AsSpan())));

        using var face = SKTypeface.FromData(data);
        var name = Regex.Match(file, "^NotoSans([A-Za-z]+)-(Regular|SemiBold)", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.StartsWith("Noto Sans " + name.Groups[1].Value, face.FamilyName, StringComparison.Ordinal);
        Assert.Equal(name.Groups[2].Value == "Regular" ? 400 : 600, face.FontWeight);
    }

    [Fact]
    public void NoFontTravelsUnheld()
    {
        var carried = typeof(FontBook).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Folder, StringComparison.Ordinal)).ToList();
        var held = typeof(CarriedFontTests).GetMethod(nameof(ACarriedFontIsTheFileThatWasTaken))!
            .GetCustomAttributesData().Count(a => a.AttributeType == typeof(InlineDataAttribute));
        Assert.True(carried.Count == held, string.Create(CultureInfo.InvariantCulture, $"{carried.Count} carried fonts and {held} held to their bytes: {string.Join(", ", carried)}"));
    }
}
