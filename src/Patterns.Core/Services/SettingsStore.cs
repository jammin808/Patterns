using Patterns.Core.LowerThirds;
using Patterns.Core.Model;

namespace Patterns.Core.Services;

/// <summary>
/// Portable persistence: everything lives beside the executable. Writes are atomic
/// (temp file + rename) with a .bak generation; a corrupt file is quarantined and can
/// never prevent startup.
/// </summary>
public sealed class SettingsStore
{
    public string BaseDirectory { get; }
    public string SettingsPath { get; }
    public string PresetsDirectory { get; }
    public string BrandKitsDirectory { get; }

    /// <summary>Lower-third designs saved as files of their own, so a creation travels between shows and machines.</summary>
    public string LowerThirdsDirectory { get; }

    /// <summary>Earlier versions of the show file, kept beside it (see <see cref="ListBackups"/>).</summary>
    public string BackupsDirectory { get; }

    /// <summary>media/ — pictures and short clips the show carries rather than points at.</summary>
    public string MediaDirectory { get; }

    /// <summary>How many earlier versions are kept; the oldest go as new ones come.</summary>
    public const int BackupsKept = 20;

    /// <summary>
    /// The least time between two kept versions: the autosave writes seconds after every edit, and a
    /// version per keystroke would push the useful ones out within a minute. Tests set it to zero.
    /// </summary>
    public TimeSpan BackupSpacing { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The folder every store made without one uses, when a launch named it (<c>--home</c>): the
    /// standby twin a main runs on this machine lives in its own folder beside the main's, with its
    /// own settings, logs and backups. Null, the folder is the portable one beside the exe.
    /// </summary>
    public static string? HomeOverride { get; set; }

    public SettingsStore(string? baseDirectory = null)
    {
        BaseDirectory = baseDirectory ?? HomeOverride ?? ResolvePortableDirectory();
        SettingsPath = Path.Combine(BaseDirectory, "patterns.settings.json");
        PresetsDirectory = Path.Combine(BaseDirectory, "presets");
        BrandKitsDirectory = Path.Combine(BaseDirectory, "brandkits");
        LowerThirdsDirectory = Path.Combine(BaseDirectory, "lowerthirds");
        BackupsDirectory = Path.Combine(BaseDirectory, "backups");
        MediaDirectory = Path.Combine(BaseDirectory, "media");
        // The show's own files are found by the renderers, which have no store: one place says where.
        ShowFiles.MediaDirectory = MediaDirectory;
    }

    public static string ResolvePortableDirectory()
    {
        // Environment.ProcessPath is the real exe location even for single-file publishes.
        var dir = Path.GetDirectoryName(Environment.ProcessPath);
        if (string.IsNullOrEmpty(dir)) dir = AppContext.BaseDirectory;

        // If the app sits somewhere read-only (e.g. Program Files), fall back to LocalAppData
        // so saving still works; the portable case (USB stick, desktop folder) stays beside the exe.
        try
        {
            var probe = Path.Combine(dir, $".write-probe-{Environment.ProcessId}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return dir;
        }
        catch
        {
            var fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Patterns");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public ShowState Load() => LoadFrom(SettingsPath) ?? Fresh();

    /// <summary>A new show: current schema, both cue lists present, the playlist with its first part — as a loaded show has them.</summary>
    public static ShowState Fresh()
    {
        var state = new ShowState { SchemaVersion = ShowState.CurrentSchemaVersion };
        CueStacks.Caller(state);
        CueStacks.Clicker(state);
        // A loaded show is normalised on the way in; a new one got its first part lazily, on the
        // first poll — so the show's first publish differed from its second for no reason.
        PlaylistSequencer.Normalize(state.Pattern.Media.Playlist);
        return state;
    }

    /// <summary>
    /// True when the last load upgraded an older file. Ids minted during that upgrade (looks,
    /// stingers) only become stable once the file is written back — the app saves once.
    /// </summary>
    public bool LastLoadMigrated { get; private set; }

    /// <summary>
    /// Round 79: the schema version of a file written by a newer build than this one, 0 when the last load was this
    /// build's own or older. Such a file is run as read — never stamped down to this build's version, never saved over:
    /// the newer build's sections would be lost and the file could not go back to the desk that wrote it.
    /// </summary>
    public int NewerSchema { get; private set; }

    /// <summary>Round 76: what the last load changed that the operator should hear about — a credential-bearing control row removed, in words that never repeat the row.</summary>
    public IReadOnlyList<string> LastMigrationNotes { get; private set; } = Array.Empty<string>();

    public ShowState? LoadFrom(string path)
    {
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            ShowState? state;
            try
            {
                if (!File.Exists(candidate)) continue;
                state = JsonUtil.Deserialize<ShowState>(File.ReadAllText(candidate));
            }
            catch (Exception ex)
            {
                Log.Warn($"Settings file '{candidate}' unreadable — quarantining.", ex);
                Quarantine(candidate);
                continue;
            }
            if (state is null) continue;

            // The file read: it is the show now, whatever the upgrade makes of it. A migration that
            // throws on one odd row used to quarantine the whole file and boot the save before it —
            // the operator's latest edits gone for a hand-typed entry. It is logged and the show
            // keeps its old schema number, so the upgrade is tried again at the next start.
            LastLoadMigrated = state.SchemaVersion < ShowState.CurrentSchemaVersion;
            LastMigrationNotes = Array.Empty<string>();
            NewerSchema = state.SchemaVersion > ShowState.CurrentSchemaVersion ? state.SchemaVersion : 0;
            if (NewerSchema > 0)
            {
                // Round 79: a file from a newer build. The upgrade would stamp it down to this version and a save
                // would drop what this build does not know; it runs as read, and the desk says so and holds its saves.
                Log.Warn($"Settings file '{candidate}' was written by a newer build (schema {state.SchemaVersion}, this build reads {ShowState.CurrentSchemaVersion}) — running it as read; autosave is off so the newer file is never written over.");
            }
            else
            {
                try
                {
                    LastMigrationNotes = Migrate(state);
                }
                catch (Exception ex)
                {
                    LastLoadMigrated = false;
                    Log.Error($"Settings file '{candidate}' loaded but its upgrade failed — running it as read.", ex);
                }
            }
            if (state.Name.Length == 0) state.Name = ShowNameFor(path);
            return state;
        }
        return null;
    }

    /// <summary>Upgrades files written by older builds in place.</summary>
    /// <summary>The upgrade, in place; the notes the operator should hear (round 76) — empty in the ordinary case.</summary>
    public static IReadOnlyList<string> Migrate(ShowState state)
    {
        if (state.SchemaVersion < 2)
        {
            // v0/v1 wrote Mute=true as a silent default (the "no audio" field report) —
            // reset it to the new sound-on default; a deliberate mute is one click away.
            state.Pattern.Media.Mute = false;
            foreach (var a in state.Independent)
            {
                a.Pattern.Media.Mute = false;
            }
        }

        // v3: playlists gained sections — flat item/folder lists become the first section.
        PlaylistSequencer.Normalize(state.Pattern.Media.Playlist);
        foreach (var a in state.Independent)
        {
            PlaylistSequencer.Normalize(a.Pattern.Media.Playlist);
        }

        // v4: looks and stingers carry stable ids (minted by their initialisers when a file
        // lacks them; a blank one from a hand-edited file is minted here) and the show has a
        // name. The app writes an upgraded file back once so the minted ids stick.
        foreach (var look in state.LooksAndCues.Looks)
        {
            if (string.IsNullOrWhiteSpace(look.Id)) look.Id = Guid.NewGuid().ToString("N");
        }
        foreach (var stinger in state.Stingers.Items)
        {
            if (string.IsNullOrWhiteSpace(stinger.Id)) stinger.Id = Guid.NewGuid().ToString("N");
        }

        // v10: the badge's line, the maker's own words, changed in the source. Every property is
        // written to the file, so a show saved by an older build carries the old words and would
        // keep them for ever — the change would be real everywhere except where an operator looks.
        // A line still exactly the old default was never typed over, so it follows.
        //
        // Version-gated, and that gate is the whole point rather than tidiness: ungated, this runs
        // on every load, so an operator who liked the old words and typed them back in would have
        // them taken away again at the next start, silently, for ever. One upgrade, once.
        //
        // Saved looks keep the words they were saved with. A look is a picture of a moment and the
        // badge travels with looks on purpose; rewriting the payloads would change every look's
        // fingerprint to fix a wording.
        if (state.SchemaVersion < 10 && state.Overlays.Badge.Line == BadgeOverlay.LegacyLine)
        {
            state.Overlays.Badge.Line = BadgeOverlay.DefaultLine;
        }

        // v11: the badge's default place and size changed (round 73) — centred just above the
        // lower thirds' band and a size up, where it opened in the middle of the band at 9 %. The
        // same shape as v10: a badge still exactly at the old defaults, on the anchor they were
        // written for, was never placed by hand and follows; one dragged, nudged or resized
        // anywhere else is the operator's and stays. Gated on the version for the v10 reason.
        if (state.SchemaVersion < 11
            && state.Overlays.Badge.Anchor == Anchor9.BottomCenter
            && state.Overlays.Badge.HeightPct == BadgeOverlay.LegacyHeightPct
            && state.Overlays.Badge.OffsetXPct == 0
            && state.Overlays.Badge.OffsetYPct == BadgeOverlay.LegacyOffsetYPct)
        {
            state.Overlays.Badge.HeightPct = BadgeOverlay.DefaultHeightPct;
            state.Overlays.Badge.OffsetYPct = BadgeOverlay.DefaultOffsetYPct;
        }

        // v12: a design keeps its own picture beside the photograph that covers it. An older file has only what was
        // shown: a photograph of somebody in the list, in the place of the photographs, is taken for one that covers a
        // picture nobody knows any more. Gated: such a photograph that is chosen for the design's own since is its own. An
        // upgrade that broke off below is asked again, and what a design knows by then stays.
        if (state.SchemaVersion < 12)
        {
            foreach (var design in state.LowerThirds.Designs)
            {
                if (LowerThirdsConfig.PhotoElement(design) is { Covered: null } photo && state.LowerThirds.IsAPhotograph(photo.Path)) photo.Covered = new CoveredPicture(photo.Path, "");
            }
        }

        // Break music: hand-edited or hand-copied entries get an id and a canonical URI, like
        // stingers. Unconditional and idempotent — no schema step, because there is nothing to
        // convert: a file written before break music existed simply has no block and defaults off.
        foreach (var item in state.Spotify.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) item.Id = Guid.NewGuid().ToString("N");
            if (SpotifyUri.TryParse(item.Uri, out var r)) item.Uri = r.Uri; // a pasted link becomes the URI form
        }

        // v5: the presenter click-through becomes the clicker list — one Apply Look cue per
        // step — and the show always holds the caller's stack beside it.
        if (state.SchemaVersion < 5 || state.Presenter.Steps.Count > 0)
        {
            CueStacks.MigratePresenter(state);
        }
        CueStacks.Caller(state);
        CueStacks.Clicker(state);

        // v6: the stinger library splits into VOG (today's behaviour — over the show, the music
        // ducks, the content carries on) and Stinger (a transition hit with an after-policy).
        // Everything an older file holds behaved as a VOG, so that is what it becomes, written
        // explicitly so a hand-edited or half-written file lands somewhere defined rather than on
        // a property initialiser.
        if (state.SchemaVersion < 6)
        {
            foreach (var item in state.Stingers.Items)
            {
                item.Kind = StingerKind.Vog;
                item.After = StingerAfter.Return;
                item.AfterTarget = "";
                item.MusicReturns = true;
            }
        }

        // v7: the media library's entries carry an id, a kind and a date (the Library page's
        // sections, search and thumbnails key on them). Derived from the path and minted where
        // missing, idempotent, so a hand-edited file lands somewhere defined; the app writes an
        // upgraded file back once so the minted ids stick.
        foreach (var media in state.MediaLibrary)
        {
            if (string.IsNullOrWhiteSpace(media.Id)) media.Id = Guid.NewGuid().ToString("N");
            if (media.Kind == LibraryMediaKind.Unknown) media.Kind = MediaLibraryEntry.KindOf(media.Path, media.IsVideo);
            if (media.AddedUtc == default) media.AddedUtc = DateTime.UtcNow;
        }

        // Every NDI sender owns a virtual screen (and the stream, while set to its own): brought
        // in step on every load, idempotently — an older show's senders get theirs, mirroring
        // exactly what they mirrored before.
        VirtualScreens.Sync(state);

        // v9: a monitor wall belonged to one screen's pattern, which meant it could not be the
        // show's picture and a wall, and two screens showing "the same" wall were two
        // configurations that drifted. The tiles become a wall the show holds and the pattern
        // points at it. Idempotent; a pattern with no tiles of its own was drawing the automatic
        // wall and still is.
        Multiviews.Migrate(state);

        // v8: the audio track became the audio playlist — the one file an older show named is
        // the list's first row, and every row carries an id.
        AudioPlaylist.Migrate(state.AudioPlayer);

        // Round 76: a control row that carries the admin passcode in clear goes, and the operator is
        // told — every load, not once per schema, because the rule is the show's policy (MIDI learn
        // refuses such a line since round 75) and a row typed back in is refused the same way.
        var notes = SecretRows.Scrub(state);

        state.SchemaVersion = ShowState.CurrentSchemaVersion;
        return notes;
    }

    /// <summary>"awards-2026.patshow.json" → "awards-2026"; the settings file itself has no name.</summary>
    public static string ShowNameFor(string path)
    {
        // Show files travel between machines: split on both separators, whatever the host uses.
        var cut = path.AsSpan().LastIndexOfAny(Separators.Path);
        var file = cut >= 0 ? path[(cut + 1)..] : path;
        if (string.Equals(file, "patterns.settings.json", StringComparison.OrdinalIgnoreCase)) return "";
        var name = Path.GetFileNameWithoutExtension(file);
        if (name.EndsWith(".patshow", StringComparison.OrdinalIgnoreCase)) name = name[..^".patshow".Length];
        return name;
    }

    public void Save(ShowState state) => SaveTo(SettingsPath, state);

    public void SaveTo(string path, ShowState state) => SaveJsonTo(path, JsonUtil.Serialize(state));

    /// <summary>
    /// Writes a show already serialised — the desk serialises on its own thread, where the model
    /// is consistent, and hands the bytes to a worker for the disk. The settings file and its
    /// backups are written under one gate, so a background write and a restart's own save (or
    /// the Machine page reading the versions) never cross on the disk.
    /// </summary>
    public void SaveJsonTo(string path, string json)
    {
        if (string.Equals(path, SettingsPath, StringComparison.OrdinalIgnoreCase))
        {
            lock (_settingsGate)
            {
                KeepBackup(json);
                WriteAtomic(path, json);
            }
            return;
        }
        WriteAtomic(path, json);
    }

    private readonly object _settingsGate = new();

    private const string BackupPrefix = "patterns.settings.";
    private const string BackupStamp = "yyyyMMdd-HHmmss-fff";

    /// <summary>
    /// Before the show file is overwritten with something different, the file as it was goes to
    /// backups/ under its time — unless a version younger than <see cref="BackupSpacing"/> is
    /// there already — and the oldest beyond <see cref="BackupsKept"/> go. Never throws: a
    /// backup that fails must not stop the save. (The save itself keeps the previous file as
    /// .bak as well: the very last version, whatever the spacing.)
    /// </summary>
    private void KeepBackup(string newJson)
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            if (File.ReadAllText(SettingsPath) == newJson) return;
            var kept = ListBackupsLocked();
            #pragma warning disable S6561 // backup stamps are wall-clock file names by design; a clock step only spaces two backups differently
            if (kept.Count > 0 && DateTime.Now - kept[0].When < BackupSpacing) return;
            #pragma warning restore S6561
            Directory.CreateDirectory(BackupsDirectory);
            var stamp = DateTime.Now.ToString(BackupStamp, System.Globalization.CultureInfo.InvariantCulture);
            var target = Path.Combine(BackupsDirectory, $"{BackupPrefix}{stamp}.json");
            for (var n = 2; File.Exists(target); n++)
            {
                target = Path.Combine(BackupsDirectory, $"{BackupPrefix}{stamp}-{n}.json");   // two in one millisecond: the second keeps its own file
            }
            File.Copy(SettingsPath, target, overwrite: false);
            foreach (var stale in ListBackupsLocked().Skip(BackupsKept)) File.Delete(stale.Path);
        }
        catch (Exception ex)
        {
            Log.Warn("Show backup failed.", ex);
        }
    }

    /// <summary>The kept versions of the show file, newest first: when each was the show, and where it is.</summary>
    public IReadOnlyList<(DateTime When, string Path)> ListBackups()
    {
        lock (_settingsGate)
        {
            return ListBackupsLocked();
        }
    }

    private IReadOnlyList<(DateTime When, string Path)> ListBackupsLocked()
    {
        try
        {
            if (!Directory.Exists(BackupsDirectory)) return Array.Empty<(DateTime, string)>();
            var list = new List<(DateTime When, int Seq, string Path)>();
            foreach (var f in Directory.GetFiles(BackupsDirectory, BackupPrefix + "*.json"))
            {
                var rest = Path.GetFileNameWithoutExtension(f)[BackupPrefix.Length..];
                var stamp = rest.Length > BackupStamp.Length ? rest[..BackupStamp.Length] : rest;
                var seq = rest.Length > BackupStamp.Length + 1 && int.TryParse(rest[(BackupStamp.Length + 1)..], out var k) ? k : 1;
                var when = DateTime.TryParseExact(stamp, BackupStamp, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var t) ? t : File.GetLastWriteTime(f);
                list.Add((when, seq, f));
            }
            return list.OrderByDescending(x => x.When).ThenByDescending(x => x.Seq).Select(x => (x.When, x.Path)).ToList();
        }
        catch (Exception ex)
        {
            Log.Warn("Could not list show backups.", ex);
            return Array.Empty<(DateTime, string)>();
        }
    }

    /// <summary>The previous save of the show file (.bak), when there is one — the version before the last write.</summary>
    public string? PreviousSavePath
    {
        get
        {
            var bak = SettingsPath + ".bak";
            return File.Exists(bak) ? bak : null;
        }
    }

    public static void WriteAtomic(string path, string content) => AtomicFile.WriteAllTextKeepingBackup(path, content);

    private static void Quarantine(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Move(path, $"{path}.corrupt-{DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}", overwrite: true);
            }
        }
        catch
        {
            // Even quarantine failing must not stop startup.
        }
    }

    // ---- Pattern presets ----------------------------------------------------

    private IReadOnlyList<(string Name, string Path)>? _presets;
    private long _presetsReadAt;

    /// <summary>How long a listing of the presets folder is trusted: a file copied in by hand still appears within this.</summary>
    public static readonly TimeSpan PresetsListingHold = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The presets folder, read at most every <see cref="PresetsListingHold"/> and at once after
    /// this store writes or removes one. The desk's tally asked for the list every second and after
    /// every action, on the UI thread — a directory read a second, on a USB stick or a share.
    /// </summary>
    public IReadOnlyList<(string Name, string Path)> ListPresets()
    {
        var now = Environment.TickCount64;
        if (_presets is { } cached && now - _presetsReadAt < PresetsListingHold.TotalMilliseconds) return cached;
        try
        {
            _presets = !Directory.Exists(PresetsDirectory)
                ? Array.Empty<(string, string)>()
                : Directory.EnumerateFiles(PresetsDirectory, "*.json")
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .Select(p => (Path.GetFileNameWithoutExtension(p), p))
                    .ToList();
        }
        catch (Exception ex)
        {
            Log.Warn("Could not list presets.", ex);
            _presets = Array.Empty<(string, string)>();
        }
        _presetsReadAt = now;
        return _presets;
    }

    /// <summary>The next listing reads the folder again — after a write, or a test that put a file there by hand.</summary>
    public void ForgetPresetListing() => _presets = null;

    public void SavePreset(string name, PatternConfig pattern)
    {
        var safe = Sanitize(name);
        WriteAtomic(Path.Combine(PresetsDirectory, safe + ".json"), JsonUtil.Serialize(pattern));
        ForgetPresetListing();
    }

    public PatternConfig? LoadPreset(string path)
    {
        try { return JsonUtil.Deserialize<PatternConfig>(File.ReadAllText(path)); }
        catch (Exception ex)
        {
            Log.Warn($"Preset '{path}' unreadable.", ex);
            return null;
        }
    }

    /// <summary>
    /// A preset by the name an operator typed, or null.
    ///
    /// The one resolver, because a preset is now named by four things that must agree — the chips on
    /// the Pattern page and the Show panel, a cue action, the wire's PRESET verb and the checks —
    /// and four code paths that each did their own matching is exactly how the looks resolver came
    /// to exist. Case-blind, and a name whose file has been renamed by hand still matches on the
    /// file's own name.
    /// </summary>
    public PatternConfig? FindPreset(string? name)
    {
        var wanted = (name ?? "").Trim();
        if (wanted.Length == 0) return null;
        foreach (var (found, path) in ListPresets())
        {
            if (string.Equals(found, wanted, StringComparison.OrdinalIgnoreCase)) return LoadPreset(path);
        }
        return null;
    }

    /// <summary>Every preset's name, in the order the pickers offer them.</summary>
    public IReadOnlyList<string> PresetNames() => ListPresets().Select(p => p.Name).ToList();

    /// <summary>Forgets a preset. The file is the preset, so removing the file is removing it.</summary>
    public bool DeletePreset(string name)
    {
        var wanted = (name ?? "").Trim();
        if (wanted.Length == 0) return false;
        foreach (var (found, path) in ListPresets())
        {
            if (!string.Equals(found, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                File.Delete(path);
                ForgetPresetListing();
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn($"Preset '{wanted}' could not be removed.", ex);
                return false;
            }
        }
        return false;
    }

    // ---- Brand kits ---------------------------------------------------------

    public IReadOnlyList<(string Name, string Path)> ListBrandKits()
    {
        try
        {
            if (!Directory.Exists(BrandKitsDirectory)) return Array.Empty<(string, string)>();
            return Directory.EnumerateFiles(BrandKitsDirectory, "*.json")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p => (Path.GetFileNameWithoutExtension(p), p))
                .ToList();
        }
        catch
        {
            return Array.Empty<(string, string)>();
        }
    }

    public void SaveBrandKit(string name, BrandKit kit)
        => WriteAtomic(Path.Combine(BrandKitsDirectory, Sanitize(name) + ".json"), JsonUtil.Serialize(kit));

    public BrandKit? LoadBrandKit(string path)
    {
        try { return JsonUtil.Deserialize<BrandKit>(File.ReadAllText(path)); }
        catch { return null; }
    }

    // ---- Lower thirds -------------------------------------------------------

    public IReadOnlyList<(string Name, string Path)> ListLowerThirds()
    {
        try
        {
            if (!Directory.Exists(LowerThirdsDirectory)) return Array.Empty<(string, string)>();
            return Directory.EnumerateFiles(LowerThirdsDirectory, "*.json")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p => (Path.GetFileNameWithoutExtension(p), p))
                .ToList();
        }
        catch
        {
            return Array.Empty<(string, string)>();
        }
    }

    /// <summary>Writes a design as its own file (the name is the file name); returns the path.</summary>
    public string SaveLowerThird(string name, LowerThirds.LowerThirdDesign design)
    {
        var path = Path.Combine(LowerThirdsDirectory, Sanitize(name) + ".json");
        var file = design.Clone(newId: false);
        file.Origin = null;                                       // a design in a file is of no release, as any copy is
        WriteAtomic(path, JsonUtil.Serialize(file));
        return path;
    }

    public LowerThirds.LowerThirdDesign? LoadLowerThird(string path)
    {
        try { return JsonUtil.Deserialize<LowerThirds.LowerThirdDesign>(File.ReadAllText(path)); }
        catch (Exception ex)
        {
            Log.Warn($"Lower third '{path}' unreadable.", ex);
            return null;
        }
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var safe = new string(chars);
        return string.IsNullOrWhiteSpace(safe) ? "preset" : safe;
    }
}
