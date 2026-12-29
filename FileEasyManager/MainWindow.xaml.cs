using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FileEasyManager;

/// <summary>File manager interface for local browsing and interaction previews.</summary>
public partial class MainWindow : Window
{
    // -------------------- Navigation State --------------------
    private readonly record struct BrowseLocation(string Path, bool IsLocal = false);
    private BrowseLocation currentLocation = new("Home");
    private string currentPath => currentLocation.Path;
    private readonly Stack<BrowseLocation> back = new();
    private readonly Stack<BrowseLocation> forward = new();
    private int browseRequest;
    private string sortProperty = "Name";
    private ListSortDirection sortDirection = ListSortDirection.Ascending;

    // -------------------- Example data --------------------
    private readonly List<PreviewItem> samples =
    [
        new("Desktop", "C:\\", true), new("Downloads", "C:\\", true),
        new("Documents", "C:\\", true), new("Pictures", "C:\\", true),
        new("Music", "C:\\", true), new("Videos", "C:\\", true),
        new("ExampleFolder1", "C:\\Documents", true, 322122547200L),
        new("ExampleFolder2", "C:\\Documents", true,  314572800),
        new("ExampleFolder3", "C:\\Documents\\ExampleFolder1", true, 104857600),
        new("ExampleFolder4", "C:\\Documents\\ExampleFolder1", true, 104857600),
        new("ExampleFile1.docx", "C:\\Documents\\ExampleFolder1", false, 102400, new DateTime(2026, 10, 20)),
        new("ExampleFile2.docx", "C:\\Documents", false, 204800, new DateTime(2026, 10, 27)),
        new("ExampleFile3.pdf", "C:\\Documents", false, 307200, new DateTime(2026, 10, 22)),
        new("ExampleFile4.txt", "C:\\Documents", false, 409600, new DateTime(2026, 10, 25)),
        new("ExampleFile5.png", "C:\\Documents", false, 512000, new DateTime(2026, 10, 24)),
        new("ExampleFolder5", "D:\\", true), new("ExampleFolder6", "D:\\", true)
    ];

    // -------------------- Startup and Page Switching --------------------
    public MainWindow()
    {
        InitializeComponent();
        HomeDrives.ItemsSource = availableDrives;
        SidebarDrives.ItemsSource = availableDrives;
        Loaded += MainWindow_Loaded;
        detailsView = FileList.View as GridView;
        RecentFolders.ItemsSource = samples.Where(x => x.Folder && x.Parent != "This PC").Skip(6).Take(5).ToList();
        RecentFiles.ItemsSource = samples.Where(x => !x.Folder).Take(5).ToList();
        PinnedLocations.Add(samples.First(x => x.Name == "ExampleFolder1"));
        PinnedLocations.Add(samples.First(x => x.Name == "ExampleFolder5"));
        PinnedLocations.CollectionChanged += (_, _) => UpdateItemCount();
        ShowPage([]);
    }
    private Task NavigateAsync(BrowseLocation destination)
    {
        return LoadLocationAsync(destination, loaded =>
        {
            if (loaded.IsLocal == currentLocation.IsLocal &&
                string.Equals(loaded.Path, currentPath, StringComparison.OrdinalIgnoreCase)) return;

            back.Push(currentLocation);
            forward.Clear();
        });
    }

    /// <summary>Loads a location before changing the displayed page or its history.</summary>
    private async Task LoadLocationAsync(BrowseLocation destination, Action<BrowseLocation>? updateHistory = null)
    {
        int request = ++browseRequest;
        List<PreviewItem> items;

        try
        {
            if (destination.IsLocal)
            {
                destination = new BrowseLocation(Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination.Path)), true);
                Feedback.Text = "Loading " + destination.Path + "...";
                items = await Task.Run(() => FileSystemReader.ReadFolder(destination.Path)
                    .Select(item => new PreviewItem(
                        item.Name,
                        destination.Path,
                        item.IsFolder,
                        item.SizeBytes,
                        item.ModifiedAt,
                        item.FullPath))
                    .ToList());
            }
            else if (destination.Path == "This PC")
            {
                await RefreshDrivesAsync(showErrorDialog: true);
                items = availableDrives
                    .Select(drive => new PreviewItem(
                        drive.DisplayName,
                        "This PC",
                        true,
                        FullPath: drive.RootPath))
                    .ToList();
            }
            else
            {
                items = samples.Where(item => item.Parent == destination.Path).ToList();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (request != browseRequest) return;

            AddressBox.Text = currentPath;
            string message = $"Cannot open {destination.Path}.{Environment.NewLine}{Environment.NewLine}{ex.Message}";
            Feedback.Text = message;
            MessageBox.Show(this, message, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (request != browseRequest) return;

        updateHistory?.Invoke(destination);
        currentLocation = destination;
        ShowPage(items);
    }

    private void ShowPage(List<PreviewItem> items)
    {
        bool home = currentPath == "Home";
        HomeView.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        FolderView.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        FileToolbar.Visibility = Visibility.Visible;
        SortButton.IsEnabled = ViewButton.IsEnabled = !home;
        AddressBox.Text = currentPath;
        FolderTitle.Text = currentPath;
        FileList.ItemsSource = items;
        EmptyLabel.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BackButton.IsEnabled = back.Count > 0;
        ForwardButton.IsEnabled = forward.Count > 0;
        UpButton.IsEnabled = currentPath is not "Home" and not "This PC";
        ApplySort();
        UpdateSelection();
    }

    private readonly ObservableCollection<DriveDisplayItem> availableDrives = [];

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshDrivesAsync();
    }

    private async Task RefreshDrivesAsync(bool showErrorDialog = false)
    {
        try
        {
            var drives = await Task.Run(ReadAvailableDrives);
            availableDrives.Clear();

            foreach (var drive in drives)
                availableDrives.Add(drive);
            UpdateItemCount();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string message = "Cannot list drives: " + ex.Message;
            Feedback.Text = message;

            if (showErrorDialog)
                MessageBox.Show(this, message, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static List<DriveDisplayItem> ReadAvailableDrives()
    {
        var drives = new List<DriveDisplayItem>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                    continue;

                long totalBytes = drive.TotalSize;
                long freeBytes = drive.TotalFreeSpace;
                long usedBytes = Math.Max(0, totalBytes - freeBytes);
                int usedPercent = totalBytes == 0
                    ? 0
                    : (int)Math.Clamp(usedBytes * 100d / totalBytes, 0, 100);

                string volumeLabel = drive.VolumeLabel;
                string displayName = string.IsNullOrWhiteSpace(volumeLabel)
                    ? $"Local Disk ({drive.Name.TrimEnd('\\')})"
                    : $"{volumeLabel} ({drive.Name.TrimEnd('\\')})";

                drives.Add(new DriveDisplayItem(
                    drive.Name,
                    displayName,
                    usedPercent,
                    $"{FormatDriveSize(usedBytes)} used / {FormatDriveSize(totalBytes)} total"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }

        return drives;
    }

    private static string FormatDriveSize(long bytes)
    {
        const double gigabyte = 1024d * 1024 * 1024;

        return $"{bytes / gigabyte:0.##} GB";
    }

    private async void Drive_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path })
            await NavigateAsync(new BrowseLocation(path, IsLocal: true));
    }
    // -------------------- Navigation Buttons and Address Bar --------------------

    private async void Location_Click(object sender, RoutedEventArgs e) =>
        await OpenLocationAsync((Button)sender);

    private async Task OpenLocationAsync(Button button)
    {
        if (button.CommandParameter is string folderName)
        {
            string? path = KnownFolderPaths.GetPath(folderName);
            if (string.IsNullOrEmpty(path))
            {
                MessageBox.Show(this, $"The {folderName} folder is unavailable.",
                    "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            await NavigateAsync(new BrowseLocation(path, IsLocal: true));
            return;
        }

        await NavigateAsync(new BrowseLocation((string)button.Tag,
            button.DataContext is DriveDisplayItem or PreviewItem { FullPath: not null }));
    }

    private async void Back_Click(object sender, RoutedEventArgs e)
    {
        if (!back.TryPeek(out var destination)) return;

        await LoadLocationAsync(destination, _ =>
        {
            forward.Push(currentLocation);
            back.Pop();
        });
    }

    private async void Forward_Click(object sender, RoutedEventArgs e)
    {
        if (!forward.TryPeek(out var destination)) return;

        await LoadLocationAsync(destination, _ =>
        {
            back.Push(currentLocation);
            forward.Pop();
        });
    }

    private async void Up_Click(object sender, RoutedEventArgs e)
    {
        if (currentLocation.IsLocal)
        {
            string? parent = Path.GetDirectoryName(currentPath);
            await NavigateAsync(parent is null ? new BrowseLocation("This PC") : new BrowseLocation(parent, true));
        }
        else
        {
            var folder = samples.FirstOrDefault(item => item.Folder && item.Path == currentPath);
            if (folder is not null) await NavigateAsync(new BrowseLocation(folder.Parent));
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (currentPath == "Home")
        {
            await RefreshDrivesAsync(showErrorDialog: true);
            return;
        }

        await LoadLocationAsync(currentLocation);
    }

    private async void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;

        string input = AddressBox.Text.Trim();
        if (input.Length == 0) return;

        if (input.Equals("Home", StringComparison.OrdinalIgnoreCase))
            await NavigateAsync(new BrowseLocation("Home"));
        else if (input.Equals("This PC", StringComparison.OrdinalIgnoreCase))
            await NavigateAsync(new BrowseLocation("This PC"));
        else if (input.StartsWith('\\') || input.StartsWith('/') || (input.Length >= 2 && input[1] == ':'))
        {
            if (input.Length == 2 && input[1] == ':') input += '\\';

            if (!Path.IsPathFullyQualified(input))
            {
                ++browseRequest;
                AddressBox.Text = currentPath;
                Feedback.Text = "Enter a full folder path.";
                return;
            }

            await NavigateAsync(new BrowseLocation(input, true));
        }
        else
        {
            ++browseRequest;
            ShowConsolePreview();
        }
    }

    // -------------------- Selection and Opening --------------------
    private void Selection_Changed(object sender, SelectionChangedEventArgs e) => UpdateSelection();
    private void HomeSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (currentPath == "Home") UpdateItemCount();
    }

    private void UpdateSelection()
    {
        OpenButton.IsEnabled = FileList.SelectedItems.Count == 1;
        RenameButton.IsEnabled = CanRename;
        CopyButton.IsEnabled = CutButton.IsEnabled = MoveButton.IsEnabled = DeleteButton.IsEnabled = FileList.SelectedItems.Count > 0;
        UpdateItemCount();
    }

    private void UpdateItemCount()
    {
        int itemCount;
        int selectedCount;

        if (currentPath == "Home")
        {
            itemCount = HomeQuickAccess.Children.Count + PinnedLocations.Count + HomeDrives.Items.Count
                + RecentFolders.Items.Count + RecentFiles.Items.Count;
            selectedCount = RecentFolders.SelectedItems.Count + RecentFiles.SelectedItems.Count;
        }
        else
        {
            itemCount = FileList.Items.Count;
            selectedCount = FileList.SelectedItems.Count;
        }

        ItemCount.Text = $"{itemCount} {(itemCount == 1 ? "item" : "items")}";
        if (selectedCount > 0)
            ItemCount.Text += $" | Selected {selectedCount} {(selectedCount == 1 ? "item" : "items")}";
    }
    private async Task OpenItemAsync(PreviewItem? item)
    {
        if (item == null) return;
        if (item.Folder) await NavigateAsync(new BrowseLocation(item.Path, item.FullPath is not null));
        else Preview("Open " + item.Name);
    }
    private void Files_DoubleClick(object sender, MouseButtonEventArgs e) => Recent_DoubleClick(sender, e);
    private async void Recent_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        var list = (ListView)sender;
        if (Keyboard.FocusedElement is TextBox editor && list.IsAncestorOf(editor)) return;
        if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is ListViewItem { DataContext: PreviewItem item })
            await OpenItemAsync(item);
    }
    private async void FileMenu_Opening(object sender, ContextMenuEventArgs e)
    {
        var list = (ListView)sender;
        if (e.Source is TextBox) return;
        var items = list.SelectedItems.Cast<PreviewItem>().ToArray();
        if (items.Length == 0)
        {
            e.Handled = true;
            var background = (ContextMenu)FindResource("BackgroundMenu");
            background.PlacementTarget = list;
            background.IsOpen = true;
            return;
        }
        if (items.Any(item => item.FullPath == null)) return;

        e.Handled = true;
        var point = list.PointToScreen(Mouse.GetPosition(list));
        if (e.CursorLeft == -1 && e.CursorTop == -1 &&
            list.ItemContainerGenerator.ContainerFromItem(items[0]) is ListViewItem row)
            point = row.PointToScreen(new Point(8, row.ActualHeight));

        var paths = items.Select(item => item.Path).ToArray();
        bool folders = items.All(item => item.Folder);
        bool pinned = paths.All(path => PinnedLocations.Any(pin => pin.Path == path));
        var location = currentLocation;
        int request = browseRequest;
        try
        {
            var command = ShellContextMenu.Show(this, point, paths, folders, pinned, list == FileList && CanRename);
            switch (command)
            {
                case ShellContextMenu.Command.OpenFolder:
                    await OpenItemAsync(items[0]);
                    break;
                case ShellContextMenu.Command.Pin:
                    PinFolders(items);
                    break;
                case ShellContextMenu.Command.Unpin:
                    foreach (var pin in PinnedLocations.Where(pin => paths.Contains(pin.Path)).ToList())
                        PinnedLocations.Remove(pin);
                    break;
                case ShellContextMenu.Command.ClosePrograms:
                    ShowCloseProgramsPreview(items[0]);
                    break;
                case ShellContextMenu.Command.QuickMove:
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Quick Move (preview)" };
                    foreach (var pin in PinnedLocations.Where(pin => pin.FullPath != null))
                        picker.CustomPlaces.Add(new Microsoft.Win32.FileDialogCustomPlace(pin.Path));
                    if (picker.ShowDialog(this) == true)
                        MessageBox.Show(this, $"Preview only. Move {items.Length} item(s) to {picker.FolderName}", "Quick Move");
                    break;
                case ShellContextMenu.Command.Rename:
                    if (request == browseRequest && ReferenceEquals(FileList.SelectedItem, items[0])) BeginRename();
                    break;
                case ShellContextMenu.Command.Invoked:
                    if (request == browseRequest && IsLoaded)
                        await LoadLocationAsync(location);
                    break;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Win32Exception
            or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            MessageBox.Show(this, ex.Message, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }


    private void List_RightClick(object sender, MouseButtonEventArgs e)
    {
        var list = (ListView)sender;
        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListViewItem;
        if (row == null) list.UnselectAll();
        else if (!row.IsSelected) { list.UnselectAll(); row.IsSelected = true; }
    }

    // ------------------------- Column Sorting --------------------------------------------------------
    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Column == null) return;
        string property = header.Column.Header.ToString() switch { "Type" => "Type", "Date modified" => "ModifiedDate", "Size" => "Bytes", _ => "Name" };
        sortDirection = property == sortProperty && sortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        sortProperty = property; ApplySort();
    }
    /// <summary>Sorts folders before files, then applies the selected property and direction.</summary>
    private void ApplySort()
    {
        var view = CollectionViewSource.GetDefaultView(FileList.ItemsSource);
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new SortDescription("Folder", ListSortDirection.Descending));
        view.SortDescriptions.Add(new SortDescription(sortProperty, sortDirection));
        string label = sortProperty switch { "ModifiedDate" => "Date modified", "Bytes" => "Size", _ => sortProperty };
        SortLabel.Text = $"{label} {(sortDirection == ListSortDirection.Ascending ? "↑" : "↓")}";
        UpdateSortChecks();
    }

    // -------------------- UI Action Previews - No File Operations --------------------
    private void Preview(string action) => MessageBox.Show(this, action + " is not implemented in this example.", "FileEasyManager");
    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        string action = (string)((Button)sender).Tag;
        if (action == "Open") await OpenItemAsync(FileList.SelectedItem as PreviewItem);
        else if (action == "Rename") BeginRename();
        else Preview(action);
    }
    private async void Menu_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem item || item.HasItems) return;
        string action = item.Tag as string ?? item.Header.ToString()!;
        var list = ((ContextMenu)sender).PlacementTarget as ListView ?? FileList;
        if (action == "Pin") PinFolders(list?.SelectedItems.Cast<PreviewItem>() ?? []);
        else if (action == "ClosePrograms") ShowCloseProgramsPreview(list?.SelectedItem as PreviewItem);
        else if (action == "Open") await OpenItemAsync(list?.SelectedItem as PreviewItem);
        else if (action == "Refresh") Refresh_Click(sender, e);
        else Preview(action);
    }
    private async void LocationMenu_Click(object sender, RoutedEventArgs e)
    {
        if (((ContextMenu)sender).PlacementTarget is not Button button) return;
        if (e.OriginalSource is MenuItem { Tag: "Pin" }) PinFolders(GetLocationMenuFolders(button));
        else if (e.OriginalSource is MenuItem { Tag: "ClosePrograms" }) ShowCloseProgramsPreview(GetLocationMenuFolders(button).FirstOrDefault());
        else await OpenLocationAsync(button);
    }
    private async void Files_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            BeginRename();
            return;
        }
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        await OpenItemAsync(FileList.SelectedItem as PreviewItem);
    }
}

// -------------------- Simple Display Model --------------------
/// <summary>Stores the name, parent location and display properties of a file or folder.</summary>
public record PreviewItem(string Name, string Parent, bool Folder, long? Bytes = 0, DateTime? ModifiedAt = null, string? FullPath = null)
{
    public string Path => FullPath ?? (Parent == "This PC" ? Name + "\\" : Parent.TrimEnd('\\') + "\\" + Name);
    public string Type => Folder ? "File folder" : System.IO.Path.GetExtension(Name) + " file";
    public DateTime ModifiedDate => ModifiedAt ?? new DateTime(2026, 10, 27, 10, 30, 0);
    public string Modified => ModifiedDate.ToString("dd MMM yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public string SizeText => Folder ? "—" : SizeWithFolders;

    public string SizeWithFolders => Bytes is long bytes ? FormatSize(bytes) : "—";

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return $"{bytes / (1024d * 1024 * 1024):0.##} GB";

        if (bytes >= 1024L * 1024)
            return $"{bytes / (1024d * 1024):0.##} MB";

        if (bytes >= 1024L)
            return $"{bytes / 1024d:0.##} KB";

        return $"{bytes} B";
    }
}
