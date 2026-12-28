using System.Globalization;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds;

/// <summary>
/// The lower-thirds designer's editing logic, with no desk in it: designs made, copied, loaded
/// and removed with names that never collide and a default (★) that follows; elements added at
/// the design's size, moved, given their motion and their keys; the people list kept, imported
/// and exported. The desk's view model keeps the selection, the preview's clock, the tallies and
/// the words on the status line, and asks this for every edit — so what a keystroke on the page
/// does to the show is here, tested without a window.
/// </summary>
public sealed class LowerThirdDesigner
{
    /// <summary>The hold the preview's scrubber gives a design that waits to be hidden (no hold of its own).</summary>
    public const double WaitingHoldMs = 1500;

    private readonly LowerThirdsConfig _lowers;

    public LowerThirdDesigner(LowerThirdsConfig lowers) => _lowers = lowers;

    // ---- designs -------------------------------------------------------------------------------

    /// <summary>A new design from a preset (or an empty box), named so it never collides, added; the first design of a show is its default.</summary>
    public LowerThirdDesign New(string preset) => New(preset, "");

    /// <summary>Round 74: a new design from a preset with the name asked for (made unique), added — LT NEW &lt;name&gt; on the wire and a deck's build key.</summary>
    public LowerThirdDesign New(string preset, string name)
    {
        var design = preset == "Blank" ? LowerThirdPresets.Blank() : LowerThirdPresets.Create(preset);
        design.Name = UniqueName(name.Trim().Length > 0 ? name.Trim() : design.Name);
        _lowers.Designs.Add(design);
        AdoptDefault(design);
        return design;
    }

    /// <summary>A copy of a design (fresh ids, a name that never collides), added.</summary>
    public LowerThirdDesign Duplicate(LowerThirdDesign design)
    {
        var copy = design.Clone();
        copy.Name = UniqueName(design.Name);
        _lowers.Designs.Add(copy);
        return copy;
    }

    /// <summary>A design read from a file into the show as a new design (fresh ids, a name that never collides), added.</summary>
    public LowerThirdDesign Adopt(LowerThirdDesign loaded, string fallbackName)
    {
        var design = loaded.Clone();
        design.Name = UniqueName(loaded.Name.Length > 0 ? loaded.Name : fallbackName);
        _lowers.Designs.Add(design);
        AdoptDefault(design);
        return design;
    }

    /// <summary>The name, or the name with a number after it, whichever is not a design's yet.</summary>
    public string UniqueName(string name)
    {
        var candidate = name;
        var n = 2;
        while (_lowers.Designs.Any(d => string.Equals(d.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{name} {n++}";
        }
        return candidate;
    }

    /// <summary>The first design of a show is its default (★) until another is chosen; a default that was deleted moves to the next one added.</summary>
    public void AdoptDefault(LowerThirdDesign design)
    {
        if (_lowers.DefaultDesignId.Length == 0 || _lowers.Find(_lowers.DefaultDesignId) is null) _lowers.DefaultDesignId = design.Id;
    }

    /// <summary>
    /// Takes a design out of the show: hidden first when it is the one showing here, the default
    /// moved to the first that remains. Returns the neighbour to select in its place; null when none is left.
    /// </summary>
    public LowerThirdDesign? Remove(LowerThirdDesign design, DateTime nowUtc)
    {
        if (_lowers.ActiveId == design.Id) _lowers.Hide(nowUtc);
        var designs = _lowers.Designs;
        var index = designs.IndexOf(design);
        designs.Remove(design);
        if (_lowers.DefaultDesignId == design.Id) _lowers.DefaultDesignId = designs.FirstOrDefault()?.Id ?? "";
        return designs.Count == 0 ? null : designs[Math.Clamp(index, 0, designs.Count - 1)];
    }

    /// <summary>
    /// Two designs, neither on a screen, take each other's id, name and place in the list: what names one of them, by any of the three,
    /// brings the other from then on, and the same once more puts it all back. Whoever is in one of them is shown by the other then: a cue that
    /// names nobody brings who it brought. <paramref name="air"/> is the list the audience's
    /// pictures are drawn from, this one or the copy EDIT SAFE holds: its designs stay, for whatever brings a title there takes it from here.
    /// </summary>
    public void Exchange(LowerThirdDesign one, LowerThirdDesign other, LowerThirdsConfig air)
    {
        var designs = _lowers.Designs;
        var (first, last) = (designs.IndexOf(one), designs.IndexOf(other));
        if (first > last) (first, last) = (last, first);
        designs.Move(last, first);
        designs.Move(first + 1, last);
        (one.Id, other.Id) = (other.Id, one.Id);
        (one.Name, other.Name) = (other.Name, one.Name);
        (one.PersonName, other.PersonName) = (other.PersonName, one.PersonName);
        (one.PersonRole, other.PersonRole) = (other.PersonRole, one.PersonRole);
        (one.Company, other.Company) = (other.Company, one.Company);
        // a design with no place for a picture has no photograph to hand over: the library has it, if it knows who is shown
        string Face(LowerThirdDesign shows, LowerThirdElement? had)
            => (had is null ? LowerThirdsConfig.PersonOf(shows, _lowers.Entries)?.Photo : had.Covered is { } over && over.Photo == had.Path ? had.Path : "") ?? "";
        var (comes, goes) = (Face(one, LowerThirdsConfig.PhotoElement(other)), Face(other, LowerThirdsConfig.PhotoElement(one)));
        LowerThirdsConfig.PutFace(one, comes);
        LowerThirdsConfig.PutFace(other, goes);
        foreach (var lowers in new[] { _lowers, air })
        {
            // when a run is over is told by the design under its id: by another one, or by this one edited since, it may be up still or on its way out
            if (lowers.ActiveId == one.Id || lowers.ActiveId == other.Id) lowers.ShownAtUtc = null;
        }
    }

    // ---- layouts -------------------------------------------------------------------------------

    /// <summary>
    /// Gives a design a layout of its own for a shape: the main layout's numbers, and its scale lowered where the box with its
    /// margin does not fit that shape's stage. Null, and nothing changed, when it has one and for Wide, which is the design itself.
    /// </summary>
    public static LowerThirdLayout? AddLayout(LowerThirdDesign d, LowerThirdShape shape)
    {
        if (shape == LowerThirdShape.Wide || LowerThirdLayouts.For(d, shape) is not null) return null;
        var layout = new LowerThirdLayout { Shape = shape };
        CopyInto(d, null, layout);
        // the list first and empty, then the layout into it: what a list holds as it is set on a design is not watched
        d.Layouts ??= new ShowCollection<LowerThirdLayout>();
        d.Layouts.Add(layout);
        return layout;
    }

    /// <summary>Every number of one layout over another's, as <see cref="AddLayout"/> takes them; <paramref name="from"/> Wide is the main one. False, and nothing changed, when the design has not both of them or they are one.</summary>
    public static bool CopyLayout(LowerThirdDesign d, LowerThirdShape from, LowerThirdShape to)
    {
        if (from == to || LowerThirdLayouts.For(d, to) is not { } into) return false;
        var source = LowerThirdLayouts.For(d, from);
        if (source is null && from != LowerThirdShape.Wide) return false;
        CopyInto(d, source, into);
        return true;
    }

    /// <summary>Takes a shape's layout out of a design, which draws its main one there from then on; false when it has none. Every layout of the shape goes: a file made by hand may hold two, and the second would take the first one's place.</summary>
    public static bool RemoveLayout(LowerThirdDesign d, LowerThirdShape shape)
    {
        if (LowerThirdLayouts.For(d, shape) is null || d.Layouts is not { } layouts) return false;
        for (var i = layouts.Count - 1; i >= 0; i--)
        {
            if (layouts[i]?.Shape == shape) layouts.RemoveAt(i);
        }
        if (layouts.Count == 0) d.Layouts = null;
        return true;
    }

    private static void CopyInto(LowerThirdDesign d, LowerThirdLayout? from, LowerThirdLayout into)
    {
        ILowerThirdBox box = from is null ? d : from;
        into.Width = box.Width;
        into.Height = box.Height;
        into.Anchor = box.Anchor;
        into.MarginX = box.MarginX;
        into.MarginY = box.MarginY;
        into.ScalePct = LowerThirdGeometry.FittedScalePct(box, into.Shape);
        into.Places ??= new ShowCollection<LowerThirdPlace>();
        foreach (var e in d.Elements)
        {
            var place = LowerThirdLayouts.OwnPlaceOf(into, e);
            if (place is null)
            {
                place = new LowerThirdPlace { ElementId = e.Id };
                CopyPlace(LowerThirdLayouts.PlaceOf(from, e), place);
                into.Places.Add(place);
            }
            else CopyPlace(LowerThirdLayouts.PlaceOf(from, e), place);
        }
    }

    private static void CopyPlace(ILowerThirdPlace from, LowerThirdPlace into)
    {
        into.X = from.X;
        into.Y = from.Y;
        into.W = from.W;
        into.H = from.H;
        into.FontSizePx = from.FontSizePx;
        into.Align = from.Align;
        into.LineBreaks = from.LineBreaks;
    }

    // ---- elements ------------------------------------------------------------------------------

    /// <summary>A new element of a kind, sized to the design and given a plain fade both ways, added.</summary>
    public static LowerThirdElement AddElement(LowerThirdDesign d, LowerThirdElementKind kind)
    {
        var bar = kind == LowerThirdElementKind.Bar;
        var full = kind is LowerThirdElementKind.Bar or LowerThirdElementKind.Particles or LowerThirdElementKind.Fractal or LowerThirdElementKind.Media;
        var e = new LowerThirdElement
        {
            Kind = kind,
            Name = kind.ToString(),
            X = 0,
            Y = 0,
            W = full ? d.Width : Math.Min(kind == LowerThirdElementKind.Text ? 600 : 200, d.Width),
            H = full ? d.Height : Math.Min(kind == LowerThirdElementKind.Text ? 80 : 200, d.Height),
            Fill = bar ? LowerThirdFill.Solid : LowerThirdFill.None,
        };
        if (kind == LowerThirdElementKind.Text) e.Text = "Text";
        LowerThirdMotions.Apply(e, d, LowerThirdMotion.Fade, LowerThirdMotion.Fade);
        d.Elements.Add(e);
        foreach (var layout in d.Layouts ?? Enumerable.Empty<LowerThirdLayout>())
        {
            if (layout is not null) (layout.Places ??= new ShowCollection<LowerThirdPlace>()).Add(PlaceInside(layout, e));
        }
        return e;
    }

    /// <summary>A place for an element new to a layout: its own numbers, brought inside that layout's box.</summary>
    private static LowerThirdPlace PlaceInside(LowerThirdLayout layout, LowerThirdElement e)
    {
        var place = new LowerThirdPlace { ElementId = e.Id };
        CopyPlace(e, place);
        place.W = Math.Min(e.W, layout.Width);
        place.H = Math.Min(e.H, layout.Height);
        place.X = Math.Clamp(e.X, 0, layout.Width - place.W);
        place.Y = Math.Clamp(e.Y, 0, layout.Height - place.H);
        return place;
    }

    /// <summary>Takes an element out of its design, and its place out of every layout; returns the neighbour to select in its place, null when none is left.</summary>
    public static LowerThirdElement? RemoveElement(LowerThirdDesign d, LowerThirdElement e)
    {
        var index = d.Elements.IndexOf(e);
        d.Elements.Remove(e);
        foreach (var layout in d.Layouts ?? Enumerable.Empty<LowerThirdLayout>())
        {
            if (layout?.Places is not { } places) continue;
            for (var i = places.Count - 1; i >= 0; i--)
            {
                if (places[i]?.ElementId == e.Id) places.RemoveAt(i);
            }
        }
        return d.Elements.Count == 0 ? null : d.Elements[Math.Clamp(index, 0, d.Elements.Count - 1)];
    }

    /// <summary>An element one place up (-1) or down (+1) in the drawing order; false when it cannot go that way.</summary>
    public static bool MoveElement(LowerThirdDesign d, LowerThirdElement e, int delta)
    {
        var index = d.Elements.IndexOf(e);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= d.Elements.Count) return false;
        d.Elements.Move(index, target);
        return true;
    }

    /// <summary>A motion chip's ready-made keys for the way in or out; returns where on the timeline the preview should stand to see it.</summary>
    public static double ApplyMotion(LowerThirdDesign d, LowerThirdElement e, LowerThirdMotion motion, bool isIn)
    {
        LowerThirdMotions.Apply(e, motion, isIn, LowerThirdMotions.DefaultDistance(motion, d));
        return isIn ? d.InMs * 0.5 : d.InMs + HoldOf(d) + d.OutMs * 0.5;
    }

    /// <summary>One more key on the way in or out: a copy of the last a quarter later, or the first at the end.</summary>
    public static void AddKey(LowerThirdElement e, bool isIn)
    {
        var keys = isIn ? e.In : e.Out;
        var last = keys.Count == 0 ? null : keys[^1];
        var key = last?.Clone() ?? new LowerThirdKeyframe { U = isIn ? 0 : 1 };
        if (last is not null) key.U = Math.Min(1, last.U + 0.25);
        keys.Add(key);
    }

    public static bool RemoveKey(LowerThirdElement e, LowerThirdKeyframe key, bool isIn) => (isIn ? e.In : e.Out).Remove(key);

    /// <summary>"TextColor:primary" — a brand word into one of the element's colour fields; false when the spec names no such field.</summary>
    public static bool SetColorWord(LowerThirdElement e, string spec)
    {
        var parts = spec.Split(':', 2);
        if (parts.Length != 2) return false;
        var word = parts[1];
        switch (parts[0])
        {
            case nameof(LowerThirdElement.TextColor): e.TextColor = word; return true;
            case nameof(LowerThirdElement.FillColor): e.FillColor = word; return true;
            case nameof(LowerThirdElement.FillColor2): e.FillColor2 = word; return true;
            case nameof(LowerThirdElement.BorderColor): e.BorderColor = word; return true;
            case nameof(LowerThirdElement.GlowColor): e.GlowColor = word; return true;
            case nameof(LowerThirdElement.ChaserColor): e.ChaserColor = word; return true;
            case nameof(LowerThirdElement.ShadowColor): e.ShadowColor = word; return true;
            default: return false;
        }
    }

    /// <summary>
    /// A chosen file placed on an element: its path, and its name — an element still called
    /// "Image" tells the operator nothing; the file's name does. A name the operator has already
    /// typed is theirs and is left alone; the name of the file before this one is not. The word a
    /// person's picture finds its place by (<see cref="LowerThirdsConfig.PhotoElement"/>) stays with
    /// the place, whatever the next file is called.
    /// </summary>
    public static void PlaceFile(LowerThirdElement e, string path)
    {
        var (before, now) = (Path.GetFileNameWithoutExtension(e.OwnPicture()), Path.GetFileNameWithoutExtension(path));
        (e.Covered, e.Path) = (null, path);                                     // it is the design's own, be it the photograph that is there
        if (e.Name.Length > 0 && e.Name != e.Kind.ToString() && e.Name != before) return;
        e.Name = e.Kind == LowerThirdElementKind.Image && LowerThirdsConfig.SaysPhoto(e.Name) && !LowerThirdsConfig.SaysPhoto(now) ? "Photo" : now;
    }

    /// <summary>"The file is not there" — empty while the element's picture or clip opens, or for an element with no file.</summary>
    public static string FileTrouble(LowerThirdElement? e)
    {
        if (e is null || e.Kind is not (LowerThirdElementKind.Image or LowerThirdElementKind.Media)) return "";
        if (e.Path.Length == 0) return "";
        return ShowFiles.Exists(e.Path)
            ? ""
            : $"'{Path.GetFileName(e.Path)}' is not there — the design draws a blank where it should be. Choose it again to bring it into the show.";
    }

    /// <summary>The preview scrubber's range: the way in, a hold (its own, or <see cref="WaitingHoldMs"/> when it waits to be hidden), the way out.</summary>
    public static double PreviewLength(LowerThirdDesign? d) => d is null ? 1000 : d.InMs + HoldOf(d) + d.OutMs;

    private static double HoldOf(LowerThirdDesign d) => d.EffectiveHoldMs > 0 ? d.EffectiveHoldMs : WaitingHoldMs;

    // ---- the library: people and lines ----------------------------------------------------------

    /// <summary>A new library entry, named so it never collides, added.</summary>
    public LowerThirdEntry NewEntry(string name)
    {
        var entry = new LowerThirdEntry { Name = UniqueEntryName(name) };
        _lowers.Entries.Add(entry);
        return entry;
    }

    public string UniqueEntryName(string name)
    {
        var candidate = name;
        var n = 2;
        while (_lowers.Entries.Any(e => string.Equals(e.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{name} {n++}";
        }
        return candidate;
    }

    /// <summary>Takes an entry out of the library; false when it was not there. <paramref name="next"/> is the neighbour to select in its place.</summary>
    public bool RemoveEntry(LowerThirdEntry entry, out LowerThirdEntry? next)
    {
        next = null;
        var entries = _lowers.Entries;
        var index = entries.IndexOf(entry);
        if (index < 0) return false;
        entries.Remove(entry);
        next = entries.Count == 0 ? null : entries[Math.Clamp(index, 0, entries.Count - 1)];
        return true;
    }

    /// <summary>
    /// What an import did: the words for the status line, whether it read the file, whether it replaced the list, and every name in
    /// the cues that the operator has to look at, a line for each: the status line has room for the first few. <c>Settled</c> are
    /// such lines of earlier imports that ask for nothing any more, because whoever was to be picked again is back.
    /// </summary>
    public sealed record PeopleImport(string Words, bool Ok, bool Replaced, IReadOnlyList<string> Names)
    {
        public IReadOnlyList<string> Settled { get; init; } = [];

        /// <summary>How many who were held back from the contact sheet are in the list no more.</summary>
        internal int HeldMissing { get; init; }
    }

    /// <summary>
    /// Reads a CSV or the first sheet of an .xlsx into the library — replacing it, or appended
    /// (somebody already there is updated, never doubled). A person who is in both the replaced list and
    /// the new one, by the sheet's id or by name (<see cref="PeopleMatch"/>), keeps the desk's id, so a cue that picks them
    /// still finds them; everything else about them is what the sheet says. A person whose name had lost letters and is in the
    /// sheet spelt whole is the same person (<see cref="NameFit"/>). <paramref name="stacks"/> are the show's cues and <paramref name="devices"/>
    /// the boxes whose lines fire a command, a surface's pads among them: a word in either that would find somebody else afterwards,
    /// or no longer the person it found, holds the desk's id from then on. The words begin with whoever a cue picks, because the desk's
    /// status line shows no more than their beginning: under the name the cue now shows beside the one it had, or to be
    /// picked again when the sheet did not surely bring them back, or has them no more. Where a name is or was several people's and
    /// the person has another role, company or picture afterwards, they are said so too, for they may be the namesake. A cue or a line that was to
    /// be picked again is given its person where this sheet surely has them, and the words say how many are back and how many are not. A sheet whose ids cannot stand changes nothing, and nor does
    /// one that is added to the list and numbers its people anew where somebody would keep a number that is another's now, or that
    /// does not say which of two people of one name a row is.
    /// </summary>
    public PeopleImport ImportPeople(string path, bool append, IEnumerable<CueStackConfig>? stacks = null, IEnumerable<DeviceConfig>? devices = null)
    {
        TableData table;
        try
        {
            table = path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
                ? XlsxTable.Read(File.ReadAllBytes(path))
                : CsvTable.Parse(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            Log.Error("People list read failed.", ex);
            return new PeopleImport($"Could not read {Path.GetFileName(path)}: {ex.Message}", Ok: false, Replaced: false, []);
        }
        return Import(LowerThirdLibrary.Import(table), Path.GetFileName(path), append, stacks, devices);
    }

    /// <summary>
    /// People who come with ids and names of their own and not from a sheet, added to the library by the rules of an appended one, its refusals with them.
    /// A field that is empty keeps what the library has, and nobody is held back no more by it. <paramref name="became"/> is given whoever each of them is now.
    /// </summary>
    /// <param name="from">Where they come from, as the words have it.</param>
    public PeopleImport AddPeople(IReadOnlyList<LowerThirdEntry> people, string from, IEnumerable<CueStackConfig>? stacks, IEnumerable<DeviceConfig>? devices, ICollection<LowerThirdEntry> became)
    {
        var report = new LowerThirdLibraryImport { Rows = people.Count, HasIds = people.Any(p => p.SheetId is not null) };
        report.Entries.AddRange(people);
        report.Refusal = PersonIds.Refusal(people.Select((p, i) => (i + 1, p.SheetId)));
        return Import(report, from, append: true, stacks, devices, became);
    }

    private PeopleImport Import(LowerThirdLibraryImport report, string from, bool append, IEnumerable<CueStackConfig>? stacks, IEnumerable<DeviceConfig>? devices, ICollection<LowerThirdEntry>? became = null)
    {
        if (report.Refusal.Length > 0) return new PeopleImport($"Could not read {from}: {report.Refusal}", Ok: false, Replaced: false, []);
        var entries = _lowers.Entries;
        var replaced = !append && report.Entries.Count > 0;
        var (picks, waiting) = Picks(stacks, devices);
        var before = entries.Select(e => e.Clone()).ToList();
        var (said, loss) = (_lowers.Words(), _lowers.NextLoss());
        var mends = report.Entries.Count > 0 ? TakeMends(report.Entries, replaced, picks, before, loss) : new Mends();
        if (mends.Refusal.Length > 0) return new PeopleImport($"Could not read {from}: {mends.Refusal}", Ok: false, Replaced: false, []);
        var (added, updated, renumbered) = (0, 0, 0);
        if (replaced) (added, updated, renumbered) = LowerThirdLibrary.Replace(entries, report.Entries, report.HasIds, report.HasHolds, became);
        else
        {
            var ids = entries.Select(e => (Person: e, Id: e.SheetId)).ToList();
            (added, updated) = LowerThirdLibrary.Merge(entries, report.Entries, report.SaidNo, became);
            renumbered = ids.Count(was => was.Id is not null && !PersonIds.Same(was.Id, was.Person.SheetId));
        }
        KeepWhoTheyMean(picks, mends, before, loss);
        // a line a deck holds of one of several of a name says the desk's id: whoever left is kept under it, so that its refusal can say who, and it is theirs when they are back
        var here = entries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in before.Where((e, i) => said[i] == e.Id && e.Name.Trim().Length > 0 && !here.Contains(e.Id))) Lose(gone, before, loss);
        if (_lowers.Lost?.Any(l => l.Loss == loss) == true)
        {
            var were = before.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var e in entries.Where(e => e.HereAtLoss is null && were.Contains(e.Id))) e.HereAtLoss = loss;
        }
        foreach (var of in waiting.GroupBy(p => p.Word.Trim(), StringComparer.OrdinalIgnoreCase)) mends.Waited(_lowers.FindEntry(of.Key), _lowers.LostBy(of.Key), of.ToList());
        var perhaps = PerhapsAnother(before, said, picks, mends, renumbered);
        KeysThatMoved(before, said, picks, mends);
        var held = HeldBack(before, report);
        var words = $"{mends.First}{report.Summary}: {added} added, {updated} updated ({from}){mends.Counted}{held.Words}";
        if (renumbered > 0) words += $" — {renumbered} {(renumbered == 1 ? "id" : "ids")} changed";
        words += NumberThatMoved(before, picks) + perhaps + mends.ReadAsOne() + (replaced ? PlacesThatMoved(before) : "") + NamesThatMoved(before) + Namesakes(entries, report.Entries);
        if (report.NotRead.Length > 0) words += " — " + report.NotRead;
        if (report.Notes.Find(n => n != report.NotRead) is { } note) words += " — " + note;
        return new PeopleImport(words, Ok: true, Replaced: replaced, mends.Names) { Settled = mends.Settled, HeldMissing = held.Missing };
    }

    /// <summary>What a sheet without the column does to a list that is thrown away afterwards: how many who were held back are not in it by name, and whoever each row is.</summary>
    internal (int Gone, IReadOnlyList<LowerThirdEntry> Became) Held(IReadOnlyList<LowerThirdEntry> rows)
    {
        var report = new LowerThirdLibraryImport { Rows = rows.Count, HasIds = rows.Any(p => p.SheetId is not null) };
        report.Entries.AddRange(rows);
        var became = new List<LowerThirdEntry>(rows.Count);
        return (Import(report, "", append: false, null, null, became).HeldMissing, became);
    }

    /// <summary>
    /// What the import made of whoever was held back from the contact sheet, or "" where nobody was or nothing changed. A sheet that
    /// does not say takes the mark from nobody: where whoever has it may be somebody else now (<see cref="LowerThirdLibrary.IsStill"/>), everybody of the name it was given to
    /// has it too, for one of them may be who was meant; of a name that had lost letters, everybody who may have it whole. Where they surely have it, whoever is new
    /// under their name has it as well: a second row of theirs looks like that. Whoever is in the list no more cannot keep it, and is said by name, with the column or without.
    /// <c>Missing</c> is how many the list has nobody of the name for: whoever has the number of one of them, and the mark with it, is no sign of where they are.
    /// </summary>
    private (string Words, int Missing) HeldBack(List<LowerThirdEntry> before, LowerThirdLibraryImport report)
    {
        var held = before.FindAll(e => e.HoldBack);
        if (held.Count == 0 || report.Entries.Count == 0) return ("", 0);
        var now = _lowers.Entries.GroupBy(e => e.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var named = _lowers.Entries.ToLookup(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        static string Gone(List<string> who) => who.Count == 0 ? "" : $" — held back, and in the list no more: {FirstOf(who)}";
        if (report.HasHolds)
        {
            var free = held.FindAll(was => now.TryGetValue(was.Id, out var e) && !e.HoldBack).ConvertAll(e => NameChecks.Quoted(e.Name));
            var left = held.FindAll(was => !now.ContainsKey(was.Id) && !named[was.Name.Trim()].Any(e => e.HoldBack)).ConvertAll(e => NameChecks.Quoted(e.InFull));
            return ((free.Count == 0 ? "" : $" — held back no more: {FirstOf(free)}") + Gone(left), left.Count);
        }
        var shared = SharedNames(before).Concat(SharedNames(_lowers.Entries)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var were = before.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var maybe = new NameFit.Doubts(_lowers.Entries);
        var (gone, others, unsure, joined) = (new List<string>(), new List<string>(), new List<string>(), new List<string>());
        var missing = 0;
        foreach (var was in held)
        {
            var kept = now.GetValueOrDefault(was.Id);
            if (kept is not null && LowerThirdLibrary.IsStill(was, kept, shared))
            {
                var under = NameFit.HoldsMarks(kept.Name) ? maybe.Of(kept) : named[was.Name.Trim()].Concat(named[kept.Name.Trim()]);
                foreach (var e in under.Where(e => !e.HoldBack && !were.Contains(e.Id)))
                {
                    e.HoldBack = true;
                    joined.Add(NameChecks.Quoted(e.InFull));
                }
                continue;
            }
            var called = named[was.Name.Trim()].Concat(NameFit.HoldsMarks(was.Name) ? maybe.Of(was) : []).ToList();
            foreach (var e in called) e.HoldBack = true;
            unsure.AddRange(called.Select(e => NameChecks.Quoted(e.Name)));
            if (called.Count == 0) missing++;
            if (kept is null)
            {
                if (called.Count == 0) gone.Add(NameChecks.Quoted(was.InFull));
            }
            else if (!SameName(was.Name, kept.Name)) others.Add(IsNow(was.InFull, kept.InFull));
        }
        var still = _lowers.Entries.Count(e => e.HoldBack);
        return ((still == 0 ? "" : " — " + LowerThirdLibrary.StayHeld(still) + (unsure.Count == 0 ? "" : $", everybody called {FirstOf(unsure.Distinct(StringComparer.OrdinalIgnoreCase).ToList())} among them")
            + (joined.Count == 0 ? "" : $", and now {FirstOf(joined)}, who came under the name") + (others.Count == 0 ? "" : $", and {FirstOf(others)}")) + Gone(gone), missing);
    }

    /// <summary>
    /// A word of the show that names one person, in a cue (<paramref name="Cue"/>, its number) or at the end of a device's line (<paramref name="Line"/>, what fires it), with who that was before an import touched anybody.
    /// <paramref name="Person"/> is null for a name that was several people's: it named nobody, and must not become the one who is left.
    /// </summary>
    private sealed record Pick(string Cue, string Line, string Word, LowerThirdEntry? Person, string Name, Action<string> Write)
    {
        /// <summary>Their id before the import, which whoever is not surely them does not get.</summary>
        public string Id { get; } = Person?.Id ?? "";

        /// <summary>The cue or the line has been given another word.</summary>
        public bool Written { get; private set; }

        public void Say(string word)
        {
            Write(word);
            Written = true;
        }
    }

    /// <summary>The words that name somebody now, and those that wait for somebody to be picked again.</summary>
    private (List<Pick> Picks, List<Pick> Waiting) Picks(IEnumerable<CueStackConfig>? stacks, IEnumerable<DeviceConfig>? devices)
    {
        var (picks, waiting) = (new List<Pick>(), new List<Pick>());
        void Take(string cue, string line, ShowActionKind kind, string word, Action<string> write)
        {
            if (ActionSpec.For(kind).Value != ValueKind.Person) return;
            if (PickedBy(word) is { } person) picks.Add(new Pick(cue, line, word, person, person.Name, write));
            else if (_lowers.IsSeverals(word)) picks.Add(new Pick(cue, line, word, null, word, write));
            else if (LostPerson.NameIn(word) is { } name) waiting.Add(new Pick(cue, line, word, null, name, write));
        }
        foreach (var cue in (stacks ?? []).SelectMany(s => s.Cues))
        {
            foreach (var action in cue.Actions) Take(cue.Number, "", action.Kind, action.Value, word => action.Value = word);
        }
        foreach (var line in PersonLine.Of(devices ?? [])) Take("", line.Where, line.Kind, line.Word, line.Write);
        return (picks, waiting);
    }

    /// <summary>
    /// Whoever a cue or a device's line named before an import is whom it names after it: where its word finds somebody else now, or
    /// nobody though they are here, it holds the desk's id, and where they are gone and the word is another's, nobody's. A name
    /// that was several people's stays one that nobody can go by, or is to be picked again.
    /// </summary>
    private void KeepWhoTheyMean(List<Pick> picks, Mends mends, List<LowerThirdEntry> before, int loss)
    {
        var here = _lowers.Entries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var pick in picks.Where(p => p.Person is not null && !p.Written))
        {
            var (now, stays) = (_lowers.FindEntry(pick.Word), here.Contains(pick.Id));
            if (now is null ? stays : now.Id != pick.Id) pick.Say(stays ? pick.Id : Lose(before.Find(e => e.Id == pick.Id)!, before, loss));
        }
        foreach (var of in picks.Where(p => p.Person is null && !_lowers.IsSeverals(p.Word)).GroupBy(p => p.Word.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            mends.Again(of.Key, of.ToList());
            foreach (var pick in of) pick.Say(LostPerson.Nobody(of.Key));
        }
    }

    /// <summary>What the lines of somebody who is not surely in the list any more hold from here on.</summary>
    /// <param name="was">They as they were before the import.</param>
    /// <param name="loss">The one number of everybody this import loses.</param>
    private string Lose(LowerThirdEntry was, List<LowerThirdEntry> before, int loss)
        => _lowers.Lose(was, was.Id, before.Where(e => e.Id != was.Id && SameName(e.Name, was.Name)), loss);

    /// <summary>
    /// Whoever an import took for somebody here and who may be a namesake: the name is the same, the role or the company is not,
    /// and the name is or was several people's (their picture tells them too), or several rows were read as the one, or their
    /// number changed where the others' did not, or a name like theirs has their old number. A cue that shows them is said first,
    /// by both, and is one to read, and so is a key a deck holds of them by the desk's id (<paramref name="words"/>, everybody's as a line that left the desk had it); the rest are the words this returns. Behind them stands whoever else has another role or
    /// company: most likely a new one, and no more than told.
    /// </summary>
    private string PerhapsAnother(List<LowerThirdEntry> before, IReadOnlyList<string> words, List<Pick> picks, Mends mends, int renumbered)
    {
        var people = _lowers.Entries.GroupBy(e => e.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var shared = SharedNames(before).Concat(SharedNames(_lowers.Entries)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = before.Count(was => people.TryGetValue(was.Id, out var now) && PersonIds.Same(was.SheetId, now.SheetId));
        var few = !mends.Anew && (renumbered == 1 || kept >= renumbered);
        var (quiet, told) = (new List<string>(), new List<string>());
        foreach (var (was, word) in before.Zip(words))
        {
            if (!people.TryGetValue(was.Id, out var now) || !SameName(was.Name, now.Name)) continue;
            var called = shared.Contains(was.Name.Trim());
            var pictures = called && was.HasWordsOf(now) && !was.LooksLike(now);
            if (was.HasWordsOf(now) && !pictures) continue;
            var numbered = few && was.SheetId is not null && now.SheetId is not null && !PersonIds.Same(was.SheetId, now.SheetId);
            if (!called && !numbered && !mends.OneOfSeveralRows.Contains(now.Id) && !mends.Contested.Contains(was.Id))
            {
                told.Add(NameChecks.Quoted(now.InFull));
                continue;
            }
            var said = pictures ? IsNow(WithPicture(was), WithPicture(now)) : IsNow(was.InFull, now.InFull);
            var of = picks.FindAll(p => p.Person is not null && p.Id == was.Id);
            if (of.Count > 0) mends.Now(said, of);
            else if (word == was.Id) mends.OnKeys(said);
            else quiet.Add(said);
        }
        return (quiet.Count == 0 ? "" : $" — {FirstOf(quiet)}, and no cue names them") + (told.Count == 0 ? "" : $" — another role or company now: {FirstOf(told)}");
    }

    /// <summary>
    /// A line a deck holds of somebody whose name alone does not say who they are goes by the desk's id, and shows whoever has that
    /// from now on: where that is somebody of another name, and no cue has said so, both are said.
    /// </summary>
    /// <param name="said">The word of everybody in <paramref name="before"/>, as a line that left the desk had it.</param>
    private void KeysThatMoved(List<LowerThirdEntry> before, IReadOnlyList<string> said, List<Pick> picks, Mends mends)
    {
        var people = _lowers.Entries.GroupBy(e => e.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var shown = picks.Where(p => p.Person is not null).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var was in before.Where((e, i) => said[i] == e.Id && e.Name.Trim().Length > 0 && !shown.Contains(e.Id)))
        {
            if (people.TryGetValue(was.Id, out var now) && !SameName(was.Name, now.Name)) mends.OnKeys(IsNow(was.InFull, now.InFull));
        }
    }

    private static string WithPicture(LowerThirdEntry e) => $"{e.InFull}, {(PictureOf(e.Photo) is { Length: > 0 } photo ? photo : "no photo")}";

    private static string PictureOf(string photo) => Path.GetFileName(photo.Trim());

    /// <summary>Both in quotation marks, and where they are too long for the line, cut to where they begin to differ.</summary>
    private static string IsNow(string was, string now)
    {
        var same = 0;
        while (same < was.Length && same < now.Length && was[same] == now[same]) same++;
        var at = new System.Globalization.StringInfo(was[..same]).LengthInTextElements;
        return $"{NameChecks.Quoted(was, at)} is now {NameChecks.Quoted(now, at)}";
    }

    internal static IEnumerable<string> SharedNames(IEnumerable<LowerThirdEntry> people)
        => people.GroupBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Skip(1).Any()).Select(g => g.Key);

    /// <summary>
    /// The first number of the sheet that is somebody else's from now on, or that of somebody under another name, where no name in
    /// the cues says so: a line a deck holds may go by it, and a count of ids names nobody. A name that had lost letters is the same one.
    /// </summary>
    private string NumberThatMoved(List<LowerThirdEntry> before, List<Pick> picks)
    {
        var now = _lowers.Entries.Where(e => e.SheetId is not null).GroupBy(e => e.SheetId!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var shown = picks.Where(p => p.Person is not null).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var was in before)
        {
            if (was.SheetId is not { } id || NameFit.HoldsMarks(was.Name) || !now.TryGetValue(id, out var has) || (has.Id == was.Id ? SameName(was.Name, has.Name) || shown.Contains(was.Id) : SameName(was.Name, has.Name) && was.LooksLike(has))) continue;
            return $" — {PersonIds.Prefix}{id} is now {NameChecks.Quoted(has.InFull)}";
        }
        return "";
    }

    /// <summary>
    /// A line by number shows whoever stands in that place, and nothing can say whom it was recorded for: where people who were
    /// here stand elsewhere now, the first place that is somebody else's is said, once for them all.
    /// </summary>
    private string PlacesThatMoved(List<LowerThirdEntry> before)
    {
        var entries = _lowers.Entries;
        var were = before.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        bool Stayed(int i) => i < before.Count && before[i].Id == entries[i].Id;
        if (!Enumerable.Range(0, entries.Count).Any(i => !Stayed(i) && were.Contains(entries[i].Id))) return "";
        var first = Enumerable.Range(0, Math.Min(before.Count, entries.Count)).FirstOrDefault(i => !Stayed(i), -1);
        return first < 0 ? "" : $" — a line by number shows somebody else from place {first + 1} on";
    }

    /// <summary>
    /// The names that were here and find somebody else from now on. A line a deck holds went out with the name alone, and no import
    /// reaches it.
    /// </summary>
    private string NamesThatMoved(List<LowerThirdEntry> before)
    {
        // whom a name finds, as FindEntry says it
        static LowerThirdEntry? Found(IEnumerable<LowerThirdEntry> called) => called.First() is var first && called.All(e => e.LooksLike(first)) ? first : null;
        var here = _lowers.Entries.ToLookup(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var moved = new List<string>();
        foreach (var called in before.GroupBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => here.Contains(g.Key)))
        {
            if (Found(here[called.Key]) is { } now && (Found(called) is not { } was || (was.Id != now.Id && !was.LooksLike(now)))) moved.Add(NameChecks.Quoted(now.InFull));
        }
        return moved.Count == 0 ? "" : $" — the name alone finds somebody else now, {FirstOf(moved)}: record a deck's line with it again";
    }

    /// <summary>The names of this sheet that several people have, told apart by the sheet's ids: the name alone does not say which.</summary>
    private static string Namesakes(IEnumerable<LowerThirdEntry> people, IEnumerable<LowerThirdEntry> rows)
    {
        var read = rows.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shared = people.Where(e => read.Contains(e.Name.Trim())).GroupBy(e => e.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any() && g.Any(e => e.SheetId is not null)).ToList();
        if (shared.Count == 0) return "";
        var who = FirstOf(shared.Select(g => $"{g.Count()} people are called {NameChecks.Quoted(g.First().Name)}").ToList());
        return $" — {who}: pick them in the cues, not by name";
    }

    /// <summary>How many people the status line names, mended in the cues or to be picked again, before it counts the rest.</summary>
    public const int PeopleNamed = 3;

    /// <summary>What the status line says of the people an import touched, before its counts and behind them, and each name in the cues to look at; or why the sheet is not taken, with nothing changed.</summary>
    private sealed class Mends
    {
        private readonly List<string> _shown = [], _again = [], _names = [], _settled = [], _keys = [];
        private int _still;
        private bool _cues, _lines;

        public string Refusal { get; init; } = "";

        /// <summary>How many names no cue holds were spelt whole, and how many were changed under their id.</summary>
        public (int Mended, int Changed) Uncued { get; set; }

        public bool Anew { get; set; }

        /// <summary>The desk's ids of whoever may be the row under their old number instead (<see cref="PeopleMatch.Contested"/>).</summary>
        public HashSet<string> Contested { get; } = new(StringComparer.Ordinal);

        /// <summary>Whoever several rows of the sheet were read as, whose words are not the same: the first row, and the person of a list that is added to whom it is.</summary>
        public List<(LowerThirdEntry Row, LowerThirdEntry? Person)> SeveralRows { get; } = [];

        public IEnumerable<string> OneOfSeveralRows => SeveralRows.Select(r => (r.Person ?? r.Row).Id);

        public IReadOnlyList<string> Names => _names;

        /// <summary>The cues and lines show what <paramref name="said"/> says.</summary>
        public void Now(string said, List<Pick> of)
        {
            _shown.Add(said);
            _names.Add(said + Where(of));
        }

        /// <summary>What a line a deck holds shows from now on, by the desk's id in it.</summary>
        public void OnKeys(string said)
        {
            _keys.Add(said);
            _names.Add(said + " — on a deck's key");
        }

        /// <summary>The cues and lines show nobody until they are picked again.</summary>
        public void Again(string name, List<Pick> of)
        {
            _again.Add(NameChecks.Quoted(name, NameChecks.FirstLost(name)));
            _names.Add(AgainLine(name, of));
        }

        private string AgainLine(string name, List<Pick> of) => $"pick {NameChecks.Quoted(name, NameChecks.FirstLost(name))} again{Where(of)}";

        /// <summary>The cues and lines of one word that waited for somebody to be picked again: theirs when the list has them now, and said as both where the picture is another than <paramref name="was"/> had.</summary>
        public void Waited(LowerThirdEntry? person, LostPerson? was, List<Pick> of)
        {
            var line = AgainLine(of[0].Name, of);
            if (person is null)
            {
                _still++;
                return;
            }
            foreach (var pick in of) pick.Say(person.Id);
            _settled.Add(line);
            if (was is null || string.Equals(PictureOf(was.Photo), PictureOf(person.Photo), StringComparison.OrdinalIgnoreCase)) return;
            Now(IsNow(WithPicture(new LowerThirdEntry { Name = was.Name, Role = was.Role, Company = was.Company, Photo = was.Photo }), WithPicture(person)), of);
        }

        /// <summary>What an earlier import had the operator pick again and this one brought back.</summary>
        public IReadOnlyList<string> Settled => _settled;

        private string Where(List<Pick> of)
        {
            _cues |= of.Exists(p => p.Cue.Length > 0);
            _lines |= of.Exists(p => p.Line.Length > 0);
            static string Named(string what, IEnumerable<string> which) => which.Where(w => w.Length > 0).Distinct().ToList() is { Count: > 0 } some ? $" — {what} {FirstOf(some)}" : "";
            return Named("cue", of.Select(p => p.Cue)) + Named("device", of.Select(p => p.Line));
        }

        private IEnumerable<string> Counts()
        {
            if (_shown.Count > 0) yield return $"{_shown.Count} changed";
            if (_again.Count > 0) yield return $"{_again.Count} to pick again";
            if (_settled.Count > 0) yield return $"{_settled.Count} back";
            if (_still > 0) yield return $"{_still} still to be picked";
        }

        /// <summary>The line is cut where the desk ends, so more than one name begins with how many there are.</summary>
        public string First
        {
            get
            {
                var waited = _settled.Count + _still;
                if (_names.Count + waited == 0) return "";
                if (_shown.Count + _again.Count + waited == 0) return Keys;
                var one = _shown.Count + _again.Count == 1 && waited == 0;
                var place = string.Join(" and ", new[] { (_cues, "cues"), (_lines, "devices' lines") }.Where(p => p.Item1).Select(p => p.Item2));
                var (first, where) = one ? ("", $" in the {place}") : ($"names in the {place}: {string.Join(", ", Counts())} — ", "");
                if (_shown.Count > 0) first += $"{FirstOf(_shown)}{where} — ";
                if (_again.Count > 0) first += $"pick {FirstOf(_again)} again{where}: nobody in the sheet is surely them — ";
                return first + Keys;
            }
        }

        private string Keys => _keys.Count switch
        {
            0 => "",
            1 => $"{_keys[0]} on a deck's key — ",
            var n => $"names on a deck's keys: {n} changed — {FirstOf(_keys)} — ",
        };

        public string Counted
        {
            get
            {
                string Say(int n, string what)
                    => n == 0 ? "" : $" — {n}{(_shown.Count > 0 ? " more" : "")} {(n == 1 ? $"name {what}, no cue names it" : $"names {what}, no cue names them")}";
                return Say(Uncued.Mended, "mended") + Say(Uncued.Changed, "changed");
            }
        }

        /// <summary>Rows of one name without ids are one person, and what the earlier ones said is lost: said whoever it is, because no pick brings it back.</summary>
        public string ReadAsOne()
            => SeveralRows.Count == 0 ? ""
                : $" — several rows of one name with no id were read as one person: {FirstOf(SeveralRows.ConvertAll(r => NameChecks.Quoted((r.Person ?? r.Row).InFull)))}; an Id on each row keeps two people apart";
    }

    /// <summary>
    /// Whoever the sheet has by its id takes the sheet's name, and whoever comes back spelt whole the new spelling, here first, so
    /// what goes by the name, replaced or appended, finds the same person. The spelling is asked only of those no id finds; a
    /// name that is two people's by their ids, or whose own id says somebody else, is a doubt like any other, and so is whoever
    /// a sheet that is numbered anew has neither by the name nor by its spelling. A cue that shows
    /// another name than before is said as both names, because only the operator can see that the new one is somebody else; a
    /// name no cue shows is counted. Whoever is under the same torn name in the sheet, but not surely as the same person, loses
    /// the desk's id. A cue whose person is lost, or is not in the list any more, holds a word of theirs from here on (<see cref="LostPerson"/>):
    /// it picks nobody, rather than somebody else under what is left of the name or under their number, until a list surely has them again.
    /// </summary>
    private Mends TakeMends(List<LowerThirdEntry> incoming, bool replaced, List<Pick> picks, List<LowerThirdEntry> before, int loss)
    {
        var byId = PeopleMatch.ById(_lowers.Entries, incoming);
        var known = byId.OfType<LowerThirdEntry>().ToHashSet(ReferenceEqualityComparer.Instance);
        var rest = incoming.Where((_, i) => byId[i] is null).ToList();
        var renamed = new List<(LowerThirdEntry Was, LowerThirdEntry Now)>();
        for (var i = 0; i < byId.Length; i++)
        {
            if (byId[i] is { } person && !SameName(person.Name, incoming[i].Name)) renamed.Add((person, incoming[i]));
        }
        var (spelt, lost, gone, _) = NameFit.Between(_lowers.Entries.Where(e => !known.Contains(e)).ToList(), rest);

        // Everybody has the sheet's spelling from here on, and whoever then is no row of it gets the old one back.
        var old = spelt.Concat(renamed).Select(p => (p.Was, p.Now, Name: p.Was.Name)).ToList();
        foreach (var (was, now, _) in old) was.Name = now.Name;
        var match = PeopleMatch.Of(_lowers.Entries, incoming, replaced);
        if (!replaced && Refusal(match, incoming) is { Length: > 0 } refusal)
        {
            foreach (var (was, _, name) in old) was.Name = name;
            return new Mends { Refusal = refusal };
        }
        var mends = new Mends { Anew = match.Anew };
        mends.Contested.UnionWith(match.Contested.Select(e => e.Id));
        mends.SeveralRows.AddRange(Enumerable.Range(0, incoming.Count).GroupBy(match.FirstOf).Where(g => Differ(g.Select(i => incoming[i].Role)) || Differ(g.Select(i => incoming[i].Company)))
            .Select(g => (incoming[g.Key], replaced ? null : match.PersonOf(g.Key))));
        var rows = Enumerable.Range(0, incoming.Count).Select(match.PersonOf).OfType<LowerThirdEntry>().ToHashSet(ReferenceEqualityComparer.Instance);
        var unplaced = lost.ToList();
        foreach (var (was, now, name) in old.Take(spelt.Count).Where(p => !rows.Contains(p.Was) || PeopleCalled(p.Now.Name, rest) > 1).ToList())
        {
            was.Name = name;
            unplaced.Add(was);
            old.Remove((was, now, name));
        }
        // the name or the number of whoever has left may be somebody else's, in this sheet or in the next
        var settled = unplaced.Concat(gone).ToHashSet(ReferenceEqualityComparer.Instance);
        if (replaced) unplaced.AddRange(_lowers.Entries.Where(e => !rows.Contains(e) && !settled.Contains(e)));

        var (mended, changed) = (0, 0);
        foreach (var (was, now, name) in old)
        {
            var cues = picks.FindAll(p => ReferenceEquals(p.Person, was));
            foreach (var cue in cues) cue.Say(was.Id);
            var at = NameChecks.FirstLost(name);
            if (cues.Count > 0) mends.Now($"{NameChecks.Quoted(name, at)} is now {NameChecks.Quoted(now.Name, at)}", cues);
            else if (known.Contains(was)) changed++;
            else mended++;
        }
        mends.Uncued = (mended, changed);
        var here = rest.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Whoever holds a question mark that may be their own stays in a list that is added to, and their cue with them.
        foreach (var was in unplaced.Concat(replaced ? gone : []))
        {
            var cues = picks.FindAll(p => ReferenceEquals(p.Person, was));
            if (cues.Count > 0) mends.Again(was.Name, cues);
            var torn = here.Contains(was.Name.Trim());
            if (cues.Count > 0 && (replaced || torn))
            {
                var word = Lose(before.Find(e => e.Id == was.Id)!, before, loss);
                foreach (var cue in cues) cue.Say(word);
            }
            if (torn) was.Id = new LowerThirdEntry().Id;
        }
        return mends;
    }

    /// <summary>Two of these words are there and not the same.</summary>
    private static bool Differ(IEnumerable<string> words) => words.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any();

    /// <summary>Why a sheet cannot be added to the list, or "": somebody would stay with a number that is another's now, or a row may be either of two.</summary>
    private string Refusal(PeopleMatch match, List<LowerThirdEntry> incoming)
    {
        if (match.LeftWithAnothersId(_lowers.Entries, incoming) is { } left)
        {
            return $"the sheet numbers its people anew: '{left.SheetId}' is somebody else's there, and it has no other id for {NameChecks.Quoted(left.Name)}, who has that one here. "
                + "Nothing was read: import the sheet in place of the list, or take its Id column out.";
        }
        if (match.Untold is not { } row) return "";
        return $"{_lowers.PeopleCalled(row.Name)} people are called {NameChecks.Quoted(row.Name)} here, and a row of the sheet does not say which it is: it has no id, and not the role and company of one of them alone. "
            + "Nothing was read: give the row their id or the words they have here, or import the sheet in place of the list.";
    }

    private static bool SameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>How many people of one name a sheet has: each id is one, and the rows without any are one together.</summary>
    private static int PeopleCalled(string name, List<LowerThirdEntry> rows)
    {
        var called = rows.FindAll(e => SameName(e.Name, name));
        return called.Count(e => e.SheetId is not null) + (called.Exists(e => e.SheetId is null) ? 1 : 0);
    }

    private static string FirstOf(List<string> people)
        => string.Join(", ", people.Take(PeopleNamed)) + (people.Count > PeopleNamed ? $" and {people.Count - PeopleNamed} more" : "");

    /// <summary>The person a cue's value picks by an id or by name; null for a place in the list, which is whoever stands there.</summary>
    private LowerThirdEntry? PickedBy(string value)
    {
        var key = value.Trim();
        return _lowers.FindEntry(key) is { } e && (e.Id == key || PersonIds.IsWord(key) || string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase) || _lowers.LostBy(key) is not null) ? e : null;
    }

    public string ExportPeopleCsv() => LowerThirdLibrary.Export(_lowers.Entries);

    // ---- the clock -----------------------------------------------------------------------------

    /// <summary>The design showing in a lower-thirds state and where it is on its way: arriving, holding, leaving, gone.</summary>
    public static (LowerThirdDesign? Design, LowerThirdPhase Phase) Phase(LowerThirdsConfig cfg, DateTime nowUtc)
    {
        var active = cfg.Active;
        if (active is null || LowerThirdClock.Instants(cfg) is not { } at) return (active, LowerThirdPhase.Gone);
        return (active, LowerThirdClock.Evaluate(active, at.ShownAt, at.HiddenAt, ShowClock.SecondsAt(nowUtc), cfg.RunHoldMs).Phase);
    }
}
