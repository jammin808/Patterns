using Patterns.App.Services;
using Patterns.Rendering;
using SkiaSharp;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>What <c>--verify-runtime</c> says of the machine's text: a script that travels and cannot be laid out fails it, a Chinese face the machine lacks does not.</summary>
public class RuntimeTextTests
{
    private const string Carried = "Text: ok — Arabic, Hebrew, Devanagari and Thai laid out; ";

    private static FontBook Bare(SKTypeface? chinese = null) => new((_, _) => null, (cp, _, _) => cp == '中' ? chinese : null, () => Array.Empty<string>());

    private static Func<string, SKTypeface, LineLayout> By(FontBook book) => (text, asked) => LineShaper.Lay(text, asked, book);

    /// <summary>A layout that threw on its way: the machine's fonts asked, and no answer.</summary>
    private static LineLayout FallenOver()
    {
        var layout = By(new FontBook((_, _) => null, (_, _, _) => throw new InvalidOperationException("no fonts"), () => Array.Empty<string>()))("中", Typefaces.Regular);
        Assert.True(layout.Failed);
        return layout;
    }

    [Fact]
    public void ThisBuildLaysOutEveryScriptThatTravels()
    {
        var (ok, words) = RuntimeCheck.TextWords(By(new FontBook()));
        Assert.True(ok, words);
        Assert.StartsWith(Carried, words);
        Assert.Matches("; 中(: no font here| by '.+' in [0-9]+ ms)$", words);
    }

    [Fact]
    public void AMachineWithNoChineseFaceIsToldAndDoesNotFail()
        => Assert.Equal((true, Carried + "中: no font here"), RuntimeCheck.TextWords(By(Bare())));

    [Theory]
    [InlineData("محمد", "Arabic")]
    [InlineData("प्रिया", "Devanagari")]
    [InlineData("น้ำ", "Thai")]
    public void AScriptThatIsNotLaidOutFailsByItsNameAndItsWeight(string word, string script)
    {
        var lay = By(Bare());
        void Fails(string weights, Func<SKTypeface, LineLayout?> instead)
        {
            var lost = string.Join(", ", weights.Split(' ').Select(w => $"{script} {w}"));
            Assert.Equal((false, $"Text: FAILED — {lost} not laid out in the font that travels; 中: no font here"),
                RuntimeCheck.TextWords((t, asked) => (t == word ? instead(asked) : null) ?? lay(t, asked)));
        }

        // The shaper falls over; no face draws it; another face stands in for the one that travels; it is not shaped at all.
        Fails("Regular SemiBold", _ => FallenOver());
        Fails("Regular SemiBold", asked => lay("中", asked));
        Fails("Regular SemiBold", asked => lay("דוד", asked));
        Fails("Regular SemiBold", asked => lay("Anna", asked));
        // One of the two files did not travel, and the other weight, or nothing, stands in for it.
        Fails("SemiBold", asked => asked == Typefaces.SemiBold ? lay(word, Typefaces.Regular) : null);
        Fails("Regular", asked => asked == Typefaces.Regular ? lay("中", asked) : null);
    }

    [Fact]
    public void AShaperThatFallsOverOnChineseFails()
    {
        var lay = By(Bare());
        var (ok, words) = RuntimeCheck.TextWords((t, asked) => t == "中" ? FallenOver() : lay(t, asked));
        Assert.False(ok);
        Assert.EndsWith("中: could not be laid out", words);
    }
}
