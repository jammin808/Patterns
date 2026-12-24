using Patterns.Core.LowerThirds;
using Patterns.Core.LowerThirds.Export;
using Patterns.Core.Model;
using SkiaSharp;

namespace Patterns.Rendering.LowerThirds.Export;

/// <summary>
/// What of an element is past the edge of a picture once the design has come to rest, in the layout a picture of that size is
/// drawn in. The main one is scaled by the picture's height alone, so a wide design leaves a square or an upright picture by
/// its side where it has no layout for it. The letters are asked for by their ink:
/// the box round a line is wider than what is seen of it.
/// </summary>
internal static class ExportEdges
{
    /// <summary>The ink is looked for in a picture no larger than this on its longer side.</summary>
    private const int LargestLook = 2048;

    /// <summary>Less of a pixel covered than this out of 255 is no letter anybody sees.</summary>
    private const byte Seen = 32;

    /// <summary>Half a pixel past the edge is the edge.</summary>
    private const float Slack = 0.5f;

    public static EdgeVerdict Of(PaintCache paints, LowerThirdDesign d, LowerThirdElement e, BrandKit brand, ExportSize size)
    {
        var picture = new SKSizeI(size.Width, size.Height);
        var pose = LowerThirdClock.PoseOf(e, d, new LowerThirdTiming(LowerThirdPhase.Hold, 1));
        if (pose.Opacity <= 0.002f || pose.Scale <= 0.001f || pose.Reveal <= 0.001f) return new EdgeVerdict("", false);
        var place = LowerThirdLayouts.PlaceOf(LowerThirdLayouts.On(d, size.Width, size.Height), e);
        var rect = LowerThirdRenderer.RectOf(place);
        var at = At(d, picture, rect, in pose);
        var seenAsBox = e.Kind != LowerThirdElementKind.Text || e.HasBox;
        var box = seenAsBox && Past(at.MapRect(rect), picture, Slack).Length > 0;
        return new EdgeVerdict(e.Kind == LowerThirdElementKind.Text ? Letters(paints, d, e, place, brand, rect, in at, picture) : "", box);
    }

    /// <summary>From the design's own pixels to the picture's, as the renderer moves an element.</summary>
    private static SKMatrix At(LowerThirdDesign d, SKSizeI picture, SKRect rect, in ElementPose pose)
    {
        var box = LowerThirdRenderer.BoxOf(d, picture, out var scale);
        var m = SKMatrix.CreateTranslation(box.Left, box.Top).PreConcat(SKMatrix.CreateScale(scale, scale)).PreConcat(SKMatrix.CreateTranslation(pose.X, pose.Y));
        return m.PreConcat(SKMatrix.CreateTranslation(rect.MidX, rect.MidY)).PreConcat(SKMatrix.CreateRotationDegrees(pose.Rotate))
            .PreConcat(SKMatrix.CreateScale(pose.Scale, pose.Scale)).PreConcat(SKMatrix.CreateTranslation(-rect.MidX, -rect.MidY));
    }

    private static string Letters(PaintCache paints, LowerThirdDesign d, LowerThirdElement e, ILowerThirdPlace place, BrandKit brand, SKRect rect, in SKMatrix at, SKSizeI picture)
    {
        var text = LowerThirdRenderer.TextOf(e, d, default, brand.CompanyName);
        if (text.Length == 0) return "";
        if (e.Uppercase) text = text.ToUpperInvariant();
        var line = LowerThirdRenderer.Place(paints, text, e, place, brand.FontFamily, rect);
        var left = line.Align switch
        {
            SKTextAlign.Center => line.X - line.Line.Width / 2,
            SKTextAlign.Right => line.X - line.Line.Width,
            _ => line.X,
        };
        var loose = line.Line.Blob.Bounds;
        loose.Offset(left, line.Baseline);
        var mapped = at.MapRect(loose);
        if (Past(mapped, picture, 0).Length == 0) return "";

        // the loose box is past the edge: look at the letters themselves, as large as they will be drawn
        var look = MathF.Min(1, LargestLook / MathF.Max(1, MathF.Max(mapped.Width, mapped.Height)));
        var info = new SKImageInfo((int)MathF.Ceiling(mapped.Width * look) + 2, (int)MathF.Ceiling(mapped.Height * look) + 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Translate(1, 1);
        surface.Canvas.Scale(look);
        surface.Canvas.Translate(-mapped.Left, -mapped.Top);
        surface.Canvas.Concat(in at);
        paints.DrawLine(surface.Canvas, line.Line, line.X, line.Baseline, line.Align, paints.Text(SKColors.White));
        surface.Canvas.Flush();
        using var pixels = surface.PeekPixels();
        if (Ink(pixels) is not { } ink) return "";
        var seen = SKRect.Create(mapped.Left + (ink.Left - 1) / look, mapped.Top + (ink.Top - 1) / look, ink.Width / look, ink.Height / look);
        return Past(seen, picture, MathF.Max(Slack, 1 / look));
    }

    /// <summary>The smallest box round the pixels that are seen; null when none is.</summary>
    private static SKRectI? Ink(SKPixmap pixels)
    {
        var bytes = pixels.GetPixelSpan();
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < pixels.Height; y++)
        {
            var row = bytes.Slice(y * pixels.RowBytes, pixels.Width * 4);
            for (var x = 0; x < pixels.Width; x++)
            {
                if (row[x * 4 + 3] < Seen) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
                top = Math.Min(top, y);
                bottom = y + 1;
            }
        }
        return right < 0 ? null : new SKRectI(left, top, right, bottom);
    }

    /// <summary>The side it is furthest past, or "".</summary>
    private static string Past(SKRect r, SKSizeI picture, float slack)
    {
        var most = slack;
        var side = "";
        void Take(float over, string name)
        {
            if (over <= most) return;
            most = over;
            side = name;
        }
        Take(-r.Left, "left");
        Take(r.Right - picture.Width, "right");
        Take(-r.Top, "top");
        Take(r.Bottom - picture.Height, "bottom");
        return side;
    }
}
