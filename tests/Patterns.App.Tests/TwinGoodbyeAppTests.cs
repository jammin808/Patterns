using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;
using static Patterns.App.Tests.TwinAppTests;

namespace Patterns.App.Tests;

/// <summary>
/// How a twin link ends on purpose. The order is held where it is decided: a stop is held at
/// <see cref="TwinService.ReadersCancelled"/>, once the desk's readers were cancelled, until the peer has read all it will
/// or the reader is gone — so an order that says goodbye after them has no one left to tell, whatever the machine's load.
/// </summary>
public class TwinGoodbyeAppTests
{
    private const string Key = "hunter2";

    /// <summary>Every line the peer can read up to BYE, blocking: "BYE" last when it came, "closed" or "nothing" when the link ended or stayed silent instead.</summary>
    private static List<string> LinesToBye(TcpClient client, StreamReader reader, int timeoutMs = 10000)
    {
        client.ReceiveTimeout = timeoutMs;
        var words = new List<string>();
        try
        {
            while (true)
            {
                var line = reader.ReadLine();
                if (line is null) { words.Add("closed"); return words; }
                words.Add(line.Split(' ')[0]);
                if (words[^1] == "BYE") return words;
            }
        }
        catch (IOException)
        {
            words.Add("nothing");
            return words;
        }
    }

    /// <summary>The peer goes on writing after the goodbye, as a desk that has not read it yet does: every line is taken, the link's end is an end and never a reset.</summary>
    private static void TheGoodbyeOutlivesWhatThePeerStillSends(TcpClient client, StreamReader reader)
    {
        for (var i = 0; i < 20; i++)
        {
            Write(client.GetStream(), TwinMessage.Format(TwinWord.Beat, "1"));
            Thread.Sleep(5);
        }
        Assert.Null(reader.ReadLine());                                              // BYE was the last line, and the end after it is a clean one
    }

    private static TcpClient Dial(int port)
    {
        var client = new TcpClient();
        TestApp.Pump(client.ConnectAsync(IPAddress.Loopback, port).ContinueWith(_ => true));
        return client;
    }

    private static int BecomeMain(TestApp.Booted b)
    {
        var port = FreePort();
        b.Vm.State.Twin.Port = port;
        b.Vm.State.Twin.Key = Key;
        b.Vm.State.Twin.Role = TwinRole.Main;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(TwinPhase.Listening, b.Services.Twin.Phase);
        return port;
    }

    [AvaloniaFact]
    public void AMainTellsItsStandbyGoodbyeBeforeTheLinkCloses()
    {
        var b = TestApp.Boot();
        try
        {
            var twin = b.Services.Twin;
            using var client = Dial(BecomeMain(b));
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8, false, 1 << 16, leaveOpen: true);
            Assert.True(Join(client.GetStream(), reader, new TwinJoin("Backup desk", "BACKUP-PC", "abcd1234", Key), Key));
            PumpUntil(() => twin.StandbyNames.Count == 1);

            List<string>? atTheCancel = null;
            twin.ReadersCancelled = () => atTheCancel ??= LinesToBye(client, reader);
            b.Vm.State.Twin.Role = TwinRole.Off;
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(atTheCancel);
            Assert.Equal("BYE", atTheCancel[^1]);
            Assert.Equal(TwinPhase.Off, twin.Phase);
            TheGoodbyeOutlivesWhatThePeerStillSends(client, reader);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void AStandbyThatLeavesTellsItsMainGoodbyeBeforeTheLinkCloses()
    {
        var b = TestApp.Boot();
        using var main = new TcpListener(IPAddress.Loopback, 0);
        main.Start();
        try
        {
            var twin = b.Services.Twin;
            b.Vm.State.Twin.Port = ((IPEndPoint)main.LocalEndpoint).Port;
            b.Vm.State.Twin.MainHost = "127.0.0.1";
            b.Vm.State.Twin.Key = Key;
            b.Vm.State.Twin.Role = TwinRole.Standby;
            Dispatcher.UIThread.RunJobs();
            var (peer, reader, _) = AcceptJoin(main);
            using (peer)
            using (reader)
            {
                Write(peer.GetStream(), TwinMessage.Format(TwinWord.Welcome, new TwinWelcome("MAIN-DESK", "MAIN-PC", "ef01", 0, 0, "", "Gala").ToJson()));
                Write(peer.GetStream(), TwinMessage.Format(TwinWord.Show, TwinSync.ShowJson(new ShowState { Name = "Gala" })));
                PumpUntil(() => twin.Phase == TwinPhase.InStep);

                List<string>? atTheCancel = null;
                twin.ReadersCancelled = () => atTheCancel ??= LinesToBye(peer, reader);
                b.Vm.State.Twin.Role = TwinRole.Off;
                Dispatcher.UIThread.RunJobs();

                Assert.NotNull(atTheCancel);
                Assert.Equal("BYE", atTheCancel[^1]);
                Assert.Equal(TwinPhase.Off, twin.Phase);
                Assert.Equal("", b.Services.OutputsHeldBy);
                TheGoodbyeOutlivesWhatThePeerStillSends(peer, reader);
            }
        }
        finally
        {
            main.Stop();
            b.Dispose();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]                                                              // the main's role changed
    [InlineData(true)]                                                               // the main's desk closed
    public void AStandbyWhoseMainStopsReadsAGoodbyeAndCountsNoSilence(bool closes)
    {
        var a = TestApp.Boot("patterns-tests-main-");
        TestApp.Booted? b = null;
        try
        {
            var main = a.Services.Twin;
            var port = BecomeMain(a);
            b = TestApp.Boot("patterns-tests-standby-");
            var standby = b.Services.Twin;
            b.Vm.State.Twin.Port = port;
            b.Vm.State.Twin.MainHost = "127.0.0.1";
            b.Vm.State.Twin.Key = Key;
            b.Vm.State.Twin.Role = TwinRole.Standby;
            Dispatcher.UIThread.RunJobs();
            PumpUntil(() => standby.Phase == TwinPhase.InStep && main.StandbyNames.Count == 1);

            // The stop is held until the main's reader has let its standby go: an order that says goodbye after it finds no one to tell.
            main.ReadersCancelled = () => SpinWait.SpinUntil(() => main.StandbyNames.Count == 0, 10000);
            if (closes) a.Dispose();
            else
            {
                a.Vm.State.Twin.Role = TwinRole.Off;
                Dispatcher.UIThread.RunJobs();
            }
            PumpUntil(() => standby.Phase != TwinPhase.InStep);
            Assert.Equal(TwinPhase.Connecting, standby.Phase);                       // told: it dials again, and has no silence to count
            Assert.Equal("TWIN standby · dialling", standby.GlanceWords);
        }
        finally
        {
            b?.Dispose();
            if (!closes || b is null) a.Dispose();
        }
    }

    [AvaloniaFact]
    public void AStandbyWhoseJoinFinishesAsTheRoleEndsIsToldGoodbyeToo()
    {
        var b = TestApp.Boot();
        try
        {
            var twin = b.Services.Twin;
            using var client = Dial(BecomeMain(b));
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8, false, 1 << 16, leaveOpen: true);
            using var proved = new ManualResetEventSlim();
            twin.SameMachineOf = (_, _) => { proved.Set(); return true; };           // read once the key is proved, before the welcome is asked of this thread
            Assert.True(Join(client.GetStream(), reader, new TwinJoin("Backup desk", "BACKUP-PC", "abcd1234", Key), Key));
            Assert.True(proved.Wait(10000));

            // This thread has not run the welcome yet, so the peer is on no list when the role ends.
            Assert.Empty(twin.StandbyNames);
            b.Vm.State.Twin.Role = TwinRole.Off;
            twin.Reconcile();
            Assert.Equal(TwinPhase.Off, twin.Phase);

            var words = Task.Run(() => LinesToBye(client, reader));
            PumpUntil(() => words.IsCompleted, 15000);
            Assert.Contains("SHOW", words.Result);
            Assert.Equal("BYE", words.Result[^1]);
        }
        finally
        {
            b.Dispose();
        }
    }

    /// <summary>A link and its peer over loopback, with small buffers so a peer that reads nothing stops the writer soon.</summary>
    private static (TwinLink Link, TcpClient Peer) Pair()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var peer = new TcpClient { ReceiveBufferSize = 8192 };
        peer.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var client = listener.AcceptTcpClient();
        client.SendBufferSize = 8192;
        return (new TwinLink(client), peer);
    }

    [Fact]
    public async Task NothingIsWrittenAfterAGoodbyeWhoeverElseEndsTheLink()
    {
        var (link, peer) = Pair();
        using (peer)
        {
            using var go = new ManualResetEventSlim();
            var writers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                go.Wait();
                while (link.TryWrite("BEAT 1")) { /* a beat, a section, a live word: until the link refuses it */ }
                link.Dispose();                                                      // what a writer whose line failed does
            })).ToArray();
            using var reader = new StreamReader(peer.GetStream(), Encoding.UTF8, false, 1 << 16, leaveOpen: true);
            var words = Task.Run(() =>
            {
                var read = new List<string>();
                while (reader.ReadLine() is { } line) read.Add(line);
                return read;
            });
            go.Set();
            Assert.True(link.TryWrite("BEAT 2"));
            var told = link.Goodbye("the peer");
            Assert.Same(told, link.Goodbye("the peer"));                             // one goodbye, however many ask
            Assert.True(await told.WaitAsync(TimeSpan.FromSeconds(10)));
            await Task.WhenAll(writers).WaitAsync(TimeSpan.FromSeconds(10));
            var all = await words.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("BYE", all[^1]);
            Assert.Single(all, l => l == "BYE");
            Assert.False(link.TryWrite("BEAT 3"));
        }
        link.Dispose();
    }

    [Fact]
    public async Task AGoodbyeToAPeerThatReadsNothingHoldsNobodyAndFreesTheWriteStuckOnIt()
    {
        var (link, peer) = Pair();
        using (peer)
        {
            // A write no peer reads: it holds the link's write gate until the link closes.
            var stuck = Task.Factory.StartNew(() => link.TryWrite(new string('x', 32 * 1024 * 1024)), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            while (peer.Available == 0) await Task.Delay(5);
            await Task.Delay(100);
            Assert.False(stuck.IsCompleted);

            var asked = Task.Factory.StartNew(() => link.Goodbye("the peer"), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var told = await asked.WaitAsync(TimeSpan.FromSeconds(10));              // the asker is let go whatever the link does
            await Task.Run(() => TwinLink.AwaitGoodbyes([told])).WaitAsync(TimeSpan.FromSeconds(10));   // and so is a desk that closes
            Assert.False(await told);                                                // an attempt is not a goodbye
            Assert.False(await stuck.WaitAsync(TimeSpan.FromSeconds(10)));
        }
    }

    [Fact]
    public async Task AGoodbyeOnALinkAlreadyDownSaysItWasNotTold()
    {
        var (link, peer) = Pair();
        peer.Dispose();
        link.Dispose();
        link.Dispose();
        Assert.False(await link.Goodbye("the peer").WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(link.TryWrite("BEAT 1"));
        link.Dispose();
    }
}
