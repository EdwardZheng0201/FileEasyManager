using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace FileEasyManager;

public partial class MainWindow
{
    private const int RefreshDelayMs = 300;
    private const int MaxWaitTicks = 4;
    private DirectoryWatcher? directoryWatcher;
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(RefreshDelayMs) };
    private int refreshHolds;
    private int refreshTicks;
    private bool retryRefresh;

    private bool EditingList => FileList.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox;
    private bool InteractionActive => EditingList || draggingFiles || refreshHolds > 0
        || Mouse.LeftButton == MouseButtonState.Pressed;

    private DirectoryWatcher? StartWatching(string path)
    {
        try
        {
            return new DirectoryWatcher(path, source => Dispatcher.InvokeAsync(() =>
            {
                if (source == directoryWatcher && source.Pending) refreshTimer.Start();
            }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private void ResetRefreshTimer()
    {
        refreshTimer.Stop();
        refreshTicks = 0;
    }

    private void SetDirectoryWatcher(DirectoryWatcher? next)
    {
        ResetRefreshTimer();
        directoryWatcher?.Dispose();
        directoryWatcher = next;
        if (next?.Pending == true) refreshTimer.Start();
    }

    private void Window_Activated(object? sender, EventArgs e)
    {
        if (!closed && currentLocation.IsLocal && (directoryWatcher?.Available != true || retryRefresh))
            refreshTimer.Start();
    }

    private async void AutomaticRefresh_Tick(object? sender, EventArgs e)
    {
        if (navigation.IsBusy || InteractionActive) return;
        if (directoryWatcher is { Pending: true, QuietMilliseconds: < RefreshDelayMs }
            && ++refreshTicks < MaxWaitTicks) return;

        ResetRefreshTimer();
        if (!closed && currentLocation.IsLocal)
            await RefreshCurrentAsync(automatic: true);
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5 || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        if (e.IsRepeat || EditingList) return;

        await RefreshCurrentAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshCurrentAsync();

    private async Task RefreshCurrentAsync(string? renamedPath = null, bool automatic = false)
    {
        if (currentLocation.Kind != LocationKind.Home)
        {
            await LoadLocationAsync(navigation.Open(currentLocation), preserveView: true,
                renamedPath: renamedPath, automatic: automatic);
            return;
        }

        navigation.CancelPending();
        if (!AddressBox.IsKeyboardFocusWithin) AddressBox.Text = currentPath;
        Feedback.Text = "";
        await RefreshDrivesAsync(navigation.Version);
    }
}
