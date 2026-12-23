using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Patterns.Devices;
using Xunit;

namespace Patterns.Devices.Tests;

/// <summary>
/// A link closed as its loop begins ends that loop quietly: the closing is not a fault, and none is left on a task nobody awaits,
/// where the desk's health line would count it. Many closes, because the loop's first steps are what the close lands among.
/// </summary>
public sealed class LinkCloseTests
{
    private const int Closes = 3000;

    private static IDeviceLink Make(string kind, int port) => kind switch
    {
        "tcp" => new TcpDeviceLink("127.0.0.1", port),
        "udp" => new UdpDeviceLink("127.0.0.1", port),
        _ => new SerialDeviceLink(OperatingSystem.IsWindows() ? "COM250" : "/dev/patterns-no-such-port", 115200),
    };

    /// <summary>A faulted task nobody awaited says so as it is finalized.</summary>
    private static void Collect()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    [Theory]
    [InlineData("tcp")]
    [InlineData("udp")]
    [InlineData("serial")]
    public void ALinkClosedAsItsLoopBeginsLeavesNoFaultBehind(string kind)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(Closes);
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var faults = new ConcurrentQueue<string>();
        void Unobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            foreach (var ex in e.Exception.InnerExceptions) faults.Enqueue($"{ex.GetType().Name}: {ex.Message}");
            e.SetObserved();
        }
        Collect();                                                                                   // a fault an earlier test left is that test's, not a close's here
        TaskScheduler.UnobservedTaskException += Unobserved;
        try
        {
            for (var i = 0; i < Closes; i++)
            {
                var link = Make(kind, port);
                link.Start();
                Thread.SpinWait(i % 300 * 10);                                                       // the close lands before the loop begins, as it does, and after
                link.Dispose();
            }
            Thread.Sleep(200);                                                                       // the last loops end
            Collect();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Unobserved;
        }
        Assert.True(faults.IsEmpty, $"{faults.Count} of {Closes} closes left a fault: {string.Join(" | ", faults.Distinct().Take(3))}");
    }
}
