using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace FileEasyManager;

public partial class MainWindow
{
    // -------------------- Pinned folders --------------------
    public ObservableCollection<FileItem> PinnedLocations { get; } = [];

    // -------------------- Add pins --------------------
    /// <summary>Adds folders to the shared pinned list without duplicates; pins last for the current session.</summary>
    private void PinFolders(IEnumerable<FileItem> folders)
    {
        int added = 0;
        foreach (var folder in folders.Where(x => x.IsFolder))
        {
            if (PinnedLocations.Any(x => x.FullPath == folder.FullPath)) continue;
            PinnedLocations.Add(folder);
            added++;
        }
        Feedback.Text = added > 0 ? $"Pinned {added} folder(s)." : "No new folders to pin.";
    }

    // -------------------- Remove pins --------------------
    private void Unpin_Click(object sender, RoutedEventArgs e)
    {
        if (((ContextMenu)sender).PlacementTarget is not Button { DataContext: FileItem folder }) return;
        if (e.OriginalSource is MenuItem { Tag: "ClosePrograms" }) { ShowCloseProgramsPreview(folder); return; }
        PinnedLocations.Remove(folder);
        Feedback.Text = "Unpinned " + folder.DisplayName + ".";
    }

    // -------------------- Context menu --------------------
    private IEnumerable<FileItem> GetLocationMenuFolders(Button button)
    {
        if (button.CommandParameter is not string folderName)
            return button.DataContext is DriveDisplayItem drive
                ? [FileItem.FromFolder(drive.RootPath, drive.DisplayName)]
                : [];

        string? path = KnownFolderPaths.GetPath(folderName);
        if (string.IsNullOrEmpty(path))
            return [];

        return [FileItem.FromFolder(path, folderName)];
    }

    private void PinMenu_Opened(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        var pin = menu.Items.OfType<MenuItem>().FirstOrDefault(x => x.Tag as string == "Pin");
        if (pin == null) return;
        IEnumerable<FileItem> folders = menu.PlacementTarget switch
        {
            ListView list => list.SelectedItems.Cast<FileItem>(),
            Button button => GetLocationMenuFolders(button),
            _ => []
        };
        var selection = folders.ToArray();
        var close = menu.Items.OfType<MenuItem>().FirstOrDefault(x => x.Tag as string == "ClosePrograms");
        if (close != null) close.Visibility = selection.Length == 1 && selection[0].IsFolder ? Visibility.Visible : Visibility.Collapsed;
        pin.IsEnabled = selection.Any(x => x.IsFolder && !PinnedLocations.Any(p => p.FullPath == x.FullPath));
    }
}
