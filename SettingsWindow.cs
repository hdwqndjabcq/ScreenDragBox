using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class SettingsWindow : Form
{
    private readonly CheckBox control = new CheckBox { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox alt = new CheckBox { Text = "Alt", AutoSize = true };
    private readonly CheckBox shift = new CheckBox { Text = "Shift", AutoSize = true };
    private readonly ComboBox keys = CreateChoices(76, "快捷键按键");
    private readonly ComboBox dragTrigger = CreateChoices(232, "框选触发方式");
    private readonly ComboBox colorMode = CreateChoices(106, "渐变模式");
    private readonly ComboBox fixedGradient = CreateChoices(134, "固定渐变配色");
    private readonly TextBox lineWidth = CreateNumber("线宽");
    private readonly TextBox fade = CreateNumber("淡出时长");
    private readonly Panel preview = new Panel { Size = new Size(60, 30), AccessibleName = "渐变边框预览" };
    private readonly Label status = new Label
    {
        AutoSize = true, ForeColor = Color.Firebrick, MinimumSize = new Size(0, 18),
        Margin = new Padding(0, 4, 0, 3), AccessibleName = "保存状态"
    };

    public SettingsWindow(AppSettings settings, bool hotKeyActive, Func<AppSettings, string> apply)
    {
        SuspendLayout();
        Text = "屏幕框选提示设置";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(490, 302);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;

        keys.Items.Add(new KeyChoice(0));
        AddKeys(Keys.F1, Keys.F11);
        AddKeys(Keys.A, Keys.Z);
        AddKeys(Keys.D0, Keys.D9);
        for (int index = 0; index < keys.Items.Count; index++)
        {
            if (((KeyChoice)keys.Items[index]).Code == settings.KeyCode)
            {
                keys.SelectedIndex = index;
                break;
            }
        }
        control.Checked = (settings.Modifiers & HotKeyWindow.Control) != 0;
        alt.Checked = (settings.Modifiers & HotKeyWindow.Alt) != 0;
        shift.Checked = (settings.Modifiers & HotKeyWindow.Shift) != 0;
        keys.SelectedIndexChanged += (sender, args) =>
        {
            status.Text = "";
            UpdateKeyControls();
        };
        control.CheckedChanged += ClearStatus;
        alt.CheckedChanged += ClearStatus;
        shift.CheckedChanged += ClearStatus;
        UpdateKeyControls();
        if (!hotKeyActive && settings.KeyCode != 0)
            status.Text = "当前快捷键未能注册，请更换组合。";

        dragTrigger.Items.Add("直接左键拖动");
        // The index is the modifier bitmask, from no modifiers through Ctrl + Alt + Shift.
        for (int modifiers = 1; modifiers <= HotKeyWindow.SupportedModifiers; modifiers++)
            dragTrigger.Items.Add(HotKeyWindow.FormatChord(modifiers, "左键拖动"));
        dragTrigger.SelectedIndex = settings.DragModifiers;

        colorMode.Items.AddRange(new object[] { "循环渐变", "固定渐变" });
        for (int index = 0; index < FramePalette.Count; index++)
            fixedGradient.Items.Add(FramePalette.Name(index));
        colorMode.SelectedIndex = settings.CycleColors ? 0 : 1;
        fixedGradient.SelectedIndex = settings.FixedGradient;
        lineWidth.Text = settings.BorderWidth.ToString();
        fade.Text = settings.FadeMilliseconds.ToString();
        colorMode.SelectedIndexChanged += (sender, args) => UpdatePreview();
        fixedGradient.SelectedIndexChanged += (sender, args) => preview.Invalidate();
        lineWidth.TextChanged += (sender, args) =>
        {
            status.Text = "";
            preview.Invalidate();
        };
        fade.TextChanged += ClearStatus;
        preview.Paint += PaintPreview;
        UpdatePreview();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(20, 18, 20, 16),
            ColumnCount = 2, RowCount = 7
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < layout.RowCount; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        AddRow(layout, 0, "触发方式", CreateRow(dragTrigger));
        AddRow(layout, 1, "启停快捷键", CreateRow(control, alt, shift, keys));
        AddRow(layout, 2, "线宽", CreateRow(lineWidth, Unit("像素")));
        AddRow(layout, 3, "配色", CreateRow(colorMode, fixedGradient, preview));
        AddRow(layout, 4, "淡出时长", CreateRow(fade, Unit("毫秒")));
        layout.Controls.Add(status, 0, 5);
        layout.SetColumnSpan(status, 2);

        var save = new Button { Text = "保存", Width = 86, Height = 30, AccessibleName = "保存设置" };
        var cancel = new Button { Text = "取消", Width = 86, Height = 30, DialogResult = DialogResult.Cancel };
        cancel.Click += (sender, args) => Close();
        save.Click += (sender, args) => Save(apply);
        var buttons = CreateRow(save, cancel);
        buttons.FlowDirection = FlowDirection.RightToLeft;
        buttons.Anchor = AnchorStyles.Right;
        buttons.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);
        AcceptButton = save;
        CancelButton = cancel;
        Controls.Add(layout);
        ResumeLayout(true);
    }

    private int SelectedKey { get { return ((KeyChoice)keys.SelectedItem).Code; } }

    private void ClearStatus(object sender, EventArgs args)
    {
        status.Text = "";
    }

    private void UpdateKeyControls()
    {
        bool enabled = SelectedKey != 0;
        control.Enabled = alt.Enabled = shift.Enabled = enabled;
    }

    private void UpdatePreview()
    {
        fixedGradient.Enabled = colorMode.SelectedIndex == 1;
        preview.Invalidate();
    }

    private void PaintPreview(object sender, PaintEventArgs args)
    {
        int index = colorMode.SelectedIndex == 0 ? 0 : fixedGradient.SelectedIndex;
        int width;
        if (!int.TryParse(lineWidth.Text, out width) || width < AppSettings.MinBorderWidth || width > AppSettings.MaxBorderWidth)
            width = 4;
        var size = new Size(Math.Max(1, preview.ClientSize.Width - 6), Math.Max(1, preview.ClientSize.Height - 6));
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        args.Graphics.TranslateTransform(3, 3);
        using (var path = FrameOverlay.CreateOutline(size, width))
        using (var gradient = new LinearGradientBrush(PointF.Empty, new PointF(size.Width, size.Height),
            FramePalette.Start(index), FramePalette.End(index)))
            args.Graphics.FillPath(gradient, path);
    }

    private void Save(Func<AppSettings, string> apply)
    {
        int width, duration;
        if (!int.TryParse(lineWidth.Text, out width) || width < AppSettings.MinBorderWidth || width > AppSettings.MaxBorderWidth)
        {
            status.Text = "请输入 " + AppSettings.MinBorderWidth + "–" + AppSettings.MaxBorderWidth + " 像素的线宽。";
            lineWidth.Focus();
            return;
        }
        if (!int.TryParse(fade.Text, out duration) || duration < AppSettings.MinFade || duration > AppSettings.MaxFade)
        {
            status.Text = "请输入 " + AppSettings.MinFade + "–" + AppSettings.MaxFade + " 毫秒的淡出时长。";
            fade.Focus();
            return;
        }

        int key = SelectedKey;
        int modifiers = key == 0 ? 0 :
            (control.Checked ? HotKeyWindow.Control : 0) |
            (alt.Checked ? HotKeyWindow.Alt : 0) |
            (shift.Checked ? HotKeyWindow.Shift : 0);
        if (!HotKeyWindow.IsValid(modifiers, key))
        {
            status.Text = "快捷键至少需要勾选 Ctrl 或 Alt。";
            return;
        }

        var edited = new AppSettings
        {
            Modifiers = modifiers, KeyCode = key, BorderWidth = width,
            DragModifiers = dragTrigger.SelectedIndex,
            CycleColors = colorMode.SelectedIndex == 0, FixedGradient = fixedGradient.SelectedIndex,
            FadeMilliseconds = duration
        };
        string error = apply(edited);
        if (error == null)
            Close();
        else
            status.Text = error;
    }

    private void AddKeys(Keys first, Keys last)
    {
        for (int code = (int)first; code <= (int)last; code++)
            keys.Items.Add(new KeyChoice(code));
    }

    private static ComboBox CreateChoices(int width, string name)
    {
        return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name };
    }

    private static TextBox CreateNumber(string name)
    {
        return new TextBox { Width = 76, MaxLength = 4, AccessibleName = name };
    }

    private static Label Unit(string text)
    {
        return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 6, 0, 0) };
    }

    private static FlowLayoutPanel CreateRow(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Margin = new Padding(0, 0, 0, 8)
        };
        row.Controls.AddRange(controls);
        return row;
    }

    private static void AddRow(TableLayoutPanel layout, int index, string caption, Control contents)
    {
        var label = new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 7, 10, 0) };
        layout.Controls.Add(label, 0, index);
        layout.Controls.Add(contents, 1, index);
    }

    private sealed class KeyChoice
    {
        public readonly int Code;

        public KeyChoice(int code)
        {
            Code = code;
        }

        public override string ToString()
        {
            return Code == 0 ? "无" : HotKeyWindow.KeyName(Code);
        }
    }
}
