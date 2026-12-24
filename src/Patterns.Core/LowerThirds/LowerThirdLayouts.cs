using System.ComponentModel;
using System.Text.Json.Serialization;
using Patterns.Core.Model;

namespace Patterns.Core.LowerThirds;

/// <summary>The shape of a canvas, as far as a lower third is laid out for it. Wide is the first member: a word this build does not know reads as Wide, and a layout of Wide is never drawn.</summary>
public enum LowerThirdShape
{
    /// <summary>5:4 and wider, any strip and any span. The design's own numbers are its wide layout.</summary>
    Wide,
    Square,
    /// <summary>4:5 and narrower.</summary>
    Tall,
}

/// <summary>Which shape a canvas is.</summary>
public static class LowerThirdShapes
{
    /// <summary>The shapes a design can hold a layout of its own for.</summary>
    public static IReadOnlyList<LowerThirdShape> Extra { get; } = new[] { LowerThirdShape.Square, LowerThirdShape.Tall };

    /// <summary>The shape of a canvas of this size, in whole numbers. The two bounds mirror each other: a canvas turned on its side goes from wide to tall and back, or stays square. A canvas of no size is wide.</summary>
    public static LowerThirdShape Of(int width, int height)
    {
        if (width <= 0 || height <= 0) return LowerThirdShape.Wide;
        if (5L * width <= 4L * height) return LowerThirdShape.Tall;
        return 4L * width >= 5L * height ? LowerThirdShape.Wide : LowerThirdShape.Square;
    }

    /// <summary>"wide", "square", "tall": the word in the desk's sentences and on the wire.</summary>
    public static string Word(LowerThirdShape shape) => shape switch
    {
        LowerThirdShape.Square => "square",
        LowerThirdShape.Tall => "tall",
        _ => "wide",
    };
}

/// <summary>Where a design's box sits and how large it is: a design's own six numbers, or those of one of its layouts.</summary>
public interface ILowerThirdBox : INotifyPropertyChanged
{
    double Width { get; set; }
    double Height { get; set; }
    Anchor9 Anchor { get; set; }
    double MarginX { get; set; }
    double MarginY { get; set; }
    double ScalePct { get; set; }
}

/// <summary>Where an element sits inside the box and how large its words are: the element's own numbers, or its place in one of the layouts.</summary>
public interface ILowerThirdPlace : INotifyPropertyChanged
{
    double X { get; set; }
    double Y { get; set; }
    double W { get; set; }
    double H { get; set; }
    double FontSizePx { get; set; }
    LowerThirdAlign Align { get; set; }
    int LineBreaks { get; set; }
}

/// <summary>One element's place in one layout. Everything else about the element is the element's, in every layout.</summary>
public sealed class LowerThirdPlace : Observable, ILowerThirdPlace
{
    private string _elementId = "";
    private double _x;
    private double _y;
    private double _w = 400;
    private double _h = 80;
    private double _fontSizePx = 48;
    private LowerThirdAlign _align = LowerThirdAlign.Left;
    private int _lineBreaks;

    /// <summary>The <see cref="LowerThirdElement.Id"/> this is the place of.</summary>
    public string ElementId { get => _elementId; set => Set(ref _elementId, value ?? ""); }

    public double X { get => _x; set => Set(ref _x, Math.Clamp(value, -4096, 8192)); }
    public double Y { get => _y; set => Set(ref _y, Math.Clamp(value, -4096, 8192)); }
    public double W { get => _w; set => Set(ref _w, Math.Clamp(value, 1, 8192)); }
    public double H { get => _h; set => Set(ref _h, Math.Clamp(value, 1, 8192)); }
    public double FontSizePx { get => _fontSizePx; set => Set(ref _fontSizePx, Math.Clamp(value, 6, 600)); }
    public LowerThirdAlign Align { get => _align; set => Set(ref _align, value); }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LineBreaks { get => _lineBreaks; set => Set(ref _lineBreaks, Math.Clamp(value, 0, LowerThirdLayouts.MostLineBreaks)); }
}

/// <summary>A design laid out again for square or for tall canvases: the box and every element's place in it. Words, colours, motion and pictures stay the design's.</summary>
public sealed class LowerThirdLayout : Observable, ILowerThirdBox
{
    private LowerThirdShape _shape;
    private double _width = 960;
    private double _height = 220;
    private Anchor9 _anchor = Anchor9.BottomLeft;
    private double _marginX = 60;
    private double _marginY = 60;
    private double _scalePct = 100;
    private ShowCollection<LowerThirdPlace> _places = new();

    public LowerThirdShape Shape { get => _shape; set => Set(ref _shape, value); }

    public double Width { get => _width; set => Set(ref _width, Math.Clamp(value, 40, 8192)); }
    public double Height { get => _height; set => Set(ref _height, Math.Clamp(value, 20, 4320)); }
    public Anchor9 Anchor { get => _anchor; set => Set(ref _anchor, value); }
    public double MarginX { get => _marginX; set => Set(ref _marginX, Math.Clamp(value, -2048, 4096)); }
    public double MarginY { get => _marginY; set => Set(ref _marginY, Math.Clamp(value, -2048, 4096)); }

    /// <summary>On top of the canvas scale: 100 = the layout's own size on its shape's stage (<see cref="LowerThirdGeometry.StageOf"/>).</summary>
    public double ScalePct { get => _scalePct; set => Set(ref _scalePct, Math.Clamp(value, 10, 400)); }

    /// <summary>Asked for through <see cref="LowerThirdLayouts"/>: a file made by hand may hold a null here, or in the list.</summary>
    public ShowCollection<LowerThirdPlace> Places { get => _places; set => Set(ref _places, value); }
}

/// <summary>
/// Which of a design's layouts a canvas draws, and which numbers an element has in it. Every reader asks here, so a file made
/// by hand or by a newer build means one thing to all of them: the first layout of a shape counts and one of Wide never does,
/// the first place of an element counts, a place of nobody is not looked at, and an element with no place has its own numbers.
/// A layout, a place or a list of places that such a file holds as null is one that is not there.
/// Asked for every element on every frame: nothing here allocates.
/// </summary>
public static class LowerThirdLayouts
{
    /// <summary>The most breaks a text is given: three lines.</summary>
    public const int MostLineBreaks = 2;

    /// <summary>The design's own layout for a shape; null when it has none and draws its main one, the design's own numbers.</summary>
    public static LowerThirdLayout? For(LowerThirdDesign design, LowerThirdShape shape)
    {
        if (shape == LowerThirdShape.Wide || design.Layouts is not { } layouts) return null;
        for (var i = 0; i < layouts.Count; i++)
        {
            if (layouts[i] is { } layout && layout.Shape == shape) return layout;
        }
        return null;
    }

    /// <summary>The shapes a design has a layout of its own for; null when it has none.</summary>
    public static IReadOnlyList<LowerThirdShape>? ShapesOf(LowerThirdDesign design)
        => design.Layouts is null ? null : LowerThirdShapes.Extra.Where(s => For(design, s) is not null).ToList() is { Count: > 0 } shapes ? shapes : null;

    /// <summary>The layout a canvas of this size draws; null for the main one.</summary>
    public static LowerThirdLayout? On(LowerThirdDesign design, int width, int height)
        => design.Layouts is null ? null : For(design, LowerThirdShapes.Of(width, height));

    /// <summary>The element's place in a layout; null when the layout has none for it.</summary>
    public static LowerThirdPlace? OwnPlaceOf(LowerThirdLayout layout, LowerThirdElement element)
    {
        if (layout.Places is not { } places) return null;
        for (var i = 0; i < places.Count; i++)
        {
            if (places[i] is { } place && place.ElementId == element.Id) return place;
        }
        return null;
    }

    /// <summary>The numbers an element is drawn with in a layout; its own in the main one (null), and where the layout has no place for it.</summary>
    public static ILowerThirdPlace PlaceOf(LowerThirdLayout? layout, LowerThirdElement element)
        => layout is null ? element : (ILowerThirdPlace?)OwnPlaceOf(layout, element) ?? element;
}
