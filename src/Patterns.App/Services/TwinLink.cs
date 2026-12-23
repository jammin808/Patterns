using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Patterns.Core.Services;

namespace Patterns.App.Services;

/// <summary>
/// One end of a twin link: its socket, its lines written one at a time, and how it ends. A link that ends on purpose says
/// BYE, and that is its last line: the sending side is closed behind it, what the peer still sends is read and thrown away
/// until the peer closes, and only then does the socket close — a socket closed over unread bytes resets, and a reset may
/// throw the goodbye away before the peer reads it. Whatever else ends the link meanwhile (its reader, a write that found
/// it closing) leaves it to the goodbye, so nothing closes the link under a BYE. A link that ends without one is a peer
/// that died, and its silence is counted: what a takeover starts from.
/// </summary>
public sealed class TwinLink : IDisposable
{
    /// <summary>The most a link that takes nothing right now is given to take its BYE: a peer that reads nothing would hold the write for ever.</summary>
    public static readonly TimeSpan ByeWithin = TimeSpan.FromMilliseconds(500);

    /// <summary>The most a link that said BYE waits for its peer to close before it closes itself.</summary>
    public static readonly TimeSpan PeerClosesWithin = TimeSpan.FromSeconds(2);

    private readonly TcpClient _client;
    private readonly Socket _socket;
    private readonly object _writeGate = new();
    private readonly TaskCompletionSource<bool> _told = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _leaving;

    public TwinLink(TcpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
        _socket = client.Client;
        Stream = client.GetStream();
    }

    /// <summary>The socket's stream, for the link's one reader.</summary>
    public NetworkStream Stream { get; }

    /// <summary>One line out, after any line being written; false when the link is down or has said goodbye.</summary>
    public bool TryWrite(string line)
    {
        try
        {
            lock (_writeGate)
            {
                if (Volatile.Read(ref _leaving) != 0) return false;                     // BYE is the last line: a beat or a section that waited here goes nowhere
                Stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The link ended on purpose, once. The caller never waits: BYE is written here when the socket takes it at once, and
    /// by a worker within <see cref="ByeWithin"/> when a line is still going out or the peer reads nothing. The task says
    /// whether the socket took it — never that the peer read it; false for a link already down.
    /// </summary>
    public Task<bool> Goodbye(string peer)
    {
        if (Interlocked.Exchange(ref _leaving, 1) != 0) return _told.Task;
        if (ByeNow() is { } said) _ = Task.Run(() => Finish(said), CancellationToken.None);
        else _ = Task.Run(() => Finish(ByeWhenItCan(peer)), CancellationToken.None);
        return _told.Task;
    }

    /// <summary>
    /// The wait of a desk that is closing, whose process ends the workers: until each goodbye was taken or given up on —
    /// at once unless a link takes nothing, and bounded then. No goodbye needs the thread that waits here.
    /// </summary>
    public static void AwaitGoodbyes(IReadOnlyCollection<Task<bool>> goodbyes)
    {
        ArgumentNullException.ThrowIfNull(goodbyes);
        if (goodbyes.All(g => g.IsCompleted)) return;
#pragma warning disable VSTHRD002 // the close's bounded wait: the goodbyes end on workers, each within ByeWithin
        if (!Task.WhenAll(goodbyes).Wait(ByeWithin + ByeWithin)) Log.Warn("Twin: closed with a goodbye still waiting for its link.");
#pragma warning restore VSTHRD002
    }

    /// <summary>BYE on the caller's thread: said, or false for a link that is down; null when it would have to wait.</summary>
    private bool? ByeNow()
    {
        if (!Monitor.TryEnter(_writeGate)) return null;
        try
        {
            return _socket.Poll(0, SelectMode.SelectWrite) ? Bye(ByeWithin) : null;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return false;                                                               // down already
        }
        finally
        {
            Monitor.Exit(_writeGate);
        }
    }

    /// <summary>BYE on a worker: after the line being written, within the bound for both.</summary>
    private bool ByeWhenItCan(string peer)
    {
        var started = Stopwatch.GetTimestamp();
        var said = false;
        if (Monitor.TryEnter(_writeGate, ByeWithin))
        {
            try
            {
                said = Bye(ByeWithin - Stopwatch.GetElapsedTime(started));
            }
            finally
            {
                Monitor.Exit(_writeGate);
            }
        }
        if (!said) Log.Warn($"Twin: {peer} was not told goodbye — its link took nothing for {ByeWithin.TotalMilliseconds:0} ms; it counts this desk's silence.");
        return said;
    }

    /// <summary>The last line and the end of this side's sending, under the write gate.</summary>
    private bool Bye(TimeSpan within)
    {
        try
        {
            Stream.WriteTimeout = Math.Max(1, (int)within.TotalMilliseconds);
            Stream.Write(Encoding.UTF8.GetBytes(TwinMessage.Format(TwinWord.Bye) + "\n"));
            _socket.Shutdown(SocketShutdown.Send);
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>After the goodbye: the caller told, the peer's own end awaited, the socket closed. A BYE nobody took closes at once, and a write stuck on the link ends with it.</summary>
    private async Task Finish(bool said)
    {
        _told.TrySetResult(said);
        if (said) await PeerCloses().ConfigureAwait(false);
        Close();
    }

    private async Task PeerCloses()
    {
        using var limit = new CancellationTokenSource(PeerClosesWithin);
        var thrownAway = new byte[4096];
        try
        {
            while (true)
            {
                if (await _socket.ReceiveAsync(thrownAway, SocketFlags.None, limit.Token).ConfigureAwait(false) == 0) return;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // the peer's close came as a reset, or not at all: the socket closes either way
        }
    }

    /// <summary>The link closed now — unless it is saying goodbye, which closes it when it is done. Any number of times, from any thread.</summary>
    public void Dispose()
    {
        if (Volatile.Read(ref _leaving) == 0) Close();
    }

    private void Close()
    {
        try { _client.Dispose(); } catch { /* already down */ }
    }
}
