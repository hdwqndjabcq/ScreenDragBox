using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Accessibility;

internal static class DesktopMarquee
{
    private const int ListRole = 0x21;
    private const int ClientRole = 0x0A;
    public static readonly UIntPtr ReplayedInput = new UIntPtr(0x44524231);

    public static IntPtr BlankSurfaceAt(Point position)
    {
        IntPtr window = WindowFromPoint(position);
        var name = new StringBuilder(64);
        string target = ClassName(window, name);
        bool isView = target == "SHELLDLL_DefView";
        bool isList = target == "SysListView32" && ClassName(GetAncestor(window, 1), name) == "SHELLDLL_DefView";
        if (!isView && !isList)
            return IntPtr.Zero;

        string root = ClassName(GetAncestor(window, 2), name);
        if (root != "Progman" && root != "WorkerW")
            return IntPtr.Zero;

        IntPtr result;
        if (SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 0x0003, 20, out result) == IntPtr.Zero)
            return IntPtr.Zero;

        IAccessible accessible = null;
        try
        {
            object child;
            if (AccessibleObjectFromPoint(position, out accessible, out child) != 0 || accessible == null)
                return IntPtr.Zero;
            object role = accessible.get_accRole(child);
            return role is int && (int)role == (isList ? ListRole : ClientRole) ? window : IntPtr.Zero;
        }
        catch (COMException)
        {
            return IntPtr.Zero;
        }
        finally
        {
            if (accessible != null)
                Marshal.ReleaseComObject(accessible);
        }
    }

    private static string ClassName(IntPtr window, StringBuilder name)
    {
        return GetClassName(window, name, name.Capacity) == 0 ? string.Empty : name.ToString();
    }

    public static void ReplayClick(IntPtr desktop)
    {
        Point position;
        if (!GetCursorPos(out position) || BlankSurfaceAt(position) != desktop)
            return;

        var events = new[]
        {
            new Input { Mouse = new MouseInput { Flags = 0x0002, Extra = ReplayedInput } },
            new Input { Mouse = new MouseInput { Flags = 0x0004, Extra = ReplayedInput } }
        };
        SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(Input)));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y, Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public int Type;
        public MouseInput Mouse;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point position);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromPoint(Point position, out IAccessible accessible,
        [MarshalAs(UnmanagedType.Struct)] out object child);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point position);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
