using System.Collections.Concurrent;
using System.Globalization;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Patterns.Rendering;

/// <summary>
/// Which font draws what: the family a design names, the fonts that travel with the app, and the machine's own for the rest.
/// An answer is kept for the life of the process and its typeface never disposed, for a line on another thread may hold it.
/// The font manager is asked without a lock: two threads may ask the same thing once.
/// </summary>
public sealed class FontBook
{
    /// <summary>The weight from which a line is a heavy one and takes the heavy carried face.</summary>
    private const int Heavy = 600;

    private const int FamiliesKept = 128;
    private const int CharactersKept = 1024;

    /// <summary>The families Windows lists for the scripts too large to carry, best first.</summary>
    private static readonly string[] Kana = { "Yu Gothic UI", "Yu Gothic" };
    private static readonly string[] Hangul = { "Malgun Gothic" };
    private static readonly string[] Han = { "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI", "Yu Gothic UI" };
    private static readonly string[] HanInJapanese = { "Yu Gothic UI", "Yu Gothic", "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI" };
    private static readonly string[] HanInKorean = { "Malgun Gothic", "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI", "Yu Gothic UI" };

    private readonly Func<string, SKFontStyle, SKTypeface?> _family;
    private readonly Func<int, SKFontStyle, string?, SKTypeface?> _character;
    private readonly Func<IReadOnlyCollection<string>> _listed;

    private readonly ConcurrentDictionary<(string Family, bool Bold), SKTypeface> _families = new();
    private readonly ConcurrentDictionary<string, bool> _here = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Family, bool Heavy), SKTypeface?> _named = new();
    private readonly ConcurrentDictionary<(int Character, bool Heavy, string Language), SKTypeface?> _characters = new();

    /// <summary>A book over the machine's fonts; a test hands in its own answers for a family, a character and the list of families.</summary>
    public FontBook(Func<string, SKFontStyle, SKTypeface?>? family = null, Func<int, SKFontStyle, string?, SKTypeface?>? character = null, Func<IReadOnlyCollection<string>>? families = null)
    {
        _family = family ?? (static (name, style) => SKFontManager.Default.MatchFamily(name, style));
        _character = character ?? (static (cp, style, language) => SKFontManager.Default.MatchCharacter(null, style, language is null ? null : new[] { language }, cp));
        _listed = families ?? (static () => SKFontManager.Default.FontFamilies.ToArray());
    }

    /// <summary>The process's book: every sink, the checks and the warm-up share its answers.</summary>
    public static FontBook Shared { get; } = new();

    /// <summary>The typeface of a family by name, the built-in Inter for no name and for one the machine does not answer: text never disappears.</summary>
    public SKTypeface Family(string family, bool bold)
    {
        var builtIn = bold ? Typefaces.SemiBold : Typefaces.Regular;
        if (string.IsNullOrWhiteSpace(family)) return builtIn;
        if (_families.TryGetValue((family, bold), out var kept)) return kept;
        SKTypeface? found = null;
        try
        {
            using var style = StyleOf(bold ? (int)SKFontStyleWeight.Bold : (int)SKFontStyleWeight.Normal);
            found = _family(family, style);
        }
        catch
        {
            // No answer is the built-in face's turn, below.
        }
        return Keep(_families, (family, bold), found ?? builtIn, FamiliesKept);
    }

    /// <summary>
    /// Whether a named family is on this machine. A font manager may answer a name it does not have with another family, so the
    /// answer counts only under its own name or when the machine lists the name asked for. No name is the built-in face, always here, and so
    /// is its own name where the machine has no family of it: the air draws the very font asked for. A font manager that throws has not
    /// got the family for the air either (<see cref="Family"/>), and is asked again.
    /// </summary>
    public bool Has(string family)
    {
        if (string.IsNullOrWhiteSpace(family)) return true;
        if (_here.TryGetValue(family, out var kept)) return kept;
        var builtIn = string.Equals(family, Typefaces.Regular.FamilyName, StringComparison.OrdinalIgnoreCase);
        bool here;
        try
        {
            using var style = StyleOf((int)SKFontStyleWeight.Normal);
            var found = _family(family, style);
            here = found is null
                ? builtIn
                : string.Equals(found.FamilyName, family, StringComparison.OrdinalIgnoreCase) || _listed().Contains(family, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return builtIn;                                                            // the air draws the built-in face for it: said, and not kept
        }
        return Keep(_here, family, here, FamiliesKept);
    }

    /// <summary>
    /// Asks once for everything a first line in each script would wait for: the carried faces first, which need nothing of the
    /// machine, then the machine's own for the large scripts, and a line of each laid out. A step that fails costs that step
    /// alone; the failures are thrown together once the rest is done.
    /// </summary>
    public void Warm()
    {
        var failures = new List<Exception>();
        void Step(Action ask)
        {
            try
            {
                ask();
            }
            catch (Exception ex)
            {
                failures.Add(ex);
            }
        }

        void Lines(params string[] lines)
        {
            foreach (var asked in new[] { Typefaces.Regular, Typefaces.SemiBold })
                foreach (var line in lines)
                    Step(() =>
                    {
                        using var font = new SKFont(asked, 16) { Subpixel = true, Edging = SKFontEdging.SubpixelAntialias };
                        LineShaper.Build(LineShaper.Lay(line, asked, this), font).Dispose();
                    });
        }

        Lines("Anna", "محمد", "דוד", "प्रिया", "สมชาย");
        foreach (var name in HanInJapanese.Concat(HanInKorean).Distinct())
        {
            Step(() => Named(name, heavy: false));
            Step(() => Named(name, heavy: true));
        }
        Lines("王小明", "たろう", "김민준");
        if (failures.Count > 0) throw new AggregateException(failures);
    }

    /// <summary>
    /// The font for characters the one asked for does not have: the built-in Inter, a carried face, then for Han, kana and Hangul
    /// the family Windows ships, then whatever the machine finds. Null when none has them all. The script's sample letter is asked for before the
    /// character itself, so a name's font never depends on which name was looked up before it.
    /// </summary>
    internal SKTypeface? For(ReadOnlySpan<int> need, HB.Script script, int weight, string language)
    {
        // Two weights and no more: whatever a design's own font weighs, its borrowed letters are ones the warm-up has asked for.
        var heavy = weight >= Heavy;
        var builtIn = heavy ? Typefaces.SemiBold : Typefaces.Regular;
        if (FaceTables.Has(builtIn, need)) return builtIn;

        foreach (var carried in heavy ? Carried.Heavy : Carried.Regular)
            if (carried.Value is { } face && FaceTables.Has(face, need)) return face;

        foreach (var name in NamesFor(script, language))
            if (Named(name, heavy) is { } face && FaceTables.Has(face, need)) return face;

        // Another font's private character is another picture, and a font that draws an unassigned one draws its number.
        foreach (var cp in need)
            if (CharUnicodeInfo.GetUnicodeCategory(cp) is UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned) return null;

        if (SampleOf(script) is var sample and not 0 && Character(sample, heavy, language) is { } ofScript && FaceTables.Has(ofScript, need)) return ofScript;
        foreach (var cp in need)
            if (Character(cp, heavy, language) is { } ofCharacter && FaceTables.Has(ofCharacter, need)) return ofCharacter;
        return null;
    }

    /// <summary>A family counts only when the answer bears its name: a substitute is a font nobody asked for.</summary>
    private SKTypeface? Named(string family, bool heavy)
    {
        if (_named.TryGetValue((family, heavy), out var kept)) return kept;
        using var style = StyleOf(heavy ? Heavy : (int)SKFontStyleWeight.Normal);
        var found = _family(family, style);
        var own = found is not null && string.Equals(found.FamilyName, family, StringComparison.OrdinalIgnoreCase) ? found : null;
        return Keep(_named, (family, heavy), own, FamiliesKept);
    }

    private SKTypeface? Character(int cp, bool heavy, string language)
    {
        if (_characters.TryGetValue((cp, heavy, language), out var kept)) return kept;
        using var style = StyleOf(heavy ? Heavy : (int)SKFontStyleWeight.Normal);
        var found = _character(cp, style, language.Length == 0 ? null : language);
        return Keep(_characters, (cp, heavy, language), found is not null && found.ContainsGlyph(cp) ? found : null, CharactersKept);
    }

    private static string[] NamesFor(HB.Script script, string language)
    {
        if (script == HB.Script.Hiragana || script == HB.Script.Katakana) return Kana;
        if (script == HB.Script.Hangul) return Hangul;
        if (script != HB.Script.Han) return Array.Empty<string>();
        return language switch { "ja" => HanInJapanese, "ko" => HanInKorean, _ => Han };
    }

    /// <summary>A letter every font of the script has; 0 for a script with none set, whose own characters are asked for instead.</summary>
    private static int SampleOf(HB.Script script) => Samples.TryGetValue(script, out var letter) ? letter : 0;

    private static readonly Dictionary<HB.Script, int> Samples = new()
    {
        [HB.Script.Latin] = 'a', [HB.Script.Greek] = 0x3B1, [HB.Script.Cyrillic] = 0x430, [HB.Script.Armenian] = 0x561, [HB.Script.Georgian] = 0x10D0,
        [HB.Script.Arabic] = 0x628, [HB.Script.Hebrew] = 0x5D0, [HB.Script.Devanagari] = 0x915, [HB.Script.Bengali] = 0x995, [HB.Script.Gurmukhi] = 0xA15,
        [HB.Script.Gujarati] = 0xA95, [HB.Script.Oriya] = 0xB15, [HB.Script.Tamil] = 0xB95, [HB.Script.Telugu] = 0xC15, [HB.Script.Kannada] = 0xC95,
        [HB.Script.Malayalam] = 0xD15, [HB.Script.Sinhala] = 0xD9A, [HB.Script.Thai] = 0xE01, [HB.Script.Lao] = 0xE81, [HB.Script.Tibetan] = 0xF40,
        [HB.Script.Myanmar] = 0x1000, [HB.Script.Khmer] = 0x1780, [HB.Script.Ethiopic] = 0x1200, [HB.Script.Han] = 0x4E2D,
        [HB.Script.Hiragana] = 0x3042, [HB.Script.Katakana] = 0x3042, [HB.Script.Hangul] = 0xAC00,
    };

    private static SKFontStyle StyleOf(int weight) => new(weight, (int)SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);

    /// <summary>A full table is emptied before the next answer goes in; what a line holds is not disposed by it.</summary>
    private static TValue Keep<TKey, TValue>(ConcurrentDictionary<TKey, TValue> table, TKey key, TValue answer, int kept) where TKey : notnull
    {
        if (table.Count >= kept) table.Clear();
        return table.GetOrAdd(key, answer);
    }

    /// <summary>Noto Sans for the scripts Inter has no letters of, each face read when a line first needs one.</summary>
    private static class Carried
    {
        private static readonly string[] Scripts = { "Arabic", "Hebrew", "Devanagari", "Thai" };

        internal static readonly Lazy<SKTypeface?>[] Regular = Faces("Regular");
        internal static readonly Lazy<SKTypeface?>[] Heavy = Faces("SemiBold");

        private static Lazy<SKTypeface?>[] Faces(string weight) =>
            Scripts.Select(script => new Lazy<SKTypeface?>(() => Typefaces.LoadEmbedded($"NotoSans{script}-{weight}.ttf"))).ToArray();
    }
}
