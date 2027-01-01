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
    private CancellationTokenSource? hoverRead;
    private string? hoverPath;
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private FrameworkElement? pendingAnchor;
    private MoveTarget? pendingTarget;
    private string? droppedPath;
    private record MoveTarget(string Path, int Level);

    // -------------------- Gong drag handler --------------------
    // https://github.com/punker76/gong-wpf-dragdrop
    // https://github.com/punker76/gong-wpf-dragdrop/wiki/Usage
    private bool draggingFiles;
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
            window.draggingFiles = items.Length > 0;
            window.droppedPath = null;
            window.Feedback.Text = "Drag to a folder. Hold to expand; Esc to cancel.";
        }
        public override void DragDropOperationFinished(DragDropEffects result, IDragInfo info)
        {
            window.draggingFiles = false;
            window.ResetQuickMove();
            string? destination = window.droppedPath;
            window.Feedback.Text = destination == null
                ? "Drag cancelled."
                : "Preview destination: " + destination;
        }
    }
    // -------------------- Sidebar Drag Targets --------------------
    private static string? MovePath(FrameworkElement target) =>
        ResolveLocation(LocationValue(target))?.FolderPath;

    private void Move_SidebarOver(object sender, DragEventArgs e)
    {
        var anchor = (FrameworkElement)sender;
        string? path = MovePath(anchor);
        if (string.IsNullOrEmpty(path))
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            ResetQuickMove();
            return;
        }
        HoverMoveTarget(anchor, new MoveTarget(path, 0), e);
    }

    private void Move_SidebarDrop(object sender, DragEventArgs e)
    {
        string? path = MovePath((FrameworkElement)sender);
        if (!string.IsNullOrEmpty(path)) FinishMove(path, e);
        else { e.Handled = true; e.Effects = DragDropEffects.None; }
    }

    private bool CanMoveTo(string path, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(QuickMoveFormat)) return false;
        var items = (FileItem[])e.Data.GetData(QuickMoveFormat);
        foreach (var item in items)
        {
            if (item.ParentPath == path) return false;
            if (!item.IsFolder) continue;

            if (path.Equals(item.FullPath, StringComparison.OrdinalIgnoreCase)) return false;
            string prefix = item.FullPath.TrimEnd('\\') + "\\";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    // -------------------- Folder hover --------------------
    private void HoverMoveTarget(FrameworkElement anchor, MoveTarget target, DragEventArgs e)
    {
        e.Handled = true;
        bool valid = CanMoveTo(target.Path, e);
        e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None;
        if (!e.Data.GetDataPresent(QuickMoveFormat)) return;
        // Browsing a folder remains possible even when dropping into it is invalid.
        string key = target.Level + ":" + target.Path;
        if (hoverPath != key)
        {
            CancelHover();
            hoverPath = key;
            pendingAnchor = anchor;
            pendingTarget = target;
            hoverTimer.Tick -= Move_HoverTick;
            hoverTimer.Tick += Move_HoverTick;
            hoverTimer.Start();
            CloseMovePanels(target.Level);
        }
        Feedback.Text = valid
            ? "Release to preview move to " + target.Path
            : "Cannot drop here; hover to browse its subfolders.";
    }
    // A timer opens the next panel even when the pointer stops moving.
    private async void Move_HoverTick(object? sender, EventArgs e)
    {
        hoverTimer.Stop();
        if (pendingAnchor == null || pendingTarget == null || movePanels.Count != pendingTarget.Level) return;

        var target = pendingTarget;
        var anchor = pendingAnchor;
        bool CanOpenPanel() =>
            ReferenceEquals(target, pendingTarget) && movePanels.Count == target.Level && anchor.IsLoaded;

        using var source = new CancellationTokenSource();
        hoverRead = source;
        try
        {
            var result = await FileSystemReader.ReadFolderAsync(target.Path, source.Token);
            var visibility = fileVisibility;
            var children = await Task.Run(() => result.Items.Where(visibility.Includes)
                .OrderByDescending(item => item.IsFolder)
                .ThenBy(item => item.Name).ToList(), source.Token);
            if (CanOpenPanel())
                OpenMovePanel(anchor, target, children, result.Skipped, hasItems: result.Items.Count > 0);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            if (CanOpenPanel())
                OpenMovePanel(anchor, target, [], 0, ex.Message);
        }
        finally
        {
            if (hoverRead == source) hoverRead = null;
        }
    }

    private void CancelHover()
    {
        hoverTimer.Stop();
        hoverRead?.Cancel();
        pendingAnchor = null;
        pendingTarget = null;
        hoverPath = null;
    }

    private void Move_TargetLeave(object sender, DragEventArgs e)
    {
        if (ReferenceEquals(sender, pendingAnchor)) CancelHover();
    }

    private void Move_RowOver(object sender, DragEventArgs e)
    {
        if (sender is not Button { DataContext: FileItem item, Tag: int level } row) return;
        if (item.IsFolder) HoverMoveTarget(row, new MoveTarget(item.FullPath, level), e);
        else
        {
            CancelHover();
            CloseMovePanels(level);
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }
    }

    private void Move_RowDrop(object sender, DragEventArgs e)
    {
        if (sender is Button { DataContext: FileItem { IsFolder: true } item }) FinishMove(item.FullPath, e);
        else { e.Effects = DragDropEffects.None; e.Handled = true; }
    }

    private void OpenMovePanel(FrameworkElement anchor, MoveTarget target,
        List<FileItem> children, int skipped, string? error = null, bool hasItems = false)
    {
        var contents = new StackPanel();
        contents.Children.Add(new TextBlock { Text = target.Path, Margin = new Thickness(6) });
        contents.Children.Add(new Separator());
        if (skipped > 0) contents.Children.Add(new TextBlock { Text = $"{skipped} skipped" });
        if (children.Count == 0)
        {
            contents.Children.Add(new TextBlock
            {
                Text = error ?? (hasItems ? "(No visible items)" : "(Empty folder)"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6)
            });
        }
        else
        {
            var rows = new ListBox
            {
                ItemsSource = children, ItemTemplate = (DataTemplate)FindResource("MoveRow"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, MaxHeight = 350,
                Tag = target.Level + 1, BorderThickness = new Thickness(0)
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
            rows.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
            {
                if (e.VerticalChange == 0) return;
                CancelHover();
                CloseMovePanels(target.Level + 1);
            }));
            contents.Children.Add(rows);
        }
        var border = new Border
        {
            Background = SystemColors.WindowBrush,
            BorderBrush = SystemColors.ActiveBorderBrush,
            BorderThickness = new Thickness(1),
            Child = contents,
            Width = 240, AllowDrop = error == null
        };
        border.DragOver += (_, e) =>
        {
            e.Effects = CanMoveTo(target.Path, e) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        border.Drop += (_, e) => FinishMove(target.Path, e);
        var popup = new Popup
        {
            Tag = target.Path,
            PlacementTarget = anchor,
            Placement = PlacementMode.Right,
            StaysOpen = true,
            Child = border
        };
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
    private void CancelQuickMoveForRemovedDrives(HashSet<string> removed)
    {
        bool IsRemoved(string path) => Path.GetPathRoot(path) is string root && removed.Contains(root);

        bool hovering = pendingTarget != null && IsRemoved(pendingTarget.Path);
        bool panelOpen = movePanels.Any(panel => panel.Tag is string path && IsRemoved(path));
        if (hovering || panelOpen) ResetQuickMove();
    }

    private void ResetQuickMove()
    {
        CancelHover();
        CloseMovePanels(0);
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

