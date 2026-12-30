using System.IO;

namespace FileEasyManager;

internal static class DriveReader
{
    public static List<DriveDisplayItem> ReadAvailableDrives()
    {
        var drives = new List<DriveDisplayItem>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                drives.Add(new DriveDisplayItem(drive.Name, drive.DriveType, drive.VolumeLabel,
                    drive.TotalSize, drive.TotalFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
        }
        return drives;
    }
}
