using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class MeasureUsage
{
    private static Process app;
    private static Rectangle area;
    private static int nextMove;
    private static int moves;

    [STAThread]
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        app = Process.GetProcessById(int.Parse(args[0]));
        bool compareHold = args.Length > 1 && args[1] == "--compare-hold";
        bool compareMotion = args.Length > 1 && args[1] == "--motion";
        Application.EnableVisualStyles();
        Point cursor = Cursor.Position;
        IntPtr active = GetForegroundWindow();
        var display = Screen.PrimaryScreen.WorkingArea;
        using (app)
        using (var surface = new Form())
        {
            bool pressed = false;
            try
            {
                Console.WriteLine("PID {0}, work area {1} x {2}, CPUs {3}", app.Id, display.Width, display.Height, Environment.ProcessorCount);
                if (!compareHold && !compareMotion) Measure("idle", 6500, null);
                surface.StartPosition = FormStartPosition.Manual;
                surface.Bounds = new Rectangle(display.Left + 45, display.Top + 45,
                    Math.Min(display.Width - 90, 1500), Math.Min(display.Height - 90, 930));
                surface.FormBorderStyle = FormBorderStyle.None;
                surface.ShowInTaskbar = false;
                surface.BackColor = Color.White;
                surface.TopMost = true;
                surface.Show();
                VerifyDesktop.Wait(130);
                area = surface.RectangleToScreen(surface.ClientRectangle);
                if (WindowFromPoint(new Point(area.Left + 66, area.Top + 66)) != surface.Handle ||
                    (GetAsyncKeyState(1) & 0x8000) != 0)
                    throw new InvalidOperationException("The test surface is unavailable for synthetic input.");

                VerifyDesktop.Move(area, 66, 66);
                VerifyDesktop.Button(VerifyDesktop.Down);
                pressed = true;
                VerifyDesktop.Move(area, 350, 260);
                VerifyDesktop.Wait(125);
                if (VisibleBorders() == 0)
                    throw new InvalidOperationException("No border was shown. The published app may be paused or have settings open.");
                VerifyDesktop.Button(VerifyDesktop.Up);
                pressed = false;
                VerifyDesktop.Wait(700);

                if (compareMotion)
                {
                    CompareMotion();
                    return 0;
                }

                if (compareHold)
                {
                    for (int round = 1; round <= 2; round++)
                    {
                        VerifyDesktop.Move(area, 66, 66);
                        VerifyDesktop.Wait(40);
                        VerifyDesktop.Button(VerifyDesktop.Down);
                        pressed = true;
                        VerifyDesktop.Move(area, 900, 550);
                        VerifyDesktop.Wait(170);
                        Measure("stationary_" + round, 4200, null);
                        VerifyDesktop.Button(VerifyDesktop.Up);
                        pressed = false;
                        VerifyDesktop.Wait(620);
                    }
                    return 0;
                }

                Measure("move_only", 4800, TracePointer);
                VerifyDesktop.Move(area, 66, 66);
                VerifyDesktop.Button(VerifyDesktop.Down);
                pressed = true;
                Measure("drag_live", 6000, TracePointer);
                Measure("drag_held_still", 3300, null);
                VerifyDesktop.Button(VerifyDesktop.Up);
                pressed = false;
                VerifyDesktop.Wait(700);

                int cycle = -1;
                Measure("repeat_drag_and_fade", 6400, elapsed =>
                {
                    int newCycle = elapsed / 800;
                    if (cycle != newCycle)
                    {
                        if (pressed) VerifyDesktop.Button(VerifyDesktop.Up);
                        cycle = newCycle;
                        VerifyDesktop.Move(area, 150, 130);
                        VerifyDesktop.Button(VerifyDesktop.Down);
                        pressed = true;
                        VerifyDesktop.Move(area, 780, 490);
                        moves += 2;
                    }
                    else if (pressed && elapsed % 800 >= 70)
                    {
                        VerifyDesktop.Button(VerifyDesktop.Up);
                        pressed = false;
                    }
                });
                if (pressed)
                {
                    VerifyDesktop.Button(VerifyDesktop.Up);
                    pressed = false;
                }
                surface.Hide();
                Cursor.Position = cursor;
                if (active != IntPtr.Zero) SetForegroundWindow(active);
                VerifyDesktop.Wait(675);
                Measure("idle_after", 5000, null);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
            finally
            {
                if (pressed) VerifyDesktop.Button(VerifyDesktop.Up);
                surface.Hide();
                Cursor.Position = cursor;
                if (active != IntPtr.Zero) SetForegroundWindow(active);
            }
        }
    }

    private static void CompareMotion()
    {
        VerifyDesktop.Move(area, 66, 66);
        VerifyDesktop.Wait(40);
        VerifyDesktop.Button(VerifyDesktop.Down);
        try
        {
            var latency = new List<double>();
            for (int index = 0; index < 35; index++)
            {
                int end = index % 2 == 0 ? 620 : 930;
                var clock = Stopwatch.StartNew();
                VerifyDesktop.Move(area, end, 510);
                int expected = area.Left + end + 1;
                while (VisibleRight() != expected && clock.ElapsedMilliseconds < 160)
                    Thread.Yield();
                latency.Add(clock.Elapsed.TotalMilliseconds);
                Thread.Sleep(36 + index % 11);
            }

            latency.Sort();
            Console.WriteLine("Move to edge update, n={0}, median={1:F2} ms, p95={2:F2} ms, max={3:F2} ms",
                latency.Count, latency[latency.Count / 2], latency[(int)Math.Ceiling(latency.Count * 0.95) - 1], latency[latency.Count - 1]);

            int updates = 0;
            int right = -1;
            int nextInput = 0;
            int input = 0;
            var cpuBefore = Read();
            var time = Stopwatch.StartNew();
            while (time.ElapsedMilliseconds < 5000)
            {
                int elapsed = (int)time.ElapsedMilliseconds;
                if (elapsed >= nextInput)
                {
                    nextInput = (elapsed / 10 + 1) * 10;
                    VerifyDesktop.Move(area, 1020 + (int)(360 * Math.Sin(elapsed * 0.013)),
                        590 + (int)(260 * Math.Sin(elapsed * 0.009)));
                    input++;
                }
                int latest = VisibleRight();
                if (right != latest)
                {
                    updates++;
                    right = latest;
                }
                Thread.Sleep(1);
            }
            Console.WriteLine("Continuous drag, {0} inputs, {1} edge updates, {2:F1} ms process CPU",
                input, updates, Read().Cpu - cpuBefore.Cpu);
        }
        finally { VerifyDesktop.Button(VerifyDesktop.Up); }
    }

    private static int VisibleRight()
    {
        int right = -1;
        EnumWindows((window, state) =>
        {
            int owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != app.Id || !IsWindowVisible(window)) return true;
            var name = new StringBuilder(64);
            GetWindowText(window, name, name.Capacity);
            WindowRect rect;
            if (name.ToString() == "ScreenDragBox Border" && GetWindowRect(window, out rect))
                right = Math.Max(right, rect.Right);
            return true;
        }, IntPtr.Zero);
        return right;
    }

    private static void TracePointer(int elapsed)
    {
        if (elapsed < nextMove)
            return;
        nextMove += 8;
        if (nextMove <= elapsed) nextMove = elapsed + 8;
        int x = 100 + (int)((area.Width - 125) * (0.52 + 0.40 * Math.Sin(elapsed * 0.011)));
        int y = 95 + (int)((area.Height - 115) * (0.53 + 0.39 * Math.Sin(elapsed * 0.007)));
        VerifyDesktop.Move(area, x, y);
        moves++;
    }

    private static void Measure(string scenario, int milliseconds, Action<int> action)
    {
        Sample first = Read();
        long highWs = first.WorkingSet;
        long highPrivate = first.PrivateWorkingSet;
        int maxHandles = first.Handles;
        int maxGdi = first.Gdi;
        int maximumVisiblePixels = 0;
        nextMove = 0;
        moves = 0;
        var watch = Stopwatch.StartNew();
        int nextPoll = 330;
        Sample last = first;
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            int elapsed = (int)watch.ElapsedMilliseconds;
            if (action != null) action(elapsed);
            Application.DoEvents();
            if (elapsed >= nextPoll)
            {
                nextPoll += 330;
                last = Read();
                highWs = Math.Max(highWs, last.WorkingSet);
                highPrivate = Math.Max(highPrivate, last.PrivateWorkingSet);
                maxHandles = Math.Max(maxHandles, last.Handles);
                maxGdi = Math.Max(maxGdi, last.Gdi);
                maximumVisiblePixels = Math.Max(maximumVisiblePixels, VisibleBorders());
            }
            Thread.Sleep(1);
        }
        double seconds = watch.Elapsed.TotalSeconds;
        last = Read();
        Console.WriteLine("{0}: s={1:F2}; cpu_ms={2:F1}; one_core_pct={3:F2}; moves={4}; visible_px={5}; ws_mib={6:F2}->{7:F2} peak={8:F2}; private_ws_mib={9:F2}->{10:F2} peak={11:F2}; commit_mib={12:F2}->{13:F2}; handles={14}->{15} peak={16}; gdi={17}->{18} peak={19}; user={20}->{21}",
            scenario, seconds, last.Cpu - first.Cpu, (last.Cpu - first.Cpu) / (10 * seconds), moves, maximumVisiblePixels,
            MiB(first.WorkingSet), MiB(last.WorkingSet), MiB(highWs),
            MiB(first.PrivateWorkingSet), MiB(last.PrivateWorkingSet), MiB(highPrivate),
            MiB(first.Commit), MiB(last.Commit), first.Handles, last.Handles, maxHandles, first.Gdi, last.Gdi, maxGdi, first.User, last.User);
        Console.Out.Flush();
    }

    private static double MiB(long bytes) { return bytes / 1048576.0; }

    private static Sample Read()
    {
        app.Refresh();
        var counters = new MemoryCounters { Size = (uint)Marshal.SizeOf(typeof(MemoryCounters)) };
        if (!GetProcessMemoryInfo(app.Handle, ref counters, counters.Size))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return new Sample
        {
            Cpu = app.TotalProcessorTime.TotalMilliseconds, WorkingSet = (long)counters.WorkingSet.ToUInt64(),
            PrivateWorkingSet = (long)counters.PrivateWorkingSet.ToUInt64(), Commit = (long)counters.PrivateUsage.ToUInt64(),
            Handles = app.HandleCount, Gdi = GetGuiResources(app.Handle, 0), User = GetGuiResources(app.Handle, 1)
        };
    }

    private static int VisibleBorders()
    {
        int pixels = 0;
        EnumWindows((window, state) =>
        {
            int owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != app.Id || !IsWindowVisible(window)) return true;
            var name = new StringBuilder(64);
            GetWindowText(window, name, name.Capacity);
            WindowRect rect;
            if (name.ToString() == "ScreenDragBox Border" && GetWindowRect(window, out rect))
                pixels += (rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            return true;
        }, IntPtr.Zero);
        return pixels;
    }

    private struct Sample
    {
        public double Cpu;
        public long WorkingSet, PrivateWorkingSet, Commit;
        public int Handles, Gdi, User;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged;
        public UIntPtr Pagefile, PeakPagefile, PrivateUsage, PrivateWorkingSet;
        public ulong SharedCommit;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }
    private delegate bool WindowCallback(IntPtr window, IntPtr state);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint bytes);
    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int flag);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder buffer, int capacity);
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out WindowRect rect);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}
