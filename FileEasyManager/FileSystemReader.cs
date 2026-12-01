using System.IO;

namespace FileEasyManager;

internal static class FileSystemReader
{
    // https://learn.microsoft.com/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos
    // https://learn.microsoft.com/dotnet/api/system.io.fileinfo.length
    /// <summary>Reads the immediate children of a local folder.</summary>
    public static List<FileItem> ReadFolder(string path)
    {
        var folder = new DirectoryInfo(Path.GetFullPath(path));
        var items = new List<FileItem>();

        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            items.Add(new FileItem(
                Name: entry.Name,
                FullPath: entry.FullName,
                IsFolder: entry is DirectoryInfo,
                SizeBytes: entry is FileInfo file ? file.Length : null,
                ModifiedAt: entry.LastWriteTime));
        }

        return items;
    }
}

internal sealed record FileItem(
    string Name,
    string FullPath,
    bool IsFolder,
    long? SizeBytes,
    DateTime ModifiedAt);