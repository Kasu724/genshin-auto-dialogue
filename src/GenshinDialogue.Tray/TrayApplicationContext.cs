using System.Windows.Forms;

namespace GenshinDialogue.Tray;

/// <summary>Owns the settings window, tray menu, and global shortcut.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly ITrayRun _run;
    private readonly NotifyIcon _trayIcon;
    private readonly SettingsWindow _settings;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _hotKeyItem;
    private readonly GlobalHotKey _hotKey;
    private bool _disposed;

    public TrayApplicationContext(ITrayRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        bool launchInTray = StartupPreference.ReadLaunchInTray();
        _settings = new SettingsWindow(launchInTray);
        _statusItem = new ToolStripMenuItem { Enabled = false };
        _toggleItem = new ToolStripMenuItem();
        _hotKeyItem = new ToolStripMenuItem { Enabled = false };

        _menu = new ContextMenuStrip();
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Open Settings", null, (_, _) => _settings.ShowFromTray()));
        _menu.Items.Add(_toggleItem);
        _menu.Items.Add(_hotKeyItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => ExitThread()));

        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Genshin Dialogue: Off",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _toggleItem.Click += (_, _) => ToggleRun();

        _hotKey = new GlobalHotKey();
        _hotKey.Pressed += (_, _) => ToggleRun();
        _run.StatusChanged += RunStatusChanged;
        RefreshMenu();

        if (!launchInTray)
        {
            _settings.ShowFromTray();
        }
    }

    private void RunStatusChanged(object? sender, EventArgs e) => RefreshMenu();

    private void ToggleRun()
    {
        if (_run.IsRunning)
        {
            _run.Stop();
        }
        else
        {
            _run.Start();
        }
    }

    private void RefreshMenu()
    {
        _statusItem.Text = $"Status: {Truncate(_run.Status, 180)}";
        _toggleItem.Text = _run.IsRunning ? "Stop" : "Start";
        _hotKeyItem.Text = _hotKey.IsRegistered
            ? "Shortcut: Ctrl+Alt+F9"
            : $"Shortcut unavailable: {_hotKey.RegistrationError}";
        _trayIcon.Text = Truncate($"Genshin Dialogue: {_run.Status}", 63);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _run.StatusChanged -= RunStatusChanged;
            _run.Dispose();
            _hotKey.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _menu.Dispose();
            _settings.Dispose();
        }

        base.Dispose(disposing);
    }

    private static string Truncate(string value, int length) =>
        value.Length <= length ? value : value[..(length - 1)] + "…";
}
