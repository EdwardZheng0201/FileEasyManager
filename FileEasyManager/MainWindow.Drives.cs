using System.IO;
using System.Windows;
using System.Windows.Interop;

namespace FileEasyManager;

public partial class MainWindow
{
    private List<DriveDisplayItem> availableDrives = [];
    private DriveWatcher? driveWatcher;
    private readonly SemaphoreSlim driveRefresh = new(1, 1);
    private bool closed;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (driveWatcher != null) return;
        driveWatcher = new DriveWatcher((HwndSource)PresentationSource.FromVisual(this));
        driveWatcher.Changed += DrivesChanged;
        await RefreshDrivesAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        ++browseRequest;
        driveWatcher?.Dispose();
        base.OnClosed(e);
    }

    private async void DrivesChanged(object? sender, EventArgs e) => await RefreshDrivesAsync();

    private async Task<bool> RefreshDrivesAsync(bool showErrorDialog = false)
    {
        await driveRefresh.WaitAsync();
        try
        {
            if (closed) return false;
            var drives = await Task.Run(DriveReader.ReadAvailableDrives);
            if (closed) return false;
            ApplyDrives(drives, !showErrorDialog);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (closed) return false;
            Feedback.Text = "Cannot list drives: " + ex.Message;
            if (showErrorDialog)
                MessageBox.Show(this, Feedback.Text, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            driveRefresh.Release();
        }
    }

    private List<FileItem> DriveRows() => availableDrives
        .Select(drive => FileItem.FromFolder(drive.RootPath, drive.DisplayName)).ToList();

    private void ApplyDrives(List<DriveDisplayItem> drives, bool background)
    {
        if (availableDrives.SequenceEqual(drives)) return;

        var removed = availableDrives.Select(d => d.RootPath)
            .Except(drives.Select(d => d.RootPath), StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        availableDrives = drives;
        HomeDrives.ItemsSource = SidebarDrives.ItemsSource = drives;
        if (removed.Count > 0)
        {
            bool Missing(BrowseLocation location) =>
                location.IsLocal && removed.Contains(Path.GetPathRoot(location.Path)!);

            foreach (string root in removed) ShellIcon.InvalidateDrive(root);
            if (pendingTarget != null && removed.Contains(Path.GetPathRoot(pendingTarget.Path)!))
            {
                hoverTimer.Stop();
                pendingTarget = null;
                pendingAnchor = null;
                hoverPath = null;
                CloseMovePanels(0);
            }

            foreach (var history in new[] { back, forward })
            {
                var kept = history.Where(entry => !Missing(entry)).Reverse().ToArray();
                history.Clear();
                foreach (var entry in kept) history.Push(entry);
            }
            BackButton.IsEnabled = back.Count > 0;
            ForwardButton.IsEnabled = forward.Count > 0;

            if (Missing(currentLocation))
            {
                ++browseRequest;
                currentLocation = BrowseLocation.ThisPC;
                ShowPage(DriveRows());
                Feedback.Text = "The drive is no longer available.";
                return;
            }
        }

        if (background && currentLocation.Kind == LocationKind.ThisPC)
        {
            var selected = FileList.SelectedItems.Cast<FileItem>().Select(item => item.FullPath).ToHashSet();
            FileList.ItemsSource = DriveRows();
            EmptyLabel.Visibility = drives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplySort();
            foreach (FileItem row in FileList.Items)
                if (selected.Contains(row.FullPath)) FileList.SelectedItems.Add(row);
        }
        UpdateItemCount();
    }
}
