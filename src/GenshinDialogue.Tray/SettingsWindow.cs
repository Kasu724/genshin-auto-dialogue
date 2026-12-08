namespace GenshinDialogue.Tray;

internal sealed class SettingsWindow : Form
{
    private readonly AppPreferences _preferences;
    private readonly Func<Keys, string?> _changeShortcut;
    private readonly Button _runButton;
    private readonly Label _runIndicator;
    private readonly Label _runStatus;
    private readonly Button _shortcutButton;
    private readonly NumericUpDown _interval;
    private readonly CheckBox _launchInTray;
    private readonly CheckBox _closeToTray;
    private readonly Label _notice;
    private string? _shortcutIssue;
    private bool _restoring;

    internal bool IsCapturingShortcut { get; private set; }

    internal SettingsWindow(AppPreferences preferences, Action toggleRun, Func<Keys, string?> changeShortcut)
    {
        _preferences = preferences;
        _changeShortcut = changeShortcut;
        Text = "Genshin Dialogue Settings";
        Icon = SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(470, 295);
        AutoScaleMode = AutoScaleMode.Font;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 6,
            Dock = DockStyle.Fill,
            Padding = new Padding(20)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var runControls = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 16)
        };
        _runButton = new Button { Text = "Start", Size = new Size(86, 30), Margin = new Padding(0, 0, 10, 0) };
        _runButton.Click += (_, _) => toggleRun();
        _runIndicator = new Label { Text = "●", AutoSize = true, Margin = new Padding(0, 8, 5, 0) };
        _runStatus = new Label { AutoSize = true, MaximumSize = new Size(300, 0), Margin = new Padding(0, 8, 0, 0) };
        runControls.Controls.Add(_runButton);
        runControls.Controls.Add(_runIndicator);
        runControls.Controls.Add(_runStatus);
        layout.Controls.Add(runControls, 0, 0);

        var fields = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 2,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 10)
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        fields.Controls.Add(new Label { Text = "Hotkey", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _shortcutButton = new Button { Width = 196, Height = 28, AccessibleName = "Change hotkey" };
        _shortcutButton.Click += (_, _) => ToggleShortcutCapture();
        _shortcutButton.Leave += (_, _) => CancelShortcutCapture();
        fields.Controls.Add(_shortcutButton, 1, 0);

        fields.Controls.Add(new Label { Text = "Tap interval (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        _interval = new NumericUpDown
        {
            Minimum = 1,
            Maximum = AppPreferences.MaxIntervalMilliseconds,
            Value = preferences.IntervalMilliseconds,
            Increment = 50,
            Width = 100,
            AccessibleName = "Tap interval in milliseconds",
            AccessibleDescription = "Applies on the next start"
        };
        _interval.ValueChanged += SaveInterval;
        fields.Controls.Add(_interval, 1, 1);
        layout.Controls.Add(fields, 0, 1);

        _launchInTray = new CheckBox
        {
            AutoSize = true,
            Checked = preferences.LaunchInTray,
            Text = "Launch directly to the tray"
        };
        _launchInTray.CheckedChanged += SaveLaunchInTray;
        layout.Controls.Add(_launchInTray, 0, 2);

        _closeToTray = new CheckBox
        {
            AutoSize = true,
            Checked = preferences.CloseToTray,
            Text = "Close to tray",
            AccessibleDescription = "Keep the app running in the tray when the window closes"
        };
        _closeToTray.CheckedChanged += SaveCloseToTray;
        layout.Controls.Add(_closeToTray, 0, 3);

        _notice = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            Margin = new Padding(3, 7, 3, 0)
        };
        layout.Controls.Add(_notice, 0, 4);

        var minimize = new Button
        {
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            Text = "Minimize to tray"
        };
        minimize.Click += (_, _) => Hide();
        layout.Controls.Add(minimize, 0, 5);
        Controls.Add(layout);
    }

    internal void ShowRunState(bool running, string status)
    {
        _runButton.Text = running ? "Stop" : "Start";
        _runIndicator.ForeColor = running ? Color.SeaGreen : Color.Firebrick;
        _runStatus.Text = status;
    }

    internal void ShowShortcutState(string? issue)
    {
        _shortcutIssue = issue;
        RestoreShortcutDisplay();
    }

    internal void ShowFromTray()
    {
        _restoring = true;
        try
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }
        finally
        {
            _restoring = false;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!_restoring && WindowState == FormWindowState.Minimized)
        {
            Hide();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && e.CloseReason == CloseReason.UserClosing && _preferences.CloseToTray)
        {
            e.Cancel = true;
            Hide();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!IsCapturingShortcut)
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        if (keyData is Keys.Escape)
        {
            CancelShortcutCapture();
            return true;
        }

        if (keyData is Keys.Tab or (Keys.Shift | Keys.Tab))
        {
            CancelShortcutCapture();
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Keys key = keyData & Keys.KeyCode;
        if (key is Keys.ControlKey or Keys.Menu or Keys.ShiftKey or >= Keys.LShiftKey and <= Keys.RMenu)
        {
            return true;
        }

        if (!GlobalHotKey.IsSupportedShortcut(keyData))
        {
            _notice.Text = "Use a function key other than F12, or hold Ctrl or Alt with a key.";
            return true;
        }

        IsCapturingShortcut = false;
        string? error = _changeShortcut(keyData);
        RestoreShortcutDisplay();
        if (error is not null)
        {
            _notice.Text = error;
        }

        return true;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        CancelShortcutCapture();
        base.OnDeactivate(e);
    }

    private void ToggleShortcutCapture()
    {
        if (IsCapturingShortcut)
        {
            CancelShortcutCapture();
            return;
        }

        IsCapturingShortcut = true;
        _shortcutButton.Text = "Press shortcut…";
        _notice.Text = "Press the new hotkey. Esc cancels.";
    }

    private void CancelShortcutCapture()
    {
        if (IsCapturingShortcut)
        {
            IsCapturingShortcut = false;
            RestoreShortcutDisplay();
        }
    }

    private void RestoreShortcutDisplay()
    {
        _shortcutButton.Text = new KeysConverter().ConvertToInvariantString(_preferences.Shortcut);
        _notice.Text = _shortcutIssue ?? string.Empty;
    }

    private void SaveLaunchInTray(object? sender, EventArgs e)
    {
        bool launchInTray = _launchInTray.Checked;
        if (launchInTray == _preferences.LaunchInTray)
        {
            return;
        }

        if (_preferences.TrySaveLaunchInTray(launchInTray))
        {
            _notice.Text = _shortcutIssue ?? string.Empty;
        }
        else
        {
            _launchInTray.Checked = _preferences.LaunchInTray;
            _notice.Text = "Windows could not save the startup setting.";
        }
    }

    private void SaveCloseToTray(object? sender, EventArgs e)
    {
        bool closeToTray = _closeToTray.Checked;
        if (closeToTray == _preferences.CloseToTray)
        {
            return;
        }

        if (_preferences.TrySaveCloseToTray(closeToTray))
        {
            _notice.Text = _shortcutIssue ?? string.Empty;
        }
        else
        {
            _closeToTray.Checked = _preferences.CloseToTray;
            _notice.Text = "Windows could not save the close setting.";
        }
    }

    private void SaveInterval(object? sender, EventArgs e)
    {
        int milliseconds = (int)_interval.Value;
        if (milliseconds == _preferences.IntervalMilliseconds)
        {
            return;
        }

        if (_preferences.TrySaveInterval(milliseconds))
        {
            _notice.Text = _shortcutIssue ?? string.Empty;
        }
        else
        {
            _interval.Value = _preferences.IntervalMilliseconds;
            _notice.Text = "Windows could not save the tap interval.";
        }
    }
}
