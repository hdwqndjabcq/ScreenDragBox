using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool isFirstInstance;
        using (var singleInstance = new Mutex(false, @"Local\ScreenDragBox.1", out isFirstInstance))
        {
            if (!isFirstInstance)
                return;

            Application.EnableVisualStyles();
            try
            {
                using (var app = new TrayApplication())
                    Application.Run(app);
            }
            catch (Exception error)
            {
                MessageBox.Show("屏幕框选提示无法启动。\n\n" + error.Message, "屏幕框选提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}

internal sealed class TrayApplication : ApplicationContext
{
    private const int DragThreshold = 5;
    private const int TimerInterval = 15;
    private static readonly long MinimumDragFrameTicks = Stopwatch.Frequency * 8 / 1000;
    private readonly SettingsStore store;
    private readonly FrameOverlay overlay;
    private readonly GlobalMouse mouse;
    private readonly HotKeyWindow hotKey;
    private readonly System.Windows.Forms.Timer frameTimer;
    private readonly Stopwatch fade = new Stopwatch();
    private readonly ContextMenuStrip menu;
    private readonly ToolStripMenuItem pauseItem;
    private readonly NotifyIcon trayIcon;
    private readonly Icon icon;
    private readonly Action paintPostedDragFrame;

    private AppSettings settings;
    private SettingsWindow settingsWindow;
    private bool paused;
    private bool disposed;
    private bool leftPressed;
    private bool dragging;
    private bool dragFramePending;
    private bool dragFramePosted;
    private long lastDragFrame;
    private IntPtr desktopPress;
    private int cycleIndex = FramePalette.Count - 1;
    private int activeGradient;
    private Point anchor;
    private Rectangle bounds;

    public TrayApplication(SettingsStore store = null)
    {
        this.store = store ?? new SettingsStore();
        settings = this.store.Load();
        try
        {
            overlay = new FrameOverlay();
            frameTimer = new System.Windows.Forms.Timer { Interval = TimerInterval };
            frameTimer.Tick += DrawFrame;
            paintPostedDragFrame = PaintPostedDragFrame;
            menu = new ContextMenuStrip();
            // Create the handle before queuing any replayed desktop click.
            if (menu.Handle == IntPtr.Zero)
                throw new InvalidOperationException("无法创建托盘菜单。");
            pauseItem = new ToolStripMenuItem("暂停框选提示", null, TogglePause);
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripMenuItem("设置…", null, ShowSettings));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("退出", null, (sender, args) => ExitThread()));
            icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            trayIcon = new NotifyIcon
            {
                Icon = icon,
                Text = "屏幕框选提示",
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.MouseDoubleClick += (sender, args) =>
            {
                if (args.Button == MouseButtons.Left)
                    ShowSettings(sender, args);
            };
            hotKey = new HotKeyWindow(() => TogglePause(this, EventArgs.Empty));
            int initialHotKey;
            if (hotKey.TryPrepare(settings.Modifiers, settings.KeyCode, out initialHotKey))
                hotKey.Commit(initialHotKey, settings.Modifiers, settings.KeyCode);
            UpdateTray();
            mouse = new GlobalMouse(HandleMouse, () => leftPressed);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private bool HandleMouse(int message, Point position)
    {
        // Pair a blocked desktop press with its release even if the shortcut interrupted the drag.
        if (message == GlobalMouse.LeftUp && !leftPressed && desktopPress != IntPtr.Zero)
        {
            desktopPress = IntPtr.Zero;
            return true;
        }
        if (paused || settingsWindow != null)
            return false;

        switch (message)
        {
            case GlobalMouse.LeftDown:
                // Check the chord once so a gesture already in progress keeps its original behavior.
                if (!GlobalMouse.ModifiersHeld(settings.DragModifiers))
                    return false;
                if (dragging)
                    FinishDrag();
                anchor = position;
                leftPressed = true;
                desktopPress = DesktopMarquee.BlankSurfaceAt(position);
                return desktopPress != IntPtr.Zero;

            case GlobalMouse.Move:
                if (leftPressed)
                    UpdateDrag(position);
                break;

            case GlobalMouse.LeftUp:
                if (!leftPressed)
                    break;
                UpdateDrag(position);
                leftPressed = false;
                IntPtr desktop = desktopPress;
                desktopPress = IntPtr.Zero;
                if (dragging)
                    FinishDrag();
                else if (desktop != IntPtr.Zero)
                    menu.BeginInvoke((Action)(() => DesktopMarquee.ReplayClick(desktop)));
                return desktop != IntPtr.Zero;
        }
        return false;
    }

    private void UpdateDrag(Point position)
    {
        int deltaX = Math.Abs(position.X - anchor.X);
        int deltaY = Math.Abs(position.Y - anchor.Y);
        if (!dragging && Math.Max(deltaX, deltaY) < DragThreshold)
            return;

        var nextBounds = new Rectangle(Math.Min(anchor.X, position.X), Math.Min(anchor.Y, position.Y),
            deltaX + 1, deltaY + 1);
        if (dragging && nextBounds == bounds)
            return;

        bounds = nextBounds;
        if (!dragging)
        {
            dragging = true;
            if (settings.CycleColors)
                cycleIndex = (cycleIndex + 1) % FramePalette.Count;
            activeGradient = settings.CycleColors ? cycleIndex : settings.FixedGradient;
            fade.Reset();
            frameTimer.Stop();
            lastDragFrame = 0;
        }

        dragFramePending = true;
        if (dragFramePosted)
            return;

        if (DragFrameIsDue())
        {
            dragFramePosted = true;
            menu.BeginInvoke(paintPostedDragFrame);
        }
        else
        {
            // Ensure the final move still renders if it arrived inside the frame limit.
            frameTimer.Start();
        }
    }

    private void PaintPostedDragFrame()
    {
        dragFramePosted = false;
        if (dragging && dragFramePending)
            PaintDragFrame();
    }

    private bool DragFrameIsDue()
    {
        return Stopwatch.GetTimestamp() - lastDragFrame >= MinimumDragFrameTicks;
    }

    private void PaintDragFrame()
    {
        dragFramePending = false;
        frameTimer.Stop();
        lastDragFrame = Stopwatch.GetTimestamp();
        DrawOverlay(255);
    }

    private void FinishDrag()
    {
        dragging = false;
        dragFramePending = false;
        fade.Restart();
        frameTimer.Start();
    }

    private void DrawFrame(object sender, EventArgs args)
    {
        if (dragging)
        {
            frameTimer.Stop();
            if (dragFramePending && !dragFramePosted)
                PaintDragFrame();
            return;
        }

        double remaining = 1.0 - fade.Elapsed.TotalMilliseconds / settings.FadeMilliseconds;
        if (remaining > 0)
        {
            DrawOverlay((byte)Math.Ceiling(255 * remaining));
            return;
        }

        frameTimer.Stop();
        overlay.Hide();
    }

    private void DrawOverlay(byte opacity)
    {
        overlay.Draw(bounds, FramePalette.Start(activeGradient), FramePalette.End(activeGradient), opacity, settings.BorderWidth);
    }

    private void TogglePause(object sender, EventArgs args)
    {
        paused = !paused;
        UpdateTray();
        ClearGesture();
    }

    private void UpdateTray()
    {
        pauseItem.Text = paused ? "恢复框选提示" : "暂停框选提示";
        pauseItem.ShortcutKeyDisplayString = hotKey.Active ? HotKeyWindow.Describe(settings.Modifiers, settings.KeyCode) : "";
        trayIcon.Text = paused ? "屏幕框选提示（已暂停）" : "屏幕框选提示";
    }

    private void ClearGesture()
    {
        leftPressed = false;
        dragging = false;
        dragFramePending = false;
        fade.Reset();
        frameTimer.Stop();
        overlay.Hide();
    }

    private void ShowSettings(object sender, EventArgs args)
    {
        if (settingsWindow != null)
        {
            settingsWindow.Activate();
            return;
        }

        ClearGesture();
        settingsWindow = new SettingsWindow(settings, hotKey.Active, SaveSettings);
        settingsWindow.FormClosed += (window, close) => settingsWindow = null;
        settingsWindow.Show();
        settingsWindow.Activate();
    }

    private string SaveSettings(AppSettings edited)
    {
        if (!edited.IsValid())
            return "请检查设置值。";

        int candidate;
        if (!hotKey.TryPrepare(edited.Modifiers, edited.KeyCode, out candidate))
        {
            if (edited.Modifiers != settings.Modifiers || edited.KeyCode != settings.KeyCode || hotKey.Active)
                return "此快捷键已被占用或不可用，请更换组合。";
        }

        if (!store.TrySave(edited))
        {
            hotKey.Cancel(candidate);
            return "无法保存设置，请检查用户配置目录的写入权限。";
        }

        hotKey.Commit(candidate, edited.Modifiers, edited.KeyCode);
        settings = edited;
        UpdateTray();
        return null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            if (mouse != null) mouse.Dispose();
            if (hotKey != null) hotKey.Dispose();
            if (settingsWindow != null) settingsWindow.Dispose();
            if (frameTimer != null) frameTimer.Dispose();
            if (trayIcon != null) trayIcon.Dispose();
            if (menu != null) menu.Dispose();
            if (icon != null) icon.Dispose();
            if (overlay != null) overlay.Dispose();
        }
        base.Dispose(disposing);
    }
}
