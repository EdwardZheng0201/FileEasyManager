using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GongSolutions.Wpf.DragDrop;

namespace FileEasyManager;

public partial class MainWindow
{
    // -------------------- Quick Move state --------------------
    // WPF drag/drop pattern adapted from Microsoft Learn:
    // https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/drag-and-drop-overview
    private const string QuickMoveFormat = "FileEasyManager.FileItems";
    private readonly List<Popup> movePanels = [];
    private string? hoverPath;
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private FrameworkElement? pendingAnchor;
    private MoveTarget? pendingTarget;
    private string? droppedPath;
    private record MoveTarget(string Path, int Level);

    // -------------------- Gong drag handler --------------------
    // https://github.com/punker76/gong-wpf-dragdrop
    // https://github.com/punker76/gong-wpf-dragdrop/wiki/Usage
    private QuickMoveSource? quickMoveSource;
    /// <summary>Provides the Gong drag handler used by the file lists and drag preview.</summary>
    public DefaultDragHandler QuickMoveDragHandler => quickMoveSource ??= new QuickMoveSource(this);
    private sealed class QuickMoveSource(MainWindow window) : DefaultDragHandler
    {
        public override void StartDrag(IDragInfo info)
        {
            base.StartDrag(info);
            var items = info.SourceItems.Cast<FileItem>().ToArray();
            info.Data = items;
            info.DataFormat = DataFormats.GetDataFormat(QuickMoveFormat);
            info.Effects = items.Length > 0 ? DragDropEffects.Move : DragDropEffects.None;
            window.droppedPath = null;
            window.Feedback.Text = "Drag to a folder. Hold to expand; Esc to cancel.";
        }
        public override void DragDropOperationFinished(DragDropEffects result, IDragInfo info)
        {
            window.hoverTimer.Stop();
            window.pendingAnchor = null; window.pendingTarget = null;
            window.CloseMovePanels(0);
            window.hoverPath = null;
            string? destination = window.droppedPath;
            window.Feedback.Text = destination == null ? "Drag cancelled." : "Preview destination: " + destination;

        }
    }
    // -------------------- Sidebar Drag Targets --------------------
    private static string? MovePath(Button button) =>
        button.CommandParameter is string name ? KnownFolderPaths.GetPath(name) : button.Tag as string;

    private void Move_SidebarOver(object sender, DragEventArgs e)
    {
        var button = (Button)sender;
        string? path = MovePath(button);
        if (string.IsNullOrEmpty(path))
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            CloseMovePanels(0);
            return;
        }
        HoverMoveTarget(button, new MoveTarget(path, 0), e);
    }

    private void Move_SidebarDrop(object sender, DragEventArgs e)
    {
        string? path = MovePath((Button)sender);
        if (!string.IsNullOrEmpty(path)) FinishMove(path, e);
        else { e.Handled = true; e.Effects = DragDropEffects.None; }
    }

    private bool CanMoveTo(string path, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(QuickMoveFormat) || path is "Home" or "This PC") return false;
        var items = (FileItem[])e.Data.GetData(QuickMoveFormat);
        return items.All(item => item.ParentPath != path && (!item.IsFolder ||
            (!path.Equals(item.FullPath, StringComparison.OrdinalIgnoreCase) &&
             !path.StartsWith(item.FullPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))));
    }

    // -------------------- Folder hover --------------------
    private void HoverMoveTarget(FrameworkElement anchor, MoveTarget target, DragEventArgs e)
    {
        e.Handled = true;
        bool valid = CanMoveTo(target.Path, e);
        e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None;
        if (!e.Data.GetDataPresent(QuickMoveFormat)) return;
        // Browsing a folder remains possible even when dropping into it is invalid.
        if (target.Path is "Home" or "This PC") { CloseMovePanels(0); hoverPath = null; return; }
        string key = target.Level + ":" + target.Path;
        if (hoverPath != key)
        {
            hoverPath = key;
            hoverTimer.Stop();
            pendingAnchor = anchor; pendingTarget = target;
            hoverTimer.Tick -= Move_HoverTick;
            hoverTimer.Tick += Move_HoverTick;
            hoverTimer.Start();
            CloseMovePanels(target.Level);
        }
        Feedback.Text = valid ? "Release to preview move to " + target.Path : "Cannot drop here; hover to browse its subfolders.";

    }
    // A timer opens the next panel even when the pointer stops moving.
    private async void Move_HoverTick(object? sender, EventArgs e)
    {
        hoverTimer.Stop();
        if (pendingAnchor != null && pendingTarget != null && movePanels.Count == pendingTarget.Level)
        {
            var target = pendingTarget;
            var anchor = pendingAnchor;
            List<FileItem> children;
            try
            {
                children = await Task.Run(() => FileSystemReader.ReadFolder(target.Path)
                    .OrderByDescending(item => item.IsFolder).ThenBy(item => item.Name).ToList());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                if (ReferenceEquals(target, pendingTarget)) Feedback.Text = ex.Message;
                return;
            }
            if (ReferenceEquals(target, pendingTarget) && movePanels.Count == target.Level && anchor.IsLoaded)
                OpenMovePanel(anchor, target, children);
        }
    }
    private void Move_TargetLeave(object sender, DragEventArgs e)
    {
        if (ReferenceEquals(sender, pendingAnchor))
        {
            hoverTimer.Stop();
            pendingAnchor = null; pendingTarget = null; hoverPath = null;
        }
    }
    private void OpenMovePanel(FrameworkElement anchor, MoveTarget target, List<FileItem> children)
    {
        var contents = new StackPanel();
        contents.Children.Add(new TextBlock { Text = target.Path, Margin = new Thickness(6) });
        contents.Children.Add(new Separator());
        foreach (var item in children)
        {
            var row = new Button { Content = item.Name + (item.IsFolder ? "   >" : ""), Padding = new Thickness(6), HorizontalContentAlignment = HorizontalAlignment.Left, AllowDrop = true };
            row.DragOver += (_, e) =>
            {
                if (item.IsFolder) HoverMoveTarget(row, new MoveTarget(item.FullPath, target.Level + 1), e);
                else { hoverTimer.Stop(); e.Effects = DragDropEffects.None; e.Handled = true; CloseMovePanels(target.Level + 1); hoverPath = null; }
            };
            row.DragLeave += Move_TargetLeave;
            row.Drop += (_, e) => { if (item.IsFolder) FinishMove(item.FullPath, e); else { e.Effects = DragDropEffects.None; e.Handled = true; } };
            contents.Children.Add(row);
        }
        if (children.Count == 0) contents.Children.Add(new TextBlock { Text = "(Empty folder)", Margin = new Thickness(6) });
        var border = new Border
        {
            Background = SystemColors.WindowBrush, BorderBrush = SystemColors.ActiveBorderBrush, BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = contents, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 400 },
            Width = 240, AllowDrop = true
        };
        border.DragOver += (_, e) => { e.Effects = CanMoveTo(target.Path, e) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        border.Drop += (_, e) => FinishMove(target.Path, e);
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Right, StaysOpen = true, Child = border };
        movePanels.Add(popup);
        popup.IsOpen = true;
    }

    // -------------------- Drop Preview and Panel Cleanup --------------------
    private void FinishMove(string path, DragEventArgs e)
    {
        e.Handled = true;
        bool valid = CanMoveTo(path, e);
        // UI preview only: no data is transferred. Return None so Gong closes its
        // drag preview for this native WPF target (its own DropHandler is not used).
        // Gong 4.0.0 DragDrop.cs: DragSourceOnMouseMove cleanup after DoDragDrop.
        e.Effects = DragDropEffects.None;
        if (valid) droppedPath = path;
    }
    private void CloseMovePanels(int level)
    {
        while (movePanels.Count > level)
        {
            movePanels[^1].IsOpen = false;
            movePanels.RemoveAt(movePanels.Count - 1);
        }
    }
}

