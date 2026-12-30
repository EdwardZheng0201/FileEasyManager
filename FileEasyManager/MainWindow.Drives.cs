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
        navigation.CancelPending();
        CancelHover();
        CloseMovePanels(0);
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
                MessageBox.Show(this, Feedback.Text, "FileEasyManager", MessageBoxButton.OK, MessageBoxImage.Error);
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
        HomeDrives.ItemsSource = SidebarDrives.ItemsSource = drives;
        if (removed.Count > 0)
        {
            foreach (string root in removed) ShellIcon.InvalidateDrive(root);
            if ((pendingTarget != null && removed.Contains(Path.GetPathRoot(pendingTarget.Path)!)) ||
                movePanels.Any(panel => panel.Tag is string path && removed.Contains(Path.GetPathRoot(path)!)))
            {
                CancelHover();
                CloseMovePanels(0);
            }

            int version = navigation.Version;
            bool redirected = navigation.RemoveDrives(removed);
            UpdateNavigationButtons();
            if (redirected || version != navigation.Version)
            {
                if (redirected) ShowPage(DriveRows());
                else AddressBox.Text = currentPath;
                Feedback.Text = "The drive is no longer available.";
                if (redirected) return;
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
