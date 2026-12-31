using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FileEasyManager;

internal static class FileOpener
{
    private const int UserCancelled = 1223;

    public static void Open(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("Select a file with a full path.");

        if (File.GetAttributes(path).HasFlag(FileAttributes.Directory))
            throw new IOException("The selected file is now a folder.");

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == UserCancelled)
        {
            return;
        }
    }
}
