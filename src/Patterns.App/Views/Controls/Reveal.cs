using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Patterns.App.Services;

namespace Patterns.App.Views.Controls;

/// <summary>
/// A part of a scrolled page that comes into view when something asks for it: <c>ctl:Reveal.Times="{Binding Opened}"</c>,
/// and each time the number moves the control is brought into view, after the page has laid it out. A page that is made by
/// the asking itself does it once it stands.
/// </summary>
public static class Reveal
{
    public static readonly AttachedProperty<int> TimesProperty = AvaloniaProperty.RegisterAttached<Control, int>("Times", typeof(Reveal));

    static Reveal() => TimesProperty.Changed.AddClassHandler<Control>((control, e) =>
    {
        if (e.NewValue is not int times || times == 0) return;
        if (control.IsLoaded) Show(control);
        else control.Loaded += OnLoaded;
    });

    public static int GetTimes(Control c) => c.GetValue(TimesProperty);

    public static void SetTimes(Control c, int value) => c.SetValue(TimesProperty, value);

    private static void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control control) return;
        control.Loaded -= OnLoaded;
        Show(control);
    }

    /// <summary>Behind the layout and whatever else asked for the view while the page was made.</summary>
    private static void Show(Control control) => UiThread.Post(() =>
    {
        if (control.IsEffectivelyVisible) control.BringIntoView();
    }, DispatcherPriority.Background);
}
