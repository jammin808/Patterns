using System.Globalization;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// The id a people sheet may give each person, which stays theirs when the list is sorted or a name is spelt another way. It
/// becomes a folder's name in an export, so it is a word any disk takes; it never begins as a formula does in a spreadsheet.
/// Two ids that are equal but for their case are the same id. Alone it is no address on the wire, where a number is a place:
/// with the prefix it is one.
/// </summary>
public static class PersonIds
{
    public const int Longest = 40;

    /// <summary>What stands before an id where a name or a number could stand too: an id may be "7" or "p0002".</summary>
    public const string Prefix = "id-";

    /// <summary>What an id may be, in the words every refusal has.</summary>
    public const string Rule = "an id is 1 to 40 of the letters A to Z, digits, '-' and '_', and begins with a letter or a digit";

    /// <summary>The word is written as an id behind its prefix; whose it is, or whether it is a name all the same, the library says.</summary>
    public static bool IsWord(string word) => word.AsSpan().Trim().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static bool May(string id)
        => id.Length is > 0 and <= Longest && char.IsAsciiLetterOrDigit(id[0]) && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>The same id, and one at all: two people without any have nothing in common.</summary>
    public static bool Same(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>What is wrong with the id somebody has among these people: one no folder can have, or another's too. "" when nothing is, or they have none.</summary>
    public static string Trouble(LowerThirdEntry person, IEnumerable<LowerThirdEntry> people)
    {
        if (person.SheetId is not { } id) return "";
        if (!May(id)) return Rule;
        return people.FirstOrDefault(p => !ReferenceEquals(p, person) && Same(p.SheetId, id)) is { } other ? $"{NameChecks.Quoted(other.Name)} has the same id" : "";
    }

    /// <summary>
    /// Why the ids of a sheet cannot stand, by the rows they are in, or "": half a sheet read would give one person's id to
    /// another. <paramref name="rows"/> are each row's number in the sheet and the id in it, null for an empty cell.
    /// </summary>
    internal static string Refusal(IEnumerable<(int Row, string? Id)> rows)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (row, id) in rows)
        {
            if (id is null) continue;
            if (!May(id))
            {
                return $"Row {Number(row)} has the id {NameChecks.Quoted(id)}, and {Rule}. Nothing was read: "
                    + "mend it (a long number a spreadsheet has shortened needs its column formatted as text), or take the Id column out.";
            }
            if (!seen.TryAdd(id, row))
            {
                return $"Rows {Number(seen[id])} and {Number(row)} have the same id '{id}'. Nothing was read: give each person their own, or take the Id column out.";
            }
        }
        return "";
    }

    private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
}
