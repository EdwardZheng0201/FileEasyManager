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
    private readonly NavigationService navigation = new();
    private BrowseLocation currentLocation => navigation.Current;
    private string currentPath => currentLocation.Path;
    private int skippedItems;
    private string sortProperty = nameof(FileItem.DisplayName);
    private ListSortDirection sortDirection = ListSortDirection.Ascending;

    // -------------------- Startup and Page Switching --------------------
    public MainWindow()
    {
        InitializeComponent();
        HomeQuickAccess.ItemsSource = new[] { "Desktop", "Downloads", "Documents", "Pictures", "Music", "Videos" };
        Loaded += MainWindow_Loaded;
        Activated += Window_Activated;
        refreshTimer.Tick += AutomaticRefresh_Tick;
        detailsView = FileList.View as GridView;
        UpdateVisibilityChecks();
        PinnedLocations.CollectionChanged += (_, _) => UpdateItemCount();
        ShowPage([]);
    }

    private Task NavigateAsync(BrowseLocation destination) => LoadLocationAsync(navigation.Open(destination));

    /// <summary>Loads a location before changing the displayed page or its history.</summary>
    private async Task LoadLocationAsync(NavigationService.Request? request,
        bool preserveView = false, string? renamedPath = null, bool automatic = false)
    {
        if (request == null) return;
        var destination = request.Destination;
        bool switchWatcher = destination.FolderPath != directoryWatcher?.Path || directoryWatcher?.Available == false;
        DirectoryWatcher? next = null;
        var renameSelection = renamedPath == null ? null : FileList.SelectedItem;
        List<FileItem> items;
        int skipped = 0;

        try
        {
            if (destination.IsLocal)
            {
                if (!automatic) Feedback.Text = "Loading " + destination.Path + "...";
                if (switchWatcher)
                {
                    next = await Task.Run(() => StartWatching(destination.Path), request.Token);
                    request.Token.ThrowIfCancellationRequested();
                }
                else
                {
                    ResetRefreshTimer();
                    directoryWatcher?.Acknowledge();
                }
                var result = await FileSystemReader.ReadFolderAsync(destination.Path, request.Token);
                items = result.Items;
                skipped = result.Skipped;
            }
            else if (destination.Kind == LocationKind.ThisPC)
            {
                if (!await RefreshDrivesAsync(request.Version)) return;
                items = DriveRows();
            }
            else
            {
                items = [];
            }

            if (automatic && InteractionActive)
            {
                if (navigation.TryFinishRead(request)) refreshTimer.Start();
                return;
            }
            if (!navigation.TryCommit(request)) return;
            if (switchWatcher)
            {
                SetDirectoryWatcher(next);
                next = null;
            }
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            if (request.Version != navigation.Version) return;
            if (automatic)
            {
                navigation.TryFinishRead(request);
                retryRefresh = true;
                Feedback.Text = $"Cannot refresh {destination.Path}. {ex.Message}";
                return;
            }
            navigation.CancelPending();
            AddressBox.Text = currentPath;
            string message = $"Cannot open {destination.Path}.{Environment.NewLine}{Environment.NewLine}{ex.Message}";
            Feedback.Text = message;
            MessageBox.Show(this, message, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally
        {
            next?.Dispose();
        }

        if (!automatic || retryRefresh) Feedback.Text = "";
        retryRefresh = false;
        if (preserveView)
        {
            skippedItems = skipped;
            if (!automatic && !AddressBox.IsKeyboardFocusWithin) AddressBox.Text = currentPath;
            if (FileList.SelectedItems.Count != 1 || !ReferenceEquals(renameSelection, FileList.SelectedItem))
                renamedPath = null;
            ReplaceFileList(items, CaptureViewState(), renamedPath);
            return;
        }
        ShowPage(items, skipped);
    }

    private void ShowPage(List<FileItem> items, int skipped = 0)
    {
        skippedItems = skipped;
        bool home = currentLocation.Kind == LocationKind.Home;
        if (!home && HomeView.Visibility == Visibility.Visible) ClearHomeSelection();
        HomeView.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        FolderView.Visibility = home ? Visibility.Collapsed : Visibility.Visible;
        FileToolbar.Visibility = Visibility.Visible;
        SortButton.IsEnabled = ViewButton.IsEnabled = !home;
        AddressBox.Text = currentPath;
        FolderTitle.Text = currentPath;
        UpdateNavigationButtons();
        ReplaceFileList(items, null);
    }

    private void UpdateNavigationButtons()
    {
        BackButton.IsEnabled = navigation.CanGoBack;
        ForwardButton.IsEnabled = navigation.CanGoForward;
        UpButton.IsEnabled = navigation.CanGoUp;
    }

    // -------------------- Navigation Buttons and Address Bar --------------------

    private async void Location_Click(object sender, RoutedEventArgs e) =>
        await OpenLocationAsync(((Button)sender).CommandParameter);

    private static BrowseLocation? ResolveLocation(object? value) => value switch
    {
        string shortcut => LocationResolver.FromShortcut(shortcut),
        DriveDisplayItem drive => LocationResolver.FromPath(drive.RootPath),
        FileItem { IsFolder: true } folder => LocationResolver.FromPath(folder.FullPath),
        _ => null
    };

    private async Task OpenLocationAsync(object? value)
    {
        var location = ResolveLocation(value);
        if (location == null)
        {
            navigation.CancelPending();
            MessageBox.Show(this, $"The {value} folder is unavailable.",
                "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        await NavigateAsync(location);
    }

    private async void Back_Click(object sender, RoutedEventArgs e) =>
        await LoadLocationAsync(navigation.Back());

    private async void Forward_Click(object sender, RoutedEventArgs e) =>
        await LoadLocationAsync(navigation.Forward());

    private async void Up_Click(object sender, RoutedEventArgs e) =>
        await LoadLocationAsync(navigation.Up());

    private async void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;

        string input = AddressBox.Text.Trim();
        if (input.Length == 0) return;

        BrowseLocation? destination;
        try
        {
            destination = LocationResolver.FromAddress(input);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            navigation.CancelPending();
            AddressBox.Text = currentPath;
            Feedback.Text = ex.Message;
            return;
        }

        if (destination != null)
            await NavigateAsync(destination);
        else
        {
            navigation.CancelPending();
            ShowConsolePreview();
        }
    }

    // -------------------- Selection and Opening --------------------
    private void FileList_LeftClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer { TemplatedParent: ListView }
            or ScrollContentPresenter or Panel { IsItemsHost: true })
            FileList.UnselectAll();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!restoringView) UpdateSelection();
    }

    private void UpdateSelection()
    {
        OpenButton.IsEnabled = ActiveList?.SelectedItems.Count == 1;
        RenameButton.IsEnabled = CanRename;
        bool hasSelection = FileList.SelectedItems.Count > 0;
        CopyButton.IsEnabled = hasSelection;
        CutButton.IsEnabled = hasSelection;
        MoveButton.IsEnabled = hasSelection;
        DeleteButton.IsEnabled = hasSelection;
        UpdateItemCount();
    }

    private void UpdateItemCount()
    {
        int itemCount;
        int selectedCount;

        if (currentLocation.Kind == LocationKind.Home)
        {
            itemCount = HomeLists.Sum(list => list.Items.Count);
            selectedCount = HomeLists.Sum(list => list.SelectedItems.Count);
        }
        else
        {
            itemCount = FileList.Items.Count;
            selectedCount = FileList.SelectedItems.Count;
        }

        ItemCount.Text = $"{itemCount} {(itemCount == 1 ? "item" : "items")}";
        if (skippedItems > 0) ItemCount.Text += $" | {skippedItems} skipped";
        if (selectedCount > 0)
            ItemCount.Text += $" | Selected {selectedCount} {(selectedCount == 1 ? "item" : "items")}";
    }

    private async Task OpenItemAsync(FileItem? item)
    {
        if (item == null) return;
        if (item.IsFolder)
        {
            await NavigateAsync(LocationResolver.FromPath(item.FullPath));
            return;
        }

        try
        {
            if (item.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                navigation.CancelPending();
                int version = navigation.Version;
                string? folder;
                refreshHolds++;
                try { folder = await Task.Run(() => ShortcutResolver.GetFolderTarget(item.FullPath)); }
                finally { refreshHolds--; }
                if (version != navigation.Version || !IsLoaded) return;

                if (folder != null)
                {
                    await NavigateAsync(LocationResolver.FromPath(folder));
                    return;
                }
            }

            FileOpener.Open(item.FullPath);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            MessageBox.Show(this, $"Cannot open {item.FullPath}.\n\n{ex.Message}",
                "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private Task OpenSelectionAsync(ListBox? list)
    {
        if (list?.SelectedItems.Count != 1) return Task.CompletedTask;
        return list.SelectedItem is FileItem file ? OpenItemAsync(file) : OpenLocationAsync(list.SelectedItem);
    }

    private async void Files_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || Keyboard.Modifiers != ModifierKeys.None) return;
        var list = (ListBox)sender;
        if (Keyboard.FocusedElement is TextBox editor && list.IsAncestorOf(editor)) return;
        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject);
        if (row is ListBoxItem { IsSelected: true })
            await OpenSelectionAsync(list);
    }

    private async void FileMenu_Opening(object sender, ContextMenuEventArgs e)
    {
        var list = (ListView)sender;
        if (e.Source is TextBox) return;
        var items = list.SelectedItems.Cast<FileItem>().ToArray();
        if (items.Length == 0)
        {
            e.Handled = true;
            var background = (ContextMenu)FindResource("BackgroundMenu");
            background.PlacementTarget = list;
            background.IsOpen = true;
            return;
        }

        e.Handled = true;
        var point = list.PointToScreen(Mouse.GetPosition(list));
        if (e.CursorLeft == -1 && e.CursorTop == -1 &&
            list.ItemContainerGenerator.ContainerFromItem(items[0]) is ListViewItem row)
            point = row.PointToScreen(new Point(8, row.ActualHeight));

        var paths = items.Select(item => item.FullPath).ToArray();
        bool folders = items.All(item => item.IsFolder);
        bool pinned = paths.All(path => PinnedLocations.Any(pin => pin.FullPath == path));
        var location = currentLocation;
        int request = navigation.Version;
        refreshHolds++;
        try
        {
            var command = ShellContextMenu.Show(this, point, paths, folders, pinned, list == FileList && CanRename);
            switch (command)
            {
                case ShellContextMenu.Command.Open:
                    if (IsLoaded && request == navigation.Version && list.SelectedItems.Count == 1 &&
                        ReferenceEquals(list.SelectedItem, items[0]))
                        await OpenItemAsync(items[0]);
                    break;
                case ShellContextMenu.Command.Pin:
                    PinFolders(items);
                    break;
                case ShellContextMenu.Command.Unpin:
                    foreach (var pin in PinnedLocations.Where(pin => paths.Contains(pin.FullPath)).ToList())
                        PinnedLocations.Remove(pin);
                    break;
                case ShellContextMenu.Command.ClosePrograms:
                    ShowCloseProgramsPreview(items[0]);
                    break;
                case ShellContextMenu.Command.QuickMove:
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Quick Move (preview)" };
                    foreach (var pin in PinnedLocations)
                        picker.CustomPlaces.Add(new Microsoft.Win32.FileDialogCustomPlace(pin.FullPath));
                    if (picker.ShowDialog(this) == true)
                        MessageBox.Show(this, $"Preview only. Move {items.Length} item(s) to {picker.FolderName}", "Quick Move");
                    break;
                case ShellContextMenu.Command.Rename:
                    if (request == navigation.Version && ReferenceEquals(FileList.SelectedItem, items[0])) BeginRename();
                    break;
                case ShellContextMenu.Command.Invoked:
                    if (request == navigation.Version && IsLoaded)
                        await RefreshCurrentAsync();
                    break;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Win32Exception
            or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            MessageBox.Show(this, ex.Message, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            refreshHolds--;
        }
    }

    private void List_RightClick(object sender, MouseButtonEventArgs e)
    {
        var list = (ListBox)sender;
        var row = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (row == null) list.UnselectAll();
        else if (!row.IsSelected) { list.UnselectAll(); row.IsSelected = true; }
    }

    // ------------------------- Column Sorting --------------------------------------------------------
    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Column == null) return;
        string property = header.Column.Header.ToString() switch
        {
            "Type" => nameof(FileItem.Extension),
            "Date modified" => nameof(FileItem.ModifiedAt),
            "Size" => nameof(FileItem.SizeBytes),
            _ => nameof(FileItem.DisplayName)
        };
        sortDirection = property == sortProperty && sortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending
            : ListSortDirection.Ascending;
        sortProperty = property;
        ApplySort();
    }
    /// <summary>Sorts folders before files, then applies the selected property and direction.</summary>
    private void ApplySort()
    {
        var view = CollectionViewSource.GetDefaultView(FileList.ItemsSource);
        using (view.DeferRefresh())
        {
            view.Filter = item => fileVisibility.Includes((FileItem)item);
            view.SortDescriptions.Clear();
            view.SortDescriptions.Add(new SortDescription(nameof(FileItem.IsFolder), ListSortDirection.Descending));
            view.SortDescriptions.Add(new SortDescription(sortProperty, sortDirection));
        }
        string label = sortProperty switch
        {
            nameof(FileItem.DisplayName) => "Name",
            nameof(FileItem.Extension) => "Type",
            nameof(FileItem.ModifiedAt) => "Date modified",
            nameof(FileItem.SizeBytes) => "Size",
            _ => sortProperty
        };
        SortLabel.Text = $"{label} {(sortDirection == ListSortDirection.Ascending ? "↑" : "↓")}";
        UpdateSortChecks();
    }

    // -------------------- Toolbar and Keyboard Actions --------------------
    private void Preview(string action) =>
        MessageBox.Show(this, action + " is not implemented in this example.", "FileEasyManager");
    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        string action = (string)((Button)sender).Tag;
        if (action == "Open") await OpenSelectionAsync(ActiveList);
        else if (action == "Rename") BeginRename();
        else Preview(action);
    }
    private async void Menu_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem item || item.HasItems) return;
        string action = item.Tag as string ?? item.Header.ToString()!;
        var list = ((ContextMenu)sender).PlacementTarget as ListView ?? FileList;
        if (action == "Pin") PinFolders(list?.SelectedItems.Cast<FileItem>() ?? []);
        else if (action == "ClosePrograms") ShowCloseProgramsPreview(list?.SelectedItem as FileItem);
        else if (action == "Open") await OpenSelectionAsync(list);
        else if (action == "Refresh") await RefreshCurrentAsync();
        else Preview(action);
    }
    private async void LocationMenu_Click(object sender, RoutedEventArgs e)
    {
        if (((ContextMenu)sender).PlacementTarget is not FrameworkElement target) return;
        if (e.OriginalSource is MenuItem { Tag: "Pin" }) PinFolders(GetLocationMenuFolders(target));
        else if (e.OriginalSource is MenuItem { Tag: "ClosePrograms" }) ShowCloseProgramsPreview(GetLocationMenuFolders(target).FirstOrDefault());
        else await OpenLocationAsync(LocationValue(target));
    }
    private async void Files_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        if (sender == FileList && e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            BeginRename();
            return;
        }
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        if (!e.IsRepeat) await OpenSelectionAsync((ListBox)sender);
    }
}
