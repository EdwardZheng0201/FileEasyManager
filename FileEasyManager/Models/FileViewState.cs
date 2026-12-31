namespace FileEasyManager;

internal sealed record FileViewState(
    HashSet<string> SelectedPaths,
    bool HadKeyboardFocus,
    string? FocusedPath,
    int FocusedIndex,
    string? FirstVisiblePath,
    double HorizontalOffset,
    double VerticalOffset,
    double AnchorX,
    double AnchorY);