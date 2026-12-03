using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class VerifySettings
{
    private const int Modifiers = HotKeyWindow.Control | HotKeyWindow.Alt;

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Point originalCursor = Cursor.Position;
        string captures = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(captures);
        string path = Path.Combine(Path.GetTempPath(), "ScreenDragBox-verify-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new SettingsStore(path);
            Assert(store.Load().BorderWidth == 4 && store.Load().CycleColors, "Missing settings use the original rendering defaults.");
            using (var app = new TrayApplication(store))
            {
                ContextMenuStrip tray = GetField<ContextMenuStrip>(app, "menu");
                var pause = (ToolStripMenuItem)tray.Items[0];
                var entry = (ToolStripMenuItem)tray.Items[1];
                Assert(tray.Items[3].Text == "退出" && pause.ShortcutKeyDisplayString == "Ctrl + Alt + F9", "Tray exposes pause, settings, exit and the default shortcut.");

                PressHotKey(Keys.F9);
                Assert(pause.Text == "恢复框选提示", "The actual global shortcut pauses the app.");
                pause.PerformClick();
                Assert(pause.Text == "暂停框选提示", "The tray control resumes the app.");

                entry.PerformClick();
                SettingsWindow window = OpenSettings(app);
                entry.PerformClick();
                Assert(ReferenceEquals(window, OpenSettings(app)), "Reopening settings activates the same window.");
                VerifyDesktop.Wait(100);
                SaveWindow(window, Path.Combine(captures, "settings-default.png"));
                Assert(All(window).OfType<Button>().All(button => window.ClientRectangle.Contains(
                    window.RectangleToClient(button.RectangleToScreen(button.ClientRectangle)))),
                    "Both action buttons fit inside the high-DPI dialog.");

                var mode = Find<ComboBox>(window, "渐变模式");
                var fixedGradient = Find<ComboBox>(window, "固定渐变配色");
                var key = Find<ComboBox>(window, "快捷键按键");
                var trigger = Find<ComboBox>(window, "框选触发方式");
                Assert(trigger.SelectedIndex == 0 && trigger.Items.Count == 8, "The default is direct drag and all seven modifier chords are available.");
                Assert(mode.SelectedIndex == 0 && !fixedGradient.Enabled, "Cycle mode keeps the fixed preset control inactive.");
                mode.SelectedIndex = 1;
                fixedGradient.SelectedIndex = 2;
                Find<TextBox>(window, "线宽").Text = "13";
                Find<Button>(window, "保存设置").PerformClick();
                Assert(!window.IsDisposed && Find<Label>(window, "保存状态").Text.Contains("线宽"), "Out-of-range widths stay in the editor with a validation message.");
                Find<TextBox>(window, "线宽").Text = "12";
                Find<TextBox>(window, "淡出时长").Text = "950";
                key.SelectedIndex = 10; // F10 follows the disabled option and F1..F9.
                SaveWindow(window, Path.Combine(captures, "settings-fixed.png"));

                using (var occupied = new HotKeyWindow(() => { }))
                {
                    int reserved;
                    Assert(occupied.TryPrepare(Modifiers, (int)Keys.F10, out reserved), "A second window reserves the test shortcut.");
                    occupied.Commit(reserved, Modifiers, (int)Keys.F10);
                    Find<Button>(window, "保存设置").PerformClick();
                    Assert(!window.IsDisposed && Find<Label>(window, "保存状态").Text.Contains("占用") && !File.Exists(path),
                        "A shortcut conflict shows an error and preserves previous settings.");
                }

                Find<Button>(window, "保存设置").PerformClick();
                var saved = store.Load();
                Assert(window.IsDisposed && !saved.CycleColors && saved.FixedGradient == 2 && saved.BorderWidth == 12 &&
                    saved.FadeMilliseconds == 950 && saved.KeyCode == (int)Keys.F10, "Saving persists the shortcut, width, fixed preset and fade duration.");
                Assert(pause.ShortcutKeyDisplayString == "Ctrl + Alt + F10", "The new shortcut appears on the tray menu immediately.");
                PressHotKey(Keys.F10);
                Assert(pause.Text == "恢复框选提示", "The new shortcut controls the live app.");
                pause.PerformClick();
                using (var white = new Form { StartPosition = FormStartPosition.Manual, TopMost = true,
                    FormBorderStyle = FormBorderStyle.None, BackColor = Color.White, Bounds = new Rectangle(50, 50, 430, 320) })
                {
                    white.Show();
                    VerifyDesktop.Wait(100);
                    Rectangle area = white.RectangleToScreen(white.ClientRectangle);
                    var timer = GetField<Timer>(app, "frameTimer");
                    Color first = SampleDrag(area, timer, true);
                    Color second = SampleDrag(area, timer, false);
                    Assert(Math.Abs(first.R - second.R) + Math.Abs(first.G - second.G) + Math.Abs(first.B - second.B) <= 3,
                        "Two consecutive fixed-mode drags use the same colors. " + first + " and " + second);

                    entry.PerformClick();
                    window = OpenSettings(app);
                    Find<ComboBox>(window, "框选触发方式").SelectedIndex = HotKeyWindow.Control | HotKeyWindow.Shift;
                    Find<Button>(window, "保存设置").PerformClick();
                    Assert(window.IsDisposed && store.Load().DragModifiers == (HotKeyWindow.Control | HotKeyWindow.Shift),
                        "The modifier chord is applied and saved from the settings window.");
                    VerifyModifierGestures(white, area, timer);
                }
                entry.PerformClick();
                window = OpenSettings(app);
                Find<ComboBox>(window, "快捷键按键").SelectedIndex = 11;
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Find<Button>(window, "保存设置").PerformClick();
                    Assert(!window.IsDisposed && Find<Label>(window, "保存状态").Text.Contains("无法保存"),
                        "A blocked configuration file shows an error without closing settings.");
                }
                Assert(store.Load().KeyCode == (int)Keys.F10 && pause.ShortcutKeyDisplayString == "Ctrl + Alt + F10",
                    "Failed persistence keeps the old config and hotkey.");
                window.Close();

                entry.PerformClick();
                window = OpenSettings(app);
                Find<ComboBox>(window, "快捷键按键").SelectedIndex = 0;
                Find<Button>(window, "保存设置").PerformClick();
                Assert(store.Load().KeyCode == 0 && string.IsNullOrEmpty(pause.ShortcutKeyDisplayString), "The shortcut can be disabled from settings.");
            }

            using (var restarted = new TrayApplication(store))
            {
                GetField<ContextMenuStrip>(restarted, "menu").Items[1].PerformClick();
                SettingsWindow window = OpenSettings(restarted);
                Assert(Find<ComboBox>(window, "快捷键按键").SelectedIndex == 0 &&
                    Find<ComboBox>(window, "框选触发方式").SelectedIndex == (HotKeyWindow.Control | HotKeyWindow.Shift) &&
                    Find<TextBox>(window, "线宽").Text == "12" && Find<ComboBox>(window, "渐变模式").SelectedIndex == 1 &&
                    Find<TextBox>(window, "淡出时长").Text == "950", "A fresh app instance restores saved settings.");
                Find<TextBox>(window, "线宽").Text = "5";
                All(window).OfType<Button>().Single(button => button.Text == "取消").PerformClick();
                Assert(window.IsDisposed && store.Load().BorderWidth == 12, "Cancel closes only the settings window and leaves the saved config unchanged.");
            }

            VerifyModifierDesktop(store);
            File.WriteAllText(path, "{\"BorderWidth\":8,\"FadeMilliseconds\":700}");
            Assert(store.Load().BorderWidth == 8 && store.Load().FadeMilliseconds == 700 && store.Load().DragModifiers == 0,
                "A pre-upgrade configuration keeps its settings and defaults to direct drag.");
            File.WriteAllText(path, "not json");
            Assert(store.Load().BorderWidth == 4, "Invalid saved data falls back to usable defaults.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            Cursor.Position = originalCursor;
        }
    }

    private static void VerifyModifierDesktop(SettingsStore store)
    {
        dynamic shell = null;
        try
        {
            Rectangle area = VerifyDesktop.FindBlankDesktopArea();
            if (area.IsEmpty)
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                shell.MinimizeAll();
                VerifyDesktop.Wait(350);
                area = VerifyDesktop.FindBlankDesktopArea();
            }
            Assert(!area.IsEmpty, "The modifier test found blank space on the Windows desktop.");

            using (var watcher = new VerifyDesktop.DesktopInputWatcher())
            using (var app = new TrayApplication(store))
            {
                CheckDesktopDrag(area, app, false);
                Assert(watcher.Presses == 1 && watcher.Releases == 1 && watcher.Replayed == 0,
                    "A desktop drag without the chord reaches Explorer unchanged.");
                CheckDesktopDrag(area, app, true);
                Assert(watcher.Presses == 1 && watcher.Releases == 1 && watcher.Replayed == 0,
                    "A matching desktop drag shows our frame and prevents Explorer's native selection.");
            }
        }
        finally
        {
            if (shell != null)
                shell.UndoMinimizeALL();
        }
    }

    private static void CheckDesktopDrag(Rectangle area, TrayApplication app, bool modifiers)
    {
        VerifyDesktop.Move(area, 0, 0);
        if (modifiers)
        {
            keybd_event((byte)Keys.ControlKey, 0, 0, UIntPtr.Zero);
            keybd_event((byte)Keys.ShiftKey, 0, 0, UIntPtr.Zero);
        }
        VerifyDesktop.Wait(65);
        VerifyDesktop.Button(VerifyDesktop.Down);
        try
        {
            VerifyDesktop.Wait(60);
            VerifyDesktop.Move(area, area.Width - 1, area.Height - 1);
            VerifyDesktop.Wait(120);
            Assert(GetField<bool>(app, "dragging") == modifiers, "Desktop drag follows the saved trigger mode.");
        }
        finally
        {
            VerifyDesktop.Button(VerifyDesktop.Up);
            if (modifiers)
            {
                keybd_event((byte)Keys.ShiftKey, 0, 2, UIntPtr.Zero);
                keybd_event((byte)Keys.ControlKey, 0, 2, UIntPtr.Zero);
            }
            VerifyDesktop.Wait(90);
        }
    }

    private static void VerifyModifierGestures(Form white, Rectangle area, Timer timer)
    {
        white.Activate();
        VerifyDesktop.Wait(90);
        int presses = 0, releases = 0, moves = 0;
        white.MouseDown += (sender, args) => { if (args.Button == MouseButtons.Left) presses++; };
        white.MouseUp += (sender, args) => { if (args.Button == MouseButtons.Left) releases++; };
        white.MouseMove += (sender, args) => { if (args.Button == MouseButtons.Left) moves++; };
        CheckModifierDrag(area, timer, false, false, false);
        CheckModifierDrag(area, timer, true, false, false);
        CheckModifierDrag(area, timer, true, false, true);
        Assert(presses == 3 && releases == 3 && moves >= 3,
            "Plain drags, partial chords and chords completed after mouse-down reach the underlying app without showing a frame. " +
            string.Format("Observed {0} presses, {1} releases and {2} drag moves.", presses, releases, moves));

        CheckModifierDrag(area, timer, true, true, false);
        Assert(presses == 4 && releases == 4 && moves >= 4,
            "A matching modifier drag draws a frame and the underlying app still receives the gesture.");

        VerifyDesktop.Wait(220);
        using (Bitmap image = VerifyDesktop.Capture(area))
            Assert(timer.Enabled && image.GetPixel(285, 39).ToArgb() != Color.White.ToArgb(),
                "A modifier drag fades from its final position after mouse-up.");
        VerifyDesktop.Wait(800);
        using (Bitmap image = VerifyDesktop.Capture(area))
            Assert(!timer.Enabled && image.GetPixel(285, 39).ToArgb() == Color.White.ToArgb(), "The modifier frame finishes fading.");
    }

    private static void CheckModifierDrag(Rectangle area, Timer timer, bool control, bool shift, bool pressShiftLate)
    {
        VerifyDesktop.Move(area, 40, 30);
        if (control) keybd_event((byte)Keys.ControlKey, 0, 0, UIntPtr.Zero);
        if (shift) keybd_event((byte)Keys.ShiftKey, 0, 0, UIntPtr.Zero);
        VerifyDesktop.Wait(45);
        VerifyDesktop.Button(VerifyDesktop.Down);
        try
        {
            VerifyDesktop.Wait(45);
            if (pressShiftLate) keybd_event((byte)Keys.ShiftKey, 0, 0, UIntPtr.Zero);
            VerifyDesktop.Move(area, 260, 175);
            VerifyDesktop.Wait(120);
            using (Bitmap image = VerifyDesktop.Capture(area))
                Assert((image.GetPixel(150, 39).ToArgb() != Color.White.ToArgb()) == shift && !timer.Enabled,
                    "A modifier drag starts only when every selected key was held at mouse-down.");

            if (shift)
            {
                keybd_event((byte)Keys.ShiftKey, 0, 2, UIntPtr.Zero);
                VerifyDesktop.Wait(45);
                VerifyDesktop.Move(area, 310, 175);
                VerifyDesktop.Wait(120);
                using (Bitmap image = VerifyDesktop.Capture(area))
                    Assert(image.GetPixel(285, 39).ToArgb() != Color.White.ToArgb(),
                        "Releasing a modifier during an active drag preserves the gesture until mouse-up.");
            }
        }
        finally
        {
            VerifyDesktop.Button(VerifyDesktop.Up);
            if (shift || pressShiftLate) keybd_event((byte)Keys.ShiftKey, 0, 2, UIntPtr.Zero);
            if (control) keybd_event((byte)Keys.ControlKey, 0, 2, UIntPtr.Zero);
            VerifyDesktop.Wait(55);
        }
    }

    private static Color SampleDrag(Rectangle area, Timer timer, bool verifyFade)
    {
        VerifyDesktop.Move(area, 40, 30);
        VerifyDesktop.Wait(45);
        VerifyDesktop.Button(VerifyDesktop.Down);
        Color color;
        try
        {
            if (verifyFade)
            {
                VerifyDesktop.Move(area, 42, 32);
                VerifyDesktop.Wait(65);
                using (Bitmap image = VerifyDesktop.Capture(area))
                    Assert(!timer.Enabled && image.GetPixel(41, 31).ToArgb() == Color.White.ToArgb(),
                        "Below-threshold motion does not start a frame or its timer.");
            }
            VerifyDesktop.Move(area, 260, 175);
            VerifyDesktop.Wait(120);
            Assert(!timer.Enabled, "The frame timer stops while the pointer is held still.");
            using (Bitmap image = VerifyDesktop.Capture(area))
            {
                color = image.GetPixel(150, 39);
                Assert(color.ToArgb() != Color.White.ToArgb() && image.GetPixel(150, 44).ToArgb() == Color.White.ToArgb(),
                    "The overlay uses the configured 12-pixel width and leaves its center transparent.");
            }

            if (verifyFade)
            {
                VerifyDesktop.Move(area, 310, 175);
                VerifyDesktop.Wait(120);
                using (Bitmap image = VerifyDesktop.Capture(area))
                    Assert(!timer.Enabled && image.GetPixel(285, 39).ToArgb() != Color.White.ToArgb(),
                        "Moving again redraws the expanded frame and the timer returns to idle.");
            }
        }
        finally { VerifyDesktop.Button(VerifyDesktop.Up); }

        if (verifyFade)
        {
            VerifyDesktop.Wait(620);
            Assert(timer.Enabled, "Releasing a stationary frame restarts the timer for fading.");
            using (Bitmap image = VerifyDesktop.Capture(area))
                Assert(image.GetPixel(150, 39).ToArgb() != Color.White.ToArgb(), "The frame remains partway visible after 620 ms with a 950 ms fade.");
            VerifyDesktop.Wait(400);
            Assert(!timer.Enabled, "Finishing the fade stops the frame timer again.");
            using (Bitmap image = VerifyDesktop.Capture(area))
                Assert(image.GetPixel(150, 39).ToArgb() == Color.White.ToArgb(), "The frame disappears by the end of the configured fade.");
        }
        return color;
    }

    private static SettingsWindow OpenSettings(TrayApplication app)
    {
        return GetField<SettingsWindow>(app, "settingsWindow");
    }

    private static T GetField<T>(TrayApplication app, string field)
    {
        return (T)typeof(TrayApplication).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(app);
    }

    private static IEnumerable<Control> All(Control owner)
    {
        return owner.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(All(child)));
    }

    private static T Find<T>(Control owner, string name) where T : Control
    {
        return All(owner).OfType<T>().Single(control => control.AccessibleName == name);
    }

    private static void SaveWindow(Form window, string path)
    {
        window.TopMost = true;
        try
        {
            VerifyDesktop.Wait(70);
            using (Bitmap image = VerifyDesktop.Capture(window.Bounds))
                image.Save(path, ImageFormat.Png);
        }
        finally { window.TopMost = false; }
    }

    private static void Assert(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }

    private static void PressHotKey(Keys key)
    {
        keybd_event((byte)Keys.ControlKey, 0, 0, UIntPtr.Zero);
        keybd_event((byte)Keys.Menu, 0, 0, UIntPtr.Zero);
        keybd_event((byte)key, 0, 0, UIntPtr.Zero);
        keybd_event((byte)key, 0, 2, UIntPtr.Zero);
        keybd_event((byte)Keys.Menu, 0, 2, UIntPtr.Zero);
        keybd_event((byte)Keys.ControlKey, 0, 2, UIntPtr.Zero);
        VerifyDesktop.Wait(110);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
