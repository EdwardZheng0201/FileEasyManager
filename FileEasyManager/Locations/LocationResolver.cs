using System.IO;

namespace FileEasyManager;

internal static class LocationResolver
{
    public static BrowseLocation FromPath(string path)
    {
        string fullPath = BrowseLocation.NormalizePath(path);
        var kind = Path.GetPathRoot(fullPath) == fullPath ? LocationKind.Drive : LocationKind.Folder;
        return new BrowseLocation(kind, fullPath);
    }

    public static BrowseLocation? FromShortcut(string name)
    {
        if (name == "Home") return BrowseLocation.Home;
        if (name == "This PC") return BrowseLocation.ThisPC;

        string? path = KnownFolderPaths.GetPath(name);
        return string.IsNullOrEmpty(path) ? null : FromPath(path);
    }

    public static BrowseLocation? FromAddress(string input)
    {
        input = input.Trim();
        if (input.Equals("Home", StringComparison.OrdinalIgnoreCase)) return BrowseLocation.Home;
        if (input.Equals("This PC", StringComparison.OrdinalIgnoreCase)) return BrowseLocation.ThisPC;
        if (!Path.IsPathRooted(input) && !(input.Length >= 2 && input[1] == ':')) return null;
        if (input.Length == 2 && char.IsAsciiLetter(input[0]) && input[1] == ':') input += '\\';
        return FromPath(input);
    }

    public static BrowseLocation? ParentOf(BrowseLocation location)
    {
        if (!location.IsLocal) return null;
        string? parent = Path.GetDirectoryName(location.Path);
        return parent == null ? BrowseLocation.ThisPC : FromPath(parent);
    }
}
