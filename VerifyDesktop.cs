using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class VerifyDesktop
{
    internal const int Down = 0x0002;
    internal const int Up = 0x0004;
    private static readonly Color Blue = Color.FromArgb(93, 132, 177);
    private static readonly Color Orange = Color.FromArgb(198, 139, 97);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args[0] == "--shell")
            return VerifyWindowsDesktop(Path.GetFullPath(args[1]));
        string executable = Path.GetFullPath(args[0]);
        string captureDirectory = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(captureDirectory);
        IntPtr originalForeground = GetForegroundWindow();
        Point originalCursor = Cursor.Position;
        using (Process app = Process.Start(executable))
        using (var surface = new Form())
        {
            try
            {
                Assert(app.WaitForInputIdle(3000), "The EXE started and reached its message loop.");
                using (Process duplicate = Process.Start(executable))
                    Assert(duplicate.WaitForExit(3000) && duplicate.ExitCode == 0, "A second launch exits cleanly.");

                Rectangle desktop = Screen.PrimaryScreen.WorkingArea;
                surface.Text = "ScreenDragBox verification";
                surface.StartPosition = FormStartPosition.Manual;
                surface.FormBorderStyle = FormBorderStyle.None;
                surface.TopMost = true;
                surface.Bounds = new Rectangle(desktop.Left + 60, desktop.Top + 60, 410, 320);
                surface.BackColor = Color.White;
                int events = 0;
                int dragMoves = 0;
                surface.MouseDown += (sender, eventArgs) => events++;
                surface.MouseUp += (sender, eventArgs) => events++;
                surface.MouseMove += (sender, eventArgs) =>
                {
                    if (eventArgs.Button == MouseButtons.Left)
                        dragMoves++;
                };
                surface.Show();
                surface.Activate();
                Wait(120);
                Rectangle area = surface.RectangleToScreen(surface.ClientRectangle);
                Assert(WindowFromPoint(new Point(area.Left + 100, area.Top + 90)) == surface.Handle,
                    "The test surface is under the pointer before input.");

                Move(area, 100, 90);
                Button(Down);
                Wait(125);
                using (Bitmap held = Capture(area))
                    Assert(IsWhiteArea(held, new Rectangle(85, 75, 35, 35)), "Holding at the starting point does not show a frame.");
                Move(area, 102, 92);
                Wait(55);
                using (Bitmap jitter = Capture(area))
                    Assert(IsWhiteArea(jitter, new Rectangle(85, 75, 35, 35)), "Two pixels of pointer movement do not start a drag.");
                Button(Up);
                Wait(60);

                Move(area, 270, 215);
                Button(Down);
                Move(area, 263, 208);
                Wait(40);
                using (Bitmap small = Capture(area))
                {
                    Assert(!IsWhite(small.GetPixel(266, 208)) && IsWhite(small.GetPixel(266, 211)),
                        "Even a small first frame leaves its center clear.");
                }
                Move(area, 162, 143);
                Wait(55);
                using (Bitmap first = Capture(area))
                    Assert(!IsWhite(first.GetPixel(180, 144)) && IsWhiteArea(first, new Rectangle(175, 158, 80, 41)),
                        "The first visible drag frame has a painted border and fully transparent interior.");
                Move(area, 95, 82);
                Wait(85);
                Color firstStart;
                Color firstEnd;
                using (Bitmap second = Capture(area))
                {
                    second.Save(Path.Combine(captureDirectory, "drag.png"));
                    firstStart = second.GetPixel(109, 83);
                    firstEnd = second.GetPixel(255, 214);
                    Assert(ColorDistance(firstStart, Blue) < 35 && ColorDistance(firstEnd, Orange) < 35,
                        "The first gradient changes from muted blue to muted orange.");
                    Assert(IsWhite(second.GetPixel(95, 82)) && IsWhite(second.GetPixel(270, 215)) &&
                        !IsWhite(second.GetPixel(99, 87)) && IsWhiteArea(second, new Rectangle(107, 94, 150, 108)),
                        "The outline follows the pointer with rounded corners and an entirely clear interior.");
                }

                var release = Stopwatch.StartNew();
                Button(Up);
                Wait(75);
                Color early;
                using (Bitmap frame = Capture(area))
                {
                    early = frame.GetPixel(109, 83);
                    Assert(early.R > firstStart.R && early.R < 215, "The original border starts fading after release.");
                }
                Move(area, 140, 83); // Click the visible border while it is fading.
                Button(Down);
                Button(Up);
                Wait(Math.Max(0, 255 - (int)release.ElapsedMilliseconds));
                using (Bitmap middle = Capture(area))
                {
                    middle.Save(Path.Combine(captureDirectory, "fade.png"));
                    Color mid = middle.GetPixel(109, 83);
                    Assert(mid.R > early.R && mid.R < 248, "The same border pixel grows more transparent while the pointer moves away.");
                }
                Assert(events == 6 && dragMoves >= 3 && GetForegroundWindow() == surface.Handle,
                    "Clicks and drag moves reach the underlying window and it retains focus.");
                Wait(Math.Max(0, 560 - (int)release.ElapsedMilliseconds));
                using (Bitmap finished = Capture(area))
                {
                    finished.Save(Path.Combine(captureDirectory, "finished.png"));
                    Assert(IsWhite(finished.GetPixel(109, 83)), "The border is gone after the fade.");
                }

                Move(area, 95, 82);
                Button(Down);
                Move(area, 270, 215);
                Wait(65);
                using (Bitmap next = Capture(area))
                {
                    next.Save(Path.Combine(captureDirectory, "next.png"));
                    Color nextStart = next.GetPixel(109, 83);
                    Color nextEnd = next.GetPixel(255, 214);
                    Assert(ColorDistance(nextStart, firstEnd) < 45 && ColorDistance(nextEnd, firstEnd) > 70,
                        "The second drag begins with the first drag's ending hue and has a new ending hue.");
                }
                Button(Up);

                foreach (Point end in new[] { new Point(310, 255), new Point(85, 255), new Point(310, 75) })
                {
                    Move(area, 190, 155);
                    Button(Down);
                    Move(area, end.X, end.Y);
                    Wait(70);
                    using (Bitmap frame = Capture(area))
                    {
                        int x = (end.X + 190) / 2;
                        int top = Math.Min(end.Y, 155);
                        int bottom = Math.Max(end.Y, 155);
                        Assert(!IsWhite(frame.GetPixel(x, top + 1)) && !IsWhite(frame.GetPixel(x, bottom - 1)) &&
                            IsWhite(frame.GetPixel(x, (top + bottom) / 2)), "The frame renders in drag direction " + end + ".");
                    }
                    Button(Up);
                    Wait(35);
                }

                Move(area, 55, 90);
                Button(Down);
                Move(area, 240, 90);
                Wait(65);
                using (Bitmap horizontal = Capture(area))
                    Assert(!IsWhite(horizontal.GetPixel(120, 90)), "A strictly horizontal drag remains visible.");
                Button(Up);

                PostThreadMessage(app.Threads[0].Id, 0x0012, IntPtr.Zero, IntPtr.Zero);
                Assert(app.WaitForExit(1200) && app.ExitCode == 0, "The test instance shuts down cleanly.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
            finally
            {
                if (GetForegroundWindow() == surface.Handle && (GetAsyncKeyState(1) & 0x8000) != 0)
                    Button(Up);
                surface.Close();
                if (originalForeground != IntPtr.Zero)
                    SetForegroundWindow(originalForeground);
                Cursor.Position = originalCursor;
                if (!app.HasExited)
                    app.Kill();
            }
        }
    }

    private static int VerifyWindowsDesktop(string executable)
    {
        Point startingCursor = Cursor.Position;
        dynamic shell = null;
        try
        {
            Rectangle area = FindBlankDesktopArea();
            if (area.IsEmpty)
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                shell.MinimizeAll();
                Wait(350);
                area = FindBlankDesktopArea();
            }
            if (area.IsEmpty)
            {
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                foreach (Point point in new[] { new Point(work.Left + 45, work.Top + 95),
                    new Point(work.Left + work.Width / 2, work.Top + work.Height / 2) })
                {
                    IntPtr window = WindowFromPoint(point);
                    Console.WriteLine("At {0}: {1} / {2} / {3}", point, WindowClass(window),
                        WindowClass(GetAncestor(window, 1)), WindowClass(GetAncestor(window, 2)));
                    Accessibility.IAccessible accessible;
                    object child;
                    int error = AccessibleObjectFromPoint(point, out accessible, out child);
                    Console.WriteLine("MSAA result {0}, child {1}, role {2}", error, child,
                        accessible == null ? null : accessible.get_accRole(child));
                    if (accessible != null)
                        Marshal.ReleaseComObject(accessible);
                }
            }
            Assert(!area.IsEmpty, "The test found a blank area on the actual Windows desktop.");
            IntPtr desktop = DesktopMarquee.BlankSurfaceAt(area.Location);
            uint thread = GetWindowThreadProcessId(desktop, IntPtr.Zero);
            IntPtr nativeCapture = DragOnDesktop(area, thread);
            Console.WriteLine("Explorer mouse capture during a native drag: {0}.", WindowClass(nativeCapture));
            Wait(120);

            using (var watcher = new DesktopInputWatcher())
            using (Process app = Process.Start(executable))
            {
                try
                {
                    Assert(app.WaitForInputIdle(3000), "The migrated executable is running.");
                    Wait(120);
                    IntPtr utilityCapture = DragOnDesktop(area, thread);
                    Assert(utilityCapture == IntPtr.Zero, "Explorer has no mouse capture during a utility drag on blank desktop space.");
                    Assert(watcher.Presses == 0 && watcher.Releases == 0, "The blank-area drag never reaches the desktop's normal left-button handler.");
                    Move(area, 12, 12);
                    Button(Down);
                    Wait(30);
                    Button(Up);
                    Wait(85);
                    Assert(watcher.Presses == 1 && watcher.Releases == 1 && watcher.Replayed == 2,
                        "A click without a drag still reaches the desktop as one press and release.");
                    PostThreadMessage(app.Threads[0].Id, 0x0012, IntPtr.Zero, IntPtr.Zero);
                    Assert(app.WaitForExit(1200), "The desktop test instance shuts down.");
                }
                finally
                {
                    if (!app.HasExited)
                        app.Kill();
                }
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            if (shell != null)
                shell.UndoMinimizeALL();
            Cursor.Position = startingCursor;
        }
    }

    private static string WindowClass(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    internal static Rectangle FindBlankDesktopArea()
    {
        Rectangle work = Screen.PrimaryScreen.WorkingArea;
        for (int y = work.Top + 75; y < work.Bottom - 200; y += 100)
        for (int x = work.Left + work.Width / 3; x < work.Right - 300; x += 150)
        {
            if (DesktopMarquee.BlankSurfaceAt(new Point(x, y)) != IntPtr.Zero &&
                DesktopMarquee.BlankSurfaceAt(new Point(x + 120, y + 70)) != IntPtr.Zero &&
                DesktopMarquee.BlankSurfaceAt(new Point(x + 249, y + 149)) != IntPtr.Zero)
                return new Rectangle(x, y, 250, 150);
        }
        return Rectangle.Empty;
    }

    private static IntPtr DragOnDesktop(Rectangle area, uint thread)
    {
        Move(area, 0, 0);
        Button(Down);
        try
        {
            Wait(40);
            Move(area, 80, 35);
            Wait(35);
            Move(area, area.Width - 1, area.Height - 1);
            Wait(95);
            var info = new GuiThreadInfo { Size = Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (!GetGUIThreadInfo(thread, ref info))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return info.Capture;
        }
        finally
        {
            Button(Up);
        }
    }

    internal sealed class DesktopInputWatcher : IDisposable
    {
        private readonly MouseObserver callback;
        private readonly IntPtr handle;
        public int Presses, Releases, Replayed;

        public DesktopInputWatcher()
        {
            callback = Observe;
            handle = SetWindowsHookEx(14, callback, GetModuleHandle(null), 0);
            if (handle == IntPtr.Zero)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        private IntPtr Observe(int code, IntPtr eventType, IntPtr data)
        {
            int message = eventType.ToInt32();
            if (code == 0 && (message == 0x0201 || message == 0x0202))
            {
                if (message == 0x0201) Presses++;
                else Releases++;
                if (Marshal.ReadIntPtr(data, IntPtr.Size == 8 ? 24 : 20).ToInt64() ==
                    (long)DesktopMarquee.ReplayedInput.ToUInt64())
                    Replayed++;
            }
            return CallNextHookEx(IntPtr.Zero, code, eventType, data);
        }

        public void Dispose()
        {
            UnhookWindowsHookEx(handle);
        }
    }

    private static void Assert(bool condition, string result)
    {
        if (!condition)
            throw new InvalidOperationException(result);
        Console.WriteLine("PASS " + result);
    }

    private static bool IsWhite(Color color)
    {
        return color.ToArgb() == Color.White.ToArgb();
    }

    private static bool IsWhiteArea(Bitmap bitmap, Rectangle area)
    {
        for (int y = area.Top; y < area.Bottom; y++)
        for (int x = area.Left; x < area.Right; x++)
        {
            if (!IsWhite(bitmap.GetPixel(x, y)))
                return false;
        }
        return true;
    }

    private static int ColorDistance(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    internal static void Wait(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            Thread.Sleep(4);
        } while (clock.ElapsedMilliseconds < milliseconds);
    }

    internal static void Move(Rectangle area, int x, int y)
    {
        Rectangle desktop = SystemInformation.VirtualScreen;
        int targetX = area.Left + x - desktop.Left;
        int targetY = area.Top + y - desktop.Top;
        int absoluteX = (int)(((long)targetX * 65536 + desktop.Width - 1) / desktop.Width);
        int absoluteY = (int)(((long)targetY * 65536 + desktop.Height - 1) / desktop.Height);
        Send(absoluteX, absoluteY, 0xC001);
    }

    internal static void Button(int flags)
    {
        Send(0, 0, flags);
    }

    private static void Send(int x, int y, int flags)
    {
        var input = new Input { Mouse = new MouseInput { X = x, Y = y, Flags = flags } };
        if (SendInput(1, ref input, Marshal.SizeOf(typeof(Input))) != 1)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    internal static Bitmap Capture(Rectangle area)
    {
        var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        bool success;
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr target = graphics.GetHdc();
            try
            {
                success = BitBlt(target, 0, 0, area.Width, area.Height, screen, area.Left, area.Top, 0x40CC0020);
            }
            finally
            {
                graphics.ReleaseHdc(target);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
        if (!success)
        {
            bitmap.Dispose();
            throw new InvalidOperationException("Desktop capture failed.");
        }
        return bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y, Data, Flags, Time;
        public IntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public int Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    private delegate IntPtr MouseObserver(int code, IntPtr eventType, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int kind, MouseObserver callback, IntPtr module, uint thread);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr eventType, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, ref Input input, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point position);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromPoint(Point position, out Accessibility.IAccessible accessible,
        [MarshalAs(UnmanagedType.Struct)] out object child);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(int thread, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
}
