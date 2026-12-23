using System.Collections.Concurrent;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.Devices;

/// <summary>
/// One device's wire: lines out, lines in (on any thread), a status word. Serial, TCP and UDP
/// links implement it; tests stand in with a fake. A link raises nothing — a line, a connection's
/// move or its start — before <see cref="Start"/>: its constructor dials, opens and reads nothing.
/// </summary>
public interface IDeviceLink : IDisposable
{
    /// <summary>
    /// Starts the link's own work — its dialling, its port, its reading — once; a second call does nothing, and a link disposed
    /// before it starts nothing. Its caller attaches every handler first, so the first connection and its first line are heard.
    /// </summary>
    void Start();

    /// <summary>"open", "connecting…", "closed: …" — what the page shows.</summary>
    string Status { get; }

    bool IsOpen { get; }

    /// <summary>Writes one framed line; never throws — a failed write closes the link, which reopens by itself.</summary>
    void Write(string framedLine);

    /// <summary>Writes one frame as bytes — an OSC message, a digest and a command; a link that only knows text writes the bytes as UTF-8.</summary>
    void WriteBytes(byte[] frame) => Write(Encoding.UTF8.GetString(frame));

    /// <summary>
    /// Writes one frame now and says what became of its bytes: Delivered when a connection took them, Failed with the reason when
    /// there was none to take them or the write threw — never counted as sent. A link made of connections judges by the stream it
    /// took once for this write (TCP, serial); the default is the write, then the link's own word on whether it is still open.
    /// </summary>
    LinkDelivery Deliver(byte[] frame)
    {
        WriteBytes(frame);
        return IsOpen ? LinkDelivery.Delivered() : LinkDelivery.Failed(Status);
    }

    /// <summary>
    /// Writes one frame and says how far it got: a connection that took the bytes is Delivered,
    /// an HTTP answer is Delivered and a 2xx Accepted, a datagram or a note is Sent and no more.
    /// The default is <see cref="Deliver"/>.
    /// </summary>
    Task<LinkDelivery> DeliverAsync(byte[] frame) => Task.FromResult(Deliver(frame));

    /// <summary>Raised with every whole line the device sends, on the link's own thread.</summary>
    event Action<string>? LineReceived;
}

/// <summary>
/// A link made of connections (TCP), on its own thread: <see cref="Moving"/> when a connection is about to be published and when one
/// ends — synchronously, before anything can be written on the new one — and <see cref="Opened"/> once one is up, before any line it
/// reads. So a session whose proof belongs to a connection (a Show Bus node's) stops sending the moment the connection moves, and
/// hears the new one's start in order with its lines. Neither is raised before <see cref="IDeviceLink.Start"/>: a connection that
/// came up before its caller's handlers were on would say its start to nobody, and it is said once a connection, never again.
/// </summary>
public interface IConnectionLink
{
    event Action? Moving;
    event Action? Opened;

    /// <summary>
    /// How many connections this link has published, counted from 1 (0 before the first). It rises on the link's thread before the
    /// new connection can be written on — before its stream is published, before <see cref="Opened"/> and before any line it reads —
    /// so a handler that reads it as it is raised knows which connection said it. A writer that reads it knows the connection its
    /// bytes are meant for, not the one they go on: the link can move between the read and the write, and what that moment gives
    /// differs by profile. A Pixera look-up sent in it is one the new connection's start forgets: its line ends not-sent and nothing
    /// it leads to plays. A PJLink line with a password goes without the digest of the new connection's seed and the projector
    /// refuses it (ERRA); the new connection's start has already ended that line unconfirmed, so the refusal meets the oldest line
    /// still waiting, which may be a newer line of the new connection, and settles it as rejected. A plain line goes on
    /// the new connection, its receipt waiting on the old one: the new connection's start ends it unconfirmed (it may have run) and
    /// no answer of the new connection settles it. A node's proof stops at <see cref="Moving"/>, so nothing goes. The window is
    /// narrowed, not closed.
    /// </summary>
    long Connection { get; }

    /// <summary>
    /// The last connection that has ended (<see cref="Connection"/>'s number; 0 before any). It rises on the link's thread as soon as
    /// the connection is over, before its stream is let go, so a line of connection N read when <c>Ended &gt;= N</c> is a line of a
    /// connection there is no longer any writing on, whether or not the next one is published yet.
    /// </summary>
    long Ended { get; }
}

/// <summary>How far one frame got on its link.</summary>
public readonly record struct LinkDelivery(ConfirmLevel Reached, bool Ok, string Words)
{
    public static readonly LinkDelivery SentOnly = new(ConfirmLevel.Sent, true, "sent");

    public static LinkDelivery Delivered(string words = "delivered") => new(ConfirmLevel.Delivered, true, words);

    public static LinkDelivery Accepted(string words) => new(ConfirmLevel.Accepted, true, words);

    /// <summary>The box answered and said no — an HTTP 4xx or 5xx.</summary>
    public static LinkDelivery Rejected(string words) => new(ConfirmLevel.Delivered, false, words);

    /// <summary>The bytes never got out: a link that is down, a request that failed.</summary>
    public static LinkDelivery Failed(string words) => new(ConfirmLevel.Sent, false, words);
}

/// <summary>
/// What became of one line sent to a box: the level the show wanted, the level reached, and the
/// box's own words. Journaled when it lands, shown on the device's card, and waited for by the
/// twin's wall switch.
/// </summary>
/// <param name="Outcome">A Show Bus node's command by Show Bus 13.12.3 — applied, accepted (taken, not run yet), refused or unconfirmed
/// (it may have run) — and any box's line whose command can never go (not-sent: a Pixera command whose look-up's connection ended
/// before the handle came back); null for every other receipt.</param>
public sealed record DeviceReceipt(string Device, string Words, ConfirmLevel Wanted, ConfirmLevel Reached, bool Ok, string Answer, DateTime AtUtc, string Execution = "",
    LinkOutcome? Outcome = null)
{
    /// <summary>
    /// The journal's outcome for the receipt: a node's by 13.12.3 — applied Done, accepted Accepted (not run yet), refused Failed,
    /// unconfirmed Unconfirmed (it may have run) — and any other box's Done or Failed by its yes or no.
    /// </summary>
    public string JournalOutcome => Outcome switch
    {
        LinkOutcome.Applied => "Done",
        LinkOutcome.Accepted => "Accepted",
        LinkOutcome.Refused or LinkOutcome.NotSent => "Failed",
        LinkOutcome.Unconfirmed => "Unconfirmed",
        _ => Ok ? "Done" : "Failed",
    };

    /// <summary>"Projector: POWER ON — accepted (POWR: OK)"; "Projector: INPUT HDMI 1 — rejected: INPT: out of parameter"; "Switcher: POST /route — no answer in 2 s (delivered, not accepted)".</summary>
    public string Line => Ok
        ? $"{Device}: {Words} — {DeviceConfirmation.Label(Reached)}{(Answer.Length > 0 ? $" ({Answer})" : "")}"
        : $"{Device}: {Words} — {Answer}";
}

/// <summary>
/// The Interactive area at run time: one link per enabled device, opened and reopened by
/// itself, every line in mapped onto the show's protocol and run through the one action layer
/// with the device's name as its origin, the answer written back, and the show's facts written
/// out as they change — throttled like every other feedback. Ports open only while the
/// Interactive area is on.
/// </summary>
public sealed class DeviceService : IDisposable
{
    private sealed class Open
    {
        public required DeviceConfig Config;
        public required IDeviceLink Link;
        public required string Key;
        /// <summary>The device's vocabulary for this connection: what its words become, what its bytes mean.</summary>
        public required ProfileSession Session;
        /// <summary>The connection whose start the session has taken (<see cref="IConnectionLink.Connection"/>); 0 before any. Desk thread only.</summary>
        public long StartTaken;
        /// <summary>The connection whose quiet writes (the poll, the input ask) were last said refused for want of the projector's greeting: said once per connection, never once per poll.</summary>
        public long NotGreetedSaid = -1;
        public DateTime NextPollUtc;
        public DateTime NextInputUtc;
        public Dictionary<string, string>? Heard;
        public bool WasOpen;
        public string LastUnmapped = "";
        public bool AnnounceOpen;
        public string LastIn = "";
        public string LastOut = "";
        public long In;
        public long Out;
    }

    /// <summary>One line waiting for its receipt.</summary>
    private sealed class Pending
    {
        public required Open Open;
        public required string Words;
        public required string Key;
        public required ConfirmLevel Wanted;
        public required long Seq;
        /// <summary>The connection its last write was meant for (<see cref="IConnectionLink.Connection"/>); 0 on a link not made of connections. Desk thread only.</summary>
        public long Connection;
        public ConfirmLevel Reached;
        public bool Observing;
        public string Expect = "";
        /// <summary>The cue execution this line belongs to, "" for a line nobody's row waits on (the wire's DEVICE verb, the page's SEND).</summary>
        public string Execution = "";
        /// <summary>A frame of the line found no connection to take it (or its write threw): the line was never sent and is never counted as sent.</summary>
        public bool Undelivered;
        public readonly TaskCompletionSource<DeviceReceipt> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly IDeviceHost _services;
    private readonly IRouter _router;
    private readonly Dictionary<string, Open> _open = new(StringComparer.Ordinal);
    private readonly List<Pending> _pendings = new();
    private readonly List<(long Seq, DeviceReceipt Receipt)> _settled = new();   // the last receipts landed, by their line's sequence: a waiter that marked before a line went sees its receipt even when it landed at once
    private const int SettledKept = 64;
    private readonly IDispatchTimer _pushTimer;
    private long _seq;
    private bool _pushPending;
    private bool _disposed;

    public DeviceService(IDeviceHost services)
    {
        _services = services;
        _router = services.Router;
        _pushTimer = Dispatch.Timer(TimeSpan.FromMilliseconds(200));
        _pushTimer.Tick += () =>
        {
            _pushTimer.Stop();
            if (!_pushPending) return;
            _pushPending = false;
            SendFeedback();
        };
        _services.SnapshotPublished += MarkChanged;
        _services.RuntimeChanged += MarkChanged;
    }

    /// <summary>Tests stand in for the wires: a device → a link, or null to leave it unopened.</summary>
    public Func<DeviceConfig, IDeviceLink?>? LinkFactory { get; set; }

    /// <summary>The clock a box's answer is timed by: the system's, or a test's own.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Every receipt as it lands, on the UI thread — the journal's and the page's.</summary>
    public event Action<DeviceReceipt>? Receipt;

    /// <summary>
    /// Round 65.11: a box said what its input receives — the device's name, the screen its input carries
    /// (a number or a label), what it said in the contract's words, and the raw answer. Raised on the
    /// service's thread; the desk holds it against the screen's contract as the third witness.
    /// </summary>
    public event Action<InputStatusReport>? InputReported;

    /// <summary>The last receipt that failed — a no, a silence, a line that could not go — until that box answers again; null while every box is answering.</summary>
    public DeviceReceipt? LastFailed { get; private set; }

    /// <summary>The health line's and the glance line's clause: "" while every box answers, else the last that did not.</summary>
    public string HealthWords => LastFailed is { } r ? "DEVICE: " + r.Line : "";

    /// <summary>A mark before a cue fires, so what it sent can be waited for.</summary>
    public long Mark() => Interlocked.Read(ref _seq);

    /// <summary>How many lines sent since the mark are still waiting for their receipt.</summary>
    public int PendingSince(long mark)
    {
        lock (_pendings) return _pendings.Count(p => p.Seq > mark);
    }

    /// <summary>How many lines were sent since the mark, their receipts landed or still to come — a line whose receipt landed at once (Delivered: the socket took it) counts.</summary>
    public int SentSince(long mark)
    {
        lock (_pendings) return _pendings.Count(p => p.Seq > mark) + _settled.Count(r => r.Seq > mark);
    }

    /// <summary>The receipts of every line sent since the mark, once each has landed — by an answer, or by its timeout — the ones already landed included, in the order the lines went.</summary>
    public Task<IReadOnlyList<DeviceReceipt>> ConfirmSince(long mark)
    {
        List<Task<DeviceReceipt>> waits;
        List<(long Seq, DeviceReceipt Receipt)> landed;
        lock (_pendings)
        {
            waits = _pendings.Where(p => p.Seq > mark).Select(p => p.Done.Task).ToList();
            landed = _settled.Where(r => r.Seq > mark).ToList();
        }
        return Task.WhenAll(waits).ContinueWith(t => (IReadOnlyList<DeviceReceipt>)landed.Select(r => r.Receipt).Concat(t.Result).ToList(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>The links open now, by device id.</summary>
    public int OpenCount => _open.Count;

    public IDeviceLink? LinkFor(string deviceId) => _open.TryGetValue(deviceId, out var o) ? o.Link : null;

    /// <summary>A device's lines in and out on its link, and the last of each as its profile read them; null for a device with no link open.</summary>
    public (long In, long Out, string LastIn, string LastOut)? Traffic(string deviceId) =>
        _open.TryGetValue(deviceId, out var o) ? (o.In, o.Out, o.LastIn, o.LastOut) : null;

    /// <summary>"COM3, COM7" — the serial ports this machine has right now, for the page.</summary>
    public static string SerialPortsText()
    {
        try
        {
            var names = SerialPort.GetPortNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
            return names.Length == 0 ? "no serial ports found" : string.Join(", ", names);
        }
        catch (Exception ex)
        {
            return "serial ports: " + ex.Message;
        }
    }

    /// <summary>Opens and closes links to match the show (UI thread): called on every state change and from the 1 s poll.</summary>
    public void Reconcile()
    {
        if (_disposed) return;
        var config = _services.State.Interactive;
        var wanted = new Dictionary<string, DeviceConfig>(StringComparer.Ordinal);
        if (config.Enabled)
        {
            // A link that reconnects on its own — a serial port replugged, a TCP host back up, a
        // surface whose port another application let go — has just become a device that knows
        // nothing about the show. Everything is sent again, exactly as it is for one that has only
        // now connected, because a surface whose lamps went dark with the cable and stayed dark
        // when it came back is a surface an operator cannot trust.
        foreach (var open in _open.Values)
        {
            var live = open.Link.IsOpen;
            if (!live && open.WasOpen && open.Session is ShowBusNodeSession dropped)
            {
                dropped.Dropped();                    // nothing is proved on a link that is down
                Unconfirmed(open, dropped.DroppedWords);
            }
            if (live && !open.WasOpen)
            {
                open.Heard = null;
                open.AnnounceOpen = true;
                // A link made of connections starts its session over once per connection, before anything is encoded for it or
                // any line of it is read (TakeStart): this pass runs later, after a greeting (a projector's seed) may already have
                // been heard and taken.
                if (open.Link is not IConnectionLink) StartOver(open);
                open.NextPollUtc = DateTime.UtcNow.AddSeconds(1);   // a projector is asked how it is a moment after it answers
                MarkChanged();
            }
            open.WasOpen = live;
        }

        foreach (var d in config.Devices)
            {
                if (d.Enabled && d.Id.Length > 0) wanted[d.Id] = d;
            }
        }

        foreach (var (id, open) in _open.ToList())
        {
            if (!wanted.TryGetValue(id, out var d) || KeyOf(d) != open.Key) Close(id);
            else if (!ReferenceEquals(open.Config, d))
            {
                // The same box, a new object for it — a show landed from the twin, a file reloaded:
                // what is read at send time (the level asked, the timeout, the query, the password)
                // must be the page's current words, not the object that was there when the link opened.
                d.Status = open.Config.Status;
                open.Config = d;
            }
        }
        foreach (var (id, d) in wanted)
        {
            if (_open.ContainsKey(id)) continue;
            IDeviceLink? made = null;
            try
            {
                var session = ProfileSession.For(d, _services.NodeDeskName, _services.NodeInst);
                var link = LinkFactory is { } make ? make(d) : Make(d, session);
                if (link is null)
                {
                    d.Status = DeviceAddress.Describe(d);
                    continue;
                }
                made = link;
                var open = new Open { Config = d, Link = link, Key = KeyOf(d), Session = session };
                var connections = link as IConnectionLink;
                // On the link's thread, as each is raised: a line and a connection's start carry the link and the connection that said
                // them, so the desk's thread reads them only while that link is still the device's.
                link.LineReceived += line => OnLine(id, link, line, 0, connections?.Connection ?? 0);
                if (connections is not null && session is ShowBusNodeSession node)
                {
                    // On the link's thread: the proof stops holding before the new connection can be written on, and the connection's
                    // start reaches the desk's thread in order with its lines, carrying which connection it is.
                    connections.Moving += () => node.LinkMoved();
                    connections.Opened += () => OnLine(id, link, null, node.LinkGeneration, connections.Connection);
                }
                else if (connections is not null) connections.Opened += () => OnLine(id, link, null, 0, connections.Connection);
                _open[id] = open;
                Log.Info($"Device '{d.Name}' opening: {DeviceAddress.Describe(d)}");
                // Only now, every handler on and the device in the table: a connection that comes up inside Start (a loopback
                // connect may) says its start to the session, which writes its opening words.
                link.Start();
                d.Status = link.Status;
            }
            catch (Exception ex)
            {
                // A link made but not started — or one whose Start threw — is neither left in the table, half made, nor left holding
                // what its constructor took (a UDP socket); it is put away quietly, and the one line said of it is that it could not open.
                if (made is not null) Discard(id, made, d.Name);
                d.Status = "could not open: " + ex.Message;
                d.Runtime = d.Runtime.Failed("could not open: " + ex.Message, DateTime.UtcNow);
                Log.Warn($"Device '{d.Name}' could not open.", ex);
            }
        }
        foreach (var d in config.Devices)
        {
            if (!config.Enabled) d.Status = "Interactive area off";
            else if (!d.Enabled) d.Status = "off";
            else if (_open.TryGetValue(d.Id, out var open)) d.Status = StatusLine(open);
        }
        PublishNodes();
    }

    /// <summary>Refreshes the status words (the 1 s poll) and reconciles, so a device switched on or a link that dropped shows within a second — and asks a box that answers questions (a projector's POWER ?) how it is.</summary>
    public void Poll()
    {
        Reconcile();
        var now = DateTime.UtcNow;
        foreach (var open in _open.Values)
        {
            if (open.Session.PollWords is not { } poll || !open.Link.IsOpen || now < open.NextPollUtc) continue;
            open.NextPollUtc = now + open.Session.PollEvery;
            WriteTo(open, poll, out _, quiet: true);
        }
        // Round 65.11: the input-status adapter — a box that carries a screen is asked what its input receives, on its own clock.
        foreach (var open in _open.Values)
        {
            if (!open.Link.IsOpen || now < open.NextInputUtc) continue;
            var ask = InputStatus.QueryFor(open.Config, open.Session);
            if (ask is null) continue;
            open.NextInputUtc = now + InputStatus.EveryFor(open.Config);
            WriteTo(open, ask, out _, quiet: true);
        }
        // The cards' history lines, their ages moved on: a string a second per box, raised only when it changed.
        foreach (var d in _services.State.Interactive.Devices)
        {
            var words = d.Runtime.Words(now);
            if (d.HistoryText != words) d.HistoryText = words;
        }
    }

    /// <summary>A line to a device — the DEVICE verb, the cue action, the page's SEND. The name may be blank or * for the first enabled device.</summary>
    public ActionResult Send(string deviceNameOrNumber, string text)
    {
        var line = (text ?? "").Trim();
        if (line.Length == 0) return ActionResult.Refused("Nothing to send — the line the device expects, e.g. RELAY 1.");
        var config = _services.State.Interactive;
        var device = Interactive.Find(config, deviceNameOrNumber);
        if (device is null) return ActionResult.Refused(config.Devices.Count == 0 ? "No device on the Interactive page." : $"No device named '{deviceNameOrNumber}' on the Interactive page.");
        if (!config.Enabled) return ActionResult.Refused("The Interactive area is off — switch it on on the Interactive page.");
        if (!device.Enabled) return ActionResult.Refused($"Device '{device.Name}' is switched off.");
        if (!_open.TryGetValue(device.Id, out var open))
        {
            Reconcile();
            if (!_open.TryGetValue(device.Id, out open)) return ActionResult.Failed($"Device '{device.Name}' is not open: {device.Status}");
        }
        // The line belongs to the cue whose steps are running, if one is: its receipt settles that cue's row.
        var execution = _services.ExecutionInHand;
        if (!WriteTo(open, line, out var problem, track: true, execution: execution)) return ActionResult.Refused(problem);
        // Dispatched, not done: a datagram is all a datagram can be, so it is Done; a line a box
        // answers is Requested until the receipt says what the box made of it — the cue that sent
        // it settles then, and never pretends before.
        var wanted = DeviceConfirmation.Effective(device);
        return wanted == ConfirmLevel.Sent
            ? ActionResult.Done($"Device {device.Name}: {line} — sent ({DeviceConfirmation.Limit(device.Link, device.Profile)})")
            : ActionResult.Requested($"Device {device.Name}: {line} — sent; awaiting {DeviceConfirmation.Label(wanted)}");
    }

    /// <summary>What the devices are doing, for STATE and the page.</summary>
    public IReadOnlyList<object> Rows()
    {
        var config = _services.State.Interactive;
        return config.Devices.Select((d, i) => (object)new
        {
            n = i + 1,
            name = d.Name,
            link = d.Link.ToString().ToLowerInvariant(),
            profile = d.Profile.ToString().ToLowerInvariant(),
            address = DeviceAddress.Describe(d),
            enabled = d.Enabled,
            open = _open.TryGetValue(d.Id, out var o) && o.Link.IsOpen,
            status = d.Status,
            lastIn = _open.TryGetValue(d.Id, out var oi) ? oi.LastIn : "",
            lastOut = _open.TryGetValue(d.Id, out var oo) ? oo.LastOut : "",
            // What the box did lately, with its times: the last line, its reply and the level reached, the observed state, the last failure — and whether that failure is its last word.
            lastCommand = d.Runtime.LastCommand,
            lastCommandUtc = d.Runtime.LastCommandUtc,
            lastReply = d.Runtime.LastReply,
            lastReplyUtc = d.Runtime.LastReplyUtc,
            confirmed = d.Runtime.LastConfirmed is { } level ? DeviceConfirmation.Label(level) : "",
            confirmedUtc = d.Runtime.LastConfirmedUtc,
            observed = d.Runtime.LastObserved,
            observedUtc = d.Runtime.LastObservedUtc,
            lastFailure = d.Runtime.LastFailure,
            lastFailureUtc = d.Runtime.LastFailureUtc,
            failing = d.Runtime.Failing,
            history = d.Runtime.Words(DateTime.UtcNow),
            // Round 97: a Show Bus node's link — its pairing, its record, what it discarded before the proof; null for any other device.
            node = d.Profile == DeviceProfile.ShowBusNode ? _nodeSights.FirstOrDefault(n => n.DeviceId == d.Id)?.Row() : null,
            // Round 97: the box's last word on a line was that nobody knows its end (Show Bus 13.12.3's unconfirmed) — amber, not a failure.
            unconfirmed = d.Runtime.Unsure,
        }).ToList();
    }

    private volatile IReadOnlyList<ShowBusNodeSight> _nodeSights = Array.Empty<ShowBusNodeSight>();

    /// <summary>
    /// Round 97: every enabled Show Bus node device as the readers take it — the Nodes page, the Eye, STATE, the brief — an immutable
    /// list replaced on the devices' thread whenever one moves, read from any thread.
    /// </summary>
    public IReadOnlyList<ShowBusNodeSight> NodeSights => _nodeSights;

    private void PublishNodes()
    {
        var config = _services.State.Interactive;
        var sights = new List<ShowBusNodeSight>();
        foreach (var d in config.Devices)
        {
            if (d.Profile != DeviceProfile.ShowBusNode) continue;
            var enabled = config.Enabled && d.Enabled;
            DeviceAddress.TryParseHost(d.Port, d.NetPort, out var host, out var port);
            var open = _open.TryGetValue(d.Id, out var o) ? o : null;
            var session = open?.Session as ShowBusNodeSession ?? new ShowBusNodeSession(d.Secret, _services.NodeDeskName, _services.NodeInst, d.Name);
            var connected = open is not null && open.Link.IsOpen && session.Connected;
            sights.Add(new ShowBusNodeSight(d.Id, d.Name, host, port, enabled, connected, session.Paired, session.Open, session.Stopped, session.Context,
                session.Record(enabled, connected, session.Context?.Context.Node.Id ?? ""), session.Words, session.StateDiscarded, session.StateTaken, session.Discarded, session.LastOutcome,
                Proved: session.Up, DiscardedWhy: session.DiscardedWhy));
        }
        _nodeSights = sights;
    }

    /// <summary>
    /// 13.12.3: commands written on a connection that dropped before the box answered them are unconfirmed — they may have run; with
    /// <paramref name="before"/>, only those written on a connection older than it.
    /// </summary>
    private void Unconfirmed(Open open, string words, long before = long.MaxValue)
    {
        List<Pending> waiting;
        lock (_pendings) waiting = _pendings.Where(p => ReferenceEquals(p.Open, open) && !p.Observing && p.Connection < before).ToList();
        foreach (var p in waiting) Complete(p, p.Reached, false, words, LinkOutcome.Unconfirmed);
    }

    private static string KeyOf(DeviceConfig d) => $"{d.Link}|{d.Port}|{d.Baud}|{d.NetPort}|{d.LineEnding}|{d.Profile}|{d.Secret}";

    private static string StatusLine(Open open)
    {
        var s = open.Link.Status;
        if (open.In > 0 || open.Out > 0) s += $" · in {open.In}{(open.LastIn.Length > 0 ? " (" + open.LastIn + ")" : "")} · out {open.Out}{(open.LastOut.Length > 0 ? " (" + open.LastOut + ")" : "")}";
        return s;
    }

    private static IDeviceLink? Make(DeviceConfig d, ProfileSession session)
    {
        switch (d.Link)
        {
            case DeviceLink.Http:
                return d.Port.Trim().Length == 0 ? null : new HttpDeviceLink(d.Port);
            case DeviceLink.Serial:
            {
                var serialPort = DeviceAddress.SerialPort(d.Port);
                return serialPort.Length == 0 ? null : new SerialDeviceLink(serialPort, d.Baud);
            }
            case DeviceLink.Midi:
                // An empty port name takes whatever surface is plugged in, which is what an
                // operator with one of them expects and saves a trip to the Admin page.
                return new MidiSurfaceLink(d.Port);
            case DeviceLink.Tcp:
                return DeviceAddress.TryParseHost(d.Port, d.NetPort, out var host, out var tcpPort) ? new TcpDeviceLink(host, tcpPort, session.Split) : null;
            default:
                return DeviceAddress.TryParseHost(d.Port, d.NetPort, out var uhost, out var uport) ? new UdpDeviceLink(uhost, uport, session.Decode) : null;
        }
    }

    /// <summary>A link that never opened: out of the table if it got there, and disposed, without a "closed" line for a device never open.</summary>
    private void Discard(string id, IDeviceLink link, string name)
    {
        if (_open.TryGetValue(id, out var o) && ReferenceEquals(o.Link, link)) _open.Remove(id);
        try
        {
            link.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"Device '{name}' close issue.", ex);
        }
    }

    private void Close(string id)
    {
        if (!_open.Remove(id, out var open)) return;
        try
        {
            open.Link.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"Device '{open.Config.Name}' close issue.", ex);
        }
        Log.Info($"Device '{open.Config.Name}' closed.");
    }

    private readonly List<string> _lamps = new();

    private void WriteTo(Open open, string line) => WriteTo(open, line, out _);

    /// <summary>One of the show's facts through the profile's own way of saying one; a fact the profile does not carry goes nowhere, quietly.</summary>
    private void WriteFact(Open open, string line) => WriteTo(open, line, out _, fact: true);

    /// <summary>
    /// The words to the device through its profile — a board's line as it is, a projector's %1POWR 1,
    /// a media server's OSC or JSON-RPC. False, with the reason, when the words are not the
    /// profile's; a quiet write (the poll) leaves the counters alone.
    /// </summary>
    private bool WriteTo(Open open, string line, out string problem, bool quiet = false, bool track = false, string execution = "", bool fact = false)
    {
        problem = "";
        // Counted only when the link took every frame: a write, tracked or not, that found no connection to take it was never sent.
        var counted = !quiet;
        // Nothing is encoded into a session that has not taken the start of the connection it will be written on: a write that comes
        // between a connection's publication and its start's turn on this thread takes that start itself, and the start's own turn
        // then finds it taken. No line is drained to get here. (The link can still move between this read and the write: see
        // IConnectionLink.Connection.)
        TakeStart(open);
        // A surface that cannot read words can still light. A fact the show sends is turned into
        // whatever lamps this device's own rows say it lights, and the words themselves are not
        // sprayed at it — a MIDI port given "LOOK Walk-in" as bytes is a fault nobody could
        // diagnose from the surface.
        if (open.Config.Link == DeviceLink.Midi)
        {
            _lamps.Clear();
            DeviceMap.Lamps(open.Config, line, _lamps);
            foreach (var lamp in _lamps)
            {
                open.Link.Write(lamp);
                open.Out++;
                open.LastOut = lamp;
            }
            if (_lamps.Count > 0) open.Config.Status = StatusLine(open);
            return true;
        }

        var frames = fact ? open.Session.EncodeFact(line, out problem) : open.Session.Encode(line, out problem);
        if (frames.Count == 0)
        {
            if (fact && problem.Length == 0) return false;   // a fact this profile does not carry: nothing to say
            if (problem.Length == 0) problem = $"'{line}' could not be sent to {open.Config.Name}.";
            var waitingForGreeting = quiet && problem == PjLinkSession.NotGreetedWords;
            if (waitingForGreeting && open.NotGreetedSaid == open.StartTaken) return false;
            if (waitingForGreeting) open.NotGreetedSaid = open.StartTaken;
            Log.Warn($"Device '{open.Config.Name}': {problem}");
            return false;
        }
        if (track)
        {
            // The DEVICE verb, a cue's step, the page's SEND: followed to its receipt, and the
            // card's last line. The show's facts and the poll are not — a board hearing
            // BLACKOUT 1 owes nobody an answer.
            open.Config.Runtime = open.Config.Runtime.Sent(line, DateTime.UtcNow);
            var pending = new Pending
            {
                Open = open,
                Words = line,
                Key = open.Session.SentKey(line),
                Wanted = DeviceConfirmation.Effective(open.Config),
                Seq = Interlocked.Increment(ref _seq),
                Execution = execution,
                Connection = open.StartTaken,
            };
            lock (_pendings) _pendings.Add(pending);
            _ = DeliverAsync(pending, frames);
            // Every link judges a frame as it takes it (its DeliverAsync answers at once), so a line a frame of which found no
            // connection is known here, before it could be counted.
            counted = !quiet && !pending.Undelivered;
        }
        else
        {
            foreach (var frame in frames)
            {
                if (open.Link.Deliver(frame).Ok) continue;
                counted = false;
                break;
            }
        }
        if (counted)
        {
            open.Out++;
            open.LastOut = line;
        }
        open.Config.Status = StatusLine(open);
        return true;
    }

    // ---- receipts ---------------------------------------------------------------------------------

    /// <summary>The frames onto the link, then as far up the levels as the link and the box take them, within the device's timeout.</summary>
    private async Task DeliverAsync(Pending pending, IReadOnlyList<byte[]> frames)
    {
        var timeout = DeviceConfirmation.Timeout(pending.Open.Config);
        try
        {
            var last = LinkDelivery.SentOnly;
            foreach (var frame in frames)
            {
                last = await pending.Open.Link.DeliverAsync(frame);
                if (!last.Ok)
                {
                    if (last.Reached == ConfirmLevel.Sent) pending.Undelivered = true;
                    Complete(pending, last.Reached, false, last.Reached == ConfirmLevel.Sent ? $"not delivered: {last.Words}" : $"rejected: {last.Words}");
                    return;
                }
            }
            pending.Reached = last.Reached;
            if (last.Reached == ConfirmLevel.Sent)
            {
                // A datagram, a note: nothing comes back, and the device's level says so already.
                Complete(pending, ConfirmLevel.Sent, pending.Wanted <= ConfirmLevel.Sent, last.Words);
                return;
            }
            if (pending.Reached >= pending.Wanted)
            {
                Complete(pending, pending.Reached, true, last.Words);
                return;
            }
            if (pending.Wanted == ConfirmLevel.Observed && pending.Reached == ConfirmLevel.Accepted)
            {
                Observe(pending);
            }
            // Else the box answers on its own time: the session reads the reply in Handle, and the timeout is the fence.
            await Task.Delay(timeout, Time);
            if (pending.Open.Session.KeysEveryAnswer)
            {
                // A session that keys its answers may still hold a step of this line (a Pixera look-up): it is let go on the desk's
                // thread, in one turn with the receipt, so nothing of the line plays after the receipt has said it failed.
                Dispatch.Post(() => TimedOut(pending, timeout));
                return;
            }
            Complete(pending, pending.Reached, false, pending.Open.Session.Unanswered(timeout, pending.Reached, pending.Wanted),
                pending.Open.Session is ShowBusNodeSession ? LinkOutcome.Unconfirmed : null);   // 13.12.3: no answer in time — it may have run
        }
        catch (Exception ex)
        {
            Complete(pending, pending.Reached, false, "send failed: " + ex.Message);
        }
    }

    /// <summary>
    /// A keyed line's timeout, on the desk's thread: its steps the session still holds are let go first, so a late answer plays
    /// nothing. A line whose look-up was never answered never had its command written: it ends not-sent (Show Bus 13.12.3: it did not
    /// run); any other ends unanswered as every box's does.
    /// </summary>
    private void TimedOut(Pending pending, TimeSpan timeout)
    {
        lock (_pendings)
        {
            if (!_pendings.Contains(pending)) return;   // settled meanwhile, or the area closed
        }
        // Pixera is the one session that both keys every answer and holds steps Abandon can let go, so these are its words; a second
        // such profile brings its own.
        if (pending.Open.Session.Abandon(pending.Key))
        {
            Complete(pending, pending.Reached, false, PixeraSession.UnansweredLookUpWords(timeout), LinkOutcome.NotSent);
            return;
        }
        Complete(pending, pending.Reached, false, pending.Open.Session.Unanswered(timeout, pending.Reached, pending.Wanted));
    }

    /// <summary>Accepted, and Observed wanted: the query goes, and the next answer that carries the expected words closes the receipt.</summary>
    private void Observe(Pending pending)
    {
        var cfg = pending.Open.Config;
        pending.Observing = true;
        pending.Expect = cfg.ObserveExpect.Trim();
        TakeStart(pending.Open);
        pending.Connection = pending.Open.StartTaken;
        var frames = pending.Open.Session.Encode(cfg.ObserveQuery, out var problem);
        // A profile that keys every answer answers the observation by the query's own reply: the line waits on the query's key.
        if (frames.Count > 0 && pending.Open.Session.KeysEveryAnswer) pending.Key = pending.Open.Session.SentKey(cfg.ObserveQuery);
        if (frames.Count == 0)
        {
            Complete(pending, ConfirmLevel.Accepted, false, $"accepted, not observed — the query could not be sent ({problem})");
            return;
        }
        foreach (var frame in frames)
        {
            var put = pending.Open.Link.Deliver(frame);
            if (put.Ok) continue;
            Complete(pending, ConfirmLevel.Accepted, false, $"accepted, not observed — the query could not be sent ({put.Words})");
            return;
        }
    }

    /// <summary>
    /// A reply, on the UI thread: the oldest line waiting on this device that it can answer takes it as its yes, its no, or its
    /// observation. A profile that keys every answer to its own request (<see cref="ProfileSession.KeysEveryAnswer"/>) settles only
    /// the line of that key, and a line it cannot key only by an answer keyed ""; any other profile's unkeyed answer or line meets
    /// the oldest waiting. On a link made of connections an unkeyed yes or no only ever meets lines of its own connection: a line of an
    /// older one has ended unconfirmed at the start the answer's connection took before any of its lines was read (StartOver), and a
    /// line of a gone connection is never read here (HandleGone). An observation is the exception: a line waiting on its observation
    /// query outlives a start-over, so the next connection's reading of the same state (a later poll's answer) may still settle it.
    /// </summary>
    private void Acknowledge(Open open, ProfileReply reply, string line)
    {
        Pending? pending;
        var strict = open.Session.KeysEveryAnswer;
        lock (_pendings) pending = _pendings.FirstOrDefault(p => ReferenceEquals(p.Open, open)
            && (strict ? p.Key == reply.AckKey : p.Key.Length == 0 || reply.AckKey.Length == 0 || p.Key == reply.AckKey));
        if (pending is null) return;
        if (pending.Observing)
        {
            if (pending.Expect.Length == 0 || line.Contains(pending.Expect, StringComparison.OrdinalIgnoreCase) || reply.Words.Contains(pending.Expect, StringComparison.OrdinalIgnoreCase))
            {
                Complete(pending, ConfirmLevel.Observed, true, reply.Words);
            }
            else if (reply.IsError)
            {
                Complete(pending, ConfirmLevel.Accepted, false, $"accepted, not observed — {reply.Words}");
            }
            return;   // another answer: the observation waits for its own
        }
        if (reply.IsError)
        {
            Complete(pending, pending.Reached, false, $"rejected: {reply.Words}", reply.Outcome);
            return;
        }
        if (!reply.Ack) return;
        pending.Reached = ConfirmLevel.Accepted;
        if (pending.Wanted == ConfirmLevel.Observed) Observe(pending);
        else Complete(pending, ConfirmLevel.Accepted, true, reply.Words, reply.Outcome);
    }

    /// <summary>
    /// The receipt, once: off the list, to the event on the UI thread, onto the card. A node's unconfirmed line (13.12.3: it may have
    /// run) is neither a failure nor a yes: amber on the card and the Eye, never the health line's last box that said no.
    /// </summary>
    private void Complete(Pending pending, ConfirmLevel reached, bool ok, string answer, LinkOutcome? outcome = null)
    {
        var receipt = new DeviceReceipt(pending.Open.Config.Name, pending.Words, pending.Wanted, reached, ok, answer, DateTime.UtcNow, pending.Execution, outcome);
        var unsure = outcome == LinkOutcome.Unconfirmed;
        lock (_pendings)
        {
            if (!_pendings.Remove(pending)) return;
            _settled.Add((pending.Seq, receipt));
            if (_settled.Count > SettledKept) _settled.RemoveAt(0);
        }
        pending.Done.TrySetResult(receipt);
        Dispatch.Post(() =>
        {
            if (_disposed) return;
            // A line that has ended, however it ended, leaves nothing of itself in its session: a step still held for it (a Pixera
            // look-up) is let go, so a late answer plays nothing behind the receipt.
            if (pending.Key.Length > 0) pending.Open.Session.Abandon(pending.Key);
            if (!ok) Log.Warn($"Device '{receipt.Device}': {receipt.Line}");
            if (!ok && !unsure) LastFailed = receipt;
            else if (ok && LastFailed is { } failed && failed.Device == receipt.Device) LastFailed = null;   // the box that said no answers again
            if (_open.TryGetValue(pending.Open.Config.Id, out var open)) open.Config.Status = StatusLine(open) + " · " + (ok ? DeviceConfirmation.Label(reached) : receipt.Answer);
            var config = open?.Config ?? pending.Open.Config;
            config.Runtime = ok ? config.Runtime.Confirmed(reached, receipt.Answer, receipt.AtUtc)
                : unsure ? config.Runtime.Unconfirmed($"{receipt.Words} — {receipt.Answer}", receipt.AtUtc)
                : config.Runtime.Failed($"{receipt.Words} — {receipt.Answer}", receipt.AtUtc);
            Receipt?.Invoke(receipt);
        });
    }

    private readonly Dictionary<string, Action<string>> _learning = new(StringComparer.OrdinalIgnoreCase);
    private Action<DeviceConfig, string>? _learnAny;

    /// <summary>
    /// Round 73: the next line ANY open MIDI surface sends goes to the caller instead of being
    /// run — MIDI learn from a right-click, where the operator has said what the control should
    /// do and not which surface they are about to touch. One press disarms every surface; a
    /// release (NOTEOFF) is waited past, so a binding is always a press. The per-device learn
    /// above (the Interactive page's LEARN button) is untouched and takes the line first.
    /// </summary>
    public void LearnAny(Action<DeviceConfig, string> onLine) => _learnAny = onLine;

    /// <summary>Learn disarmed — the page's and the desk's alike; nothing is written.</summary>
    public void CancelLearn()
    {
        _learnAny = null;
        _learning.Clear();
    }

    /// <summary>True while a learn from the desk waits for a control.</summary>
    public bool LearningAny => _learnAny is not null;

    /// <summary>The MIDI surfaces open now — where a learn can hear a press.</summary>
    public IReadOnlyList<DeviceConfig> OpenMidiSurfaces => _open.Values.Where(o => o.Config.Link == DeviceLink.Midi && o.Link.IsOpen).Select(o => o.Config).ToList();

    /// <summary>
    /// The next line this device sends goes to the caller instead of being run.
    ///
    /// This is how a control surface is mapped without anybody knowing its note numbers: press the
    /// pad, and the row writes itself. The vendor's published sheet is a starting point and the
    /// hardware is the truth, which is why the desk asks rather than assumes.
    /// </summary>
    public void Learn(string deviceName, Action<string> onLine)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return;
        _learning[deviceName.Trim()] = onLine;
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Id, IDeviceLink Link, string? Line, long Generation, long Connection)> _inbound = new();
    private int _draining;
    private long _staleDropped;
    private IDeviceLink? _staleSaid;

    /// <summary>
    /// Lines and connection starts dropped on the desk's thread because the link that raised them is no longer their device's (the
    /// device was closed, or reopened on a new link by a changed address, password or profile); each such link is said once in the log.
    /// </summary>
    public long StaleDropped => Interlocked.Read(ref _staleDropped);

    /// <summary>
    /// A line from a device, on the link's thread: queued, and run on the UI thread like every
    /// remote command.
    ///
    /// It used to post a closure per line, which was right while every device was a board sending a
    /// few lines a second. A control surface is not that even after its faders are sampled — sixteen
    /// encoders moving at once is hundreds of closures a second, each one an allocation on somebody
    /// else's driver thread and a turn of the dispatcher on the thread that draws the desk. So lines
    /// go into a queue and ONE closure is posted for the lot, on the leading edge: the first line
    /// still runs in the very next dispatcher turn, and everything arriving behind it rides the
    /// same drain rather than queueing a turn each.
    /// </summary>
    /// <param name="line">A line, or null for a connection that has just come up (its own start, in order with its lines).</param>
    /// <param name="generation">For a connection that came up, which one it is (a Show Bus node's proof belongs to it); 0 otherwise.</param>
    /// <param name="link">The link that raised it: read only while that link is still the device's.</param>
    /// <param name="connection">The link's connection that said it (<see cref="IConnectionLink.Connection"/>); 0 for a link not made of connections.</param>
    private void OnLine(string id, IDeviceLink link, string? line, long generation, long connection)
    {
        _inbound.Enqueue((id, link, line, generation, connection));
        if (Interlocked.Exchange(ref _draining, 1) != 0) return;
        Dispatch.Post(Drain);
    }

    private void Drain()
    {
        try
        {
            while (_inbound.TryDequeue(out var item))
            {
                // An item belongs to the link that raised it. A link that is no longer its device's — closed, or replaced in one pass
                // by a link for a changed address, password or profile — says nothing to the device's session now: its connection
                // numbers are another link's, and read into the new link's session they would make every line of it look gone.
                if (_disposed) continue;
                if (!_open.TryGetValue(item.Id, out var open) || !ReferenceEquals(open.Link, item.Link))
                {
                    Stale(item.Id, item.Link);
                    continue;
                }
                if (item.Line is { } line) Handle(item.Id, line, item.Connection);
                else Opened(item.Id, item.Generation, item.Connection);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _draining, 0);
            // A line that arrived while the flag was still set would otherwise wait for the next
            // one to wake the drain, so the queue is looked at once more after it is cleared.
            if (!_inbound.IsEmpty && Interlocked.Exchange(ref _draining, 1) == 0) Dispatch.Post(Drain);
        }
    }

    /// <summary>An item of a link that is no longer its device's: counted, never read; the first of each such link is said in the log.</summary>
    private void Stale(string id, IDeviceLink link)
    {
        Interlocked.Increment(ref _staleDropped);
        if (ReferenceEquals(_staleSaid, link)) return;
        _staleSaid = link;
        var name = _services.State.Interactive.Devices.FirstOrDefault(d => d.Id == id)?.Name ?? id;
        Log.Info($"Device '{name}': what its last link said after that link was closed or replaced is dropped, never read into the device it was replaced for.");
    }

    /// <summary>
    /// The connection the link has published last (<see cref="IConnectionLink.Connection"/>), 0 for a link not made of connections.
    /// </summary>
    private static long Current(Open open) => open.Link is IConnectionLink c ? c.Connection : 0;

    /// <summary>The last connection the link has seen end (<see cref="IConnectionLink.Ended"/>), 0 for a link not made of connections.</summary>
    private static long Ended(Open open) => open.Link is IConnectionLink c ? c.Ended : 0;

    /// <summary>
    /// The session takes its link's newest connection's start, once per connection, on this thread: whichever comes first — a write
    /// for it, its start's own turn, or a line it said — starts the session over, and the later ones find it taken. A link not made
    /// of connections starts over at the poll's first sight of it open instead.
    /// </summary>
    private void TakeStart(Open open) => TakeStart(open, Current(open));

    private void TakeStart(Open open, long connection)
    {
        if (open.Link is not IConnectionLink || connection <= open.StartTaken) return;
        open.StartTaken = connection;
        StartOver(open);
    }

    /// <summary>
    /// What the last connection knew starts over; a line whose next step the session forgot with it (a Pixera command whose look-up
    /// was asked on the connection that ended) ends not-sent (Show Bus 13.12.3), since that step can never go. On a link made of
    /// connections, a box whose answers carry no key of their request (a projector, a board) can no longer answer a line written on
    /// an earlier connection, and no answer of this one is that line's: it ends unconfirmed (written, no answer, it may have run), as
    /// a node's do at its own start.
    /// </summary>
    private void StartOver(Open open)
    {
        open.Session.OnConnected();
        foreach (var key in open.Session.TakeForgotten()) Unsent(open, key);
        if (open.Link is IConnectionLink && !open.Session.KeysEveryAnswer && open.Session is not ShowBusNodeSession)
            Unconfirmed(open, UnansweredOnEndedWords, before: open.StartTaken);
    }

    /// <summary>The receipt's words for a line written on a connection that ended before a box whose answers carry no key answered it.</summary>
    public const string UnansweredOnEndedWords = "unconfirmed — written on a connection that ended before the box answered; it may have run";

    /// <summary>The line of this key, whose next step can never go on the connection its look-up was asked on, ends not-sent.</summary>
    private void Unsent(Open open, string key)
    {
        List<Pending> lost;
        lock (_pendings) lost = _pendings.Where(p => ReferenceEquals(p.Open, open) && !p.Observing && p.Key.Length > 0 && p.Key == key).ToList();
        foreach (var p in lost) Complete(p, p.Reached, false, PixeraSession.ForgottenWords, LinkOutcome.NotSent);
    }

    /// <summary>
    /// A connection came up: the session has its start (taken here unless a write took it first), the session's opening words go
    /// first on it, and whatever a node's last connection had in flight is unconfirmed. A connection the link has already left
    /// writes nothing on its successor, whose own turn opens it.
    /// </summary>
    private void Opened(string id, long generation, long connection)
    {
        if (_disposed || !_open.TryGetValue(id, out var open)) return;
        TakeStart(open, connection);
        var node = open.Session as ShowBusNodeSession;
        if (node is not null)
        {
            Unconfirmed(open, node.DroppedWords);
            open.Heard = null;   // a new connection hears every fact again, once it has paired
        }
        if (connection >= Current(open))
        {
            foreach (var frame in node is not null ? node.OnOpenedAt(generation) : open.Session.OnOpened())
            {
                if (open.Link.Deliver(frame).Ok) open.Out++;
            }
        }
        PublishNodes();
    }

    /// <summary>What the card says after a line whose next step could not go because its connection had ended.</summary>
    public const string EndedNote = " — said on a connection that ended; nothing sent on";

    private void Handle(string id, string line, long connection)
    {
        {
            if (_disposed || !_open.TryGetValue(id, out var open)) return;
            // A session reads the lines of the connection whose start it holds. A node reads its own by its generation (its proof
            // belongs to a connection). Any other box's line said on a connection the session has already started over from is that
            // gone connection's: counted and shown, never read into what the new connection knows; only an answer the session can
            // key to its own line settles that line. A line of the connection the session holds after that connection has ended —
            // whether or not the next one is published yet — is read and settles what it answers, but what it would send next can no
            // longer go on its connection and is never written on the next one.
            var ended = false;
            if (open.Session is not ShowBusNodeSession && open.Link is IConnectionLink)
            {
                TakeStart(open, connection);
                if (connection < open.StartTaken)
                {
                    HandleGone(open, line);
                    return;
                }
                ended = connection < Current(open) || connection <= Ended(open);
            }
            open.In++;
            var tookFacts = open.Session.TakesFacts;
            // What the box said, in the profile's words — and what it asks to send next (a media
            // server's handle found is the play that wanted it).
            var reply = open.Session.OnReceived(line);
            var unsent = "";
            if (ended && reply.SendNext.Count > 0)
            {
                // The next step of a line can never go: the line ends not-sent (Show Bus 13.12.3: never written; it did not run).
                unsent = reply.AckKey;
                reply = reply with { Words = line + EndedNote, SendNext = Array.Empty<byte[]>() };
            }
            foreach (var frame in reply.SendNext)
            {
                // Judged by what became of its bytes: a step whose connection ended between the line's reading and its writing was
                // never sent, is never counted as sent, and its line ends not-sent.
                if (open.Link.Deliver(frame).Ok)
                {
                    open.Out++;
                    continue;
                }
                if (reply.AckKey.Length > 0)
                {
                    unsent = reply.AckKey;
                    reply = reply with { Words = line + EndedNote };
                }
                break;
            }
            open.LastIn = reply.Words;
            open.Config.Runtime = open.Config.Runtime.Replied(reply.Words.Length > 0 ? reply.Words : line, DateTime.UtcNow);
            if (unsent.Length > 0) Unsent(open, unsent);   // after the box's word: the desk's not-sent is the card's last word
            if (reply.IsError) Log.Warn($"Device '{open.Config.Name}' answered: {reply.Words}");
            open.Config.Status = StatusLine(open);
            // Round 65.11: an answer that reads through the input pattern is what the box receives — said to the desk, never acted on.
            if (InputStatus.PatternFor(open.Config, open.Session) is { } pattern && open.Config.InputScreen.Length > 0
                && InputStatus.TryRead(pattern, line, out var received, out _))
            {
                InputReported?.Invoke(new InputStatusReport(open.Config.Name, open.Config.InputScreen, received, line.Trim(), DateTime.UtcNow));
            }
            Acknowledge(open, reply, line);
            if (open.Session is ShowBusNodeSession)
            {
                // Paired just now: every fact goes on the next feedback, the arrival's word with them.
                if (!tookFacts && open.Session.TakesFacts)
                {
                    open.Heard = null;
                    MarkChanged();
                }
                PublishNodes();
            }
            // A node's lines are its own answers, its context and its state: none is a command to the show.
            if (!open.Session.LinesAreCommands) return;
            AsCommand(open, line);
        }
    }

    /// <summary>
    /// A line said on a connection the link has since left: the box said it, so it is counted, shown and — a press on a surface,
    /// a trigger's line — still a command to the show (its rows read the line, not the session); the session that has started the
    /// next connection over never reads it into what that connection knows. Only an answer the session keys to the request it
    /// answers (a Pixera command's own result) settles its own line; it sends nothing on.
    /// </summary>
    private void HandleGone(Open open, string line)
    {
        open.In++;
        open.LastIn = line;
        open.Config.Runtime = open.Config.Runtime.Replied(line, DateTime.UtcNow);
        open.Config.Status = StatusLine(open);
        if (open.Session.OnReceivedOfEnded(line) is { AckKey.Length: > 0 } late) Acknowledge(open, late with { SendNext = Array.Empty<byte[]>() }, line);
        if (open.Session.LinesAreCommands) AsCommand(open, line);
    }

    /// <summary>A box's line as a command to the show: a learn waiting for it takes it, else its trigger row runs it through the action layer.</summary>
    private void AsCommand(Open open, string line)
    {
        {
            // A row waiting to be learned takes this line and nothing else happens: the operator is
            // pressing the pad to say which one it is, not asking the show to do anything.
            if (_learning.Remove(open.Config.Name, out var learner))
            {
                Log.Info($"Device '{open.Config.Name}' learned '{line}'.");
                learner(line);
                return;
            }
            // Round 73: the desk's learn, armed from a right-click — any surface, the first press.
            if (_learnAny is { } any && open.Config.Link == DeviceLink.Midi && MidiLines.IsSurfaceLine(line) && !MidiLines.IsReleaseLine(line))
            {
                _learnAny = null;
                Log.Info($"Device '{open.Config.Name}' learned '{line}' for the desk.");
                any(open.Config, line);
                return;
            }

            var command = DeviceMap.Resolve(open.Config, line);
            if (command is null)
            {
                // A box's own answer — a projector's status, a media server's result, a web API's
                // reply — was read above; it is not a command to the show unless a trigger row says so.
                if (open.Config.Profile != DeviceProfile.Lines || open.Config.Link == DeviceLink.Http) return;
                // Said once per line, not once per message. Sixteen unmapped encoders on a control
                // surface are hundreds of identical lines a second, and a log nobody can read
                // through is a log that hides the one line that mattered.
                if (open.LastUnmapped != line)
                {
                    open.LastUnmapped = line;
                    Log.Info($"Device '{open.Config.Name}' said '{line}' — no trigger for it.");
                }
                if (open.Config.EchoReplies) WriteTo(open, $"ERR no trigger for '{line}'");
                return;
            }
            open.LastUnmapped = "";
            var origin = new ActionOrigin(OriginKind.Device, open.Config.Name);
            _ = RunAsync(open, command, origin);
        }
    }

    private async Task RunAsync(Open open, string command, ActionOrigin origin)
    {
        string reply;
        try
        {
            reply = await _router.ExecuteAsync(ControlProtocol.Parse(command), origin);
        }
        catch (Exception ex)
        {
            reply = "ERR " + ex.Message;
            Log.Error($"Device '{open.Config.Name}' command failed: {command}", ex);
        }
        if (open.Config.EchoReplies && _open.ContainsKey(open.Config.Id))
        {
            // A long OK payload (STATUS) stays on the desk; a device wants a word.
            var word = reply.StartsWith("OK", StringComparison.Ordinal) ? "OK" : reply;
            WriteTo(open, word.Length > 200 ? word[..200] : word);
        }
    }

    private void MarkChanged()
    {
        if (_disposed || _open.Count == 0) return;
        _pushPending = true;
        if (!_pushTimer.IsEnabled) _pushTimer.Start();
    }

    /// <summary>The show's facts to every device that hears them — only what changed since it last heard.</summary>
    private void SendFeedback()
    {
        if (_disposed) return;
        var listeners = _open.Values.Where(o => o.Config.HearsShow && o.Session.TakesFacts).ToList();
        if (listeners.Count == 0) return;
        var facts = DeviceFeedback.Facts(_router.StateJson());
        foreach (var open in listeners)
        {
            // A device that has just arrived is told so, as a fact like any other — so a row can
            // light a lamp, or wake a surface that needs a first word, without the desk growing a
            // second way of saying things. It rides the throttled feedback rather than the
            // reconcile, because writing to a device sets its status, and a status change is a
            // model change that runs the reconcile again: announcing from there was a loop.
            if (open.AnnounceOpen)
            {
                open.AnnounceOpen = false;
                WriteFact(open, "OPEN 1");
            }
            var changes = DeviceFeedback.Changes(facts, open.Heard);
            foreach (var line in changes) WriteFact(open, line);
            open.Heard = new Dictionary<string, string>(facts, StringComparer.Ordinal);
        }
    }

    /// <summary>Sends every fact to one device now — a device that just connected, or the page's RESEND.</summary>
    public void Resend(DeviceConfig d)
    {
        if (!_open.TryGetValue(d.Id, out var open)) return;
        open.Heard = null;
        _pushPending = true;
        SendFeedback();
    }

    public void Dispose()
    {
        _disposed = true;
        _pushTimer.Stop();
        _pushTimer.Dispose();
        _services.SnapshotPublished -= MarkChanged;
        _services.RuntimeChanged -= MarkChanged;
        foreach (var id in _open.Keys.ToList()) Close(id);
        List<Pending> waiting;
        lock (_pendings) waiting = _pendings.ToList();
        foreach (var p in waiting) Complete(p, p.Reached, false, "the Interactive area closed before the box answered");
    }
}

/// <summary>
/// A device on a serial port — an Arduino, a Teensy, an RS-232 controller. Opened on a thread; reopened after a fault. Each opening
/// of the port is a connection: counted and said before anything can be written on it, so a box's session starts over at the
/// port's own opening, as it does for a TCP connection.
/// </summary>
public sealed class SerialDeviceLink : IDeviceLink, IConnectionLink
{
    private readonly string _port;
    private readonly int _baud;
    private readonly CancellationTokenSource _cts = new();
    private readonly StringBuilder _buffer = new();
    private SerialPort? _serial;
    private volatile string _status = "opening…";
    private volatile bool _open;
    private volatile bool _disposed;
    private int _started;
    private long _connection;
    private long _ended;

    public SerialDeviceLink(string port, int baud)
    {
        _port = port;
        _baud = baud;
    }

    /// <summary>Opens the port on the link's thread and reads it, once: a board that speaks the moment its port opens is heard.</summary>
    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) != 0) return;
        var ct = _cts.Token;   // read here, on the closer's own thread: a closed source gives no token, and the loop may begin after the close
        _ = Task.Run(() => LoopAsync(ct), ct);
    }

    public string Status => _status;

    public bool IsOpen => _open;

    public event Action<string>? LineReceived;

    /// <summary>The port is about to be published as open, or it closed: raised on the link's thread before the new opening can be written on.</summary>
    public event Action? Moving;

    /// <summary>The port opened, raised before any line it reads.</summary>
    public event Action? Opened;

    public long Connection => Interlocked.Read(ref _connection);

    public long Ended => Interlocked.Read(ref _ended);

    public void Write(string framedLine) => Put(framedLine);

    /// <summary>The frame through the port this write takes once: Delivered when the port took it, Failed when no port is open or the write threw.</summary>
    public LinkDelivery Deliver(byte[] frame) => Put(Encoding.UTF8.GetString(frame));

    public Task<LinkDelivery> DeliverAsync(byte[] frame) => Task.FromResult(Deliver(frame));

    private LinkDelivery Put(string framedLine)
    {
        var serial = _serial;
        if (serial is null) return LinkDelivery.Failed(_status);
        try
        {
            serial.Write(framedLine);
            return LinkDelivery.Delivered();
        }
        catch (Exception ex)
        {
            _status = "write failed: " + ex.Message;
            _open = false;
            return LinkDelivery.Failed(_status);
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            SerialPort? serial = null;
            var up = false;
            try
            {
                serial = new SerialPort(_port, _baud, Parity.None, 8, StopBits.One)
                {
                    NewLine = "\n",
                    ReadTimeout = 250,
                    WriteTimeout = 1000,
                    DtrEnable = true,   // an Arduino wants DTR: without it many boards stay silent
                    RtsEnable = true,
                    Encoding = Encoding.ASCII,
                };
                serial.Open();
                up = true;
                Moving?.Invoke();
                Interlocked.Increment(ref _connection);   // before the port is published: a writer that can reach it knows it is this opening
                _serial = serial;
                _open = true;
                _status = $"open ({_port} at {_baud})";
                _buffer.Clear();   // nothing of the last opening's unfinished line belongs to this one
                Opened?.Invoke();
                var chunk = new byte[512];
                while (!ct.IsCancellationRequested)
                {
                    int read;
                    try
                    {
                        read = serial.Read(chunk, 0, chunk.Length);
                    }
                    catch (TimeoutException)
                    {
                        continue;
                    }
                    if (read <= 0) continue;
                    _buffer.Append(Encoding.ASCII.GetString(chunk, 0, read));
                    foreach (var line in DeviceLines.Split(_buffer)) LineReceived?.Invoke(line);
                }
            }
            catch (Exception ex)
            {
                // Dispose cancels and then closes the port under the read, which throws: that is
                // the closing, not a fault. Left uncaught it faulted the loop's task, and the
                // runtime's unobserved-exception sweep counted it against the health line.
                if (ct.IsCancellationRequested) break;
                _status = $"closed: {ex.Message} — retrying";
            }
            finally
            {
                if (up) Interlocked.Exchange(ref _ended, Interlocked.Read(ref _connection));   // over, before the port is let go
                _open = false;
                _serial = null;
                try
                {
                    serial?.Dispose();
                }
                catch
                {
                    // the port went away with the device
                }
                if (up) Moving?.Invoke();   // the opening ended: what was known on it holds no more
            }
            if (ct.IsCancellationRequested) break;
            try
            {
                await Task.Delay(2000, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        _status = "closed";
    }

    public void Dispose()
    {
        _disposed = true;
        _cts.Cancel();
        try
        {
            _serial?.Dispose();
        }
        catch
        {
            // already gone
        }
        _cts.Dispose();
    }
}

/// <summary>A device over TCP — a Raspberry Pi, an ESP32, a show controller: connected on a thread, reconnected after a drop.</summary>
public sealed class TcpDeviceLink : IDeviceLink, IConnectionLink
{
    private readonly string _host;
    private readonly int _port;
    private readonly Func<StringBuilder, IReadOnlyList<string>> _split;
    private readonly CancellationTokenSource _cts = new();
    private readonly StringBuilder _buffer = new();
    private NetworkStream? _stream;
    private volatile string _status = "connecting…";
    private volatile bool _open;
    private volatile bool _disposed;
    private int _started;
    private long _connection;
    private long _ended;

    /// <param name="split">How the byte stream is cut into frames — lines unless the box frames otherwise (Pixera's 0xPX).</param>
    public TcpDeviceLink(string host, int port, Func<StringBuilder, IReadOnlyList<string>>? split = null)
    {
        _host = host;
        _port = port;
        _split = split ?? DeviceLines.Split;
    }

    /// <summary>Starts dialling, once, on the link's thread: every connection's <see cref="Moving"/> and <see cref="Opened"/> reach the handlers attached before.</summary>
    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) != 0) return;
        var ct = _cts.Token;   // read here, on the closer's own thread: a closed source gives no token, and the loop may begin after the close
        _ = Task.Run(() => LoopAsync(ct), ct);
    }

    public string Status => _status;

    public bool IsOpen => _open;

    public event Action<string>? LineReceived;

    /// <summary>A connection is about to be published, or one ended: raised on the link's thread before the new one can be written on.</summary>
    public event Action? Moving;

    /// <summary>A connection came up, raised before any line it reads.</summary>
    public event Action? Opened;

    public long Connection => Interlocked.Read(ref _connection);

    public long Ended => Interlocked.Read(ref _ended);

    public void Write(string framedLine) => Deliver(Encoding.UTF8.GetBytes(framedLine));

    public void WriteBytes(byte[] frame) => Deliver(frame);

    /// <summary>The frame through the stream this write takes once: Delivered when it took the bytes, Failed when there was no connection or the write threw.</summary>
    public LinkDelivery Deliver(byte[] frame)
    {
        var stream = _stream;
        if (stream is null) return LinkDelivery.Failed(_status);
        try
        {
            stream.Write(frame, 0, frame.Length);
            return LinkDelivery.Delivered();
        }
        catch (Exception ex)
        {
            _status = "write failed: " + ex.Message;
            _open = false;
            return LinkDelivery.Failed(_status);
        }
    }

    public Task<LinkDelivery> DeliverAsync(byte[] frame) => Task.FromResult(Deliver(frame));

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient? client = null;
            var up = false;
            try
            {
                client = new TcpClient { NoDelay = true };
                using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectTimeout.CancelAfter(5000);
                await client.ConnectAsync(_host, _port, connectTimeout.Token);
                up = true;
                Moving?.Invoke();   // before the stream is published: nothing proved on the last connection is written on this one
                Interlocked.Increment(ref _connection);   // before the stream is published: a writer that can reach it knows it is this one
                _stream = client.GetStream();
                _open = true;
                _status = $"open ({_host}:{_port})";
                _buffer.Clear();   // nothing of the last connection's unfinished line belongs to this one
                Opened?.Invoke();
                var chunk = new byte[4096];
                var chars = new char[Encoding.UTF8.GetMaxCharCount(chunk.Length)];
                var decoder = Encoding.UTF8.GetDecoder();   // one per connection: a character split across two reads is decoded whole
                while (!ct.IsCancellationRequested)
                {
                    var read = await _stream.ReadAsync(chunk, ct);
                    if (read <= 0) break;   // the device hung up
                    _buffer.Append(chars, 0, decoder.GetChars(chunk, 0, read, chars, 0));
                    foreach (var line in _split(_buffer)) LineReceived?.Invoke(line);
                }
                _status = "closed by the device — reconnecting";
            }
            catch (Exception ex)
            {
                // Dispose cancels and then closes the stream under the read, which may throw for either: that is the closing, not a
                // fault, and it never leaves the loop as one.
                if (ct.IsCancellationRequested) break;
                _status = $"closed: {ex.Message} — reconnecting";
            }
            finally
            {
                if (up) Interlocked.Exchange(ref _ended, Interlocked.Read(ref _connection));   // over, before the stream is let go
                _open = false;
                _stream = null;
                client?.Dispose();
                if (up) Moving?.Invoke();   // the connection ended: what was proved on it holds no more
            }
            if (ct.IsCancellationRequested) break;
            try
            {
                await Task.Delay(2000, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
        _status = "closed";
    }

    public void Dispose()
    {
        _disposed = true;
        _cts.Cancel();
        try
        {
            _stream?.Dispose();
        }
        catch
        {
            // already gone
        }
        _cts.Dispose();
    }
}

/// <summary>A device over UDP — lines out as datagrams, lines back from the same socket. Connectionless: open the moment it is made.</summary>
public sealed class UdpDeviceLink : IDeviceLink
{
    private readonly UdpClient _udp;
    private readonly IPEndPoint? _to;
    private readonly string _host;
    private readonly int _port;
    private readonly Func<byte[], string?> _decode;
    private readonly CancellationTokenSource _cts = new();
    private readonly string _openWords;
    private volatile string _status;
    private volatile bool _disposed;
    private int _started;

    /// <param name="decode">A datagram as text — OSC decoded to its address and arguments; null for one that is not the box's.</param>
    public UdpDeviceLink(string host, int port, Func<byte[], string?>? decode = null)
    {
        _host = host;
        _port = port;
        _decode = decode ?? (bytes => Encoding.UTF8.GetString(bytes));
        // Bound at once, to any address and a port of the machine's choosing — the one a first send would take: the socket can be
        // read from its start, so a reader begun before the first send waits for a datagram instead of failing on an unbound socket.
        _udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        _to = IPAddress.TryParse(host, out var ip) ? new IPEndPoint(ip, port) : null;
        _openWords = $"open ({host}:{port}, UDP)";
        _status = _openWords;
    }

    /// <summary>Starts reading the socket, once: an answer to the first datagram, or one that came before, reaches the handlers attached before.</summary>
    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) != 0) return;
        var ct = _cts.Token;   // read here, on the closer's own thread: a closed source gives no token, and the loop may begin after the close
        _ = Task.Run(() => ReceiveAsync(ct), ct);
    }

    public string Status => _status;

    public bool IsOpen => true;

    /// <summary>The socket's own end, so a box (or a test) can answer to it.</summary>
    public IPEndPoint? LocalEndpoint => _udp.Client.LocalEndPoint as IPEndPoint;

    public event Action<string>? LineReceived;

    public void Write(string framedLine) => WriteBytes(Encoding.UTF8.GetBytes(framedLine));

    public void WriteBytes(byte[] frame)
    {
        try
        {
            if (_to is not null) _udp.Send(frame, frame.Length, _to);
            else _udp.Send(frame, frame.Length, _host, _port);
        }
        catch (Exception ex)
        {
            _status = "send failed: " + ex.Message;
        }
    }

    /// <summary>A datagram is sent and no more: nothing on this link says it arrived.</summary>
    public Task<LinkDelivery> DeliverAsync(byte[] frame)
    {
        var before = _status;
        WriteBytes(frame);
        return Task.FromResult(ReferenceEquals(before, _status) || !_status.StartsWith("send failed", StringComparison.Ordinal) ? LinkDelivery.SentOnly : LinkDelivery.Failed(_status));
    }

    private async Task ReceiveAsync(CancellationToken ct)
    {
        var buffer = new StringBuilder();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await _udp.ReceiveAsync(ct);
                if (_status.StartsWith("receive issue", StringComparison.Ordinal)) _status = _openWords;   // read again: the issue is over
                var text = _decode(result.Buffer);
                if (text is null) continue;
                buffer.Append(text);
                if (buffer.Length > 0 && buffer[^1] is not ('\n' or '\r')) buffer.Append('\n');   // a datagram is a line
                foreach (var line in DeviceLines.Split(buffer)) LineReceived?.Invoke(line);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) break;   // the socket closed under the receive: the closing, not a fault
                _status = $"receive issue: {ex.Message}";
                try
                {
                    await Task.Delay(500, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _cts.Cancel();
        try
        {
            _udp.Close();
        }
        catch
        {
            // already closed
        }
        _cts.Dispose();
    }
}
