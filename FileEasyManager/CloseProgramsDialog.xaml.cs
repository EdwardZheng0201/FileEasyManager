using System.Windows;

namespace FileEasyManager;

/// <summary>Displays example tasks for a folder and collects confirmation or cancellation.</summary>
public partial class CloseProgramsDialog : Window
{
    public CloseProgramsDialog(string folder)
    {
        InitializeComponent();
        FolderPath.Text = folder;
    }

    // -------------------- Confirmation --------------------
    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
