using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GenshinDialogue.Tray;

/// <summary>Registers the run shortcut against a message-only window.</summary>
internal sealed class GlobalHotKey : IDisposable
{
    private readonly HotKeyWindow _window;
    private int _registrationId;
    private bool _disposed;

    public GlobalHotKey(Keys shortcut)
    {
        Shortcut = shortcut;
        _window = new HotKeyWindow(this);
        if (TryRegister(1, shortcut, out string? error))
        {
            _registrationId = 1;
        }

        RegistrationError = error;
    }

    public event EventHandler? Pressed;

    public bool IsRegistered => _registrationId != 0;

    public Keys Shortcut { get; private set; }

    public string? RegistrationError { get; private set; }

    internal static bool IsSupportedShortcut(Keys shortcut)
    {
        Keys key = shortcut & Keys.KeyCode;
        const Keys supportedModifiers = Keys.Control | Keys.Alt | Keys.Shift;
        if ((shortcut & Keys.Modifiers & ~supportedModifiers) != Keys.None
            || key is < Keys.Back or > Keys.OemClear
            || key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.F12
                or >= Keys.LShiftKey and <= Keys.RMenu
            || !Enum.IsDefined(key))
        {
            return false;
        }

        return (shortcut & (Keys.Control | Keys.Alt)) != Keys.None || key is >= Keys.F1 and <= Keys.F24;
    }

    internal bool TryChange(Keys shortcut, Func<bool> save, out string? error)
    {
        if (IsRegistered && shortcut == Shortcut)
        {
            error = null;
            return true;
        }

        // Reserve the new chord before releasing the old one so a conflict leaves it working.
        int newId = _registrationId == 1 ? 2 : 1;
        if (!TryRegister(newId, shortcut, out error))
        {
            return false;
        }

        if (!save())
        {
            NativeMethods.UnregisterHotKey(_window.Handle, newId);
            error = "Windows could not save the shortcut.";
            return false;
        }

        if (IsRegistered)
        {
            NativeMethods.UnregisterHotKey(_window.Handle, _registrationId);
        }

        _registrationId = newId;
        Shortcut = shortcut;
        RegistrationError = null;
        return true;
    }

    private bool TryRegister(int id, Keys shortcut, out string? error)
    {
        if (NativeMethods.RegisterHotKey(_window.Handle, id, GetModifiers(shortcut) | NativeMethods.ModNoRepeat,
                (uint)(shortcut & Keys.KeyCode)))
        {
            error = null;
            return true;
        }

        int code = Marshal.GetLastPInvokeError();
        error = $"{new Win32Exception(code).Message} (Win32 {code})";
        return false;
    }

    private static uint GetModifiers(Keys shortcut) =>
        ((shortcut & Keys.Alt) != Keys.None ? NativeMethods.ModAlt : 0)
        | ((shortcut & Keys.Control) != Keys.None ? NativeMethods.ModControl : 0)
        | ((shortcut & Keys.Shift) != Keys.None ? NativeMethods.ModShift : 0);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (IsRegistered)
        {
            NativeMethods.UnregisterHotKey(_window.Handle, _registrationId);
        }
        _window.Dispose();
    }

    private void OnHotKey(int id, long keyData)
    {
        if (!_disposed && IsRegistered && id == _registrationId
            && (keyData & 0xffff) == GetModifiers(Shortcut)
            && ((keyData >> 16) & 0xffff) == (long)(Shortcut & Keys.KeyCode))
        {
            Pressed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class HotKeyWindow : NativeWindow, IDisposable
    {
        private readonly GlobalHotKey _owner;

        public HotKeyWindow(GlobalHotKey owner)
        {
            _owner = owner;
            CreateHandle(new CreateParams { Caption = "GenshinDialogue.HotKey", Parent = new IntPtr(-3) });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WmHotKey)
            {
                _owner.OnHotKey(m.WParam.ToInt32(), m.LParam.ToInt64());
            }

            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }

    private static class NativeMethods
    {
        internal const int WmHotKey = 0x0312;
        internal const uint ModAlt = 0x0001;
        internal const uint ModControl = 0x0002;
        internal const uint ModShift = 0x0004;
        internal const uint ModNoRepeat = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
