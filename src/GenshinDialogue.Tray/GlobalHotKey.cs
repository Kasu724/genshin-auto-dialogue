using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GenshinDialogue.Tray;

/// <summary>Registers Ctrl+Alt+F9 against a message-only window.</summary>
internal sealed class GlobalHotKey : IDisposable
{
    private const int HotKeyId = 1;
    private readonly HotKeyWindow _window;
    private bool _disposed;

    public GlobalHotKey()
    {
        _window = new HotKeyWindow(this);
        if (!NativeMethods.RegisterHotKey(_window.Handle, HotKeyId,
                NativeMethods.ModControl | NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
                (uint)Keys.F9))
        {
            int error = Marshal.GetLastPInvokeError();
            RegistrationError = $"{new Win32Exception(error).Message} (Win32 {error})";
            return;
        }

        IsRegistered = true;
    }

    public event EventHandler? Pressed;

    public bool IsRegistered { get; }

    public string? RegistrationError { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (IsRegistered)
        {
            NativeMethods.UnregisterHotKey(_window.Handle, HotKeyId);
        }
        _window.Dispose();
    }

    private void OnHotKey(int id)
    {
        if (!_disposed && id == HotKeyId)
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
                _owner.OnHotKey(m.WParam.ToInt32());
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
        internal const uint ModNoRepeat = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
