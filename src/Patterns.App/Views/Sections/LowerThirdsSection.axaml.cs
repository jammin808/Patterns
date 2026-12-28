using Avalonia.Controls;
using Avalonia.Interactivity;
using Patterns.App.ViewModels;
using Patterns.App.Views.Controls;
using Patterns.Core.Menus;

namespace Patterns.App.Views.Sections;

public partial class LowerThirdsSection : UserControl
{
    public LowerThirdsSection()
    {
        InitializeComponent();
        TypingHold.On(PageScroll);
        Loaded += OnLoaded;
    }

    /// <summary>The selected title's own right-click menu, open at its other releases.</summary>
    private void OnOtherRelease(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !Menus.Prepare(button) || Menus.FlyoutOf(button) is not { Content: DeskMenuControl { DataContext: DeskMenuVm menu } } flyout) return;
        menu.Find(DeskMenus.ReleaseEdit)?.ChooseCommand.Execute(null);
        flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
        flyout.ShowAt(button);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.RefreshLowerThirdFiles();
        vm.SelectedLowerThird ??= vm.State.LowerThirds.Designs.FirstOrDefault();
    }
}
