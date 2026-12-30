using System.Runtime.InteropServices;

namespace FileEasyManager;

internal static class KnownFolderPaths
{
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    public static string? GetPath(string folderName) => folderName switch
    {
        "Desktop" => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        "Downloads" => GetDownloadsPath(),
        "Documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "Pictures" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        "Music" => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        "Videos" => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        _ => null
    };

    private static string? GetDownloadsPath()
    {
        int result = SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero, out IntPtr path);
        try
        {
            return result == 0 ? Marshal.PtrToStringUni(path) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid folderId, uint flags, IntPtr token, out IntPtr path);
}
