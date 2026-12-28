using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What becomes of a text of the show in a package's titles.</summary>
public enum PackageFate
{
    /// <summary>It goes along as it is, but for what the title never shows: a file's name an element has, and an element's words where it shows others.</summary>
    Carried,
    /// <summary>It is there with something else in it: a path of the package for one of this machine, or nothing for a name that was typed to try the design.</summary>
    Rewritten,
    /// <summary>It is not there, not even empty.</summary>
    LeftOut,
}

/// <summary>
/// Every text somebody can put into a design, a brand kit or a person, and what becomes of each in a package. A package is
/// handed on, so nothing goes into it because nobody thought of it: a text that is not in this table is written into no package.
/// </summary>
public static partial class PackageTexts
{
    public static IReadOnlyDictionary<(Type Of, string Text), PackageFate> Fates { get; } = Table();

    private static Dictionary<(Type, string), PackageFate> Table()
    {
        var table = new Dictionary<(Type, string), PackageFate>();
        void Are(PackageFate fate, Type of, params string[] texts)
        {
            foreach (var text in texts) table.Add((of, text), fate);
        }
        Are(PackageFate.Carried, typeof(LowerThirdDesign), nameof(LowerThirdDesign.Name), nameof(LowerThirdDesign.Preset), nameof(LowerThirdDesign.DateText), nameof(LowerThirdDesign.TimeText));
        Are(PackageFate.Rewritten, typeof(LowerThirdDesign), nameof(LowerThirdDesign.PersonName), nameof(LowerThirdDesign.PersonRole), nameof(LowerThirdDesign.Company));
        Are(PackageFate.LeftOut, typeof(LowerThirdDesign), nameof(LowerThirdDesign.Id), nameof(LowerThirdDesign.OnAirText), nameof(LowerThirdDesign.PreviewText));

        Are(PackageFate.LeftOut, typeof(TitleOrigin), nameof(TitleOrigin.Package), nameof(TitleOrigin.Hash), nameof(TitleOrigin.Taken));

        Are(PackageFate.LeftOut, typeof(CoveredPicture), nameof(CoveredPicture.Photo), nameof(CoveredPicture.Own));

        // a layout knows its elements by their ids
        Are(PackageFate.Carried, typeof(LowerThirdElement), nameof(LowerThirdElement.Id), nameof(LowerThirdElement.Name), nameof(LowerThirdElement.Text), nameof(LowerThirdElement.TextColor), nameof(LowerThirdElement.FontFamily),
            nameof(LowerThirdElement.FillColor), nameof(LowerThirdElement.FillColor2), nameof(LowerThirdElement.BorderColor), nameof(LowerThirdElement.ShadowColor), nameof(LowerThirdElement.GlowColor), nameof(LowerThirdElement.ChaserColor));
        Are(PackageFate.Rewritten, typeof(LowerThirdElement), nameof(LowerThirdElement.Path));
        Are(PackageFate.Carried, typeof(LowerThirdPlace), nameof(LowerThirdPlace.ElementId));
        Are(PackageFate.Carried, typeof(ParticleOptions), nameof(ParticleOptions.Preset), nameof(ParticleOptions.ColorsCsv), nameof(ParticleOptions.BackgroundColor));
        Are(PackageFate.Carried, typeof(FractalOptions), nameof(FractalOptions.Preset), nameof(FractalOptions.ColorsCsv));
        Are(PackageFate.LeftOut, typeof(FractalOptions), nameof(FractalOptions.AudioDevice));

        Are(PackageFate.Carried, typeof(BrandKit), nameof(BrandKit.CompanyName), nameof(BrandKit.PrimaryColor), nameof(BrandKit.SecondaryColor), nameof(BrandKit.AccentColor),
            nameof(BrandKit.BackgroundColor), nameof(BrandKit.TextColor), nameof(BrandKit.FontFamily));
        Are(PackageFate.Rewritten, typeof(BrandKit), nameof(BrandKit.LogoPath));

        Are(PackageFate.Carried, typeof(LowerThirdEntry), nameof(LowerThirdEntry.SheetId), nameof(LowerThirdEntry.Name), nameof(LowerThirdEntry.Role), nameof(LowerThirdEntry.Company));
        Are(PackageFate.Rewritten, typeof(LowerThirdEntry), nameof(LowerThirdEntry.Photo));
        Are(PackageFate.LeftOut, typeof(LowerThirdEntry), nameof(LowerThirdEntry.Id), nameof(LowerThirdEntry.Note), nameof(LowerThirdEntry.OnAirText), nameof(LowerThirdEntry.PreviewText), nameof(LowerThirdEntry.NameTrouble));
        return table;
    }

    /// <summary>The show's own JSON of a design or a brand kit without the texts that are left out or that nobody decided on, and without where a design came from or whose photograph is in it.</summary>
    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new TolerantEnumConverterFactory() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                static info =>
                {
                    for (var i = info.Properties.Count - 1; i >= 0; i--)
                    {
                        var property = info.Properties[i];
                        if (property.PropertyType == typeof(TitleOrigin) || property.PropertyType == typeof(CoveredPicture)
                            || (property.AttributeProvider is MemberInfo text && HoldsText(property.PropertyType) && Fates.GetValueOrDefault((info.Type, text.Name), PackageFate.LeftOut) == PackageFate.LeftOut)) info.Properties.RemoveAt(i);
                    }
                },
            },
        },
    };

    /// <summary>A text, or a list of them.</summary>
    internal static bool HoldsText(Type type) => type == typeof(string) || typeof(IEnumerable<string>).IsAssignableFrom(type);

    /// <summary>The first text of this object that goes along as it is and holds a place on somebody's disk, by its name in the model; null for none.</summary>
    internal static string? WithAPath(object of)
    {
        foreach (var ((type, text), fate) in Fates)
        {
            if (fate == PackageFate.Carried && type == of.GetType() && type.GetProperty(text)!.GetValue(of) is string words && HoldsAPath(words)) return text;
        }
        return null;
    }

    /// <summary>The words hold a whole path: of a drive, a share or a folder every such system has. A web address is none.</summary>
    public static bool HoldsAPath(string words) => APath().IsMatch(words);

    [GeneratedRegex(@"(?<![\p{L}\p{N}])[A-Za-z]:(\\|/[^/\s])|\\\\[^\\\s]|file:/|(?<![\p{L}\p{N}.:/\\~_-])(~|/(home|root|mnt|media|run|var|tmp|etc|opt|srv|usr|private|Users|Volumes|Applications|Library))/[^/\s]", RegexOptions.CultureInvariant)]
    private static partial Regex APath();
}
