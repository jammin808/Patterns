using System.Globalization;
using Patterns.Core.Model;
using System.Text;

namespace Patterns.Core.Services;

// ---------------------------------------------------------------------------------------------
// The one-button super-check: every fact the App layer can gather about the machine and the
// show, turned into rows with a light, a grade of what level of show the hardware is good for,
// and one headline. Pure and unit tested; the App feeds it real numbers.
// ---------------------------------------------------------------------------------------------

/// <summary>A row's light: green is fine, amber wants a look, red needs fixing, grey is unknown or not in use.</summary>
public enum CheckLight
{
    Grey,
    Green,
    Amber,
    Red,
}

/// <summary>
/// One line of the report: where it sits, what it checked, the light, the value and a note. A row whose value or note
/// names people carries a brief too, the same in counts: what a reader off this machine is given in their place.
/// </summary>
public sealed record CheckRow(string Section, string Item, CheckLight Light, string Value, string Note = "", string Brief = "");

/// <summary>One display as the check sees it.</summary>
public sealed record CheckDisplay(string Label, int Width, int Height, double Scaling, bool Primary, bool Enabled, bool Planned, int RefreshHz = -1, string Missing = "");

/// <summary>What level of show the hardware is good for, from a points score; the live numbers still decide.</summary>
public sealed record ShowLevel(string Name, string Detail, int Score, IReadOnlyList<string> Reasons);

/// <summary>The finished report.</summary>
public sealed record CheckReport(DateTime GeneratedUtc, IReadOnlyList<CheckRow> Rows, ShowLevel Level, CheckLight Overall, string Headline);

/// <summary>Everything the App gathers for a check. -1, empty or null means unknown.</summary>
public sealed class CheckFacts
{
    public string AppVersion { get; init; } = "";
    public string Os { get; init; } = "";
    public string Machine { get; init; } = "";
    public string CpuName { get; init; } = "";
    public int CpuThreads { get; init; } = -1;
    public double RamTotalMB { get; init; } = -1;
    public double RamUsedPct { get; init; } = -1;
    public double DiskFreeGB { get; init; } = -1;
    public bool OnBattery { get; init; }
    public int BatteryPct { get; init; } = -1;
    public double UptimeSeconds { get; init; } = -1;
    public double CpuSystemPct { get; init; } = -1;
    public double CpuAppPct { get; init; } = -1;

    public IReadOnlyList<GpuAdapterInfo> Gpus { get; init; } = Array.Empty<GpuAdapterInfo>();
    public string ActiveGpu { get; init; } = "";
    public bool UsingBestGpu { get; init; } = true;
    public double VramUsedMB { get; init; } = -1;
    public double VramTotalMB { get; init; } = -1;
    public double GpuBusyPct { get; init; } = -1;

    /// <summary>Direct output: how many outputs ask, whether the swap chain is in force, and the summary line.</summary>
    public int DirectOutputsAsking { get; init; }
    public bool DirectOutputInForce { get; init; }
    public string DirectOutputSummary { get; init; } = "";

    public IReadOnlyList<CheckDisplay> Displays { get; init; } = Array.Empty<CheckDisplay>();
    /// <summary>Round 80: the master rate as the show runs it — the setting, the follow, the rate in force and the slowest display; null on a bare fact set (no row).</summary>
    public MasterRate? Master { get; init; }
    /// <summary>Round 65: each screen's signal truth — the contract against what Windows is observed to send.</summary>
    public IReadOnlyList<SignalReport> Signals { get; init; } = Array.Empty<SignalReport>();
    /// <summary>Round 65.9: whether the desk compared the rig against a commissioned one this round (false on a bare fact set: no RIG rows).</summary>
    public bool RigChecked { get; init; }
    /// <summary>The rig of the day against the commissioned one; null when none was saved.</summary>
    public RigDrift? RigDrift { get; init; }

    public bool OutputsLive { get; init; }
    public int OutputWindows { get; init; } = -1;
    public double OutputFps { get; init; } = -1;
    public double TargetFps { get; init; } = 60;
    public double WorstFrameMs { get; init; } = -1;
    public int SlowFrames { get; init; } = -1;
    public int Faults { get; init; } = -1;

    /// <summary>
    /// The desk's tick — the once-a-second poll on the UI thread: its average and worst over the
    /// last minute (ms; -1 unknown), the slowest area inside the worst, the ticks past a desk
    /// frame this session (-1 unknown) and the areas that threw and were carried past.
    /// </summary>
    public double DeskTickAverageMs { get; init; } = -1;
    public double DeskTickWorstMs { get; init; } = -1;
    public string DeskTickWorstArea { get; init; } = "";
    public int DeskSlowTicks { get; init; } = -1;
    public int DeskTickFaults { get; init; }

    /// <summary>The page switch over the last sixty (ms; -1 unknown): the worst with its words, the average, and the switches past a desk frame this session (-1 unknown).</summary>
    public double SwitchWorstMs { get; init; } = -1;
    public string SwitchWorstWords { get; init; } = "";
    public double SwitchAverageMs { get; init; } = -1;
    public int SlowSwitches { get; init; } = -1;

    /// <summary>The GO from the press to the first frame every output drew with it, over the last sixty GOs (ms; -1 unknown): the worst with its words, the average, and the GOs past fifty milliseconds this session (-1 unknown).</summary>
    public double GoWorstMs { get; init; } = -1;
    public string GoWorstWords { get; init; } = "";
    public double GoAverageMs { get; init; } = -1;
    public int SlowGos { get; init; } = -1;

    /// <summary>
    /// The engine's frame budget over the last minute (ms; -1 unknown): the worst frame, the stage
    /// that took it and the sink it was on, the average across the sinks, the frames past the slow
    /// line this session, and how many sinks reported.
    /// </summary>
    public double RenderWorstMs { get; init; } = -1;
    public string RenderWorstStage { get; init; } = "";
    public string RenderWorstSink { get; init; } = "";
    public double RenderAverageMs { get; init; } = -1;
    public long RenderSlowFrames { get; init; } = -1;
    public int RenderSinks { get; init; }

    /// <summary>Render faults in the last minute across the sinks, the longest run of faults in a row on any sink right now, and the last fault's words with its sink.</summary>
    public int RenderFaults { get; init; }
    public int RenderConsecutiveFaults { get; init; }
    public string RenderLastFault { get; init; } = "";

    /// <summary>The render clock's measured beat as the outputs hear it (-1 not measured) and the outputs it limits, in words (round 64).</summary>
    public double RenderClockHz { get; init; } = -1;
    public IReadOnlyList<string> ClockLimited { get; init; } = Array.Empty<string>();

    /// <summary>The oldest live picture (a camera, a feed) any sink drew in the last minute, from its arrival in the decoder to the end of the frame that drew it (ms; -1 none drawn): the IMAG number.</summary>
    public double LiveAgeWorstMs { get; init; } = -1;

    /// <summary>The side effects after an edit: passes so far, the worst pass (ms; -1 unknown) and the sections it followed, the passes past the slow line.</summary>
    public long SideEffectPasses { get; init; }
    public double SideEffectWorstMs { get; init; } = -1;
    public string SideEffectWorstSections { get; init; } = "";
    public long SlowSideEffectPasses { get; init; }

    /// <summary>Start-up: seconds from the process start to the last phase marked (-1 unknown), the phases in words, and whether the first frame has landed.</summary>
    public double StartupSeconds { get; init; } = -1;
    public string StartupPhases { get; init; } = "";
    public bool StartupComplete { get; init; }

    /// <summary>The effects' quality ladder: the mode, the level (0 full … 3) and the Machine page's words; "" when the engine has not reported.</summary>
    public Model.QualityMode QualityMode { get; init; }
    public int QualityLevel { get; init; }
    public string QualityWords { get; init; } = "";

    /// <summary>The memory ceilings' inputs: the app's working set (MB; -1 unknown), the pictures cached (-1 unknown), the decoders mounted (-1 unknown), the pool's cap, the frames held for fades.</summary>
    public double RamAppMB { get; init; } = -1;
    public int ImagesCached { get; init; } = -1;
    public int Decoders { get; init; } = -1;
    public int DecoderCap { get; init; } = 4;
    public int HeldFrames { get; init; }
    /// <summary>The ledger's numbers: the pictures' bytes, the frame pools' bytes and count (-1 / 0 unknown), the private bytes and the managed heap (MB; -1 unknown).</summary>
    public long PictureBytes { get; init; } = -1;
    public long FramePoolBytes { get; init; } = -1;
    public int FramePools { get; init; }
    public double PrivateMB { get; init; } = -1;
    public double ManagedMB { get; init; } = -1;

    /// <summary>
    /// The render fence's health: the pools disposed and waiting (and their bytes), the frames and
    /// pictures retiring behind the fence (bytes), the longest any of them has waited (ms; -1 none
    /// waiting), the sinks drawing now (-1 unknown), the frames that found every pooled buffer under
    /// a draw this session, the sinks whose frame is hung right now, the frames that hung this
    /// session (a count that should stay at nought) and the bytes those frames hold in quarantine.
    /// </summary>
    public int PoolsPendingFree { get; init; }
    public long RetiringPoolBytes { get; init; } = -1;
    public long RetiringFrameBytes { get; init; } = -1;
    public double FenceOldestMs { get; init; } = -1;
    public int FenceLiveSinks { get; init; } = -1;
    public int PoolStarved { get; init; }
    public int HungSinks { get; init; }
    public long HungFrames { get; init; }
    public long QuarantinedBytes { get; init; }
    /// <summary>Sinks refused a seat on the render fence — every seat held by an open frame — and drawing nothing until one frees (round 65).</summary>
    public IReadOnlyList<string> FenceRefused { get; init; } = Array.Empty<string>();

    /// <summary>The media memory against its budget (bytes; -1 unknown), the rung it stands at, live pools past their per-source target and decoders retiring.</summary>
    public long MediaBytes { get; init; } = -1;
    public long MediaBudgetBytes { get; init; } = -1;
    public MemoryPressure Pressure { get; init; }
    public int PoolsOverTarget { get; init; }
    public int RetiringDecoders { get; init; }
    public bool WatchdogEnabled { get; init; } = true;
    public int WatchdogRestarts { get; init; }
    /// <summary>Round 83: what the recovery store found wrong at boot, or "" — the record unreadable and its backup read, or no backup either.</summary>
    public string RecoveryProblem { get; init; } = "";

    /// <summary>The heartbeat beacon is going out (this is the main machine).</summary>
    public bool BeaconSending { get; init; }
    /// <summary>This machine listens for the main machine's beacon (this is the backup).</summary>
    public bool BeaconListening { get; init; }
    /// <summary>What the listener makes of it — <see cref="BeaconWatch.Describe"/>'s words.</summary>
    public string BeaconWatch { get; init; } = "";

    /// <summary>The twin link: off, main or standby.</summary>
    public TwinRole TwinRole { get; init; } = TwinRole.Off;
    /// <summary>Where the link stands.</summary>
    public TwinPhase TwinPhase { get; init; } = TwinPhase.Off;
    /// <summary>The link's line — <see cref="TwinWatch"/>'s words.</summary>
    public string TwinWords { get; init; } = "";
    /// <summary>Round 89: what a standby is without of the show's secrets — its own on a standby, each standby's on a main; "" when nothing is missing.</summary>
    public string TwinWithout { get; init; } = "";
    /// <summary>Round 89: the twin's port was wanted and is closed — a bind that is not an address, a port another program holds.</summary>
    public bool TwinPortClosed { get; init; }
    /// <summary>
    /// Show Bus 1.3 §12 on the twin: the granted windows a takeover would open — on a main, read against each standby's
    /// WINDOWS word; on a standby, against its own grants. <see cref="TwinWindowsReport.None"/> when there is nothing to say.
    /// </summary>
    public TwinWindowsReport TwinWindowsCheck { get; init; } = TwinWindowsReport.None;

    /// <summary>The show lock as it stands; null when the app did not report it (no row).</summary>
    public LockReport? ShowLock { get; init; }

    public bool NdiRuntime { get; init; }
    public int NdiSendersConfigured { get; init; }
    public int NdiSendersActive { get; init; }
    public IReadOnlyList<string> NdiSenderLines { get; init; } = Array.Empty<string>();

    public bool StreamActive { get; init; }
    public int StreamDestinations { get; init; }
    public string StreamStatus { get; init; } = "";

    public int AudioOutputDevices { get; init; } = -1;
    /// <summary>Round 71: the endpoint catalogue's line — how many outputs and inputs, when and why they were last read, whether Windows reports their changes.</summary>
    public string AudioEndpointWords { get; init; } = "";
    public string AudioStatus { get; init; } = "";
    public string ToneStatus { get; init; } = "";

    /// <summary>The outputs locked to the master clock (the show's setting).</summary>
    public bool SyncLock { get; init; } = true;

    /// <summary>One line per playing output: its clock against the master, the correction, the lag.</summary>
    public IReadOnlyList<string> SyncLines { get; init; } = Array.Empty<string>();

    /// <summary>The worst lag of any playing output, ms; -1 when nothing plays.</summary>
    public double SyncWorstLagMs { get; init; } = -1;

    public bool RemoteEnabled { get; init; }
    public string RemoteUrl { get; init; } = "";
    /// <summary>The address the control ports are bound to; "" is every interface.</summary>
    public string RemoteBind { get; init; } = "";
    /// <summary>Round 85: why the control ports are closed — the bind is not an address; "" when they are open or off.</summary>
    public string RemoteBindProblem { get; init; } = "";
    /// <summary>Round 85: why the audience listener is closed — its bind is not an address; "" when it is open or off.</summary>
    public string AudienceBindProblem { get; init; } = "";
    /// <summary>
    /// Why the control listeners are closed after their start threw — the listener, its port, the address it asked for and the
    /// socket's message, the words the desk's status says — or "" while they listen, are off or are closed on a bind that is not
    /// an address. The wire, the web remote and the audience listener close together; the desk asks again every few seconds.
    /// </summary>
    public string RemoteStartProblem { get; init; } = "";
    /// <summary>Whether a pairing token is set, so a remote must present it before a mutating verb runs.</summary>
    public bool RemoteToken { get; init; }
    /// <summary>Round 79: whether OSC is listening (remote control on, OSC in ticked) — the one control port that has no session to pair.</summary>
    public bool OscOpen { get; init; }
    public int OscPort { get; init; }
    /// <summary>How many addresses the Remote page's OSC ALLOW names (<see cref="OscGate.Read"/>) — on a paired desk the only machines besides this one OSC's verbs are taken from.</summary>
    public int OscAllowed { get; init; }
    /// <summary>The OSC ALLOW entries left out because none is one whole address — each a controller the operator meant to list and did not.</summary>
    public IReadOnlyList<string> OscLeftOut { get; init; } = Array.Empty<string>();
    /// <summary>Round 83: how many lines or requests made the desk fault behind the wire since start — each answered ERR, the first logged with its stack and then one a minute.</summary>
    public long WireFaults { get; init; }
    /// <summary>
    /// Round 91 (ADR-016): the reads the wire refused since start because their connection had not paired on a desk with a
    /// token — STATUS, EYE, CONTEXT and every read the allow-list does not name.
    /// </summary>
    public long WireReadsRefused { get; init; }
    /// <summary>Round 91: the last read refused unpaired, as its verb and the address it came from ("STATUS from 10.0.0.7"); "" with none.</summary>
    public string WireReadRefusedLast { get; init; } = "";
    /// <summary>
    /// Round 89: the machines the token set now arrived from in clear (<see cref="TokenClearSightings"/>) — the web remote
    /// over plain http, or plain AUTH on the wire; empty when none, or no token is set.
    /// </summary>
    public IReadOnlyList<ClearSighting> TokenSeenInClear { get; init; } = Array.Empty<ClearSighting>();

    /// <summary>
    /// Show Bus 1.3 §13.8.5: the wire's port, which tells TLS from plain by a connection's first byte; 0 leaves the "Wire TLS" row
    /// out (a facts set that names no wire).
    /// </summary>
    public int WirePort { get; init; }
    /// <summary>The certificate the wire serves to a TLS client ("sha256:…", the web remote's and the hello's); "" when there is none.</summary>
    public string WireTlsFingerprint { get; init; } = "";
    /// <summary>Why there is no certificate, when there is none.</summary>
    public string WireTlsProblem { get; init; } = "";
    /// <summary>Wire connections served TLS since start.</summary>
    public long WireOverTls { get; init; }
    /// <summary>Wire connections that opened with a line, served plain, since start.</summary>
    public long WirePlain { get; init; }
    /// <summary>Wire connections closed with nothing written since start: no first byte in time, a byte that opens neither, a TLS handshake not answered or not completed.</summary>
    public long WireUnanswered { get; init; }

    /// <summary>Show Bus 1.3 §13.5: the app keys this desk keeps (kids, bindings, scopes and marks; the facts never carry a key).</summary>
    public IReadOnlyList<AppKey> AppKeys { get; init; } = Array.Empty<AppKey>();
    /// <summary>How the kept keys are protected at rest ("sealed to this Windows user (DPAPI)", or the owner-only file elsewhere).</summary>
    public string AppKeysProtection { get; init; } = "";
    /// <summary>"" while the keys are kept as <see cref="AppKeysProtection"/> says; otherwise why they are not (the seal refused them: this run only).</summary>
    public string AppKeysProblem { get; init; } = "";

    /// <summary>
    /// The desk thread's stall distribution as the wire measured it: from each command's read to the desk's thread taking it (LP-1, the
    /// measurement a later round reads before it offers <c>stuck</c> or <c>expire</c>).
    /// </summary>
    public DeskStallFacts DeskStall { get; init; } = DeskStallFacts.None;

    /// <summary>Show Bus 1.3 §13.16.5: the acceptor's list — the app links this wire accepted that LINK verified, open or ended this minute.</summary>
    public IReadOnlyList<AppLinkRow> AppLinks { get; init; } = Array.Empty<AppLinkRow>();

    /// <summary>
    /// Show Bus 1.3 §13.16.4: the record of each PeerLink this desk holds as connector — its Stagewatch link — as the link published
    /// it when the facts were gathered; the "Show network links" row takes them and derives no link fact of its own.
    /// </summary>
    public IReadOnlyList<LinkRecord> ShowNetworkLinks { get; init; } = Array.Empty<LinkRecord>();

    /// <summary>
    /// The Eye's read of the show network (<see cref="EyeGraph.NetworkLine"/>, STATE's <c>eye.network</c>): the apps it knows, this
    /// desk's links by light with the worst named, what it leaves out; "" while it knows no other app and holds no link (no row).
    /// </summary>
    public string EyeNetwork { get; init; } = "";

    /// <summary>Show Bus 1.3 §6: the contexts other apps posted over a verified PeerLink and this desk keeps now — by kind, id, name, age and size, never their text.</summary>
    public IReadOnlyList<PostedContextFact> PostedContexts { get; init; } = Array.Empty<PostedContextFact>();

    /// <summary>Show Bus 1.3 §6: the CONTEXT POSTs refused in the minute now open, by reason.</summary>
    public IReadOnlyDictionary<string, int> PostRefusals { get; init; } = new Dictionary<string, int>();

    public bool VideoPlayback { get; init; }
    public string VideoNote { get; init; } = "";

    /// <summary>
    /// Round 89: every place the show names a private page address (<see cref="WebPassMigration.Places"/>) and what this
    /// machine's book of kept addresses makes of each; empty when the show names none (no row).
    /// </summary>
    public IReadOnlyList<PrivatePageFact> PrivatePages { get; init; } = Array.Empty<PrivatePageFact>();

    /// <summary>Round 89: why nothing can be kept on this machine (the book's file unreadable or of another version); "" when it can.</summary>
    public string PassBookProblem { get; init; } = "";

    /// <summary>The desk's last read of the names its lower thirds show; null while there is none, and on a build that cannot tell (no row).</summary>
    public LowerThirds.NameReport? Names { get; init; }

    /// <summary>Whether that read is of the show as it stands: one overtaken by an edit, or one that failed, is never the show's green.</summary>
    public LowerThirds.NameStanding NamesStanding { get; init; }

    /// <summary>How the lower thirds sit on the outputs that are on; null on a build that cannot tell (no row).</summary>
    public LowerThirds.LayoutReport? Layouts { get; init; }

    public IReadOnlyList<HealthSuggestion> Advice { get; init; } = Array.Empty<HealthSuggestion>();
}

/// <summary>
/// Round 89: one place the show names a private page address, as the Super Check reads it: where, the address in public
/// (a held address, never a pass), whether the show holds it raw, and whether this machine opens it — with why not.
/// </summary>
public sealed record PrivatePageFact(string Where, string Address, bool Raw, bool Opens, string Why);

/// <summary>The rules: facts to rows, rows to a light, hardware to a level.</summary>
public static class SuperCheck
{
    public const string FileName = "patterns.supercheck.txt";

    public static CheckReport Run(CheckFacts f, DateTime? generatedUtc = null)
    {
        var rows = new List<CheckRow>();
        Machine(f, rows);
        Graphics(f, rows);
        Displays(f, rows);
        Signals(f, rows);
        Rig(f, rows);
        Show(f, rows);
        Ndi(f, rows);
        Stream(f, rows);
        Audio(f, rows);
        Remote(f, rows);
        Osc(f, rows);
        ShowNetwork(f, rows);
        Video(f, rows);
        AdviceRows(f, rows);
        var level = Grade(f);
        rows.Add(new CheckRow("LEVEL", "Expected show", CheckLight.Grey, level.Name, level.Detail));
        var overall = Overall(rows);
        return new CheckReport(generatedUtc ?? DateTime.UtcNow, rows, level, overall, Headline(overall, level));
    }

    /// <summary>The worst light on the report; grey rows do not count, and a report with nothing lit is green.</summary>
    public static CheckLight Overall(IReadOnlyList<CheckRow> rows)
    {
        var overall = CheckLight.Green;
        foreach (var row in rows)
        {
            if (row.Light == CheckLight.Grey) continue;
            if (row.Light > overall) overall = row.Light;
        }
        return overall;
    }

    public static string Headline(CheckLight overall, ShowLevel level) => overall switch
    {
        CheckLight.Red => $"Attention needed — {level.Name}: {level.Detail}",
        CheckLight.Amber => $"Ready, with cautions — {level.Name}: {level.Detail}",
        _ => $"All clear — {level.Name}: {level.Detail}",
    };

    /// <summary>
    /// Points from the hardware: threads, memory, the best graphics card, minus a card left idle
    /// or a battery. The level is what to expect; the live rows say what is happening.
    /// </summary>
    public static ShowLevel Grade(CheckFacts f)
    {
        var score = 0;
        var reasons = new List<string>();

        if (f.CpuThreads >= 12) score += 3;
        else if (f.CpuThreads >= 8) score += 2;
        else if (f.CpuThreads >= 4) score += 1;
        else if (f.CpuThreads > 0) reasons.Add("few CPU threads");
        else score += 1;

        var ramGB = f.RamTotalMB / 1024.0;
        if (f.RamTotalMB < 0) score += 1;
        else if (ramGB >= 32) score += 3;
        else if (ramGB >= 16) score += 2;
        else if (ramGB >= 8) score += 1;
        else reasons.Add("under 8 GB of memory");

        var best = GpuSelector.ChooseBest(f.Gpus);
        if (best < 0)
        {
            score += 1; // nothing enumerated (not Windows, or no DXGI): assume a modest card
        }
        else
        {
            var gpu = f.Gpus[best];
            if (gpu.IsSoftware) reasons.Add("no hardware graphics card — software rendering");
            else if (gpu.IsDiscreteVendor && gpu.DedicatedVideoMemoryMB >= 6 * 1024) score += 4;
            else if (gpu.IsDiscreteVendor) score += 3;
            else score += 1;
            if (!gpu.IsSoftware && !f.UsingBestGpu)
            {
                score -= 1;
                reasons.Add($"{gpu.Name} is not the renderer");
            }
        }

        if (f.OnBattery)
        {
            score -= 1;
            reasons.Add("running on battery");
        }

        var (name, detail) = score switch
        {
            >= 8 => ("Big show", "up to 4 × 1080p60 outputs or 2 × 4K, several NDI sends and a stream, particles and fractals at full rate"),
            >= 5 => ("Full show", "2–3 × 1080p60 outputs, an NDI send and a stream; fractals at Balanced, 4K at 30"),
            >= 3 => ("Small show", "1–2 × 1080p outputs; one NDI send or a stream, not both; particles moderate, fractals on Fast"),
            _ => ("Rehearsal", "a single output at 30; NDI and streaming not advised until the hardware improves"),
        };
        return new ShowLevel(name, detail, score, reasons);
    }

    /// <summary>The report as plain text: the headline, the level, every row — for the clipboard and the file beside the exe.</summary>
    public static string ToText(CheckReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PATTERNS SUPER-CHECK");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Generated: {report.GeneratedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} (local)");
        sb.AppendLine(CultureInfo.InvariantCulture, $"[{report.Overall.ToString().ToUpperInvariant()}] {report.Headline}");
        if (report.Level.Reasons.Count > 0) sb.AppendLine(CultureInfo.InvariantCulture, $"Level notes: {string.Join("; ", report.Level.Reasons)}");
        var section = "";
        foreach (var row in report.Rows)
        {
            if (row.Section != section)
            {
                section = row.Section;
                sb.AppendLine();
                sb.AppendLine(section);
            }
            sb.Append(CultureInfo.InvariantCulture, $"  [{row.Light.ToString().ToUpperInvariant()}] {row.Item}: {row.Value}");
            if (row.Note.Length > 0) sb.Append(CultureInfo.InvariantCulture, $" — {row.Note}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    // ---- the sections ---------------------------------------------------------------------

    private static void Machine(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "MACHINE";
        rows.Add(new CheckRow(s, "Patterns", CheckLight.Grey, f.AppVersion.Length > 0 ? f.AppVersion : "unknown version",
            f.UptimeSeconds >= 0 ? $"running {Span(f.UptimeSeconds)}" : ""));
        rows.Add(new CheckRow(s, "Computer", CheckLight.Grey, Or(f.Machine, "unknown"), f.Os));
        rows.Add(f.CpuThreads switch
        {
            < 0 => new CheckRow(s, "CPU", CheckLight.Grey, Or(f.CpuName, "unknown")),
            >= 8 => new CheckRow(s, "CPU", CheckLight.Green, $"{Or(f.CpuName, "CPU")} · {f.CpuThreads} threads"),
            >= 4 => new CheckRow(s, "CPU", CheckLight.Amber, $"{Or(f.CpuName, "CPU")} · {f.CpuThreads} threads", "fine for one or two outputs; more threads keep video decode and the desk apart"),
            _ => new CheckRow(s, "CPU", CheckLight.Red, $"{Or(f.CpuName, "CPU")} · {f.CpuThreads} threads", "too few threads for a show with video"),
        });
        if (f.CpuSystemPct >= 0)
        {
            rows.Add(new CheckRow(s, "CPU load now", f.CpuSystemPct > 85 ? CheckLight.Red : f.CpuSystemPct > 60 ? CheckLight.Amber : CheckLight.Green,
                $"{f.CpuSystemPct:0}% whole computer{(f.CpuAppPct >= 0 ? $" · {f.CpuAppPct:0}% this app" : "")}",
                f.CpuSystemPct > 60 ? "close other programs before the show" : ""));
        }
        if (f.RamTotalMB > 0)
        {
            var gb = f.RamTotalMB / 1024.0;
            var light = gb >= 16 ? CheckLight.Green : gb >= 8 ? CheckLight.Amber : CheckLight.Red;
            if (f.RamUsedPct > 85) light = CheckLight.Red;
            rows.Add(new CheckRow(s, "Memory", light, $"{gb:0.0} GB{(f.RamUsedPct >= 0 ? $" · {f.RamUsedPct:0}% in use" : "")}",
                f.RamUsedPct > 85 ? "nearly full — close other programs" : gb < 16 ? "16 GB keeps a video-heavy show comfortable" : ""));
        }
        else
        {
            rows.Add(new CheckRow(s, "Memory", CheckLight.Grey, "unknown"));
        }
        rows.Add(f.DiskFreeGB switch
        {
            < 0 => new CheckRow(s, "Disk free", CheckLight.Grey, "unknown"),
            >= 10 => new CheckRow(s, "Disk free", CheckLight.Green, $"{f.DiskFreeGB:0} GB"),
            >= 2 => new CheckRow(s, "Disk free", CheckLight.Amber, $"{f.DiskFreeGB:0.0} GB", "logs, the metrics record and recovery files need room"),
            _ => new CheckRow(s, "Disk free", CheckLight.Red, $"{f.DiskFreeGB:0.0} GB", "the settings and recovery files may fail to write"),
        });
        rows.Add(f.OnBattery
            ? new CheckRow(s, "Power", CheckLight.Red, $"battery{(f.BatteryPct >= 0 ? $" {f.BatteryPct}%" : "")}", "plug in: Windows throttles the GPU and CPU on battery")
            : new CheckRow(s, "Power", CheckLight.Green, "mains"));
    }

    private static void Graphics(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "GRAPHICS";
        if (f.Gpus.Count == 0)
        {
            rows.Add(new CheckRow(s, "Graphics card", CheckLight.Grey, "not enumerated", "the card list needs Windows"));
        }
        var best = GpuSelector.ChooseBest(f.Gpus);
        for (var i = 0; i < f.Gpus.Count; i++)
        {
            var g = f.Gpus[i];
            var active = string.Equals(g.Name, f.ActiveGpu, StringComparison.OrdinalIgnoreCase);
            var value = $"{g.Name} · {g.DedicatedVideoMemoryMB / 1024.0:0.#} GB · {g.VendorName}{(active ? " · renderer" : "")}";
            CheckLight light;
            var note = "";
            if (g.IsSoftware)
            {
                light = active ? CheckLight.Red : CheckLight.Grey;
                if (active) note = "software rendering — no hardware card is driving the show";
            }
            else if (i == best && !f.UsingBestGpu)
            {
                light = CheckLight.Amber;
                note = "the best card is not the renderer — Machine page, GRAPHICS CARD, then restart";
            }
            else if (active || i == best)
            {
                light = CheckLight.Green;
            }
            else
            {
                light = CheckLight.Grey;
            }
            rows.Add(new CheckRow(s, i == best ? "Best card" : "Card", light, value, note));
        }
        if (f.DirectOutputsAsking > 0 || f.DirectOutputInForce)
        {
            // Asked and in force is the flip path; asked and not in force wants a restart or a card.
            var light = f.DirectOutputInForce ? CheckLight.Green : CheckLight.Amber;
            var note = f.DirectOutputInForce ? "" : "asked for, not in force — Screens page, the selected screen's status says why";
            rows.Add(new CheckRow(s, "Direct output", light, f.DirectOutputSummary, note));
        }
        else if (f.DirectOutputSummary.Length > 0)
        {
            rows.Add(new CheckRow(s, "Direct output", CheckLight.Grey, f.DirectOutputSummary, ""));
        }
        if (f.VramTotalMB > 0 && f.VramUsedMB >= 0)
        {
            var pct = 100.0 * f.VramUsedMB / f.VramTotalMB;
            rows.Add(new CheckRow(s, "Video memory", pct > 85 ? CheckLight.Amber : CheckLight.Green, $"{f.VramUsedMB:0} of {f.VramTotalMB:0} MB in use",
                pct > 85 ? "nearly full — fewer 4K sources, or a smaller particle count" : ""));
        }
        if (f.GpuBusyPct >= 0)
        {
            rows.Add(new CheckRow(s, "GPU load now", f.GpuBusyPct > 85 ? CheckLight.Amber : CheckLight.Green, $"{f.GpuBusyPct:0}%",
                f.GpuBusyPct > 85 ? "the card is near its limit — a lower master rate or Fast fractals keep the headroom" : ""));
        }
    }

    private static void Displays(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "DISPLAYS";
        var real = f.Displays.Count(d => !d.Planned);
        var planned = f.Displays.Count - real;
        rows.Add(new CheckRow(s, "Connected", real == 0 ? CheckLight.Amber : CheckLight.Green,
            $"{real} display{(real == 1 ? "" : "s")}{(planned > 0 ? $" · {planned} planned" : "")}",
            real == 0 ? "no display is attached — outputs cannot open" : ""));
        // Round 80: the master rate as the show runs it. Green when it follows a slower display down (the row says
        // which and what was set), amber when a display is slower than the show asks and the follow is off.
        if (f.Master is { } m)
        {
            rows.Add(new CheckRow(s, "Master rate", m.Set <= 0 ? CheckLight.Grey : m.Overasks ? CheckLight.Amber : CheckLight.Green, m.Words,
                m.Followed ? "the show never asks a display for more frames than it has — switch the follow off on the Screens page to hold the set rate"
                : m.Overasks ? $"{m.SlowestLabel} refreshes at {m.SlowestHz} Hz but the show asks for {m.Set} — switch the follow on (Screens page), pick a mode, or lower the master rate"
                : ""));
        }
        foreach (var d in f.Displays)
        {
            var mode = $"{d.Width}×{d.Height}{(d.RefreshHz > 0 ? $" @ {d.RefreshHz} Hz" : "")}";
            if (d.Planned)
            {
                rows.Add(d.Missing.Length > 0
                    ? new CheckRow(s, d.Label, CheckLight.Red, $"{mode} · MISSING", d.Missing)
                    : new CheckRow(s, d.Label, CheckLight.Amber, $"{mode} · planned", "waiting for a display — adopt it on the Screens page when it is attached"));
                continue;
            }
            var value = $"{mode}{(d.Scaling != 1 ? $" · {d.Scaling * 100:0}% scaling" : "")}{(d.Primary ? " · primary" : "")} · {(d.Enabled ? "output on" : "output off")}";
            var light = d.Enabled ? CheckLight.Green : CheckLight.Grey;
            var note = "";
            if (d.Enabled && d.RefreshHz > 0 && f.TargetFps > 0 && d.RefreshHz < f.TargetFps - 0.5)
            {
                light = CheckLight.Amber;
                note = $"the display refreshes at {d.RefreshHz} Hz but the show asks for {f.TargetFps:0} — pick a mode on the Screens page, lower the master rate, or let it follow the displays";
            }
            rows.Add(new CheckRow(s, d.Label, light, value, note));
        }
    }

    /// <summary>
    /// Round 65: rows only where evidence exists — a contract stated, a raster or a rate observed —
    /// and never a capability read as a signal: an EDID that offers RGB is not a signal that is RGB.
    /// A screen with no contract and no observation adds nothing.
    /// </summary>
    private static void Signals(CheckFacts f, List<CheckRow> rows)
    {
        foreach (var report in f.Signals)
        {
            foreach (var line in report.Lines)
            {
                rows.Add(new CheckRow("SIGNAL", $"{report.Label} {line.Item.ToLowerInvariant()}", line.Light, line.Value, line.Note));
            }
        }
    }

    /// <summary>
    /// Round 65.9: the commissioned rig against the rig of the day. Grey until an engineer saves
    /// one; green while nothing moved; amber with a row per change, red for a display or an
    /// adapter that is gone — "it worked yesterday" answered before the outputs open.
    /// </summary>
    private static void Rig(CheckFacts f, List<CheckRow> rows)
    {
        if (!f.RigChecked) return;
        if (f.RigDrift is null)
        {
            rows.Add(new CheckRow("RIG", "Known good", CheckLight.Grey, "not saved", "SAVE KNOWN GOOD on the Machine page (RIG SAVE on the wire) once the rig is right — every boot then says what changed"));
            return;
        }
        var d = f.RigDrift;
        rows.Add(d.Same
            ? new CheckRow("RIG", "Known good", CheckLight.Green, d.Headline)
            : new CheckRow("RIG", "Known good", CheckLight.Amber, d.Headline, "the rig is not the one commissioned — the rows below say what moved; SAVE KNOWN GOOD again when the change is meant"));
        foreach (var line in d.Lines.Where(l => !l.Same))
        {
            rows.Add(new CheckRow("RIG", line.Item, line.Severe ? CheckLight.Red : CheckLight.Amber, line.Words));
        }
    }

    private static void Show(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "SHOW";
        if (!f.OutputsLive)
        {
            rows.Add(new CheckRow(s, "Outputs", CheckLight.Grey, "closed", "OUTPUTS ON opens them; the frame rate reads once they run"));
        }
        else
        {
            rows.Add(new CheckRow(s, "Outputs", CheckLight.Green, $"live · {Math.Max(0, f.OutputWindows)} window{(f.OutputWindows == 1 ? "" : "s")}"));
            if (f.OutputFps >= 0 && f.TargetFps > 0)
            {
                var ratio = f.OutputFps / f.TargetFps;
                rows.Add(new CheckRow(s, "Frame rate", ratio >= 0.95 ? CheckLight.Green : ratio >= 0.8 ? CheckLight.Amber : CheckLight.Red,
                    $"{f.OutputFps:0.#} of {f.TargetFps:0} fps",
                    ratio < 0.95 ? "the outputs are dropping frames — see the advice below" : ""));
            }
            if (f.WorstFrameMs >= 0)
            {
                rows.Add(new CheckRow(s, "Worst frame", f.WorstFrameMs > 50 ? CheckLight.Amber : CheckLight.Green, $"{f.WorstFrameMs:0.0} ms{(f.SlowFrames > 0 ? $" · {f.SlowFrames} slow" : "")}",
                    f.WorstFrameMs > 50 ? "a visible stutter — a background task or a heavy source" : ""));
            }
        }
        // Every error the log recorded this session (each Log.Error) and a failing desk poll once a minute per area — the frames whose
        // draw threw are the Render faults row's; the count rides in the value, so a second error moves no word the Eye hashes.
        if (f.Faults > 0) rows.Add(new CheckRow(s, "Contained errors", CheckLight.Amber, $"{f.Faults} this session", "every error the log recorded (a frame's draw, a device, link or wire handler) and a failing desk poll once a minute; the log names each"));
        else if (f.Faults == 0) rows.Add(new CheckRow(s, "Contained errors", CheckLight.Green, "none"));
        DeskTick(f, rows, s);
        PageSwitch(f, rows, s);
        RenderFrame(f, rows, s);
        RenderClock(f, rows, s);
        RenderFaults(f, rows, s);
        SideEffects(f, rows, s);
        GoToFrame(f, rows, s);
        LiveInput(f, rows, s);
        Quality(f, rows, s);
        MemoryCeiling(f, rows, s);
        Startup(f, rows, s);
        rows.Add(f.WatchdogEnabled
            ? new CheckRow(s, "Watchdog", f.WatchdogRestarts > 0 ? CheckLight.Amber : CheckLight.Green, f.WatchdogRestarts > 0 ? $"on · {f.WatchdogRestarts} restart(s)" : "on",
                f.WatchdogRestarts > 0 ? "it restarted the app — see patterns.watchdog.log" : "")
            : new CheckRow(s, "Watchdog", CheckLight.Amber, "off", "a crash would end the show — switch it on below"));
        if (f.RecoveryProblem.Length > 0)
        {
            // Round 83: the record is written keeping the one before it; a read that had to fall back is said here, since a disk or a stick losing writes shows nowhere else.
            rows.Add(new CheckRow(s, "Recovery record", CheckLight.Amber, "unreadable at boot", f.RecoveryProblem + "; if this repeats, the disk or the stick is losing writes"));
        }
        if (f.BeaconSending) rows.Add(new CheckRow(s, "Beacon", CheckLight.Green, "sending", "a second machine can watch this one"));
        if (f.BeaconListening)
        {
            var silent = f.BeaconWatch.StartsWith("MAIN MACHINE", StringComparison.Ordinal);
            var waiting = f.BeaconWatch.StartsWith("Listening", StringComparison.Ordinal);
            rows.Add(new CheckRow(s, "Main machine", silent ? CheckLight.Red : waiting ? CheckLight.Amber : CheckLight.Green,
                silent ? "silent" : waiting ? "not heard yet" : "alive", f.BeaconWatch));
        }
        if (f.TwinRole != TwinRole.Off)
        {
            rows.Add(new CheckRow(s, "Twin", TwinLight(f.TwinPhase, f.TwinWithout, f.TwinPortClosed), TwinValue(f.TwinRole, f.TwinPhase, f.TwinWithout, f.TwinPortClosed), f.TwinWords));
            // A granted window on air belongs to the node it was granted to — a standby without its own grant shows black
            // there after a takeover; the row names each window and the grant Stagewatch is asked for, before the show.
            var windows = f.TwinWindowsCheck;
            if (windows.Value.Length > 0)
                rows.Add(new CheckRow(s, TwinWindows.Item, windows.Lacking ? CheckLight.Amber : CheckLight.Green, windows.Value, windows.Lacking ? "FIX: " + windows.Words : windows.Words));
        }
        if (f.ShowLock is { } held) rows.Add(new CheckRow(s, "Show lock", held.Light(f.OutputsLive), held.Value, held.Summary));
        PrivatePages(f, rows, s);
        Names(f, rows, s);
        Layouts(f, rows, s);
    }

    /// <summary>
    /// The lower thirds the show uses on the outputs that are on: amber where one runs past the side, green otherwise, with
    /// where a design draws its main layout for want of the screen's own. No row with no design in use, or no output on.
    /// </summary>
    private static void Layouts(CheckFacts f, List<CheckRow> rows, string s)
    {
        if (f.Layouts is not { } layouts || layouts.Show.Count + layouts.Air.Count == 0) return;
        var past = layouts.Sentences(pastAlone: true);
        var said = past.Count > 0 ? past : layouts.Sentences(pastAlone: false);
        var words = string.Join(" ", said.Take(LowerThirds.LayoutReport.Named)) + (said.Count > LowerThirds.LayoutReport.Named ? $" And {said.Count - LowerThirds.LayoutReport.Named} more." : "");
        rows.Add(past.Count > 0
            ? new CheckRow(s, "Layouts", CheckLight.Amber, past.Count == 1 ? "1 lower third past the side" : $"lower thirds past the side in {past.Count} places", $"{words} FIX: {string.Join("; ", layouts.Remedies(pastAlone: true))}.")
            : new CheckRow(s, "Layouts", CheckLight.Green, "every lower third inside its screens", words));
    }

    /// <summary>
    /// The names on the lower thirds: green when every one draws and fits, amber with the first few that do not. Never
    /// red: the air still draws. No row with nobody to check. Until the show is read again after an edit the last
    /// findings stay, said as from before it, and a clean report is unknown again; so is a read that failed.
    /// </summary>
    private static void Names(CheckFacts f, List<CheckRow> rows, string s)
    {
        if (f.NamesStanding == LowerThirds.NameStanding.Failed)
        {
            rows.Add(new CheckRow(s, "Names", CheckLight.Grey, "could not be checked", "whether each name draws and fits is not known — the log says why; an edit to a lower third tries again"));
            return;
        }
        if (f.NamesStanding == LowerThirds.NameStanding.Reading)
        {
            const string before = LowerThirds.NameBand.AtLastRead;
            rows.Add(f.Names is { Findings.Count: > 0 } last
                ? new CheckRow(s, "Names", CheckLight.Amber, before + last.Value, last.Note, before + last.Brief)
                : new CheckRow(s, "Names", CheckLight.Grey, "being read", "whether each name draws and fits is not known yet — run the check again in a moment"));
            return;
        }
        if (f.Names is not { } names || (names.Checked == 0 && names.Findings.Count == 0)) return;
        rows.Add(new CheckRow(s, "Names", names.Findings.Count == 0 ? CheckLight.Green : CheckLight.Amber, names.Value, names.Note, names.Brief));
    }

    /// <summary>How many places the private pages row names before it counts the rest.</summary>
    public const int PrivatePagesNamed = 4;

    /// <summary>
    /// Round 89: the show's private page addresses — a row only when it names one, or when nothing can be kept here.
    /// Green when this machine opens every one (kept here: the pass in its book, the show holding kept://…); amber with
    /// where each sits when one opens nothing here — held raw (a hand edit, an older peer: inert and black), held without
    /// its pass, or kept on another machine (a standby the twin did not carry the passes to) — and when the book is frozen.
    /// Never a pass: every address is said in its held form.
    /// </summary>
    private static void PrivatePages(CheckFacts f, List<CheckRow> rows, string s)
    {
        const string item = "Private pages";
        var pages = f.PrivatePages;
        if (pages.Count == 0 && f.PassBookProblem.Length == 0) return;
        var shut = pages.Where(p => !p.Opens).ToList();
        if (shut.Count == 0 && f.PassBookProblem.Length == 0)
        {
            var kept = pages.Select(p => p.Address).Distinct(StringComparer.Ordinal).Count();
            rows.Add(new CheckRow(s, item, CheckLight.Green, $"{kept} kept on this machine",
                "the show names each by kept://…; its pass stays in this machine's book beside the settings, never in STATE, the journal, the log or a bundle"));
            return;
        }
        var words = new List<string>();
        foreach (var p in shut.Take(PrivatePagesNamed))
        {
            words.Add(p.Raw
                ? $"{p.Where} holds a private address written raw into the show ({p.Address}) — inert and black; paste it again to keep it on this machine"
                : $"{p.Where}: {p.Address} — {p.Why}");
        }
        if (shut.Count > PrivatePagesNamed) words.Add($"and {shut.Count - PrivatePagesNamed} more");
        if (f.PassBookProblem.Length > 0) words.Add("nothing can be kept on this machine: " + f.PassBookProblem);
        var value = shut.Count == 0
            ? "nothing can be kept on this machine"
            : $"{shut.Count} of {pages.Count} open nothing here{(shut.Any(p => p.Raw) ? " · written raw" : "")}";
        rows.Add(new CheckRow(s, item, CheckLight.Amber, value, "FIX: " + string.Join("; ", words)));
    }

    /// <summary>The twin's light: in step is green, a link still forming is amber, a main gone silent or a refused link is red, a takeover is amber until the desk stands by again.</summary>
    public static CheckLight TwinLight(TwinPhase phase) => phase switch
    {
        TwinPhase.InStep or TwinPhase.Listening => CheckLight.Green,
        TwinPhase.MainSilent or TwinPhase.Refused => CheckLight.Red,
        TwinPhase.Off => CheckLight.Grey,
        _ => CheckLight.Amber,
    };

    /// <summary>
    /// Round 89: the twin's light with its port and what a standby is without: a port the twin wanted and could not open
    /// (a bind that is not an address, a port another program holds) is red — no standby can join; a link in step with a
    /// standby that is without the show's device passwords, weather key or kept pages is amber — a takeover would run
    /// without them. A main on its way (its key being made) is neither: the fact is the twin service's, not a phase.
    /// </summary>
    public static CheckLight TwinLight(TwinPhase phase, string without, bool portClosed)
    {
        if (portClosed) return CheckLight.Red;
        var light = TwinLight(phase);
        return without.Length > 0 && light == CheckLight.Green ? CheckLight.Amber : light;
    }

    /// <summary>Round 89: the twin's words for a row and the tile, with a closed port and a standby without the show's secrets.</summary>
    public static string TwinValue(TwinRole role, TwinPhase phase, string without, bool portClosed)
    {
        if (portClosed) return "port closed";
        var value = TwinValue(role, phase);
        return without.Length > 0 ? value + " · without secrets" : value;
    }

    /// <summary>The twin's one or two words for a row and the tile.</summary>
    public static string TwinValue(TwinRole role, TwinPhase phase) => phase switch
    {
        TwinPhase.Off => "off",
        TwinPhase.Listening => "main",
        TwinPhase.Connecting => "connecting",
        TwinPhase.InStep => "in step",
        TwinPhase.MainSilent => "MAIN SILENT",
        TwinPhase.TookOver => "TOOK OVER",
        TwinPhase.Refused => "refused",
        _ => role.ToString().ToLowerInvariant(),
    };

    /// <summary>
    /// The desk's tick: green under a desk frame, amber past one (the desk skipped a frame), red
    /// past a stutter — with the area that took the time, so a probe that blocks the UI thread is
    /// named here before it is felt at the desk. An area that threw turns a green row amber. The
    /// readings — the times, the worst tick's area, how many areas failed — ride in the value; the
    /// note says what the light means and nothing that moves while it stands, so the Eye that hashes
    /// it (<see cref="EyeFacts.AttentionWords"/>) moves with the light alone.
    /// </summary>
    private static void DeskTick(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.DeskTickWorstMs < 0) return;
        var worst = f.DeskTickWorstMs;
        var area = f.DeskTickWorstArea.Length > 0 ? $" ({f.DeskTickWorstArea})" : "";
        var light = worst > TickBudget.StutterMs ? CheckLight.Red : worst > TickBudget.SlowMs ? CheckLight.Amber : CheckLight.Green;
        var value = $"{(f.DeskTickAverageMs >= 0 ? $"{f.DeskTickAverageMs:0.0} ms" : "—")} · worst {worst:0.0} ms{area}"
                    + (f.DeskSlowTicks > 0 ? $" · {f.DeskSlowTicks} past {TickBudget.SlowMs:0} ms" : "")
                    + (f.DeskTickFaults > 0 ? $" · {f.DeskTickFaults} area{(f.DeskTickFaults == 1 ? "" : "s")} failed" : "");
        var note = light switch
        {
            CheckLight.Red => "the desk stutters — something on the UI thread blocks the tick (the worst tick's area beside its time); the log names it",
            CheckLight.Amber => "the desk skipped a frame in the last minute — a probe that blocks would show here first",
            _ => "",
        };
        if (f.DeskTickFaults > 0)
        {
            if (light == CheckLight.Green) light = CheckLight.Amber;
            const string failed = "an area failed and the tick carried on — see the log";
            note = note.Length > 0 ? $"{note}; {failed}" : failed;
        }
        rows.Add(new CheckRow(section, "Desk tick", light, value, note));
    }

    /// <summary>The page switch: green under a desk frame, amber past it, red past a tenth of a second — with the switch that took it and where its time went.</summary>
    private static void PageSwitch(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.SwitchWorstMs < 0) return;
        var worst = f.SwitchWorstMs;
        var light = worst > SwitchBudget.StutterMs ? CheckLight.Red : worst > SwitchBudget.SlowMs ? CheckLight.Amber : CheckLight.Green;
        var value = $"{(f.SwitchAverageMs >= 0 ? $"{f.SwitchAverageMs:0.0} ms" : "—")} · worst {(f.SwitchWorstWords.Length > 0 ? f.SwitchWorstWords : $"{worst:0.0} ms")}"
                    + (f.SlowSwitches > 0 ? $" · {f.SlowSwitches} past {SwitchBudget.SlowMs:0} ms" : "");
        var note = light switch
        {
            CheckLight.Red => "a page took a tenth of a second or more to come in — the words say whether it was built on entry, the handler or the frame; the log names it",
            CheckLight.Amber => "a page switch skipped a desk frame in the last sixty — a page built on entry in the first seconds after a start is the usual reason",
            _ => "",
        };
        rows.Add(new CheckRow(section, "Page switch", light, value, note));
    }

    /// <summary>
    /// The engine's frame: green under the slow line, amber past it (a hitch the room can see),
    /// red past a stutter — with the stage that took the frame and the sink it was on, so the
    /// operator knows what to lower rather than that something is slow.
    /// </summary>
    private static void RenderFrame(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.RenderWorstMs < 0) return;
        var worst = f.RenderWorstMs;
        var stage = f.RenderWorstStage.Length > 0 ? FrameStage.Words(f.RenderWorstStage) : "";
        var where = string.Join(", ", new[] { stage, f.RenderWorstSink }.Where(x => x.Length > 0));
        var light = worst > FrameBudget.StutterMs ? CheckLight.Red : worst > FrameBudget.SlowMs ? CheckLight.Amber : CheckLight.Green;
        var value = $"{(f.RenderAverageMs >= 0 ? $"{f.RenderAverageMs:0.0} ms" : "—")} · worst {worst:0.0} ms{(where.Length > 0 ? $" ({where})" : "")}"
                    + (f.RenderSlowFrames > 0 ? $" · {f.RenderSlowFrames} past {FrameBudget.SlowMs:0} ms" : "");
        var note = light == CheckLight.Green
            ? (f.RenderSinks > 1 ? $"{f.RenderSinks} sinks in the last minute" : "")
            : FrameAdvice(f.RenderWorstStage, light);
        rows.Add(new CheckRow(section, "Render frame", light, value, note));
    }

    /// <summary>
    /// The render clock (round 64): the platform beats at one display's refresh for every window.
    /// Green when every live output's display is within the clock's rate; amber when an output
    /// needs more beats than the clock supplies — the words name it, and nothing on the chip or
    /// the wire claims the display's rate is served. No row before the clock is measured: unknown
    /// is said as unknown, never as a number.
    /// </summary>
    private static void RenderClock(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.RenderClockHz <= 0) return;
        if (f.ClockLimited.Count == 0)
        {
            rows.Add(new CheckRow(section, "Render clock", CheckLight.Green, $"beats {f.RenderClockHz:0.0} Hz", "every output's display is within the clock's rate: the frames the room gets are the frames the display shows"));
            return;
        }
        rows.Add(new CheckRow(section, "Render clock", CheckLight.Amber, string.Join(" · ", f.ClockLimited),
            "FIX: make the display that needs the higher rate the one the render clock follows — the desk's primary display, the first output opened — or match the displays' rates. Why: the platform's render clock beats at one display's refresh for every window, and this output's display needs more; no pacing can make frames the compositor never asks for"));
    }

    /// <summary>
    /// Render faults: a frame whose draw threw is a frame the room got as the last good picture
    /// instead. Amber for any in the last minute; red for three in a row — a sink drawing
    /// nothing whole, the picture standing still on the last frame that drew. No row with none.
    /// </summary>
    private static void RenderFaults(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.RenderFaults <= 0 && f.RenderConsecutiveFaults <= 0) return;
        var light = f.RenderConsecutiveFaults >= FrameBudget.FaultRun ? CheckLight.Red : CheckLight.Amber;
        var value = $"{f.RenderFaults} in the last minute"
                    + (f.RenderConsecutiveFaults > 0 ? $" · {f.RenderConsecutiveFaults} in a row" : "")
                    + (f.RenderLastFault.Length > 0 ? $" ({f.RenderLastFault})" : "");
        var note = light == CheckLight.Red
            ? "a sink is drawing nothing whole: every frame throws and the last good picture is all the room gets — the log has the stack; a blend mask, a warp or a source on that output is the usual cause"
            : "a frame's draw threw and the last good picture was drawn in its place — the log has the stack";
        rows.Add(new CheckRow(section, "Render faults", light, value, note));
    }

    /// <summary>
    /// The side effects after an edit, on the desk's thread: green under a desk frame, amber past
    /// it (an edit that held the desk), red past a stutter — with the sections the worst pass
    /// followed, so the operator knows which page's edits cost. No row before the first pass.
    /// </summary>
    private static void SideEffects(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.SideEffectPasses <= 0 || f.SideEffectWorstMs < 0) return;
        var worst = f.SideEffectWorstMs;
        var light = worst > ReconcileBudget.StutterMs ? CheckLight.Red : worst > ReconcileBudget.SlowMs ? CheckLight.Amber : CheckLight.Green;
        var value = $"{f.SideEffectPasses} pass{(f.SideEffectPasses == 1 ? "" : "es")} · worst {worst:0.0} ms after {f.SideEffectWorstSections}"
                    + (f.SlowSideEffectPasses > 0 ? $" · {f.SlowSideEffectPasses} past {ReconcileBudget.SlowMs:0} ms" : "");
        var note = light switch
        {
            CheckLight.Red => "an edit held the desk for a stutter while its systems followed it — the Machine page's side-effects line names the system that took the time; a decoder or a page opening on an edit is the usual cause",
            CheckLight.Amber => "an edit held the desk past a frame while its systems followed it — the Machine page's side-effects line names the system",
            _ => "",
        };
        rows.Add(new CheckRow(section, "Side effects", light, value, note));
    }

    /// <summary>The GO to the frame: green under fifty milliseconds, amber past it (a caller feels it), red past a tenth of a second (the room saw the cue land late).</summary>
    private static void GoToFrame(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.GoWorstMs < 0) return;
        var worst = f.GoWorstMs;
        var light = worst > GoLatency.StutterMs ? CheckLight.Red : worst > GoLatency.SlowMs ? CheckLight.Amber : CheckLight.Green;
        var value = $"{(f.GoAverageMs >= 0 ? $"{f.GoAverageMs:0.0} ms" : "—")} · worst {(f.GoWorstWords.Length > 0 ? f.GoWorstWords : $"{worst:0.0} ms")}"
                    + (f.SlowGos > 0 ? $" · {f.SlowGos} past {GoLatency.SlowMs:0} ms" : "");
        var note = light switch
        {
            CheckLight.Red => "a cue landed a tenth of a second or more after its press — the words say whether the publish or the frame took it; a slow publish is the cue's steps, a slow frame is the sink's rate or a hitch the Render frame row names",
            CheckLight.Amber => "a GO took past fifty milliseconds to reach the screens in the last sixty — one frame at 60 fps is sixteen",
            _ => "",
        };
        rows.Add(new CheckRow(section, "GO to frame", light, value, note));      // the first frame a sink drew with the cue — never the glass
    }

    /// <summary>
    /// A live picture's age on the glass — from its arrival in the decoder to the end of the frame
    /// that drew it: green to forty milliseconds (two frames at 50), amber past it, red past eighty
    /// (IMAG the room sees late beside the speaker). The card's own delay and the screen's are not
    /// in the number, and the row says so.
    /// </summary>
    private static void LiveInput(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.LiveAgeWorstMs < 0) return;
        var worst = f.LiveAgeWorstMs;
        var light = worst > FrameBudget.LiveAgeSlowMs ? CheckLight.Red : worst > FrameBudget.LiveAgeGoodMs ? CheckLight.Amber : CheckLight.Green;
        var note = light switch
        {
            CheckLight.Red => "a camera's frame waited past eighty milliseconds between the decoder and the frame that drew it — an output at a low rate, a hitch the Render frame row names, or the decoder's own buffer: Low latency (IMAG) beside the device's Format takes that buffer out",
            CheckLight.Amber => "a live frame waited past forty milliseconds from the decoder to the frame — two frames at 50 fps; Low latency (IMAG) beside the device's Format, or a higher output rate",
            _ => "decoder to frame; the card's own delay and the screen's are not in it",
        };
        rows.Add(new CheckRow(section, "Live input", light, $"worst {worst:0} ms decoder to frame", note));
    }

    /// <summary>What to lower, by the stage that took the frame.</summary>
    public static string FrameAdvice(string stage, CheckLight light)
    {
        var felt = light == CheckLight.Red ? "the room sees a stutter" : "a hitch the room can see";
        if (stage.StartsWith("pattern:Fractal", StringComparison.Ordinal)) return $"{felt} — the fractal: fewer iterations or a lower quality on the Pattern page (the CPU path draws it for NDI and thumbnails)";
        if (stage.StartsWith("pattern:Particles", StringComparison.Ordinal)) return $"{felt} — the particles: fewer of them, or glow off, on the Pattern page";
        if (stage.StartsWith("pattern:Media", StringComparison.Ordinal)) return $"{felt} — the clip's decode: VIDEO DECODING on this page, or a smaller file";
        if (stage.StartsWith("pattern:Multiview", StringComparison.Ordinal)) return $"{felt} — the multiview: fewer tiles, or a lower frame rate for its output";
        return stage switch
        {
            FrameStage.LowerThird => $"{felt} — the lower third: a fractal or particle element inside it is the usual cause; fewer particles, or Fast fractal quality",
            FrameStage.Layers => $"{felt} — a layer's source: a 4K clip or a web page; a smaller source",
            FrameStage.Fade => $"{felt} — a crossfade draws the old picture and the new: a shorter fade, or lighter content on either side",
            FrameStage.Overlays => $"{felt} — the overlays: a ticker over a feed, a large logo, the weather chip",
            _ when stage == FrameStage.PatternOf(Model.PatternKind.Reactive) => $"{felt} — a reactive scene: a lower Quality on the Reactive page, a simpler scene, or fewer sinks drawing it at once",
            _ => $"{felt} — close the desk's extra monitors, or lower the output frame rate on the Output page",
        };
    }

    /// <summary>
    /// The quality ladder: green at full quality or one step down (the ladder doing its job),
    /// amber from level 2 — the effects are well below what the show set, which is a machine
    /// that cannot hold this look rather than a moment.
    /// </summary>
    private static void Quality(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.QualityWords.Length == 0) return;
        var level = Math.Clamp(f.QualityLevel, 0, QualityLadder.Lowest);
        var light = level >= 2 ? CheckLight.Amber : CheckLight.Green;
        var value = level == 0
            ? $"{f.QualityMode}: full"
            : $"{f.QualityMode}: level {level} of {QualityLadder.Lowest} ({QualityLadder.Percent(QualityLadder.FactorOf(level))})";
        var note = level >= 2
            ? "the effects are well below what the show set — lighter content (fewer particles, a Fast fractal) or a faster machine for this look"
            : f.QualityWords;
        rows.Add(new CheckRow(section, "Quality ladder", light, value, note));
    }

    /// <summary>The memory ceilings in numbers: the app against a quarter of the machine, the picture cache, the decoder pool, the frames held for fades.</summary>
    private static void MemoryCeiling(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.RamAppMB < 0 && f.ImagesCached < 0 && f.Decoders < 0) return;
        var ceilings = MemoryBudget.For(f.RamTotalMB, MemoryBudget.PictureCapacity, f.DecoderCap);
        rows.Add(new CheckRow(section, "Memory ceiling", MemoryBudget.Light(f.RamAppMB, ceilings),
            MemoryBudget.Describe(f.RamAppMB, ceilings, f.ImagesCached, f.Decoders, f.HeldFrames, f.PictureBytes, f.FramePoolBytes, f.FramePools,
                Math.Max(0, f.RetiringPoolBytes), f.RetiringFrameBytes, f.PoolsOverTarget, f.RetiringDecoders), MemoryBudget.Advice(f.RamAppMB, ceilings)));
        MediaMemoryRow(f, rows, section);
        FrameFence(f, rows, section);
    }

    /// <summary>The media memory against its budget: green with no pressure, amber elevated or high (the ladder's steps in the note), red critical.</summary>
    private static void MediaMemoryRow(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.MediaBytes < 0 || f.MediaBudgetBytes <= 0) return;
        var level = f.Pressure;
        var value = $"{MemoryBudget.Mb(f.MediaBytes / (1024.0 * 1024.0))} of {MemoryBudget.Mb(f.MediaBudgetBytes / (1024.0 * 1024.0))} ({f.MediaBytes * 100.0 / f.MediaBudgetBytes:0} %)"
                    + (f.PoolsOverTarget > 0 ? $" · {f.PoolsOverTarget} pool{(f.PoolsOverTarget == 1 ? "" : "s")} over target" : "");
        var note = level switch
        {
            MemoryPressure.None => "pictures, frame pools, retiring frames and the decks' pages together, against a share of the app's ceiling",
            MemoryPressure.Critical => "at the budget: " + MediaMemory.Steps(level) + " — close a source the show does not need, or a smaller capture mode",
            _ => MediaMemory.LevelWords(level),
        };
        rows.Add(new CheckRow(section, "Media memory", MediaMemory.Light(level), value, note));
    }

    /// <summary>
    /// The render fence: green while nothing retired waits past a few frames, no frame starved and
    /// no frame hung; amber for a wait past 100 ms (a sink slower than ten frames a second holding a
    /// buffer) or a starved frame (the pool's degraded path: an allocation, never a wrong picture);
    /// red for a frame hung open past two seconds, now or earlier this session — what it drew is in
    /// quarantine until it closes, never freed under it (round 64).
    /// </summary>
    private static void FrameFence(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.FenceRefused.Count > 0)
        {
            rows.Add(new CheckRow(section, "Fence seats", CheckLight.Red, $"capacity exhausted · not drawing: {string.Join(", ", f.FenceRefused)}",
                "every seat on the render fence is held by an open frame, so this sink draws black rather than a frame outside the fence; it seats itself and draws the moment a seat frees — a frame hung past two seconds holds its seat until it ends, so find the hung sink in the fault record, or close a window the room does not need"));
        }
        if (f.FenceLiveSinks < 0) return;
        var light = f.HungSinks > 0 || f.HungFrames > 0 || f.FenceOldestMs > 2000 ? CheckLight.Red
            : f.FenceOldestMs > 100 || f.PoolStarved > 0 ? CheckLight.Amber
            : CheckLight.Green;
        var retiring = Math.Max(0, f.RetiringPoolBytes) + Math.Max(0, f.RetiringFrameBytes);
        var value = $"{f.FenceLiveSinks} sink{(f.FenceLiveSinks == 1 ? "" : "s")} drawing"
                    + (f.FenceOldestMs >= 0 ? $" · oldest wait {f.FenceOldestMs:0} ms" : " · nothing waiting")
                    + (retiring > 0 ? $" · {MemoryBudget.Mb(retiring / (1024.0 * 1024.0))} retiring{(f.PoolsPendingFree > 0 ? $" ({f.PoolsPendingFree} pool{(f.PoolsPendingFree == 1 ? "" : "s")})" : "")}" : "")
                    + (f.PoolStarved > 0 ? $" · {f.PoolStarved} frame{(f.PoolStarved == 1 ? "" : "s")} starved" : "")
                    + (f.HungSinks > 0 ? $" · {f.HungSinks} hung now" : "")
                    + (f.HungFrames > 0 ? $" · {f.HungFrames} frame{(f.HungFrames == 1 ? "" : "s")} hung this session" : "")
                    + (f.QuarantinedBytes > 0 ? $" · {MemoryBudget.Mb(f.QuarantinedBytes / (1024.0 * 1024.0))} in quarantine" : "");
        var note = light switch
        {
            CheckLight.Red => f.HungSinks > 0
                ? "a sink's frame has been open past two seconds — a render thread stalled in a driver, or a compositor that stopped: what it drew is held in quarantine until it closes, never freed under it; the fault record names the sink"
                : f.HungFrames > 0
                    ? "a frame hung open past two seconds earlier this session and has closed since; the fault record says which sink and for how long — a stall to explain, not a freed picture"
                    : "a retired buffer has waited past two seconds — a frame that drew it is still open; the fault record and the outputs' frame rates say which",
            CheckLight.Amber => f.PoolStarved > 0
                ? "a frame found every pooled buffer under a draw and was decoded the old way — an allocation, never a wrong picture; often, a sink drawing slower than the source publishes"
                : "a retired buffer is waiting on a slow sink; it is released the moment that sink's frame closes",
            _ => "buffers go round on the frames' evidence alone — never on time",
        };
        rows.Add(new CheckRow(section, "Frame fence", light, value, note));
    }

    /// <summary>Start-up: green under eight seconds, amber past it, red past twenty — the phases say where the time went.</summary>
    private static void Startup(CheckFacts f, List<CheckRow> rows, string section)
    {
        if (f.StartupSeconds < 0) return;
        var light = f.StartupSeconds > StartupBudget.StuckSeconds ? CheckLight.Red : f.StartupSeconds > StartupBudget.SlowSeconds ? CheckLight.Amber : CheckLight.Green;
        var value = $"{f.StartupSeconds:0.0} s{(f.StartupComplete ? "" : " and still starting")}";
        var note = light switch
        {
            CheckLight.Red => $"the start waited on something — the longest phase names it: {f.StartupPhases}",
            CheckLight.Amber => $"a slow start — the phases: {f.StartupPhases}",
            _ => f.StartupPhases,
        };
        rows.Add(new CheckRow(section, "Start-up", light, value, note));
    }

    private static void Ndi(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "NDI";
        if (f.NdiSendersConfigured == 0)
        {
            rows.Add(new CheckRow(s, "Sends", CheckLight.Grey, "none configured", f.NdiRuntime ? "runtime found" : "runtime not found — needed only if you add a send"));
            return;
        }
        if (!f.NdiRuntime)
        {
            rows.Add(new CheckRow(s, "Sends", CheckLight.Red, $"{f.NdiSendersConfigured} configured · runtime not found", "install the NDI runtime, or the sends stay silent"));
            return;
        }
        rows.Add(new CheckRow(s, "Sends", f.NdiSendersActive == f.NdiSendersConfigured ? CheckLight.Green : CheckLight.Amber,
            $"{f.NdiSendersActive} of {f.NdiSendersConfigured} running",
            f.NdiSendersActive < f.NdiSendersConfigured ? "a send that is on but not running: PREP holds them, or its status says why" : ""));
        foreach (var line in f.NdiSenderLines) rows.Add(new CheckRow(s, "Send", CheckLight.Grey, line));
    }

    private static void Stream(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "STREAM";
        if (!f.StreamActive)
        {
            rows.Add(new CheckRow(s, "Stream", CheckLight.Grey, f.StreamDestinations > 0 ? $"off · {f.StreamDestinations} destination(s) set" : "off · no destination set"));
            return;
        }
        var trouble = StatusWords.ReadsAsFailure(f.StreamStatus);
        rows.Add(new CheckRow(s, "Stream", trouble ? CheckLight.Red : CheckLight.Green, $"on · {f.StreamDestinations} destination(s)", f.StreamStatus));
    }

    private static void Audio(CheckFacts f, List<CheckRow> rows)
    {
        const string s = "AUDIO";
        rows.Add(f.AudioOutputDevices switch
        {
            < 0 => new CheckRow(s, "Output devices", CheckLight.Grey, "unknown", "the device list needs Windows audio"),
            0 => new CheckRow(s, "Output devices", CheckLight.Amber, "none", "no playback device — the audio track, stingers and the tone have nowhere to go"),
            _ => new CheckRow(s, "Output devices", CheckLight.Green, $"{f.AudioOutputDevices} found", f.AudioEndpointWords),
        });
        if (f.AudioStatus.Length > 0) rows.Add(new CheckRow(s, "Audio track", StatusWords.ReadsAsFailure(f.AudioStatus) ? CheckLight.Amber : CheckLight.Grey, f.AudioStatus));
        if (f.ToneStatus.Length > 0) rows.Add(new CheckRow(s, "Tone", CheckLight.Grey, f.ToneStatus));
        if (!f.SyncLock)
        {
            rows.Add(new CheckRow(s, "Master clock", CheckLight.Amber, "outputs free-run", "the sync lock is off (Audio page) — a long track drifts against the pictures"));
        }
        else if (f.SyncLines.Count == 0)
        {
            rows.Add(new CheckRow(s, "Master clock", CheckLight.Grey, "locked · nothing playing to measure", "play the track for a few seconds to see each output's clock"));
        }
        else
        {
            var light = f.SyncWorstLagMs < 0 ? CheckLight.Grey : Math.Abs(f.SyncWorstLagMs) <= 2 ? CheckLight.Green : CheckLight.Amber;
            rows.Add(new CheckRow(s, "Master clock", light, string.Join(" · ", f.SyncLines),
                light == CheckLight.Amber ? "an output is still pulling into lock — give it a moment, or check the device" : ""));
        }
    }

    /// <summary>
    /// Show Bus 1.3 §13.8.5: whether the wire serves TLS — told from plain by the first byte, with the certificate the hello names —
    /// or plain only, and why. Amber without a certificate: a link from another machine then runs plain (§13.3.3).
    /// </summary>
    private static CheckRow WireTlsRow(CheckFacts f)
    {
        var port = f.WirePort.ToString(CultureInfo.InvariantCulture);
        var counts = $"{f.WireOverTls.ToString(CultureInfo.InvariantCulture)} connection(s) over TLS and {f.WirePlain.ToString(CultureInfo.InvariantCulture)} plain since start"
                     + (f.WireUnanswered > 0 ? $"; {f.WireUnanswered.ToString(CultureInfo.InvariantCulture)} closed unanswered (patterns.log says why, once a minute an address)" : "");
        const string rule = "a connector speaks first — its HELLO or its TLS handshake — and nothing is said before that byte: a TLS client is never answered in clear, a plain connection is never upgraded, one that sends nothing is closed unanswered; decks stay plain with their proof (AUTH-PROOF) until the module speaks LINK";
        return TlsFingerprint.IsValid(f.WireTlsFingerprint)
            ? new CheckRow("REMOTE", "Wire TLS", CheckLight.Green, $"port {port} · TLS or plain by the first byte · certificate {TlsFingerprint.Short(f.WireTlsFingerprint)}",
                $"the web remote's certificate, the one the hello's tls names; {counts}; {rule}")
            : new CheckRow("REMOTE", "Wire TLS", CheckLight.Amber, $"port {port} · plain only — no certificate",
                $"FIX: {(f.WireTlsProblem.Length > 0 ? f.WireTlsProblem : "no certificate yet")} — a link from another machine runs plain and a TLS client is closed unanswered until the desk has one (patterns.tls.json beside the settings; restart the desk to make it); {counts}");
    }

    /// <summary>
    /// Show Bus 1.3 §13.5: the app keys a connector proves LINK with — how many, how made, how kept at rest — amber while one was seen in
    /// clear (13.6.9), which only replacing it ends, and while the seal refuses them (they hold for this run only).
    /// </summary>
    private static CheckRow AppKeysRow(CheckFacts f)
    {
        var kept = f.AppKeysProtection.Length > 0 ? f.AppKeysProtection : "how they are kept is not known yet";
        const string rule = "each bound to one connector and scoped follow, post, drive or operate (no OUTPUTS, TAKE or CUT, SCREEN or setting line below operate — drive's CUE GO runs the cue as it was built, whatever steps are in it, and SECTION puts that part of the playlist on air); KEY MAKE, KEY BIND and KEY REVOKE on the Nodes page only; never in the show, a backup, the twin or STATE";
        var clear = f.AppKeys.Where(k => k.ClearSeen is not null).ToList();
        var fixes = clear.Select(k => k.Kid + " " + Services.AppKeys.ClearWords(k.ClearSeen!) + " (Nodes page) — anyone on that network may hold it now").ToList();
        if (f.AppKeysProblem.Length > 0) fixes.Add(f.AppKeysProblem);
        return fixes.Count > 0
            ? new CheckRow("REMOTE", "App keys", CheckLight.Amber, Services.AppKeys.Summary(f.AppKeys), $"FIX: {string.Join("; ", fixes)}; {kept}; {rule}")
            : new CheckRow("REMOTE", "App keys", CheckLight.Green, Services.AppKeys.Summary(f.AppKeys), $"{kept}; {rule}");
    }

    /// <summary>
    /// Show Bus 1.3 §13.16.5: the app links this desk's wire accepted by LINK — never decks — each with its light: amber while one is
    /// plain from another machine (proved, not private) or its key was seen in clear; one told its last word is counted closing, never
    /// open; grey ones have ended. The round's row for the acceptor's list and its CLOSE, read beside the Nodes page's APP LINKS table.
    /// </summary>
    private static CheckRow AppLinksRow(CheckFacts f)
    {
        const string rule = "each proved by LINK with the pairing token or an app key, both ends checked; listed on the Nodes page (APP LINKS) apart from the decks, which pair the older way; CLOSE and REVOKE KEY there are the operator's, never on the wire or proposed";
        var value = AcceptorWords.Line(f.AppLinks);
        var amber = f.AppLinks.Where(r => r.Open && r.Light == CheckLight.Amber).ToList();
        if (amber.Count == 0) return new CheckRow("REMOTE", "App links", CheckLight.Green, value, rule);
        var fixes = amber.Select(r => r.Label + (r.Plain ? ": plain from another machine — link it over TLS (the wire serves it on the same port)" : "") + (r.ClearSeen ? ": its key was seen in clear — REVOKE KEY, then KEY MAKE" : ""));
        return new CheckRow("REMOTE", "App links", CheckLight.Amber, value, $"FIX: {string.Join("; ", fixes)}; {rule}");
    }

    /// <summary>
    /// The desk thread's stall distribution (LP-1): how long after its read each wire command waited for the desk's thread, and how
    /// many waited past receipt.late.ms — those receipts said <c>lateMs</c> and the journal has their rows. A record, never a governor:
    /// green while none ran late, amber with the count when some did. This desk offers no <c>stuck</c> and no <c>expire</c> until a
    /// stall like this one is measured on the rig and sets them.
    /// </summary>
    private static CheckRow DeskStallRow(CheckFacts f)
    {
        var lateMs = ((long)PeerLink.ReceiptLate.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rule = $"measured, not governed: a link is offered no 'stuck' or 'expire' until this distribution, read on the rig, sets them (Show Bus 1.3 §13.10.5, §13.12.5); a command that waited past {lateMs} ms says lateMs in its receipt";
        var d = f.DeskStall;
        if (d.Total == 0) return new CheckRow("REMOTE", "Desk thread", CheckLight.Grey, d.Words, rule);
        return d.Late == 0
            ? new CheckRow("REMOTE", "Desk thread", CheckLight.Green, d.Words, rule)
            : new CheckRow("REMOTE", "Desk thread", CheckLight.Amber, d.Words,
                $"FIX: the desk's thread kept {d.Late} wire command{(d.Late == 1 ? "" : "s")} waiting more than {lateMs} ms — the journal's LateCommand rows say which and when; a heavy edit, a load or a stalled driver at that moment is the cause to look for; {rule}");
    }

    private static void Remote(CheckFacts f, List<CheckRow> rows)
    {
        if (!f.RemoteEnabled)
        {
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Grey, "off", "the phone page, Companion and the tablet need it on"));
            return;
        }
        var where = f.RemoteUrl.Length > 0 ? f.RemoteUrl : "on";
        if (f.RemoteBindProblem.Length > 0)
        {
            // Round 85: a bind that is not an address opens nothing — the web remote, the wire and OSC are closed until it is one.
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Red, "closed — the bind is not an address",
                $"FIX: {f.RemoteBindProblem} (Remote page, Bind to); the web remote, the wire and OSC stay closed until it binds"));
        }
        else if (f.RemoteStartProblem.Length > 0)
        {
            // A listener's port could not be opened: the wire, the web remote and the audience listener are all closed, and the
            // words name the one that failed, its port and the address it asked for.
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Red, "closed — a listener could not open its port",
                $"FIX: {f.RemoteStartProblem} — another program holds that port, or the desk this one replaces has not let it go; the desk asks again every few seconds, or give that listener another port on the Remote page"));
        }
        else if (f.RemoteToken)
        {
            // Paired: a remote presents the show's token before a verb runs, whatever network it is on.
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Green, $"{where} · paired"));
        }
        else if (f.RemoteBind.Length > 0)
        {
            // Open, but on one address: the control network's, by a deliberate choice.
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Green, $"{where} · open on {f.RemoteBind} only", "no pairing token: every device on that network can run the show — TRUST on the Remote page sets one"));
        }
        else
        {
            rows.Add(new CheckRow("REMOTE", "Remote control", CheckLight.Amber, $"{where} · open on every interface",
                "FIX: anyone on any network this machine is on can run the show — Remote page, TRUST: NEW TOKEN and pair the decks and phones, or bind the control ports to the control network's address"));
        }
        if (f.RemoteToken && f.TokenSeenInClear.Count > 0)
        {
            // Round 89 (PeerLink profile 13.6.9): the token crossed the network unencrypted — refused nothing, so the row is
            // what says it; it stands until the token changes.
            var how = string.Join(" and ", f.TokenSeenInClear.SelectMany(c => c.Via.Split(',')).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(TokenClearSightings.HowWords));
            rows.Add(new CheckRow("REMOTE", "Pairing token", CheckLight.Amber, TokenClearSightings.Words(f.TokenSeenInClear),
                $"FIX: the token crossed the network unencrypted ({how}) — anyone on that network may hold it now: Remote page, TRUST: NEW TOKEN, then pair those remotes again over https:// or by proof (Companion module {CompanionModule.Version} or later)"));
        }
        if (f.RemoteToken && f.RemoteBindProblem.Length == 0 && f.RemoteStartProblem.Length == 0)
        {
            // ADR-016: a paired desk shows its state on the wire only to a paired connection — said only while the wire listens,
            // as the row "Wire TLS" is. The row says the rule and what
            // scope A leaves open; a refused read turns it amber — a deck or a link without the token asked, or a machine
            // that is not the operator's — with the count since start and the last one's verb and address.
            var refused = f.WireReadsRefused;
            var rule = $"a connection that has not paired hears NONCE and no STATE, and STATUS, EYE, CONTEXT and the other reads answer 'not paired' until it proves the token; open before pairing (ADR-016): {ControlProtocol.OpenBeforePairingWords}";
            rows.Add(refused > 0
                ? new CheckRow("REMOTE", "Wire reads", CheckLight.Amber, $"paired connections only · {refused} unpaired read{(refused == 1 ? "" : "s")} refused",
                    $"FIX: a reader without the pairing token asked for the show's state — the last: {f.WireReadRefusedLast}; a deck or a link of yours whose token field is empty or old reads nothing until the token is typed into it (Remote page, TRUST), and a machine that is not yours learned nothing. patterns.log names each address once, at most {ControlProtocol.UnpairedReadsNamedMost} addresses; {rule}")
                : new CheckRow("REMOTE", "Wire reads", CheckLight.Green, "paired connections only", rule));
        }
        if (f.WirePort > 0 && f.RemoteBindProblem.Length == 0 && f.RemoteStartProblem.Length == 0) rows.Add(WireTlsRow(f));
        if (f.WirePort > 0 && f.AppKeys.Count > 0 && f.RemoteBindProblem.Length == 0 && f.RemoteStartProblem.Length == 0) rows.Add(AppKeysRow(f));
        if (f.WirePort > 0 && f.AppLinks.Count > 0 && f.RemoteBindProblem.Length == 0 && f.RemoteStartProblem.Length == 0) rows.Add(AppLinksRow(f));
        if (f.WirePort > 0 && f.RemoteBindProblem.Length == 0 && f.RemoteStartProblem.Length == 0) rows.Add(DeskStallRow(f));
        if (f.WireFaults > 0)
        {
            // Round 83: a fault behind the wire is answered ERR on the line and logged; the row says it happened, so the log is read.
            rows.Add(new CheckRow("REMOTE", "Wire faults", CheckLight.Amber, $"{f.WireFaults} since start",
                "a line or a request made the desk fault behind the wire — answered ERR; the first, then one a minute, is in patterns.log"));
        }
        if (f.AudienceBindProblem.Length > 0)
        {
            // Round 85: the room's socket fails closed on its own bind; a row only then — the remote row says what the network trusts otherwise.
            rows.Add(new CheckRow("REMOTE", "Audience", CheckLight.Red, "closed — the bind is not an address",
                $"FIX: {f.AudienceBindProblem} (Remote page, AUDIENCE); the play pages answer nowhere until it binds"));
        }
    }

    /// <summary>
    /// OSC has no session, so the show's token never covers it — a port open on every interface of an unpaired desk is
    /// amber with the fix; bound to the control network's address it is green with the reason. On a paired desk its
    /// verbs come only from this machine or OSC ALLOW (a proof grants nothing to an address), so the row says that rule
    /// and what the list names — none listed says a controller on another machine is refused until it is; listed on a
    /// port open on every interface, that a listed address is not a proof. An entry the list left out (not one whole
    /// address) is amber with the fix: the controller it meant is refused while the operator believes it listed.
    /// Nothing while OSC is off: the remote row already says what the network trusts.
    /// </summary>
    private static void Osc(CheckFacts f, List<CheckRow> rows)
    {
        if (!f.RemoteEnabled || !f.OscOpen) return;
        if (f.RemoteBindProblem.Length > 0)
        {
            // Round 85: OSC binds where the control ports do, so their closed bind closes it too.
            rows.Add(new CheckRow("REMOTE", "OSC", CheckLight.Red, $"port {f.OscPort} · closed — the bind is not an address", "OSC binds where the control ports do; the remote row's FIX opens both"));
            return;
        }
        var bound = f.RemoteBind.Length > 0;
        var paired = f.RemoteToken ? "; " + OscGate.PairedWords(f.OscAllowed, f.OscLeftOut, bound) : "";
        var typo = f.RemoteToken && f.OscLeftOut.Count > 0;
        var light = typo ? CheckLight.Amber : CheckLight.Green;
        var fix = typo ? "FIX: write each OSC ALLOW entry as one whole address (10.0.0.9) on the Remote page — " : "";
        if (bound)
        {
            rows.Add(new CheckRow("REMOTE", "OSC", light, $"port {f.OscPort} · open on {f.RemoteBind} only", fix + "OSC cannot pair; the bind keeps it to the control network" + paired));
            return;
        }
        if (f.RemoteToken)
        {
            rows.Add(new CheckRow("REMOTE", "OSC", light, $"port {f.OscPort} · verbs from this machine and OSC ALLOW only", fix + "OSC cannot pair" + paired));
            return;
        }
        rows.Add(new CheckRow("REMOTE", "OSC", CheckLight.Amber, $"port {f.OscPort} · open on every interface",
            "FIX: OSC cannot pair, so the show's token does not cover it — anyone on any network this machine is on can drive the show over it: bind the control ports to the control network's address (Remote page), or untick OSC in when it is not needed"));
    }

    /// <summary>
    /// Show Bus 1.3 §13.16.4: "Show network links" — each PeerLink this desk holds as connector, in its record's light, mark, state and
    /// words, flags in words beside them; the row's light the worst of the records' (grey while none is on, which counts for nothing;
    /// an off record that says why it is off — an address that is not one — says so). "FIX:" leads only where a person can act —
    /// accept, Trust, make a key, change an id, bring a peer back (the record's remedy); an amber no press ends (a level-0 peer that
    /// cannot prove itself yet, a link quiet for now) says what ends it instead.
    /// </summary>
    private static void ShowNetwork(CheckFacts f, List<CheckRow> rows)
    {
        ShowNetworkLinks(f, rows);
        // The Eye's network read, beside the Eye's NETWORK band, in grey: each link is lit on its own row (the links above, App links,
        // a device's), so the count says what the Eye draws and lights nothing twice.
        if (f.EyeNetwork.Length > 0)
            rows.Add(new CheckRow("SHOW NETWORK", "Eye network", CheckLight.Grey, f.EyeNetwork, "what the Eye's NETWORK band draws (STATE eye.network) — each link is lit on its own row"));
        PostedContexts(f, rows);
    }

    /// <summary>
    /// Show Bus 1.3 §6: "Posted contexts" — the contexts other apps gave this desk by CONTEXT POST over a verified PeerLink, each by its
    /// node and its age, and the posts refused this minute by reason. Grey: what another app says of itself is told, lights nothing of
    /// this desk's, and is drawn on its card in the Eye's NETWORK band; the journal's <c>ContextPost</c> row is its first keep. No row while
    /// none is kept and none was refused.
    /// </summary>
    private static void PostedContexts(CheckFacts f, List<CheckRow> rows)
    {
        var refused = f.PostRefusals.Values.Sum();
        if (f.PostedContexts.Count == 0 && refused == 0) return;
        var inv = CultureInfo.InvariantCulture;
        var value = f.PostedContexts.Count == 0
            ? "none kept"
            : string.Join(" · ", f.PostedContexts.Select(p => string.Create(inv, $"{ShowBusPeers.KindWords(p.T)} {(p.Name.Length > 0 ? p.Name : p.Id)} {p.AgeMs / 1000} s ago")));
        var note = string.Create(inv, $"told by each app over its link, kept {ContextPost.KeptMs / 1000} s after each post (at most {ContextPost.MaxContexts}) — drawn on its card in the Eye's NETWORK band; the journal's ContextPost row is its first keep")
            + (refused > 0 ? "; refused this minute: " + string.Join(", ", f.PostRefusals.Select(r => string.Create(inv, $"{r.Value} {r.Key}"))) : "");
        rows.Add(new CheckRow("SHOW NETWORK", "Posted contexts", CheckLight.Grey, value, note));
    }

    private static void ShowNetworkLinks(CheckFacts f, List<CheckRow> rows)
    {
        var on = f.ShowNetworkLinks.Where(r => r.IsOn).ToList();
        if (on.Count == 0)
        {
            var why = f.ShowNetworkLinks.Select(r => r.Words).FirstOrDefault(w => w != LinkRecord.OffWords);
            rows.Add(new CheckRow("SHOW NETWORK", "Show network links", CheckLight.Grey, "none on", why ?? "the Stagewatch link is off — the Nodes page turns it on"));
            return;
        }
        var light = ShowContext.Worst(on.Select(r => r.LightValue));
        var value = string.Join(" · ", on.Select(r => $"{ShowContextPeerLink.Stagewatch(r)!.Label} {r.Mark} {r.State}"));
        var note = string.Join(" · ", on.Select(r => r.Said));
        var remedies = on.Select(r => r.Remedy).Where(w => w.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var ends = on.Select(r => r.Ends).Where(w => w.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        rows.Add(new CheckRow("SHOW NETWORK", "Show network links", light, value,
            remedies.Count > 0 ? "FIX: " + note + " — " + string.Join("; ", remedies)
            : ends.Count > 0 ? note + " — " + string.Join("; ", ends)
            : note));
    }

    private static void Video(CheckFacts f, List<CheckRow> rows)
    {
        rows.Add(f.VideoPlayback
            ? new CheckRow("VIDEO", "Playback", CheckLight.Green, "libVLC ready")
            : new CheckRow("VIDEO", "Playback", CheckLight.Amber, "libVLC not available", f.VideoNote.Length > 0 ? f.VideoNote : "video files, capture, clips and the stream need the full build"));
    }

    /// <summary>
    /// The advisor's suggestions, one row each: the item the suggestion's steady title, the reading it was raised on in front of
    /// its detail in the value — so a count or a percentage moving within one light moves the value a person reads and never the
    /// item the Eye hashes (<see cref="EyeFacts.AttentionWords"/>); a suggestion appearing, going or changing its light still does.
    /// </summary>
    private static void AdviceRows(CheckFacts f, List<CheckRow> rows)
    {
        foreach (var a in f.Advice)
        {
            var light = a.Severity switch
            {
                HealthSeverity.Warning => CheckLight.Red,
                HealthSeverity.Advice => CheckLight.Amber,
                _ => CheckLight.Green,
            };
            var value = a.Reading.Length == 0 ? a.Detail : a.Detail.Length == 0 ? a.Reading : a.Reading + " — " + a.Detail;
            rows.Add(new CheckRow("ADVICE", a.Title, light, value));
        }
    }

    private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string Span(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{t.Minutes} min" : $"{t.Seconds} s";
    }
}
