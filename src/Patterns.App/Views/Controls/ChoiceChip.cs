using Avalonia.Controls.Primitives;

namespace Patterns.App.Views.Controls;

/// <summary>A chip of a row where one is always down: a press on the one that is down leaves it so, by the mouse and by the keys.</summary>
public sealed class ChoiceChip : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void Toggle()
    {
        if (IsChecked != true) base.Toggle();
    }
}
