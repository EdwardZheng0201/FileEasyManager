using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace FileEasyManager;

internal static class ShortcutResolver
{
    private const int MaxPath = 260;

    public static string? GetFolderTarget(string shortcutPath)
    {
        ShellLink? link = null;
        try
        {
            link = new ShellLink();
            ((IPersistFile)link).Load(shortcutPath, 0);

            var buffer = new StringBuilder(MaxPath);
            int result = ((IShellLinkW)link).GetPath(buffer, MaxPath, IntPtr.Zero, 0);
            if (result != 0 || buffer.Length >= MaxPath - 1) return null;

            string path = buffer.ToString();
            return Path.IsPathFullyQualified(path) && Directory.Exists(path) ? path : null;
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            if (link != null) Marshal.ReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,
            int capacity, IntPtr findData, uint flags);
    }
}
