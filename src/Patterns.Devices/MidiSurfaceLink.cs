using System.Text;
using Patterns.Core.Services;

namespace Patterns.Devices;

/// <summary>
/// A MIDI control surface as a device link.
///
/// Everything above this is code the desk already had: the surface's messages are rendered as the
/// same text lines an Arduino sends, so the operator's trigger rows, the one action layer, the
/// journal and the arm fence all apply unchanged. What lives here is the three things that are
/// genuinely a control surface's own problem and had nothing to copy.
///
/// <list type="number">
/// <item>THE RATE. A fader sweep is hundreds of messages a second and sixteen encoders can move at
/// once. Presses go straight through because a GO button's whole value is that it is immediate;
/// axes go into <see cref="MidiCoalescer"/> and are read out fifty times a second, which turns a
/// sweep into about a dozen actions instead of several hundred.</item>
/// <item>THE ECHO. A lamp this desk lights is not an operator pressing anything, and a surface that
/// reports its own LEDs back — several do — would otherwise fire the action again, and again.
/// Every byte written is remembered for a moment and the same message coming back is dropped.</item>
/// <item>THE PORT. winmm has no hot-plug notification and no multi-client sharing: if Ableton or
/// the vendor's own utility holds the surface, this cannot open it. So the link retries quietly and
/// says in plain words what it is waiting for, rather than failing once at load and going silent.
/// </item>
/// </list>
///
/// THE CLOSE waits for nothing. The desk's own thread closes a link, and the tick may be seconds deep in the
/// driver at that moment: whichever of the two comes second under the gate, the close or the port the tick
/// opened, lets the port go, so a link that is closed never holds one however late its tick ends. The link that takes its place
/// waits outside the driver until then, a tick at a time (<see cref="MidiMachine.TryEnter"/>), and says that it does.
///
/// Windows only — NAudio.Midi is winmm underneath. Everywhere else this opens nothing and says so,
/// exactly as the NDI runtime and libVLC do, because a desk that pretends is worse than one that
/// cannot.
/// </summary>
public sealed class MidiSurfaceLink : IDeviceLink
{
    /// <summary>How long a byte the desk wrote is remembered, so the surface's echo of it is dropped.</summary>
    private const int EchoMs = 120;

    /// <summary>
    /// How long after a hand has touched a control the desk keeps its own writes off it. A motorised
    /// fader driven while somebody is holding it fights them — the motor pulls one way, the hand the
    /// other — and the same is true of an LED ring redrawn under a knob being turned. The write is
    /// not dropped, it is held: the moment the hand goes quiet the control lands on what the show
    /// actually is, rather than on wherever it was let go.
    /// </summary>
    private const int TouchMs = 500;

    /// <summary>How long a new port waits for the last one to finish closing before it is tried all the same.</summary>
    private const int ClosingMs = 2000;

    /// <summary>Between one try at the port and the next: a quiet retry, not a spin.</summary>
    private const int RetryMs = 2000;

    /// <summary>
    /// A driver that has kept a surface this long is said, on the surface's own line and once in the log: by the surface it was asked
    /// for, and by each one waiting for its turn. An ordinary wait is shorter, and leaves the words that stood as they were.
    /// </summary>
    private const int SlowOpenMs = 1000;

    private readonly string _wanted;
    private readonly MidiMachine? _machine;
    private readonly MidiCoalescer _axes = new();
    private readonly List<string> _drained = new();
    private readonly object _gate = new();
    private readonly Dictionary<int, long> _written = new();
    private readonly Dictionary<int, long> _touched = new();
    private readonly Dictionary<int, int> _held = new();
    private readonly ITimer _sampler;
    private readonly TimeProvider _time;
    private readonly long _began;

    private IMidiPort? _port;                                 // taken and put down under _gate, together with _disposed
    private volatile string _status = "opening…";
    private volatile bool _open;
    private volatile bool _disposed;

    public MidiSurfaceLink(string portName) : this(portName, MidiMachine.Here)
    {
    }

    /// <param name="machine">Where the port is opened: this machine's MIDI, a stand-in's, or null where there is none.</param>
    /// <param name="time">The clock the link ticks on and measures its waits by: the machine's unless a test hands in its own.</param>
    public MidiSurfaceLink(string portName, MidiMachine? machine, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _began = _time.GetTimestamp();
        _wanted = (portName ?? "").Trim();
        _machine = machine;
        _sampler = _time.CreateTimer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);   // nothing ticks before Start
    }

    private int _started;

    /// <summary>Starts the sample tick, once — it opens the port and reads the surface: a press the moment it opens reaches the handlers attached before.</summary>
    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) != 0) return;
        var sample = TimeSpan.FromMilliseconds(MidiCoalescer.SampleMs);
        _sampler.Change(sample, sample);
    }

    private long NowMs => (long)_time.GetElapsedTime(_began).TotalMilliseconds;

    public string Status => _status;

    public bool IsOpen => _open;

    public event Action<string>? LineReceived;

    /// <summary>How many axis readings the sampling saved the desk from running — the page shows it.</summary>
    public long Coalesced => _axes.Coalesced;

    /// <summary>
    /// A line out. A lamp instruction goes to the surface as bytes; anything else is the show's
    /// plain-text feedback, which a MIDI surface has no way to hear, so it is dropped rather than
    /// sprayed down the wire as note-ons nobody could diagnose.
    /// </summary>
    /// <summary>A note is sent and no more: a surface has no answer to a lamp.</summary>
    public Task<LinkDelivery> DeliverAsync(byte[] frame)
    {
        Write(Encoding.UTF8.GetString(frame));
        return Task.FromResult(LinkDelivery.SentOnly);
    }

    public void Write(string framedLine)
    {
        if (!MidiLines.TryLamp(framedLine, out var status, out var d1, out var d2)) return;

        // A continuous control with a hand on it is not written to. The value is kept and lands the
        // moment they let go, so the fader ends where the show is rather than where it was released.
        var kind = status & 0xF0;
        if (kind is 0xB0 or 0xE0)
        {
            var key = status | (d1 << 8);
            lock (_gate)
            {
                if (_touched.TryGetValue(key, out var last) && NowMs - last < TouchMs)
                {
                    _held[key] = d2;
                    return;
                }
            }
        }
        Send(status, d1, d2);
    }

    private void Send(int status, int d1, int d2)
    {
        var message = status | (d1 << 8) | (d2 << 16);
        IMidiPort? port;
        lock (_gate)
        {
            port = _port;
            if (!_open || port is not { HasLamps: true }) return;
            // Remembered so the surface's own echo of this lamp is not read as somebody pressing it.
            _written[message] = NowMs + EchoMs;
        }
        try
        {
            port.Send(message);
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_port, port)) return;     // closed under the write: its fault is the closing, not the surface's
                _status = "write failed: " + ex.Message;
                _open = false;                                 // the next tick lets the port go and opens it again
            }
            Log.Warn($"MIDI write to '{_wanted}' failed.", ex);
        }
    }

    /// <summary>
    /// The sample tick: the axes that moved, and — while nothing is open — one quiet attempt to
    /// open the port. Both here, because a surface somebody plugs in mid-rig should simply start
    /// working, and winmm will not tell anybody it arrived.
    /// </summary>
    private int _ticking;

    private void Tick()
    {
        if (_disposed) return;
        // A thread-pool timer fires again on schedule whether or not the last tick has returned —
        // and a tick that is opening a port or writing a warning can outlast the sample period.
        // Two ticks at once would share the drain list; the late one simply waits for the next.
        if (Interlocked.CompareExchange(ref _ticking, 1, 0) != 0)
        {
            SayUnanswered();
            return;
        }
        try
        {
            if (!_open) Reopen();
            _drained.Clear();
            _axes.Drain(_drained);
            foreach (var line in _drained)
            {
                if (_disposed) return;                         // closed meanwhile, or by the handler of the line before
                LineReceived?.Invoke(line);
            }
            LandHeld();
        }
        catch (Exception ex)
        {
            Log.Warn("MIDI tick failed.", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _ticking, 0);
        }
    }

    /// <summary>Writes the desk held back while a hand was on a control, now that it has gone quiet.</summary>
    private void LandHeld()
    {
        List<(int Key, int Value)>? due = null;
        lock (_gate)
        {
            if (_held.Count == 0) return;
            var now = NowMs;
            foreach (var (key, value) in _held)
            {
                if (_touched.TryGetValue(key, out var last) && now - last < TouchMs) continue;
                (due ??= new()).Add((key, value));
            }
            if (due is null) return;
            foreach (var (key, _) in due) _held.Remove(key);
        }
        foreach (var (key, value) in due) Send(key & 0xFF, (key >> 8) & 0x7F, value);
    }

    private long _nextTry;

    private long _closingSince = -1;

    private bool _asked;                                       // the driver has been asked once: from then on the status is what it last said, but for a slow driver

    private long _heldSince = -1;                              // when a try that was due was first kept out of the driver; the tick's own, as the three around it

    private bool _heldLogged;

    private volatile bool _slowLogged;                         // the last try was slow and the log has it: a driver that is always slow is one line, not one a try

    private long _inDriverSince = -1;                          // when the try now in the driver began; read and written under _gate, as the ticks that find it there are others

    private void Reopen()
    {
        if (_machine is null)
        {
            Say("MIDI surfaces are Windows only on this build.");
            return;
        }
        LetGo();                                               // a port whose write failed is this link's still: it goes before another is asked for
        var now = NowMs;
        if (now < _nextTry) return;
        if (!_machine.TryEnter(_wanted, out var heldFor))
        {
            SayWaiting("waiting for the MIDI driver — it has not finished opening " + (heldFor.Length > 0 ? $"'{heldFor}'" : "a surface"), now);
            return;                                            // asked again at the next tick: no worker waits in the driver behind another
        }
        try
        {
            Ask(_machine, now);
        }
        finally
        {
            _machine.Leave();
        }
    }

    /// <summary>One try at the port, made by the one link the machine let in.</summary>
    private void Ask(MidiMachine machine, long now)
    {
        var closing = machine.Closing;                         // read inside the door: a late port the last one in had to give up is counted by now
        if (!closing) _closingSince = -1;
        else
        {
            if (_closingSince < 0) _closingSince = now;
            if (now - _closingSince < ClosingMs)
            {
                SayWaiting("waiting for the MIDI driver — it has not finished closing the last port", now);
                return;                                        // asked again at the next tick; past this the port is tried all the same
            }
        }

        _asked = true;
        (_heldSince, _heldLogged) = (-1, false);
        lock (_gate) _inDriverSince = now;
        _axes.Forget();                                        // a fader may have been moved while it was away
        IMidiPort? port = null;
        string words;
        try
        {
            port = machine.Open(_wanted, OnMessage, out var why);
            words = port is null ? why
                : port.HasLamps ? $"open ({_wanted})"
                : $"open ({_wanted}) — control only, no lamps on this port";
        }
        catch (Exception ex)
        {
            // A port is single-client: another application holding the surface is the
            // commonest reason, and it is one the operator can actually do something about.
            // While a port of the desk's own is still closing, that is the likelier one.
            words = closing
                ? $"'{_wanted}' would not open — the MIDI driver has not finished closing the last port ({ex.Message}); retrying"
                : $"'{_wanted}' would not open — another application may be holding it ({ex.Message}); retrying";
        }
        var after = NowMs;
        if (port is not null) _closingSince = -1;              // whatever was closing is behind it: its own port, given up later, has the whole wait
        _nextTry = after + RetryMs;                            // counted from the end of the try: a slow driver is not asked back to back
        Land(port, words);
        var slow = after - now >= SlowOpenMs;
        if (slow && !_slowLogged) Log.Warn($"MIDI: looking for '{_wanted}' took {(after - now) / 1000.0:0.0} s in the driver — {words}.");
        _slowLogged = slow;
    }

    /// <summary>What a try at the port came to. A link closed while the driver was opening it keeps nothing: the port goes at once.</summary>
    private void Land(IMidiPort? port, string words)
    {
        lock (_gate)
        {
            _inDriverSince = -1;
            if (!_disposed)
            {
                _status = words;
                _port = port;
                _open = port is not null;
                return;
            }
        }
        if (port is not null) _machine?.Close(port);
    }

    /// <summary>
    /// What the link is waiting for. One that has not asked yet says it at once; one that has keeps what the driver last said of its
    /// surface through an ordinary wait, and no longer: by then those words may be of a cable that is back in.
    /// </summary>
    private void SayWaiting(string words, long now)
    {
        if (_heldSince < 0) _heldSince = now;
        var slow = now - _heldSince >= SlowOpenMs;
        if (!_asked || slow) Say(words);
        if (!slow || _heldLogged) return;
        _heldLogged = true;
        Log.Warn($"MIDI: '{_wanted}' is {words}.");
    }

    /// <summary>Said by the ticks that find this link's own try still in the driver: the one that made it cannot, and it may never be back.</summary>
    private void SayUnanswered()
    {
        var words = $"the MIDI driver has not answered for {(_wanted.Length > 0 ? $"'{_wanted}'" : "this surface")} — waiting for it";
        lock (_gate)
        {
            if (_disposed || _inDriverSince < 0 || NowMs - _inDriverSince < SlowOpenMs || _status == words) return;
            _status = words;
        }
        if (!_slowLogged) Log.Warn($"MIDI: {words}.");
    }

    private void Say(string words)
    {
        lock (_gate)
        {
            if (!_disposed) _status = words;
        }
    }

    /// <summary>The port this link holds, if it holds one, given up: taken from it once, whoever asks, and closed away from the caller.</summary>
    private void LetGo()
    {
        IMidiPort? port;
        lock (_gate)
        {
            port = _port;
            _port = null;
            _open = false;
        }
        if (port is not null) _machine?.Close(port);
    }

    private void OnMessage(int raw)
    {
        // The driver's own thread. Nothing here allocates, blocks or throws: work goes into a slot
        // and the sample tick takes it out.
        try
        {
            if (_disposed) return;
            var status = raw & 0xFF;
            if (status >= 0xF0) return;                        // clock, active sensing and sysex are not controls
            var d1 = (raw >> 8) & 0x7F;
            var d2 = (raw >> 16) & 0x7F;

            if (IsEcho(status | (d1 << 8) | (d2 << 16))) return;

            // A hand is on this control: remember it, so the desk's own writes stay off it.
            if ((status & 0xF0) is 0xB0 or 0xE0)
            {
                lock (_gate)
                {
                    _touched[status | (d1 << 8)] = NowMs;
                }
            }

            var line = _axes.Offer(MidiLines.Read(status, d1, d2));
            if (line is not null) LineReceived?.Invoke(line);
        }
        catch
        {
            // A fault inside somebody else's driver callback can take the driver down with it.
        }
    }

    private bool IsEcho(int message)
    {
        lock (_gate)
        {
            if (_written.Count == 0) return false;
            var now = NowMs;
            if (!_written.TryGetValue(message, out var until)) return false;
            if (until < now)
            {
                _written.Remove(message);
                return false;
            }
            _written.Remove(message);
            return true;
        }
    }

    /// <summary>Every MIDI input this machine has, for the page's picker. Empty off Windows.</summary>
    public static IReadOnlyList<string> Inputs()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<string>();
        try
        {
            return WinmmMachine.Inputs();
        }
        catch (Exception ex)
        {
            Log.Warn("Listing MIDI inputs failed.", ex);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Closes the link from any thread, as often as it is asked and from inside its own handlers too. Nothing is waited for: a tick
    /// in the driver finds the link closed when it comes back and lets go of what it opened (<see cref="Land"/>), and a tick that
    /// has not begun does nothing. A line already on its way to a handler may still arrive; no other is raised after it.
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _status = "closed";
        }
        _sampler.Dispose();
        LetGo();
    }
}
