using System.Runtime.InteropServices;

namespace FileEasyManager;

internal sealed record FileVisibility(bool ShowHidden, bool ShowProtected)
{
    public bool Includes(FileItem item) =>
        item.IsHidden != true || (ShowHidden && (item.IsSystem != true || ShowProtected));

    public static FileVisibility FromWindows()
    {
        const uint SSF_SHOWALLOBJECTS = 0x00000001;
        const uint SSF_SHOWSUPERHIDDEN = 0x00040000;
        SHGetSetSettings(out var state, SSF_SHOWALLOBJECTS | SSF_SHOWSUPERHIDDEN, false);
        return new FileVisibility(state.ShowAllObjects, state.ShowAllObjects && state.ShowSuperHidden);
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    private struct ShellState
    {
        public uint Flags;
        public bool ShowAllObjects => (Flags & 1) != 0;
        public bool ShowSuperHidden => (Flags & (1 << 15)) != 0;
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHGetSetSettings(out ShellState state, uint mask, bool set);
}