namespace FileEasyManager;

public partial class MainWindow
{
    // -------------------- Close programs dialog --------------------
    /// <summary>Opens a confirmation dialog containing example tasks without terminating processes.</summary>
    private void ShowCloseProgramsPreview(FileItem? folder)
    {
        if (folder?.IsFolder != true) return;
        var dialog = new CloseProgramsDialog(folder.FullPath) { Owner = this };
        Feedback.Text = dialog.ShowDialog() == true
            ? "Example: end tasks confirmed."
            : "Cancelled.";
    }
}
