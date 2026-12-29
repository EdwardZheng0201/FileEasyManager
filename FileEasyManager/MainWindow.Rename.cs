using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FileEasyManager;

public partial class MainWindow
{
    private bool CanRename => currentLocation.IsLocal && FileList.SelectedItems.Count == 1
        && FileList.SelectedItem is PreviewItem { FullPath: not null };

    private static Border? FindNameCell(DependencyObject parent)
    {
        if (parent is Border { Name: "NameCell" } cell) return cell;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var match = FindNameCell(VisualTreeHelper.GetChild(parent, i));
            if (match != null) return match;
        }
        return null;
    }

    private void BeginRename()
    {
        if (!CanRename || FileList.SelectedItem is not PreviewItem item) return;
        FileList.ScrollIntoView(item);
        FileList.UpdateLayout();
        var row = FileList.ItemContainerGenerator.ContainerFromItem(item);
        if (row == null || FindNameCell(row) is not Border { Child: TextBlock label } cell) return;

        var editor = new TextBox
        {
            Text = item.Name,
            Width = viewMode == "Details" ? Math.Clamp(label.ActualWidth + 32, 90, 245) : double.NaN,
            MinWidth = 65,
            VerticalAlignment = VerticalAlignment.Center
        };

        bool editing = true;
        void EndEdit()
        {
            if (!editing) return;
            editing = false;
            if (cell.Child == editor) cell.Child = label;
        }

        editor.LostKeyboardFocus += (_, _) => EndEdit();
        editor.Unloaded += (_, _) => EndEdit();
        editor.DataContextChanged += (_, _) =>
        {
            if (!ReferenceEquals(editor.DataContext, item)) EndEdit();
        };
        editor.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            string name = editor.Text;
            EndEdit();
            FileList.Focus();
            if (e.Key == Key.Enter && name != item.Name && currentLocation.IsLocal && currentPath == item.Parent)
                await RenameAsync(item, name);
        };

        cell.Child = editor;
        editor.Focus();
        int stem = item.Folder ? item.Name.Length : Path.GetFileNameWithoutExtension(item.Name).Length;
        editor.Select(0, stem > 0 ? stem : item.Name.Length);
    }

    private static bool ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;

        string stem = name.Split('.')[0].TrimEnd(' ');
        return !Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private async Task RenameAsync(PreviewItem item, string name)
    {
        if (!ValidName(name))
        {
            MessageBox.Show(this, "Enter a valid Windows file or folder name.", "Rename",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string destination = Path.Combine(item.Parent, name);
        if (!MoveFileW(item.Path, destination))
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            string reason = error.NativeErrorCode is 80 or 183
                ? "An item with that name already exists." : error.Message;
            MessageBox.Show(this, $"Cannot rename {item.Name} to {name}.\n\n{reason}", "Rename",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (item.Folder) UpdateFolderPaths(item.Path, destination);
        await LoadLocationAsync(currentLocation);
        if (currentPath != item.Parent) return;

        var renamed = FileList.Items.Cast<PreviewItem>().FirstOrDefault(entry => entry.FullPath == destination);
        if (renamed == null) return;
        FileList.SelectedItem = renamed;
        FileList.ScrollIntoView(renamed);
    }

    private void UpdateFolderPaths(string oldPath, string newPath)
    {
        string Updated(string path) =>
            path.Equals(oldPath, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(oldPath + "\\", StringComparison.OrdinalIgnoreCase)
                ? newPath + path[oldPath.Length..] : path;

        for (int i = 0; i < PinnedLocations.Count; i++)
        {
            var pin = PinnedLocations[i];
            if (pin.FullPath == null) continue;
            string path = Updated(pin.FullPath);
            if (path == pin.FullPath) continue;
            PinnedLocations[i] = pin with
            {
                Name = Path.GetFileName(path),
                Parent = Path.GetDirectoryName(path) ?? "",
                FullPath = path
            };
        }

        foreach (var history in new[] { back, forward })
        {
            var entries = history.Reverse().ToArray();
            history.Clear();
            foreach (var entry in entries)
                history.Push(entry.IsLocal ? entry with { Path = Updated(entry.Path) } : entry);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool MoveFileW(string existingPath, string newPath);
}
