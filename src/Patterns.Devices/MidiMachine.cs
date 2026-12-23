using System.Runtime.Versioning;
using NAudio.Midi;
using Patterns.Core.Services;

namespace Patterns.Devices;

/// <summary>One surface's port as the machine opened it: its input heard until it is disposed, and its lamps when it has an output.</summary>
public interface IMidiPort : IDisposable
{
    /// <summary>Whether the port has an output to light a lamp through.</summary>
    bool HasLamps { get; }

    /// <summary>One short message out; throws when the port no longer takes one.</summary>
    void Send(int message);
}

/// <summary>
/// A port's lamps and its close, from threads of their own: nothing is sent once the close has begun, and the close begins once the
/// lamp in the driver has left it. winmm looks at neither: a lamp for a handle that is closed, or given out again since, is handed to
/// it all the same. Whoever sends waits for no close, only for the lamp before its own.
/// </summary>
public sealed class LampGate
{
    private readonly object _gate = new();
    private bool _closed;

    /// <summary>The message to the driver, or nothing for a port that is closing.</summary>
    public void Send(int message, Action<int> driver)
    {
        lock (_gate)
        {
            if (!_closed) driver(message);
        }
    }

    /// <summary>True to the one caller that closes the port, once no lamp is in the driver; no other gets there.</summary>
    public bool Close()
    {
        lock (_gate)
        {
            var first = !_closed;
            _closed = true;
            return first;
        }
    }
}

/// <summary>
/// The machine's MIDI as a surface link asks for it: a port opened, and a port let go. Both calls belong to the driver, and either
/// can take seconds (the first call of a process may load the driver and start the machine's MIDI service), so neither is made on
/// the desk's thread: a link opens on its own tick, and <see cref="Close"/> hands the closing to a worker.
/// </summary>
public abstract class MidiMachine
{
    private int _closing;
    private string? _opening;                                 // the surface the driver is being asked for; null while nobody asks

    /// <summary>This machine's own MIDI: winmm on Windows, null anywhere else.</summary>
    public static MidiMachine? Here => OperatingSystem.IsWindows() ? WinmmMachine.Instance : null;

    /// <summary>
    /// A port let go is still closing. A port is single-client, so one opened before the last has closed would be refused, and the
    /// desk would blame another application for a port it holds itself.
    /// </summary>
    public bool Closing => Volatile.Read(ref _closing) > 0;

    /// <summary>
    /// The driver's one door for opening: true to the one that may go in, which leaves by <see cref="Leave"/>, and false at once to
    /// anybody else, with the surface it is held for in <paramref name="heldFor"/>. Each open in the driver holds a worker for as
    /// long as the driver takes, and an open asked for by a link closed since holds its port as well: with one at a time, a slow
    /// driver has one worker of the desk's however often a surface is switched, and no link is refused by the desk's own late port.
    /// </summary>
    public bool TryEnter(string wanted, out string heldFor)
    {
        var held = Interlocked.CompareExchange(ref _opening, wanted, null);
        heldFor = held ?? "";
        return held is null;
    }

    /// <summary>The driver has answered and its answer is dealt with: a port nobody wants any more is closing by now, so the next one in sees that.</summary>
    public void Leave() => Volatile.Write(ref _opening, null);

    /// <summary>
    /// Opens the surface called <paramref name="wanted"/>, every message it sends given to <paramref name="heard"/> on the driver's
    /// thread. Null, with the reason in words, when it is not plugged in; throws when it is and will not open.
    /// </summary>
    public abstract IMidiPort? Open(string wanted, Action<int> heard, out string why);

    /// <summary>Closes a port on a worker: the caller waits for nothing, however long the driver takes over it.</summary>
    public void Close(IMidiPort port)
    {
        Interlocked.Increment(ref _closing);
        _ = Task.Run(() =>
        {
            try
            {
                port.Dispose();
            }
            catch (Exception ex)
            {
                // A port that will not close is the driver's problem, not the show's.
                Log.Warn("A MIDI port did not close cleanly.", ex);
            }
            finally
            {
                Interlocked.Decrement(ref _closing);
            }
        });
    }
}

/// <summary>winmm, through NAudio.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WinmmMachine : MidiMachine
{
    public static readonly WinmmMachine Instance = new();

    public override IMidiPort? Open(string wanted, Action<int> heard, out string why)
    {
        why = "";
        var index = FindIn(wanted);
        if (index < 0)
        {
            why = MidiIn.NumberOfDevices == 0
                ? "no MIDI inputs on this machine — plug the surface in"
                : $"'{wanted}' is not plugged in — waiting";
            return null;
        }
        return new WinmmPort(index, FindOut(wanted), wanted, heard);
    }

    /// <summary>Every MIDI input this machine has, in its order.</summary>
    public static IReadOnlyList<string> Inputs()
    {
        var list = new List<string>();
        for (var i = 0; i < MidiIn.NumberOfDevices; i++)
        {
            var name = MidiIn.DeviceInfo(i).ProductName?.Trim() ?? "";
            if (name.Length > 0) list.Add(name);
        }
        return list;
    }

    private static int FindIn(string name)
    {
        for (var i = 0; i < MidiIn.NumberOfDevices; i++)
        {
            if (Matches(MidiIn.DeviceInfo(i).ProductName, name)) return i;
        }
        return -1;
    }

    private static int FindOut(string name)
    {
        for (var i = 0; i < MidiOut.NumberOfDevices; i++)
        {
            if (Matches(MidiOut.DeviceInfo(i).ProductName, name)) return i;
        }
        return -1;
    }

    /// <summary>
    /// Windows truncates a MIDI port's name to 31 characters and vendors are not shy with theirs,
    /// so a show file carrying the full name would never match the machine's truncated one. Either
    /// starting with the other counts, and an empty name takes whatever is there — which is what an
    /// operator with one surface plugged in expects.
    /// </summary>
    private static bool Matches(string? product, string wanted)
    {
        var have = (product ?? "").Trim();
        if (wanted.Length == 0) return have.Length > 0;
        return have.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)
            || wanted.StartsWith(have, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class WinmmPort : IMidiPort
    {
        private readonly MidiIn _in;
        private readonly MidiOut? _out;
        private readonly LampGate _lamps = new();

        /// <summary>Opens the input and starts it; an input that opens and will not start is closed before its fault is thrown on.</summary>
        public WinmmPort(int input, int output, string name, Action<int> heard)
        {
            _in = new MidiIn(input);
            try
            {
                _in.MessageReceived += (_, e) => heard(e.RawMessage);
                _in.ErrorReceived += (_, _) => { };           // a malformed byte is not a reason to stop
                _in.Start();
            }
            catch
            {
                _in.Dispose();
                throw;
            }
            if (output < 0) return;
            try
            {
                _out = new MidiOut(output);
            }
            catch (Exception ex)
            {
                // Control without lamps is still control, and saying so is better than refusing
                // to open the surface at all.
                Log.Warn($"MIDI output '{name}' would not open; the surface still controls.", ex);
            }
        }

        public bool HasLamps => _out is not null;

        public void Send(int message) => _lamps.Send(message, m => _out?.Send(m));

        /// <summary>Each step on its own: an input whose cable is out refuses the stop, and is closed all the same.</summary>
        public void Dispose()
        {
            if (!_lamps.Close()) return;
            try
            {
                _in.Stop();
            }
            catch (Exception ex)
            {
                Log.Warn("A MIDI input did not stop before it closed.", ex);
            }
            try
            {
                _in.Dispose();
            }
            finally
            {
                _out?.Dispose();
            }
        }
    }
}
