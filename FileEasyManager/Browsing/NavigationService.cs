using System.IO;

namespace FileEasyManager;

internal sealed class NavigationService
{
    private readonly List<BrowseLocation> back = [];
    private readonly List<BrowseLocation> forward = [];
    private Request? pending;
    private CancellationTokenSource? readCancellation;

    public BrowseLocation Current { get; private set; } = BrowseLocation.Home;
    public bool IsBusy => pending != null;
    public bool CanGoBack => back.Count > 0;
    public bool CanGoForward => forward.Count > 0;
    public bool CanGoUp => Current.IsLocal;
    public int Version { get; private set; }

    public enum Direction { Open, Back, Forward }
    public sealed record Request(int Version, BrowseLocation Destination, Direction Direction, CancellationToken Token);

    public Request Open(BrowseLocation destination) => Begin(destination, Direction.Open);
    public Request? Back() => CanGoBack ? Begin(back[^1], Direction.Back) : null;
    public Request? Forward() => CanGoForward ? Begin(forward[^1], Direction.Forward) : null;
    public Request? Up() => LocationResolver.ParentOf(Current) is { } parent ? Open(parent) : null;

    private Request Begin(BrowseLocation destination, Direction direction)
    {
        CancelPending();
        if (destination.IsLocal) readCancellation = new CancellationTokenSource();
        pending = new Request(Version, destination, direction, readCancellation?.Token ?? default);
        return pending;
    }

    public void CancelPending()
    {
        readCancellation?.Cancel();
        readCancellation?.Dispose();
        readCancellation = null;
        pending = null;
        Version++;
    }

    public bool TryFinishRead(Request request)
    {
        if (!ReferenceEquals(request, pending)) return false;
        readCancellation?.Dispose();
        readCancellation = null;
        pending = null;
        return true;
    }

    public bool TryCommit(Request request)
    {
        if (!TryFinishRead(request)) return false;

        switch (request.Direction)
        {
            case Direction.Back:
                back.RemoveAt(back.Count - 1);
                forward.Add(Current);
                break;
            case Direction.Forward:
                forward.RemoveAt(forward.Count - 1);
                back.Add(Current);
                break;
            default:
                if (!SameLocation(Current, request.Destination))
                {
                    back.Add(Current);
                    forward.Clear();
                }
                break;
        }

        Current = request.Destination;
        Version++;
        return true;
    }

    public void UpdateFolderPaths(Func<string, string> update)
    {
        BrowseLocation Updated(BrowseLocation location) =>
            location.IsLocal ? LocationResolver.FromPath(update(location.Path)) : location;

        if (pending != null && Updated(pending.Destination) != pending.Destination) CancelPending();
        Current = Updated(Current);
        foreach (var history in new[] { back, forward })
            for (int i = 0; i < history.Count; i++)
                history[i] = Updated(history[i]);
    }

    public bool RemoveDrives(HashSet<string> roots)
    {
        bool Missing(BrowseLocation location) =>
            location.IsLocal && roots.Contains(Path.GetPathRoot(location.Path)!);

        bool redirected = Missing(Current);
        if (redirected || (pending != null && Missing(pending.Destination))) CancelPending();
        if (redirected) Current = BrowseLocation.ThisPC;

        foreach (var history in new[] { back, forward })
        {
            history.RemoveAll(Missing);
            var next = Current;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (SameLocation(history[i], next)) history.RemoveAt(i);
                else next = history[i];
            }
        }
        return redirected;
    }

    private static bool SameLocation(BrowseLocation left, BrowseLocation right) =>
        left.Kind == right.Kind && left.Path.Equals(right.Path, StringComparison.OrdinalIgnoreCase);
}
