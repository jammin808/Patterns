using System.Collections.Concurrent;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Patterns.Devices;
using Xunit;

namespace Patterns.Devices.Tests;

/// <summary>
/// A machine's MIDI as a test drives it: how long the driver takes to open a port or to close one is the test's to say. A port is
/// single-client as the driver's are: one asked for between another's first moment in the driver and its last is refused.
/// </summary>
public sealed class FakeMidi : MidiMachine
{
    private readonly ConcurrentQueue<string> _said = new();
    private readonly ConcurrentDictionary<string, int> _taken = new();
    private int _numbered;

    /// <summary>Set while the driver answers an open at once; reset, every open waits inside the driver until it is set.</summary>
    public ManualResetEventSlim OpensAnswer { get; } = new(true);

    /// <summary>Set while the driver closes a port at once; reset, every close waits inside the driver until it is set.</summary>
    public ManualResetEventSlim ClosesAnswer { get; } = new(true);

    /// <summary>The opens the driver was asked for, counted from what is said: an open that is counted is in <see cref="Said"/>.</summary>
    public int Opens => _said.Count(words => words.StartsWith("opening ", StringComparison.Ordinal));

    /// <summary>What the driver was asked and did, in order: "opening 1", "open 1", "closing 1", "closed 1".</summary>
    public IReadOnlyList<string> Said => _said.ToArray();

    public ConcurrentQueue<FakePort> Ports { get; } = new();

    /// <summary>The surface whose cable is out: the driver is asked for it and has none.</summary>
    public string Unplugged { get; set; } = "";

    public override IMidiPort? Open(string wanted, Action<int> heard, out string why)
    {
        why = $"'{wanted}' is not plugged in — waiting";
        if (wanted == Unplugged) return null;
        why = "";
        var n = Interlocked.Increment(ref _numbered);
        Say($"opening {n}");
        if (!_taken.TryAdd(wanted, n)) throw new InvalidOperationException("AlreadyAllocated");
        OpensAnswer.Wait();
        var port = new FakePort(this, n, heard, () => _taken.TryRemove(wanted, out _));
        Ports.Enqueue(port);
        Say($"open {n}");
        return port;
    }

    public void Say(string words) => _said.Enqueue(words);
}

public sealed class FakePort(FakeMidi machine, int n, Action<int> heard, Action free) : IMidiPort
{
    private int _closes;

    public int Closes => Volatile.Read(ref _closes);

    /// <summary>The thread the port was closed on; 0 before.</summary>
    public int ClosedOn { get; private set; }

    /// <summary>The surface's cable is out: a write throws.</summary>
    public bool Gone { get; set; }

    public bool HasLamps => true;

    /// <summary>The surface sends a message, on the calling thread as the driver's own.</summary>
    public void Hear(int message) => heard(message);

    public void Send(int message)
    {
        if (Gone) throw new InvalidOperationException("the surface is gone");
    }

    public void Dispose()
    {
        ClosedOn = Environment.CurrentManagedThreadId;
        Interlocked.Increment(ref _closes);
        machine.Say($"closing {n}");
        machine.ClosesAnswer.Wait();
        free();
        machine.Say($"closed {n}");
    }
}

/// <summary>
/// A MIDI surface's close, against a driver as slow as the test makes it: the closing thread waits for nothing, a tick that ends
/// after the close lets go of what it opened, a port is closed once whoever asks and wherever from, and the next link stays out of
/// the driver while the last one's open or close is still in it.
/// </summary>
public sealed class MidiSurfaceCloseTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    /// <summary>Long enough for what must not happen to have shown itself; nothing passes by it.</summary>
    private const int Settle = 200;

    private const int Press = 0x90 | (53 << 8) | (127 << 16);
    private const int Fader7 = 0xB0 | (7 << 8) | (64 << 16);
    private const int Fader8 = 0xB0 | (8 << 8) | (64 << 16);

    /// <summary>One sample tick of a link on a hand-moved clock, run where the clock is moved.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(MidiCoalescer.SampleMs);

    private static void Until(Func<bool> test, string what) => Assert.True(SpinWait.SpinUntil(test, Wait), "never came: " + what);

    private static FakePort Opened(MidiSurfaceLink link, FakeMidi machine)
    {
        link.Start();
        Until(() => link.IsOpen, "the surface open — " + link.Status);
        return machine.Ports.Last();
    }

    [Fact]
    public void ACloseWhileTheTickIsInTheDriverIsSafeHoweverLateTheTickEndsAndWhatItOpenedIsClosed()
    {
        var machine = new FakeMidi();
        machine.OpensAnswer.Reset();
        var link = new MidiSurfaceLink("APC40", machine);
        var lines = new ConcurrentQueue<string>();
        link.LineReceived += lines.Enqueue;
        link.Start();
        Until(() => machine.Opens == 1, "the tick in the driver");

        link.Dispose();                                                                              // the tick is in the driver still, and cannot leave before the test lets it
        Assert.Equal(new[] { "opening 1" }, machine.Said);
        Assert.Equal(("closed", false), (link.Status, link.IsOpen));

        machine.OpensAnswer.Set();
        Until(() => machine.Said.Contains("closed 1"), "the late port closed: " + string.Join(", ", machine.Said));
        machine.Ports.Single().Hear(Press);                                                          // the driver's last word, after the close
        Thread.Sleep(Settle);                                                                        // the tick has ended: whatever its timer still had to say of it is said
        Assert.Equal(1, machine.Ports.Single().Closes);
        Assert.Equal(1, machine.Opens);
        Assert.Equal(("closed", false), (link.Status, link.IsOpen));
        Assert.Empty(lines);
    }

    [Fact]
    public void ClosedFromSeveralThreadsAtOnceAndAgainThePortClosesOnceAndNoCallerWaitsForTheDriver()
    {
        var machine = new FakeMidi();
        var link = new MidiSurfaceLink("APC40", machine);
        var port = Opened(link, machine);
        machine.ClosesAnswer.Reset();
        using var together = new Barrier(4);
        var closers = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            together.SignalAndWait();
            link.Dispose();
        })).ToList();
        foreach (var t in closers) t.Start();
        foreach (var t in closers) Assert.True(t.Join(Wait), "a close waited for the driver");
        link.Dispose();
        Until(() => machine.Said.Contains("closing 1"), "the port's close");
        Assert.DoesNotContain("closed 1", machine.Said);                                             // every caller is back, and the driver is closing yet
        machine.ClosesAnswer.Set();
        Until(() => machine.Said.Contains("closed 1"), "the port closed");
        Thread.Sleep(Settle);
        Assert.Equal(1, port.Closes);
    }

    [Fact]
    public void ALinkClosedByTheHandlerOfItsOwnTicksLineSaysNoOtherAndClosesItsPort()
    {
        var machine = new FakeMidi();
        var link = new MidiSurfaceLink("APC40", machine);
        var lines = new ConcurrentQueue<string>();
        link.LineReceived += line =>
        {
            lines.Enqueue(line);
            link.Dispose();
        };
        var port = Opened(link, machine);
        for (var i = 0; i < 2; i++)
        {
            port.Hear(Fader7);                                                                       // axes: read out by the tick, on its thread
            port.Hear(Fader8);
        }
        Until(() => port.Closes == 1, "the port closed");
        Thread.Sleep(Settle);
        Assert.Single(lines);
        Assert.Equal(1, port.Closes);
        Assert.Equal(1, machine.Opens);
    }

    [Fact]
    public void ALinkClosedByAPressIsNotClosedOnTheDriversOwnThread()
    {
        var machine = new FakeMidi();
        var link = new MidiSurfaceLink("APC40", machine);
        link.LineReceived += _ => link.Dispose();
        var port = Opened(link, machine);
        machine.ClosesAnswer.Reset();
        var driver = new Thread(() => port.Hear(Press));                                             // a press goes straight through: its handler runs in the driver's callback
        driver.Start();
        Assert.True(driver.Join(Wait), "the driver's callback was held by the close of its own port");
        machine.ClosesAnswer.Set();
        Until(() => machine.Said.Contains("closed 1"), "the port closed");
        Assert.NotEqual(driver.ManagedThreadId, port.ClosedOn);
    }

    [Fact]
    public void TheNextLinkWaitsForTheLastOnesPortToCloseBeforeItAsksForItsOwn()
    {
        var machine = new FakeMidi();
        var last = new MidiSurfaceLink("APC40", machine);
        Opened(last, machine);
        machine.ClosesAnswer.Reset();
        last.Dispose();
        var clock = new HandClock();
        using var next = new MidiSurfaceLink("APC40", machine, clock);
        next.Start();
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, machine.Opens);
        Assert.Equal("waiting for the MIDI driver — it has not finished closing the last port", next.Status);
        machine.ClosesAnswer.Set();
        Until(() => !machine.Closing, "the last port closed");
        clock.Advance(Tick);
        Assert.Equal("open (APC40)", next.Status);
        Assert.Equal(new[] { "opening 1", "open 1", "closing 1", "closed 1", "opening 2", "open 2" }, machine.Said);
    }

    /// <summary>
    /// A surface switched off and on while the driver is still opening it: the port the first link's late tick is about to be given
    /// is the desk's own, so the link in its place asks for nothing until that port has come and gone, and says what it waits for.
    /// </summary>
    [Fact]
    public void ALinkThatTakesThePlaceOfOneStillInTheDriverWaitsOutsideAndBlamesNobodyElse()
    {
        var machine = new FakeMidi();
        machine.OpensAnswer.Reset();
        var lastClock = new HandClock();
        var last = new MidiSurfaceLink("APC40", machine, lastClock);
        last.Start();
        var driver = new Thread(() => lastClock.Advance(Tick));                                      // the last link's tick, held in the driver
        driver.Start();
        Until(() => machine.Opens == 1, "the tick in the driver");
        last.Dispose();

        var clock = new HandClock();
        using var next = new MidiSurfaceLink("APC40", machine, clock);
        next.Start();
        for (var t = TimeSpan.Zero; t < TimeSpan.FromSeconds(10); t += Tick)
        {
            clock.Advance(Tick);
            Assert.Equal("waiting for the MIDI driver — it has not finished opening 'APC40'", next.Status);
        }
        Assert.Equal(1, machine.Opens);

        machine.OpensAnswer.Set();
        Assert.True(driver.Join(Wait), "the driver answered and the tick never ended");
        Until(() => !machine.Closing, "the late port closed");
        clock.Advance(Tick);
        Assert.Equal("open (APC40)", next.Status);
        Assert.Equal(new[] { "opening 1", "open 1", "closing 1", "closed 1", "opening 2", "open 2" }, machine.Said);
    }

    /// <summary>Through the desk's own device service: however often the area is switched and the port changed while the driver is slow, one worker is in the driver, and the surface wanted last is the one that opens.</summary>
    [Fact]
    public void ASurfaceSwitchedOverAndOverWhileTheDriverIsSlowHoldsOneWorkerInIt()
    {
        var machine = new FakeMidi();
        machine.OpensAnswer.Reset();
        var host = new NodeHost();
        var device = new DeviceConfig { Name = "Surface", Link = DeviceLink.Midi, Port = "APC40", Enabled = true };
        host.State.Interactive.Devices.Add(device);
        using var devices = new DeviceService(host) { LinkFactory = d => new MidiSurfaceLink(d.Port, machine) };
        host.State.Interactive.Enabled = true;
        devices.Reconcile();
        Until(() => machine.Opens == 1, "the first surface in the driver");
        foreach (var port in new[] { "Launchpad", "nanoKONTROL2", "X-TOUCH MINI", "APC mini" })
        {
            host.State.Interactive.Enabled = false;
            devices.Reconcile();
            device.Port = port;
            host.State.Interactive.Enabled = true;
            devices.Reconcile();
            Thread.Sleep(Settle);
            Assert.Equal(1, machine.Opens);
        }
        machine.OpensAnswer.Set();
        Until(() => devices.OpenMidiSurfaces.Count == 1, "the last surface open");
        Assert.Equal(new[] { "opening 1", "open 1", "closing 1", "closed 1", "opening 2", "open 2" }, machine.Said);
    }

    /// <summary>
    /// The closing thread is the desk's own. Forty surfaces, each with its tick held in a driver that answers only once every close
    /// has returned: a close that waited for the tick would wait for ever, and one that gave up after a second or two would, forty
    /// times over, outlast the limit here. A close that waits for nothing is far inside it on any machine.
    /// </summary>
    [Fact]
    public void NoCloseWaitsForATickInTheDriver()
    {
        const int surfaces = 40;
        var machines = Enumerable.Range(0, surfaces).Select(_ => new FakeMidi()).ToList();
        var links = new List<MidiSurfaceLink>();
        var ticks = new List<Thread>();
        foreach (var machine in machines)
        {
            machine.OpensAnswer.Reset();
            var clock = new HandClock();
            var link = new MidiSurfaceLink("APC40", machine, clock);
            link.Start();
            links.Add(link);
            var tick = new Thread(() => clock.Advance(Tick));                                        // a thread each: none of the pool's is held
            tick.Start();
            ticks.Add(tick);
        }
        Until(() => machines.All(m => m.Opens == 1), "every tick in its driver");
        var desk = new Thread(() => links.ForEach(l => l.Dispose()));
        desk.Start();
        var returned = desk.Join(Wait);
        var answered = machines.Count(m => m.Said.Contains("open 1"));
        foreach (var machine in machines) machine.OpensAnswer.Set();
        Assert.True(returned, "a close waited for the tick in the driver");
        Assert.Equal(0, answered);
        foreach (var tick in ticks) Assert.True(tick.Join(Wait), "a tick never ended");
        Until(() => machines.All(m => m.Said.Contains("closed 1")), "every late port closed");
    }

    [Fact]
    public void APortThatNeverClosesHoldsTheNextLinkTwoSecondsAndNoLonger()
    {
        var machine = new FakeMidi();
        var last = new MidiSurfaceLink("APC40", machine);
        Opened(last, machine);
        machine.ClosesAnswer.Reset();
        last.Dispose();
        var clock = new HandClock();
        using var next = new MidiSurfaceLink("Launchpad", machine, clock);
        next.Start();
        clock.Advance(TimeSpan.FromSeconds(2));                                                      // counted from the link's first look, a tick after its start
        Assert.Equal(1, machine.Opens);
        clock.Advance(Tick);
        Assert.Equal(2, machine.Opens);
        Assert.Equal("open (Launchpad)", next.Status);
        Assert.DoesNotContain("closed 1", machine.Said);
        machine.ClosesAnswer.Set();
    }

    /// <summary>The same surface again while its last port never finishes closing: refused, and the words name what is holding it, not another application.</summary>
    [Fact]
    public void ASurfaceRefusedWhileItsOwnLastPortIsStillClosingBlamesNobodyElse()
    {
        var machine = new FakeMidi();
        var last = new MidiSurfaceLink("APC40", machine);
        Opened(last, machine);
        machine.ClosesAnswer.Reset();
        last.Dispose();
        var clock = new HandClock();
        using var next = new MidiSurfaceLink("APC40", machine, clock);
        next.Start();
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(2, machine.Opens);
        Assert.Equal("'APC40' would not open — the MIDI driver has not finished closing the last port (AlreadyAllocated); retrying", next.Status);
        machine.ClosesAnswer.Set();
        Until(() => !machine.Closing, "the last port closed");
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal("open (APC40)", next.Status);
    }

    [Fact]
    public void ASurfaceAnotherApplicationHoldsIsSaidToBe()
    {
        var machine = new FakeMidi();
        Assert.NotNull(machine.Open("APC40", _ => { }, out _));                                      // somebody else's
        var clock = new HandClock();
        using var link = new MidiSurfaceLink("APC40", machine, clock);
        link.Start();
        clock.Advance(Tick);
        Assert.Equal("'APC40' would not open — another application may be holding it (AlreadyAllocated); retrying", link.Status);
    }

    [Fact]
    public void APortWhoseWriteFailedIsClosedBeforeItIsAskedForAgain()
    {
        var machine = new FakeMidi();
        var clock = new HandClock();
        using var link = new MidiSurfaceLink("APC40", machine, clock);
        link.Start();
        clock.Advance(Tick);
        var port = machine.Ports.Single();
        port.Gone = true;
        link.Write("LAMP 1 53 21");
        clock.Advance(TimeSpan.FromSeconds(1));
        Until(() => !machine.Closing, "the gone port closed");
        Assert.Equal((1, 1), (port.Closes, machine.Opens));                                          // let go at once, and not asked for before its retry is due
        Assert.Equal("write failed: the surface is gone", link.Status);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("open (APC40)", link.Status);
        Assert.Equal(new[] { "opening 1", "open 1", "closing 1", "closed 1", "opening 2", "open 2" }, machine.Said);
        Assert.Equal(1, port.Closes);
    }

    /// <summary>
    /// A link's own port is closed before it is asked for again, however the link came by it: one that had opened past another's slow
    /// close has the whole of its wait before it when its own port is the slow one.
    /// </summary>
    [Fact]
    public void ALinkThatOpenedPastASlowCloseStillWaitsForItsOwn()
    {
        var machine = new FakeMidi();
        var last = new MidiSurfaceLink("Launchpad", machine);
        Opened(last, machine);
        machine.ClosesAnswer.Reset();
        last.Dispose();
        var clock = new HandClock();
        using var link = new MidiSurfaceLink("APC40", machine, clock);
        link.Start();
        clock.Advance(TimeSpan.FromSeconds(2) + Tick);
        Assert.Equal("open (APC40)", link.Status);                                                   // past the slow close
        machine.ClosesAnswer.Set();
        Until(() => !machine.Closing, "the slow close");
        clock.Advance(TimeSpan.FromMinutes(10));

        machine.ClosesAnswer.Reset();
        machine.Ports.Last().Gone = true;
        link.Write("LAMP 1 53 21");
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((2, "write failed: the surface is gone"), (machine.Opens, link.Status));        // its own port is closing yet: not asked for, and not refused by itself
        machine.ClosesAnswer.Set();
        Until(() => !machine.Closing, "its own port closed");
        clock.Advance(Tick);
        Assert.Equal((3, "open (APC40)"), (machine.Opens, link.Status));
    }

    /// <summary>
    /// The driver never answers one surface's open. Another that had its say before — not plugged in, a write that failed — keeps those
    /// words for a second of the wait, as an ordinary wait is shorter, and then says what it waits for: its cable is not the fault any
    /// more. The surface in the driver says that it is not answered. Each says its own again as the driver answers.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhileTheDriverDoesNotAnswerEverySurfaceSaysSo(bool wasUnplugged)
    {
        var machine = new FakeMidi { Unplugged = wasUnplugged ? "Launchpad" : "" };
        var clock = new HandClock();
        using var waits = new MidiSurfaceLink("Launchpad", machine, clock);
        waits.Start();
        clock.Advance(Tick);
        if (!wasUnplugged)
        {
            Assert.True(waits.IsOpen, waits.Status);
            machine.Ports.Single().Gone = true;
            waits.Write("LAMP 1 53 21");
            clock.Advance(Tick);
            Until(() => !machine.Closing, "the gone port closed");
        }
        var before = wasUnplugged ? "'Launchpad' is not plugged in — waiting" : "write failed: the surface is gone";
        Assert.Equal(before, waits.Status);

        using var log = new StringWriter();                                                          // the log's lines, in a suite that gives it no file
        var error = Console.Error;
        Console.SetError(TextWriter.Synchronized(log));
        try
        {
            HeldThenLetGo();
        }
        finally
        {
            machine.OpensAnswer.Set();
            Console.SetError(error);
        }
        int Logged(string words) => log.ToString().Split(words).Length - 1;
        Assert.Equal(1, Logged("MIDI: 'Launchpad' is waiting for the MIDI driver — it has not finished opening 'APC40'."));
        Assert.Equal(1, Logged("MIDI: the MIDI driver has not answered for 'APC40' — waiting for it."));

        void HeldThenLetGo()
        {
            machine.OpensAnswer.Reset();
            var asked = machine.Opens;
            var heldClock = new HandClock();
            using var held = new MidiSurfaceLink("APC40", machine, heldClock);
            held.Start();
            var driver = new Thread(() => heldClock.Advance(Tick));                                      // its tick stays in the driver
            driver.Start();
            Until(() => machine.Opens == asked + 1, "the tick in the driver");
            machine.Unplugged = "";                                                                      // the cable goes back in

            clock.Advance(TimeSpan.FromSeconds(2.9));                                                    // due again after two seconds, and held for less than one
            Assert.Equal(before, waits.Status);
            heldClock.Advance(TimeSpan.FromSeconds(0.9));
            Assert.Equal("opening…", held.Status);
            clock.Advance(TimeSpan.FromSeconds(0.2));
            Assert.Equal("waiting for the MIDI driver — it has not finished opening 'APC40'", waits.Status);
            heldClock.Advance(TimeSpan.FromSeconds(0.2));
            Assert.Equal("the MIDI driver has not answered for 'APC40' — waiting for it", held.Status);
            clock.Advance(TimeSpan.FromMinutes(5));
            heldClock.Advance(TimeSpan.FromMinutes(5));
            Assert.Equal(asked + 1, machine.Opens);
            Assert.Equal(("waiting for the MIDI driver — it has not finished opening 'APC40'", "the MIDI driver has not answered for 'APC40' — waiting for it"), (waits.Status, held.Status));

            machine.OpensAnswer.Set();
            Assert.True(driver.Join(Wait), "the driver answered and the tick never ended");
            Assert.Equal("open (APC40)", held.Status);
            clock.Advance(Tick);
            Assert.Equal("open (Launchpad)", waits.Status);
            heldClock.Advance(Tick);
            Assert.Equal("open (APC40)", held.Status);
        }
    }

    /// <summary>A lamp and the close of its port meet from two threads: the driver has the one and then the other, never both, and no lamp after its close.</summary>
    [Fact]
    public void NoLampIsInTheDriverWhileItsPortClosesNorAfter()
    {
        var gate = new LampGate();
        var asked = new ConcurrentQueue<string>();
        using var inDriver = new ManualResetEventSlim();
        using var answers = new ManualResetEventSlim();
        void Driver(int message)
        {
            asked.Enqueue("send");
            inDriver.Set();
            answers.Wait();
            asked.Enqueue("sent");
        }
        void Close()
        {
            if (gate.Close()) asked.Enqueue("close");
        }
        var lamp = new Thread(() => gate.Send(Press, Driver));
        lamp.Start();
        Assert.True(inDriver.Wait(Wait), "the lamp in the driver");
        var close = new Thread(Close);
        close.Start();
        Thread.Sleep(Settle);
        Assert.Equal(new[] { "send" }, asked);
        answers.Set();
        Assert.True(lamp.Join(Wait), "the lamp");
        Assert.True(close.Join(Wait), "the close");
        gate.Send(Press, Driver);
        Close();
        Assert.Equal(new[] { "send", "sent", "close" }, asked);
    }

    [Fact]
    public void ALinkClosedBeforeItStartsAsksTheDriverNothing()
    {
        var machine = new FakeMidi();
        var link = new MidiSurfaceLink("APC40", machine);
        link.Dispose();
        link.Start();
        link.Write("LAMP 1 53 21");
        Thread.Sleep(Settle);
        Assert.Empty(machine.Said);
        Assert.Equal("closed", link.Status);
    }
}
