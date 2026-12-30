using System.IO;

namespace FileEasyManager;

internal sealed record FolderReadResult(List<FileItem> Items, int Skipped);

internal static class FileSystemReader
{
    // https://learn.microsoft.com/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos
    // https://learn.microsoft.com/dotnet/api/system.io.fileinfo.length
    /// <summary>Reads the immediate children of a local folder.</summary>
    public static Task<FolderReadResult> ReadFolderAsync(string path, CancellationToken token) =>
        Task.Run(() => ReadEntries(new DirectoryInfo(path).EnumerateFileSystemInfos(), token), token);

    private static FolderReadResult ReadEntries(IEnumerable<FileSystemInfo> entries, CancellationToken token)
    {
        var items = new List<FileItem>();
        int skipped = 0;
        Exception? firstError = null;

        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                items.Add(new FileItem(
                    Name: entry.Name,
                    FullPath: entry.FullName,
                    IsFolder: entry is DirectoryInfo,
                    SizeBytes: entry is FileInfo file ? file.Length : null,
                    CreatedAt: entry.CreationTime,
                    ModifiedAt: entry.LastWriteTime,
                    Attributes: entry.Attributes));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                firstError ??= ex;
                skipped++;
            }
        }

        token.ThrowIfCancellationRequested();
        if (items.Count == 0 && firstError != null)
            throw new IOException("No entries could be read. " + firstError.Message, firstError);

        return new FolderReadResult(items, skipped);
    }
}
