using Patterns.Core.Media;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The page's screencast asked for against a browser that keeps Chromium's rule: one screencast a page, a second start
/// refused while the first runs, and a running one living on through a navigation.
/// </summary>
public class ScreencastStarterTests
{
    private static readonly IReadOnlyList<string> Ladder = ScreencastFrame.StartLadder(1280, 720, quality: 60, everyNthFrame: 2);

    /// <summary>Chromium's screencast as the DevTools show it. Each call waits at <see cref="Hold"/>, so a test can put a second ask between two of the first's calls.</summary>
    private sealed class Browser
    {
        public readonly List<string> Calls = new();
        public Func<string, bool> Refuses = _ => false;
        public Func<Task> Hold = () => Task.CompletedTask;
        public string Running = "";
        public int Refused;

        public async Task Call(string method, string json)
        {
            Calls.Add(method[5..] + (method == ScreencastStarter.StartMethod ? " " + json : ""));
            await Hold();
            if (method == ScreencastStarter.StopMethod)
            {
                Running = "";
                return;
            }
            if (Running.Length > 0 || Refuses(json))
            {
                Refused++;
                throw new ArgumentException(Running.Length > 0 ? "Screencast is already active" : "Value does not fall within the expected range.");
            }
            Running = json;
        }
    }

    [Fact]
    public async Task ASecondAskOnTheNextDocumentIsNeverRefusedByTheScreencastStillRunning()
    {
        var browser = new Browser();
        var starter = new ScreencastStarter();
        for (var document = 0; document < 4; document++)                                                // before the first page, then once for each page that arrives
        {
            var answer = await starter.AskAsync(browser.Call, () => Ladder, () => false);
            Assert.True(answer is { Started: true, Rung: 0, Folded: false, Refusal: null }, $"document {document}: {answer}");
            Assert.Equal(Ladder[0], browser.Running);
        }
        Assert.Equal(0, browser.Refused);
        await Assert.ThrowsAsync<ArgumentException>(() => browser.Call(ScreencastStarter.StartMethod, Ladder[2]));   // the browser's rule: even the barest ask, beside a running one
    }

    [Fact]
    public async Task AsksMadeWhileOneRunsAreMadeOnceAfterItWithTheLatestLadder()
    {
        var gate = new TaskCompletionSource();
        var browser = new Browser { Hold = () => gate.Task };
        var starter = new ScreencastStarter();
        var ladder = Ladder;
        var first = starter.AskAsync(browser.Call, () => ladder, () => false);
        Assert.True(starter.Asking);
        ladder = ScreencastFrame.StartLadder(1920, 1080);
        var second = await starter.AskAsync(browser.Call, () => ladder, () => false);
        var third = await starter.AskAsync(browser.Call, () => ladder, () => false);
        Assert.True(second is { Folded: true, Started: false } && third.Folded);
        gate.SetResult();
        var answer = await first;
        Assert.True(answer is { Started: true, Rung: 0, Folded: false });
        Assert.False(starter.Asking);
        Assert.Equal(ladder[0], browser.Running);                                                       // the latest plan is what runs
        Assert.Equal(0, browser.Refused);
        Assert.Equal(new[] { "stopScreencast", "startScreencast " + Ladder[0], "stopScreencast", "startScreencast " + ladder[0] }, browser.Calls);
    }

    [Fact]
    public async Task ARefusalClimbsDownTheLadderAndAFullOneSaysWhy()
    {
        var browser = new Browser { Refuses = json => json != Ladder[1] };
        var starter = new ScreencastStarter();
        Assert.True(await starter.AskAsync(browser.Call, () => Ladder, () => false) is { Started: true, Rung: 1 });
        browser.Refuses = _ => true;
        var none = await starter.AskAsync(browser.Call, () => Ladder, () => false);
        Assert.True(none is { Started: false, Rung: -1, Folded: false });
        Assert.IsType<ArgumentException>(none.Refusal);
        Assert.Equal("", browser.Running);
        Assert.False(starter.Asking);                                                                   // and the next ask is free to run
    }

    [Fact]
    public async Task APageThatIsGoneIsAskedNothingMoreAndAnAskAfterAFaultRuns()
    {
        var gone = false;
        var browser = new Browser();
        browser.Hold = () =>
        {
            gone = true;
            return Task.CompletedTask;
        };
        var starter = new ScreencastStarter();
        Assert.False((await starter.AskAsync(browser.Call, () => Ladder, () => gone)).Started);
        Assert.Equal(new[] { "stopScreencast" }, browser.Calls);
        browser.Hold = () => Task.CompletedTask;
        await Assert.ThrowsAsync<InvalidOperationException>(() => starter.AskAsync(browser.Call, () => throw new InvalidOperationException("the plan"), () => false));
        Assert.True((await starter.AskAsync(browser.Call, () => Ladder, () => false)).Started);
    }
}
