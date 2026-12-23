using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.App.ViewModels;
using Patterns.Core.Services;
using Xunit;
using Xunit.Abstractions;

namespace Patterns.App.Tests;

/// <summary>
/// Round 87 (Show Bus 1.1): the wire's receipts, the clock exchange, pairing by proof with the token never on the line,
/// CONTEXT and /api/context, the /api/cmd id — real sockets against the live desk, from loopback with the exemptions
/// off — and the Stagewatch link end to end against a stand-in Stagewatch: the key in the header, the stage timer
/// following its frames, the Eye drawing its things, pause refused while it follows.
/// </summary>
public class ShowBusAppTests
{
    private const string Token = "K7QM-3XWD-P9RA";

    private readonly ITestOutputHelper _out;

    /// <summary>What a wait that runs out says beside its timeout: where each scripted Stagewatch was reached, and each desk's link.</summary>
    private readonly List<Func<string>> _seen = new();

    private readonly HashSet<AppServices> _watched = new();

    public ShowBusAppTests(ITestOutputHelper output) => _out = output;

    private static int FreePort() => TestPorts.Free();

    private static void Pump(Task task, int timeoutMs = 8000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
            if (Environment.TickCount64 > deadline) throw new TimeoutException("pumped task timed out");
        }
        task.GetAwaiter().GetResult();
    }

    private static T Pump<T>(Task<T> task, int timeoutMs = 8000)
    {
        Pump((Task)task, timeoutMs);
        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Pumps the desk until <paramref name="done"/> holds. A wait that runs out says what the link and the scripted
    /// Stagewatches saw (L64): the link's words and the addresses each Stagewatch was reached at, so a red run names a refusal
    /// rather than only that time ran out.
    /// </summary>
    private void PumpUntil(Func<bool> done, int timeoutMs = 10000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!done())
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
            if (Environment.TickCount64 > deadline)
                throw new TimeoutException("the condition never came" + (_seen.Count == 0 ? "" : " — " + string.Join("; ", _seen.Select(seen => seen()))));
        }
    }

    /// <summary>
    /// A wire connection with its first line read — ADR-016: the nonce, and no STATE, when the connection has the token to
    /// prove; the greeting STATE when it is paired from the start. Say skips STATE pushes and keeps any later NONCE.
    /// </summary>
    private sealed class Wire : IDisposable
    {
        private readonly TcpClient _client = new();
        private readonly NetworkStream _stream;
        private readonly StreamReader _reader;

        public string Nonce { get; private set; } = "";

        public Wire(int port, bool expectNonce)
        {
            Pump(_client.ConnectAsync(IPAddress.Loopback, port));
            _stream = _client.GetStream();
            _stream.Write("\n"u8);                                          // Show Bus 1.3 §13.8.5: a connector speaks first — here a blank line, which the wire ignores — and the desk greets once that byte has come.
            _reader = new StreamReader(_stream, Encoding.UTF8);
            var first = Pump(_reader.ReadLineAsync());
            if (expectNonce)
            {
                Assert.StartsWith("NONCE ", first);
                Nonce = first!["NONCE ".Length..];
            }
            else
            {
                Assert.StartsWith("STATE {", first);
            }
        }

        public string Say(string line)
        {
            _stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
            while (true)
            {
                var reply = Pump(_reader.ReadLineAsync());
                Assert.NotNull(reply);
                if (reply!.StartsWith("STATE ", StringComparison.Ordinal)) continue;
                if (reply.StartsWith("NONCE ", StringComparison.Ordinal))
                {
                    Nonce = reply["NONCE ".Length..];
                    continue;
                }
                return reply;
            }
        }

        public void Dispose() => _client.Dispose();
    }

    private static (string Status, string Body) Http(int port, string method, string path, string body = "", params (string Name, string Value)[] headers)
    {
        using var client = new TcpClient();
        Pump(client.ConnectAsync(IPAddress.Loopback, port));
        using var stream = client.GetStream();
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var ownHost = headers.Any(h => h.Name.Equals("Host", StringComparison.OrdinalIgnoreCase));      // a Host of the caller's replaces "test"
        var head = new StringBuilder($"{method} {path} HTTP/1.1\r\n{(ownHost ? "" : "Host: test\r\n")}Content-Length: {bodyBytes.Length}\r\n");
        foreach (var (name, value) in headers) head.Append($"{name}: {value}\r\n");
        head.Append("\r\n");
        stream.Write(Encoding.UTF8.GetBytes(head.ToString()));
        stream.Write(bodyBytes);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var n = Pump(stream.ReadAsync(chunk, 0, chunk.Length));
            if (n <= 0) break;
            buffer.Write(chunk, 0, n);
        }
        var text = Encoding.UTF8.GetString(buffer.ToArray());
        var cut = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        return (text[(text.IndexOf(' ') + 1)..text.IndexOf("\r\n", StringComparison.Ordinal)], cut < 0 ? "" : text[(cut + 4)..]);
    }

    [AvaloniaFact]
    public void ARemoteProvesTheTokenAgainstItsNonceAndEveryAnswerNamesItsLine()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var (trusted, plain) = (ControlService.TrustLoopback, ControlService.PlainAuthOnLoopback);
        ControlService.TrustLoopback = false;
        ControlService.PlainAuthOnLoopback = false;                              // this connection plays another machine
        try
        {
            (vm.State.Control.HttpPort, vm.State.Control.TcpPort) = TestPorts.Two();
            vm.State.Control.Token = Token;
            Dispatcher.UIThread.RunJobs();

            using var wire = new Wire(vm.State.Control.TcpPort, expectNonce: true);
            Assert.Matches("^[0-9a-f]{32}$", wire.Nonce);

            // The clock exchange: t1 echoed, the desk's read and answer stamps beside it.
            var before = ClockPing.Ms(DateTime.UtcNow);
            var pong = wire.Say("@a1 PING 1760101234567");
            Assert.StartsWith("OK @a1 PONG 1760101234567 ", pong);
            var stamps = pong.Split(' ');
            var (t2, t3) = (long.Parse(stamps[4], System.Globalization.CultureInfo.InvariantCulture), long.Parse(stamps[5], System.Globalization.CultureInfo.InvariantCulture));
            Assert.InRange(t2, before - 60_000, before + 60_000);
            Assert.True(t3 >= t2);
            Assert.Equal("OK PONG", wire.Say("PING"));                            // the bare ping as before

            Assert.StartsWith("ERR @b2 not paired", wire.Say("@b2 BLACKOUT ON"));
            Assert.Contains("plain AUTH is for this machine only", wire.Say("AUTH " + Token));
            Assert.Equal("OK", wire.Say("HELLO Stagewatch"));
            var first = wire.Nonce;
            Assert.StartsWith("ERR wrong token", wire.Say("AUTH-PROOF " + WireProof.Proof(Token, first, "FOH deck")));   // the wrong name
            Assert.Equal("OK PONG", wire.Say("PING"));                             // the fresh NONCE line follows the refusal; this reads past it
            Assert.NotEqual(first, wire.Nonce);                                    // a nonce is used once: a fresh one came
            Assert.False(services.State.Blackout);
            Assert.Equal("OK paired", wire.Say("AUTH-PROOF " + WireProof.Proof(Token, wire.Nonce, "Stagewatch")));
            Assert.Equal("OK @c3", wire.Say("@c3 BLACKOUT ON"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(services.State.Blackout);                                   // the proof is this connection's; its address earns nothing (OscAppTests)

            Assert.Matches("^OK [0-9a-f]{32}$", wire.Say("NONCE"));
            Assert.StartsWith("ERR a request id", wire.Say("@bad! STATUS"));

            // CONTEXT: the desk in the shared shape — no token anywhere in it.
            var context = wire.Say("CONTEXT");
            Assert.StartsWith("OK {", context);
            var parsed = ShowContext.Parse(context[3..]);
            Assert.NotNull(parsed);
            Assert.Equal("patterns", parsed!.Node.Kind);
            Assert.Equal(services.Kernel.ShowBusId, parsed.Node.Id);
            Assert.Contains(parsed.Items, i => i.Id == "desk");
            Assert.DoesNotContain(PairingToken.Normal(Token), PairingToken.Normal(context));

            // The web: /api/context wants the token like /api/state; /api/cmd gives the id back.
            var port = vm.State.Control.HttpPort;
            Assert.Equal("403 Forbidden", Http(port, "GET", "/api/context").Status);
            var (status, body) = Http(port, "GET", "/api/context", "", ("X-Patterns-Token", Token));
            Assert.Equal("200 OK", status);
            Assert.NotNull(ShowContext.Parse(body));
            var (cmdStatus, cmdBody) = Http(port, "POST", "/api/cmd", "@x9 PING", ("X-Patterns-Token", Token), ("X-Patterns-Client", "test"));
            Assert.Equal("200 OK", cmdStatus);
            using (var doc = JsonDocument.Parse(cmdBody))
            {
                Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("x9", doc.RootElement.GetProperty("id").GetString());
            }
            Assert.Equal("400 Bad Request", Http(port, "POST", "/api/cmd", "@!! PING", ("X-Patterns-Token", Token), ("X-Patterns-Client", "test")).Status);
        }
        finally
        {
            ControlService.TrustLoopback = trusted;
            ControlService.PlainAuthOnLoopback = plain;
            vm.State.Control.Token = "";
            services.State.Blackout = false;
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ATokenSeenInClearFromAnotherMachineIsMarkedInEveryReaderAndRefusesNothing()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var (trusted, plain) = (ControlService.TrustLoopback, ControlService.PlainAuthOnLoopback);
        try
        {
            (vm.State.Control.HttpPort, vm.State.Control.TcpPort) = TestPorts.Two();
            vm.State.Control.Token = Token;
            Dispatcher.UIThread.RunJobs();
            var port = vm.State.Control.HttpPort;
            var router = new CommandRouter(services);
            int Rows() => services.Journal.Tail(1000).Count(r => r.Kind == "TokenSeenInClear");
            var rowsBefore = Rows();

            // This machine's own plain AUTH and plain header are no crossing of the network: nothing is marked. (Its browser names
            // the desk by one of its own names — round 89: under another name it could be a forwarder's traffic, which is marked.)
            using (var own = new Wire(vm.State.Control.TcpPort, expectNonce: false))
                Assert.Equal("OK paired", own.Say("AUTH " + Token));
            Assert.Equal("200 OK", Http(port, "GET", "/api/state", "", ("Host", $"localhost:{port}"), ("X-Patterns-Token", Token)).Status);
            Assert.Empty(services.Kernel.TokenSeenInClear.For(Token));

            // Another machine (loopback plays it). A wrong token is no secret of this desk's: refused, nothing marked.
            ControlService.TrustLoopback = false;
            ControlService.PlainAuthOnLoopback = false;
            using var wire = new Wire(vm.State.Control.TcpPort, expectNonce: true);
            Assert.Contains("plain AUTH is for this machine only", wire.Say("AUTH WRNG-TKN0-0000"));
            Assert.Empty(services.Kernel.TokenSeenInClear.For(Token));

            // The token itself, plain on the wire: refused as before — and marked.
            Assert.Contains("plain AUTH is for this machine only", wire.Say("AUTH " + Token));
            var seen = Assert.Single(services.Kernel.TokenSeenInClear.For(Token));
            Assert.Equal(("127.0.0.1", "wire", 1L), (seen.Address, seen.Via, seen.Count));

            // In a header on the web remote's plain listener: answered as before (refusing nothing), the way it came added.
            Assert.Equal("200 OK", Http(port, "GET", "/api/state", "", ("X-Patterns-Token", Token)).Status);
            seen = Assert.Single(services.Kernel.TokenSeenInClear.For(Token));
            Assert.Equal(("127.0.0.1", "wire,web", 2L), (seen.Address, seen.Via, seen.Count));

            // One journal row for the address, however often it is seen; it names the address and the door, never the token.
            Assert.Equal(rowsBefore + 1, Rows());
            var row = services.Journal.Tail(1000).Last(r => r.Kind == "TokenSeenInClear");
            Assert.Equal(("Remote", "127.0.0.1", "Alert"), (row.Origin, row.Target, row.Outcome));
            Assert.Contains("rotate it: NEW TOKEN", row.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(PairingToken.Normal(Token), PairingToken.Normal(row.Message));

            // Every reader: STATE's control row, second to last with the names after it, the Super Check's REMOTE row, the Nodes and Remote
            // pages' words and the assistant's brief (which reads every amber row).
            var json = router.StateJson();
            var state = JsonDocument.Parse(json).RootElement;
            Assert.Equal(new[] { "control", "names" }, state.EnumerateObject().Select(o => o.Name).TakeLast(2));
            var control = state.GetProperty("control");
            var first = Assert.Single(control.GetProperty("clearSeen").EnumerateArray());
            Assert.Equal("127.0.0.1", first.GetProperty("address").GetString());
            Assert.Equal("wire,web", first.GetProperty("via").GetString());
            Assert.Equal("seen in clear from 127.0.0.1 — rotate it: NEW TOKEN", control.GetProperty("words").GetString());
            Assert.DoesNotContain(PairingToken.Normal(Token), PairingToken.Normal(json));
            var check = Assert.Single(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, r => r.Section == "REMOTE" && r.Item == "Pairing token");
            Assert.Equal(CheckLight.Amber, check.Light);
            Assert.Equal("seen in clear from 127.0.0.1 — rotate it: NEW TOKEN", check.Value);
            Assert.Contains("over plain http and as plain AUTH on the wire", check.Note, StringComparison.Ordinal);
            Assert.Equal("Pairing token seen in clear from 127.0.0.1 — rotate it: NEW TOKEN (Remote page, TRUST)", vm.TokenClearWords);
            Assert.Contains(services.DeskHealthWords().Attention, a => a.Contains("seen in clear from 127.0.0.1", StringComparison.Ordinal));

            // NEW TOKEN: the mark was the old token's — none stands, in any reader.
            vm.NewPairingTokenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(services.Kernel.TokenSeenInClear.For(vm.State.Control.Token));
            Assert.Equal("", vm.TokenClearWords);
            Assert.DoesNotContain(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, r => r.Item == "Pairing token");
            Assert.Empty(JsonDocument.Parse(router.StateJson()).RootElement.GetProperty("control").GetProperty("clearSeen").EnumerateArray());
        }
        finally
        {
            ControlService.TrustLoopback = trusted;
            ControlService.PlainAuthOnLoopback = plain;
            vm.State.Control.Token = "";
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void UnderRequireHttpsATokenSentInClearIsRefusedAsBeforeAndStillMarked()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var trusted = ControlService.TrustLoopback;
        try
        {
            (vm.State.Control.HttpPort, vm.State.Control.TcpPort) = TestPorts.Two();
            vm.State.Control.Token = Token;
            vm.State.Control.RequireHttps = true;
            Dispatcher.UIThread.RunJobs();
            var port = vm.State.Control.HttpPort;
            int Rows() => services.Journal.Tail(1000).Count(r => r.Kind == "TokenSeenInClear");
            var rowsBefore = Rows();

            // Another machine (loopback plays it) with no token: refused for plain, nothing marked.
            ControlService.TrustLoopback = false;
            var bare = Http(port, "GET", "/api/state");
            Assert.Equal("403 Forbidden", bare.Status);
            Assert.Empty(services.Kernel.TokenSeenInClear.For(Token));

            // The pages' cookie over plain http: refused as before — the token has crossed the network all the same, so it is marked.
            var refused = Http(port, "GET", "/api/state", "", ("Cookie", HttpHead.TokenCookie + "=" + Token));
            Assert.Equal("403 Forbidden", refused.Status);
            Assert.Contains("requires HTTPS", refused.Body, StringComparison.Ordinal);
            var seen = Assert.Single(services.Kernel.TokenSeenInClear.For(Token));
            Assert.Equal(("127.0.0.1", "web", 1L), (seen.Address, seen.Via, seen.Count));

            // The header again from the same address: counted, no second journal row.
            Assert.Equal("403 Forbidden", Http(port, "POST", "/api/cmd", "BLACKOUT", ("X-Patterns-Token", Token)).Status);
            Assert.Equal(2L, Assert.Single(services.Kernel.TokenSeenInClear.For(Token)).Count);
            Assert.Equal(rowsBefore + 1, Rows());
            var row = services.Journal.Tail(1000).Last(r => r.Kind == "TokenSeenInClear");
            Assert.Equal(("Remote", "127.0.0.1", "Alert"), (row.Origin, row.Target, row.Outcome));
            Assert.DoesNotContain(PairingToken.Normal(Token), PairingToken.Normal(row.Message));
            var control = JsonDocument.Parse(new CommandRouter(services).StateJson()).RootElement.GetProperty("control");
            Assert.Equal("web", Assert.Single(control.GetProperty("clearSeen").EnumerateArray()).GetProperty("via").GetString());
            Assert.Equal(CheckLight.Amber, Assert.Single(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, r => r.Section == "REMOTE" && r.Item == "Pairing token").Light);
        }
        finally
        {
            ControlService.TrustLoopback = trusted;
            vm.State.Control.RequireHttps = false;
            vm.State.Control.Token = "";
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AnOpenDeskSaysNoNonceAndThisMachinesPlainAuthStillPairs()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var trusted = ControlService.TrustLoopback;
        ControlService.TrustLoopback = false;
        try
        {
            (vm.State.Control.HttpPort, vm.State.Control.TcpPort) = TestPorts.Two();
            vm.State.Control.Token = "";
            Dispatcher.UIThread.RunJobs();
            using (var open = new Wire(vm.State.Control.TcpPort, expectNonce: false))
            {
                Assert.Equal("OK PONG", open.Say("PING"));                       // no NONCE line came between
                Assert.Equal("", open.Nonce);
            }
            vm.State.Control.Token = Token;
            Dispatcher.UIThread.RunJobs();
            using var local = new Wire(vm.State.Control.TcpPort, expectNonce: true);
            Assert.Equal("OK paired", local.Say("AUTH " + Token));               // from this machine, plain AUTH as before
        }
        finally
        {
            ControlService.TrustLoopback = trusted;
            vm.State.Control.Token = "";
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ADeskIsPairedFromItsFirstRunAndAnExistingSettingsFileKeepsItsChoice()
    {
        // What it holds: a first run (no settings file) is given a pairing token, and a settings file that names none keeps
        // the operator's choice of none. Both desks take the default ports (a first run has no file to name others in), so
        // each closes before the next boots: two open at once would fail the second's start, and every later default desk's.
        var fresh = TestApp.Boot();
        try
        {
            Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$", fresh.Vm.State.Control.Token);
        }
        finally
        {
            fresh.Dispose();
        }
        var kept = TestApp.Boot(prepare: dir => File.WriteAllText(Path.Combine(dir, "patterns.settings.json"), "{}"));
        try
        {
            Assert.Equal("", kept.Vm.State.Control.Token);
        }
        finally
        {
            kept.Dispose();
        }
    }

    /// <summary>
    /// A stand-in Stagewatch: /ws answers with state frames and pongs, /api/context with its context; it records the
    /// Authorization header it was dialled with. While <see cref="Stuck"/> it does what Stagewatch does when its show thread
    /// stops turning over: no frame, the stuck beat instead — the same bytes (Stagewatch's WebServer.cs StuckBeat).
    /// Round 91: it speaks Stagewatch 2.18's /ws — every dial upgraded, a node link's verdict before any frame
    /// (<see cref="StagewatchBytes"/>, or <see cref="First"/> when a test sets it; none while <see cref="Legacy"/>), a word
    /// said again on an open socket (<see cref="Say"/>), a viewing code's refusal and the close after it — and answers the
    /// node routes, each request recorded with the key it carried.
    /// </summary>
    private sealed class FakeStagewatch : IDisposable
    {
        public const string StuckBeat = "{\"type\":\"beat\",\"live\":false}";

        private readonly ITestOutputHelper _out;
        private readonly HttpListener _listener = new();

        /// <summary>
        /// L64: every address a request arrived on, with how many came there. The listener is bound by a name, so this is the
        /// address the name's first resolution gave it — ::1 on a machine whose resolver puts localhost's ::1 first, 127.0.0.1
        /// where it puts 127.0.0.1 first — which the test output carries and the CI log prints.
        /// </summary>
        private readonly ConcurrentDictionary<string, int> _arrivedAt = new(StringComparer.Ordinal);
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentDictionary<WebSocket, SemaphoreSlim> _open = new();
        private volatile string _authorization = "";
        private volatile string _url = "";
        private int _pings;
        private int _contextReads;
        private int _stuckBeats;
        private int _dials;
        private int _drops;
        private int _stays;

        public int Port { get; }
        public string Authorization => _authorization;
        public string Url => _url;
        public int Pings => Volatile.Read(ref _pings);
        public int ContextReads => Volatile.Read(ref _contextReads);
        public int StuckBeats => Volatile.Read(ref _stuckBeats);

        /// <summary>How many times /ws was dialled (a link= socket, asking for LINK, apart).</summary>
        public int Dials => Volatile.Read(ref _dials);

        /// <summary>Round 96: how many link= sockets asked for LINK, which this Stagewatch, older than LINK, does not speak.</summary>
        public int LinkAsks => Volatile.Read(ref _linkAsks);

        private int _linkAsks;

        /// <summary>How many sockets the far end cut (<see cref="DropAfterMs"/>), each counted as it is cut.</summary>
        public int Drops => Volatile.Read(ref _drops);

        /// <summary>How many dials were counted while <see cref="DropAfterMs"/> was 0 — sockets the far end never cuts.</summary>
        public int Stays => Volatile.Read(ref _stays);

        /// <summary>Every request in arrival order: a /ws dial as "ws", else "METHOD path", with the Authorization it carried ("" for none).</summary>
        public readonly ConcurrentQueue<(string What, string Authorization)> Requests = new();

        /// <summary>The requests that carried the key — every one but a dial.</summary>
        public int KeyedCalls => Requests.Count(r => r.What != "ws" && r.Authorization.Length > 0);

        /// <summary>Its show thread has stopped: every answer to a ping is the pong and the stuck beat, never a frame.</summary>
        public volatile bool Stuck;

        /// <summary>/api/context answers (else 404, as an older Stagewatch does), and what its Lighting item says.</summary>
        public volatile bool ServeContext = true;

        public volatile string LightingState = "standing by: LX 12";

        /// <summary>A Stagewatch before 2.18 (2.16's bytes): no verdict — the first message is a frame — and a context taken says nothing of its proof.</summary>
        public volatile bool Legacy;

        /// <summary>The first message every dial hears in place of the verdict its key earns; null: as a Stagewatch 2.18 would.</summary>
        public volatile string? First;

        /// <summary>After <see cref="First"/>, the socket is closed (the viewing code's refusal).</summary>
        public volatile bool CloseAfterFirst;

        /// <summary>How long a dial waits after its upgrade before it hears anything (a busy show thread, a slow path).</summary>
        public volatile int FirstDelayMs;

        /// <summary>When each ping arrived, on the test's clock (ms).</summary>
        public readonly ConcurrentQueue<long> PingTimes = new();

        /// <summary>How long GET /api/context takes to answer — a side call slow on its own lane.</summary>
        public volatile int ContextDelayMs;

        /// <summary>Every pong names a ping that was never sent (its t one less): no sample may come of it.</summary>
        public volatile bool ForgePongs;

        /// <summary>Each socket is closed by the far end this long after its upgrade, as it stood when the dial was counted; 0: never.</summary>
        public volatile int DropAfterMs;

        /// <summary>The far end says nothing more on any socket — no pong, no frame — and keeps it open.</summary>
        public volatile bool Silent;

        /// <summary>The frame every socket counted from now hears in place of the one it was made with (a Stagewatch run again); null: that one.</summary>
        public volatile string? FrameNow;

        /// <summary>How long POST /api/peers/context takes to answer — past the side call's time, no answer at all.</summary>
        public volatile int PostContextDelayMs;

        /// <summary>While set, POST /api/peers/context is answered only once the test completes it: the answer held after the post arrived.</summary>
        public volatile TaskCompletionSource? PostHeld;

        /// <summary>The timestamp (<see cref="Stopwatch.GetTimestamp"/>) the last post held by <see cref="PostHeld"/> arrived at.</summary>
        public long PostHeldSince;

        /// <summary>What POST /api/peers/context answers: the status line, its JSON body and a Retry-After (0: none).</summary>
        public volatile string ContextStatus = "";

        public volatile string ContextBody = "";

        public volatile int ContextRetryAfter;

        /// <summary>Where requests arrived, in words: "reached at ::1 (12 requests)", or "never reached".</summary>
        public string ReachedAt => _arrivedAt.IsEmpty
            ? "never reached"
            : "reached at " + string.Join(", ", _arrivedAt.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => a.Value == 1 ? $"{a.Key} (1 request)" : $"{a.Key} ({a.Value} requests)"));

        /// <summary>
        /// Listening by the name localhost — wherever the machine's resolver puts it first. A wait of <paramref name="test"/>
        /// that runs out says where it was reached and what <paramref name="desk"/>'s link said; its output, where it was reached.
        /// </summary>
        public FakeStagewatch(ShowBusAppTests test, AppServices desk, string frame)
        {
            _out = test._out;
            Port = FreePort();
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            test._seen.Add(() => $"the scripted Stagewatch on localhost:{Port} {ReachedAt}");
            if (test._watched.Add(desk)) test._seen.Add(() => "this desk's " + desk.Kernel.Stagewatch.Status);
            _ = Task.Run(() => Serve(frame), _cts.Token);
        }

        /// <summary>A word on every open socket, as Stagewatch sends a fresh verdict when a key, its binding or the PIN changes.</summary>
        public void Say(string json)
        {
            foreach (var (ws, gate) in _open)
            {
                gate.Wait(_cts.Token);
                try
                {
                    ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, _cts.Token).GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or OperationCanceledException)
                {
                    // a socket that closed under it: nothing to say to
                }
                finally
                {
                    gate.Release();
                }
            }
        }

        private async Task Serve(string frame)
        {
            while (!_cts.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (Exception) { return; }
                _ = Task.Run(async () =>
                {
                    _arrivedAt.AddOrUpdate(ctx.Request.LocalEndPoint.Address.ToString(), 1, (_, n) => n + 1);
                    var auth = ctx.Request.Headers["Authorization"] ?? "";
                    if (ctx.Request.Url!.AbsolutePath == "/ws" && ctx.Request.IsWebSocketRequest && ctx.Request.QueryString["link"] is not null)
                    {
                        // Round 96: a Stagewatch older than LINK reads a link= socket as a node link that carries nothing, and its first
                        // message is no offer. Counted apart from the dials, so each test reads the level-0 link it was written for.
                        Interlocked.Increment(ref _linkAsks);
                        var asked = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
                        var said = First ?? (Legacy ? null : StagewatchBytes.FirstFor(ctx.Request.Url.Query, auth)) ?? FrameNow ?? frame;
                        try
                        {
                            await asked.SendAsync(Encoding.UTF8.GetBytes(said), WebSocketMessageType.Text, true, _cts.Token);
                            var ignored = new byte[4096];
                            while (asked.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                                if ((await asked.ReceiveAsync(ignored, _cts.Token)).MessageType == WebSocketMessageType.Close) break;
                        }
                        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
                        {
                            // the desk let the socket go, to dial again with its bearer
                        }
                        return;
                    }
                    if (ctx.Request.Url!.AbsolutePath == "/ws" && ctx.Request.IsWebSocketRequest)
                    {
                        // What this connection drops after and which run's frames it hears are fixed as it is counted: a test that
                        // sees the count and then changes them changes the next connection, never this one.
                        var after = DropAfterMs;
                        var shown = FrameNow ?? frame;
                        if (after <= 0) Interlocked.Increment(ref _stays);
                        Interlocked.Increment(ref _dials);
                        Requests.Enqueue(("ws", auth));
                        _authorization = auth;
                        _url = ctx.Request.Url.ToString();
                        var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
                        var gate = new SemaphoreSlim(1, 1);
                        if (FirstDelayMs > 0) await Task.Delay(FirstDelayMs, _cts.Token);
                        var first = First ?? (Legacy ? null : StagewatchBytes.FirstFor(ctx.Request.Url.Query, auth));
                        if (first is not null)
                        {
                            Requests.Enqueue(("first", ""));                                       // where the socket's first word falls among the requests
                            await ws.SendAsync(Encoding.UTF8.GetBytes(first), WebSocketMessageType.Text, true, _cts.Token);
                        }
                        if (CloseAfterFirst)
                        {
                            await ws.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "viewing code", _cts.Token);
                            return;
                        }
                        _open[ws] = gate;
                        if (after > 0)
                        {
                            // The far end drops the link: the socket and its connection cut, no close handshake.
                            _ = Task.Run(async () =>
                            {
                                try
                                {
                                    await Task.Delay(after, _cts.Token);
                                }
                                catch (OperationCanceledException)
                                {
                                    return;
                                }
                                Interlocked.Increment(ref _drops);                              // counted before the cut, so before the redial it brings
                                ws.Abort();
                                ctx.Response.Abort();
                            }, _cts.Token);
                        }
                        try
                        {
                            await SendShow(ws, gate, shown);
                            var buffer = new byte[4096];
                            while (ws.State == WebSocketState.Open && !_cts.IsCancellationRequested)
                            {
                                var r = await ws.ReceiveAsync(buffer, _cts.Token);
                                if (r.MessageType == WebSocketMessageType.Close) break;
                                using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, r.Count));
                                if (doc.RootElement.GetProperty("cmd").GetString() == "ping")
                                {
                                    Interlocked.Increment(ref _pings);
                                    PingTimes.Enqueue(Environment.TickCount64);
                                    if (Silent) continue;
                                    var t = doc.RootElement.GetProperty("t").GetInt64() - (ForgePongs ? 1 : 0);
                                    var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                                    await Send(ws, gate, $"{{\"type\":\"pong\",\"t\":{t},\"t2\":{now},\"t3\":{now}}}");
                                    await SendShow(ws, gate, shown);
                                }
                            }
                        }
                        finally
                        {
                            _open.TryRemove(ws, out _);
                        }
                        return;
                    }
                    var path = ctx.Request.Url.AbsolutePath;
                    Requests.Enqueue((ctx.Request.HttpMethod + " " + ctx.Request.Url.PathAndQuery, auth));
                    if (path == "/api/context") Interlocked.Increment(ref _contextReads);
                    if (path == "/api/context" && ContextDelayMs > 0) await Task.Delay(ContextDelayMs, _cts.Token);
                    if (path == "/api/peers/context" && PostContextDelayMs > 0) await Task.Delay(PostContextDelayMs, _cts.Token);
                    if (path == "/api/peers/context" && PostHeld is { } held)
                    {
                        Interlocked.Exchange(ref PostHeldSince, Stopwatch.GetTimestamp());
                        await held.Task.WaitAsync(_cts.Token);
                    }
                    var (status, body, retryAfter) = path switch
                    {
                        "/api/context" when ServeContext => (200,
                            "{\"v\":1,\"node\":{\"t\":\"main\",\"id\":\"a1b2c3d4\",\"name\":\"Hall A\"},\"at\":1,\"light\":\"amber\",\"headline\":\"Keynote — 12:30 left · Lighting standing by\","
                            + "\"items\":[{\"id\":\"timer\",\"kind\":\"timer\",\"label\":\"Keynote — Ana\",\"light\":\"green\",\"state\":\"running, 12:30 left\"},"
                            + "{\"id\":\"cue:lighting\",\"kind\":\"department\",\"label\":\"Lighting\",\"light\":\"amber\",\"state\":\"" + LightingState + "\"}],\"links\":[],\"recent\":[],\"commands\":[],\"peers\":[]}", 0),
                        "/api/peers/context" when ContextStatus.Length > 0 => (int.Parse(ContextStatus, System.Globalization.CultureInfo.InvariantCulture), ContextBody, ContextRetryAfter),
                        "/api/peers/context" => (200, Legacy ? "{\"ok\":true}" : "{\"ok\":true,\"verified\":\"key\"}", 0),
                        _ => (404, "not here", 0),
                    };
                    ctx.Response.StatusCode = status;
                    if (retryAfter > 0) ctx.Response.Headers["Retry-After"] = retryAfter.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var bytes = Encoding.UTF8.GetBytes(body);
                    await ctx.Response.OutputStream.WriteAsync(bytes, _cts.Token);
                    ctx.Response.Close();
                }, _cts.Token);
            }
        }

        private async Task Send(WebSocket ws, SemaphoreSlim gate, string text)
        {
            await gate.WaitAsync(_cts.Token);
            try
            {
                await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, _cts.Token);
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>What the show says on the socket: the frame while it turns over, the stuck beat while it does not.</summary>
        private async Task SendShow(WebSocket ws, SemaphoreSlim gate, string frame)
        {
            if (Stuck) Interlocked.Increment(ref _stuckBeats);
            await Send(ws, gate, Stuck ? StuckBeat : frame);
        }

        private int _disposed;

        /// <summary>Gone: its listener closed and its links dropped. Once is enough — a test that ends it early still owns it.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _cts.Cancel();
            _listener.Close();
            _cts.Dispose();
            _out.WriteLine($"Scripted Stagewatch (an HttpListener on localhost:{Port}): {ReachedAt}.");     // L64: the CI log prints these lines
        }
    }

    [AvaloniaFact]
    public void TheStageTimerFollowsALinkedStagewatchAndTheEyeDrawsItsThings()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, "{\"type\":\"state\",\"v\":1,\"seq\":3,\"mode\":\"countdown\",\"state\":\"running\",\"seconds\":750,\"total\":1800,\"text\":\"12:30\",\"phase\":\"warning\",\"title\":\"Keynote — Ana\",\"next\":\"Panel\"}");
        try
        {
            var link = vm.State.Control.Stagewatch;
            link.Host = "localhost:" + stagewatch.Port;
            link.ApiKey = "swk_testkey";
            link.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            PumpUntil(() => services.Stage.Following.Length > 0);

            Assert.Equal("Bearer swk_testkey", stagewatch.Authorization);           // the key in the header…
            Assert.DoesNotContain("swk_", stagewatch.Url);                          // …never in the URL
            Assert.Equal("localhost", services.Stage.Following);
            var time = services.Stage.Time();
            Assert.Equal(Patterns.Core.Services.StageTimerPhase.Running, time.Phase);
            Assert.InRange(time.RemainingSeconds, 740, 750.5);
            Assert.Equal("amber", time.Colour);
            Assert.False(services.Stage.Pause().Ok);                                 // the timer is the Stagewatch's
            Assert.Contains("follows Stagewatch", services.Stage.Pause().Message);
            using (var doc = JsonDocument.Parse(services.Stage.StatusJson()))
            {
                Assert.Equal("live", doc.RootElement.GetProperty("follows").GetProperty("state").GetString());
                Assert.Equal("Keynote — Ana", doc.RootElement.GetProperty("timer").GetProperty("label").GetString());
            }

            // Its context lands: the Eye draws the Stagewatch and its own things; the brief and STATE read them.
            PumpUntil(() => services.Kernel.Stagewatch.Sight.Context is not null);
            services.Eye.Refresh();
            Assert.Contains(services.Eye.Graph.Nodes, n => n.Kind == Patterns.Core.Services.EyeKind.ShowApp && n.Sub.StartsWith("Keynote", StringComparison.Ordinal));
            Assert.Contains(services.Eye.Graph.Nodes, n => n.Kind == Patterns.Core.Services.EyeKind.ShowAppItem && n.Label == "Lighting");
            Assert.Contains(ShowBusView.BriefLines(services.Apps(DateTime.UtcNow)), l => l.Contains("Lighting (department) — amber", StringComparison.Ordinal));
            using (var state = JsonDocument.Parse(services.Router.StateJson()))
            {
                var sw = state.RootElement.GetProperty("bus").GetProperty("stagewatch");
                Assert.Equal("live", sw.GetProperty("state").GetString());
                Assert.True(sw.GetProperty("following").GetBoolean());
                Assert.Equal("amber", sw.GetProperty("light").GetString());
            }
            PumpUntil(() => stagewatch.Pings > 0);                                      // the beat is the clock exchange
            PumpUntil(() => services.Kernel.Stagewatch.ClockOffset is not null);

            // Off: this desk's own stage timer runs again.
            link.Enabled = false;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            Assert.Equal("", services.Stage.Following);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// The Eye's gather works by revisions (the Eye design's EYE.3): a still link and a still desk rebuild nothing tick after tick —
    /// not even with a lit Super Check row whose reading runs on (the Desk tick row, pinned red by the baseline, its readings moving with
    /// every real tick of the window), which the Eye says without its number — and the apps' revision stands.
    /// </summary>
    [AvaloniaFact]
    public void ALinkedStagewatchStandingStillRebuildsNothingTickAfterTick()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Kernel.Stagewatch.Sight.Context is not null);
            PumpUntil(() => stagewatch.Pings > 0);
            // The count begins once the desk has taken its own first readings (its status tick, its sampler's sample of the process's
            // contained errors), never on a desk younger than its own 1 s clocks.
            var still = StillDesk.Baseline(services);
            var rev = services.AppsRev;
            Assert.True(rev > 0);
            Assert.Contains(services.Apps(DateTime.UtcNow), a => ShowBusView.LinkedApp(a) && a.KindWords == "Stagewatch");
            var ticks = 0;
            var deadline = Environment.TickCount64 + 3000;
            while (Environment.TickCount64 < deadline)
            {
                Thread.Sleep(100);
                Dispatcher.UIThread.RunJobs();
                services.Eye.Refresh();
                ticks++;
            }
            // A rebuild names every node that moved, with the contained errors counted at both ends of the window.
            StillDesk.AssertStill(services, still, ticks, "a still link");
            Assert.True(rev == services.AppsRev, $"the apps' revision moved {services.AppsRev - rev} times in {ticks} ticks — {StillDesk.Moved(still.Graph, services.Eye.Graph)}");
            // The gather handed the hash the revision it took with the apps, in the apps' place.
            Assert.Equal(services.AppsRev, services.Eye.AppsRev);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    private const string RunningFrame = "{\"type\":\"state\",\"v\":1,\"seq\":3,\"mode\":\"countdown\",\"state\":\"running\",\"seconds\":750,\"total\":1800,\"text\":\"12:30\",\"phase\":\"warning\",\"title\":\"Keynote — Ana\",\"next\":\"Panel\"}";

    /// <summary>The desk's log lines that carry these words (the boot's own patterns.log).</summary>
    private static int LogLines(string dir, string words)
        => File.ReadAllLines(Path.Combine(dir, "patterns.log")).Count(l => l.Contains(words, StringComparison.Ordinal));

    /// <summary>
    /// The desk's log lines that carry these words, counted once the first has landed. The link writes its line after the fact it
    /// says is published, and after a key's hold is kept on disk (Show Bus 1.3 §13.15.3: the hold before any further I/O), so a
    /// reader that has seen the fact waits for the line rather than reading the file the moment the fact shows.
    /// </summary>
    private int Logged(string dir, string words)
    {
        PumpUntil(() => LogLines(dir, words) > 0, 15000);
        return LogLines(dir, words);
    }

    private static JsonElement StagewatchRow(AppServices services)
        => JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus").GetProperty("stagewatch").Clone();

    private static void Link(MainViewModel vm, AppServices services, FakeStagewatch stagewatch)
    {
        var link = vm.State.Control.Stagewatch;
        link.Host = "localhost:" + stagewatch.Port;
        link.ApiKey = "swk_testkey";
        link.Enabled = true;
        Dispatcher.UIThread.RunJobs();
        services.Kernel.Stagewatch.Reconcile();
    }

    [AvaloniaFact]
    public void AStuckStagewatchShowsNoTimeEverywhereAndItsNextFrameBringsTheTimeBack()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        const string stuckLine = "Stagewatch link: localhost says its show is stuck — the stage shows no time.";
        const string runsLine = "Stagewatch link: localhost's show runs again.";
        var trusted = ControlService.TrustLoopback;
        ControlService.TrustLoopback = false;                                                         // the stage page reads as a speaker's screen would
        try
        {
            (vm.State.Control.HttpPort, vm.State.Control.TcpPort) = TestPorts.Two();
            Dispatcher.UIThread.RunJobs();
            using var page = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{vm.State.Control.HttpPort}/") };
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && services.Kernel.Stagewatch.Sight.Context is not null);
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
            Assert.False(StagewatchRow(services).GetProperty("stuck").GetBoolean());

            // Its context goes unanswered first, so below nothing but the stall itself can wake a waiting stage page.
            stagewatch.ServeContext = false;
            var unanswered = stagewatch.ContextReads;
            PumpUntil(() => stagewatch.ContextReads > unanswered, 20000);

            // Its show thread stops: Stagewatch sends the stuck beat — its bytes as it sends them today — and no frame. The
            // speaker's page, waiting on its long-poll, hears it within a beat, not at the poll's 25 s: no seq moved and no
            // context landed, so the stall alone moved the page's revision.
            var since = services.Stage.Rev;
            stagewatch.Stuck = true;
            var started = Environment.TickCount64;
            while (true)
            {
                using var polled = JsonDocument.Parse(Pump(page.GetStringAsync($"api/stage?since={since}"), 15000));
                if (polled.RootElement.GetProperty("follows").GetProperty("stuck").GetBoolean())
                {
                    Assert.Equal("idle", polled.RootElement.GetProperty("timer").GetProperty("phase").GetString());
                    break;
                }
                since = polled.RootElement.GetProperty("rev").GetInt64();                                 // a frame already on its way when it stopped
            }
            Assert.True(Environment.TickCount64 - started < 10000, $"the stage page heard the stall after {Environment.TickCount64 - started} ms");

            var sight = services.Kernel.Stagewatch.Sight;
            Assert.Equal(ShowBusState.Live, sight.State);                                           // the pongs still come: the link is live
            Assert.True(sight.Stuck);
            Assert.False(sight.Frame!.Live);
            Assert.Equal(StageTimerPhase.Idle, services.Stage.Time().Phase);
            Assert.Equal("localhost", services.Stage.Following);                                     // still its timer: the verbs stay its
            Assert.Contains("follows Stagewatch", services.Stage.Pause().Message);
            Assert.Contains("says its show is stuck — the stage shows no time", services.Kernel.Stagewatch.Status);
            Assert.Equal("Stage timer shows no time — following Stagewatch localhost, which says its show is stuck.", services.Stage.StatusLine);
            Assert.Equal("No time shown — Stagewatch localhost says its show is stuck", services.Stage.NoTimeLabel);
            using (var doc = JsonDocument.Parse(services.Stage.StatusJson()))
            {
                Assert.True(doc.RootElement.GetProperty("follows").GetProperty("stuck").GetBoolean());
                Assert.Contains("the time is not shown", doc.RootElement.GetProperty("follows").GetProperty("words").GetString());
                Assert.Equal("idle", doc.RootElement.GetProperty("timer").GetProperty("phase").GetString());
            }

            // STATE: the link live, no time in the row, the light no better than amber, the mark at the row's end.
            var row = StagewatchRow(services);
            Assert.Equal("live", row.GetProperty("state").GetString());
            Assert.True(row.GetProperty("following").GetBoolean());
            Assert.Equal("", row.GetProperty("text").GetString());
            Assert.Equal("amber", row.GetProperty("light").GetString());
            Assert.Equal(ShowBusView.StuckWords, row.GetProperty("headline").GetString());
            Assert.True(row.GetProperty("stuck").GetBoolean());
            Assert.Equal(new[] { "stuck", "carrier", "key", "held", "link", "follow", "pending", "keyFor", "windows" }, row.EnumerateObject().Select(p => p.Name).TakeLast(9));   // stuck appended, the carrier after it, then the key (round 91), the hold (Show Bus 1.3 §2), the link's record (§13.16.3), G34's follow, pending and keyFor, and the windows granted this desk (§12.4)
            Assert.Equal("plain", row.GetProperty("carrier").GetString());                              // this machine's Stagewatch, the key over plain ws

            // The Eye: the card amber, the link live and amber, its timer "?" with no time, red as the show follows it; the Nodes card; the brief.
            services.Eye.Refresh();
            var card = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowApp && n.Label.StartsWith("Stagewatch", StringComparison.Ordinal));
            Assert.Equal((CheckLight.Amber, ShowBusView.StuckWords), (card.Light, card.Sub));
            Assert.Equal(CheckLight.Amber, services.Eye.Graph.Edges.Single(e => e.From == card.Id && e.To == EyeGraph.DeskId).Light);
            var timer = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowAppItem && n.Label == "Keynote — Ana");
            Assert.Equal((CheckLight.Red, ShowBusView.NoTimeWords), (timer.Light, timer.Sub));
            Assert.Equal(CheckLight.Amber, services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowAppItem && n.Label == "Lighting").Light);
            services.Nodes.Poll();
            var nodesCard = Assert.Single(services.Nodes.ShowApps, c => c.Linked);
            Assert.Equal("#FFB020", nodesCard.Hue);
            Assert.Contains(ShowBusView.StuckWords, nodesCard.Line);
            var brief = ShowBusView.BriefLines(services.Apps(DateTime.UtcNow));
            Assert.Contains(brief, l => l.Contains("— linked — amber: says its show is stuck — no time shown", StringComparison.Ordinal));
            Assert.Contains(brief, l => l.Contains("Keynote — Ana (timer) — red: " + ShowBusView.NoTimeWords, StringComparison.Ordinal));   // "?" and red: the show follows it

            // Its context answers again beside the stall: what it says now is taken, and its timer still shows no time.
            stagewatch.LightingState = "GO: LX 13";
            stagewatch.ServeContext = true;
            PumpUntil(() =>
            {
                Assert.Equal(StageTimerPhase.Idle, services.Stage.Time().Phase);
                return services.Kernel.Stagewatch.Sight.Context?.Items.Any(i => i.State == "GO: LX 13") == true && stagewatch.StuckBeats >= 3;
            }, 20000);
            services.Eye.Refresh();
            Assert.Equal("GO: LX 13", services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowAppItem && n.Label == "Lighting").Sub);
            Assert.Equal((CheckLight.Red, ShowBusView.NoTimeWords), services.Eye.Graph.Nodes.Where(n => n.Kind == EyeKind.ShowAppItem && n.Label == "Keynote — Ana").Select(n => (n.Light, n.Sub)).Single());
            Assert.True(services.Kernel.Stagewatch.Sight.Stuck);
            Assert.Equal(1, LogLines(b.Dir, stuckLine));                                              // one line, however many beats

            // Its next frame: the time back, the mark gone, one line.
            stagewatch.Stuck = false;
            PumpUntil(() => services.Stage.Time().Phase == StageTimerPhase.Running);
            Assert.False(services.Kernel.Stagewatch.Sight.Stuck);
            Assert.True(services.Kernel.Stagewatch.Sight.Frame!.Live);
            Assert.Equal("No timer running", services.Stage.NoTimeLabel);
            Assert.EndsWith("— following Stagewatch localhost.", services.Stage.StatusLine);
            row = StagewatchRow(services);
            Assert.False(row.GetProperty("stuck").GetBoolean());
            Assert.Equal("12:30", row.GetProperty("text").GetString());
            services.Eye.Refresh();
            Assert.Equal(CheckLight.Green, services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowAppItem && n.Label == "Keynote — Ana").Light);
            Assert.Equal(1, LogLines(b.Dir, runsLine));
            Assert.Equal(1, LogLines(b.Dir, stuckLine));
        }
        finally
        {
            ControlService.TrustLoopback = trusted;
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AStagewatchStuckBeforeItsFirstFrameLeavesTheDesksTimer()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { Stuck = true };
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Kernel.Stagewatch.Sight.Stuck);
            Assert.Equal("", services.Stage.Following);                                               // no frame held: nothing to follow
            Assert.DoesNotContain("follows Stagewatch", services.Stage.Pause().Message);              // the desk's own timer and its verbs
            Assert.StartsWith("OK", TestApp.Pump(services.Router.ExecuteAsync(ControlProtocol.Parse("COUNTDOWN START 5"))));
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
            Assert.EndsWith("— Stagewatch localhost says its show is stuck — this desk's own stage timer runs until its first frame.", services.Stage.StatusLine);
            Assert.True(services.Stage.Pause().Ok);
            var row = StagewatchRow(services);
            Assert.Equal("live", row.GetProperty("state").GetString());
            Assert.False(row.GetProperty("following").GetBoolean());
            Assert.True(row.GetProperty("stuck").GetBoolean());
            Assert.Equal("amber", row.GetProperty("light").GetString());
            using (var doc = JsonDocument.Parse(services.Stage.StatusJson()))
            {
                var follows = doc.RootElement.GetProperty("follows");
                Assert.True(follows.GetProperty("stuck").GetBoolean());
                Assert.Equal("Stagewatch localhost says its show is stuck — this desk's own stage timer runs until its first frame", follows.GetProperty("words").GetString());
            }

            // Its first frame once it turns over: the stage follows it.
            stagewatch.Stuck = false;
            PumpUntil(() => services.Stage.Following.Length > 0);
            Assert.False(services.Kernel.Stagewatch.Sight.Stuck);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>A Stagewatch's hello on the show network as the desk's beacon hears it, its doors at this machine's loopback name.</summary>
    private static void Hello(AppServices services, string id, string name, int port)
        => services.Kernel.Beacon.ShowBus.Hear(Encoding.UTF8.GetBytes($"{{\"t\":\"main\",\"v\":1,\"id\":\"{id}\",\"name\":\"{name}\",\"ports\":{{\"http\":{port},\"ws\":{port}}},\"caps\":[\"context\"]}}"), "localhost", DateTime.UtcNow, "not-this-desk");

    [AvaloniaFact]
    public void AStallSaidByOneStagewatchIsNeverClaimedOfTheNextOneTheShowNetworkOffers()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var hallB = new FakeStagewatch(this, services, RunningFrame) { Stuck = true };
        using var annex = new FakeStagewatch(this, services, RunningFrame);
        const string movedOn = "Stagewatch link: connected to Annex — Hall B, whose show was stuck, is no longer followed.";
        try
        {
            // Found on the show network, no address typed: the one Stagewatch heard is dialled, and its show is stuck.
            Hello(services, "b0b0b0b0", "Hall B", hallB.Port);
            var link = vm.State.Control.Stagewatch;
            link.Host = "";
            link.ApiKey = "swk_testkey";
            link.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            PumpUntil(() =>
            {
                Hello(services, "b0b0b0b0", "Hall B", hallB.Port);
                return services.Kernel.Stagewatch.Sight is { Name: "Hall B", Stuck: true };
            }, 20000);
            Assert.Equal(1, LogLines(b.Dir, "Stagewatch link: Hall B says its show is stuck"));

            // Hall B goes away and the show network offers another Stagewatch: the redial reaches Annex, whose show was never
            // said stuck — no mark, no "runs again" said of it, one line saying the stuck one is no longer followed.
            hallB.Dispose();
            PumpUntil(() =>
            {
                Hello(services, "a0a0a0a0", "Annex", annex.Port);                                     // the one still heard
                return services.Kernel.Stagewatch.Sight is { Name: "Annex", Frame: not null } && services.Stage.Following == "Annex";
            }, 30000);
            Assert.False(services.Kernel.Stagewatch.Sight.Stuck);
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
            Assert.Equal(1, LogLines(b.Dir, movedOn));
            Assert.Equal(0, LogLines(b.Dir, "show runs again"));
            Assert.False(StagewatchRow(services).GetProperty("stuck").GetBoolean());
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    // ---- Show Bus 1.3 §13.16.4: the link's record in every reader -----------------------------------------------------

    /// <summary>
    /// Show Bus 1.3 §13.16.3–4 and §13.16.7: the link's one record reaches every reader this desk has — STATE's
    /// <c>bus.stagewatch.link</c> at the row's end, the Eye's card and its Follows edge, the Nodes card, the Run strip, the context's
    /// <c>link:stagewatch</c> item with its row to the Stagewatch and the <c>peers</c> row's three fields, the assistant's facts and the
    /// Super Check's "Show network links" row — each taking the record's state, light, mark and words, none a light of its own; and
    /// each change of its state is one journal row and one log line, never one per beat. At level 0 a key taken is amber, legacy.
    /// </summary>
    [AvaloniaFact]
    public void TheLinksRecordReachesEveryReaderAndEachChangeIsOneJournalRowAndOneLogLine()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        var link = services.Kernel.Stagewatch;
        const string id = "c0c0c0c0";
        try
        {
            // Off: the record says so, STATE carries it after the hold — G34's follow, pending and keyFor after it — and no reader shows a link that is not there.
            Assert.Equal(("off", "grey", "○"), (link.Record.State, link.Record.Light, link.Record.Mark));
            var quiet = StagewatchRow(services);
            Assert.Equal(new[] { "held", "link", "follow", "pending", "keyFor", "windows" }, quiet.EnumerateObject().Select(p => p.Name).TakeLast(6));
            Assert.Equal(0, quiet.GetProperty("windows").GetArrayLength());                                    // no window granted: an empty list, never absent
            Assert.Equal("off", quiet.GetProperty("link").GetProperty("state").GetString());
            Assert.DoesNotContain("STAGEWATCH", services.GlanceWords, StringComparison.Ordinal);
            Assert.DoesNotContain(ShowContext.Parse(services.ContextJson())!.Items, i => i.Kind == "link");
            var none = Assert.Single(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, r => r.Item == "Show network links");
            Assert.Equal(("SHOW NETWORK", CheckLight.Grey, "none on"), (none.Section, none.Light, none.Value));

            // Found on the show network and linked with a key it takes: the record is live, level 0, legacy — amber.
            Hello(services, id, "Hall C", stagewatch.Port);
            var settings = vm.State.Control.Stagewatch;
            settings.Host = "";
            settings.ApiKey = "swk_testkey";
            settings.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            link.Reconcile();
            PumpUntil(() =>
            {
                Hello(services, id, "Hall C", stagewatch.Port);
                return services.Stage.Following.Length > 0 && link.Key.Word == "key" && link.Record.State == "live" && link.Sight.Context is not null;
            }, 20000);
            Hello(services, id, "Hall C", stagewatch.Port);
            var r = link.Record;
            Assert.Equal(("live", "amber", "△", 0, "legacy", "local", id, "Hall C"), (r.State, r.Light, r.Mark, r.Level, r.Proof, r.Tls, r.PeerId, r.PeerName));
            Assert.Equal(new[] { "legacy" }, r.Flags);

            // STATE: the record, one object after the hold (G34's follow, pending and keyFor after it), in 13.16.3's fields; the row's own light no better than it.
            var row = StagewatchRow(services);
            Assert.Equal(new[] { "held", "link", "follow", "pending", "keyFor", "windows" }, row.EnumerateObject().Select(p => p.Name).TakeLast(6));
            var json = row.GetProperty("link");
            Assert.Equal(new[] { "peer", "carrier", "level", "tls", "pin", "proof", "kid", "scope", "state", "refusal", "show", "flags", "light", "mark", "words", "since", "heardMs", "attempt", "nextMs", "clock", "counts", "floor" },
                json.EnumerateObject().Select(p => p.Name));
            Assert.Equal(("live", "amber", "△", id, "ws"), (json.GetProperty("state").GetString(), json.GetProperty("light").GetString(), json.GetProperty("mark").GetString(),
                json.GetProperty("peer").GetProperty("id").GetString(), json.GetProperty("carrier").GetString()));
            Assert.Equal(r.Kid, json.GetProperty("kid").GetString());
            Assert.Equal("amber", row.GetProperty("light").GetString());
            Assert.DoesNotContain("swk_", row.GetRawText(), StringComparison.Ordinal);

            // The Eye: its card amber with the record's words among its own, its Follows edge the record's light, mark and words.
            services.Eye.Refresh();
            var card = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowApp && n.Label.StartsWith("Stagewatch", StringComparison.Ordinal));
            Assert.Equal(CheckLight.Amber, card.Light);
            Assert.Contains("the link: " + r.Steady, card.Words);
            var edge = services.Eye.Graph.Edges.Single(e => e.From == card.Id && e.To == EyeGraph.DeskId);
            Assert.Equal((EyeEdgeKind.Follows, CheckLight.Amber, "△ " + r.Words), (edge.Kind, edge.Light, edge.Words));

            // The Nodes card: amber, the record's steady face at the line's end; the Run strip: the link's word.
            services.Nodes.Poll();
            var nodeCard = Assert.Single(services.Nodes.ShowApps, c => c.Linked);
            Assert.Equal("#FFB020", nodeCard.Hue);
            Assert.EndsWith(" · link " + r.Steady, nodeCard.Line, StringComparison.Ordinal);
            Assert.Contains("STAGEWATCH △ LIVE (legacy)", services.GlanceWords, StringComparison.Ordinal);

            // The context: the link's item first, of kind link, in the record's light and words with the key's scope and "not
            // proved"; its one row to the Stagewatch; the peers row's heard, link and verified at its end.
            var context = ShowContext.Parse(services.ContextJson())!;
            var item = context.Items[0];
            Assert.Equal(("link:stagewatch", "link", "Stagewatch Hall C", "amber"), (item.Id, item.Kind, item.Label, item.Light));
            Assert.StartsWith(r.Words, item.State, StringComparison.Ordinal);
            Assert.Contains("scope none", item.State, StringComparison.Ordinal);
            Assert.Contains("not proved", item.State, StringComparison.Ordinal);
            var rowTo = Assert.Single(context.Links, l => l.From == "link:stagewatch");
            Assert.Equal(("@" + id, "follows", "amber"), (rowTo.To, rowTo.Kind, rowTo.Light));
            var peer = Assert.Single(context.Peers, p => p.Id == id);
            Assert.Equal(("amber", "live", "", "none"), (peer.Light, peer.Heard, peer.Link, peer.Verified));
            Assert.Contains("\"heard\":\"live\",\"link\":\"\",\"verified\":\"none\"}", services.ContextJson(), StringComparison.Ordinal);   // appended at the row's end

            // The assistant's facts and the Super Check say the same record.
            var brief = ShowBusView.BriefLines(services.Apps(DateTime.UtcNow));
            Assert.Contains(brief, l => l.StartsWith("  the link: live, amber — △ ", StringComparison.Ordinal) && l.Contains("level 0", StringComparison.Ordinal));
            var check = Assert.Single(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, r2 => r2.Item == "Show network links");
            Assert.Equal((CheckLight.Amber, "Stagewatch Hall C △ live"), (check.Light, check.Value));
            Assert.Equal(r.Said + " — " + r.Ends, check.Note);                                   // no press ends level 0's amber: no FIX, what ends it
            Assert.Contains("proves itself with PeerLink", check.Note, StringComparison.Ordinal);

            // One journal row and one log line per change, from → to with the reason and the attempt: none per beat.
            PumpFor(2000);
            var rows = services.Journal.Tail(60).Where(e => e.Kind == "StagewatchLink").ToList();
            Assert.Equal(new[] { "finding", "connecting", "live" }, rows.Select(e => e.Outcome));
            Assert.Equal(1, stagewatch.LinkAsks);                                                     // LINK asked once a run; this older Stagewatch answered level 0
            Assert.StartsWith("off → finding: listening for a Stagewatch on the show network", rows[0].Message, StringComparison.Ordinal);
            Assert.StartsWith("finding → connecting: dialling Hall C", rows[1].Message, StringComparison.Ordinal);
            Assert.StartsWith("connecting → live: " + r.Words, rows[2].Message, StringComparison.Ordinal);
            Assert.All(rows, e => Assert.Equal("Show network", e.Origin));
            Assert.All(rows, e => Assert.EndsWith("· attempt 0", e.Message, StringComparison.Ordinal));
            Assert.Equal(1, LogLines(b.Dir, "Stagewatch link to a Stagewatch: off → finding: "));
            Assert.Equal(1, LogLines(b.Dir, $"Stagewatch link to main {id}") - LogLines(b.Dir, ": connecting → live: "));   // the dial's line, then the link's
            Assert.Equal(1, LogLines(b.Dir, ": connecting → live: "));
            Assert.Equal(0, LogLines(b.Dir, "swk_testkey"));

            // Off again: one more row, and every reader is back to no link.
            settings.Enabled = false;
            Dispatcher.UIThread.RunJobs();
            link.Reconcile();
            Assert.Equal("off", link.Record.State);
            var last = services.Journal.Tail(5).Last(e => e.Kind == "StagewatchLink");
            Assert.Equal("off", last.Outcome);
            Assert.StartsWith("live → off: link off", last.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(ShowContext.Parse(services.ContextJson())!.Items, i => i.Kind == "link");
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// Show Bus 1.3 §13.16.1: a link turned on with a typed address that is not one dials nothing and listens for nothing, so its
    /// record is off and says why — never "finding" — and every reader repeats only that: STATE, the Super Check, the Run strip, the
    /// context and the journal. The typed text is not repeated in any of them. Typed again as an address, the link is on.
    /// </summary>
    [AvaloniaFact]
    public void ALinkTurnedOnWithATypedAddressThatIsNotOneIsOffAndSaysWhyInEveryReader()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var link = services.Kernel.Stagewatch;
        const string typed = "stage left/timer";
        try
        {
            var settings = vm.State.Control.Stagewatch;
            settings.Host = typed;
            settings.ApiKey = "swk_testkey";
            settings.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            link.Reconcile();
            PumpFor(1500);                                                                   // the run looks for a target and finds none it can read
            var r = link.Record;
            Assert.Equal(("off", "grey", StagewatchLinkService.NotAnAddressWords), (r.State, r.Light, r.Words));
            Assert.Contains("is not an address", link.Status, StringComparison.Ordinal);
            var json = StagewatchRow(services).GetProperty("link");
            Assert.Equal(("off", StagewatchLinkService.NotAnAddressWords), (json.GetProperty("state").GetString(), json.GetProperty("words").GetString()));
            var check = Assert.Single(SuperCheck.Run(services.Metrics.GatherFacts()).Rows, row => row.Item == "Show network links");
            Assert.Equal((CheckLight.Grey, "none on", StagewatchLinkService.NotAnAddressWords), (check.Light, check.Value, check.Note));
            Assert.DoesNotContain("STAGEWATCH", services.GlanceWords, StringComparison.Ordinal);
            Assert.DoesNotContain(ShowContext.Parse(services.ContextJson())!.Items, i => i.Kind == "link");
            Assert.DoesNotContain(services.Journal.Tail(40), e => e.Kind == "StagewatchLink" && e.Outcome == "finding");
            Assert.DoesNotContain(typed, json.GetRawText(), StringComparison.Ordinal);                                   // the record never repeats the typed text
            Assert.DoesNotContain(typed, services.ContextJson(), StringComparison.Ordinal);
            Assert.DoesNotContain(services.Journal.Tail(40), e => e.Message.Contains(typed, StringComparison.Ordinal));

            // Typed again as an address: the link is on, dialling it.
            settings.Host = "127.0.0.1:" + FreePort();
            Dispatcher.UIThread.RunJobs();
            link.Reconcile();
            Assert.True(link.Record.IsOn);
            Assert.NotEqual("finding", link.Record.State);
            Assert.Contains(services.Journal.Tail(40), e => e.Kind == "StagewatchLink" && e.Message.StartsWith("off → ", StringComparison.Ordinal));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    // ---- round 91: the node link and its verdict ------------------------------------------------------------------

    /// <summary>Pumps the desk for <paramref name="ms"/> without waiting on anything: what the link does on its own meanwhile.</summary>
    private static void PumpFor(int ms)
    {
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
    }

    [AvaloniaFact]
    public void TheLinkDialsAsANodeAndSendsNothingKeyedBeforeItsVerdict()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // The verdict comes late: a link that sent a keyed call at its connect would be caught before it. Its context echoes
        // the bearer: masked before any reader takes it.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { FirstDelayMs = 1500, LightingState = "standing by: LX 12 (Bearer swk_testkey)" };
        var link = services.Kernel.Stagewatch;
        try
        {
            var id = services.Kernel.ShowBusId;
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && link.Key.Word == "key", 15000);

            // The dial names this desk on the show network and its kind; cid and page for a Stagewatch older than its node links.
            Assert.Equal($"/ws?node={id}&t=patterns&cid={id}&page=/patterns&can=pages", new Uri(stagewatch.Url).PathAndQuery);
            Assert.Equal("Bearer swk_testkey", stagewatch.Authorization);
            Assert.DoesNotContain("swk_", stagewatch.Url);

            // Nothing that carries the key went before the socket's first word; the side calls follow it.
            PumpUntil(() => stagewatch.KeyedCalls >= 2, 15000);
            var order = stagewatch.Requests.ToList();
            var said = order.FindIndex(r => r.What == "first");
            Assert.True(said >= 0);
            Assert.True(order.FindIndex(r => r.What != "ws" && r.What != "first" && r.Authorization.Length > 0) > said, string.Join(", ", order.Select(r => r.What)));

            // Taken: every reader says nothing of the key, STATE says key at the row's end; one log line.
            var row = StagewatchRow(services);
            Assert.Equal("key", row.GetProperty("key").GetString());
            Assert.Equal(new[] { "key", "held", "link", "follow", "pending", "keyFor", "windows" }, row.EnumerateObject().Select(p => p.Name).TakeLast(7));   // the key appended, the hold (Show Bus 1.3 §2) after it, the link's record (§13.16.3), G34's three, then the granted windows (§12.4)
            Assert.Equal("", link.Key.Line);
            Assert.Equal(TimeSpan.Zero, link.KeyHeld);
            services.Nodes.Poll();
            var card = Assert.Single(services.Nodes.ShowApps, c => c.Linked);
            // Show Bus 1.3 §13.16.2: a key taken at level 0 is a link flagged legacy — amber, the record's light, on the card too.
            Assert.Equal(("live", "amber"), (link.Record.State, link.Record.Light));
            Assert.Contains("legacy", link.Record.Flags);
            Assert.Equal("#FFB020", card.Hue);
            Assert.DoesNotContain("KEY REFUSED", card.Line, StringComparison.Ordinal);
            Assert.DoesNotContain(StagewatchKey.NotAcceptedWords, card.Line, StringComparison.Ordinal);
            Assert.Equal(1, Logged(b.Dir, "Stagewatch link: localhost takes this desk's key — verified key."));
            Assert.Contains($"show network id {id}", services.Nodes.Identity, StringComparison.Ordinal);   // the id a Stagewatch's key speaks for
            PumpUntil(() => link.Sight.Context is not null, 15000);
            services.Eye.Refresh();
            Assert.Contains(services.Eye.Graph.Nodes, n => n.Kind == EyeKind.ShowAppItem && n.Sub == "standing by: LX 12 (Bearer •••)");
            Assert.DoesNotContain("swk_testkey", services.ContextJson(), StringComparison.Ordinal);
            Assert.DoesNotContain("swk_testkey", services.Router.StateJson(), StringComparison.Ordinal);
            Assert.DoesNotContain("not kept", services.Nodes.Identity, StringComparison.Ordinal);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ARefusedKeyIsHeldTheTimerFollowsTheWordsReachEveryReaderAndAFreshVerdictTakesItAgain()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // Stagewatch 2.18 on an unknown or revoked key: one refusal, then the public frame on the same socket.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { First = StagewatchBytes.Refusal("unknown or revoked API key", 60) };
        var link = services.Kernel.Stagewatch;
        const string refused = "KEY REFUSED — unknown or revoked API key";
        try
        {
            var id = services.Kernel.ShowBusId;
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && link.Key.Refused, 15000);
            Assert.InRange(link.KeyHeld.TotalSeconds, 50, 60.5);                                     // the larger of 60 s and its retry

            // The hold, by count: over six seconds — three beats, a context read and a post due — nothing carries the key,
            // and the link is not dialled again; the timer follows on the public frame meanwhile.
            PumpFor(6000);
            Assert.Equal(0, stagewatch.KeyedCalls);
            Assert.Equal(1, stagewatch.Dials);
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
            Assert.Equal("localhost", services.Stage.Following);

            // Every reader: STATE, the Nodes card and its line, the Eye, the context this desk posts, the assistant's facts.
            var row = StagewatchRow(services);
            // The hold is the link's state and its record the higher source: red while the show follows it (13.16.1's held), in every
            // reader alike — no longer amber for the key alone beside a red edge (the one projection, ShowBusView.Light).
            Assert.Equal(("refused", "red", "live"), (row.GetProperty("key").GetString(), row.GetProperty("light").GetString(), row.GetProperty("state").GetString()));
            Assert.Contains(refused, row.GetProperty("words").GetString(), StringComparison.Ordinal);
            services.Nodes.Poll();
            var card = Assert.Single(services.Nodes.ShowApps, c => c.Linked);
            Assert.Equal(("#B03030", "✕"), (card.Hue, card.Mark));
            Assert.Contains(" · " + refused + " · link ", card.Line, StringComparison.Ordinal);
            // Show Bus 1.3 §13.16.1: the refused key's hold is the link's state — held, red while the show follows it — and the card,
            // the edge and STATE's link say it from the record.
            var held = link.Record;
            Assert.Equal(("held", "key", "red", "✕"), (held.State, held.Refusal, held.Light, held.Mark));
            Assert.EndsWith(" · link " + held.Steady, card.Line, StringComparison.Ordinal);
            Assert.Equal("held", row.GetProperty("link").GetProperty("state").GetString());
            Assert.Contains(refused, services.Nodes.ShowBusLine, StringComparison.Ordinal);
            services.Eye.Refresh();
            var node = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowApp && n.Label.StartsWith("Stagewatch", StringComparison.Ordinal));
            Assert.Equal((CheckLight.Red, refused), (node.Light, node.Sub));                         // the key's line leads, the record's light
            var edge = services.Eye.Graph.Edges.Single(e => e.From == node.Id && e.To == EyeGraph.DeskId);
            Assert.Equal((CheckLight.Red, $"✕ {held.SteadyWords}"), (edge.Light, edge.Words));
            var peers = ShowContext.Parse(services.ContextJson())!.Peers;
            Assert.Contains(peers, p => p.Kind == "main" && p.Light == "red" && p.Headline == refused);
            Assert.Contains("  this desk's key: " + refused, ShowBusView.BriefLines(services.Apps(DateTime.UtcNow)));
            Assert.Equal(1, Logged(b.Dir, "Stagewatch link: localhost — " + refused + "; this desk's keyed calls wait 60 s."));
            Assert.Equal(0, LogLines(b.Dir, "swk_testkey"));                                         // the words are Stagewatch's, never the key

            // The operator lets the key speak for this desk on the Stagewatch: a fresh verdict on the open socket takes it,
            // the hold lifts, and the keyed calls go again.
            stagewatch.Say(StagewatchBytes.Verdict("node", "patterns", id, "key"));
            PumpUntil(() => link.Key.Word == "key" && link.KeyHeld == TimeSpan.Zero, 10000);
            PumpUntil(() => stagewatch.KeyedCalls > 0, 15000);
            Assert.Equal(1, stagewatch.Dials);
            Assert.Equal("key", StagewatchRow(services).GetProperty("key").GetString());
            services.Nodes.Poll();
            // Taken again: the hold is over and the link live — amber still, its record's legacy (level 0), never the refusal's red.
            PumpUntil(() => link.Record.State == "live", 10000);
            Assert.Equal("amber", link.Record.Light);
            services.Nodes.Poll();
            Assert.Equal("#FFB020", Assert.Single(services.Nodes.ShowApps, c => c.Linked).Hue);
            Assert.Equal(1, Logged(b.Dir, "Stagewatch link: localhost takes this desk's key — verified key."));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// Show Bus 1.3 §13.7.2 and §14's <c>ping.max.ms</c>: the side calls run on a lane of their own, one at a time, and the beat on
    /// a timer of its own — a context read that takes three seconds (within <c>link.sidecall.timeout.ms</c>) never stretches the
    /// beat, and is no fault.
    /// </summary>
    [AvaloniaFact]
    public void ASideCallSlowOnItsOwnLaneNeverStretchesTheBeat()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { ContextDelayMs = 3000 };
        var link = services.Kernel.Stagewatch;
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && stagewatch.ContextReads >= 1, 15000);
            var from = stagewatch.PingTimes.Count;
            PumpUntil(() => stagewatch.ContextReads >= 3 && stagewatch.PingTimes.Count >= from + 6, 30000);
            var times = stagewatch.PingTimes.Skip(from).ToArray();
            var gaps = times.Zip(times.Skip(1), (a, c) => c - a).ToArray();
            Assert.True(gaps.Max() < (long)PeerLink.PingEvery.TotalMilliseconds + 750, "the gaps between pings, ms: " + string.Join(", ", gaps));
            Assert.Equal(0, link.SideCallFaults);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// S13: a pong that answers none of this link's last pings is counted on the link's record and is never a clock sample; the
    /// clock comes once the pongs answer what was sent.
    /// </summary>
    [AvaloniaFact]
    public void AForgedPongIsCountedAndNeverAClockSample()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { ForgePongs = true };
        var link = services.Kernel.Stagewatch;
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && link.Record is { Counts.Unmatched: >= 3 }, 20000);
            Assert.Null(link.ClockOffset);
            Assert.Equal(0, link.Record!.Clock.Samples);

            stagewatch.ForgePongs = false;
            PumpUntil(() => link.ClockOffset is not null, 20000);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// 13.15.2 on the Stagewatch link: a link whose verdict took the key but that dropped before <c>peerlink.stable.ms</c> leaves
    /// the redial count growing; one that stays up that long, never down, returns it to 0.
    /// </summary>
    [AvaloniaFact]
    public void ALinkThatDropsBeforeTenSecondsNeverResetsItsRedialCount()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { DropAfterMs = 2500 };
        var link = services.Kernel.Stagewatch;
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => stagewatch.Dials >= 3 && link.Key.Word == "key", 30000);
            // Every dial counted before this drops (the far end fixes a socket's drop as it counts the dial); the first after it stays.
            stagewatch.DropAfterMs = 0;
            PumpUntil(() => stagewatch.Stays >= 1 && services.Stage.Following.Length > 0, 30000);
            var drops = stagewatch.Drops;                                                        // all of them: the link redials only after a drop
            Assert.True(drops >= 3, $"{drops} drops");
            Assert.Equal(drops, link.Record!.Attempt);                                           // every drop counted, none of them stable
            PumpUntil(() => link.Record!.Attempt == 0, (int)PeerLink.Stable.TotalMilliseconds + 8000);
            Assert.Equal(drops + 1, stagewatch.Dials);                                           // the one that stayed up was never dialled again
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// S11: a Stagewatch that goes silent is stale past <c>link.stale.ms</c>, and past <c>link.drop.ms</c> the link is dropped on
    /// the evaluator's own timer and dialled again. Show Bus 1.3 §13.16.7 and §13.19.4: each change of the link's state on the way
    /// is one journal row and one log line — the evaluator's turn says the stale and the down a link silent says no word of — none
    /// per beat; the recovery's coming live again, a change said within the minute, is counted, and said as one summary just
    /// before the next row, with its count.
    /// </summary>
    [AvaloniaFact]
    public void ASilentStagewatchIsStaleThenDroppedAndDialledAgainEachChangeOneRow()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        var link = services.Kernel.Stagewatch;
        List<ShowLogEntry> Rows() => services.Journal.Tail(80).Where(e => e.Kind == "StagewatchLink").ToList();
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && stagewatch.Pings > 0 && link.Record.State == "live", 15000);
            var dials = stagewatch.Dials;
            stagewatch.Silent = true;
            var silentFrom = Environment.TickCount64;
            PumpUntil(() => link.Sight.State == ShowBusState.Stale, 15000);
            Assert.Equal(dials, stagewatch.Dials);
            PumpUntil(() => stagewatch.Dials > dials, 30000);
            var dropped = Environment.TickCount64 - silentFrom;
            Assert.InRange(dropped, (long)ShowBusLiveness.DropAfter.TotalMilliseconds - 2500, (long)ShowBusLiveness.DropAfter.TotalMilliseconds + 8000);

            // Heard again on the new socket: live, well within a minute of the first time it came live.
            stagewatch.Silent = false;
            PumpUntil(() => link.Record.State == "live", 15000);
            PumpFor(2000);                                                                   // beats and evaluator turns: none a row
            Assert.Equal(new[] { "connecting", "live", "stale", "down", "connecting" }, Rows().Select(e => e.Outcome));
            var said = Rows();
            Assert.StartsWith("off → connecting: ", said[0].Message, StringComparison.Ordinal);
            Assert.StartsWith("connecting → live: ", said[1].Message, StringComparison.Ordinal);
            Assert.StartsWith("live → stale: ", said[2].Message, StringComparison.Ordinal);
            Assert.StartsWith("stale → down: ", said[3].Message, StringComparison.Ordinal);
            Assert.StartsWith("down → connecting: ", said[4].Message, StringComparison.Ordinal);
            Assert.Equal(1, LogLines(b.Dir, ": live → stale: "));
            Assert.Equal(1, LogLines(b.Dir, ": stale → down: "));
            Assert.Equal(1, LogLines(b.Dir, ": connecting → live: "));                        // the recovery counted, not said yet

            // The next row — the link turned off — comes after the summary of the one change counted, so the rows keep their order
            // and say where the link stood: live, until it was turned off.
            vm.State.Control.Stagewatch.Enabled = false;
            Dispatcher.UIThread.RunJobs();
            link.Reconcile();
            var rows = Rows();
            Assert.Equal(new[] { "connecting", "live", "stale", "down", "connecting", "repeating", "off" }, rows.Select(e => e.Outcome));
            Assert.StartsWith("still live — ", rows[5].Message, StringComparison.Ordinal);
            Assert.Contains(", 1 change since the last line, the last connecting → live: ", rows[5].Message, StringComparison.Ordinal);
            Assert.StartsWith("live → off: ", rows[6].Message, StringComparison.Ordinal);
            Assert.Equal(1, LogLines(b.Dir, ": still live — "));
            Assert.Equal(0, LogLines(b.Dir, "swk_testkey"));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// 13.15.3: a refused key's hold is kept beside the settings by the link's target and the key's kid — never the key — before
    /// anything more is sent; a desk started again inside it reads only the public view and presents nothing keyed until it ends;
    /// at its end the key is presented again on a fresh link, and once a word takes it the record is gone.
    /// </summary>
    [AvaloniaFact]
    public void ARefusedKeysHoldIsKeptByKidOutlastsARestartAndIsGoneOnceTheKeyIsTaken()
    {
        using var home = TempRun.Folder("patterns-tests-");
        var kid = PeerLink.Kid(PeerLink.KeyKey("swk_testkey"));
        var path = Path.Combine(home.Path, LinkHolds.FileName);
        long Wall() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var first = TestApp.Boot(dir: home.Path);
        var stagewatch = new FakeStagewatch(this, first.Services, RunningFrame) { First = StagewatchBytes.Refusal("unknown or revoked API key", 20) };
        try
        {
            try
            {
                first.Services.Kernel.Stagewatch.RefusedHoldAtLeast = TimeSpan.FromSeconds(1);
                Link(first.Vm, first.Services, stagewatch);
                PumpUntil(() => first.Services.Kernel.Stagewatch.Key.Refused, 15000);
                var hold = Assert.Single(first.Services.Kernel.Stagewatch.Holds.All(Wall()));
                Assert.Equal((kid, "key"), (hold.Kid, hold.Word));
                Assert.InRange(hold.UntilWallMs - Wall(), 10_000, 20_500);
                var kept = File.ReadAllText(path);
                Assert.Contains(kid, kept, StringComparison.Ordinal);
                Assert.Contains(hold.Target, kept, StringComparison.Ordinal);
                Assert.DoesNotContain("swk_", kept, StringComparison.Ordinal);
            }
            finally
            {
                first.Vm.State.Control.Stagewatch.Enabled = false;
                first.Services.Kernel.Stagewatch.Reconcile();
                Dispatcher.UIThread.RunJobs();
                first.Dispose();
            }

            // Started again inside the hold: the Stagewatch now takes the key, but the desk presents it only once the hold ends.
            stagewatch.First = null;
            var before = stagewatch.Requests.Count;
            var second = TestApp.Boot(dir: home.Path);
            var link = second.Services.Kernel.Stagewatch;
            try
            {
                Link(second.Vm, second.Services, stagewatch);
                PumpUntil(() => second.Services.Stage.Following.Length > 0, 15000);
                Assert.True(link.Key.Refused);
                Assert.Single(link.Holds.All(Wall()), h => h.Kid == kid);
                Assert.All(stagewatch.Requests.Skip(before), r => Assert.Equal("", r.Authorization));

                PumpUntil(() => link.Key.Word == "key", 30000);
                Assert.Contains(stagewatch.Requests.Skip(before), r => r.What == "ws" && r.Authorization == "Bearer swk_testkey");
                Assert.Empty(link.Holds.All(Wall()));
                Assert.DoesNotContain(kid, File.ReadAllText(path), StringComparison.Ordinal);
                Assert.Equal(0, LogLines(second.Dir, "swk_testkey"));                         // S19: the key in no log line
            }
            finally
            {
                second.Vm.State.Control.Stagewatch.Enabled = false;
                link.Reconcile();
                Dispatcher.UIThread.RunJobs();
                second.Dispose();
            }
        }
        finally
        {
            stagewatch.Dispose();
        }
    }

    /// <summary>
    /// Show Bus 1.3 §13.15.3, 13.16.6: <i>Link again now</i> — a refused key's hold kept beside the settings ends at a person's or a deck's
    /// press, in memory and on disk, under every target it was kept, before the dial it makes due: the Stagewatch that now takes the key
    /// gets it on the next socket, long before the hold's own end. One journal row for the press; the key in no line of the log.
    /// </summary>
    [AvaloniaFact]
    public void LinkAgainEndsARefusedKeysHoldOnDiskAndTheNextSocketCarriesTheKey()
    {
        using var home = TempRun.Folder("patterns-tests-");
        var kid = PeerLink.Kid(PeerLink.KeyKey("swk_testkey"));
        var path = Path.Combine(home.Path, LinkHolds.FileName);
        long Wall() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var b = TestApp.Boot(dir: home.Path);
        var (services, vm) = (b.Services, b.Vm);
        var link = services.Kernel.Stagewatch;
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { First = StagewatchBytes.Refusal("unknown or revoked API key", 60) };
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => link.Key.Refused && link.Holds.All(Wall()).Count > 0, 15000);       // the hold is written as the refusal is read
            var hold = Assert.Single(link.Holds.All(Wall()));
            Assert.Equal(kid, hold.Kid);
            Assert.True(hold.UntilWallMs - Wall() > 50_000, "held for the refusal's minute");
            Assert.Contains(kid, File.ReadAllText(path), StringComparison.Ordinal);
            PumpUntil(() => link.Record.State == "held", 15000);

            // Its operator lets the key speak again; the press ends the hold here, and the next socket carries the key.
            stagewatch.First = null;
            var before = stagewatch.Requests.Count;
            var router = new CommandRouter(services);
            var deck = new Patterns.Core.Model.ActionOrigin(Patterns.Core.Model.OriginKind.Tcp, "", "10.0.0.12:51234");
            Assert.Equal("OK", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("STAGEWATCH LINK AGAIN"), deck)));
            Assert.Empty(link.Holds.All(Wall()));
            Assert.DoesNotContain(kid, File.ReadAllText(path), StringComparison.Ordinal);       // written before the dial
            var row = services.Journal.Tail(300).Last(e => e.Kind == nameof(Patterns.Core.Model.ShowActionKind.StagewatchLinkAgain));
            Assert.Equal("Done", row.Outcome);
            Assert.StartsWith("Stagewatch link: every hold of this desk's key ended", row.Message, StringComparison.Ordinal);
            PumpUntil(() => stagewatch.Requests.Skip(before).Any(r => r.What == "ws" && r.Authorization == "Bearer swk_testkey"), 10000);
            PumpUntil(() => link.Key.Word == "key", 10000);
            Assert.True(Wall() < hold.UntilWallMs, "the key went before the hold would have ended");

            // Said again with nothing held on a live link: refused, the link left as it is.
            PumpUntil(() => link.Record.State == "live", 10000);
            Assert.StartsWith("ERR The Stagewatch link is up", TestApp.Pump(router.ExecuteAsync(ControlProtocol.Parse("STAGEWATCH LINK AGAIN"), deck)), StringComparison.Ordinal);
            TestApp.FlushFiles(services);
            Assert.Equal(0, LogLines(b.Dir, "swk_testkey"));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// 13.15.2–3 across a hello that comes and goes: a typed address its Stagewatch's hello names one moment and not the next is one
    /// link under two names. Its key refused, the hold stands under either name — kept for each, every dial inside it reading the
    /// public view, the key never presented again — and the redial count goes on across the names, never back to 0 by a flip.
    /// </summary>
    [AvaloniaFact]
    public void AHelloThatComesAndGoesInsideARefusedHoldNeitherPresentsTheKeyAgainNorResetsTheRedial()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // The far end drops every connection a little after its first word: each one a failed dial, the refused one too.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { First = StagewatchBytes.Refusal("unknown or revoked API key", 60), DropAfterMs = 2500 };
        var link = services.Kernel.Stagewatch;
        long Wall() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        void Hello() => Heard(services, "main", "a1b2c3d4", "0a1b2c3d", "STAGE-PC", "localhost", "Hall A", stagewatch.Port);
        try
        {
            Hello();
            Link(vm, services, stagewatch);
            PumpUntil(() =>
            {
                Hello();
                return link.Key.Refused && link.NodeId == "a1b2c3d4";
            }, 15000);
            stagewatch.First = null;                                                          // a public view's dial hears no word on a key
            stagewatch.DropAfterMs = 1200;
            PumpUntil(() =>
            {
                Hello();
                return link.Record is { Attempt: >= 2 };
            }, 20000);

            // The hello stops: the typed address goes on under its own name, the hold and the count with it.
            var before = link.Record!.Attempt;
            PumpUntil(() => link.NodeId.Length == 0, 15000);
            var low = int.MaxValue;
            var dials = stagewatch.Dials;
            PumpUntil(() =>
            {
                low = Math.Min(low, link.Record?.Attempt ?? 0);
                return stagewatch.Dials >= dials + 2;
            }, 20000);
            Assert.True(low >= before, $"the redial count fell from {before} to {low} when the name changed");
            Assert.Contains(link.Holds.All(Wall()), h => h.Target == "addr:localhost:" + stagewatch.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));

            // The hello comes back: the node's own name again, the count still going on.
            before = link.Record!.Attempt;
            dials = stagewatch.Dials;
            PumpUntil(() =>
            {
                Hello();
                low = Math.Min(low, link.Record?.Attempt ?? 0);
                return link.NodeId == "a1b2c3d4" && stagewatch.Dials >= dials + 1;
            }, 20000);
            Assert.True(link.Record!.Attempt >= before, $"the redial count fell from {before} to {link.Record.Attempt} when the hello came back");

            // Inside the hold, under either name: the one dial that carried the key is the first, and nothing keyed went since.
            Assert.Equal(1, stagewatch.Requests.Count(r => r.What == "ws" && r.Authorization.Length > 0));
            Assert.Equal(0, stagewatch.KeyedCalls);
            Assert.True(link.Key.Refused);
            Assert.Contains(link.Holds.All(Wall()), h => h.Target == "node:a1b2c3d4");
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// S14 on the link's own side calls (13.12.3): this desk's context post answered 503, or not answered within
    /// <c>link.sidecall.timeout.ms</c>, says nothing of what became of it — unconfirmed in the link's words, never refused or
    /// failed, the key's standing and its holds as they were — and it is posted again on its own schedule while the link lives on.
    /// </summary>
    [AvaloniaFact]
    public void AContextPostTheStagewatchDidNotConfirmIsSaidUnconfirmedNeverFailedAndPostedAgain()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { ContextStatus = "503", ContextBody = "{\"ok\":false,\"error\":\"busy\"}" };
        var link = services.Kernel.Stagewatch;
        int Posts() => stagewatch.Requests.Count(r => r.What.StartsWith("POST /api/peers/context", StringComparison.Ordinal));
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => link.ApprovalWords.Contains("did not confirm this desk's context (503", StringComparison.Ordinal), 20000);
            Assert.DoesNotContain("refused", link.ApprovalWords, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("fail", link.ApprovalWords, StringComparison.OrdinalIgnoreCase);
            Assert.False(link.Key.Refused);
            Assert.Equal(TimeSpan.Zero, link.KeyHeld);
            var posts = Posts();
            PumpUntil(() => Posts() > posts, 15000);

            // No answer within the side call's time: the same words, the link going on.
            stagewatch.ContextStatus = "";
            stagewatch.PostContextDelayMs = (int)StagewatchFrame.SideCallWithin.TotalMilliseconds + 2000;
            PumpUntil(() => link.ApprovalWords.Contains("did not confirm this desk's context (no answer", StringComparison.Ordinal), 30000);
            Assert.DoesNotContain("refused", link.ApprovalWords, StringComparison.OrdinalIgnoreCase);
            Assert.False(link.Key.Refused);
            Assert.Equal(ShowBusState.Live, link.Sight.State);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// 13.13.2 on a typed address no hello names: a Stagewatch whose next connection's first frame counts from below the last one's
    /// is another run of it, and the clock the link measured is emptied — said in one log line.
    /// </summary>
    [AvaloniaFact]
    public void AStagewatchWhoseFramesCountFromBelowTheLastConnectionsHasItsClockMeasuredAfresh()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { DropAfterMs = 4000 };
        var link = services.Kernel.Stagewatch;
        const string restarted = "Stagewatch link: localhost counts its frames from 1 again — another run of it; its clock is measured afresh.";
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => link.ClockOffset is not null, 20000);
            Assert.Equal(0, LogLines(b.Dir, restarted));
            var dials = stagewatch.Dials;                                                             // read first: a dial counted after it may be the old run's
            stagewatch.FrameNow = RunningFrame.Replace("\"seq\":3", "\"seq\":1", StringComparison.Ordinal);    // restarted: it counts again
            stagewatch.DropAfterMs = 0;
            PumpUntil(() => stagewatch.Dials > dials && LogLines(b.Dir, restarted) == 1, 20000);
            PumpFor(3000);
            Assert.Equal(1, LogLines(b.Dir, restarted));                                              // its frames count on from there: said once
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>The requests to a node route — the context this desk posts, its proposals — in arrival order.</summary>
    private static int NodeRouteCalls(FakeStagewatch stagewatch)
        => stagewatch.Requests.Count(r => r.What.StartsWith("POST /api/peers/context", StringComparison.Ordinal) || r.What.Contains("/api/proposals", StringComparison.Ordinal));

    [AvaloniaFact]
    public void AKeyThatSpeaksForAnotherNodeHoldsItsNodeRoutesWhileItsFramesAndItsContextKeepComing()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var id = services.Kernel.ShowBusId;
        // Two installs pasted one key: Stagewatch keeps the frames and says the key speaks for the other one. The binding
        // governs contexts and proposals, not reading (Stagewatch §7.1): the key goes on reading the context.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { First = StagewatchBytes.Verdict("node", "patterns", id, "none", StagewatchBytes.SpeaksFor("1a2b3c4d", id)) };
        var link = services.Kernel.Stagewatch;
        var words = $"key not accepted for this desk — this key speaks for patterns 1a2b3c4d — make a key for patterns {id}";
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && link.Key.NotAccepted && link.Sight.Context is not null, 15000);
            Assert.Equal(words, link.Key.Line);
            Assert.InRange(link.KeyHeld.TotalSeconds, 50, 60.5);
            PumpFor(3000);
            Assert.Equal(0, NodeRouteCalls(stagewatch));                                             // the node routes held
            Assert.Contains(stagewatch.Requests, r => r.What == "GET /api/context" && r.Authorization == "Bearer swk_testkey");   // its read goes on, keyed
            Assert.Equal(1, stagewatch.Dials);
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
            var row = StagewatchRow(services);
            Assert.Equal(("none", "amber", words), (row.GetProperty("key").GetString(), row.GetProperty("light").GetString(), row.GetProperty("headline").GetString()));
            var apps = JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus").GetProperty("apps").Clone();
            Assert.Contains(apps.EnumerateArray(), a => a.GetProperty("headline").GetString() == words);                              // STATE's two readers agree
            services.Nodes.Poll();
            Assert.Contains(" · " + words + " · link ", Assert.Single(services.Nodes.ShowApps, c => c.Linked).Line, StringComparison.Ordinal);
            services.Eye.Refresh();
            var node = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowApp && n.Label.StartsWith("Stagewatch", StringComparison.Ordinal));
            Assert.Equal((CheckLight.Amber, words), (node.Light, node.Sub));
            Assert.Contains(services.Eye.Graph.Nodes, n => n.Id == node.Id + ":cue:lighting");      // its things still drawn: the context is read
            Assert.Equal(1, Logged(b.Dir, $"Stagewatch link: localhost — {words}; the context this desk posts and its proposals wait 60 s."));

            // A pin set starts a new run for the same key at the same address: what was said goes on — the standing and the
            // node routes' hold — and the dial, which that hold never holds, goes at once.
            vm.State.Control.Stagewatch.SetPin("addr:elsewhere:1", TlsFingerprint.Prefix + new string('a', 64), PinTrust.Person);
            link.Reconcile();
            Assert.Equal(words, link.Key.Line);
            Assert.True(link.KeyHeld > TimeSpan.FromSeconds(45), $"held {link.KeyHeld}");
            PumpUntil(() => stagewatch.Dials == 2 && link.Sight.Context is not null, 15000);
            PumpFor(2000);
            Assert.Equal(0, NodeRouteCalls(stagewatch));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AKeyNotSpeakingForThisDeskNeverMakesItsContextBlinkAsItsHoldsEndAndStartAgain()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var id = services.Kernel.ShowBusId;
        // The key reads, and every post of this desk's context is refused 403 (a read key; a key bound to another node). Each
        // refusal holds the node routes for 7 s — past a context tick inside it, and past its end to the next post.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame)
        {
            ContextStatus = "403",
            ContextBody = "{\"ok\":false,\"error\":\"" + StagewatchBytes.SpeaksFor("1a2b3c4d", id) + "\"}",
        };
        var link = services.Kernel.Stagewatch;
        try
        {
            link.RefusedHoldAtLeast = TimeSpan.FromSeconds(7);
            Link(vm, services, stagewatch);
            PumpUntil(() => link.Key.NotAccepted && link.Sight.Context is not null, 15000);
            int Posts() => stagewatch.Requests.Count(r => r.What.StartsWith("POST /api/peers/context", StringComparison.Ordinal));
            var reads = stagewatch.ContextReads;

            // Through a hold, its end and the next refusal: the context never leaves any reader, and the light never moves.
            var until = Environment.TickCount64 + 25000;
            var blinks = new List<string>();
            while (Posts() < 2 && Environment.TickCount64 < until)
            {
                Dispatcher.UIThread.RunJobs();
                if (link.Sight.Context is null) blinks.Add("context gone");
                if (!link.Key.NotAccepted) blinks.Add("key " + link.Key.Word);
                services.Nodes.Poll();
                if (services.Nodes.ShowApps.SingleOrDefault(c => c.Linked) is { Hue: not "#FFB020" } card) blinks.Add("card " + card.Hue);
                Thread.Sleep(50);
            }
            Assert.Equal(2, Posts());                                                                // a hold ended, and the next post was refused again
            Assert.Empty(blinks);
            Assert.True(stagewatch.ContextReads > reads + 1, $"{stagewatch.ContextReads} reads");     // read on through the holds
            var row = StagewatchRow(services);
            Assert.Equal(("none", "amber"), (row.GetProperty("key").GetString(), row.GetProperty("light").GetString()));
            Assert.Equal(1, stagewatch.Dials);                                                       // nothing of it holds the link
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            link.RefusedHoldAtLeast = StagewatchFrame.RefusedHold;
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AnOlderStagewatchsViewingCodeThatLetsTheKeyNotPassIsReadAsItsRefusalAndLabelled()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // Stagewatch 2.16 with a viewing code, the key unknown there: the bare view refusal, then the close — no verdict.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame)
        {
            Legacy = true,
            First = "{\"type\":\"auth\",\"ok\":false,\"view\":true,\"error\":\"This screen needs the viewing code\"}",
            CloseAfterFirst = true,
        };
        var link = services.Kernel.Stagewatch;
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => link.Key.Refused, 15000);
            Assert.True(link.Key.Legacy);
            Assert.Equal("KEY REFUSED — " + StagewatchKey.ViewWords + " — This screen needs the viewing code · " + StagewatchKey.LegacyWords, link.Key.Line);
            Assert.InRange(link.KeyHeld.TotalSeconds, 50, 60.5);
            PumpFor(1500);
            Assert.Equal(1, stagewatch.Dials);
            Assert.Equal(0, stagewatch.KeyedCalls);
            Assert.Equal("refused", StagewatchRow(services).GetProperty("key").GetString());
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheViewingCodesRefusalClosesTheLinkAndItsRedialWaitsOutTheHoldItsRetryNames()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // A refused key on a Stagewatch with a viewing code: one view refusal with the key's words and its retry, then the close.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame)
        {
            First = StagewatchBytes.ViewRefusal("This screen needs the viewing code", "unknown or revoked API key", 3),
            CloseAfterFirst = true,
        };
        var link = services.Kernel.Stagewatch;
        try
        {
            link.RefusedHoldAtLeast = TimeSpan.FromSeconds(1);                                       // the retry, 3 s, names the hold
            Link(vm, services, stagewatch);
            PumpUntil(() => stagewatch.Dials == 1 && link.Key.Refused, 15000);
            var at = Environment.TickCount64;
            Assert.InRange(link.KeyHeld.TotalSeconds, 2, 3.05);
            PumpFor(2000);
            Assert.Equal(1, stagewatch.Dials);                                                       // a redial inside the hold waits it out
            Assert.Contains("closed the link — This screen needs the viewing code; dialling again in 3 s · KEY REFUSED — unknown or revoked API key.", link.Status, StringComparison.Ordinal);
            PumpUntil(() => stagewatch.Dials >= 2, 15000);
            Assert.True(Environment.TickCount64 - at >= 2500, $"dialled again after {Environment.TickCount64 - at} ms");
            Assert.Equal(0, stagewatch.KeyedCalls);
            Assert.Equal("refused", StagewatchRow(services).GetProperty("key").GetString());
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            link.RefusedHoldAtLeast = StagewatchFrame.RefusedHold;
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ARateLimitHoldsKeyedCallsWithTheVerdictStandingAndA403IsSaidInItsWords()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame)
        {
            ContextStatus = "429",
            ContextBody = "{\"ok\":false,\"error\":\"rate limit: too many requests with this key\"}",
            ContextRetryAfter = 4,
        };
        var link = services.Kernel.Stagewatch;
        // Every write of the key's standing, sampled where it is written (under the run's gate) with the approval words beside it then.
        var stood = new ConcurrentQueue<(StagewatchKey Key, string Words)>();
        Action<StagewatchLinkService.KeyStanding> onStood = s => stood.Enqueue((s.Key, s.ApprovalWords));
        link.StandingWritten += onStood;
        try
        {
            var id = services.Kernel.ShowBusId;
            Link(vm, services, stagewatch);
            PumpUntil(() => link.Key.Word == "key" && link.KeyHeld > TimeSpan.Zero, 15000);
            Assert.InRange(link.KeyHeld.TotalSeconds, 2, 4.05);                                     // its Retry-After
            Assert.Equal("", link.Key.Line);                                                         // a good key over its rate: nothing said of the key
            Assert.Equal("key", StagewatchRow(services).GetProperty("key").GetString());
            Assert.Equal(1, Logged(b.Dir, "rate-limits this desk's key — its keyed calls wait 4 s (rate limit: too many requests with this key)"));
            var keyed = stagewatch.KeyedCalls;
            PumpFor(2500);
            Assert.Equal(keyed, stagewatch.KeyedCalls);                                              // held

            // Past it, the keyed calls go again; a 403 to this desk's context is said in Stagewatch's own words, and held.
            stagewatch.ContextBody = "{\"ok\":false,\"error\":\"" + StagewatchBytes.SpeaksFor("1a2b3c4d", id) + "\"}";
            stagewatch.ContextRetryAfter = 0;
            stagewatch.ContextStatus = "403";
            PumpUntil(() => link.Key.NotAccepted, 20000);
            Assert.True(stagewatch.KeyedCalls > keyed);
            Assert.Equal($"Stagewatch localhost refused this desk's context — {StagewatchBytes.SpeaksFor("1a2b3c4d", id)}", link.ApprovalWords);
            Assert.Equal("none", StagewatchRow(services).GetProperty("key").GetString());
            Assert.InRange(link.KeyHeld.TotalSeconds, 50, 60.5);

            // A refused context answer's words are written in one value with the standing they go with: at the instant each standing was
            // written, the words beside it were already its own answer's. The rate limit's words first stood at the 429's own write, beside its "key";
            // the 403's "key not accepted" never stood beside them, only beside its own (that leg fences the order on its own too).
            var samples = stood.ToArray();
            var rateWords = "Stagewatch localhost refused this desk's context — rate limit: too many requests with this key";
            var firstRate = Array.FindIndex(samples, s => s.Words == rateWords);
            Assert.True(firstRate >= 0, "no standing was written beside the 429's words: " + string.Join(" | ", samples.Select(s => s.Key.Word + "/" + s.Words)));
            Assert.Equal("key", samples[firstRate].Key.Word);
            var notAccepted = samples.Where(s => s.Key.NotAccepted).ToArray();
            Assert.NotEmpty(notAccepted);
            Assert.All(notAccepted, s => Assert.Equal($"Stagewatch localhost refused this desk's context — {StagewatchBytes.SpeaksFor("1a2b3c4d", id)}", s.Words));
        }
        finally
        {
            link.StandingWritten -= onStood;
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// The words an answer to this desk's context leaves on the approval desk's line: a 5xx or a 408, which says nothing of the context,
    /// unconfirmed and posted again in five seconds; any other refusal in the Stagewatch's own words; a 2xx none.
    /// </summary>
    [Fact]
    public void AContextAnswersWordsAreUnconfirmedForA5xxOr408AndTheStagewatchsOwnOtherwise()
    {
        Assert.Null(StagewatchLinkService.ContextAnswerWords("sw", 200, "HTTP 200", 0));
        Assert.Null(StagewatchLinkService.ContextAnswerWords("sw", 299, "HTTP 299", 0));
        Assert.Equal("Stagewatch sw did not confirm this desk's context (503 — it may have run) — posted again in five seconds",
            StagewatchLinkService.ContextAnswerWords("sw", 503, "busy", 0));
        Assert.Equal("Stagewatch sw did not confirm this desk's context (500 — it may have run) — posted again in five seconds",
            StagewatchLinkService.ContextAnswerWords("sw", 500, "HTTP 500", 0));
        Assert.Equal("Stagewatch sw did not confirm this desk's context (408 — it may have run) — posted again in five seconds",
            StagewatchLinkService.ContextAnswerWords("sw", 408, "HTTP 408", 0));
        Assert.Equal("Stagewatch sw refused this desk's context — HTTP 404", StagewatchLinkService.ContextAnswerWords("sw", 404, "HTTP 404", 0));
        Assert.Equal("Stagewatch sw refused this desk's context — link again", StagewatchLinkService.ContextAnswerWords("sw", 401, "link again", 0));
        Assert.Equal("Stagewatch sw refused this desk's context — not this node", StagewatchLinkService.ContextAnswerWords("sw", 403, "not this node", 0));
        Assert.Equal("Stagewatch sw refused this desk's context — rate limit", StagewatchLinkService.ContextAnswerWords("sw", 429, "rate limit", 4));
    }

    /// <summary>
    /// What a context answer's words leave of the run's one value: a refused or unconfirmed answer's own words, marked the context's; a
    /// 2xx (no words) takes back only what a context answer said — never the approval queue's words or a hold's — and the key's standing
    /// in the value is the one it came with.
    /// </summary>
    [Fact]
    public void AContextAnswersWordsTakeBackOnlyWhatAContextAnswerSaid()
    {
        var key = new StagewatchKey { Word = "key", Keyed = true };
        var start = StagewatchLinkService.KeyStanding.None with { Key = key };
        var refused = StagewatchLinkService.ContextSaid(start, "Stagewatch sw refused this desk's context — rate limit");
        Assert.Equal(("Stagewatch sw refused this desk's context — rate limit", true), (refused.ApprovalWords, refused.Context));
        Assert.Same(key, refused.Key);
        var taken = StagewatchLinkService.ContextSaid(refused, "");
        Assert.Equal(("", false), (taken.ApprovalWords, taken.Context));
        Assert.Same(key, taken.Key);
        var queue = start with { ApprovalWords = "approval desk: Stagewatch sw — the assistant's proposals go there" };
        Assert.Same(queue, StagewatchLinkService.ContextSaid(queue, ""));
        var held = start with { ApprovalWords = "approval desk: Stagewatch sw — the assistant's proposals wait while this desk's key is held there" };
        Assert.Same(held, StagewatchLinkService.ContextSaid(held, ""));
        var unconfirmed = StagewatchLinkService.ContextSaid(queue, "Stagewatch sw did not confirm this desk's context (503 — it may have run) — posted again in five seconds");
        Assert.Equal(("Stagewatch sw did not confirm this desk's context (503 — it may have run) — posted again in five seconds", true), (unconfirmed.ApprovalWords, unconfirmed.Context));
    }

    /// <summary>
    /// The words after a context answer are that answer's own, never the one's before it: a 429 to this desk's context, then a 2xx that
    /// says each standing (verified key, operator, none, and an older Stagewatch's take with no word) — the rate limit's words go in the
    /// one value the 2xx's standing is written in, and no value from it on carries them. And the readers' pair: every value read through
    /// the readers' one read is the very value the run was given (<see cref="StagewatchLinkService.StandingWritten"/>), never one made
    /// of two reads.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("key")]
    [InlineData("operator")]
    [InlineData("none")]
    [InlineData("legacy")]
    public void AContextAnswerAfterARateLimitLeavesItsOwnWordsForEachStanding(string standing)
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var legacy = standing == "legacy";
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame)
        {
            Legacy = legacy,
            ContextStatus = "429",
            ContextBody = "{\"ok\":false,\"error\":\"rate limit: too many requests with this key\"}",
            ContextRetryAfter = 1,
        };
        var link = services.Kernel.Stagewatch;
        var written = new ConcurrentQueue<StagewatchLinkService.KeyStanding>();
        Action<StagewatchLinkService.KeyStanding> onWritten = written.Enqueue;
        var read = new List<(string Status, StagewatchLinkService.KeyStanding Standing)>();
        link.StandingWritten += onWritten;
        try
        {
            const string rateWords = "Stagewatch localhost refused this desk's context — rate limit: too many requests with this key";
            Link(vm, services, stagewatch);
            PumpUntil(() =>
            {
                read.Add(link.StatusAndApprovals);
                return link.ApprovalWords == rateWords;
            }, 15000);
            Assert.False(link.Key.Fault);

            // The 2xx that says the standing, posted once the rate limit's hold is out: its own words are none.
            stagewatch.ContextBody = legacy ? "{\"ok\":true}" : "{\"ok\":true,\"verified\":\"" + standing + "\"}";
            stagewatch.ContextStatus = "200";
            var at = written.Count;
            PumpUntil(() =>
            {
                read.Add(link.StatusAndApprovals);
                return written.Skip(at).Any(s => s.ApprovalWords.Length == 0);
            }, 20000);
            var twoHundred = written.Skip(at).First(s => s.ApprovalWords.Length == 0);
            Assert.Equal(legacy ? "" : standing, twoHundred.Key.Word);
            Assert.Equal(legacy, twoHundred.Key.Legacy);
            Assert.Equal(standing == "none", twoHundred.Key.NotAccepted);
            Assert.False(twoHundred.Context);
            PumpFor(1000);
            read.Add(link.StatusAndApprovals);
            Assert.All(written.SkipWhile(s => !ReferenceEquals(s, twoHundred)), s => Assert.NotEqual(rateWords, s.ApprovalWords));
            Assert.Equal("", link.ApprovalWords);
            var (status, said) = link.StatusAndApprovals;
            Assert.Equal("", said.ApprovalWords);
            if (standing == "none") Assert.Contains(StagewatchKey.NotAcceptedWords, status, StringComparison.Ordinal);

            // The Nodes line's reader: every value it read is one the run was given whole, and the status beside it says that value's key.
            var given = new HashSet<object>(written, ReferenceEqualityComparer.Instance) { StagewatchLinkService.KeyStanding.None };
            var made = read.Where(r => !given.Contains(r.Standing)).ToArray();
            Assert.True(made.Length == 0, $"{made.Length} of {read.Count} values read were never written: " + string.Join(" | ", made.Take(3).Select(r => r.Standing.Key.Word + "/" + r.Standing.ApprovalWords)));
            var torn = read.Where(r => r.Status.Contains(StagewatchKey.NotAcceptedWords, StringComparison.Ordinal) != r.Standing.Key.NotAccepted).ToArray();
            Assert.True(torn.Length == 0, $"{torn.Length} of {read.Count} statuses say another key than the value read beside them: " + string.Join(" | ", torn.Take(3).Select(r => r.Standing.Key.Word + " / " + r.Status)));
        }
        finally
        {
            link.StandingWritten -= onWritten;
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    /// <summary>
    /// An answer a later word overtook says nothing of the standing, and its words are not written over the later one's: a 403 to this
    /// desk's context whose call left before a verdict that takes the key applies nothing — no hold, no standing — and no value the run is
    /// given carries its "refused … speaks for" beside the verified key. The lane's next call shows the 403 was read and done with.
    /// </summary>
    [AvaloniaFact]
    public void AContextAnswerALaterVerdictOvertookWritesNoWordsBesideTheLaterStanding()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { PostHeld = first };
        var link = services.Kernel.Stagewatch;
        var written = new ConcurrentQueue<StagewatchLinkService.KeyStanding>();
        Action<StagewatchLinkService.KeyStanding> onWritten = written.Enqueue;
        link.StandingWritten += onWritten;
        int Posts() => stagewatch.Requests.Count(r => r.What == "POST /api/peers/context");
        try
        {
            var id = services.Kernel.ShowBusId;
            var refusedWords = $"Stagewatch localhost refused this desk's context — {StagewatchBytes.SpeaksFor("1a2b3c4d", id)}";
            stagewatch.ContextBody = "{\"ok\":false,\"error\":\"" + StagewatchBytes.SpeaksFor("1a2b3c4d", id) + "\"}";
            stagewatch.ContextStatus = "403";
            Link(vm, services, stagewatch);
            PumpUntil(() => Posts() == 1 && link.Key.Word == "key", 15000);                          // the post left and waits there
            var reads = stagewatch.ContextReads;
            var before = written.Count;
            stagewatch.Say(StagewatchBytes.Verdict("node", "patterns", id, "key"));
            PumpUntil(() => written.Count > before, 10000);                                            // the verdict's standing, after the post left
            stagewatch.PostHeld = second;                                                              // nothing answers after the 403 but it
            var heldFor = Stopwatch.GetElapsedTime(Interlocked.Read(ref stagewatch.PostHeldSince));
            first.SetResult();
            // The 403 went back before the side call's time was out, so the post read it (the overtaken Stand), not no answer at all.
            Assert.True(heldFor < StagewatchFrame.SideCallWithin - TimeSpan.FromMilliseconds(500),
                $"the post was held {heldFor.TotalMilliseconds:0} ms of the side call's {StagewatchFrame.SideCallWithin.TotalMilliseconds:0} ms: its 403 may have been read as no answer");
            PumpUntil(() => stagewatch.ContextReads > reads, 15000);                                   // the lane's next call: the 403 is done with
            Assert.Equal("key", link.Key.Word);
            Assert.False(link.Key.NotAccepted);
            Assert.Equal(TimeSpan.Zero, link.KeyHeld);
            Assert.Equal("", link.ApprovalWords);
            Assert.DoesNotContain(written, s => s.ApprovalWords == refusedWords);
        }
        finally
        {
            first.TrySetResult();
            second.TrySetResult();
            link.StandingWritten -= onWritten;
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AStagewatchThatSendsNoVerdictIsJudgedByItsHttpAnswersAndSaidInAmber()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        // Stagewatch 2.16's bytes: the first thing a socket hears is a frame, and a context taken says nothing of its proof.
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame) { Legacy = true };
        var link = services.Kernel.Stagewatch;
        try
        {
            Link(vm, services, stagewatch);
            PumpUntil(() => services.Stage.Following.Length > 0 && link.Key.Legacy && link.Sight.Context is not null && stagewatch.KeyedCalls >= 2, 15000);

            // P-legacy: the fallback labelled in amber, in every reader, and STATE's key empty — Stagewatch said neither.
            Assert.Equal(StagewatchKey.LegacyWords, link.Key.Line);
            var row = StagewatchRow(services);
            Assert.Equal(("", "amber"), (row.GetProperty("key").GetString(), row.GetProperty("light").GetString()));
            Assert.Contains(StagewatchKey.LegacyWords, row.GetProperty("words").GetString(), StringComparison.Ordinal);
            services.Nodes.Poll();
            var card = Assert.Single(services.Nodes.ShowApps, c => c.Linked);
            Assert.Equal("#FFB020", card.Hue);
            Assert.Contains(" · " + StagewatchKey.LegacyWords + " · link ", card.Line, StringComparison.Ordinal);
            services.Eye.Refresh();
            var node = services.Eye.Graph.Nodes.Single(n => n.Kind == EyeKind.ShowApp && n.Label.StartsWith("Stagewatch", StringComparison.Ordinal));
            Assert.Equal(CheckLight.Amber, node.Light);
            Assert.StartsWith("Keynote", node.Sub, StringComparison.Ordinal);                        // the label is no fault: its headline stays
            Assert.Contains("this desk's key: " + StagewatchKey.LegacyWords, node.Words);
            Assert.Contains("  this desk's key: " + StagewatchKey.LegacyWords, ShowBusView.BriefLines(services.Apps(DateTime.UtcNow)));
            Assert.Equal(1, Logged(b.Dir, "Stagewatch link: localhost — " + StagewatchKey.LegacyWords + "."));

            // Its HTTP answers are the evidence: a keyed call refused (401) refuses the key, held, and what a held key
            // cannot read is not shown as current. A far end that echoes the bearer: the key masked in every reader.
            stagewatch.ContextBody = "{\"ok\":false,\"error\":\"unknown or revoked API key: Bearer swk_testkey\"}";
            stagewatch.ContextStatus = "401";
            PumpUntil(() => link.Key.Refused, 20000);
            Assert.Equal("KEY REFUSED — unknown or revoked API key: Bearer ••• · " + StagewatchKey.LegacyWords, link.Key.Line);
            Assert.Equal("refused", StagewatchRow(services).GetProperty("key").GetString());
            Assert.DoesNotContain("swk_testkey", services.Router.StateJson(), StringComparison.Ordinal);
            Assert.DoesNotContain("swk_testkey", link.Status, StringComparison.Ordinal);
            Assert.Equal(0, LogLines(b.Dir, "swk_testkey"));
            Assert.Equal(1, Logged(b.Dir, "unknown or revoked API key: Bearer •••"));
            Assert.InRange(link.KeyHeld.TotalSeconds, 50, 60.5);
            PumpUntil(() => link.Sight.Context is null, 15000);
            var keyed = stagewatch.KeyedCalls;
            PumpFor(3000);
            Assert.Equal(keyed, stagewatch.KeyedCalls);
            Assert.Equal(StageTimerPhase.Running, services.Stage.Time().Phase);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            link.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    // ---- Show Bus 1.3 §2: one id, one peer; two machines with one id; the table bounded ----------------------------

    /// <summary>A hello as the desk's listener hears it, now, from <paramref name="address"/> — the datagram's own source.</summary>
    private static bool Heard(AppServices services, string t, string id, string inst, string host, string address, string name = "Hall A", int port = 9924, string tls = "")
        => services.Kernel.Beacon.ShowBus.Hear(Encoding.UTF8.GetBytes($"{{\"t\":\"{t}\",\"v\":1,\"proto\":3,\"id\":\"{id}\",\"inst\":\"{inst}\",\"name\":\"{name}\",\"host\":\"{host}\",\"ports\":{{\"http\":{port},\"ws\":{port}}},\"caps\":[\"context\"]{(tls.Length > 0 ? $",\"tls\":\"{tls}\"" : "")}}}"), address, DateTime.UtcNow, "not-this-desk");

    /// <summary>A forged id of the floods, from <paramref name="i"/>: the same at every run.</summary>
    private static string Forged(string prefix, int i) => prefix + i.ToString("x4", System.Globalization.CultureInfo.InvariantCulture);

    [AvaloniaFact]
    public void AnIdTwoMachinesSayIsAmberInEveryReaderAndGetsNoNewLinkWhileAFloodIsBoundedCountedAndSaid()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        const string words = "two machines say they are c1a5c1a5c1a5: FOH-PC at 10.0.0.5 and FOH-PC2 at 10.0.0.7";
        try
        {
            // Two running Stagewatches say one id, taking turns.
            Heard(services, "main", "c1a5c1a5c1a5", "aaaaaaaa", "FOH-PC", "10.0.0.5");
            Heard(services, "main", "c1a5c1a5c1a5", "bbbbbbbb", "FOH-PC2", "10.0.0.7");
            Heard(services, "main", "c1a5c1a5c1a5", "aaaaaaaa", "FOH-PC", "10.0.0.5");

            // The link that finds a Stagewatch on the show network dials no new link to it while the mark stands, and says why.
            var link = vm.State.Control.Stagewatch;
            link.Host = "";
            link.ApiKey = "swk_testkey";
            link.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            PumpUntil(() =>
            {
                Heard(services, "main", "c1a5c1a5c1a5", "aaaaaaaa", "FOH-PC", "10.0.0.5");
                return services.Kernel.Stagewatch.Status.Contains(words + " — no new link to it", StringComparison.Ordinal);
            });
            Assert.Equal("c1a5c1a5c1a5", services.Kernel.Stagewatch.NodeId);                        // held off, the id stays the link's
            Assert.Equal(words, services.Kernel.Stagewatch.Held);
            Assert.Equal("", services.Kernel.Stagewatch.Sight.Name);                                  // nothing dialled

            // STATE: the app's row amber with both machines named, its conflict flagged at the row's end; the link's row amber
            // with the same words while nothing is linked, so a deck that reads its light and headline sees the hold.
            var bus = JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus");
            var row = bus.GetProperty("apps").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "c1a5c1a5c1a5");
            Assert.Equal(("amber", words, true), (row.GetProperty("light").GetString(), row.GetProperty("headline").GetString(), row.GetProperty("conflict").GetBoolean()));
            var sw = bus.GetProperty("stagewatch");
            Assert.Equal(("off", "amber", words, words), (sw.GetProperty("state").GetString(), sw.GetProperty("light").GetString(), sw.GetProperty("headline").GetString(), sw.GetProperty("held").GetString()));
            Assert.Contains(words, sw.GetProperty("words").GetString(), StringComparison.Ordinal);
            Assert.Equal(0, bus.GetProperty("dropped").GetInt64());

            // The Nodes page: the card amber, the words on it; one log line for the mark.
            services.Nodes.Poll();
            var card = services.Nodes.ShowApps.Single(c => c.Id == "c1a5c1a5c1a5");
            Assert.Equal("#FFB020", card.Hue);
            Assert.Contains(words, card.Line, StringComparison.Ordinal);
            PumpUntil(() => LogLines(b.Dir, "Show network: " + words) == 1);
            // The context any app's assistant reads, and the Eye.
            Assert.Contains(words, services.ContextJson(), StringComparison.Ordinal);
            Assert.Contains(services.Apps(DateTime.UtcNow), a => a.Conflict == words);

            // A flood while the link is held: the id it is held off is needed, so its entry and its mark stay whatever is
            // heard, and the link still dials nothing — a flood cannot wipe the mark and let the next hello be dialled.
            for (var i = 0; i < 300; i++)
                Assert.True(Heard(services, "messenger", Forged("f0rged", i), "0a0a0a0a", "X", "10.9." + (i / 250) + "." + (i % 250)));
            var kept = services.Kernel.Beacon.ShowBus.Snapshot(DateTime.UtcNow);
            Assert.Equal(ShowBusPeers.MaxPeers, kept.Count);
            Assert.NotNull(kept.Single(p => p.Id == "c1a5c1a5c1a5").Conflict);
            Assert.Equal(300 + 1 - ShowBusPeers.MaxPeers, services.Kernel.Beacon.ShowBus.Dropped);
            PumpFor(1500);
            Assert.Equal(("c1a5c1a5c1a5", ""), (services.Kernel.Stagewatch.NodeId, services.Kernel.Stagewatch.Sight.Name));
            Assert.Contains(words + " — no new link to it", services.Kernel.Stagewatch.Status, StringComparison.Ordinal);
            services.Nodes.Poll();
            PumpUntil(() => LogLines(b.Dir, "apps dropped from the hello table (173 since start)") == 1);

            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();

            // A Stagewatch this desk pinned is needed: a flood of 300 more forged ids never puts it out; the id no longer held
            // goes first, said so — put out, not cleared; every drop is counted, and said once a minute.
            Heard(services, "main", "5ca1ab1e0001", "0a1b2c3d", "STAGE-PC", "10.0.0.9");
            link.SetPin("node:5ca1ab1e0001", TlsFingerprint.Prefix + new string('a', 64));
            services.Nodes.Poll();
            for (var i = 0; i < 300; i++)
                Assert.True(Heard(services, "messenger", Forged("f1rged", i), "0a0a0a0a", "X", "10.8." + (i / 250) + "." + (i % 250)));
            var held = services.Kernel.Beacon.ShowBus.Snapshot(DateTime.UtcNow);
            Assert.Equal(ShowBusPeers.MaxPeers, held.Count);
            Assert.Contains(held, p => p.Id == "5ca1ab1e0001");
            Assert.DoesNotContain(held, p => p.Id == "c1a5c1a5c1a5");                                    // not needed once the link is off: out first
            Assert.Equal(474, services.Kernel.Beacon.ShowBus.Dropped);                                   // 173, then the old mark, then 300
            Assert.Equal(474, JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus").GetProperty("dropped").GetInt64());
            services.Nodes.Poll();
            Assert.Contains("474 apps dropped from the hello table since start", services.Nodes.ShowBusLine, StringComparison.Ordinal);
            PumpUntil(() => LogLines(b.Dir, "Show network: c1a5c1a5c1a5 was put out of the full hello table") == 1);
            Assert.Equal(0, LogLines(b.Dir, "c1a5c1a5c1a5 — no two machines heard taking turns"));        // never said cleared
            Assert.Equal(1, LogLines(b.Dir, "apps dropped from the hello table ("));                      // once in the minute
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void FoundOnTheShowNetworkTheLinkHoldsOffAStagewatchInConflictAndMovesOnlyToOneThisDeskPinned()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        try
        {
            // Hall A, the first heard, is said by two machines; Hall B is heard alone (at a door nothing answers on).
            var annex = FreePort();
            void Hall()
            {
                Heard(services, "main", "a0a0a0a0a0a0", "aaaaaaaa", "FOH-PC", "10.0.0.5", "Hall A");
                Heard(services, "main", "b0b0b0b0b0b0", "cccccccc", "ANNEX-PC", "127.0.0.1", "Hall B", annex);
            }
            Hall();
            Heard(services, "main", "a0a0a0a0a0a0", "bbbbbbbb", "FOH-PC2", "10.0.0.7", "Hall A");
            Hall();

            var link = vm.State.Control.Stagewatch;
            link.Host = "";
            link.ApiKey = "swk_testkey";
            link.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            PumpUntil(() =>
            {
                Hall();
                seen.Add(services.Kernel.Stagewatch.NodeId);
                return services.Kernel.Stagewatch.Held.Length > 0;
            });
            // Held, and held: the link does not move to Hall B, whose id this desk never pinned, with this desk's key.
            for (var i = 0; i < 30; i++)
            {
                Hall();
                PumpFor(50);
                seen.Add(services.Kernel.Stagewatch.NodeId);
            }
            Assert.DoesNotContain("b0b0b0b0b0b0", seen);
            Assert.Equal("a0a0a0a0a0a0", services.Kernel.Stagewatch.NodeId);
            Assert.StartsWith("two machines say they are a0a0a0a0a0a0", services.Kernel.Stagewatch.Held, StringComparison.Ordinal);

            // Hall B pinned: a Stagewatch this desk has linked to before is one the link may move to.
            link.SetPin("node:b0b0b0b0b0b0", TlsFingerprint.Prefix + new string('b', 64), PinTrust.Person);
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            PumpUntil(() =>
            {
                Hall();
                return services.Kernel.Stagewatch.NodeId == "b0b0b0b0b0b0";
            });
            Assert.Equal("", services.Kernel.Stagewatch.Held);
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ATypedAddressNeverBorrowsTheRecordOfAHelloThatOnlySaysItIsThatHost()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        try
        {
            // A machine elsewhere says hello naming the typed address as its host, the typed door, a name that sorts first and
            // another certificate. Its datagrams come from its own address: it is heard, never taken for the typed one.
            void Forger() => Heard(services, "main", "e1110001", "0e0e0e0e", "localhost", "10.0.0.66", "A", stagewatch.Port, TlsFingerprint.Prefix + new string('c', 64));
            Forger();
            Link(vm, services, stagewatch);
            PumpUntil(() =>
            {
                Forger();
                return services.Kernel.Stagewatch.Sight is { State: ShowBusState.Live, Frame: not null };
            }, 20000);

            // The link keeps the typed address's own record: no node id borrowed, its own name, no hello's TLS words.
            Assert.Equal("", services.Kernel.Stagewatch.NodeId);
            Assert.Equal("localhost", services.Stage.Following);
            Assert.DoesNotContain("cccccc", services.Kernel.Stagewatch.TlsWords, StringComparison.Ordinal);   // never the hello's certificate
            Assert.Equal(0, LogLines(b.Dir, "the hello heard for A"));
            // Every reader: the forged app is only heard; the link is drawn as an app of its own.
            var apps = services.Apps(DateTime.UtcNow);
            Assert.False(apps.Single(a => a.Id == "e1110001").Linked);
            var linked = Assert.Single(apps, a => a.Linked);
            Assert.NotEqual("e1110001", linked.Id);
            var row = JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus").GetProperty("apps").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "e1110001");
            Assert.Equal("heard on the show network", row.GetProperty("headline").GetString());
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ALiveLinkIsKeptWhenItsIdFallsIntoConflictAndEveryReaderSaysSo()
    {
        var b = TestApp.Boot();
        var (services, vm) = (b.Services, b.Vm);
        using var stagewatch = new FakeStagewatch(this, services, RunningFrame);
        const string words = "two machines say they are a1b2c3d4: STAGE-PC2 at 10.0.0.7 and STAGE-PC at localhost";
        try
        {
            // Found on the show network and linked.
            void Stage() => Heard(services, "main", "a1b2c3d4", "0a1b2c3d", "STAGE-PC", "localhost", "Hall A", stagewatch.Port);
            Stage();
            var link = vm.State.Control.Stagewatch;
            link.Host = "";
            link.ApiKey = "swk_testkey";
            link.Enabled = true;
            Dispatcher.UIThread.RunJobs();
            services.Kernel.Stagewatch.Reconcile();
            PumpUntil(() =>
            {
                Stage();
                return services.Kernel.Stagewatch.Sight is { State: ShowBusState.Live, Frame: not null } && services.Kernel.Stagewatch.Sight.Context is not null;
            }, 20000);
            var dials = stagewatch.Dials;

            // Another machine starts saying its id: A, B, A — the id is in conflict, and the link it has is kept (13.4.4).
            Heard(services, "main", "a1b2c3d4", "0b1c2d3e", "STAGE-PC2", "10.0.0.7", "Hall A", stagewatch.Port);
            Stage();
            Assert.Equal(words, services.Kernel.Beacon.ShowBus.Snapshot(DateTime.UtcNow).Single(p => p.Id == "a1b2c3d4").Conflict?.Words);
            for (var i = 0; i < 40; i++)
            {
                Stage();
                PumpFor(50);
            }
            Assert.Equal(ShowBusState.Live, services.Kernel.Stagewatch.Sight.State);
            Assert.Equal(dials, stagewatch.Dials);                                                     // never dropped, never redialled
            Assert.Equal("", services.Kernel.Stagewatch.Held);

            // Every reader: the linked app amber with both machines named — STATE's apps row and the link's own row.
            var bus = JsonDocument.Parse(services.Router.StateJson()).RootElement.GetProperty("bus");
            var row = bus.GetProperty("apps").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "a1b2c3d4");
            Assert.Equal(("amber", true), (row.GetProperty("light").GetString(), row.GetProperty("conflict").GetBoolean()));
            var sw = bus.GetProperty("stagewatch");
            Assert.Equal(("live", "amber", words, ""), (sw.GetProperty("state").GetString(), sw.GetProperty("light").GetString(), sw.GetProperty("headline").GetString(), sw.GetProperty("held").GetString()));
            var app = services.Apps(DateTime.UtcNow).Single(a => a.Id == "a1b2c3d4");
            Assert.True(app.Linked);
            Assert.True(ShowBusView.ConflictAmber(app));
        }
        finally
        {
            vm.State.Control.Stagewatch.Enabled = false;
            services.Kernel.Stagewatch.Reconcile();
            Dispatcher.UIThread.RunJobs();
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void ACertificateMadeBefore13IsReplacedOnceAtAStartAndItsReplacementIsKeptAtTheNext()
    {
        // A five-year certificate as Patterns made before Show Bus 1.3, kept beside the settings, 800 days left.
        string oldPrint = "";
        var b = TestApp.Boot(prepare: dir =>
        {
            using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=FOH", key, System.Security.Cryptography.HashAlgorithmName.SHA256);
            var notAfter = DateTime.UtcNow.AddDays(800);
            using var old = request.CreateSelfSigned(new DateTimeOffset(notAfter.AddDays(-1826)), new DateTimeOffset(notAfter));
            oldPrint = TlsFingerprint.Of(old);
            File.WriteAllText(Path.Combine(dir, TlsCertificateService.FileName),
                JsonSerializer.Serialize(new { v = 1, protection = "owner-only-file", pkcs12 = Convert.ToBase64String(TlsIdentity.Export(old)) }));
        });
        try
        {
            var made = b.Services.Kernel.Tls.Certificate;
            Assert.NotNull(made);
            var print = TlsFingerprint.Of(made!);
            Assert.NotEqual(oldPrint, print);                                                         // replaced at this start
            Assert.Equal(TlsIdentity.Life, made!.NotAfter.ToUniversalTime() - made.NotBefore.ToUniversalTime());
            PumpUntil(() => LogLines(b.Dir, $"TLS: this desk's certificate spans 1826 days, more than the 825") == 1);
            Assert.Equal(1, LogLines(b.Dir, $"every client that pinned {oldPrint} sees CERTIFICATE CHANGED once"));

            // The next start reads the replacement and keeps it: the change is seen once.
            using var next = new TlsCertificateService(b.Dir, "FOH");
            Assert.Equal(print, next.Fingerprint);
            Assert.Equal(1, LogLines(b.Dir, "more than the 825"));
            Assert.Equal(0, LogLines(b.Dir, $"every client that pinned {print}"));
        }
        finally
        {
            b.Dispose();
        }
    }
}
