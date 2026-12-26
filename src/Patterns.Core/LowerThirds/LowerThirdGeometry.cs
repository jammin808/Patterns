using Patterns.Core.Model;

namespace Patterns.Core.LowerThirds;

/// <summary>A design's box on a canvas, in the canvas's pixels, and how many of them one design pixel is.</summary>
public readonly record struct LowerThirdBoxAt(float X, float Y, float Width, float Height, float Scale);

/// <summary>
/// Where a lower third sits on a canvas. The main layout is drawn at 1080 lines and scaled by the canvas's height, whatever
/// its shape. A layout of its own shape is drawn on that shape's stage and scaled by the smaller of the two sides, one scale
/// for both directions: what fits the stage fits every canvas of the shape, and nothing is stretched. The drawing side and
/// the desk's words both ask here.
/// </summary>
public static class LowerThirdGeometry
{
    /// <summary>The lines the main layout is drawn at.</summary>
    public const double ReferenceHeight = 1080;

    /// <summary>The canvas a shape's layout is made on.</summary>
    public static (int Width, int Height) StageOf(LowerThirdShape shape) => shape switch
    {
        LowerThirdShape.Square => (1080, 1080),
        LowerThirdShape.Tall => (1080, 1920),
        _ => (1920, 1080),
    };

    /// <summary>The box on a canvas, in the layout that canvas draws.</summary>
    public static LowerThirdBoxAt BoxOf(LowerThirdDesign design, int width, int height)
        => BoxOf(design, LowerThirdLayouts.On(design, width, height), width, height);

    /// <summary>The box of one of a design's layouts on a canvas; null is the main one.</summary>
    public static LowerThirdBoxAt BoxOf(LowerThirdDesign design, LowerThirdLayout? layout, int width, int height)
    {
        ILowerThirdBox box = layout is null ? design : layout;
        var scale = layout is null ? (float)(height / ReferenceHeight * box.ScalePct / 100.0) : (float)(StageScale(layout.Shape, width, height) * box.ScalePct / 100.0);
        var w = (float)box.Width * scale;
        var h = (float)box.Height * scale;
        var mx = (float)box.MarginX * scale;
        var my = (float)box.MarginY * scale;
        var x = box.Anchor switch
        {
            Anchor9.TopLeft or Anchor9.MiddleLeft or Anchor9.BottomLeft => mx,
            Anchor9.TopRight or Anchor9.MiddleRight or Anchor9.BottomRight => width - mx - w,
            _ => (width - w) / 2f,
        };
        var y = box.Anchor switch
        {
            Anchor9.TopLeft or Anchor9.TopCenter or Anchor9.TopRight => my,
            Anchor9.BottomLeft or Anchor9.BottomCenter or Anchor9.BottomRight => height - my - h,
            _ => (height - h) / 2f,
        };
        return new LowerThirdBoxAt(x, y, w, h, scale);
    }

    /// <summary>How much larger a canvas is than its shape's stage, by the side that is shorter for it.</summary>
    private static double StageScale(LowerThirdShape shape, int width, int height)
    {
        var (stageWidth, stageHeight) = StageOf(shape);
        return Math.Min((double)width / stageWidth, (double)height / stageHeight);
    }

    /// <summary>The largest whole percentage at which the box, with its margin on the side it is anchored to, fits a shape's stage; the scale it has when that fits already.</summary>
    public static double FittedScalePct(ILowerThirdBox box, LowerThirdShape shape)
    {
        var (stageWidth, stageHeight) = StageOf(shape);
        var across = box.Anchor is Anchor9.TopCenter or Anchor9.Center or Anchor9.BottomCenter ? box.Width : box.Width + box.MarginX;
        var down = box.Anchor is Anchor9.MiddleLeft or Anchor9.Center or Anchor9.MiddleRight ? box.Height : box.Height + box.MarginY;
        var most = 100 * Math.Min(stageWidth / Math.Max(1, across), stageHeight / Math.Max(1, down));
        return box.ScalePct <= most ? box.ScalePct : Math.Floor(most);
    }
}
