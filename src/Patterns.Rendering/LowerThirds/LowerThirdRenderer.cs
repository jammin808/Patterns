using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Rendering.Effects;
using Patterns.Core.Media;
using Patterns.Rendering.Media;
using Patterns.Core.Model;
using Patterns.Rendering.Particles;
using Patterns.Rendering;
using Patterns.Core.Services;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds;

/// <summary>
/// What one element keeps on one sink between frames: its particle sim, its fractal raster,
/// its gradient, and the paints whose blur filters are built once per size.
/// </summary>
public sealed class LowerThirdElementCache : IDisposable
{
    private sealed class BlurPaint : IDisposable
    {
        public readonly SKPaint Paint;
        private SKMaskFilter? _filter;
        private float _sigma = -1;

        public BlurPaint(SKPaintStyle style)
        {
            Paint = new SKPaint { IsAntialias = true, Style = style, StrokeCap = SKStrokeCap.Round };
        }

        public SKPaint For(float sigma)
        {
            if (Math.Abs(_sigma - sigma) > 0.01f)
            {
                _filter?.Dispose();
                _filter = sigma > 0.01f ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma) : null;
                Paint.MaskFilter = _filter;
                _sigma = sigma;
            }
            return Paint;
        }

        public void Dispose()
        {
            Paint.MaskFilter = null;
            _filter?.Dispose();
            _filter = null;
            Paint.Dispose();
        }
    }

    private readonly BlurPaint _shadow = new(SKPaintStyle.Fill);
    private readonly BlurPaint _glow = new(SKPaintStyle.Stroke);
    private readonly BlurPaint _textGlow = new(SKPaintStyle.Fill);
    private readonly BlurPaint _halo = new(SKPaintStyle.Stroke);
    private string _written = "";
    private string _upper = "";
    private SKShader? _gradient;
    private string _gradientKey = "";

    /// <summary>
    /// A fractal element's CPU frame at one size: the raster, the image drawn from it until the
    /// next frame is due, and when and of what kind that frame was.
    /// </summary>
    public sealed class FractalFrame : IDisposable
    {
        public FractalFrame(SKSizeI size) => Surface = new FractalSurface(size);

        public FractalSurface Surface;
        public SKImage? Image;
        public double Time = double.NegativeInfinity;
        public FractalKind Kind;

        public void Dispose()
        {
            Image?.Dispose();
            Image = null;
            Surface.Dispose();
        }
    }

    public ParticleSim? Sim;
    public long SimVersion = -1;
    public SKSizeI SimCanvas;
    public string FractalColorsKey = "";
    public SKColor[] FractalColors = Array.Empty<SKColor>();

    // One frame per size the element is drawn at on this sink: a monitor wall draws the lower
    // third on every tile at the tile's size, and one frame for all of them was rastered afresh
    // for each tile, every frame — the 25 fps gate never held.
    private readonly SurfacePool<FractalFrame> _fractals = new();

    /// <summary>The element's frame at this size, made on first use.</summary>
    public FractalFrame FractalFrameFor(SKSizeI size) => _fractals.Get(size, static s => new FractalFrame(s));

    /// <summary>A new palette or design: every size draws afresh at once, whatever the clock.</summary>
    public void RedrawFractal()
    {
        foreach (var frame in _fractals.All) frame.Time = double.NegativeInfinity;
    }

    /// <summary>The raster drawn most recently, and its image (tests and the desk's readouts).</summary>
    public FractalSurface? Fractal => _fractals.Latest?.Surface;

    public SKImage? FractalImage => _fractals.Latest?.Image;

    /// <summary>How many sizes this element holds frames for on this sink.</summary>
    public int FractalSizes => _fractals.Count;

    /// <summary>Frames rastered for this element on this sink, every size counted.</summary>
    public int FractalFrames;

    /// <summary>The snapshot version an element threw at: it sits out until the design changes.</summary>
    public long FailedVersion = -1;

    public readonly SKPaint Box = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    public readonly SKPaint Layer = new();

    public SKPaint ShadowPaint(float blurPx) => _shadow.For(ShadowSigma(blurPx));
    public SKPaint GlowPaint(float glowPx) => _glow.For(glowPx * 0.5f);
    public SKPaint TextGlowPaint(float glowPx) => _textGlow.For(TextGlowSigma(glowPx));
    public SKPaint HaloPaint(float sigma) => _halo.For(sigma);

    public static float ShadowSigma(float blurPx) => blurPx * 0.5f;
    public static float TextGlowSigma(float glowPx) => glowPx * 0.4f;

    /// <summary>The words in capitals, worked out once for the string the element holds and handed back every frame after.</summary>
    public string Upper(string text)
    {
        if (!ReferenceEquals(text, _written))
        {
            _upper = text.ToUpperInvariant();
            _written = text;
        }
        return _upper;
    }

    /// <summary>Gradients made for this element on this sink: one, while its box, colours and layout stand.</summary>
    public int GradientsMade;

    public SKShader GradientFor(string key, Func<SKShader> make)
    {
        if (key != _gradientKey || _gradient is null)
        {
            _gradient?.Dispose();
            _gradient = make();
            GradientsMade++;
            _gradientKey = key;
        }
        return _gradient;
    }

    public void Dispose()
    {
        Sim?.Dispose();
        Sim = null;
        _fractals.Dispose();
        _gradient?.Dispose();
        _gradient = null;
        _shadow.Dispose();
        _glow.Dispose();
        _textGlow.Dispose();
        _halo.Dispose();
        Box.Dispose();
        Layer.Dispose();
    }
}

/// <summary>An element in one of the design's layouts beside the main one, as a sink keeps what it made for it.</summary>
public readonly record struct LowerThirdLayoutKey(string ElementId, LowerThirdShape Shape);

/// <summary>
/// Draws the lower third on air over the canvas — the same on every sink, so a span, an NDI
/// send and the stream all carry it, each in the layout of its own canvas. Elements draw in design pixels inside a box that is
/// anchored and scaled to the canvas; each is moved by its pose (its keys at this instant),
/// and one element's failure never takes the others down.
/// </summary>
public static class LowerThirdRenderer
{
    /// <summary>The design's box on a canvas, in the layout that canvas draws, and the scale its elements draw at.</summary>
    public static SKRect BoxOf(LowerThirdDesign d, SKSizeI canvas, out float scale)
        => BoxOf(d, LowerThirdLayouts.On(d, canvas.Width, canvas.Height), canvas, out scale);

    private static SKRect BoxOf(LowerThirdDesign d, LowerThirdLayout? layout, SKSizeI canvas, out float scale)
    {
        var at = LowerThirdGeometry.BoxOf(d, layout, canvas.Width, canvas.Height);
        scale = at.Scale;
        return SKRect.Create(at.X, at.Y, at.Width, at.Height);
    }

    /// <summary>The element's box in the design's own pixels, with an edge of one at least.</summary>
    internal static SKRect RectOf(ILowerThirdPlace place)
        => SKRect.Create((float)place.X, (float)place.Y, MathF.Max(1, (float)place.W), MathF.Max(1, (float)place.H));

    /// <summary>What this sink keeps of an element in a layout (null: the main one); false when it has drawn none of it yet.</summary>
    internal static bool TryCacheOf(SinkState sink, LowerThirdLayout? layout, LowerThirdElement e, [NotNullWhen(true)] out LowerThirdElementCache? cache)
        => layout is null ? sink.LowerThirds.TryGetValue(e.Id, out cache) : sink.LowerThirdLayouts.TryGetValue(new LowerThirdLayoutKey(e.Id, layout.Shape), out cache);

    private static LowerThirdElementCache CacheOf(SinkState sink, LowerThirdLayout? layout, LowerThirdElement e)
    {
        if (TryCacheOf(sink, layout, e, out var cache)) return cache;
        cache = new LowerThirdElementCache();
        if (layout is null) sink.LowerThirds[e.Id] = cache;
        else sink.LowerThirdLayouts[new LowerThirdLayoutKey(e.Id, layout.Shape)] = cache;
        return cache;
    }

    /// <summary>The lower third on air, at the frame's instant.</summary>
    public static void Render(SKCanvas c, in PatternFrame f)
    {
        var cfg = f.Snapshot.State.LowerThirds;
        var design = cfg.Active;
        if (design is null || LowerThirdClock.Instants(cfg) is not { } at) return;
        Render(c, in f, design, at.ShownAt, at.HiddenAt, f.Ctx.Time, cfg.RunHoldMs);
    }

    /// <summary>A design at an instant of its own timeline (the desk's preview scrubs this); <paramref name="runHoldMs"/> is the run's hold over the design's (round 73).</summary>
    public static void Render(SKCanvas c, in PatternFrame f, LowerThirdDesign design, double shownAt, double? hiddenAt, double time, int runHoldMs = 0)
    {
        var timing = LowerThirdClock.Evaluate(design, shownAt, hiddenAt, time, runHoldMs);
        if (!timing.Visible) return;
        var layout = LowerThirdLayouts.On(design, f.Canvas.Width, f.Canvas.Height);
        var box = BoxOf(design, layout, f.Canvas, out var scale);
        var surge = f.Sink.Offline is null ? EffectImpulses.SurgeAt(time) : EffectSurge.Zero;
        Sweep(f.Sink, design, f.Snapshot.Version);

        var save = c.Save();
        c.Translate(box.Left, box.Top);
        c.Scale(scale);
        foreach (var e in design.Elements)
        {
            if (!e.Enabled) continue;
            var pose = LowerThirdClock.PoseOf(e, design, in timing);
            if (pose.Opacity <= 0.002f || pose.Scale <= 0.001f || pose.Reveal <= 0.001f) continue;
            var cache = CacheOf(f.Sink, layout, e);
            if (cache.FailedVersion == f.Snapshot.Version) continue;
            var elementSave = c.Save();
            try
            {
                DrawElement(c, in f, design, e, LowerThirdLayouts.PlaceOf(layout, e), cache, in pose, time, in surge, timing.Phase == LowerThirdPhase.Out);
            }
            catch (Exception ex)
            {
                // One bad element never takes the picture down: it sits out until the design changes.
                cache.FailedVersion = f.Snapshot.Version;
                Log.Warn($"Lower-third element '{e.Name}' failed to draw — skipped until the design changes.", ex);
            }
            finally
            {
                c.RestoreToCount(elementSave);
            }
        }
        c.RestoreToCount(save);
    }

    /// <summary>The words a text element shows.</summary>
    public static string TextOf(LowerThirdElement e, LowerThirdDesign d, DateTime now, string brandCompany)
    {
        // Formatted only by the element that shows it: this runs for every text element on every
        // frame the lower third is on air, and a name has no date in it.
        return e.TextKind switch
        {
            LowerThirdTextKind.Name or LowerThirdTextKind.Role or LowerThirdTextKind.Company => LowerThirdWords.Of(e.TextKind, d.PersonName, d.PersonRole, d.Company, brandCompany),
            LowerThirdTextKind.Date => DateOf(d, now),
            LowerThirdTextKind.Time => TimeOf(d, now),
            LowerThirdTextKind.DateAndTime => $"{DateOf(d, now)} · {TimeOf(d, now)}",
            _ => e.Text,
        };
    }

    private static string DateOf(LowerThirdDesign d, DateTime now) => d.DateText.Length > 0 ? d.DateText : now.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);

    private static string TimeOf(LowerThirdDesign d, DateTime now) => d.TimeText.Length > 0 ? d.TimeText : now.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A colour word (primary, secondary, accent, text, background) from the brand kit, or a hex colour.</summary>
    public static SKColor ColorOf(in PatternFrame f, string value, SKColor fallback)
    {
        var brand = f.Snapshot.State.Brand;
        return value switch
        {
            "primary" => f.Color(brand.PrimaryColor, f.Palette.Accent),
            "secondary" => f.Color(brand.SecondaryColor, f.Palette.Secondary),
            "accent" => f.Color(brand.AccentColor, new SKColor(0xFF, 0xB0, 0x20)),
            "text" => f.Color(brand.TextColor, SKColors.White),
            "background" => f.Color(brand.BackgroundColor, SKColors.Black),
            _ => f.Color(value, fallback),
        };
    }

    /// <summary>
    /// Lets go what is kept of elements and layouts the design has no more. Every layout it still has keeps its own, drawn just
    /// now or not: this sink's other canvases draw them. Not while one picture turns into the next: a frame then draws two
    /// shows, and each would throw away what the other is about to draw with. The first frame after it lets go for both.
    /// </summary>
    private static void Sweep(SinkState sink, LowerThirdDesign design, long version)
    {
        if (sink.LowerThirdsSweptVersion == version || sink.TransitionFrom is not null) return;
        sink.LowerThirdsSweptVersion = version;
        if (sink.LowerThirds.Count == 0 && sink.LowerThirdLayouts.Count == 0) return;
        var keep = new HashSet<string>();
        foreach (var e in design.Elements) keep.Add(e.Id);
        foreach (var id in sink.LowerThirds.Keys.ToList())
        {
            if (keep.Contains(id)) continue;
            sink.LowerThirds[id].Dispose();
            sink.LowerThirds.Remove(id);
        }
        foreach (var key in sink.LowerThirdLayouts.Keys.ToList())
        {
            if (keep.Contains(key.ElementId) && LowerThirdLayouts.For(design, key.Shape) is not null) continue;
            sink.LowerThirdLayouts[key].Dispose();
            sink.LowerThirdLayouts.Remove(key);
        }
    }

    // ---- one element ----------------------------------------------------------------------------

    private static float Reach(LowerThirdElement e)
        => MathF.Max((float)e.GlowPx, (float)e.ShadowPx + MathF.Max(MathF.Abs((float)e.ShadowDx), MathF.Abs((float)e.ShadowDy))) * 1.5f + 6;

    private static void DrawElement(SKCanvas c, in PatternFrame f, LowerThirdDesign d, LowerThirdElement e, ILowerThirdPlace place, LowerThirdElementCache cache,
        in ElementPose pose, double time, in EffectSurge surge, bool leaving)
    {
        var rect = RectOf(place);
        var alpha = Math.Clamp(pose.Opacity * (float)e.Opacity, 0f, 1f);

        c.Translate(pose.X, pose.Y);
        if (Math.Abs(pose.Scale - 1) > 0.0005f || Math.Abs(pose.Rotate) > 0.01f)
        {
            c.Translate(rect.MidX, rect.MidY);
            c.RotateDegrees(pose.Rotate);
            c.Scale(pose.Scale);
            c.Translate(-rect.MidX, -rect.MidY);
        }

        var reach = Reach(e);
        var outer = SKRect.Create(rect.Left - reach, rect.Top - reach, rect.Width + 2 * reach, rect.Height + 2 * reach);
        if (pose.Reveal < 0.999f)
        {
            c.ClipRect(SKRect.Create(outer.Left, outer.Top, rect.Width * MathF.Max(0, pose.Reveal) + reach, outer.Height));
        }
        var layered = alpha < 0.999f;
        if (layered)
        {
            // One layer per element, so a translucent element's parts never double up where they overlap.
            cache.Layer.Color = SKColors.White.WithAlpha((byte)Math.Round(alpha * 255));
            c.SaveLayer(outer, cache.Layer);
        }

        var boxed = e.HasBox;
        if (boxed) DrawBoxBack(c, in f, e, cache, rect, in surge);
        switch (e.Kind)
        {
            case LowerThirdElementKind.Text:
                DrawText(c, in f, d, e, place, cache, rect, in surge);
                break;
            case LowerThirdElementKind.Image:
            case LowerThirdElementKind.Logo:
                DrawImage(c, in f, e, rect);
                break;
            case LowerThirdElementKind.Media:
                DrawMedia(c, in f, e, rect, leaving);
                break;
            case LowerThirdElementKind.Particles:
                DrawParticles(c, in f, e, cache, rect, time);
                break;
            case LowerThirdElementKind.Fractal:
                DrawFractal(c, in f, e, cache, rect, time, in surge);
                break;
        }
        if (boxed) DrawBoxFront(c, in f, e, cache, rect, time);
        if (layered) c.Restore();
    }

    private static void DrawBoxBack(SKCanvas c, in PatternFrame f, LowerThirdElement e, LowerThirdElementCache cache, SKRect rect, in EffectSurge surge)
    {
        var r = (float)e.CornerPx;
        if (e.ShadowPx > 0 || e.ShadowDx != 0 || e.ShadowDy != 0)
        {
            var shadow = cache.ShadowPaint((float)e.ShadowPx);
            shadow.Color = ColorOf(in f, e.ShadowColor, new SKColor(0, 0, 0, 0xA0));
            var offset = SKRect.Create(rect.Left + (float)e.ShadowDx, rect.Top + (float)e.ShadowDy, rect.Width, rect.Height);
            c.DrawRoundRect(offset, r, r, shadow);
        }
        if (e.GlowPx > 0)
        {
            var glow = cache.GlowPaint((float)e.GlowPx);
            var gc = ColorOf(in f, e.GlowColor, f.Palette.Accent);
            var boost = Math.Clamp(0.85f + 0.6f * surge.Glow, 0f, 1.5f);
            glow.Color = gc.WithAlpha((byte)Math.Clamp(gc.Alpha * boost, 0, 255));
            glow.StrokeWidth = (float)Math.Max(2, e.BorderPx) + (float)e.GlowPx * 0.5f;
            c.DrawRoundRect(rect, r, r, glow);
        }
        if (e.Fill != LowerThirdFill.None)
        {
            var box = cache.Box;
            if (e.Fill == LowerThirdFill.Gradient)
            {
                var c1 = ColorOf(in f, e.FillColor, new SKColor(0x1B, 0x21, 0x30));
                var c2 = ColorOf(in f, e.FillColor2, f.Palette.Accent);
                var key = $"{rect.Left}|{rect.Top}|{rect.Width}|{rect.Height}|{c1}|{c2}|{e.Gradient}";
                box.Shader = cache.GradientFor(key, () =>
                {
                    var (p0, p1) = e.Gradient switch
                    {
                        LowerThirdGradient.TopBottom => (new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom)),
                        LowerThirdGradient.Diagonal => (new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Bottom)),
                        _ => (new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Top)),
                    };
                    return SKShader.CreateLinearGradient(p0, p1, new[] { c1, c2 }, SKShaderTileMode.Clamp);
                });
                box.Color = SKColors.White;
            }
            else
            {
                box.Shader = null;
                box.Color = ColorOf(in f, e.FillColor, new SKColor(0x1B, 0x21, 0x30));
            }
            c.DrawRoundRect(rect, r, r, box);
            box.Shader = null;
        }
    }

    private static void DrawBoxFront(SKCanvas c, in PatternFrame f, LowerThirdElement e, LowerThirdElementCache cache, SKRect rect, double time)
    {
        var r = (float)e.CornerPx;
        var pc = f.Paints;
        if (e.BorderPx > 0)
        {
            c.DrawRoundRect(rect, r, r, pc.StrokeAA(ColorOf(in f, e.BorderColor, SKColors.White), (float)e.BorderPx));
        }
        if (!e.Chaser) return;

        // The chaser: a bright run travelling round the edge, a soft halo under a crisp head.
        var path = pc.ScratchPath;
        path.Reset();
        path.AddRoundRect(rect, r, r);
        using var measure = new SKPathMeasure(path, false);
        var length = measure.Length;
        if (length <= 1) return;
        var segment = length * (float)e.ChaserLengthPct / 100f;
        var start = (float)((time * e.ChaserSpeed * length) % length);
        if (start < 0) start += length;
        using var run = new SKPath();
        var end = start + segment;
        if (end <= length)
        {
            measure.GetSegment(start, end, run, true);
        }
        else
        {
            measure.GetSegment(start, length, run, true);
            measure.GetSegment(0, end - length, run, true);
        }
        var color = ColorOf(in f, e.ChaserColor, SKColors.White);
        var width = (float)Math.Max(2, e.BorderPx > 0 ? e.BorderPx : 3);
        var halo = cache.HaloPaint(width * 1.5f);
        halo.Color = color.WithAlpha((byte)(color.Alpha * 0.6));
        halo.StrokeWidth = width * 3;
        c.DrawPath(run, halo);
        c.DrawPath(run, pc.StrokeAA(color, width));
    }

    /// <summary>A text as it is drawn in its element's box, before it moves: its lines, and where and how they are set. The lines stand round the middle of the box, where one line stands.</summary>
    internal static PlacedText Place(PaintCache pc, string text, LowerThirdElement e, ILowerThirdPlace place, string brandFamily, SKRect rect)
    {
        var font = pc.FontFor(e.FontFamily.Length > 0 ? e.FontFamily : brandFamily, e.Bold);
        var fit = TextFit.Of(pc, text, font, (float)place.FontSizePx, rect.Width, e.Shrink, place.Align, rect.Height, place.LineBreaks + 1);
        var m = font.Metrics;
        var baseline = rect.MidY - (m.Ascent + m.Descent) / 2 - (fit.Count - 1) * fit.Step / 2;
        return place.Align switch
        {
            LowerThirdAlign.Center => new PlacedText(fit, rect.MidX, baseline, SKTextAlign.Center),
            LowerThirdAlign.Right => new PlacedText(fit, rect.Right - fit.PadX, baseline, SKTextAlign.Right),
            _ => new PlacedText(fit, rect.Left + fit.PadX, baseline, SKTextAlign.Left),
        };
    }

    private static void DrawText(SKCanvas c, in PatternFrame f, LowerThirdDesign d, LowerThirdElement e, ILowerThirdPlace place, LowerThirdElementCache cache, SKRect rect, in EffectSurge surge)
    {
        var text = TextOf(e, d, f.Ctx.Now, f.Snapshot.State.Brand.CompanyName);
        if (text.Length == 0) return;
        if (e.Uppercase) text = cache.Upper(text);
        var pc = f.Paints;
        var placed = Place(pc, text, e, place, f.Snapshot.State.Brand.FontFamily, rect);
        var color = ColorOf(in f, e.TextColor, f.Palette.Text);
        if (!e.HasBox)
        {
            // A plain text element wears its glow and shadow on the letters: under every line, before the first letter.
            if (e.ShadowPx > 0 || e.ShadowDx != 0 || e.ShadowDy != 0)
            {
                var shadow = cache.ShadowPaint((float)e.ShadowPx);
                shadow.Color = ColorOf(in f, e.ShadowColor, new SKColor(0, 0, 0, 0xA0));
                placed.Draw(c, pc, shadow, LowerThirdElementCache.ShadowSigma((float)e.ShadowPx), (float)e.ShadowDx, (float)e.ShadowDy);
            }
            if (e.GlowPx > 0)
            {
                var glow = cache.TextGlowPaint((float)e.GlowPx);
                var gc = ColorOf(in f, e.GlowColor, f.Palette.Accent);
                var boost = Math.Clamp(0.9f + 0.7f * surge.Glow, 0f, 1.6f);
                glow.Color = gc.WithAlpha((byte)Math.Clamp(gc.Alpha * boost, 0, 255));
                placed.Draw(c, pc, glow, LowerThirdElementCache.TextGlowSigma((float)e.GlowPx));
            }
        }
        placed.Draw(c, pc, pc.Text(color));
    }

    private static void ClipBox(SKCanvas c, SKRect rect, double cornerPx)
    {
        if (cornerPx > 0.5)
        {
            c.ClipRoundRect(new SKRoundRect(rect, (float)cornerPx, (float)cornerPx), SKClipOperation.Intersect, true);
        }
        else
        {
            c.ClipRect(rect);
        }
    }

    /// <summary>A still picture for this sink: the shared cache's on the air, its own on a sink that draws apart from the show.</summary>
    private static SKImage? PictureOf(in PatternFrame f, string path)
        => f.Sink.Offline is { } offline ? offline.PictureOf(path) : ImageCache.Get(ShowFiles.Resolve(path));

    private static void DrawImage(SKCanvas c, in PatternFrame f, LowerThirdElement e, SKRect rect)
    {
        var path = e.Kind == LowerThirdElementKind.Logo ? f.Snapshot.State.Brand.LogoPath : e.Path;
        var img = PictureOf(in f, path);
        c.Save();
        ClipBox(c, rect, e.CornerPx);
        if (img is null)
        {
            // A picture not chosen yet: a quiet placeholder so the design still reads on the desk.
            if (e.Kind == LowerThirdElementKind.Image) c.DrawRect(rect, f.Paints.FillAA(new SKColor(0xFF, 0xFF, 0xFF, 0x22)));
        }
        else
        {
            var dest = DrawUtil.Fit(new SKSizeI(img.Width, img.Height), rect, e.Fit);
            c.DrawImage(img, dest, DrawUtil.Smooth, f.Paints.FillAA(SKColors.White));
        }
        c.Restore();
    }

    private static void DrawMedia(SKCanvas c, in PatternFrame f, LowerThirdElement e, SKRect rect, bool leaving)
    {
        var pc = f.Paints;
        // A sink apart from the show takes no live frame: what plays under this path is the show's.
        var key = f.Sink.Offline is null ? InputKeys.Video(ShowFiles.Resolve(e.Path)) : "";
        // On the way out the clip may already be unmounted: the retired source still has its last frames.
        var source = key.Length > 0 ? InputBus.Resolve(key, f.Ctx.IsFadeSource || leaving) : null;
        c.Save();
        ClipBox(c, rect, e.CornerPx);
        var drawn = false;
        if (source?.FrameSize is { } size)
        {
            var dest = DrawUtil.Fit(size, rect, e.Fit);
            drawn = source.DrawFrame(c, dest, pc.FillAA(SKColors.White));
        }
        if (!drawn)
        {
            var img = e.Path.Length > 0 && !PlaylistSequencer.IsVideoPath(e.Path) ? PictureOf(in f, e.Path) : null;
            if (img is not null)
            {
                var dest = DrawUtil.Fit(new SKSizeI(img.Width, img.Height), rect, e.Fit);
                c.DrawImage(img, dest, DrawUtil.Smooth, pc.FillAA(SKColors.White));
            }
            else
            {
                c.DrawRect(rect, pc.FillAA(new SKColor(0, 0, 0, 0x66)));
            }
        }
        c.Restore();
    }

    /// <summary>The quality ladder's factor for this sink: a drawing apart from the show is never thinned for the frame rate.</summary>
    private static double QualityOf(in PatternFrame f) => f.Sink.Offline is null ? QualityLadder.Shared.Factor : 1;

    /// <summary>The sound a fractal listens to; a drawing apart from the show hears none.</summary>
    private static AudioLevelFrame AudioOf(in PatternFrame f, FractalOptions o)
        => o.AudioSource == AudioSourceKind.None || f.Sink.Offline is not null ? AudioLevelFrame.Zero : AudioLevels.Read(f.Ctx.UtcNow);

    private static void DrawParticles(SKCanvas c, in PatternFrame f, LowerThirdElement e, LowerThirdElementCache cache, SKRect rect, double time)
    {
        var sim = cache.Sim ??= new ParticleSim();
        sim.Offline = f.Sink.Offline;
        var canvas = new SKSizeI(Math.Max(8, (int)rect.Width), Math.Max(8, (int)rect.Height));
        if (cache.SimVersion != f.Snapshot.Version || cache.SimCanvas != canvas)
        {
            sim.Configure(e.Particles, f.Snapshot, canvas);
            cache.SimVersion = f.Snapshot.Version;
            cache.SimCanvas = canvas;
        }
        sim.Quality = QualityOf(in f);
        sim.Advance(time);
        c.Save();
        ClipBox(c, rect, e.CornerPx);
        c.Translate(rect.Left, rect.Top);
        sim.Render(c, f.Paints);
        c.Restore();
    }

    private static void DrawFractal(SKCanvas c, in PatternFrame f, LowerThirdElement e, LowerThirdElementCache cache, SKRect rect, double time, in EffectSurge surge)
    {
        var o = e.Fractal;
        if (cache.FractalColorsKey != o.ColorsCsv || cache.FractalColors.Length == 0)
        {
            cache.FractalColors = FractalPattern.PaletteOf(o.ColorsCsv);   // the same five the pattern's shader reads
            cache.FractalColorsKey = o.ColorsCsv;
            cache.RedrawFractal();                          // a new palette draws at once
        }
        var quality = QualityOf(in f);
        var box = new SKSizeI(Math.Max(8, (int)rect.Width), Math.Max(8, (int)rect.Height));

        // The outputs, the preview and the monitors draw the element through the fractal's runtime
        // shader — full resolution at the display's rate on the graphics card, nothing rastered and
        // nothing uploaded — the way the Fractal pattern has since its first round.
        if (FractalPattern.UsesShader(f.Ctx.Sink))
        {
            var audio = AudioOf(in f, o);
            var view = FractalView.Of(o, time, audio, FractalPattern.ShaderIterationCap, surge, quality);
            c.Save();
            ClipBox(c, rect, e.CornerPx);
            c.Translate(rect.Left, rect.Top);
            var drawn = FractalPattern.TryDrawShader(c, f.Sink, o.Kind, cache.FractalColors, in view, box.Width, box.Height,
                SKRect.Create(0, 0, rect.Width, rect.Height), f.Paints);
            c.Restore();
            if (drawn) return;
        }

        var size = FractalRaster.SizeFor(o.Quality, box, QualityLadder.RasterScale(quality));
        // On the CPU path — NDI, the stream, thumbnails, a sink whose shader would not compile — the
        // element is rastered by every sink that draws the lower third; at the outputs' 60 Hz that
        // would be the one thing on a lower third that could crowd out the decoders on a small
        // machine. It gets a new frame FractalFps times a second and the same picture between —
        // a size, kind or palette change, or a time that jumped back (a fresh show), draws at once.
        // A sink apart from the show holds no picture over: each instant asked is drawn.
        var frame = cache.FractalFrameFor(size);
        var due = f.Sink.Offline is not null || frame.Image is null || frame.Kind != o.Kind
                  || time < frame.Time || time - frame.Time >= FractalFrameSeconds;
        if (due)
        {
            var audio = AudioOf(in f, o);
            var view = FractalView.Of(o, time, audio, surge: surge, quality: quality);
            frame.Surface = FractalRaster.Render(frame.Surface, size, o.Kind, cache.FractalColors, view);
            frame.Image?.Dispose();
            frame.Image = SKImage.FromBitmap(frame.Surface.Bitmap);
            frame.Time = time;
            frame.Kind = o.Kind;
            cache.FractalFrames++;
        }
        if (frame.Image is null) return;
        c.Save();
        ClipBox(c, rect, e.CornerPx);
        c.DrawImage(frame.Image, rect, DrawUtil.Smooth, f.Paints.Fill(SKColors.White));
        c.Restore();
    }

    /// <summary>How often a lower third's fractal element gets a new frame on the CPU path.</summary>
    public const double FractalFps = 25;

    public const double FractalFrameSeconds = 1 / FractalFps;
}

/// <summary>A text's lines where they are drawn: the first one's baseline, and each other a step under the one before.</summary>
internal readonly record struct PlacedText(FitResult Fit, float X, float Baseline, SKTextAlign Align)
{
    public float BaselineOf(int line) => Baseline + line * Fit.Step;

    /// <summary>The loose boxes round the lines' glyphs, in one.</summary>
    public SKRect Loose()
    {
        var all = SKRect.Empty;
        for (var i = 0; i < Fit.Count; i++)
        {
            var line = Fit[i];
            var loose = line.Blob.Bounds;
            loose.Offset(Align switch { SKTextAlign.Center => X - line.Width / 2, SKTextAlign.Right => X - line.Width, _ => X }, BaselineOf(i));
            all = i == 0 ? loose : SKRect.Union(all, loose);
        }
        return all;
    }

    public void Draw(SKCanvas c, PaintCache pc, SKPaint paint, float blurSigma = 0, float dx = 0, float dy = 0)
    {
        for (var i = 0; i < Fit.Count; i++) pc.DrawLine(c, Fit[i], X + dx, BaselineOf(i) + dy, Align, paint, blurSigma);
    }
}
