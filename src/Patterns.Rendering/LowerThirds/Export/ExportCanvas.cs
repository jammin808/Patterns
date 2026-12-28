using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using Patterns.Core.Services;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// One surface and one buffer, and the drawing of a filled design on it. The surface is premultiplied BGRA in main memory
/// with nothing on it, as every raster surface of the product is: Skia rounds a picture in another byte order another way,
/// and the file would be close to the air and never equal. A file is a PNG of eight bits a channel with straight alpha,
/// the only kind PNG has; reading it back to premultiplied gives the surface again.
/// </summary>
internal sealed class ExportCanvas : IDisposable
{
    /// <summary>Only a date or a time that moves reads the clock, and a plan refuses those: this is any instant, and the same one always.</summary>
    private static readonly DateTime Now = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>One filter and the quickest packing: the default takes several times as long for about half the bytes.</summary>
    private static readonly SKPngEncoderOptions Packing = new(SKPngEncoderFilterFlags.Up, 1);

    private readonly MemoryStream _file = new();
    private SKSurface? _surface;
    private SKSizeI _size;

    /// <summary>One person at one size: their own sink, so no face, field or gradient of the person before them is on it.</summary>
    internal sealed class Title : IDisposable
    {
        private readonly ExportPictures _pictures;
        private readonly SinkState _sink;
        private readonly ShowSnapshot _show;
        private readonly LowerThirdDesign _design;
        private readonly string _who;
        private readonly int _runHoldMs;

        public Title(ExportPlan plan, ExportPerson person, ExportSize size, ExportPictures pictures)
        {
            _pictures = pictures;
            _design = person.Design;
            _who = person.Folder;
            _runHoldMs = plan.RunHoldMs;
            Size = new SKSizeI(size.Width, size.Height);
            _sink = new SinkState { Offline = pictures };
            _show = new ShowSnapshot { State = new ShowState { Brand = plan.Brand }, Version = 1 };
        }

        public SKSizeI Size { get; }

        /// <summary>The design on this canvas at an instant of its own life. A piece that did not draw stops the export by its name.</summary>
        public void Draw(SKCanvas canvas, double seconds, long frame)
        {
            var at = new RenderContext { ViewportSize = Size, ReferenceSize = Size, Time = seconds, Now = Now, UtcNow = Now, Frame = frame, Sink = SinkKind.Output, SinkLabel = "export" };
            var f = new PatternFrame { Snapshot = _show, Config = _show.State.Pattern, Ctx = at, Sink = _sink, Canvas = Size, Palette = Palette.Resolve(_show) };
            LowerThirdRenderer.Render(canvas, in f, _design, 0, null, seconds, _runHoldMs);
            var layout = LowerThirdLayouts.On(_design, Size.Width, Size.Height);
            foreach (var e in _design.Elements)
            {
                if (!LowerThirdRenderer.TryCacheOf(_sink, layout, e, out var cache)) continue;
                if (cache.FailedVersion == _show.Version) throw new ExportDrawException($"{_who}: '{e.Name}' could not be drawn");
            }
            if (_pictures.Missing is { } gone) throw new ExportDrawException($"{_who}: {ElementOf(gone)} does not open any more");
            if (_pictures.Changed is { } other) throw new ExportDrawException($"{_who}: {ElementOf(other)} is not the file it was when the export began");
        }

        /// <summary>A picture by the element that shows it, never by its file: a photograph's is often called after its person.</summary>
        private string ElementOf(string path)
            => _design.Elements.FirstOrDefault(e => e.Enabled && e.Path == path && e.Kind is LowerThirdElementKind.Image or LowerThirdElementKind.Media) is { } e ? $"the picture of '{e.Name}'" : "the brand kit's logo";

        public void Dispose() => _sink.Dispose();
    }

    /// <summary>The title at an instant, alone on a clear surface.</summary>
    public void Draw(Title title, double seconds, long frame)
    {
        var surface = SurfaceOf(title.Size);
        surface.Canvas.Clear(SKColors.Transparent);
        title.Draw(surface.Canvas, seconds, frame);
        surface.Canvas.Flush();
    }

    /// <summary>What was last drawn, as the file it goes into; valid until the next.</summary>
    public ReadOnlySpan<byte> Encode()
    {
        _file.SetLength(0);
        using (var pixels = _surface!.PeekPixels())
        {
            if (!pixels.Encode(_file, Packing)) throw new ExportDrawException("a picture could not be made into a PNG file");
        }
        return _file.GetBuffer().AsSpan(0, (int)_file.Length);
    }

    /// <summary>A picture that is there already, as a file of the same kind.</summary>
    public static byte[] Png(SKImage picture)
    {
        using var pixels = picture.PeekPixels();
        using var data = pixels?.Encode(Packing) ?? throw new ExportDrawException("a picture could not be made into a PNG file");
        return data.ToArray();
    }

    private SKSurface SurfaceOf(SKSizeI size)
    {
        if (_surface is not null && _size == size) return _surface;
        _surface?.Dispose();
        _surface = null;                                         // the one before is let go first: the largest is 133 MB
        _surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul))
                   ?? throw new ExportDrawException($"there is not the memory for a picture of {size.Width}x{size.Height}");
        _size = size;
        return _surface;
    }

    public void Dispose()
    {
        _surface?.Dispose();
        _file.Dispose();
    }
}
