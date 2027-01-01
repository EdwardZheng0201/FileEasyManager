using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace FileEasyManager;

public partial class MainWindow
{
    // -------------------- Toolbar menus --------------------
    private GridView? detailsView;
    private string viewMode = "Details";
    private void ToolbarMenu_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    // -------------------- Sorting --------------------
    // Shares ApplySort with the column header handler.
    private void SortMenu_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem { Tag: string value }) return;
        if (value is "Ascending" or "Descending")
            sortDirection = Enum.Parse<ListSortDirection>(value);
        else sortProperty = value;
        ApplySort();
    }
    private void UpdateSortChecks()
    {
        foreach (var item in SortButton.ContextMenu.Items.OfType<MenuItem>())
            item.IsChecked = (string)item.Tag == sortProperty || (string)item.Tag == sortDirection.ToString();
    }

    private FileVisibility fileVisibility = FileVisibility.FromWindows();

    private void UpdateVisibilityChecks()
    {
        foreach (var item in ViewButton.ContextMenu.Items.OfType<MenuItem>())
        {
            if (item.Tag as string == "HiddenItems") item.IsChecked = fileVisibility.ShowHidden;
            if (item.Tag as string == "ProtectedFiles") item.IsChecked = fileVisibility.ShowProtected;
        }
    }

    private void ChangeVisibility(string option, bool show)
    {
        fileVisibility = option == "HiddenItems"
            ? new FileVisibility(show, show && fileVisibility.ShowProtected)
            : new FileVisibility(show || fileVisibility.ShowHidden, show);
        UpdateVisibilityChecks();
        if (FileList.ItemsSource is List<FileItem> items)
            ReplaceFileList(items, CaptureViewState());
    }

    // -------------------- View modes --------------------
    private void ViewMenu_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem { Tag: string mode }) return;
        if (mode is "HiddenItems" or "ProtectedFiles")
        {
            ChangeVisibility(mode, ((MenuItem)e.OriginalSource).IsChecked);
            return;
        }
        if (mode == "FolderSizes")
        {
            var menuItem = (MenuItem)e.OriginalSource;

            SizeColumn.DisplayMemberBinding = new Binding
            {
                Converter = (FileItemFormatter)FindResource("FileItemFormatter"),
                ConverterParameter = menuItem.IsChecked ? "SizeWithFolders" : "Size"
            };

            return;
        }
        viewMode = mode;
        FileList.View = null;
        FileList.ItemTemplate = null;
        if (mode == "Details")
        {
            FileList.ItemsPanel = (ItemsPanelTemplate)FindResource("RowsPanel");
            FileList.View = detailsView;
        }
        else
        {
            FileList.ItemTemplate = (DataTemplate)FindResource((mode == "List" ? "Small" : mode) + "Template");
            FileList.ItemsPanel = (ItemsPanelTemplate)FindResource(mode == "List" ? "ListPanel" : "IconsPanel");
        }
        ScrollViewer.SetHorizontalScrollBarVisibility(FileList, mode is "List" or "Details" ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(FileList, mode == "List" ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
        foreach (var item in ViewButton.ContextMenu.Items.OfType<MenuItem>())
        {
            if (item.Tag is "FolderSizes" or "HiddenItems" or "ProtectedFiles") continue;

            item.IsChecked = (string)item.Tag == viewMode;
        }
        Feedback.Text = "View: " + ((MenuItem)e.OriginalSource).Header;
    }
}
