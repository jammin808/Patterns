namespace Patterns.Core.LowerThirds.Export;

/// <summary>
/// The frames of one run of a design: how many there are, the instant each is drawn at, and which open the hold and the way
/// out. The count is made in whole numbers, for a count made in fractions of a second is one out at some lengths and rates.
/// The phase of a frame is always the answer of <see cref="LowerThirdClock"/> at the frame's own instant, for that is what
/// draws it.
/// </summary>
public sealed class FrameClock
{
    private readonly LowerThirdDesign _design;

    public ExportRate Rate { get; }

    /// <summary>The hold of this run in milliseconds; 0 is a design that stays until hidden, which has no last frame.</summary>
    public int HoldMs { get; }

    /// <summary>In, hold and out together; null when nothing ends the hold.</summary>
    public long? TotalMs { get; }

    /// <summary>How many frames there are: 0 to one less than this. The instant at which the title is gone is not one of them.</summary>
    public long Count { get; }

    /// <summary>The first frame drawn in the hold; null when no frame falls in it.</summary>
    public long? FirstHold { get; }

    /// <summary>The first frame drawn on the way out; null when no frame falls in it.</summary>
    public long? FirstOut { get; }

    public FrameClock(LowerThirdDesign design, int holdMs, ExportRate rate)
    {
        _design = design;
        Rate = rate;
        HoldMs = holdMs;
        if (holdMs <= 0) return;
        TotalMs = (long)design.InMs + holdMs + design.OutMs;
        Count = CountOf(TotalMs.Value, rate);
        FirstHold = FirstOf(LowerThirdPhase.Hold, design.InMs);
        FirstOut = FirstOf(LowerThirdPhase.Out, (long)design.InMs + holdMs);
    }

    /// <summary>How many frames start before <paramref name="ms"/>: ceil(ms × num / (1000 × den)).</summary>
    public static long CountOf(long ms, ExportRate rate)
    {
        var over = 1000L * rate.Den;
        return (ms * rate.Num + over - 1) / over;
    }

    /// <summary>The instant frame <paramref name="n"/> is drawn at, worked out from its number and never added up.</summary>
    public static double SecondsOf(long n, ExportRate rate) => (double)(n * rate.Den) / rate.Num;

    public double SecondsOf(long n) => SecondsOf(n, Rate);

    /// <summary>Where the design is in its life when frame <paramref name="n"/> is drawn.</summary>
    public LowerThirdPhase PhaseOf(long n) => LowerThirdClock.Evaluate(_design, 0, null, SecondsOf(n), HoldMs).Phase;

    /// <summary>The first frame of a phase, looked for beside the frame whole numbers would give.</summary>
    private long? FirstOf(LowerThirdPhase phase, long startMs)
    {
        var n = Math.Min(CountOf(startMs, Rate), Count);
        while (n > 0 && PhaseOf(n - 1) >= phase) n--;
        while (n < Count && PhaseOf(n) < phase) n++;
        return n < Count && PhaseOf(n) == phase ? n : null;
    }
}
