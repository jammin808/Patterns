using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Patterns.Core.LowerThirds;
using Patterns.Core.Model;
using Patterns.Core.Services;

namespace Patterns.App.ViewModels;

/// <summary>
/// The designer's layouts: which one the stage shows and the boxes edit, and the edits that add, copy and remove one. The page's
/// buttons and the design's right-click menu both come through <see cref="EditLayout(LowerThirdDesign, string)"/>.
/// </summary>
public sealed partial class MainViewModel
{
    private LowerThirdShape _layoutShape;
    private ShowCollection<LowerThirdLayout>? _watchedLayouts;
    private ILowerThirdPlace? _watchedPlace;
    private (string DesignId, LowerThirdShape Shape)? _removeAsked;

    /// <summary>The shape of canvas the stage stands for. A desk setting: not in the show, not on the wire, kept when another design is chosen.</summary>
    public LowerThirdShape LayoutShape
    {
        get => _layoutShape;
        set
        {
            Set(ref _layoutShape, value);
            RefreshLayout();
        }
    }

    // The chips. One of them is always down: one goes up only when another is pressed.
    public bool LayoutIsWide { get => _layoutShape == LowerThirdShape.Wide; set => Chip(LowerThirdShape.Wide, value); }
    public bool LayoutIsSquare { get => _layoutShape == LowerThirdShape.Square; set => Chip(LowerThirdShape.Square, value); }
    public bool LayoutIsTall { get => _layoutShape == LowerThirdShape.Tall; set => Chip(LowerThirdShape.Tall, value); }

    private void Chip(LowerThirdShape shape, bool down)
    {
        if (down) LayoutShape = shape;
    }

    /// <summary>The selected design's own layout for the stage's shape; null for the main one, drawn there or edited.</summary>
    private LowerThirdLayout? ShownLayout => _selectedLowerThird is { } d ? LowerThirdLayouts.For(d, _layoutShape) : null;

    public bool HasSquareLayout => _selectedLowerThird is { } d && LowerThirdLayouts.For(d, LowerThirdShape.Square) is not null;
    public bool HasTallLayout => _selectedLowerThird is { } d && LowerThirdLayouts.For(d, LowerThirdShape.Tall) is not null;

    public string SquareChip => ChipOf(LowerThirdShape.Square, HasSquareLayout);
    public string TallChip => ChipOf(LowerThirdShape.Tall, HasTallLayout);

    private static string ChipOf(LowerThirdShape shape, bool own) => LowerThirdShapes.Word(shape).ToUpperInvariant() + (own ? "" : " · main");

    /// <summary>The design has a layout beside the main one.</summary>
    public bool HasLayouts => HasSquareLayout || HasTallLayout;

    /// <summary>What the DESIGN boxes edit: the design's own numbers on the wide stage, the shape's layout's on the others, and the main ones, to be read alone, where the shape has none.</summary>
    public ILowerThirdBox? SelectedBox => ShownLayout is { } layout ? layout : _selectedLowerThird;

    /// <summary>What the element's boxes edit, as <see cref="SelectedBox"/> has it.</summary>
    public ILowerThirdPlace? SelectedPlace => _selectedElement is { } e ? LowerThirdLayouts.PlaceOf(ShownLayout, e) : null;

    public bool CanEditBox => _selectedLowerThird is not null && (LayoutIsWide || ShownLayout is not null);

    public bool CanEditPlace => _selectedLowerThird is { } d && _selectedElement is { } e && Views.Controls.LowerThirdPreview.Movable(d, e, _layoutShape) is not null;

    /// <summary>The stage shows the main layout for want of the shape's own: ADD makes sense, and nothing else is to be edited.</summary>
    public bool LacksLayout => _selectedLowerThird is not null && !CanEditBox;

    /// <summary>The stage shows a layout of the shape's own: COPY FROM and REMOVE make sense.</summary>
    public bool EditsLayout => ShownLayout is not null;

    /// <summary>Said over the stage, and why its boxes are off; "" where they are on.</summary>
    public string LacksLayoutWords => LacksLayout ? $"No {LowerThirdShapes.Word(_layoutShape)} layout: {ScreensOf(_layoutShape)} draw this" : "";

    /// <summary>Why the element's boxes are off; "" where they are on.</summary>
    public string PlaceWords => LacksLayout ? LacksLayoutWords
        : _selectedElement is not null && _selectedLowerThird is not null && !CanEditPlace
            ? $"This element has no place in the {LowerThirdShapes.Word(_layoutShape)} layout and draws with its main numbers: COPY FROM gives it one" : "";

    private static string ScreensOf(LowerThirdShape shape) => shape == LowerThirdShape.Tall ? "portrait screens" : "square screens";

    public string AddLayoutText => $"ADD {LowerThirdShapes.Word(_layoutShape).ToUpperInvariant()} LAYOUT";

    /// <summary>What ADD does to the screens of the shape, with the size the title is then.</summary>
    public string AddLayoutTip
    {
        get
        {
            if (_selectedLowerThird is not { } d || LayoutIsWide) return "";
            var (width, height) = LowerThirdGeometry.StageOf(_layoutShape);
            var fitted = LowerThirdGeometry.FittedScalePct(d, _layoutShape);
            var share = Math.Round(fitted / (d.ScalePct * height / LowerThirdGeometry.ReferenceHeight) * 100);
            var size = share is > 99 and < 101 ? "at the size it is now" : string.Create(CultureInfo.InvariantCulture, $"at {share:0} % of the size it is now");
            var scale = fitted < d.ScalePct ? string.Create(CultureInfo.InvariantCulture, $" Its scale is {fitted:0} %, so that the box fits.") : "";
            return $"The main layout's numbers, to be moved and sized for {ScreensOf(_layoutShape)}. On a {width}x{height} screen the title is then drawn {size}.{scale} It changes screens on air at once unless EDIT SAFE is on, as every edit does.";
        }
    }

    /// <summary>The other shape has a layout to copy from.</summary>
    public bool CanCopyOther => EditsLayout && (_layoutShape == LowerThirdShape.Tall ? HasSquareLayout : HasTallLayout);

    public string CopyOtherText => $"COPY FROM {LowerThirdShapes.Word(OtherShape).ToUpperInvariant()}";

    private LowerThirdShape OtherShape => _layoutShape == LowerThirdShape.Tall ? LowerThirdShape.Square : LowerThirdShape.Tall;

    public string RemoveLayoutText => _removeAsked == (_selectedLowerThird?.Id ?? "", _layoutShape) ? "ON AIR — REMOVE?" : "REMOVE";

    private RelayCommand<string>? _layoutEditCommand;

    /// <summary>A button of the stage's shape: "add", "remove", "copy" from the main layout, or "copyother".</summary>
    public RelayCommand<string> LayoutEditCommand => _layoutEditCommand ??= new RelayCommand<string>(edit =>
    {
        if (_selectedLowerThird is not { } design || edit is null || LayoutIsWide) return;
        StatusMessage = edit == "copyother" ? CopyLayout(design, OtherShape, _layoutShape) : EditLayout(design, LayoutEdits.Of(edit, _layoutShape));
    });

    /// <summary>An edit of a design's layouts by its word (<see cref="LayoutEdits"/>), said in the desk's words. The stage follows when the design is the selected one.</summary>
    internal string EditLayout(LowerThirdDesign design, string edit)
    {
        var (verb, shape) = LayoutEdits.Parse(edit);
        var word = LowerThirdShapes.Word(shape);
        switch (verb)
        {
            case LayoutEdits.Add:
            {
                if (LowerThirdDesigner.AddLayout(design, shape) is not { } added) return $"'{design.Name}' has a {word} layout already.";
                Shown(design, shape);
                var scale = added.ScalePct < design.ScalePct ? string.Create(CultureInfo.InvariantCulture, $", at {added.ScalePct:0} % so that it fits") : "";
                return $"'{design.Name}' has a {word} layout: the main one's numbers{scale}. Move and size it on the {word} stage.";
            }
            case LayoutEdits.Copy:
                return CopyLayout(design, LowerThirdShape.Wide, shape);
            case LayoutEdits.Remove:
            {
                if (LowerThirdLayouts.For(design, shape) is null) return $"'{design.Name}' has no {word} layout.";
                if (design.IsOnAir && _removeAsked != (design.Id, shape))
                {
                    _removeAsked = (design.Id, shape);
                    Raise(nameof(RemoveLayoutText));
                    return $"'{design.Name}' is on air: remove again to take its {word} layout out{(_services.Sandbox.Active ? "" : ", on the screens too")}.";
                }
                LowerThirdDesigner.RemoveLayout(design, shape);
                Shown(design, shape);
                return $"'{design.Name}' has no {word} layout now: {ScreensOf(shape)} draw the main one.";
            }
            default:
                return $"The desk does not know '{edit}'.";
        }
    }

    private string CopyLayout(LowerThirdDesign design, LowerThirdShape from, LowerThirdShape to)
    {
        if (!LowerThirdDesigner.CopyLayout(design, from, to)) return $"'{design.Name}' has not both layouts: add the {LowerThirdShapes.Word(to)} one first.";
        Shown(design, to);
        return $"The {LowerThirdShapes.Word(to)} layout of '{design.Name}' has the {(from == LowerThirdShape.Wide ? "main" : LowerThirdShapes.Word(from))} one's numbers.";
    }

    /// <summary>The stage on the shape just edited, when it stands for that design.</summary>
    private void Shown(LowerThirdDesign design, LowerThirdShape shape)
    {
        _removeAsked = null;
        if (ReferenceEquals(design, _selectedLowerThird)) LayoutShape = shape;
    }

    /// <summary>The stage, the chips and the boxes as the design, the element and the chip are now. Every one of them ends here.</summary>
    private void RefreshLayout()
    {
        if (_removeAsked != (_selectedLowerThird?.Id ?? "", _layoutShape)) _removeAsked = null;
        Watch(_selectedLowerThird?.Layouts);
        Watch(SelectedPlace);
        foreach (var name in LayoutNames) Raise(name);
        RefreshElementName();
    }

    /// <summary>What a screen that is on makes of the selected design: no layout for its shape, or a box past its side; "" when there is nothing to say. Read when the page asks, and asked again at every publish.</summary>
    public string LowerThirdLayoutNote => _selectedLowerThird is { } d ? _services.Layouts.Report.For(d.Id) : "";

    private static readonly string[] LayoutNames =
    {
        nameof(LayoutIsWide), nameof(LayoutIsSquare), nameof(LayoutIsTall), nameof(HasSquareLayout), nameof(HasTallLayout), nameof(SquareChip), nameof(TallChip), nameof(HasLayouts),
        nameof(SelectedBox), nameof(SelectedPlace), nameof(CanEditBox), nameof(CanEditPlace), nameof(LacksLayout), nameof(EditsLayout), nameof(LacksLayoutWords), nameof(PlaceWords),
        nameof(AddLayoutText), nameof(AddLayoutTip), nameof(CanCopyOther), nameof(CopyOtherText), nameof(RemoveLayoutText), nameof(LowerThirdLayoutNote),
    };

    private void Watch(ShowCollection<LowerThirdLayout>? layouts)
    {
        if (ReferenceEquals(layouts, _watchedLayouts)) return;
        if (_watchedLayouts is not null) _watchedLayouts.CollectionChanged -= OnLayoutsChanged;
        if (layouts is not null) layouts.CollectionChanged += OnLayoutsChanged;
        _watchedLayouts = layouts;
    }

    private void OnLayoutsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshLayout();

    private void Watch(ILowerThirdPlace? place)
    {
        if (ReferenceEquals(place, _watchedPlace)) return;
        if (_watchedPlace is not null) _watchedPlace.PropertyChanged -= OnPlaceChanged;
        if (place is not null) place.PropertyChanged += OnPlaceChanged;
        _watchedPlace = place;
    }

    /// <summary>What fits a text to its box, in the layout the stage shows.</summary>
    private void OnPlaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ILowerThirdPlace.W) or nameof(ILowerThirdPlace.H) or nameof(ILowerThirdPlace.FontSizePx) or nameof(ILowerThirdPlace.Align) or nameof(ILowerThirdPlace.LineBreaks)) RefreshElementName();
    }
}
