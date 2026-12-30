using System.Globalization;
using System.Windows.Data;

namespace FileEasyManager;

public sealed class FileItemFormatter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is DriveDisplayItem drive && parameter is "DriveSpace")
            return $"{FormatSize(drive.UsedBytes)} used / {FormatSize(drive.TotalBytes)} total";

        if (value is not FileItem item) return string.Empty;

        return parameter switch
        {
            "Type" when item.IsFolder => "File folder",
            "Type" => item.Extension.Length == 0 ? "File" : item.Extension + " file",
            "Modified" => item.ModifiedAt?.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture) ?? "",
            "Size" when item.IsFolder => "—",
            "Size" or "SizeWithFolders" => item.SizeBytes is long bytes ? FormatSize(bytes) : "—",
            _ => string.Empty
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return $"{bytes / (1024d * 1024 * 1024):0.##} GB";

        if (bytes >= 1024L * 1024)
            return $"{bytes / (1024d * 1024):0.##} MB";

        if (bytes >= 1024L)
            return $"{bytes / 1024d:0.##} KB";

        return $"{bytes} B";
    }
}
