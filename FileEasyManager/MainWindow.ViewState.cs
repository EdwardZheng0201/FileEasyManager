using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FileEasyManager;

public partial class MainWindow
{
    private bool restoringView;

    private ScrollViewer? FileScrollViewer()
    {
        DependencyObject element = FileList;
        while (VisualTreeHelper.GetChildrenCount(element) > 0)
        {
            element = VisualTreeHelper.GetChild(element, 0);
            if (element is ScrollViewer viewer) return viewer;
        }
        return null;
    }

    private static ScrollContentPresenter? Viewport(ScrollViewer? viewer) =>
        viewer?.Template.FindName("PART_ScrollContentPresenter", viewer) as ScrollContentPresenter;

    private FileViewState CaptureViewState()
    {
        var selected = FileList.SelectedItems.Cast<FileItem>()
            .Select(item => item.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var focused = Keyboard.FocusedElement is DependencyObject source
            ? ItemsControl.ContainerFromElement(FileList, source) as ListViewItem : null;
        var viewer = FileScrollViewer();
        var viewport = Viewport(viewer);
        var hit = viewport?.InputHitTest(new Point(2, 2)) as DependencyObject;
        var first = hit == null ? null : ItemsControl.ContainerFromElement(FileList, hit) as ListViewItem;
        var point = first?.TranslatePoint(new Point(), viewport) ?? default;

        return new FileViewState(selected, FileList.IsKeyboardFocusWithin,
            (focused?.Content as FileItem)?.FullPath,
            focused == null ? -1 : FileList.ItemContainerGenerator.IndexFromContainer(focused),
            (first?.Content as FileItem)?.FullPath,
            viewer?.HorizontalOffset ?? 0, viewer?.VerticalOffset ?? 0, point.X, point.Y);
    }

    private void ReplaceFileList(List<FileItem> items, FileViewState? state, string? renamedPath = null)
    {
        restoringView = true;
        try
        {
            FileList.UnselectAll();
            FileList.ItemsSource = items;
            ApplySort();
            EmptyLabel.Text = items.Count == 0 ? "This folder is empty." : "No visible items.";
            EmptyLabel.Visibility = FileList.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (state != null) RestoreViewState(state, renamedPath);
        }
        finally
        {
            restoringView = false;
            UpdateSelection();
        }
    }

    private void RestoreViewState(FileViewState state, string? renamedPath)
    {
        HashSet<string> selected = renamedPath == null ? state.SelectedPaths : [renamedPath];

        int anchor = -1;
        int focus = -1;
        for (int i = 0; i < FileList.Items.Count; i++)
        {
            var item = (FileItem)FileList.Items[i];
            if (selected.Contains(item.FullPath)) FileList.SelectedItems.Add(item);
            if (item.FullPath.Equals(state.FirstVisiblePath, StringComparison.OrdinalIgnoreCase)) anchor = i;
            if (item.FullPath.Equals(renamedPath ?? state.FocusedPath, StringComparison.OrdinalIgnoreCase)) focus = i;
        }

        if (renamedPath != null && focus >= 0)
            FileList.ScrollIntoView(FileList.Items[focus]);
        else
            RestoreScrollPosition(state, anchor);

        if (state.HadKeyboardFocus) RestoreFocus(state, focus);
    }

    private void RestoreFocus(FileViewState state, int focus)
    {
        FileList.UpdateLayout();
        if (focus < 0) focus = Math.Min(state.FocusedIndex, FileList.Items.Count - 1);
        var viewport = Viewport(FileScrollViewer());
        if (viewport != null && focus >= 0 &&
            FileList.ItemContainerGenerator.ContainerFromIndex(focus) is ListViewItem row)
        {
            var bounds = new Rect(row.TranslatePoint(new Point(), viewport), row.RenderSize);
            if (bounds.IntersectsWith(new Rect(viewport.RenderSize)))
            {
                row.Focus();
                return;
            }
        }
        FileList.Focus();
    }

    private void RestoreScrollPosition(FileViewState state, int anchor)
    {
        var viewer = FileScrollViewer();
        if (viewer == null) return;

        double x = state.HorizontalOffset;
        double y = state.VerticalOffset;
        if (anchor >= 0 && viewMode == "Details" && viewer.CanContentScroll)
            y = anchor;
        else if (anchor >= 0)
        {
            FileList.UpdateLayout();
            if (FileList.ItemContainerGenerator.ContainerFromIndex(anchor) is ListViewItem row &&
                Viewport(viewer) is { } viewport)
            {
                var point = row.TranslatePoint(new Point(), viewport);
                if (viewMode == "List") x = viewer.HorizontalOffset + point.X - state.AnchorX;
                else y = viewer.VerticalOffset + point.Y - state.AnchorY;
            }
        }
        viewer.ScrollToHorizontalOffset(x);
        viewer.ScrollToVerticalOffset(y);
    }
}