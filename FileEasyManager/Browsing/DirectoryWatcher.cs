using System.IO;

namespace FileEasyManager;

internal sealed class DirectoryWatcher : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private readonly Action<DirectoryWatcher> notify;
    private long lastChange;
    private volatile bool failed;

    public string Path => watcher.Path;
    public bool Available => !failed;
    public bool Pending => Interlocked.Read(ref lastChange) != 0;
    public long QuietMilliseconds => Environment.TickCount64 - Interlocked.Read(ref lastChange);

    public DirectoryWatcher(string path, Action<DirectoryWatcher> notify)
    {
        this.notify = notify;
        watcher = new FileSystemWatcher(path)
        {
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes
        };
        watcher.Created += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
        watcher.Changed += Changed;
        watcher.Error += (_, _) =>
        {
            failed = true;
            Signal();
        };

        try { watcher.EnableRaisingEvents = true; }
        catch
        {
            watcher.Dispose();
            throw;
        }
    }

    private void Changed(object sender, FileSystemEventArgs e) => Signal();

    private void Signal()
    {
        if (Interlocked.Exchange(ref lastChange, Environment.TickCount64) == 0)
            notify(this);
    }

    public void Acknowledge() => Interlocked.Exchange(ref lastChange, 0);

    public void Dispose() => watcher.Dispose();
}
