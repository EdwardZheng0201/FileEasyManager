namespace FileEasyManager;

internal sealed record DriveDisplayItem(
    string RootPath,
    string DisplayName,
    int UsedPercent,
    string SpaceText);