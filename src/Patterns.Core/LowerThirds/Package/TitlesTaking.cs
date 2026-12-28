using System.Globalization;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What a show has that a package's titles are taken into.</summary>
public sealed record TitlesShow(LowerThirdsConfig Lowers, BrandKit Brand, IReadOnlyList<CueStackConfig> Stacks, IReadOnlyList<DeviceConfig> Devices)
{
    /// <summary>All of it as it is at this moment, for another thread to read.</summary>
    public TitlesShow Copy() => new(JsonUtil.Clone(Lowers), JsonUtil.Clone(Brand), Stacks.Select(JsonUtil.Clone).ToList(), Devices.Select(JsonUtil.Clone).ToList());
}

/// <summary>
/// A package's titles in a show: the design joins it as a new one, or is found where it was taken in before and is as it was, and the people are those of a sheet that is added to its library
/// (<see cref="LowerThirdDesigner.AddPeople"/>). It is worked out on a copy first and said, line for line, and what is done is what was
/// said or nothing: the show may have moved since. Nothing goes on air, the default stays, and the show keeps its own brand kit.
/// </summary>
public sealed record TitlesTaking
{
    /// <summary>What a late change costs once the title is here.</summary>
    public const string Late = "what you change here is not in the package. Export and package again for the player.";

    private TitlesTaking()
    {
    }

    /// <summary>Why nothing of it can be taken, or "".</summary>
    public string Refusal { get; private init; } = "";

    /// <summary>The name the design gets here, or has.</summary>
    public string Design { get; private init; } = "";

    /// <summary>The design is in the show already as the package has it, and is not taken in once more.</summary>
    public bool Here { get; private init; }

    /// <summary>The title is here already, and nobody and no cue is another than before.</summary>
    public bool Nothing => Here && Changes.Count == 0 && Import is { Names.Count: 0, Settled.Count: 0 };

    /// <summary>Everybody who is new or not as they were, a line each, from what to what.</summary>
    public IReadOnlyList<string> Changes { get; private init; } = [];

    /// <summary>What makes the title another one here than the pictures are.</summary>
    public IReadOnlyList<string> Notes { get; private init; } = [];

    public int New { get; private init; }

    public int Changed { get; private init; }

    /// <summary>What the import says of the cues, for once it is done.</summary>
    public LowerThirdDesigner.PeopleImport? Import { get; private init; }

    /// <summary>What taking them would do to this show, which is not touched. <paramref name="places"/> is where each picture will be, by its path in the package.</summary>
    public static TitlesTaking Of(PackageTitlesFile titles, IReadOnlyDictionary<string, string> places, TitlesShow show)
        => Do(titles, places, show.Copy());

    /// <summary>Takes them, if that does what <paramref name="said"/> says and nothing else; a refusal leaves the show as it is.</summary>
    public static TitlesTaking Run(PackageTitlesFile titles, IReadOnlyDictionary<string, string> places, TitlesShow show, TitlesTaking said)
    {
        var now = Of(titles, places, show);
        if (now.Refusal.Length > 0) return now;
        if (!now.Says(said)) return new TitlesTaking { Refusal = "the show changed since this was worked out: read it again" };
        return Do(titles, places, show);
    }

    /// <summary>Both say the same to whoever reads them.</summary>
    public bool Says(TitlesTaking other) => Refusal == other.Refusal && Design == other.Design && Here == other.Here && Changes.SequenceEqual(other.Changes, StringComparer.Ordinal) && Notes.SequenceEqual(other.Notes, StringComparer.Ordinal);

    private static TitlesTaking Do(PackageTitlesFile titles, IReadOnlyDictionary<string, string> places, TitlesShow show)
    {
        var (lowers, designer) = (show.Lowers, new LowerThirdDesigner(show.Lowers));
        var rows = titles.People.Select(p =>
        {
            var row = p.Clone();
            row.Photo = p.Photo.Length > 0 ? places[p.Photo] : "";
            return row;
        }).ToList();
        var before = lowers.Entries.Select(e => e.Clone()).ToList();
        var became = new List<LowerThirdEntry>(rows.Count);
        var import = designer.AddPeople(rows, "the package", show.Stacks, show.Devices, became);
        if (!import.Ok) return new TitlesTaking { Refusal = import.Words };

        // last, for a list that is refused has changed nothing
        var ofThis = lowers.Designs.Where(d => d.Origin?.Hash == titles.From.Hash).ToList();
        static string PictureOf(LowerThirdDesign d) => Path.GetFileName(LowerThirdsConfig.PhotoElement(d)?.Path ?? "");
        // the picture the package has of its own in the place of the photographs, a crest where nobody has a face
        var own = LowerThirdsConfig.PhotoElement(titles.Design) is { Path.Length: > 0 } crest ? Path.GetFileName(places[crest.Path]) : "";
        var here = ofThis.Find(d => d.Origin!.Taken == ExportFingerprint.Edited(d) && (own.Length == 0 || PictureOf(d) == own || lowers.IsAPhotograph(PictureOf(d))));
        var design = here;
        if (design is null)
        {
            design = titles.Design.Clone();
            foreach (var e in design.Elements) e.Path = e.Path.Length > 0 ? places[e.Path] : "";
            design = designer.Adopt(design, "Title");
            design.Origin = titles.From with { Taken = ExportFingerprint.Edited(design) };
        }

        var were = before.GroupBy(e => e.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var (changes, added, changed) = (new List<string>(), 0, 0);
        foreach (var person in lowers.Entries)
        {
            var was = were.GetValueOrDefault(person.Id);
            if (Line(was, person) is not { } line) continue;
            changes.Add(line);
            if (was is null) added++;
            else changed++;
        }
        var notes = NotesOf(titles, design, show, before, rows, became);
        if (here is null && ofThis.Count > 0) notes.Insert(0, $"{NameChecks.Quoted(ofThis[0].Name)} is of this package too and was changed here since: it stays as it is, and the package's comes beside it");
        return new TitlesTaking { Design = design.Name, Here = here is not null, Changes = changes, New = added, Changed = changed, Notes = notes, Import = import };
    }

    // ---- the words -----------------------------------------------------------------------------------------------

    private static string? Line(LowerThirdEntry? was, LowerThirdEntry now)
    {
        if (was is null) return $"new: {NameChecks.Quoted(now.InFull)}{(now.HoldBack ? ", held back" : "")}";
        var parts = new List<string>();
        void Part(string what, string from, string to)
        {
            if (!string.Equals(from, to, StringComparison.Ordinal)) parts.Add($"{what}{(from.Length > 0 ? NameChecks.Quoted(from) : "nothing")} → {(to.Length > 0 ? NameChecks.Quoted(to) : "nothing")}");
        }
        Part("", was.Name, now.Name);
        Part("role ", was.Role, now.Role);
        Part("company ", was.Company, now.Company);
        Part("id ", was.SheetId ?? "", now.SheetId ?? "");
        Part("photograph ", Path.GetFileName(was.Photo.Trim()), Path.GetFileName(now.Photo.Trim()));
        if (was.Photo != now.Photo && Path.GetFileName(was.Photo.Trim()) == Path.GetFileName(now.Photo.Trim())) parts.Add("photograph from another folder");
        if (was.HoldBack != now.HoldBack) parts.Add(now.HoldBack ? "held back from now on" : "held back no more");
        return parts.Count == 0 ? null : $"{NameChecks.Quoted(was.Name)}: {string.Join(", ", parts)}";
    }

    private static List<string> NotesOf(PackageTitlesFile titles, LowerThirdDesign design, TitlesShow show, List<LowerThirdEntry> before, List<LowerThirdEntry> rows, List<LowerThirdEntry> became)
    {
        var notes = new List<string>();
        var (theirs, ours) = (titles.Brand, show.Brand);
        bool Shows(LowerThirdTextKind kind) => design.Elements.Any(e => e is { Enabled: true, Kind: LowerThirdElementKind.Text } && e.TextKind == kind);
        static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        if (!Same(theirs.PrimaryColor, ours.PrimaryColor) || !Same(theirs.SecondaryColor, ours.SecondaryColor) || !Same(theirs.AccentColor, ours.AccentColor)
            || !Same(theirs.BackgroundColor, ours.BackgroundColor) || !Same(theirs.TextColor, ours.TextColor)) notes.Add("this show's colours are other ones, and the title draws in this show's");
        if (!Same(theirs.FontFamily, ours.FontFamily) && design.Elements.Any(e => e is { Enabled: true, Kind: LowerThirdElementKind.Text } && e.FontFamily.Trim().Length == 0)) notes.Add($"this show's font is {Named(ours.FontFamily)} and the package's {Named(theirs.FontFamily)}: the title draws in this show's");
        if (theirs.LogoPath.Length > 0) notes.Add(ours.LogoPath.Length > 0 ? "the title shows this show's logo, not the package's" : "the title shows a logo, and this show has none");
        if (Shows(LowerThirdTextKind.Company) && theirs.CompanyName != ours.CompanyName && became.Exists(p => p.Company.Trim().Length == 0)) notes.Add($"whoever has no company is shown with this show's, {Named(ours.CompanyName)}, and in the package with {Named(theirs.CompanyName)}");

        // a field the package leaves empty keeps what the show has, and that is drawn
        var photo = LowerThirdsConfig.PhotoElement(design) is { Enabled: true };
        var were = before.GroupBy(e => e.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        for (var i = 0; i < rows.Count; i++)
        {
            if (!were.TryGetValue(became[i].Id, out var was)) continue;
            var kept = new List<string>();
            if (rows[i].Role.Length == 0 && was.Role.Length > 0 && Shows(LowerThirdTextKind.Role)) kept.Add($"role {NameChecks.Quoted(was.Role)}");
            if (rows[i].Company.Length == 0 && was.Company.Length > 0 && Shows(LowerThirdTextKind.Company)) kept.Add($"company {NameChecks.Quoted(was.Company)}");
            if (rows[i].Photo.Length == 0 && was.Photo.Length > 0 && photo) kept.Add("photograph");
            if (kept.Count > 0) notes.Add($"{NameChecks.Quoted(became[i].Name)} keeps {(kept.Count == 1 ? "a" : "what the package leaves empty,")} {string.Join(" and ", kept)}{(kept.Count == 1 ? " the package has none of" : "")}: the title is not the approved one for them");
        }
        return notes;
    }

    private static string Named(string words) => words.Trim().Length > 0 ? NameChecks.Quoted(words) : "none";

    /// <summary>"taken in, 2 people new, 1 changed, 3 pictures copied": nobody is named, for the journal has it.</summary>
    public string Counts(int pictures) => $"taken in, {(Here ? "its title was here, " : "")}{ExportWords.Of(New, "person", "people")} new, {Changed.ToString(CultureInfo.InvariantCulture)} changed, {ExportWords.Of(pictures, "picture", "pictures")} copied";
}
