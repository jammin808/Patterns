using Patterns.Rendering.Media;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// Round 69: the picture cache's idle clock — a picture no sink fetched for longer than the grace goes,
/// one the show names stays, one drawn within the window stays whatever the grace, and the snapshot
/// reads every picture's age for the ledger.
/// </summary>
public class ImageCacheResidencyTests : IDisposable
{
    public ImageCacheResidencyTests()
    {
        RenderFence.ResetForTests();
        ImageCache.ClearForTests();
    }

    public void Dispose()
    {
        ImageCache.ClearForTests();
        RenderFence.ResetForTests();
    }

    private static string Picture(string dir, string name, byte shade, int width = 32, int height = 32)
    {
        using var bmp = new SKBitmap(width, height);
        bmp.Erase(new SKColor(shade, 0, 0));
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public void AnIdlePictureGoesWhenItsGraceIsUpANamedOrDrawnOneStays()
    {
        var dir = TempRun.Folder("residency-").Path;
        long now = 1_000_000;
        ImageCache.Clock = () => now;
        try
        {
            var idle = Picture(dir, "idle.png", 10);
            var named = Picture(dir, "named.png", 20);
            var drawn = Picture(dir, "drawn.png", 30);
            Assert.NotNull(ImageCache.Get(idle));
            Assert.NotNull(ImageCache.Get(named));
            now += 100_000;                                                    // a hundred seconds on, a sink fetches the third
            Assert.NotNull(ImageCache.Get(drawn));
            var swept = ImageCache.IdleSwept;

            // Every picture's age reads from the clock.
            var snapshot = ImageCache.Snapshot(now + 500);
            Assert.Equal(3, snapshot.Count);
            Assert.Equal(100_500, snapshot.Single(s => s.Path == idle).IdleMs);
            Assert.Equal(500, snapshot.Single(s => s.Path == drawn).IdleMs);
            Assert.All(snapshot, s => Assert.True(s.Bytes > 0));

            // Within the grace nothing goes.
            Assert.Equal(0, ImageCache.SweepIdle(200_000, keep: p => p == named, nowTicks: now + 500));
            Assert.Equal(3, ImageCache.Count);

            // Past it: the idle picture goes, the named one is kept by the show, the one a sink just fetched stays.
            Assert.Equal(1, ImageCache.SweepIdle(60_000, keep: p => p == named, nowTicks: now + 500));
            Assert.Equal(2, ImageCache.Count);
            Assert.Contains(ImageCache.Snapshot(), s => s.Path == named);
            Assert.Contains(ImageCache.Snapshot(), s => s.Path == drawn);
            Assert.DoesNotContain(ImageCache.Snapshot(), s => s.Path == idle);
            Assert.Equal(swept + 1, ImageCache.IdleSwept);

            // A grace of nought never takes a picture drawn within the window — the floor under critical pressure — nor one the show names.
            Assert.Equal(0, ImageCache.SweepIdle(0, keep: p => p == named, nowTicks: now + 1_000));
            Assert.Equal(2, ImageCache.Count);
            // Past the window with no grace and nothing named, everything goes at once.
            Assert.Equal(2, ImageCache.SweepIdle(0, keep: null, nowTicks: now + ImageCache.DrawnWithinMs + 1));
            Assert.Equal(0, ImageCache.Count);
        }
        finally
        {
            ImageCache.Clock = null;
            TempRun.Remove(dir);
        }
    }

    /// <summary>
    /// The air's title and the preview's are drawn in turns while EDIT SAFE is open. Where the two are more than the budget neither puts the other out, for each would be opened
    /// again on every frame, under the lock every output reads through; once one of them is drawn no more the cache is back at its budget, whatever the show names.
    /// </summary>
    [Fact]
    public void TwoPicturesThatAreUpTogetherAreEachOpenedOnce()
    {
        var dir = TempRun.Folder("residency-").Path;
        long now = 1_000_000;
        var budget = ImageCache.BudgetBytes;
        ImageCache.Clock = () => now;
        try
        {
            var (air, preview, idle) = (Picture(dir, "air.png", 10), Picture(dir, "preview.png", 20), Picture(dir, "idle.png", 30));
            const long one = 32 * 32 * 4;
            ImageCache.BudgetBytes = one + 100;
            Assert.NotNull(ImageCache.Get(idle));
            now += ImageCache.DrawnWithinMs + 1;
            var opened = new HashSet<long>();
            for (var frame = 0; frame < 100; frame++, now += 40)
            {
                foreach (var path in new[] { air, preview })
                {
                    Assert.NotNull(ImageCache.Get(path));
                    opened.UnionWith(ImageCache.HeldIds());
                }
                if (frame % 25 == 24) ImageCache.SweepIdle(60_000, keep: null, nowTicks: now);
            }
            Assert.Equal(2, opened.Count);                                     // the idle one made room at once
            Assert.Equal(2 * one, ImageCache.Bytes);
            Assert.Equal(0, ImageCache.TrimTo(0));                             // short memory is not mended by a picture that is back on the next frame

            for (var frame = 0; frame < 50; frame++, now += 40) Assert.NotNull(ImageCache.Get(air));
            Assert.Equal(1, ImageCache.SweepIdle(60_000, keep: _ => true, nowTicks: now));
            Assert.Equal([air], ImageCache.PathsNotIn(null));
        }
        finally
        {
            ImageCache.BudgetBytes = budget;
            ImageCache.Clock = null;
            TempRun.Remove(dir);
        }
    }

    /// <summary>However many are drawn at once, twice the budget and a 4K picture is the most that is kept, and twice the count.</summary>
    [Fact]
    public void WhatIsUpTogetherHasACeiling()
    {
        var dir = TempRun.Folder("residency-").Path;
        var budget = ImageCache.BudgetBytes;
        ImageCache.Clock = () => 1_000_000;
        try
        {
            for (var i = 0; i < 70; i++) Assert.NotNull(ImageCache.Get(Picture(dir, $"small{i}.png", (byte)i)));
            Assert.Equal(64, ImageCache.Count);
            ImageCache.ClearForTests();

            const long one = 4096L * 2200 * 4;
            ImageCache.BudgetBytes = one;
            for (var i = 0; i < 4; i++) Assert.NotNull(ImageCache.Get(Picture(dir, $"large{i}.png", (byte)(i * 20), 4096, 2200)));
            Assert.Equal(2 * one, ImageCache.Bytes);
            Assert.Contains(ImageCache.PathsNotIn(null), path => path.EndsWith("large3.png", StringComparison.Ordinal));
        }
        finally
        {
            ImageCache.BudgetBytes = budget;
            ImageCache.Clock = null;
            TempRun.Remove(dir);
        }
    }
}
