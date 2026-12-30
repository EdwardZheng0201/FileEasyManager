using IOPath = System.IO.Path;

namespace FileEasyManager;

internal enum LocationKind { Home, ThisPC, Drive, Folder }

internal sealed record BrowseLocation(LocationKind Kind, string Path)
{
    public static BrowseLocation Home { get; } = new(LocationKind.Home, "Home");
    public static BrowseLocation ThisPC { get; } = new(LocationKind.ThisPC, "This PC");
    public bool IsLocal => Kind is LocationKind.Drive or LocationKind.Folder;
    public string? FolderPath => IsLocal ? Path : null;

    public static string NormalizePath(string path)
    {
        if (!IOPath.IsPathFullyQualified(path))
            throw new ArgumentException("Enter a full folder path.");

        return IOPath.TrimEndingDirectorySeparator(IOPath.GetFullPath(path));
    }
}
