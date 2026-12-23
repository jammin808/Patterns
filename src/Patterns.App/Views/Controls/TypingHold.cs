using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Patterns.App.Views.Controls;

/// <summary>
/// The box being typed into keeps its place on a scrolled page: a finding, a tally or a line of words that comes, goes or wraps
/// above it is taken up by the page's scroll. A box alone is held, never a row: a row moves with its own list's scroll, which the
/// page must not follow. Nor is a box in a popup: its focus is heard by the page, and it is not on it. A page asks for the hold
/// (<see cref="On"/>), and it is the scroll's alone: a page that fits its view has nothing to scroll, and the box moves on it.
/// </summary>
public sealed class TypingHold
{
    private readonly ScrollViewer _page;
    private TextBox? _box;
    private double _stood;                                    // where the box stood in the page's content, as it was last laid out

    private TypingHold(ScrollViewer page)
    {
        _page = page;
        page.GotFocus += (_, e) => Hold(e.Source as TextBox);
        page.LostFocus += (_, _) => Hold(null);
    }

    /// <summary>Holds the boxes of this page for as long as the page lives.</summary>
    public static void On(ScrollViewer page) => _ = new TypingHold(page);

    private void Hold(TextBox? box)
    {
        if (box is not null && !_page.IsVisualAncestorOf(box)) box = null;
        if (ReferenceEquals(_box, box)) return;
        if (_box is not null)
        {
            _page.LayoutUpdated -= HoldAtTheTop;
            _page.UnregisterAnchorCandidate(_box);
        }
        _box = box;
        if (box is null) return;
        _page.RegisterAnchorCandidate(box);
        _stood = PlaceOf(box);
        _page.LayoutUpdated += HoldAtTheTop;
    }

    /// <summary>
    /// The scroll holds its anchor only once it has left the top. At the top, a box in view that was pushed down is followed by the
    /// scroll here, and from then on the anchor has it. A box that rises there has nothing to be held by: the page is at its start.
    /// </summary>
    private void HoldAtTheTop(object? sender, EventArgs e)
    {
        if (_box is null) return;
        var (was, now) = (_stood, PlaceOf(_box));
        _stood = now;
        if (_page.Offset.Y > 0 || was >= _page.Viewport.Height) return;
        if (now > was) _page.Offset = new Vector(_page.Offset.X, now - was);
    }

    /// <summary>How far down the page's content a box stands, wherever the scroll is; not a number for one no longer on the page.</summary>
    private double PlaceOf(Visual box) => _page.Content is Visual content && box.TranslatePoint(default, content) is { } at ? at.Y : double.NaN;
}
