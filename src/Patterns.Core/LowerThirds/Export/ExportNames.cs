using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// The names in a set. A path holds a person's number and never their name. One set of rules on every system, Windows'
/// own, so a set made on one can be moved to another.
/// </summary>
public static partial class ExportNames
{
    /// <summary>The longest set name, in UTF-16 units.</summary>
    public const int SetNameLength = 64;

    /// <summary>The longest full path most programs on Windows open.</summary>
    public const int LongestPath = 259;

    /// <summary>The longest list of numbers written out in the name of a set of some people.</summary>
    private const int SomeLength = 24;

    /// <summary>The name of a set that has no other.</summary>
    public const string Unnamed = "lower-third";

    private static readonly System.Buffers.SearchValues<char> Invalid = System.Buffers.SearchValues.Create("<>:\"/\\|?*");

    /// <summary>"p0007".</summary>
    public static string PersonFolder(int number) => "p" + number.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>One picture's path inside the set, with '/': "p0007/1920x1080/p0007_1920x1080_00012.png"; no frame is a still.</summary>
    public static string PictureOf(int number, ExportSize size, long? frame)
    {
        var person = PersonFolder(number);
        var at = frame is { } n ? "_" + n.ToString("D5", CultureInfo.InvariantCulture) : "";
        return $"{person}/{size}/{person}_{size}{at}.png";
    }

    /// <summary>A path <see cref="PictureOf"/> gives, for some person, size and frame.</summary>
    public static bool IsPicture(string path) => APicture().IsMatch(path);

    /// <summary>A folder such a picture is in: "p0007" or "p0007/1920x1080".</summary>
    public static bool IsFolderOfASet(string path) => AFolder().IsMatch(path);

    [GeneratedRegex(@"\A(p[0-9]{4})/([0-9]{1,5}x[0-9]{1,5})/\1_\2(_[0-9]{5,})?\.png\z", RegexOptions.CultureInvariant)]
    private static partial Regex APicture();

    [GeneratedRegex(@"\Ap[0-9]{4}(/[0-9]{1,5}x[0-9]{1,5})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AFolder();

    /// <summary>
    /// A name a folder can have: the characters Windows refuses and the marks that turn a line round become '_', the dots and
    /// spaces at its end go, a device's name gets a '_' before it, and it is no longer than <see cref="SetNameLength"/>.
    /// </summary>
    public static string Safe(string? name)
    {
        var clean = Trimmed(Cut(Composed(Replaced(name ?? ""))));
        if (clean.Length == 0) return Unnamed;
        // '.' at the head hides a folder on some systems and is how the export's own work folders begin
        return clean[0] == '.' || IsDevice(clean) ? Trimmed(Cut("_" + clean)) : clean;
    }

    /// <summary>
    /// The set of some people out of a list, beside the set of them all and beside the set of any others: "Clean 0007",
    /// "Clean 0001-0002", "Clean 0001,0004". Too many runs of numbers to write are the first, the last and a mark that is
    /// the same for the same people.
    /// </summary>
    public static string ForSome(string setName, IReadOnlyList<int> numbers)
    {
        var runs = new List<(int From, int To)>();
        foreach (var n in numbers.Order())
        {
            if (runs.Count > 0 && runs[^1].To == n - 1) runs[^1] = (runs[^1].From, n);
            else runs.Add((n, n));
        }
        static string Four(int n) => n.ToString("D4", CultureInfo.InvariantCulture);
        var who = string.Join(',', runs.Select(r => r.From == r.To ? Four(r.From) : $"{Four(r.From)}-{Four(r.To)}"));
        if (who.Length > SomeLength)
        {
            var mark = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(who)))[..8];
            who = $"{Four(runs[0].From)}-{Four(runs[^1].To)} {mark}";
        }
        return Safe(Trimmed(Cut(Safe(setName), SetNameLength - who.Length - 1)) + " " + who);
    }

    /// <summary>
    /// The words hold this person's name, whatever its case, its accents, its width, its spacing, its punctuation and the
    /// order of its words: all of it, or two words of it (a sheet's "Dr" and a middle initial are not in a design's name), or
    /// the words are nothing but words of the name. One word of a longer name beside other words is not seen: a design called
    /// after a colour or a place would be somebody's too often.
    /// </summary>
    public static bool Holds(string words, string person)
    {
        var name = person.Trim();
        if (name.Length == 0 || words.Length == 0) return false;
        if (In(words, name)) return true;                          // a name of marks alone has no words
        var ofName = Words(name);
        var ofWords = Words(words);
        if (ofName.Count == 0 || ofWords.Count == 0) return false;
        var run = string.Concat(ofWords);
        if (In(run, string.Concat(ofName))) return true;
        bool Held(string w) => ofWords.Exists(o => Same(o, w)) || (w.Length > 2 && In(run, w));
        if (ofName.TrueForAll(Held) || ofName.Where(w => w.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).Count(Held) > 1) return true;
        return run.Length > 1 && MadeOf(run, ofName);
    }

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;

    private static bool In(string words, string part) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(words, part, Loose) >= 0;

    private static bool Same(string a, string b) => CultureInfo.InvariantCulture.CompareInfo.Compare(a, b, Loose) == 0;

    /// <summary>The runs of letters and digits, each with the marks on it.</summary>
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        void End()
        {
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }
        foreach (var rune in text.EnumerateRunes())
        {
            var mark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            if (Rune.IsLetterOrDigit(rune) || (mark && word.Length > 0)) word.Append(rune.ToString());
            else End();
        }
        End();
        return words;
    }

    /// <summary>The text is nothing but these words set one after another, in any order.</summary>
    private static bool MadeOf(string text, List<string> words)
    {
        var reached = new SortedSet<int> { 0 };                    // the places a word of the name may begin at
        while (reached.Count > 0)
        {
            var at = reached.Min;
            if (at == text.Length) return true;
            reached.Remove(at);
            foreach (var w in words)
            {
                if (CultureInfo.InvariantCulture.CompareInfo.IsPrefix(text.AsSpan(at), w, Loose, out var length) && length > 0) reached.Add(at + length);
            }
        }
        return false;
    }

    /// <summary>
    /// A cell a spreadsheet opens as text: one that begins as a formula does gets a "'" first. For the set's own list only,
    /// for the desk's own sheet has to come back as it went out.
    /// </summary>
    public static string AsText(string cell) => cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + cell : cell;

    /// <summary>Control characters, the ones Windows refuses, half a pair and the marks that turn a line round, each a '_'.</summary>
    private static string Replaced(string name)
    {
        var clean = new StringBuilder(name.Length);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsHighSurrogate(c) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1])) clean.Append(c).Append(name[++i]);
            else clean.Append(char.IsSurrogate(c) || char.IsControl(c) || Invalid.Contains(c) || Turns(c) ? '_' : c);
        }
        return clean.ToString();
    }

    private static bool Turns(char c) => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u2028' or '\u2029';

    private static string Composed(string name) => name.Normalize(NormalizationForm.FormC);

    private static string Trimmed(string name) => name.TrimStart().TrimEnd('.', ' ', '\u00A0', '\u3000');

    /// <summary>At most this many UTF-16 units, and never half of a pair.</summary>
    private static string Cut(string name, int most = SetNameLength)
        => name.Length <= most ? name : name[..(char.IsHighSurrogate(name[most - 1]) ? most - 1 : most)];

    /// <summary>The name of a device on Windows, with an extension or without: no folder can have it.</summary>
    private static bool IsDevice(string name)
    {
        var dot = name.IndexOf('.');
        var stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return true;
        return stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
            && stem[3] is >= '0' and <= '9' or '\u00B9' or '\u00B2' or '\u00B3';
    }
}
