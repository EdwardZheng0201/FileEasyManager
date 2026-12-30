using System.IO;

namespace FileEasyManager;

internal sealed record DriveDisplayItem(
    string RootPath,
    DriveType Type,
    string VolumeLabel,
    long TotalBytes,
    long FreeBytes)
{
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public int UsedPercent => TotalBytes > 0 ? (int)Math.Clamp(UsedBytes * 100d / TotalBytes, 0, 100) : 0;
    public string DisplayName => $"{Label} ({RootPath.TrimEnd('\\')})";

    private string Label => !string.IsNullOrWhiteSpace(VolumeLabel) ? VolumeLabel : Type switch
    {
        DriveType.Removable => "Removable Disk",
        DriveType.Network => "Network Drive",
        DriveType.CDRom => "Optical Drive",
        _ => "Local Disk"
    };
}
