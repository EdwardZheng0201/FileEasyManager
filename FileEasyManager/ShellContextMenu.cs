using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace FileEasyManager;

internal static class ShellContextMenu
{
    internal enum Command : uint
    {
        Cancel, Invoked, Open, Pin = 0x8000, Unpin, QuickMove, ClosePrograms, Rename
    }

    private const uint FirstId = 1, LastId = 0x7fff;
    private const uint ByPosition = 0x400, Separator = 0x800;
    private static readonly Guid ShellUIObject = new("3981e225-f559-11d3-8e3a-00c04f6837d5");

    private static bool ShouldOpenInApp(string verb, string[] paths, bool folders) =>
        paths.Length == 1 && verb.Equals("open", StringComparison.OrdinalIgnoreCase) &&
        (folders || paths[0].EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));

    public static Command Show(Window owner, Point position, string[] paths, bool folders, bool pinned, bool canRename)
    {
        var hwnd = new WindowInteropHelper(owner).Handle;
        var source = HwndSource.FromHwnd(hwnd);
        var ids = new IntPtr[paths.Length];
        IShellItemArray? selection = null;
        IContextMenu? shell = null;
        IntPtr menu = IntPtr.Zero;
        try
        {
            for (int i = 0; i < paths.Length; i++)
                Marshal.ThrowExceptionForHR(SHParseDisplayName(paths[i], IntPtr.Zero, out ids[i], 0, out _));

            Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromIDLists((uint)ids.Length, ids, out selection));
            selection.BindToHandler(IntPtr.Zero, ShellUIObject, typeof(IContextMenu).GUID, out shell);
            menu = CreatePopupMenu();
            if (menu == IntPtr.Zero) throw new Win32Exception();

            const uint allowRename = 0x10, extendedVerbs = 0x100;
            uint flags = canRename ? allowRename : 0;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) flags |= extendedVerbs;
            Marshal.ThrowExceptionForHR(shell.QueryContextMenu(menu, 0, FirstId, LastId, flags));

            AddCommands(menu, paths.Length, folders, pinned);
            uint id = Track(source, shell, menu, position);
            if (id == 0) return Command.Cancel;
            if (id > LastId) return (Command)id;

            uint offset = id - FirstId;
            if (paths.Length == 1)
            {
                var verb = new StringBuilder(128);
                const uint verbUnicode = 4;
                if (shell.GetCommandString(offset, verbUnicode, IntPtr.Zero, verb, 128) == 0)
                {
                    string action = verb.ToString();
                    if (canRename && action.Equals("rename", StringComparison.OrdinalIgnoreCase))
                        return Command.Rename;
                    if (ShouldOpenInApp(action, paths, folders))
                        return Command.Open;
                }
            }

            var info = new InvokeInfo
            {
                Size = Marshal.SizeOf<InvokeInfo>(),
                Owner = hwnd,
                Verb = (IntPtr)offset,
                Show = 1
            };
            int result = shell.InvokeCommand(ref info);
            if (result == unchecked((int)0x800704C7)) return Command.Cancel;
            Marshal.ThrowExceptionForHR(result);
            return Command.Invoked;
        }
        finally
        {
            if (menu != IntPtr.Zero) DestroyMenu(menu);
            if (shell != null) Marshal.ReleaseComObject(shell);
            if (selection != null) Marshal.ReleaseComObject(selection);
            foreach (var id in ids) Marshal.FreeCoTaskMem(id);
        }
    }

    private static void AddCommands(IntPtr menu, int count, bool folders, bool pinned)
    {
        uint position = 0;
        void Add(Command command, string label)
        {
            if (!InsertMenuW(menu, position++, ByPosition, (uint)command, label))
                throw new Win32Exception();
        }

        if (folders)
        {
            if (pinned) Add(Command.Unpin, "Unpin from FileEasyManager");
            else Add(Command.Pin, "Pin to FileEasyManager");
            if (count == 1) Add(Command.ClosePrograms, "Close all programs (preview)...");
        }
        Add(Command.QuickMove, "Quick Move (preview)...");
        if (!InsertMenuW(menu, position, ByPosition | Separator, 0, null))
            throw new Win32Exception();
    }

    private static uint Track(HwndSource source, IContextMenu shell, IntPtr menu, Point point)
    {
        var menu3 = shell as IContextMenu3;
        var menu2 = shell as IContextMenu2;
        IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int initPopup = 0x117, draw = 0x2b, measure = 0x2c, menuChar = 0x120;
            if (message is not (initPopup or draw or measure or menuChar)) return IntPtr.Zero;
            if (message is draw or measure && wParam != IntPtr.Zero) return IntPtr.Zero;

            IntPtr result = IntPtr.Zero;
            if (menu3 != null)
                handled = menu3.HandleMenuMsg2(message, wParam, lParam, out result) == 0;
            else if (menu2 != null && message != menuChar)
                handled = menu2.HandleMenuMsg(message, wParam, lParam) == 0;
            return result;
        }

        source.AddHook(HandleMessage);
        try
        {
            const uint returnCommand = 0x100, rightButton = 2;
            return TrackPopupMenuEx(menu, returnCommand | rightButton, (int)point.X, (int)point.Y, source.Handle, IntPtr.Zero);
        }
        finally
        {
            source.RemoveHook(HandleMessage);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeInfo
    {
        public int Size, Mask;
        public IntPtr Owner, Verb, Parameters, Directory;
        public int Show, HotKey;
        public IntPtr Icon;
    }

    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(IntPtr context, in Guid handler, in Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IContextMenu menu);
    }

    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref InvokeInfo info);
        [PreserveSig] int GetCommandString(nuint id, uint flags, IntPtr reserved,
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder verb, uint length);
    }

    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        void QueryContextMenu();
        void InvokeCommand();
        void GetCommandString();
        [PreserveSig] int HandleMenuMsg(int message, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        void QueryContextMenu();
        void InvokeCommand();
        void GetCommandString();
        void HandleMenuMsg();
        [PreserveSig] int HandleMenuMsg2(int message, IntPtr wParam, IntPtr lParam, out IntPtr result);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr id, uint flags, out uint attributes);

    [DllImport("shell32.dll")]
    private static extern int SHCreateShellItemArrayFromIDLists(uint count, IntPtr[] ids, out IShellItemArray selection);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool InsertMenuW(IntPtr menu, uint position, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);
}
