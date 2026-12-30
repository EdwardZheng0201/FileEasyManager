using System.Windows.Interop;
using System.Windows.Threading;

namespace FileEasyManager;

internal sealed class DriveWatcher : IDisposable
{
    private const int DeviceChange = 0x0219;
    private const int NodesChanged = 0x0007, Arrival = 0x8000, Removal = 0x8004;
    private readonly HwndSource source;
    private readonly DispatcherTimer timer = new();
    private bool retry;

    public event EventHandler? Changed;

    public DriveWatcher(HwndSource source)
    {
        this.source = source;
        timer.Tick += OnTick;
        source.AddHook(HandleMessage);
    }

    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == DeviceChange && (int)wParam is NodesChanged or Arrival or Removal)
        {
            timer.Stop();
            retry = true;
            timer.Interval = TimeSpan.FromMilliseconds(350);
            timer.Start();
        }
        return IntPtr.Zero;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        timer.Stop();
        if (retry)
        {
            retry = false;
            timer.Interval = TimeSpan.FromSeconds(2);
            timer.Start();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Tick -= OnTick;
        source.RemoveHook(HandleMessage);
    }
}
