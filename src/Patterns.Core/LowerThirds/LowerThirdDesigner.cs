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
    /// typed is theirs and is left alone.
    /// </summary>
    public static void PlaceFile(LowerThirdElement e, string path)
    {
        e.Path = path;
        if (e.Name.Length == 0 || e.Name == e.Kind.ToString()) e.Name = Path.GetFileNameWithoutExtension(path);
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
    /// the cues that the operator has to look at, a line for each: the status line has room for the first few.
    /// </summary>
    public sealed record PeopleImport(string Words, bool Ok, bool Replaced, IReadOnlyList<string> Names);

    /// <summary>
    /// Reads a CSV or the first sheet of an .xlsx into the library — replacing it, or appended
    /// (a name already there is updated, never doubled). A person who is in both the replaced list and
    /// the new one keeps the id, so a cue that names them still finds them; everything else about them
    /// is what the sheet says. A person whose name had lost letters and is in the sheet spelt whole is the
    /// same person (<see cref="NameFit"/>). <paramref name="stacks"/> are the show's cues: one that names such a
    /// person by the old spelling picks them by id from then on. The words begin with whoever a cue picks, because the desk's
    /// status line shows no more than their beginning: under the name the cue now shows beside the one it had, or to be
    /// picked again when the sheet did not surely bring them back.
    /// </summary>
    public PeopleImport ImportPeople(string path, bool append, IEnumerable<CueStackConfig>? stacks = null)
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
        var report = LowerThirdLibrary.Import(table);
        var entries = _lowers.Entries;
        var replaced = !append && report.Entries.Count > 0;
        var mends = report.Entries.Count > 0 ? TakeMends(report.Entries, replaced, stacks) : new Mends("", "", []);
        if (replaced)
        {
            KeepIds(entries, report.Entries);
            entries.Clear();
        }
        var (added, updated) = LowerThirdLibrary.Merge(entries, report.Entries);
        var words = $"{mends.First}{report.Summary}: {added} added, {updated} updated ({Path.GetFileName(path)}){mends.Counted}";
        if (report.Notes.Count > 0) words += " — " + report.Notes[0];
        return new PeopleImport(words, Ok: true, Replaced: replaced, mends.Names);
    }

    /// <summary>How many people the status line names, mended in the cues or to be picked again, before it counts the rest.</summary>
    public const int PeopleNamed = 3;

    /// <summary>What the status line says of the names an import mended, before its counts and behind them, and each name in the cues to look at.</summary>
    private sealed record Mends(string First, string Counted, IReadOnlyList<string> Names);

    /// <summary>
    /// Whoever comes back spelt whole takes the new spelling here first, so what goes by the name, replaced or appended,
    /// finds the same person. A cue that shows another name than before is said as both names, because only the operator can
    /// see that the new one is somebody else; a mend no cue shows is counted. Whoever is under the same torn name in the
    /// sheet, but not surely as the same person, loses the id. A cue whose person is lost holds <see cref="PickAgain"/> from here on:
    /// it picks nobody, at this import and at every later one, rather than somebody else under what is left of the name.
    /// </summary>
    private Mends TakeMends(List<LowerThirdEntry> incoming, bool replaced, IEnumerable<CueStackConfig>? stacks)
    {
        var (mended, unplaced, gone, _) = NameFit.Between(_lowers.Entries, incoming);
        if (mended.Count + unplaced.Count + gone.Count == 0) return new Mends("", "", []);
        var picks = new List<(CueActionConfig Action, LowerThirdEntry Person, string Cue)>();
        foreach (var cue in (stacks ?? Enumerable.Empty<CueStackConfig>()).SelectMany(s => s.Cues))
        {
            foreach (var action in cue.Actions)
            {
                if (ActionSpec.For(action.Kind).Value == ValueKind.Person && PickedBy(action.Value) is { } person) picks.Add((action, person, cue.Number));
            }
        }
        string Cues(LowerThirdEntry e) => $" — cue {FirstOf(picks.Where(p => ReferenceEquals(p.Person, e)).Select(p => p.Cue).Distinct().ToList())}";
        var (shown, names) = (new List<string>(), new List<string>());
        foreach (var (was, now) in mended)
        {
            var cues = picks.FindAll(p => ReferenceEquals(p.Person, was));
            foreach (var (action, _, _) in cues) action.Value = was.Id;
            var at = NameChecks.FirstLost(was.Name);
            if (cues.Count > 0)
            {
                shown.Add($"{NameChecks.Quoted(was.Name, at)} is now {NameChecks.Quoted(now.Name, at)}");
                names.Add(shown[^1] + Cues(was));
            }
            was.Name = now.Name;
        }
        var again = new List<string>();
        var here = incoming.Select(e => e.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Whoever holds a question mark that may be their own stays in a list that is added to, and their cue with them.
        foreach (var was in unplaced.Concat(replaced ? gone : []))
        {
            var cues = picks.FindAll(p => ReferenceEquals(p.Person, was));
            if (cues.Count > 0)
            {
                again.Add(NameChecks.Quoted(was.Name, NameChecks.FirstLost(was.Name)));
                names.Add($"pick {again[^1]} again{Cues(was)}");
            }
            var torn = here.Contains(was.Name.Trim());
            if (replaced || torn) foreach (var (action, _, _) in cues) action.Value = PickAgain(was.Name);
            if (torn) was.Id = new LowerThirdEntry().Id;
        }
        var counted = mended.Count - shown.Count;
        var more = counted == 0 ? "" : $" — {counted}{(shown.Count > 0 ? " more" : "")} {(counted == 1 ? "name mended, no cue names it" : "names mended, no cue names them")}";
        if (names.Count == 0) return new Mends("", more, names);
        // The line is cut where the desk ends, so more than one name begins with how many there are.
        var one = shown.Count + again.Count == 1;
        var (first, where) = one ? ("", " in the cues") : ($"names in the cues: {string.Join(", ", Counts(shown.Count, again.Count))} — ", "");
        if (shown.Count > 0) first += $"{FirstOf(shown)}{where} — ";
        if (again.Count > 0) first += $"pick {FirstOf(again)} again{where}: nobody in the sheet is surely them — ";
        return new Mends(first, more, names);
    }

    /// <summary>What a cue holds in place of a person an import could not surely place: the name as an operator reads it in the cue's row and in the show check, and nobody's in any sheet.</summary>
    public static string PickAgain(string name) => $"{NameChecks.Cut(name.Trim(), NameChecks.QuotedLength)} (pick again)";

    private static IEnumerable<string> Counts(int changed, int again)
    {
        if (changed > 0) yield return $"{changed} changed";
        if (again > 0) yield return $"{again} to pick again";
    }

    private static string FirstOf(List<string> people)
        => string.Join(", ", people.Take(PeopleNamed)) + (people.Count > PeopleNamed ? $" and {people.Count - PeopleNamed} more" : "");

    /// <summary>The person a cue's value picks by id or by name; null for a place in the list, which is whoever stands there.</summary>
    private LowerThirdEntry? PickedBy(string value)
    {
        var key = value.Trim();
        return _lowers.FindEntry(key) is { } e && (e.Id == key || string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase)) ? e : null;
    }

    /// <summary>Gives each incoming entry the id its name has in the list it replaces; the first of a name has it, and an id is given once.</summary>
    private static void KeepIds(IEnumerable<LowerThirdEntry> was, IEnumerable<LowerThirdEntry> now)
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in was) ids.TryAdd(e.Name.Trim(), e.Id);
        foreach (var e in now)
        {
            if (ids.Remove(e.Name.Trim(), out var id)) e.Id = id;
        }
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
