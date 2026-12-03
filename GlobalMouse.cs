using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class GlobalMouse : IDisposable
{
    public const int Move = 0x0200;
    public const int LeftDown = 0x0201;
    public const int LeftUp = 0x0202;
    private const int LowLevelMouse = 14;
    private static readonly int ExtraInfoOffset = Marshal.OffsetOf(typeof(MouseHookInput), "Extra").ToInt32();

    private readonly Func<int, Point, bool> receive;
    private readonly Func<bool> trackMovement;
    private readonly HookCallback callback;
    private IntPtr hook;

    public GlobalMouse(Func<int, Point, bool> receive, Func<bool> trackMovement)
    {
        this.receive = receive;
        this.trackMovement = trackMovement;
        callback = OnMouse;
        hook = SetWindowsHookEx(LowLevelMouse, callback, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static bool ModifiersHeld(int modifiers)
    {
        return ((modifiers & HotKeyWindow.Control) == 0 || GetAsyncKeyState((int)Keys.ControlKey) < 0) &&
            ((modifiers & HotKeyWindow.Alt) == 0 || GetAsyncKeyState((int)Keys.Menu) < 0) &&
            ((modifiers & HotKeyWindow.Shift) == 0 || GetAsyncKeyState((int)Keys.ShiftKey) < 0);
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        if (code == 0)
        {
            int kind = message.ToInt32();
            if (kind == Move ? trackMovement() : kind == LeftDown || kind == LeftUp)
            {
                if (kind != Move && Marshal.ReadIntPtr(data, ExtraInfoOffset).ToInt64() == (long)DesktopMarquee.ReplayedInput.ToUInt64())
                    return CallNextHookEx(IntPtr.Zero, code, message, data);

                var position = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, sizeof(int)));
                if (receive(kind, position))
                    return new IntPtr(1);
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    public void Dispose()
    {
        if (hook == IntPtr.Zero)
            return;
        UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    private delegate IntPtr HookCallback(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookInput
    {
        public Point Position;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, HookCallback callback, IntPtr module, uint thread);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string moduleName);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
