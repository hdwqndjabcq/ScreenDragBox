using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class HotKeyWindow : NativeWindow, IDisposable
{
    public const int Alt = 1;
    public const int Control = 2;
    public const int Shift = 4;
    public const int SupportedModifiers = Alt | Control | Shift;
    private const int NoRepeat = 0x4000;
    private const int HotKeyMessage = 0x0312;

    private readonly Action activated;
    private int activeId;
    private int activeModifiers;
    private int activeKey;

    public HotKeyWindow(Action activated)
    {
        this.activated = activated;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    public bool Active { get { return activeId != 0; } }

    public static bool IsValid(int modifiers, int key)
    {
        if (key == 0)
            return modifiers == 0;

        // Ctrl or Alt prevents common typing and Shift-selection gestures from being reserved.
        return (modifiers & (Control | Alt)) != 0 && (modifiers & ~SupportedModifiers) == 0 &&
            ((key >= (int)Keys.F1 && key <= (int)Keys.F11) ||
             (key >= (int)Keys.A && key <= (int)Keys.Z) ||
             (key >= (int)Keys.D0 && key <= (int)Keys.D9));
    }

    public static string KeyName(int key)
    {
        if (key >= (int)Keys.D0 && key <= (int)Keys.D9)
            return (key - (int)Keys.D0).ToString();
        return ((Keys)key).ToString();
    }

    public static string Describe(int modifiers, int key)
    {
        return key == 0 ? string.Empty : FormatChord(modifiers, KeyName(key));
    }

    public static string FormatChord(int modifiers, string baseKey)
    {
        return ((modifiers & Control) != 0 ? "Ctrl + " : "") +
            ((modifiers & Alt) != 0 ? "Alt + " : "") +
            ((modifiers & Shift) != 0 ? "Shift + " : "") + baseKey;
    }

    public bool TryPrepare(int modifiers, int key, out int candidate)
    {
        candidate = 0;
        if (key == 0)
            return true;
        if (Active && modifiers == activeModifiers && key == activeKey)
        {
            candidate = activeId;
            return true;
        }

        int newId = activeId == 1 ? 2 : 1;
        if (!RegisterHotKey(Handle, newId, (uint)(modifiers | NoRepeat), (uint)key))
            return false;
        candidate = newId;
        return true;
    }

    public void Commit(int candidate, int modifiers, int key)
    {
        if (Active && activeId != candidate)
            UnregisterHotKey(Handle, activeId);
        activeId = candidate;
        activeModifiers = modifiers;
        activeKey = key;
    }

    public void Cancel(int candidate)
    {
        if (candidate != 0 && candidate != activeId)
            UnregisterHotKey(Handle, candidate);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotKeyMessage && Active && message.WParam.ToInt32() == activeId)
        {
            activated();
            return;
        }
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (Active)
            UnregisterHotKey(Handle, activeId);
        activeId = 0;
        DestroyHandle();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
