namespace GenshinDialogue.Tray;

internal sealed class SettingsWindow : Form
{
    private readonly CheckBox _launchInTray;
    private readonly Label _saveError;
    private bool _savedLaunchInTray;
    private bool _restoring;

    internal SettingsWindow(bool launchInTray)
    {
        _savedLaunchInTray = launchInTray;
        Text = "Genshin Dialogue Settings";
        Icon = SystemIcons.Application;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(420, 175);
        AutoScaleMode = AutoScaleMode.Font;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 4,
            Dock = DockStyle.Fill,
            Padding = new Padding(20)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _launchInTray = new CheckBox
        {
            AutoSize = true,
            Checked = launchInTray,
            Text = "Launch directly to the tray"
        };
        _launchInTray.CheckedChanged += SaveLaunchInTray;
        layout.Controls.Add(_launchInTray, 0, 0);

        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 0),
            Text = "To reopen this window, right-click the tray icon and choose Open Settings."
        }, 0, 1);

        _saveError = new Label
        {
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 0),
            Text = "Windows could not save the startup setting.",
            Visible = false
        };
        layout.Controls.Add(_saveError, 0, 2);

        var minimize = new Button
        {
            Anchor = AnchorStyles.Right,
            AutoSize = true,
            Text = "Minimize to tray"
        };
        minimize.Click += (_, _) => Hide();
        layout.Controls.Add(minimize, 0, 3);
        Controls.Add(layout);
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
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void SaveLaunchInTray(object? sender, EventArgs e)
    {
        bool launchInTray = _launchInTray.Checked;
        if (launchInTray == _savedLaunchInTray)
        {
            return;
        }

        if (StartupPreference.TrySaveLaunchInTray(launchInTray))
        {
            _savedLaunchInTray = launchInTray;
            _saveError.Visible = false;
        }
        else
        {
            _launchInTray.Checked = _savedLaunchInTray;
            _saveError.Visible = true;
        }
    }
}
