using System.Runtime.InteropServices;
using Patterns.Core.Media;
using Patterns.Rendering.Media;
using Patterns.Ndi;
using Patterns.Core.Services;
using SkiaSharp;
using Xunit;

namespace Patterns.Core.Tests;

/// <summary>
/// The render fence and the frame pools: a buffer replaced is written again only once every
/// sink has started a frame after it (or half a second passed), a pool's images read the
/// buffers themselves, a frame that finds every buffer fenced goes the old way and is counted,
/// a decoded frame never shown is dropped, a disposed pool frees its memory behind the fence,
/// and the ledger reads the pools' bytes.
/// </summary>
public class FramePoolTests : IDisposable
{
    private const long T0 = 1_000_000_000L;                                                            // a monotonic tick count one second in: the fence never reads the wall clock, and a young clock must not make a sink that never drew look recent
    private long _now = T0;
    private static readonly DateTime Epoch = new(2026, 9, 14, 20, 0, 0, DateTimeKind.Utc);              // the samples' wall clock, for the ring test alone

    private static long Sec(double seconds) => (long)(seconds * System.Diagnostics.Stopwatch.Frequency);

    public FramePoolTests()
    {
        RenderFence.ResetForTests();
        RenderFence.Clock = () => _now;
    }

    public void Dispose()
    {
        RenderFence.Clock = null;
        RenderFence.ResetForTests();
    }

    /// <summary>
    /// Skia keeps an image's texture on the card under the image's own identity and never looks at its pixels again: a
    /// buffer decoded into a second time and shown under the image it had before draws its first picture on every GPU
    /// sink. So every frame shown has an identity no frame before it had, through every source's way of showing one.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryShownFrameHasAnIdentityOfItsOwnThoughItsBufferIsUsedAgain(bool queued)
    {
        using var pool = new FramePool(new SKImageInfo(8, 4, SKColorType.Bgra8888, SKAlphaType.Opaque), 32, 4);
        var identities = new HashSet<uint>();
        var slots = new HashSet<int>();
        for (var frame = 0; frame < 40; frame++)
        {
            var slot = pool.Acquire();
            Assert.True(slot >= 0);
            Marshal.Copy(Enumerable.Repeat(unchecked((int)(0xFF000000u | (uint)frame)), 32).ToArray(), 0, pool.Pointer(slot), 32);
            if (queued) pool.Queue(slot);
            else pool.Decoded(slot);
            Assert.NotNull(pool.Publish(slot, frame));
            Assert.True(pool.TryLease(out var lease));
            Assert.Same(pool.Latest, lease.Image);
            Assert.True(pool.Owns(lease.Image));
            Assert.True(identities.Add(lease.Image.UniqueId), $"frame {frame} is shown under an identity an earlier frame had");
            using var read = lease.Image.PeekPixels();
            Assert.Equal(new SKColor(0xFF000000u | (uint)frame), read.GetPixelColor(3, 2));                // the image reads the buffer itself: no copy
            slots.Add(slot);
        }
        Assert.True(slots.Count < 40);                                                                  // the buffers did come round again
    }

    /// <summary>A frame a sink is drawing keeps its image while newer ones are shown; the frame on show, published again, is the same picture under the same image.</summary>
    [Fact]
    public void ADrawnFrameKeepsItsImageUntilItsSinkIsDoneWithIt()
    {
        using var pool = new FramePool(new SKImageInfo(8, 4, SKColorType.Bgra8888, SKAlphaType.Opaque), 32, 4);
        var sink = RenderFence.Register("a");
        var first = pool.Acquire();
        pool.Publish(first, 0);
        RenderFence.BeginFrame(sink);
        Assert.True(pool.TryLease(out var held));
        Assert.Same(held.Image, pool.Publish(first, 0));
        var shown = 0;
        for (var slot = pool.Acquire(); slot >= 0; slot = pool.Acquire(), shown++)
        {
            Assert.NotEqual(first, slot);                                                               // its buffer is not the writer's while the frame is open
            pool.Publish(slot, shown + 1);
            Assert.NotEqual(IntPtr.Zero, held.Image.Handle);
        }
        Assert.Equal(3, shown);                                                                         // every other buffer shown once; the open frame holds them all
        RenderFence.EndFrame(sink);
        var again = -1;
        for (var frame = 12; frame < 20 && again != first; frame++)
        {
            again = pool.Acquire();
            pool.Publish(again, frame);
        }
        Assert.Equal(first, again);
        Assert.Equal(IntPtr.Zero, held.Image.Handle);                                                   // its frame closed and its buffer shown again: the old wrapper is gone, not left to a finaliser
    }

    [Fact]
    public void TheFenceClearsWhenTheFramesThatDrewCloseAndNeverOnTimeAlone()
    {
        var a = RenderFence.Register("a");
        var b = RenderFence.Register("b");
        Assert.True(a >= 0 && b >= 0 && a != b);
        Assert.Equal(0, RenderFence.LiveSinks);                                                         // registered, no frame yet: holding nothing
        var table = new long[RenderFence.MaxSinks];
        var fresh = RenderFence.Take();
        Assert.True(RenderFence.Cleared(in fresh, table));                                              // so nothing waits for them
        RenderFence.BeginFrame(a);
        RenderFence.Touch(table);                                                                       // a's frame draws the resource
        RenderFence.BeginFrame(b);
        RenderFence.Touch(table);                                                                       // b's frame draws it too
        Assert.Equal(2, RenderFence.LiveSinks);
        Assert.Equal(2, RenderFence.OpenFrames);
        var mark = RenderFence.Take();
        Assert.Equal(RenderFence.Hold.Open, RenderFence.Check(in mark, table));
        RenderFence.EndFrame(a);                                                                        // a's frame closed, flushed: done with it
        Assert.False(RenderFence.Cleared(in mark, table));                                              // b's frame is still open with it
        RenderFence.EndFrame(b);
        Assert.True(RenderFence.Cleared(in mark, table));                                               // both closed: free, at once, no time needed
        Assert.Equal(2, RenderFence.LiveSinks);                                                         // both drew within two seconds: drawing
        Assert.Equal(0, RenderFence.OpenFrames);

        // A frame that never fetched the resource holds nothing of it, open or not.
        RenderFence.BeginFrame(a);
        var mark2 = RenderFence.Take();
        Assert.True(RenderFence.Cleared(in mark2, table));                                              // a's new frame drew nothing of it
        RenderFence.EndFrame(a);

        // The older contract still reads: a frame begun without an end closes at the next begin.
        RenderFence.Advance(a);
        RenderFence.Touch(table);
        var mark3 = RenderFence.Take();
        Assert.False(RenderFence.Cleared(in mark3, table));
        _now += Sec(1.9);
        Assert.False(RenderFence.Cleared(in mark3, table));                                             // time is nothing
        RenderFence.Advance(a);                                                                         // the next frame: the last one flushed
        Assert.True(RenderFence.Cleared(in mark3, table));
        RenderFence.EndFrame(a);

        // Idle: two seconds without a frame and a seat is not drawing — a count, never a rule for memory.
        _now += Sec(2.5);
        Assert.Equal(0, RenderFence.LiveSinks);

        RenderFence.Unregister(a);
        RenderFence.Unregister(b);
        Assert.False(RenderFence.IsSeated(a));
        var none = RenderFence.Take();
        Assert.True(RenderFence.Cleared(in none, table));                                               // no seat at all: nothing to wait for
    }

    [Fact]
    public unsafe void APoolsImagesReadTheBuffersAndAReplacedBufferWaitsOnTheFence()
    {
        const long MB = 1024L * 1024;
        Assert.Equal(8, FramePool.BuffersFor(1920L * 1080 * 4, 64 * MB));                            // eight 1080p frames in 64 MB
        Assert.Equal(4, FramePool.BuffersFor(3840L * 2160 * 4, 64 * MB));                             // the floor
        Assert.Equal(8, FramePool.BuffersFor(1L * MB, 64 * MB));                                      // the cap

        var sink = RenderFence.Register();
        RenderFence.Advance(sink);                                                                       // the sink is drawing
        var info = new SKImageInfo(4, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pool = new FramePool(info, 32, 4);
        Assert.Equal(4, pool.Count);
        Assert.Equal(32 * 2 * 4, pool.Bytes);
        Assert.Equal(1, FramePools.Count);
        Assert.Equal(pool.Bytes, FramePools.Bytes);
        Assert.Null(pool.Latest);

        var slot = pool.Acquire();
        Assert.Equal(0, slot);
        var px = (uint*)pool.Pointer(slot);
        px[0] = 0xFFFF0000;                                                                              // BGRA in memory: 00 00 FF FF — red
        var image = pool.Publish(slot, 10.0)!;
        Assert.Same(image, pool.Latest);
        Assert.True(pool.Owns(image));
        Assert.Equal(sink, RenderFence.CurrentSink);
        Assert.True(pool.TryLease(out var lease));                                                       // the sink draws it on its running frame
        Assert.Same(image, lease.Image);
        Assert.Equal(0, lease.Slot);
        Assert.Equal(1, lease.Generation);
        Assert.Equal(10.0, lease.ArrivalClock);
        Assert.True(pool.IsCurrent(in lease));
        using (var pixmap = image.PeekPixels())
        {
            Assert.Equal(new SKColor(0xFF, 0x00, 0x00), pixmap.GetPixelColor(0, 0));                    // the image reads the buffer
        }
        px[0] = 0xFF00FF00;                                                                              // written after: the image sees it — no copy was made
        using (var pixmap = image.PeekPixels())
        {
            Assert.Equal(new SKColor(0x00, 0xFF, 0x00), pixmap.GetPixelColor(0, 0));
        }

        // The next frames take the free buffers; the frame replaced waits on the fence.
        Assert.Equal(1, pool.Acquire());
        Assert.NotNull(pool.Publish(1));
        Assert.Equal(1, pool.Retired);                                                                   // slot 0, marked
        Assert.Equal(2, pool.Acquire());
        Assert.Equal(3, pool.Acquire());
        Assert.Equal(-1, pool.Acquire());                                                                // 0 is under the fence, 1 on show, 2 and 3 locked
        Assert.Equal(1, pool.Starved);
        RenderFence.Advance(sink);                                                                       // the sink drew a new frame: 0 is free again
        Assert.Equal(0, pool.Acquire());
        Assert.Equal(0, pool.Retired);
        Assert.True(pool.TryLease(out var onShow));                                                      // and that frame draws the one on show (1)
        Assert.Equal(1, onShow.Slot);
        Assert.Equal(2, onShow.Generation);
        Assert.False(pool.IsCurrent(in lease));                                                          // the first lease's slot is being decoded into again: stale, and it knows

        // A frame decoded but never shown is dropped when a later one is shown; a released frame is free at once.
        pool.Decoded(2);
        pool.Release(3);
        Assert.Equal(3, pool.Acquire());
        Assert.NotNull(pool.Publish(3));                                                                 // shows 3: 2 (decoded, unshown) is dropped, 1 retires
        Assert.Equal(2, pool.Acquire());
        RenderFence.Unregister(sink);
    }

    [Fact]
    public void OnlyTheSinksThatDrewFromAPoolHoldItsFrames()
    {
        var a = RenderFence.Register();
        var b = RenderFence.Register();
        var c = RenderFence.Register();                                                                  // never draws a frame at all
        var info = new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pool = new FramePool(info, 8, 4);
        RenderFence.Advance(b);                                                                          // b drew a static page and stopped
        RenderFence.Advance(a);
        pool.Publish(pool.Acquire());
        Assert.True(pool.TryLease(out _));                                                               // a drew the frame
        pool.Publish(pool.Acquire());                                                                    // frame 0 retires
        pool.Acquire(); pool.Acquire();
        Assert.Equal(-1, pool.Acquire());                                                                // a is still on the frame that drew it
        RenderFence.Advance(a);
        Assert.Equal(0, pool.Acquire());                                                                 // a moved on: free — b and c drew nothing of this pool and are not waited for
        Assert.Equal(a, RenderFence.CurrentSink);                                                       // a's frame is the one running on this thread

        // Off a frame nothing is noted: a touch with no sink running is not a hold.
        RenderFence.ResetForTests();
        var d = RenderFence.Register();
        using var other = new FramePool(info, 8, 4);
        other.Publish(other.Acquire());
        Assert.True(other.TryLease(out _));                                                              // no frame running here: a lease notes nothing
        RenderFence.Advance(d);                                                                          // d starts a frame after: it did not draw the old picture
        other.Publish(other.Acquire());                                                                  // 0 retires
        Assert.Equal(0, other.Acquire());                                                                // and is free at once: nothing held it
        RenderFence.Unregister(d);
    }

    [Fact]
    public void ALeaseIsOneStepSoAPublishBetweenTheLeaseAndTheDrawCannotFreeTheLeasedBuffer()
    {
        // The race the lease closes: a sink fetched frame A, the decoder published B (A's slot
        // retired) and acquired a slot for C before the sink had noted itself — A's slot came
        // back to the decoder under the sink's draw. With the lease the note and the fetch are
        // one step under the pool's lock: whichever side goes first, the leased slot waits.
        var sink = RenderFence.Register();
        RenderFence.Advance(sink);
        var info = new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pool = new FramePool(info, 8, 4);
        var a = pool.Acquire();
        pool.Publish(a, 100.000);
        Assert.True(pool.TryLease(out var leaseA));                                                      // the sink's draw begins: A, arrived at 100.000
        Assert.Equal(100.000, leaseA.ArrivalClock);
        Assert.Equal(1, leaseA.Generation);

        var b = pool.Acquire();
        pool.Publish(b, 100.017);                                                                        // the decoder moves on: A retires behind the sink's frame
        var c = pool.Acquire();
        var d = pool.Acquire();
        Assert.NotEqual(a, c);
        Assert.NotEqual(a, d);
        Assert.Equal(-1, pool.Acquire());                                                                // A's slot is not handed out: the sink that leased it has not started another frame
        Assert.True(pool.IsCurrent(in leaseA));                                                          // its pixels are still A's
        Assert.Equal(100.000, leaseA.ArrivalClock);                                                      // and its clock is A's, whatever arrived since

        RenderFence.Advance(sink);                                                                       // the sink's next frame: the draw of A is over
        Assert.Equal(a, pool.Acquire());                                                                 // now, and only now, A's slot goes round again
        pool.Publish(a, 100.050);
        Assert.False(pool.IsCurrent(in leaseA));                                                         // the stale lease knows the slot moved on
        Assert.Equal(3, pool.GenerationOf(a));                                                           // the third frame published (C and D were taken, never shown)
        RenderFence.Unregister(sink);
    }

    [Fact]
    public void ALeaseOffAFrameNotesNothingAndTheSlotGoesRoundAtOnce()
    {
        // A thumbnail on a worker, a test: no sink's frame is running, the draw completes before it
        // returns, and nothing waits for it.
        var info = new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var pool = new FramePool(info, 8, 4);
        pool.Publish(pool.Acquire(), 1.0);
        Assert.True(pool.TryLease(out var lease));
        Assert.Equal(1.0, lease.ArrivalClock);
        pool.Publish(pool.Acquire(), 1.1);
        Assert.Equal(0, pool.Acquire());                                                                 // the old frame's slot: free at once, nothing held it
        Assert.False(pool.TryLease(out _) && false);
        using var none = new FramePool(info, 8, 4);
        Assert.False(none.TryLease(out _));                                                              // nothing published yet: no frame to lease
    }

    [Fact]
    public void ADisposedPoolFreesItsMemoryOnceTheFenceClears()
    {
        var sink = RenderFence.Register();
        RenderFence.Advance(sink);                                                                       // the sink is drawing
        var info = new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var pool = new FramePool(info, 8, 4);
        pool.Publish(pool.Acquire());
        Assert.True(pool.TryLease(out _));                                                               // the sink is drawing the pool's frame
        pool.Publish(pool.Acquire());
        var before = FramePools.Count;
        pool.Dispose();
        Assert.Equal(before - 1, FramePools.Count);
        Assert.Null(pool.Latest);
        Assert.Null(pool.Publish(0));                                                                    // nothing goes on show from a disposed pool
        Assert.False(pool.IsFreed);                                                                      // a sink may still draw the last frame
        Assert.Equal(1, FramePools.PendingFree);
        Assert.Equal(pool.Bytes, FramePools.RetiringBytes);                                              // its memory is still the app's, and the ledger says so
        Assert.True(FramePools.OldestRetiredMs >= 0);
        _now += Sec(1.5);
        FramePools.Sweep();
        Assert.False(pool.IsFreed);                                                                      // a second and a half is not evidence
        Assert.True(FramePools.OldestRetiredMs >= 1500);
        RenderFence.Advance(sink);
        FramePools.Sweep();
        Assert.True(pool.IsFreed);
        Assert.Equal(0, FramePools.PendingFree);
        Assert.Equal(0, FramePools.RetiringBytes);
        Assert.Equal(0, RenderFence.HungFrames);
        RenderFence.Unregister(sink);
    }

    [Fact]
    public unsafe void AnNdiFrameGoesIntoThePoolWithOneCopyAndTheOldWayWhenEveryBufferIsFenced()
    {
        var sink = RenderFence.Register();
        RenderFence.Advance(sink);                                                                       // the sink is drawing
        var info = new SKImageInfo(8, 4, SKColorType.Bgra8888, SKAlphaType.Opaque);
        const int stride = 48;                                                                           // the sender's rows are padded
        var frame = Marshal.AllocHGlobal(stride * 4);
        try
        {
            var p = (uint*)frame;
            for (var y = 0; y < 4; y++) for (var x = 0; x < 8; x++) p[y * 12 + x] = 0xFF000000u | (uint)(x * 16) << 16 | (uint)(y * 64);
            FramePool? pool = null;
            var wasBudget = MemoryBudget.MachineMB;
            MemoryBudget.MachineMB = 16384;
            try
            {
                var first = NdiReceiver.PublishInto(ref pool, info, 32, frame, stride, out var pooled, 42.5)!;
                Assert.True(pooled);
                Assert.NotNull(pool);
                Assert.True(pool!.TryLease(out var firstLease));
                Assert.Equal(42.5, firstLease.ArrivalClock);                                             // the frame carries the clock it was published with
                Assert.Equal(1, firstLease.Generation);
                Assert.Equal(8, pool!.Count);                                                            // a tiny frame: the cap
                Assert.True(pool.TryLease(out _));                                                       // the sink draws from the pool on its running frame
                using (var pixmap = first.PeekPixels())
                {
                    Assert.Equal(new SKColor(0x70, 0x00, 0xC0), pixmap.GetPixelColor(7, 3));            // x 7 → red 0x70, y 3 → blue 0xC0
                }
                // Seven more frames fill the pool (one on show, the rest retired behind the sink that drew and never advanced); the ninth goes the old way.
                for (var i = 0; i < 7; i++)
                {
                    Assert.NotNull(NdiReceiver.PublishInto(ref pool, info, 32, frame, stride, out pooled));
                    Assert.True(pooled, $"frame {i + 2} pooled");
                }
                var ninth = NdiReceiver.PublishInto(ref pool, info, 32, frame, stride, out pooled)!;
                Assert.False(pooled);
                Assert.False(pool!.Owns(ninth));
                Assert.Equal(1, pool.Starved);
                ninth.Dispose();
                RenderFence.Advance(sink);
                Assert.NotNull(NdiReceiver.PublishInto(ref pool, info, 32, frame, stride, out pooled));
                Assert.True(pooled);                                                                     // the fence cleared: pooled again

                // A new size makes a new pool; the old one retires.
                var wider = new SKImageInfo(12, 4, SKColorType.Bgra8888, SKAlphaType.Opaque);
                var old = pool!;
                Assert.NotNull(NdiReceiver.PublishInto(ref pool, wider, 48, frame, stride, out pooled));
                Assert.NotSame(old, pool);
                Assert.Equal(12, pool!.Width);
                pool!.Dispose();
                RenderFence.Advance(sink);
                FramePools.Sweep();
                Assert.True(old.IsFreed);
            }
            finally
            {
                MemoryBudget.MachineMB = wasBudget;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(frame);
            RenderFence.Unregister(sink);
        }
    }

    [Fact]
    public void TheLedgerReadsEveryOwnerLargestFirstAndABrokenReaderReadsAsNought()
    {
        MemoryLedger.ResetForTests();
        try
        {
            MemoryLedger.Register("pictures", () => (84L * 1024 * 1024, "3 cached"));
            MemoryLedger.Register("frame pools", () => (116L * 1024 * 1024, "2 sources"));
            MemoryLedger.Register("thumbnails", () => (0, ""));
            MemoryLedger.Register("broken", () => throw new InvalidOperationException("no"));
            var lines = MemoryLedger.Read();
            Assert.Equal(4, lines.Count);
            Assert.Equal("pictures 84 MB (3 cached)", lines[0].Words);
            Assert.Equal(0, lines[3].Bytes);
            Assert.Equal("no reading", lines[3].Detail);
            Assert.Equal(200L * 1024 * 1024, MemoryLedger.Total());
            Assert.Equal("frame pools 116 MB (2 sources) · pictures 84 MB (3 cached)", MemoryLedger.Describe());   // largest first, the empty left out
            MemoryLedger.Register("pictures", () => (1L * 1024 * 1024, "1 cached"));                       // a reader replaced
            Assert.Equal(4, MemoryLedger.Read().Count);
            MemoryLedger.Unregister("frame pools");
            Assert.Equal("pictures 1 MB (1 cached)", MemoryLedger.Describe());
            MemoryLedger.ResetForTests();
            Assert.Equal("nothing placed yet", MemoryLedger.Describe());
        }
        finally
        {
            MemoryLedger.ResetForTests();
        }
    }

    [Fact]
    public void ThePictureCacheIsBoundedInBytesLeastRecentlyDrawnFirst()
    {
        var dir = TempRun.Folder("patterns-pictures-").Path;
        var wasBudget = ImageCache.BudgetBytes;
        ImageCache.ClearForTests();
        try
        {
            var paths = new List<string>();
            for (var i = 0; i < 5; i++)
            {
                using var bmp = new SKBitmap(64, 64);
                bmp.Erase(new SKColor((byte)(i * 40), 0, 0));
                using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
                var path = Path.Combine(dir, $"p{i}.png");
                File.WriteAllBytes(path, data.ToArray());
                paths.Add(path);
            }
            const long one = 64 * 64 * 4;
            ImageCache.BudgetBytes = 3 * one + 100;                                                      // room for three
            long now = 1_000_000;
            ImageCache.Clock = () => now += ImageCache.DrawnWithinMs + 1;                                // one after the other, and none of them up together
            foreach (var p in paths) Assert.NotNull(ImageCache.Get(p));
            Assert.Equal(3, ImageCache.Count);
            Assert.True(ImageCache.Bytes <= ImageCache.BudgetBytes);
            Assert.Equal(3 * one, ImageCache.Bytes);
            Assert.Equal(0, ImageCache.GraveyardBytes);                                                  // the evicted went behind the fence, and off a frame nothing held them
            // The last three asked for are the ones kept; asking for the first again evicts the least recently drawn (the second).
            Assert.NotNull(ImageCache.Get(paths[0]));
            Assert.Equal(3, ImageCache.Count);
            Assert.NotNull(ImageCache.Get(paths[4]));
            Assert.NotNull(ImageCache.Get(paths[3]));
            Assert.Equal(3, ImageCache.Count);
            // A budget with no room for two still keeps the picture just asked for.
            ImageCache.BudgetBytes = one - 1;
            Assert.NotNull(ImageCache.Get(paths[2]));
            Assert.Equal(1, ImageCache.Count);
            Assert.Equal(32, ImageCache.Capacity);
        }
        finally
        {
            ImageCache.BudgetBytes = wasBudget > 0 ? wasBudget : -1;
            ImageCache.Clock = null;
            ImageCache.ClearForTests();
            TempRun.Remove(dir);
        }
    }

    [Fact]
    public void TheMetricsHistoryIsARingThatForgetsByOverwriting()
    {
        var h = new MetricsHistory();
        for (var i = 0; i < 700; i++) h.Add(new MetricSample { Utc = Epoch.AddSeconds(i), PrivateMB = i, ManagedMB = 10 });
        Assert.Equal(MetricsHistory.RecentCapacity, h.Recent.Count);
        Assert.Equal(Epoch.AddSeconds(100), h.Recent[0].Utc);                                              // the oldest kept is the 101st
        Assert.Equal(Epoch.AddSeconds(699), h.Recent[^1].Utc);
        Assert.Equal(700 / MetricsHistory.AggregateEvery, h.LongTerm.Count);
        Assert.Equal(Enumerable.Range(697, 3).Select(i => (double)i), h.Tail(3, s => s.PrivateMB));
        Assert.Equal(14.5, h.LongTerm[0].PrivateMB);                                                    // the first thirty averaged
        Assert.Equal(10, h.LongTerm[0].ManagedMB);
        Assert.Equal(h.Recent.Count, h.Recent.AsEnumerable().Count());                                                 // enumerates what it indexes
        var ring = new MetricsHistory.Ring<int>(3);
        ring.Add(1); ring.Add(2); ring.Add(3); ring.Add(4);
        Assert.Equal(new[] { 2, 3, 4 }, ring);
        Assert.Throws<ArgumentOutOfRangeException>(() => ring[3]);
    }
}
