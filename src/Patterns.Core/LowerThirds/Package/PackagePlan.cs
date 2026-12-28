using System.Globalization;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Core.LowerThirds.Package;

/// <summary>What a package is asked for: a set that is made, and the show whose title and people it is of. How it plays and who is in it is asked of the set and of nobody else.</summary>
public sealed record PackageRequest
{
    /// <summary>The set's own folder.</summary>
    public required string Set { get; init; }

    public required LowerThirdDesign Design { get; init; }
    public int DesignPlace { get; init; } = 1;
    public required BrandKit Brand { get; init; }

    /// <summary>The list the set was made of, whole and in its own order.</summary>
    public required IReadOnlyList<LowerThirdEntry> People { get; init; }

    /// <summary>The show's own library when <see cref="People"/> is another sheet.</summary>
    public IReadOnlyList<LowerThirdEntry> Library { get; init; } = Array.Empty<LowerThirdEntry>();

    /// <summary>The folder the package's own folder is made in.</summary>
    public required string Folder { get; init; }

    /// <summary>Null is the next after the highest that is there.</summary>
    public int? Release { get; init; }

    /// <summary>The same request with copies of its own of everything somebody can edit.</summary>
    public PackageRequest Copy() => this with
    {
        Design = Design.Clone(newId: false),
        Brand = JsonUtil.Clone(Brand),
        People = People.Select(p => p.Clone()).ToList(),
        Library = Library.Select(p => p.Clone()).ToList(),
    };
}

/// <summary>What the plan of a package has to ask of a drawing side.</summary>
/// <param name="Plan">The export of a request as it would be made now, with nothing drawn and no place looked at.</param>
/// <param name="SizeOf">The size of the picture in a file; null for one that does not open.</param>
/// <param name="Fonts">The faces the words of the last <paramref name="Plan"/> are set in.</param>
public sealed record PackageProbes(Func<ExportRequest, ExportPlan> Plan, Func<string, ExportSize?> SizeOf, Func<IReadOnlyList<PackageFont>> Fonts);

/// <summary>
/// A package as it will be made, decided whole before a file is copied. The set is held to the show as the show is now, by the parts its own
/// marker keeps of what it was made of: pictures and a live title that are not the same title are never handed on together.
/// </summary>
public sealed record PackagePlan
{
    /// <summary>What a page of the contact sheet may come to, for the room on the disk.</summary>
    private const long PageBytes = 6_000_000;

    /// <summary>The lines of what differs that one refusal says.</summary>
    private const int Lines = 4;

    private PackagePlan(string set, string folder)
    {
        Set = set;
        SetName = ExportNames.Safe(Path.GetFileName(set));
        Folder = folder;
    }

    /// <summary>The set's folder, absolute.</summary>
    public string Set { get; }

    public string SetName { get; }

    /// <summary>The folder the package is made in, absolute.</summary>
    public string Folder { get; }

    public int Release { get; private init; }

    public string Name => PackagePlace.NameOf(SetName, Release);

    /// <summary>The package's own folder, absolute.</summary>
    public string Place => Path.Combine(Folder, Name);

    /// <summary>The title of the show as it would be exported now, which is what the set is; null when the set could not be read.</summary>
    public ExportPlan? Title { get; private init; }

    public PackageMedia? Media { get; private init; }
    public PackageTitles? Titles { get; private init; }

    /// <summary>The set's words for whoever is held back from the contact sheet.</summary>
    public IReadOnlySet<string> HeldBack { get; private init; } = new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlyList<PackageFont> Fonts { get; private init; } = [];

    /// <summary>Every file the manifest will list, by its path.</summary>
    public IReadOnlyList<string> Files { get; private init; } = [];

    /// <summary>About what they come to.</summary>
    public long Bytes { get; private init; }

    /// <summary>What stops the package.</summary>
    public IReadOnlyList<ExportFinding> Refusals { get; private init; } = [];

    /// <summary>What the operator reads and the package is made all the same. The manifest has the set's own notes, and none of these.</summary>
    public IReadOnlyList<ExportFinding> Notes { get; private init; } = [];

    public bool Ready => Refusals.Count == 0;

    /// <summary>The set's list as it was when the plan was made: every file that is copied is held to it, and the package has these very bytes.</summary>
    internal byte[] List { get; private init; } = [];

    internal ExportTold? Told { get; private init; }

    /// <summary>The plan of a request, with everything that can be known before a file is copied. What is wrong is in <see cref="Refusals"/>, all of it; a disk that does not answer is one of them.</summary>
    public static PackagePlan Of(PackageRequest request, PackageProbes probes, ExportDisk? disk = null)
    {
        PackagePlan? plan = null;
        try
        {
            plan = new PackagePlan(Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.Set)), Path.GetFullPath(request.Folder));
            return new Maker(plan, request, probes, disk ?? ExportDisk.Real).Make();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return plan! with { Refusals = [new ExportFinding(ExportMatter.Place, 0, "", ex.Message)] };
        }
    }

    /// <summary>What the manifest will say, once the files and the contact sheet are made.</summary>
    internal PackageManifest Manifest(PackageSheet sheet, IReadOnlyList<PackageFile> files)
        => new() { Called = SetName, Release = Release, Media = Media!, Sheet = sheet, Fonts = Fonts, Notes = Told!.Notes, Files = files };

    /// <summary>One plan being made.</summary>
    private sealed class Maker(PackagePlan plan, PackageRequest asked, PackageProbes probes, ExportDisk disk)
    {
        private readonly List<ExportFinding> _refusals = new();
        private readonly List<ExportFinding> _notes = new();

        public PackagePlan Make()
        {
            if (PackagePlace.Against(plan.Folder) is { } inside) Refuse(ExportMatter.Place, inside);
            var there = PackagePlace.Releases(plan.Folder, plan.SetName);
            var next = asked.Release ?? PackagePlace.Next(there);
            var release = next ?? PackageLimits.Releases;
            if (next is null) Refuse(ExportMatter.Place, PackagePlace.Last(there));
            else if (release is < 1 or > PackageLimits.Releases) Refuse(ExportMatter.Request, string.Create(CultureInfo.InvariantCulture, $"a release is a number from 1 to {PackageLimits.Releases}"));
            else if (PackagePlace.Taken(there, release) is { } taken) Refuse(ExportMatter.Place, taken);
            plan = plan with { Release = Math.Clamp(release, 1, PackageLimits.Releases) };

            if (List() is { } list && Asked(list.Told) is { } request) Titled(list.Bytes, list.Told, request);
            return plan with { Refusals = _refusals, Notes = _notes };
        }

        private void Refuse(ExportMatter matter, string words) => _refusals.Add(new ExportFinding(matter, 0, "", words));

        /// <summary>The set's own list, once; null, and refused, for a folder that is no whole set of this version.</summary>
        private (byte[] Bytes, ExportTold Told)? List()
        {
            if (ExportFolder.NotWhole(plan.Set) is { } first)
            {
                Refuse(ExportMatter.Place, $"'{Path.GetFileName(plan.Set)}' is no finished set of titles, or not only one: {first}");
                return null;
            }
            var bytes = File.ReadAllBytes(Path.Combine(plan.Set, ExportMarker.Name));
            if (ExportMarker.Told(bytes) is { } told) return (bytes, told);
            Refuse(ExportMatter.Place, $"'{plan.SetName}' was made by an older Patterns and does not say what it was made of: export it again first");
            return null;
        }

        /// <summary>The export that would make this set, as the set says it was asked for, of the show as it is now.</summary>
        private ExportRequest? Asked(ExportTold told)
        {
            var folders = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var n = 1; n <= asked.People.Count; n++) folders.TryAdd(ExportNames.PersonFolder(n, asked.People[n - 1].SheetId), n);
            var gone = told.People.Where(p => !folders.ContainsKey(p)).ToList();
            if (gone.Count > 0)
            {
                Refuse(ExportMatter.Id, $"nobody in the list is {Some(gone)} of the set: choose the list it was made of, or export it again first");
                return null;
            }
            var sizes = new List<ExportSize>();
            foreach (var words in told.Sizes)
            {
                if (ExportSize.TryParse(words, out var size)) sizes.Add(size);
            }
            if (!ExportRate.TryParse(told.Rate, out var rate, out _) || sizes.Count != told.Sizes.Count)
            {
                Refuse(ExportMatter.Request, "the set says a rate or a size no export of this Patterns has: export it again first");
                return null;
            }
            // a still says the instant it is of: the frame that falls on it, or none for the moment an export takes by itself
            var at = told.AtSeconds is { } seconds ? (long)Math.Round(seconds * rate.Num / rate.Den) : 0;
            return new ExportRequest
            {
                Design = asked.Design,
                DesignPlace = asked.DesignPlace,
                Brand = asked.Brand,
                People = asked.People,
                Library = asked.Library,
                Chosen = told.People.Select(p => folders[p]).ToList(),
                Sizes = sizes,
                Rate = rate,
                Still = told.Still,
                AtFrame = told.AtSeconds is { } s && at <= int.MaxValue && FrameClock.SecondsOf(at, rate).Equals(s) ? (int)at : null,
                HoldMs = told.HoldMs,
                Folder = Path.GetDirectoryName(plan.Set) ?? plan.Set,
                Name = Path.GetFileName(plan.Set),
            }.Copy();
        }

        private void Titled(byte[] list, ExportTold told, ExportRequest request)
        {
            var title = probes.Plan(request);
            _refusals.AddRange(title.Refusals);
            if (title.NamesSomebody) Refuse(ExportMatter.SetName, $"the name {NameChecks.Quoted(plan.SetName)} holds a person's name, and a package's goes wherever the package goes: export the set under another name first");
            foreach (var person in title.People.Where(p => p.Id is { } id && ExportNames.Holds(id, p.Name)))
            {
                _refusals.Add(new ExportFinding(ExportMatter.Id, person.Number, "", $"{person.Folder}: their id holds their name, and it is in the path of every file of theirs: give them another in the sheet, and export the set again"));
            }
            if (!title.Ready) return;
            Same(title, told);

            var titles = PackageTitles.Of(title, request, probes.SizeOf);
            _refusals.AddRange(titles.Refusals);
            _notes.AddRange(titles.Notes);
            // the set's order is that of its own list, whatever order the people stand in now
            // both are between two frames for a hold shorter than one: there is then none to name
            var hold = (told.FirstHold, told.FirstOut) is (null, null) ? null : new PackageHold(told.FirstHold, told.FirstOut);
            var media = new PackageMedia(told.Still, told.Still ? null : request.Rate, (int)Math.Min(told.Frames, int.MaxValue), hold, told.People.SelectMany(p => request.Sizes.Select(s => new PackageOutput(p, s))).ToList());
            var held = PackageSheets.HeldBack(title, request);
            var pages = PackageSheets.Pages(media, held).Count;
            var files = told.Record.Files.Keys.Append(ExportMarker.Name).Select(p => $"{PackageMedia.Folder}/{p}").Append(PackageManifest.TitlesFile).Append(PackageReadMe.Name)
                .Concat(Enumerable.Range(1, titles.SourcePictures.Count).Select(PackageTitles.PictureName)).Concat(Enumerable.Range(1, pages).Select(PackageSheets.PageOf)).ToList();
            plan = plan with
            {
                Title = title,
                Media = media,
                Titles = titles,
                HeldBack = held,
                Fonts = probes.Fonts(),
                Files = files,
                Bytes = told.Record.Files.Values.Sum() + list.Length + titles.PictureBytes + pages * PageBytes,
                List = list,
                Told = told,
            };
            Fits(pages);
        }

        /// <summary>The pictures and the show's title are one title: every part of what the set was made of but the program that made it, which made what it made.</summary>
        private void Same(ExportPlan title, ExportTold told)
        {
            var changes = ExportChanges.Of(title, told.Record);
            var why = changes.Make.SelectMany(c => c.Why).ToHashSet();
            var another = why.Remove(ExportReason.Maker);
            if (why.Count > 0)
            {
                Refuse(ExportMatter.Request, $"the pictures of '{plan.SetName}' and the title in the show are not the same any more: {Some(ExportList.Why(title, changes, names: false), "; ")}. "
                    + (another ? "Another version of Patterns may count a title in another way, so it need not be anything somebody did. " : "") + "Export it again first");
            }
            else if (another) _notes.Add(new ExportFinding(ExportMatter.Request, 0, "", "another version of Patterns, or another machine, made these pictures: they go as they are"));
        }

        /// <summary>What a reader of the package, the disk or Windows would refuse is refused before anything is copied.</summary>
        private void Fits(int pages)
        {
            var longest = plan.Files.Append(PackageManifest.Approval).MaxBy(p => p.Length)!;
            var length = Path.Combine(ExportFolder.Beside(plan.Folder, plan.Name, "part"), longest).Length;
            if (length > ExportNames.LongestPath)
            {
                Refuse(ExportMatter.Path, $"the longest path while the package is made would be {ExportWords.Count(length)} characters, and Windows opens {ExportWords.Count(ExportNames.LongestPath)}: choose a folder nearer the drive");
            }
            var sizes = plan.Told!.Record.Files.ToDictionary(f => $"{PackageMedia.Folder}/{f.Key}", f => f.Value, StringComparer.Ordinal);
            var away = plan.HeldBack.Count;
            var sheet = new PackageSheet(Enumerable.Range(1, pages).Select(PackageSheets.PageOf).ToList(), plan.Told.People.Count - away, away);
            // what is written is held to the rules it is read by, before there is any of it: the hashes are the only thing not known yet
            var nothing = PackageManifest.HashOf([]);
            if (plan.Manifest(sheet, plan.Files.Select(p => new PackageFile(p, sizes.GetValueOrDefault(p), nothing)).ToList()).Write().Refusal is { } refusal) Refuse(ExportMatter.Limit, $"no reader would take a package of this set: {refusal.Words}");
            if (disk.FreeBytes(plan.Folder) is { } free && free < ExportLimits.Room(plan.Bytes)) Refuse(ExportMatter.Disk, ExportPlan.NoRoom(plan.Bytes, free));
        }

        private static string Some(IReadOnlyList<string> all, string between = ", ")
            => string.Join(between, all.Take(Lines)) + (all.Count > Lines ? $"{between}and {ExportWords.Count(all.Count - Lines)} more" : "");
    }
}
