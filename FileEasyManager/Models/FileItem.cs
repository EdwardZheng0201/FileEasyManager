using System.IO;

namespace FileEasyManager;

public sealed record FileItem(
    string Name,
    string FullPath,
    bool IsFolder,
    long? SizeBytes = null,
    DateTime? CreatedAt = null,
    DateTime? ModifiedAt = null,
    FileAttributes? Attributes = null,
    string? DisplayLabel = null)
{
    public string? ParentPath => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(FullPath));
    public string Extension => IsFolder ? string.Empty : Path.GetExtension(Name);
    public bool? IsHidden => Attributes?.HasFlag(FileAttributes.Hidden);
    public bool? IsSystem => Attributes?.HasFlag(FileAttributes.System);
    public bool? IsReadOnly => Attributes?.HasFlag(FileAttributes.ReadOnly);
    public string DisplayName => DisplayLabel ?? Name;

    public static FileItem FromFolder(string path, string label)
    {
        string fullPath = BrowseLocation.NormalizePath(path);
        string name = Path.GetFileName(fullPath);
        return new FileItem(name.Length == 0 ? fullPath : name, fullPath, true, DisplayLabel: label);
    }
}
