using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FileEasyManager;

public partial class MainWindow
{
    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5 || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        if (e.IsRepeat || (FileList.IsKeyboardFocusWithin && e.OriginalSource is TextBox)) return;

        await RefreshCurrentAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshCurrentAsync();

    private async Task RefreshCurrentAsync(string? renamedPath = null)
    {
        if (currentLocation.Kind != LocationKind.Home)
        {
            await LoadLocationAsync(navigation.Open(currentLocation), preserveView: true, renamedPath: renamedPath);
            return;
        }

        navigation.CancelPending();
        if (!AddressBox.IsKeyboardFocusWithin) AddressBox.Text = currentPath;
        Feedback.Text = "";
        await RefreshDrivesAsync(navigation.Version);
    }
}
