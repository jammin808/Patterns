using Patterns.Core.Model;
using Patterns.Rendering.Particles;
using Patterns.Core.Services;
using SkiaSharp;

namespace Patterns.Rendering;

/// <summary>
/// Everything mutable a single sink owns. A sink renders on exactly one thread;
/// nothing in here is shared across sinks, so no locks are needed on the render path.
/// </summary>
public sealed class SinkState : IDisposable
{
    public PaintCache Paints { get; } = new();
    public FpsMeter Fps { get; } = new();

    /// <summary>
    /// The pictures of a sink that draws apart from the running show, or null, which every sink of the
    /// desk is. One switch for the whole of it, so a sink is never half apart: what it draws depends on
    /// the design and the instant and on nothing the show does, in whatever order the instants are asked.
    /// </summary>
    public Media.IOfflinePictures? Offline { get; init; }

    /// <summary>The frame being drawn, stage by stage: the slowest goes into the sink's frame budget.</summary>
    public FrameStages Stages { get; } = new();

    /// <summary>This sink's particle sims, one per field it draws (a crossfade, a monitor wall and a layer each draw another).</summary>
    public ParticleSimCache ParticleSims { get; } = new();

    /// <summary>Checkerboard shader cache (rebuilt only when colours/cell change).</summary>
    public CheckerShaderCache Checker { get; } = new();

    /// <summary>Parsed colour-cycle list cache.</summary>
    public CycleColorCache CycleColors { get; } = new();

    /// <summary>Pattern kinds that threw this snapshot version — drawn as an error card instead.</summary>
    public HashSet<PatternKind> Failed { get; } = new();

    public long LastSnapshotVersion { get; set; } = -1;

    // ---- crossfade transition (engine-managed, per sink) --------------------

    private long _transitionKey = NoKey;

    /// <summary>What <see cref="TransitionKey"/> holds before the first frame — no content shown yet.</summary>
    public const long NoKey = long.MinValue;

    /// <summary>
    /// Content identity last shown (<see cref="NoKey"/> until the first frame). One word, read and
    /// written atomically: the frame is drawn on the compositor's thread and the sink's redraw
    /// cadence is decided on the UI thread, and a torn read there would cost the sink the frame
    /// that finishes a crossfade — which leaves it on the outgoing picture for good.
    /// </summary>
    public long TransitionKey
    {
        get => Interlocked.Read(ref _transitionKey);
        set => Interlocked.Exchange(ref _transitionKey, value);
    }

    /// <summary>The most recent snapshot this sink rendered (fade-from candidate).</summary>
    public ShowSnapshot? LastSnapshot { get; set; }

    /// <summary>The snapshot being faded OUT (immutable; safe to hold), null when idle.</summary>
    public ShowSnapshot? TransitionFrom { get; set; }

    /// <summary>Show-clock second the running crossfade started.</summary>
    public double TransitionStartClock { get; set; }

    /// <summary>Show-clock second the running crossfade ends (cadence hook; 0 = idle).</summary>
    public double TransitionEndClock { get; set; }

    /// <summary>Newest snapshot version this sink has passed through the transition logic (cut detection).</summary>
    public long TransitionSeenVersion { get; set; } = -1;

    /// <summary>The screen id a sink that has never drawn is standing at — never equal to any real one.</summary>
    public const string NoScreen = "\u0001none";

    // Which content target the key above belongs to, as one volatile reference so the UI thread's
    // cadence read and the compositor thread's write can never see half of a pair. A pane that
    // starts showing a different target is looking somewhere else, not watching a picture change:
    // its two keys are for two pictures, and comparing them means nothing.
    private volatile string _transitionScreen = NoScreen;

    /// <summary>The content target this sink's transition key belongs to; <see cref="NoScreen"/> until it has drawn.</summary>
    public string TransitionScreen => _transitionScreen;

    /// <summary>
    /// Points this sink at a target and says whether that is a move — a different target from the
    /// one its key belongs to. The first frame is never a move: there is no outgoing picture.
    /// </summary>
    public bool MoveToScreen(string? screenId)
    {
        var id = screenId ?? "";
        var was = _transitionScreen;
        _transitionScreen = id;
        return !ReferenceEquals(was, NoScreen) && was != NoScreen && !string.Equals(was, id, StringComparison.Ordinal);
    }

    /// <summary>Reads whether a target is a move without claiming it — the cadence decision, made before the frame.</summary>
    public bool WouldMoveTo(string? screenId)
    {
        var was = _transitionScreen;
        return was != NoScreen && !string.Equals(was, screenId ?? "", StringComparison.Ordinal);
    }

    /// <summary>Nothing is crossing any more: the outgoing picture, its clock and its matte all go.</summary>
    public void EndTransition()
    {
        TransitionFrom = null;
        TransitionEndClock = 0;
        DropMatte();
    }

    /// <summary>
    /// What the running transition looks like, settled once when it arms: the kind, the way it
    /// travels, the scene it wipes with, the colours it draws with. Everything a transition needs
    /// is read at the moment it starts and never again, so a setting changed while a wipe is
    /// halfway across the screen cannot turn it into a push in front of the room.
    /// </summary>
    public TransitionView TransitionLook { get; set; }

    /// <summary>The reactive matte's field, built once when the transition arms and read every frame.</summary>
    public byte[]? MatteField { get; set; }

    /// <summary>The bitmap the matte is written into each frame, and the buffer behind it — reused, never reallocated per frame.</summary>
    public SKBitmap? MatteBitmap { get; set; }

    public int[]? MattePixels { get; set; }

    /// <summary>What the cached matte was built for; a change of scene or size rebuilds it.</summary>
    public string MatteKey { get; set; } = "";

    /// <summary>Lets the matte go when a transition ends — a still picture holds no buffer.</summary>
    public void DropMatte()
    {
        MatteBitmap?.Dispose();
        MatteBitmap = null;
        MattePixels = null;
        MatteField = null;
        MatteKey = "";
    }

    // Zone-plate runtime shader (compiled once per sink; falls back if unsupported).
    public SKRuntimeEffect? ZonePlateEffect { get; set; }

    /// <summary>The fractal shaders compiled for this sink, one per family; a family that failed to compile stays on the CPU path.</summary>
    public Dictionary<FractalKind, SKRuntimeEffect> FractalEffects { get; } = new();

    public HashSet<FractalKind> FractalUnavailable { get; } = new();

    /// <summary>The CPU path's low-resolution fractal frames, one per size this sink draws, reused frame to frame.</summary>
    public Effects.SurfacePool<Effects.FractalSurface> Fractals { get; } = new();

    /// <summary>
    /// How often this sink's picture may flash. A whole-screen light change is the one effect with
    /// a documented harm attached, and the line is three a second — per sink, because a flash is
    /// what one screen's audience sees. Every sting and every reactive scene goes through it.
    /// </summary>
    public Effects.FlashGuard Flash { get; } = new();

    /// <summary>This sink's compiled reactive scene shaders, one per scene it has drawn.</summary>
    public Dictionary<Patterns.Core.Model.ReactiveScene, SKRuntimeEffect> ReactiveEffects { get; } = new();

    /// <summary>Scenes whose shader would not compile here: drawn on the CPU instead, asked for once.</summary>
    public HashSet<Patterns.Core.Model.ReactiveScene> ReactiveUnavailable { get; } = new();

    /// <summary>The CPU path's reactive frames, one per size this sink draws, reused frame to frame.</summary>
    public Effects.SurfacePool<Effects.ReactiveSurface> Reactives { get; } = new();

    /// <summary>The colours the reactive scene last resolved to, and the key they came from.</summary>
    public string ReactiveColorsKey { get; set; } = "";

    public SKColor[] ReactiveColors { get; set; } = Array.Empty<SKColor>();

    /// <summary>The parsed fractal palette, keyed by the CSV it came from.</summary>
    public string FractalColorsKey { get; set; } = "";

    public SKColor[] FractalColors { get; set; } = Array.Empty<SKColor>();
    public bool ZonePlateUnavailable { get; set; }

    /// <summary>Message ticker caches: the measured text width and the fade-band shader.</summary>
    public TickerCache Ticker { get; } = new();

    /// <summary>What a multiview's tiles say, worked out once per snapshot rather than per tile per frame.</summary>
    public MultiviewWords MultiviewWords { get; } = new();

    /// <summary>The lower third's per-element caches on this sink (sims, rasters, gradients, blurs), by element id: of the main layout, which is also what a canvas with no layout of its own draws.</summary>
    public Dictionary<string, Patterns.Rendering.LowerThirds.LowerThirdElementCache> LowerThirds { get; } = new();

    /// <summary>
    /// The same for a design's other layouts. A sink that draws a wide canvas and a tall one in one frame (a multiview, a wall's
    /// tiles) draws an element at two sizes and two places: with one entry each would undo the other's on every frame.
    /// </summary>
    public Dictionary<Patterns.Rendering.LowerThirds.LowerThirdLayoutKey, Patterns.Rendering.LowerThirds.LowerThirdElementCache> LowerThirdLayouts { get; } = new();

    /// <summary>The snapshot version the lower-third caches were last swept for gone elements at.</summary>
    public long LowerThirdsSweptVersion { get; set; } = -1;

    /// <summary>
    /// The boxes the last top-level frame drew that the desk can drag — layers and canvas
    /// overlays in canvas pixels, the PiP in viewport pixels — in draw order. A fade source, a
    /// multiview tile or a screen layer never touches it.
    /// </summary>
    public List<HitRect> Hits { get; } = new();

    /// <summary>What this sink's overlays and layers were doing, so a thing switched on arrives and one switched off leaves (round 63).</summary>
    public AppearanceTracker Appearances { get; } = new();

    /// <summary>Where the last top-level frame put its canvas inside the reference space (the pane's inverse mapping needs it).</summary>
    public SKPoint LastCanvasOffset { get; set; }

    public float LastCanvasScale { get; set; } = 1;

    public SKSizeI LastCanvasSize { get; set; }

    private SinkState? _preview;

    /// <summary>
    /// A sink of its own for the preview a multiview tile (or a review) renders on this sink:
    /// the preview is another snapshot with its own versions, so it must not share this sink's
    /// fault gate or caches with the program. Created on first use, disposed with this one.
    /// </summary>
    public SinkState Preview => _preview ??= new SinkState();

    private SKSurface? _wall;
    private SKSizeI _wallSize;

    /// <summary>
    /// The surface an output of a wall with dead strips draws its whole span on before the runs
    /// of real pixels are placed (<see cref="PatternEngine.RenderWall"/>): kept frame to frame,
    /// remade when the span changes, disposed with this sink.
    /// </summary>
    public SKSurface WallSurface(SKSizeI size)
    {
        size = new SKSizeI(Math.Max(1, size.Width), Math.Max(1, size.Height));
        if (_wall is null || _wallSize != size)
        {
            _wall?.Dispose();
            _wall = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            _wallSize = size;
        }
        return _wall;
    }

    private SKSurface? _freeze;
    private SKImage? _frozen;

    /// <summary>The frame this output holds while FREEZE is on; null while it moves.</summary>
    public SKImage? FrozenFrame => _frozen;

    /// <summary>The size the held frame was captured at (a resized sink captures again).</summary>
    public SKSizeI FrozenSize { get; private set; }

    /// <summary>The surface the frame is drawn on once when FREEZE is pressed, before it is held.</summary>
    public SKSurface FreezeSurface(SKSizeI size)
    {
        size = new SKSizeI(Math.Max(1, size.Width), Math.Max(1, size.Height));
        if (_freeze is null || FrozenSize != size)
        {
            _freeze?.Dispose();
            _freeze = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            FrozenSize = size;
        }
        return _freeze;
    }

    /// <summary>Holds a captured frame until <see cref="DropFrozen"/>.</summary>
    public void HoldFrozen(SKImage frame, SKSizeI size)
    {
        _frozen?.Dispose();
        _frozen = frame;
        FrozenSize = size;
    }

    /// <summary>FREEZE released (or never on): the held frame and its surface go.</summary>
    public void DropFrozen()
    {
        if (_frozen is null && _freeze is null) return;
        _frozen?.Dispose();
        _frozen = null;
        _freeze?.Dispose();
        _freeze = null;
    }

    public void Dispose()
    {
        _preview?.Dispose();
        _preview = null;
        _wall?.Dispose();
        _wall = null;
        DropFrozen();
        foreach (var cache in LowerThirds.Values) cache.Dispose();
        LowerThirds.Clear();
        foreach (var cache in LowerThirdLayouts.Values) cache.Dispose();
        LowerThirdLayouts.Clear();
        foreach (var fx in FractalEffects.Values) fx.Dispose();
        foreach (var fx in ReactiveEffects.Values) fx.Dispose();
        Reactives.Dispose();
        FractalEffects.Clear();
        Fractals.Dispose();
        Paints.Dispose();
        ParticleSims.Dispose();
        Checker.Dispose();
        ZonePlateEffect?.Dispose();
        Ticker.Dispose();
        DropMatte();
    }
}

/// <summary>
/// Per-sink cache for the message overlay: the fade band's gradient is built once per (band,
/// strength), which does not change per frame. The words are the sink's own kept line of them.
/// </summary>
public sealed class TickerCache : IDisposable
{
    private readonly Dictionary<string, SKShader> _fades = new();

    /// <summary>A vertical gradient, opaque-dark at <paramref name="darkY"/> and clear at <paramref name="clearY"/>, at x = <paramref name="x"/>.</summary>
    public SKShader FadeShader(float x, float darkY, float clearY, byte peakAlpha)
    {
        var key = $"{x}|{darkY}|{clearY}|{peakAlpha}";
        if (_fades.TryGetValue(key, out var shader)) return shader;
        // A middle-row band needs two at once; a size change replaces them. Never more than a few.
        if (_fades.Count >= 4) Dispose();
        shader = SKShader.CreateLinearGradient(
            new SKPoint(x, darkY), new SKPoint(x, clearY),
            new[] { new SKColor(0, 0, 0, peakAlpha), SKColors.Transparent },
            SKShaderTileMode.Clamp);
        _fades[key] = shader;
        return shader;
    }

    public void Dispose()
    {
        foreach (var shader in _fades.Values) shader.Dispose();
        _fades.Clear();
    }
}
