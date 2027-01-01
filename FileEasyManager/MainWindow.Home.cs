using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FileEasyManager;

public partial class MainWindow
{
    private ListBox[] HomeLists => [HomeQuickAccess, HomePins, HomeDrives, RecentFolders, RecentFiles];

    private ListBox? ActiveList => currentLocation.Kind == LocationKind.Home
        ? HomeLists.FirstOrDefault(list => list.SelectedItems.Count > 0)
        : FileList;

    private void ClearHomeSelection(ListBox? except = null)
    {
        foreach (var list in HomeLists)
            if (list != except && list.SelectedItems.Count > 0) list.UnselectAll();
    }

    private void HomeSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (currentLocation.Kind != LocationKind.Home) return;
        if (e.AddedItems.Count > 0) ClearHomeSelection((ListBox)sender);
        UpdateSelection();
    }

    private void HomeLocations_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        HomeView.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = Mouse.MouseWheelEvent
        });
    }

    private void Home_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        for (var node = e.OriginalSource as Visual; node != null && node != HomeView;
             node = VisualTreeHelper.GetParent(node) as Visual)
        {
            if (node is ListBoxItem or ScrollBar or GridViewColumnHeader) return;
        }
        ClearHomeSelection();
    }

    private static object? LocationValue(FrameworkElement element) =>
        element is Button button ? button.CommandParameter : element.DataContext;
}
