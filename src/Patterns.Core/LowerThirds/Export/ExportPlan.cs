using System.Globalization;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Export;

/// <summary>One person of a set: their number, their words, the design with those words and their photograph in it, and their id in the sheet, null for none.</summary>
public sealed record ExportPerson(int Number, string Name, string Role, string Company, LowerThirdDesign Design, string? Id = null)
{
    public string Folder { get; } = ExportNames.PersonFolder(Number, Id);
}

/// <summary>A file as it stood when it was looked at: its length, -1 when it is not there, and when it was last written.</summary>
public readonly record struct FileMark(long Length, DateTime Written)
{
    public static FileMark Of(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? new FileMark(file.Length, file.LastWriteTimeUtc) : new FileMark(-1, default);
    }
}

/// <summary>What an export is thought to need, from a few frames drawn before it starts.</summary>
public readonly record struct ExportEstimate(long Bytes, double Seconds, long Files = 0);

/// <summary>
/// An export as it will be done, decided whole before a frame is drawn: who, at which sizes, which frames, under which
/// names, and everything that is wrong with it. The desk and the tool both make this and run it, and neither has a rule of
/// its own. It holds copies: an edit made after it reaches no file. Every path in it is absolute and is never looked up
/// again, so another show opened meanwhile changes nothing.
/// </summary>
public sealed record ExportPlan
{
    private const int QuotedPerson = 40;

    private ExportPlan(BrandKit brand, ExportRate rate, FrameClock clock)
    {
        Brand = brand;
        Rate = rate;
        Clock = clock;
    }

    public string SetName { get; private init; } = "";

    /// <summary>The set's name holds a person's name: it was typed so. No row that is kept says it.</summary>
    public bool NamesSomebody { get; private init; }

    /// <summary>The folder the set's own folder is made in, absolute.</summary>
    public string Folder { get; private init; } = "";

    /// <summary>The set's folder, absolute.</summary>
    public string SetFolder => Path.Combine(Folder, SetName);

    public BrandKit Brand { get; }
    public IReadOnlyList<ExportPerson> People { get; private init; } = Array.Empty<ExportPerson>();
    public IReadOnlyList<ExportSize> Sizes { get; private init; } = Array.Empty<ExportSize>();
    public ExportRate Rate { get; }
    public FrameClock Clock { get; }
    public bool Still { get; private init; }

    /// <summary>The instant a still is of, in seconds of the design's own life.</summary>
    public double StillAt { get; private init; }

    /// <summary>Every picture the set is made of, by its path, as its file stood just before the plan opened it. The pictures are not copied: whoever draws opens them again and holds them to this.</summary>
    public IReadOnlyDictionary<string, FileMark> Pictures { get; private init; } = new Dictionary<string, FileMark>();

    /// <summary>The run's hold, as the renderer takes it: milliseconds, or 0 for a still of a design that stays.</summary>
    public int RunHoldMs => Clock.HoldMs;

    /// <summary>Pictures per person and size.</summary>
    public long Frames => Still ? 1 : Clock.Count;

    /// <summary>Every picture of the set.</summary>
    public long Files => Frames * People.Count * Sizes.Count;

    /// <summary>Every person at every size, in the order they are drawn and listed in. Each is one folder of the set.</summary>
    public IReadOnlyList<ExportOutput> Outputs { get; private init; } = Array.Empty<ExportOutput>();

    /// <summary>What stops the export. One left is enough.</summary>
    public IReadOnlyList<ExportFinding> Refusals { get; private init; } = Array.Empty<ExportFinding>();

    /// <summary>What the operator reads and the export goes on past.</summary>
    public IReadOnlyList<ExportFinding> Notes { get; private init; } = Array.Empty<ExportFinding>();

    public bool Ready => Refusals.Count == 0;

    /// <summary>Null until a drawing side has drawn its few frames.</summary>
    public ExportEstimate? Estimate { get; private init; }

    /// <summary>What stood in the set's place when the plan was made, by names and sizes; null when nobody looked.</summary>
    public ExportLook? There { get; init; }

    /// <summary>The instant frame <paramref name="frame"/> is drawn at; a still has the one.</summary>
    public double SecondsOf(long frame) => Still ? StillAt : Clock.SecondsOf(frame);

    /// <summary>A picture's path inside the set, with '/'.</summary>
    public string PictureOf(ExportPerson person, ExportSize size, long frame) => ExportNames.PictureOf(person.Folder, size, Still ? null : frame);

    /// <summary>The paths of an output's pictures inside the set, in their order.</summary>
    public IEnumerable<string> PicturesOf(ExportOutput output)
    {
        for (var n = 0L; n < Frames; n++) yield return PictureOf(output.Person, output.Size, n);
    }

    /// <summary>The set's list of its people: the one file in it that holds a name.</summary>
    public string PeopleSheet()
    {
        var rows = new List<IEnumerable<string>> { new[] { "Number", "Name", "Role", "Company" } };
        foreach (var p in People) rows.Add(new[] { p.Folder, ExportNames.AsText(p.Name), ExportNames.AsText(p.Role), ExportNames.AsText(p.Company) });
        return CsvTable.Write(rows);
    }

    /// <summary>The same plan with what it is thought to need; refused when the disk has not the room for it. <paramref name="freeBytes"/> is null when nobody can tell.</summary>
    public ExportPlan With(ExportEstimate estimate, long? freeBytes)
    {
        var plan = this with { Estimate = estimate };
        if (There is { Same: true } || freeBytes is not { } free || free >= ExportLimits.Room(estimate.Bytes)) return plan;
        return plan with { Refusals = Refusals.Append(new ExportFinding(ExportMatter.Disk, 0, "", NoRoom(estimate.Bytes, free))).ToList() };
    }

    /// <summary>The same plan, refused for what was found once it was made: by a drawing side that tried it, or where it would go.</summary>
    public ExportPlan Refused(ExportMatter matter, string words) => this with { Refusals = Refusals.Append(new ExportFinding(matter, 0, "", words)).ToList() };

    /// <summary>Why a disk with so much free is not enough for files of about so many bytes.</summary>
    public static string NoRoom(long bytes, long free)
        => $"about {Megabytes(bytes)} MB of files do not fit: the disk has {Megabytes(free)} MB free, and {Megabytes(ExportLimits.SpareBytes)} MB of it is kept for the show";

    public static string Megabytes(long bytes) => Math.Ceiling(bytes / 1_000_000.0).ToString("0", CultureInfo.InvariantCulture);

    /// <summary>The plan for a request, with everything that can be known before a frame is drawn. Never null and never a throw for what a show can hold: what is wrong is in <see cref="Refusals"/>, all of it.</summary>
    public static ExportPlan Of(ExportRequest request, ExportProbes probes) => new Maker(request, probes).Make();

    /// <summary>One plan being made.</summary>
    private sealed class Maker
    {
        private readonly ExportRequest _asked;
        private readonly ExportProbes _probes;
        private readonly LowerThirdDesign _design;
        private readonly BrandKit _brand;
        private readonly IReadOnlyList<LowerThirdEntry> _people;
        private readonly IReadOnlyList<LowerThirdEntry> _library;
        private readonly LowerThirdElement? _photo;
        private List<LowerThirdEntry>? _facesOfDesign;
        private readonly Dictionary<int, string> _idTroubles;
        private bool _namesSomebody;
        private readonly List<ExportFinding> _refusals = new();
        private readonly List<ExportFinding> _notes = new();
        private readonly HashSet<string> _said = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _paths = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ExportSize?> _pictures = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FileMark> _marks = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _contents = new(StringComparer.Ordinal);

        public Maker(ExportRequest request, ExportProbes probes)
        {
            _asked = request;
            _probes = probes;
            _design = request.Design.Clone(newId: false);
            _brand = JsonUtil.Clone(request.Brand);
            _people = request.People.Select(p => p.Clone()).ToList();
            _library = request.Library.Select(p => p.Clone()).ToList();
            _idTroubles = IdTroubles(_people);
            // whoever was put into it on the desk is in nobody's pictures
            LowerThirdsConfig.PutFace(_design, "");
            // one look at the disk for each path, here: the drawing takes them as they are
            _brand.LogoPath = OnDisk(_brand.LogoPath);
            foreach (var e in _design.Elements)
            {
                if (e.Kind is LowerThirdElementKind.Image or LowerThirdElementKind.Media) e.Path = OnDisk(e.Path);
            }
            _photo = LowerThirdsConfig.PhotoElement(_design);
        }

        public ExportPlan Make()
        {
            var hold = _asked.HoldMs ?? _design.EffectiveHoldMs;
            if (hold > ExportRequest.LongestHoldMs) Refuse(ExportMatter.Limit, $"a hold is at most {Count(ExportRequest.LongestHoldMs / 1000)} seconds");
            var rate = _asked.Rate;
            if (!ExportRate.All.Contains(rate))
            {
                Refuse(ExportMatter.Request, "the rate is none an export is made at");
                rate = ExportRate.Default;
            }
            var clock = new FrameClock(_design, Math.Min(hold, ExportRequest.LongestHoldMs), rate);
            var sizes = Sizes();
            var numbers = Numbers();
            var stillAt = _asked.Still ? StillAt(clock) : 0;
            if (!_asked.Still && hold <= 0)
            {
                Refuse(ExportMatter.Request, $"{Title} stays until it is hidden, and a file has an end: give the hold in seconds");
            }
            if (_probes.Text is null) Refuse(ExportMatter.Request, "nothing here can tell whether the names can be drawn, so nothing is exported");

            foreach (var e in _design.Elements.Where(e => e.Enabled)) OfDesign(e);
            Layouts(sizes);
            if (!_design.Elements.Any(e => e.Enabled)) Refuse(ExportMatter.Request, $"{Title} has nothing to draw: it has no element that is on");

            var people = new List<ExportPerson>(numbers.Count);
            foreach (var n in numbers)
            {
                Id(n);
                people.Add(Person(n, sizes));
            }

            var plan = new ExportPlan(_brand, rate, clock)
            {
                SetName = SetName(numbers),
                Folder = Folder(),
                People = people,
                Sizes = sizes,
                Still = _asked.Still,
                StillAt = stillAt,
                Pictures = _marks,
            };
            if (plan.Files > ExportLimits.Files) Refuse(ExportMatter.Limit, $"that is {Count(plan.Files)} files: one export makes at most {Count(ExportLimits.Files)}");
            if (people.Count > 0 && sizes.Count > 0) LongestPath(plan);
            return plan with { NamesSomebody = _namesSomebody, Outputs = Outputs(plan), Refusals = _refusals, Notes = _notes };
        }

        // ---- what the pictures are made of ----------------------------------------------------------

        /// <summary>Each person at each size with what their pictures are made of: of a plan that will be made, by a drawing side that can tell its fonts and itself.</summary>
        private List<ExportOutput> Outputs(ExportPlan plan)
        {
            var outputs = new List<ExportOutput>(plan.People.Count * plan.Sizes.Count);
            var told = _refusals.Count == 0 && _probes.Faces is not null && _probes.Maker.Length > 0;
            var designs = told ? plan.Sizes.ToDictionary(size => size, size => ExportFingerprint.Design(_design, size)) : new Dictionary<ExportSize, string>();
            var brand = told ? ExportFingerprint.Brand(_brand, ContentOf(_brand.LogoPath)) : "";
            var frames = told ? ExportFingerprint.Frames(plan) : "";
            var maker = told ? ExportHash.Of(_probes.Maker) : "";
            foreach (var person in plan.People)
            {
                var pictures = told ? PicturesOf(person.Design) : "";
                var words = told ? ExportFingerprint.Person(_people[person.Number - 1]) : "";
                foreach (var size in plan.Sizes)
                {
                    var fonts = pictures.Length > 0 ? FontsOf(person.Design, size) : "";
                    outputs.Add(new ExportOutput(person, size, fonts.Length > 0 ? new ExportParts(designs[size], words, pictures, brand, fonts, frames, maker) : null));
                }
            }
            return outputs;
        }

        /// <summary>The pictures a filled design shows, each by the place of its element and by what is in it; "" when one cannot be read.</summary>
        private string PicturesOf(LowerThirdDesign filled)
        {
            var shown = new List<string>();
            for (var i = 0; i < filled.Elements.Count; i++)
            {
                if (!filled.Elements[i].Enabled || PictureOf(filled.Elements[i]) is not { Length: > 0 } path) continue;
                if (ContentOf(path) is not { Length: > 0 } content) return "";
                shown.Add(Count(i));
                shown.Add(content);
            }
            return ExportHash.Of(shown.ToArray());
        }

        /// <summary>Every face the words of a filled design are set in at a size, whatever stands in it; "" when one cannot be read.</summary>
        private string FontsOf(LowerThirdDesign filled, ExportSize size)
        {
            var layout = LowerThirdLayouts.On(filled, size.Width, size.Height);
            var faces = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var e in filled.Elements)
            {
                if (!e.Enabled || e.Kind != LowerThirdElementKind.Text) continue;
                if (NameChecks.AskOf(filled, e, _brand, layout) is not { Text.Length: > 0 } asked) continue;
                if (_probes.Faces!(asked) is not { } of) return "";
                faces.UnionWith(of);
            }
            return ExportHash.Of(faces.ToArray());
        }

        private string ContentOf(string path)
        {
            if (path.Length == 0) return "";
            if (_contents.TryGetValue(path, out var known)) return known;
            return _contents[path] = _probes.Content(path);
        }

        /// <summary>The file of the picture an element shows; "" for one that shows none.</summary>
        private string PictureOf(LowerThirdElement e) => e.Kind switch
        {
            LowerThirdElementKind.Image or LowerThirdElementKind.Media => e.Path,
            LowerThirdElementKind.Logo => _brand.LogoPath,
            LowerThirdElementKind.Particles when e.Particles.Shape == ParticleShape.Logo => _brand.LogoPath,
            _ => "",
        };

        /// <summary>The sizes drawn in the main layout for want of their shape's own: said once for each shape, and the export goes on.</summary>
        private void Layouts(List<ExportSize> sizes)
        {
            foreach (var shape in sizes.Where(size => Lacked(size) is not null).GroupBy(size => LowerThirdShapes.Of(size.Width, size.Height)))
            {
                var words = $"no {LowerThirdShapes.Word(shape.Key)} layout, so {string.Join(", ", shape)} {(shape.Count() == 1 ? "is" : "are")} drawn in the main one";
                Note(ExportMatter.Layout, $"{Title} has {words}: {LayoutFinding.AddWords(shape.Key)} for one", words);
            }
        }

        /// <summary>The shape a size would have a layout for and the design has none; null where it draws its own.</summary>
        private LowerThirdShape? Lacked(ExportSize size)
        {
            var shape = LowerThirdShapes.Of(size.Width, size.Height);
            return size.Width > 0 && size.Height > 0 && shape != LowerThirdShape.Wide && LowerThirdLayouts.For(_design, shape) is null ? shape : null;
        }

        // ---- what is asked for ------------------------------------------------------------------

        private string Title => NameChecks.Quoted(_design.Name);

        private List<ExportSize> Sizes()
        {
            var sizes = _asked.Sizes.Distinct().ToList();
            if (sizes.Count == 0) Refuse(ExportMatter.Request, "no size is given");
            if (sizes.Count > ExportLimits.Sizes) Refuse(ExportMatter.Limit, $"{Count(sizes.Count)} sizes: one export makes at most {Count(ExportLimits.Sizes)}");
            foreach (var s in sizes)
            {
                if (s.Width is < ExportLimits.SmallestSide or > ExportLimits.LargestSide || s.Height is < ExportLimits.SmallestSide or > ExportLimits.LargestSide)
                {
                    Refuse(ExportMatter.Limit, $"{s}: a side is {Count(ExportLimits.SmallestSide)} to {Count(ExportLimits.LargestSide)} pixels");
                }
                else if (s.Pixels > ExportLimits.LargestPixels)
                {
                    Refuse(ExportMatter.Limit, $"{s} is {Count(s.Pixels)} pixels: one picture has at most {Count(ExportLimits.LargestPixels)}, which is 7680x4320");
                }
            }
            return sizes;
        }

        private List<int> Numbers()
        {
            if (_people.Count > ExportLimits.People)
            {
                Refuse(ExportMatter.Limit, $"the list has {Count(_people.Count)} people: a set numbers at most {Count(ExportLimits.People)}");
                return new List<int>();
            }
            var numbers = (_asked.Chosen ?? Enumerable.Range(1, _people.Count)).Distinct().Order().ToList();
            var gone = numbers.RemoveAll(n => n < 1 || n > _people.Count);
            if (gone > 0) Refuse(ExportMatter.Request, $"the list has nobody of that number: it has {Count(_people.Count)}");
            else if (numbers.Count == 0) Refuse(ExportMatter.Request, "there is nobody to export");
            return numbers;
        }

        /// <summary>One second after the way in, or the middle of a hold too short for that; or the frame asked for.</summary>
        private double StillAt(FrameClock clock)
        {
            if (_asked.AtFrame is not { } frame)
            {
                var into = clock.HoldMs is > 0 and < 2000 ? clock.HoldMs / 2.0 : 1000;
                return (_design.InMs + into) / 1000.0;
            }
            var last = (clock.TotalMs is null ? FrameClock.CountOf(_design.InMs + ExportRequest.LongestHoldMs, clock.Rate) : clock.Count) - 1;
            if (frame < 0 || frame > last) Refuse(ExportMatter.Request, $"{Title} has no frame {Count(frame)} at {clock.Rate} a second: its frames are 0 to {Count(last)}");
            return clock.SecondsOf(frame);
        }

        /// <summary>The name asked for, or the design's unless that is a person's: a set is handed on, and its name is in every path of it.</summary>
        private string SetName(List<int> numbers)
        {
            var typed = !string.IsNullOrWhiteSpace(_asked.Name);
            var name = typed ? _asked.Name! : _design.Name;
            var names = _people.Concat(_library).Select(p => p.Name).Append(_design.PersonName);
            var held = names.Any(n => ExportNames.Holds(name, n));
            var safe = ExportNames.Safe(name);
            if (held && typed)
            {
                _namesSomebody = true;
                Note(ExportMatter.SetName, $"the set's name {NameChecks.Quoted(safe)} holds a person's name, and so does the path of every file in it", "the set's name holds a person's name");
            }
            else if (held)
            {
                safe = ExportNames.Safe($"{ExportNames.Unnamed} {Count(_asked.DesignPlace)}");
                Note(ExportMatter.SetName, $"{Title} holds a person's name, so the set is called '{safe}'", "the design's name holds a person's name and is left out of the set's");
            }
            // some people taken out of a list never land on the set of them all, nor on the set of some others
            if (typed || numbers.Count == 0 || numbers.Count == _people.Count) return safe;
            _namesSomebody |= numbers.Any(n => _people[n - 1] is { SheetId: { } id } p && ExportNames.Holds(id, p.Name));
            return ExportNames.ForSome(safe, numbers, _people);
        }

        /// <summary>What is wrong with whose id, by their number. One no folder can have is taken off them, so no path of this plan has it.</summary>
        private static Dictionary<int, string> IdTroubles(IReadOnlyList<LowerThirdEntry> people)
        {
            var troubles = new Dictionary<int, string>();
            foreach (var shared in Enumerable.Range(1, people.Count).Where(n => people[n - 1].SheetId is not null)
                .GroupBy(n => people[n - 1].SheetId!, StringComparer.OrdinalIgnoreCase).Where(g => g.Skip(1).Any() || !PersonIds.May(g.Key)))
            {
                foreach (var n in shared)
                {
                    var trouble = PersonIds.Trouble(people[n - 1], shared.Select(other => people[other - 1]));
                    troubles[n] = PersonIds.May(shared.Key) ? trouble : $"their id is {NameChecks.Quoted(shared.Key)}, and {trouble}";
                }
                if (PersonIds.May(shared.Key)) continue;
                foreach (var n in shared) people[n - 1].SheetId = null;
            }
            return troubles;
        }

        /// <summary>Their id is one a folder can have and nobody else's in the list; one that holds their name goes wherever the files go, and is said.</summary>
        private void Id(int number)
        {
            if (_idTroubles.TryGetValue(number, out var trouble)) Refuse(ExportMatter.Id, $"{Who(number)}: {trouble}", person: number);
            else if (_people[number - 1] is { SheetId: { } id } person && ExportNames.Holds(id, person.Name))
            {
                Note(ExportMatter.Id, $"{Who(number)}: their id holds their name, and it is in the path of every file of theirs", "an id holds a person's name", person: number);
            }
        }

        private string Folder()
        {
            try
            {
                return Path.GetFullPath(_asked.Folder);
            }
            catch (ArgumentException)
            {
                Refuse(ExportMatter.Path, "no folder is given to make the set in");
                return "";
            }
        }

        private void LongestPath(ExportPlan plan)
        {
            var longest = 0;
            var person = plan.People.MaxBy(p => p.Folder.Length)!;
            foreach (var size in plan.Sizes) longest = Math.Max(longest, Path.Combine(plan.SetFolder, plan.PictureOf(person, size, 0)).Length);
            if (longest > ExportNames.LongestPath)
            {
                Refuse(ExportMatter.Path, $"the longest path in the set would be {Count(longest)} characters, and Windows opens {Count(ExportNames.LongestPath)}: choose a folder nearer the drive, or a shorter name");
            }
        }

        // ---- the design, once -------------------------------------------------------------------

        /// <summary>What is true of an element whoever is in the design. A person's own words and photograph are asked of each person.</summary>
        private void OfDesign(LowerThirdElement e)
        {
            switch (e.Kind)
            {
                case LowerThirdElementKind.Text:
                    OfLiveWords(e);
                    break;
                case LowerThirdElementKind.Bar:
                    break;
                case LowerThirdElementKind.Image:
                    if (!ReferenceEquals(e, _photo)) Picture(e, e.Path, 0);
                    break;
                case LowerThirdElementKind.Media:
                    if (PlaylistSequencer.IsVideoPath(e.Path)) Refuse(ExportMatter.Live, $"{Called(e)} plays a clip, and an export draws no clip: choose a still picture, or switch the element off", e);
                    else Picture(e, e.Path, 0);
                    break;
                case LowerThirdElementKind.Logo:
                    Logo(e, "it is drawn as an empty box");
                    break;
                case LowerThirdElementKind.Particles:
                    if (e.Particles.Glow)
                    {
                        Note(ExportMatter.Light, $"{Called(e)}: its light adds on the wall and covers in a file; right over black, paler or darker over anything else",
                            "its light adds on the wall and covers in a file; right over black, paler or darker over anything else", e);
                    }
                    if (e.Particles.Shape == ParticleShape.Logo) Logo(e, "another shape is drawn in its place");
                    break;
                case LowerThirdElementKind.Fractal:
                    if (e.Fractal.AudioSource != AudioSourceKind.None) Refuse(ExportMatter.Live, $"{Called(e)} moves with the sound in the room, and a file cannot: set its sound to None, or switch the element off", e);
                    break;
                default:
                    Refuse(ExportMatter.Unknown, $"{Called(e)} is of a kind an export does not know: switch it off", e);
                    break;
            }
        }

        /// <summary>A date or a time with no words of its own is the machine's clock. With both in one element, either half left empty still moves.</summary>
        private void OfLiveWords(LowerThirdElement e)
        {
            var date = e.TextKind is LowerThirdTextKind.Date or LowerThirdTextKind.DateAndTime && _design.DateText.Length == 0;
            var time = e.TextKind is LowerThirdTextKind.Time or LowerThirdTextKind.DateAndTime && _design.TimeText.Length == 0;
            if (!date && !time) return;
            var what = date && time ? "today's date and the time of day" : date ? "today's date" : "the time of day";
            var type = date && time ? "the date and the time" : date ? "the date" : "the time";
            Refuse(ExportMatter.Live, $"{Called(e)} shows {what}, which is another in every frame: type {type} in the design, or switch the element off", e);
        }

        private void Logo(LowerThirdElement e, string without)
        {
            if (_brand.LogoPath.Length == 0) Note(ExportMatter.Logo, $"{Called(e)}: the brand kit has no logo, so {without}", $"there is no logo, so {without}", e);
            else if (SizeOf(_brand.LogoPath) is null) Refuse(ExportMatter.Logo, $"{Called(e)}: the brand kit's logo {Missing(_brand.LogoPath)}", e);
        }

        /// <summary>The element has a picture that opens as one. The words name a file only when it is nobody's photograph.</summary>
        private void Picture(LowerThirdElement e, string path, int person, bool photograph = false)
        {
            var who = person == 0 ? Called(e) : $"{Who(person)}, {Called(e)}";
            if (path.Length == 0) Refuse(ExportMatter.Picture, $"{who} has no picture chosen", e, person);
            else if (SizeOf(path) is null) Refuse(ExportMatter.Picture, photograph ? $"{who}: their photo {Missing(path, named: false)}" : $"{who}: its picture {Missing(path)}", e, person);
        }

        private static string Missing(string path, bool named = true)
        {
            var file = named ? " " + NameChecks.Quoted(Path.GetFileName(path)) : "";
            return File.Exists(path) ? $"{file} does not open as a picture".TrimStart() : $"{file} is not there".TrimStart();
        }

        // ---- each person ------------------------------------------------------------------------

        /// <summary>One person in a copy of the design as it was, never in the copy the person before them is in.</summary>
        private ExportPerson Person(int number, List<ExportSize> sizes)
        {
            var entry = _people[number - 1];
            var filled = _design.Clone(newId: false);
            var own = new[] { entry };
            LowerThirdsConfig.Fill(filled, entry);
            var photo = LowerThirdsConfig.PhotoElement(filled);
            if (photo is not null && entry.Photo.Length > 0) photo.Path = OnDisk(entry.Photo);
            if (photo is { Enabled: true }) Photograph(photo, entry, number);

            // the layouts the sizes asked for are drawn in, and no other: a name too long for the tall one stops no set of wide pictures
            var layouts = sizes.GroupBy(size => LowerThirdLayouts.On(filled, size.Width, size.Height)).ToList();
            foreach (var e in filled.Elements)
            {
                if (!e.Enabled) continue;
                Worded(filled, e, layouts, own, number);
                foreach (var size in sizes) Edge(filled, e, size, number);
            }
            Pixels(filled, number);
            return new ExportPerson(number, entry.Name, entry.Role, entry.Company, filled, entry.SheetId);
        }

        /// <summary>What is wrong with an element's words in the layouts asked for. What is wrong in every one, or in the main one alone, is said as the desk says it; what is wrong in one of them names the sizes drawn in it.</summary>
        private void Worded(LowerThirdDesign filled, LowerThirdElement e, List<IGrouping<LowerThirdLayout?, ExportSize>> layouts, LowerThirdEntry[] own, int number)
        {
            if (_probes.Text is not { } probe) return;
            var said = layouts.Select(sizes => (Sizes: sizes, Words: NameChecks.OfElement(filled, e, _brand, probe, own, sizes.Key))).ToList();
            var unnamed = said.TrueForAll(s => s.Words == said[0].Words) && (said.Count != 1 || said[0].Sizes.Key is null);
            foreach (var (sizes, words) in said)
            {
                if (words.Length > 0) Refuse(ExportMatter.Words, $"{Who(number)}, {Called(e)}: {(unnamed ? "" : $"at {string.Join(", ", sizes)}: ")}{words}", e, number);
            }
        }

        /// <summary>A person with no photo keeps the design's picture. When that is somebody else's face it is the wrong face.</summary>
        private void Photograph(LowerThirdElement e, LowerThirdEntry entry, int number)
        {
            if (entry.Photo.Length > 0 || e.Path.Length == 0)
            {
                Picture(e, e.Path, number, photograph: entry.Photo.Length > 0);
                return;
            }
            _facesOfDesign ??= _people.Concat(_library).Where(p => p.Photo.Length > 0 && string.Equals(OnDisk(p.Photo), e.Path, StringComparison.OrdinalIgnoreCase)).ToList();
            // the show's own library may hold this person too, with the photo their sheet leaves out; a namesake in the same sheet is somebody else
            if (_facesOfDesign.Any(p => _people.Contains(p) || !string.Equals(p.Name.Trim(), entry.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                Refuse(ExportMatter.Photo, $"{Who(number)}, {Called(e)}: they have no photo, and the design holds somebody else's: give them one, or put the design's own picture back", e, number);
                return;
            }
            Picture(e, e.Path, number);
            Note(ExportMatter.Placeholder, $"{Who(number)}, {Called(e)}: they have no photo, so the design's own picture stays", "the design's own picture stands for whoever has no photo", e, number);
        }

        private void Edge(LowerThirdDesign filled, LowerThirdElement e, ExportSize size, int number)
        {
            if (size.Width < 1 || size.Height < 1) return;
            var edge = _probes.Edge(filled, e, _brand, size);
            if (edge.LettersPast.Length > 0) Refuse(ExportMatter.Edge, $"{Who(number)}, {Called(e)}: at {size} its letters run past the {edge.LettersPast} edge of the picture{(Lacked(size) is { } shape ? ": " + LayoutFinding.AddWords(shape) : "")}", e, number);
            else if (edge.BoxPast) Note(ExportMatter.Box, $"{Called(e)}: at {size} its box runs past the edge of the picture", $"at {size} its box runs past the edge of the picture", e);
        }

        /// <summary>What one person's pictures come to once they are opened: each file once.</summary>
        private void Pixels(LowerThirdDesign filled, int number)
        {
            var files = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in filled.Elements.Where(e => e.Enabled)) files.Add(PictureOf(e));
            var pixels = files.Where(f => f.Length > 0 && !PlaylistSequencer.IsVideoPath(f)).Sum(f => SizeOf(f)?.Pixels ?? 0);
            if (pixels > ExportLimits.PicturePixels)
            {
                Refuse(ExportMatter.Limit, $"{Who(number)}: the pictures of the title are {Count(pixels / 1_000_000)} megapixels together, and at most {Count(ExportLimits.PicturePixels / 1_000_000)} are opened at once", null, number);
            }
        }

        // ---- the disk, once a path ----------------------------------------------------------------

        /// <summary>The file a path means on this machine, absolute; "" for none.</summary>
        private string OnDisk(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            if (_paths.TryGetValue(path, out var known)) return known;
            string found;
            try
            {
                found = Path.GetFullPath(ShowFiles.ResolveExact(path));
            }
            catch (ArgumentException)
            {
                found = path;      // not a path at all: it is refused as a file that is not there
            }
            return _paths[path] = found;
        }

        private ExportSize? SizeOf(string path)
        {
            if (_pictures.TryGetValue(path, out var known)) return known;
            _marks[path] = FileMark.Of(path);                            // before it is opened: a change made meanwhile is one
            return _pictures[path] = File.Exists(path) ? _probes.Picture(path) : null;
        }

        // ---- the words ------------------------------------------------------------------------------

        private string Who(int number)
        {
            var (name, id) = (_people[number - 1].Name, _people[number - 1].SheetId);
            var starts = StringInfo.ParseCombiningCharacters(name);
            return $"{(starts.Length > QuotedPerson ? name[..starts[QuotedPerson]] + "…" : name)} ({ExportNames.PersonFolder(number, id)})";
        }

        private static string Called(LowerThirdElement e) => NameChecks.Quoted(e.Name.Trim().Length > 0 ? e.Name.Trim() : e.Kind.ToString());

        private static string Count(long n) => n.ToString(CultureInfo.InvariantCulture);

        private void Refuse(ExportMatter matter, string words, LowerThirdElement? e = null, int person = 0)
        {
            if (_said.Add(words)) _refusals.Add(new ExportFinding(matter, person, e?.Name ?? "", words));
        }

        private void Note(ExportMatter matter, string words, string listed, LowerThirdElement? e = null, int person = 0)
        {
            if (!_said.Add(words)) return;
            var place = e is null ? "" : $"element {Count(PlaceOf(e))}: ";
            _notes.Add(new ExportFinding(matter, person, e?.Name ?? "", words, place + listed));
        }

        private int PlaceOf(LowerThirdElement e)
        {
            for (var i = 0; i < _design.Elements.Count; i++)
            {
                if (_design.Elements[i].Id == e.Id) return i + 1;
            }
            return 0;
        }
    }
}
