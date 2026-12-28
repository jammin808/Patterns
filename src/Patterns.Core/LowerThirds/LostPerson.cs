using System.Text.Json.Serialization;
using Patterns.Core.Model;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// Somebody a cue or a device's line showed and who is not surely in the list any more: who they were, beside the word the line
/// holds in their place (<see cref="Word"/>). The word is theirs alone, so the line is theirs again as soon as the list holds
/// that one person (<see cref="In"/>), by a later sheet, by hand or by a show opened again, and is nobody's until then.
/// </summary>
public sealed class LostPerson : Observable
{
    /// <summary>What stands behind the name in every word that has nobody. With no mark of whose it is after it, no list brings anybody back.</summary>
    private const string Again = " (pick again";

    /// <summary>How many characters of the desk's id the word carries: enough to tell two people of one name apart.</summary>
    private const int Marked = 6;

    private string _id = "";
    private string _name = "";
    private string _role = "";
    private string _company = "";
    private string _photo = "";
    private string? _sheetId;
    private bool _hadNamesake;
    private string? _namesakes;
    private int _loss;

    /// <summary>The desk's id they had.</summary>
    public string Id { get => _id; set => Set(ref _id, value ?? ""); }

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    public string Role { get => _role; set => Set(ref _role, value ?? ""); }

    public string Company { get => _company; set => Set(ref _company, value ?? ""); }

    public string Photo { get => _photo; set => Set(ref _photo, value ?? ""); }

    /// <summary>Their id in the people sheet (<see cref="LowerThirdEntry.SheetId"/>), or null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SheetId { get => _sheetId; set => Set(ref _sheetId, value); }

    /// <summary>Somebody else in the list had their name, role and company, so those do not say who they are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HadNamesake { get => _hadNamesake; set => Set(ref _hadNamesake, value); }

    /// <summary>The ids in the people sheet of whoever else had their name as they left, one a line, or null: under one of those a row is that other person, though it has their role by then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Namesakes { get => _namesakes; set => Set(ref _namesakes, value); }

    /// <summary>Which of the show's losses it was, counted from 1: whoever was in the list then has it, or an earlier one, as their <see cref="LowerThirdEntry.HereAtLoss"/>.</summary>
    public int Loss { get => _loss; set => Set(ref _loss, value); }

    /// <summary>What a line holds in their place.</summary>
    [JsonIgnore]
    public string Word => $"{Shown(Name)[..^1]} {Mark})";

    private string Mark => Id[..Math.Min(Marked, Id.Length)];

    /// <summary>A line that says this means them: the word it was given, or the desk's id they had.</summary>
    public bool IsSaidBy(string line)
        => line == Id || (line.EndsWith(Mark + ")", StringComparison.OrdinalIgnoreCase) && string.Equals(line, Word, StringComparison.OrdinalIgnoreCase));

    public static LostPerson Of(LowerThirdEntry person, string id, IEnumerable<LowerThirdEntry> namesakes, int loss)
    {
        var others = namesakes.ToList();
        var ids = string.Join('\n', others.Select(e => e.SheetId).OfType<string>());
        return new()
        {
            Id = id, Name = person.Name.Trim(), Role = person.Role, Company = person.Company, Photo = person.Photo, SheetId = person.SheetId,
            HadNamesake = others.Exists(e => e.HasWordsOf(person)), Namesakes = ids.Length > 0 ? ids : null, Loss = loss,
        };
    }

    /// <summary>
    /// They themselves in this list, or null: the one person with their name, role and company, where nobody shared those with
    /// them either then or now. Where somebody did or does, the picture has to be theirs alone as well, and
    /// the number in the sheet the one they had where somebody shared their words then. Whoever stood beside them in the list when
    /// they left it is somebody else, whatever they are called now and though they left it too and came back under their number; and so is anybody while the number they had is another's.
    /// </summary>
    public LowerThirdEntry? In(IReadOnlyCollection<LowerThirdEntry> people)
    {
        var was = new LowerThirdEntry { Name = Name, Role = Role, Company = Company, Photo = Photo };
        var like = people.Where(e => string.Equals(e.Name.Trim(), was.Name.Trim(), StringComparison.OrdinalIgnoreCase) && e.HasWordsOf(was)).ToList();
        var found = like.Count == 1 && !HadNamesake ? like[0]
            : like.FindAll(e => e.LooksLike(was)) is [var one] && (!HadNamesake || PersonIds.Same(one.SheetId, SheetId)) ? one : null;
        return found is null || found.HereAtLoss <= Loss || (found.SheetId is { } its && Namesakes?.Split('\n').Contains(its, StringComparer.OrdinalIgnoreCase) == true) || people.Any(e => !ReferenceEquals(e, found) && PersonIds.Same(e.SheetId, SheetId)) ? null : found;
    }

    /// <summary>What a line holds in place of a name nobody can be told by: nobody's in any list, now and later.</summary>
    public static string Nobody(string name) => Shown(name);

    /// <summary>The name in a word that stands for somebody to be picked again, or null for any other word.</summary>
    public static string? NameIn(string word)
        => word.TrimEnd() is var said && said.EndsWith(')') && said.LastIndexOf(Again, StringComparison.Ordinal) is > 0 and var at ? said[..at].Trim() : null;

    /// <summary>A word as an operator reads it: without the mark that says whose it is.</summary>
    public static string Read(string word) => NameIn(word) is { } name ? Shown(name) : word;

    private static string Shown(string name) => $"{NameChecks.Cut(name.Trim(), NameChecks.QuotedLength)}{Again})";
}
