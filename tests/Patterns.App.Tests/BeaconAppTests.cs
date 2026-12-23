using Patterns.Devices;
using System.Net;
using System.Net.Sockets;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Patterns.App.Services;
using Patterns.Core.Model;
using Patterns.Core.Services;
using Xunit;

namespace Patterns.App.Tests;

/// <summary>The beacon end to end: this machine's heartbeat going out, a main machine heard, its own broadcast ignored, the supervisor's last word, the switch off.</summary>
public class BeaconAppTests
{
    private static int FreeUdpPort()
    {
        using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    private static void PumpUntil(Func<bool> condition, int timeoutMs = 8000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
            if (Environment.TickCount64 > deadline) throw new TimeoutException("the condition never held");
        }
    }

    /// <summary>The next beacon on a socket that satisfies the test, pumping the UI thread meanwhile (the sender's timer lives there).</summary>
    private static Beacon Receive(UdpClient socket, Func<Beacon, bool> wanted, int timeoutMs = 8000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            while (socket.Available > 0)
            {
                IPEndPoint? from = null;
                var packet = socket.Receive(ref from!);
                var beacon = Beacon.Parse(packet);
                if (beacon is not null && wanted(beacon)) return beacon;
            }
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        throw new TimeoutException("the beacon never came");
    }

    /// <summary>
    /// Round 78: a port held by another process (the desk this one replaces, through a handover) is asked for
    /// again — every failed bind counts, so the log carries the first and then one line a minute rather than a
    /// warning every five seconds — and the count goes when the port comes free.
    /// </summary>
    [AvaloniaFact]
    public void AHeldBeaconPortCountsItsFailedBindsAndForgetsThemWhenItBinds()
    {
        var b = TestApp.Boot();
        try
        {
            var services = b.Services;
            var cfg = b.Vm.State.Watchdog;
            var holder = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
            var held = ((IPEndPoint)holder.Client.LocalEndPoint!).Port;
            try
            {
                cfg.BeaconListenPort = held;
                cfg.BeaconListen = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(services.Beacon.BindFailed);
                Assert.False(services.Beacon.Listening);
                var first = services.Beacon.BindFailures;                 // one per publish that reached the beacon, and the poll may have asked once already
                Assert.True(first >= 1);

                // Asked again and again while the port is held: the count climbs, the flag stays.
                for (var i = 0; i < 13; i++) services.Beacon.Reconcile();
                Assert.Equal(first + 13, services.Beacon.BindFailures);
                Assert.True(services.Beacon.BindFailed);
            }
            finally
            {
                holder.Dispose();
            }

            // The port comes free: the next ask binds, and the count is forgotten.
            services.Beacon.Reconcile();
            Assert.True(services.Beacon.Listening);
            Assert.False(services.Beacon.BindFailed);
            Assert.Equal(0, services.Beacon.BindFailures);
        }
        finally
        {
            b.Dispose();
        }
    }

    [AvaloniaFact]
    public void TheBeaconGoesOutAndAMainMachineIsHeard()
    {
        using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var listenPort = FreeUdpPort();
        // A desk that accepts callers hears beacons from its start: on a port nobody talks to, never the shared one, where another desk may.
        var quietPort = FreeUdpPort();
        var b = TestApp.Boot("patterns-tests-beacon-", dir =>
        {
            var s = SettingsStore.Fresh();
            s.Watchdog.BeaconListenPort = quietPort;
            File.WriteAllText(Path.Combine(dir, "patterns.settings.json"), JsonUtil.Serialize(s));
        });
        try
        {
            var vm = b.Vm;
            var services = b.Services;
            var cfg = vm.State.Watchdog;
            cfg.BeaconHost = "127.0.0.1";
            cfg.BeaconPort = ((IPEndPoint)receiver.Client.LocalEndPoint!).Port;
            cfg.BeaconName = "MAIN-DESK";
            cfg.BeaconListenPort = listenPort;
            cfg.BeaconEnabled = true;
            cfg.BeaconListen = true;
            Dispatcher.UIThread.RunJobs(); // publish → the sender and the listener open
            Assert.True(services.Beacon.Sending);
            Assert.True(services.Beacon.Listening);
            Assert.Contains($"beacon to 127.0.0.1:{cfg.BeaconPort} as MAIN-DESK", services.Beacon.Status);
            Assert.Contains($"listening on port {listenPort}", services.Beacon.Status);
            Assert.StartsWith("Listening for the main machine", services.Beacon.WatchText);

            // The heartbeat arrives and says who and how.
            var beat = Receive(receiver, x => x.Machine == "MAIN-DESK");
            Assert.Equal(services.Beacon.Instance, beat.Instance);
            Assert.False(beat.Live);
            Assert.StartsWith("Up ", beat.Health);
            Assert.True(beat.Seq >= 1);
            Assert.Equal("", beat.Event);
            Assert.True(services.Beacon.Sent >= 1);

            // A main machine on the listen port is heard; this machine's own beacon (the same instance) is not.
            using var main = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var target = new IPEndPoint(IPAddress.Loopback, listenPort);
            main.Send(new Beacon { Machine = "MAIN-DESK", Instance = services.Beacon.Instance, Seq = 99, Utc = DateTime.UtcNow, Live = true }.ToBytes(), target);
            main.Send(new Beacon { Machine = "MAIN-PC", Instance = "abcd1234", Seq = 5, Utc = DateTime.UtcNow, Live = true, Program = "Walk-in", Armed = true, Standby = "01.020 Welcome" }.ToBytes(), target);
            PumpUntil(() => services.Beacon.LastBeacon is not null);
            Assert.Equal("MAIN-PC", services.Beacon.LastBeacon!.Machine);
            Assert.Equal(1, services.Beacon.Heard);
            Assert.StartsWith("Main machine MAIN-PC seen", services.Beacon.WatchText);
            Assert.Contains("live · Walk-in · armed · standby 01.020 Welcome", services.Beacon.WatchText);
            var router = new CommandRouter(services);
            Assert.Contains("\"beacon\":{\"sending\":true,\"listening\":true,\"main\":\"Main machine MAIN-PC seen", router.StateJson());
            Assert.Contains("Main machine MAIN-PC seen", services.Metrics.GatherFacts().BeaconWatch);

            // The supervisor's last word: its watchdog gave up.
            BeaconService.SendEvent(new WatchdogConfig { BeaconHost = "127.0.0.1", BeaconPort = listenPort, BeaconName = "MAIN-PC" }, "gave-up");
            PumpUntil(() => services.Beacon.LastBeacon?.Event == "gave-up");
            Assert.Contains("MAIN MACHINE MAIN-PC: its watchdog gave up", services.Beacon.WatchText);
            Assert.EndsWith("Take over?", services.Beacon.WatchText);

            // Off: nothing goes out, nothing is heard — once callers are not accepted either (a desk that accepts them keeps the beacon on).
            services.State.Twin.AcceptCallers = false;
            cfg.BeaconEnabled = false;
            cfg.BeaconListen = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Beacon off.", services.Beacon.Status);
            Assert.False(services.Beacon.Sending);
            Assert.False(services.Beacon.Listening);
            Assert.Equal("", services.Beacon.WatchText);
            Assert.Null(services.Beacon.LastBeacon);
        }
        finally
        {
            b.Dispose();
        }
    }
}
