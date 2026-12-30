using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FileEasyManager;

public sealed class ShellIcon : Image
{
    private static readonly Dictionary<(string Key, int Size), Task<BitmapSource?>> cache = new();
    private static readonly Task<Dispatcher> worker = StartWorker();
    private int request;

    internal static void InvalidateDrive(string root)
    {
        foreach (var id in cache.Keys.Where(id => id.Key.StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToArray())
            cache.Remove(id);
    }

    public ShellIcon()
    {
        Loaded += (_, _) => LoadIcon();
        DataContextChanged += (_, _) => LoadIcon();
        Unloaded += (_, _) => request++;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        LoadIcon();
    }

    private async void LoadIcon()
    {
        if (!IsLoaded || double.IsNaN(Width)) return;
        int version = ++request;
        Source = null;
        var item = DataContext as FileItem;
        string? known = Tag as string;
        string? path = DataContext is DriveDisplayItem drive ? drive.RootPath : item?.FullPath;
        bool folder = known != null || item?.IsFolder == true || DataContext is DriveDisplayItem;
        string extension = item?.Extension.ToLowerInvariant() ?? "";
        bool individual = folder || extension is ".exe" or ".lnk" or ".ico" or ".url" or ".scr" or ".cpl";
        int size = (int)Math.Ceiling(Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
        string key = known != null ? "known:" + known :
            individual && path != null ? path : folder ? "folder" : "file:" + extension;

        var id = (key, size);
        if (!cache.TryGetValue(id, out var task))
        {
            if (cache.Count >= 512) cache.Remove(cache.Keys.First());
            task = ReadAsync(known, individual || size > 32 ? path : null, extension, folder, size);
            cache[id] = task;
        }

        BitmapSource? icon;
        try
        {
            icon = await task;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            icon = null;
        }
        if (icon == null && cache.GetValueOrDefault(id) == task) cache.Remove(id);
        if (version == request) Source = icon;
    }

    private static Task<Dispatcher> StartWorker()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            ready.SetResult(System.Windows.Threading.Dispatcher.CurrentDispatcher);
            System.Windows.Threading.Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task;
    }

    private static async Task<BitmapSource?> ReadAsync(string? known, string? path, string extension, bool folder, int size)
    {
        var dispatcher = await worker;
        return await dispatcher.InvokeAsync(() =>
        {
            if (known != null) path = LocationResolver.FromShortcut(known)?.FolderPath;
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    var icon = ReadShellImage(path, size);
                    if (icon != null) return icon;
                }
                catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException) { }
            }

            return ReadGenericIcon(extension, folder, size);
        });
    }

    private static BitmapSource? ReadShellImage(string path, int size)
    {
        Guid id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, id, out var factory) < 0) return null;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            const uint iconOnly = 0x4;
            if (factory.GetImage(new NativeSize(size, size), iconOnly, out bitmap) < 0 || bitmap == IntPtr.Zero)
                return null;

            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    private static BitmapSource? ReadGenericIcon(string extension, bool folder, int size)
    {
        const uint icon = 0x100, useFileAttributes = 0x10, smallIcon = 1;
        uint flags = icon | useFileAttributes | (size <= 16 ? smallIcon : 0);
        var attributes = folder ? FileAttributes.Directory : FileAttributes.Normal;
        SHGetFileInfoW("item" + extension, attributes, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags);
        if (info.Icon == IntPtr.Zero) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(info.Icon);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeSize(int Width, int Height);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, uint flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, in Guid id,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr SHGetFileInfoW(string path, FileAttributes attributes, out ShellFileInfo info, uint size, uint flags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr bitmap);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
