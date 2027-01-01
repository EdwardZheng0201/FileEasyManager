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
        SetDirectoryWatcher(null);
        navigation.CancelPending();
        ResetQuickMove();
        driveWatcher?.Dispose();
        base.OnClosed(e);
    }

    private async void DrivesChanged(object? sender, EventArgs e) => await RefreshDrivesAsync();

    private async Task<bool> RefreshDrivesAsync(int? requestVersion = null)
    {
        await driveRefresh.WaitAsync();
        try
        {
            if (closed) return false;
            var drives = await Task.Run(DriveReader.ReadAvailableDrives);
            if (closed) return false;
            ApplyDrives(drives, requestVersion == null || requestVersion != navigation.Version);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (closed || (requestVersion != null && requestVersion != navigation.Version)) return false;
            Feedback.Text = "Cannot list drives: " + ex.Message;
            if (requestVersion != null)
            {
                navigation.CancelPending();
                AddressBox.Text = currentPath;
                MessageBox.Show(this, Feedback.Text, "FileEasyManager",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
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
        var selectedRoots = HomeDrives.SelectedItems.Cast<DriveDisplayItem>()
            .Select(drive => drive.RootPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HomeDrives.ItemsSource = SidebarDrives.ItemsSource = drives;
        foreach (var drive in drives)
            if (selectedRoots.Contains(drive.RootPath)) HomeDrives.SelectedItems.Add(drive);
        if (removed.Count > 0)
        {
            foreach (string root in removed) ShellIcon.InvalidateDrive(root);
            CancelQuickMoveForRemovedDrives(removed);

            int version = navigation.Version;
            bool redirected = navigation.RemoveDrives(removed);
            UpdateNavigationButtons();
            if (redirected || version != navigation.Version)
            {
                if (redirected)
                {
                    SetDirectoryWatcher(null);
                    ShowPage(DriveRows());
                }
                else AddressBox.Text = currentPath;
                Feedback.Text = "The drive is no longer available.";
                if (redirected) return;
            }
        }

        if (background && currentLocation.Kind == LocationKind.ThisPC)
        {
            ReplaceFileList(DriveRows(), CaptureViewState());
            return;
        }
        UpdateItemCount();
    }
}
