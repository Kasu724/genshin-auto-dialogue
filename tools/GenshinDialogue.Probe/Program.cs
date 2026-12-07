using System.Diagnostics;
using System.Runtime.InteropServices;
using GenshinDialogue.Input;

namespace GenshinDialogue.Probe;

internal static class Program
{
    private const int MaxHoldMs = 250;

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        int holdMs = 0;
        if (args.Length >= 2 && args[^2] == "--hold-ms")
        {
            if (args[0] is not ("--game" or "--send-receiver")
                || !int.TryParse(args[^1], out holdMs) || holdMs is < 0 or > MaxHoldMs)
            {
                PrintUsage();
                return;
            }

            args = args[..^2];
        }

        if (args.Length == 2 && args[0] == "--receiver")
        {
            Application.Run(new ReceiverForm(Path.GetFullPath(args[1])));
            return;
        }

        if (args.Length == 1 && args[0] == "--foreground")
        {
            Application.Run(new ForegroundForm());
            return;
        }

        if (args.Length is 4 or 6 && args[0] == "--send-receiver" && args[2] == "--report" && TryParseHwnd(args[1], out nint receiver)
            && (args.Length == 4 || (args[4] == "--delay-ms" && int.TryParse(args[5], out int delay) && delay is >= 0 and <= 30000)))
        {
            int delayMs = args.Length == 6 ? int.Parse(args[5]) : 0;
            SendToReceiver(receiver, Path.GetFullPath(args[3]), delayMs, holdMs);
            return;
        }

        if (args.Length >= 3 && args[0] == "--game" && args[1] == "--report")
        {
            if (args.Length == 3)
            {
                SendToGame(Path.GetFullPath(args[2]), 0, holdMs);
                return;
            }

            if (args.Length == 7 && args[3] == "--delay-ms"
                && int.TryParse(args[4], out int gameDelay) && gameDelay is >= 0 and <= 30000
                && args[5] == "--expect-foreground" && TryParseHwnd(args[6], out nint expectedForeground))
            {
                SendToGame(Path.GetFullPath(args[2]), gameDelay, holdMs, expectedForeground);
                return;
            }
        }

        PrintUsage();
    }

    private static void PrintUsage() => Console.Error.WriteLine($"""
        Usage:
          GenshinDialogue.Probe.exe --receiver <receiver-log-path>
          GenshinDialogue.Probe.exe --foreground
          GenshinDialogue.Probe.exe --send-receiver <HWND> --report <report-path> [--delay-ms <0..30000>] [--hold-ms <0..{MaxHoldMs}>]
          GenshinDialogue.Probe.exe --game --report <report-path> [--delay-ms <0..30000> --expect-foreground <HWND>] [--hold-ms <0..{MaxHoldMs}>]
        """);

    private static void SendToReceiver(nint hwnd, string reportPath, int delayMs, int holdMs)
    {
        if (delayMs > 0) Thread.Sleep(delayMs);
        Native.GetCursorPos(out Native.Point mouseBefore);
        bool visibleBefore = Native.IsWindowVisible(hwnd);
        bool minimizedBefore = Native.IsIconic(hwnd);
        nint foregroundBeforeDown = 0;
        nint foregroundBeforeUp = 0;
        bool ValidForDown()
        {
            bool valid = ReceiverForm.IsReceiverWindow(hwnd);
            if (valid) foregroundBeforeDown = Native.GetForegroundWindow();
            return valid;
        }
        bool ValidForUp()
        {
            if (holdMs > 0) Thread.Sleep(holdMs);
            bool valid = ReceiverForm.IsReceiverWindow(hwnd);
            if (valid) foregroundBeforeUp = Native.GetForegroundWindow();
            return valid;
        }
        TapResult result = FKeyTransport.SendTap(hwnd, ValidForDown, ValidForUp);
        nint foregroundAfter = Native.GetForegroundWindow();
        Native.GetCursorPos(out Native.Point mouseAfter);
        WriteReport(reportPath, "Controlled receiver", hwnd, foregroundBeforeDown, foregroundBeforeUp, foregroundAfter,
            mouseBefore, mouseAfter, visibleBefore, minimizedBefore, Native.IsWindowVisible(hwnd), Native.IsIconic(hwnd), holdMs, result);
    }

    private static void SendToGame(string reportPath, int delayMs, int holdMs, nint expectedForeground = 0)
    {
        if (delayMs > 0)
        {
            Thread.Sleep(delayMs);
        }

        var game = GenshinDialogue.Targeting.GenshinWindow.Find(out string reason);
        if (game is null)
        {
            WriteText(reportPath, $"Genshin one-shot\r\nTarget lookup failed: {reason}\r\n");
            return;
        }

        Native.GetCursorPos(out Native.Point mouseBefore);
        bool visibleBefore = Native.IsWindowVisible(game.Handle);
        bool minimizedBefore = Native.IsIconic(game.Handle);
        nint foregroundBeforeDown = 0;
        nint foregroundBeforeUp = 0;
        bool CanPress()
        {
            if (!game.IsCurrent(out reason))
            {
                return false;
            }

            foregroundBeforeDown = Native.GetForegroundWindow();
            if (expectedForeground != 0 && foregroundBeforeDown != expectedForeground)
            {
                reason = $"Expected foreground {FormatHwnd(expectedForeground)}, observed {FormatHwnd(foregroundBeforeDown)}.";
                return false;
            }

            return true;
        }
        bool CanRelease()
        {
            if (holdMs > 0) Thread.Sleep(holdMs);
            bool valid = game.OwnsHandle();
            if (valid) foregroundBeforeUp = Native.GetForegroundWindow();
            return valid;
        }
        TapResult result = FKeyTransport.SendTap(game.Handle, CanPress, CanRelease);
        if (result.Status == TapStatus.InvalidBeforeDown && reason.Length > 0)
        {
            result = result with { Detail = reason };
        }
        nint foregroundAfter = Native.GetForegroundWindow();
        Native.GetCursorPos(out Native.Point mouseAfter);
        WriteReport(reportPath, "Genshin one-shot", game.Handle, foregroundBeforeDown, foregroundBeforeUp, foregroundAfter,
            mouseBefore, mouseAfter, visibleBefore, minimizedBefore, Native.IsWindowVisible(game.Handle), Native.IsIconic(game.Handle), holdMs, result);
    }

    private static void WriteReport(string path, string label, nint target, nint foregroundBeforeDown, nint foregroundBeforeUp, nint foregroundAfter,
        Native.Point mouseBefore, Native.Point mouseAfter, bool visibleBefore, bool minimizedBefore,
        bool visibleAfter, bool minimizedAfter, int holdMs, TapResult result)
    {
        string error = result.Win32Error == 0 ? "none" : result.Win32Error.ToString();
        WriteText(path, $"{label}\r\nTarget HWND: 0x{target.ToInt64():X}\r\nRequested F hold: {holdMs} ms\r\nResult: {result.Status}\r\nWin32 error: {error}\r\nDetail: {result.Detail ?? "none"}\r\nForeground immediately before WM_KEYDOWN: {FormatHwnd(foregroundBeforeDown)}\r\nForeground immediately before WM_KEYUP: {FormatHwnd(foregroundBeforeUp)}\r\nForeground immediately after posts: {FormatHwnd(foregroundAfter)}\r\nForeground preserved through pair: {foregroundBeforeDown != 0 && foregroundBeforeDown == foregroundBeforeUp && foregroundBeforeUp == foregroundAfter}\r\nMouse before: ({mouseBefore.X},{mouseBefore.Y})\r\nMouse after: ({mouseAfter.X},{mouseAfter.Y})\r\nTarget visible before/after: {visibleBefore}/{visibleAfter}\r\nTarget minimized before/after: {minimizedBefore}/{minimizedAfter}\r\n");
    }

    private static string FormatHwnd(nint handle) => handle == 0 ? "unavailable" : $"0x{handle.ToInt64():X}";

    private static void WriteText(string path, string contents)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(path, contents);
    }

    private static bool TryParseHwnd(string text, out nint hwnd)
    {
        string value = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        if (long.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out long parsed))
        {
            hwnd = (nint)parsed;
            return hwnd != 0;
        }
        hwnd = 0;
        return false;
    }
}

internal sealed class ReceiverForm : Form
{
    private const string ReceiverTitlePrefix = "Genshin Dialogue Probe Receiver - F Pair Logger";
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private readonly TextBox _log;
    private readonly string _logPath;
    private Native.Point? _lastMouse;

    internal ReceiverForm(string logPath)
    {
        _logPath = logPath;
        Text = MakeReceiverTitle(Environment.ProcessId);
        Width = 760;
        Height = 400;
        StartPosition = FormStartPosition.CenterScreen;
        _log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        Controls.Add(_log);
        string? directory = Path.GetDirectoryName(_logPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(_logPath, string.Empty);
        Shown += (_, _) => Append($"Receiver PID: {Environment.ProcessId}\r\nReceiver HWND: 0x{Handle.ToInt64():X}\r\nReceiver title: {Text}\r\nReceiver visible: {Native.IsWindowVisible(Handle)}; minimized: {Native.IsIconic(Handle)}\r\nStart a separate text app, leave it foreground, then run --send-receiver with this HWND.\r\n");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is WmKeyDown or WmKeyUp && m.WParam.ToInt64() == 0x46)
        {
            long bits = m.LParam.ToInt64();
            uint repeat = (uint)(bits & 0xFFFF);
            uint scan = (uint)((bits >> 16) & 0xFF);
            bool previous = ((bits >> 30) & 1) != 0;
            bool transition = ((bits >> 31) & 1) != 0;
            Native.GetCursorPos(out Native.Point point);
            string movement = _lastMouse is Native.Point last ? $"delta=({point.X - last.X},{point.Y - last.Y})" : "delta=first";
            _lastMouse = point;
            nint foreground = Native.GetForegroundWindow();
            Append($"{DateTime.Now:HH:mm:ss.fff} {(m.Msg == WmKeyDown ? "WM_KEYDOWN" : "WM_KEYUP")} VK_F repeat={repeat} scan=0x{scan:X2} previous={previous} transition={transition} foreground=0x{foreground.ToInt64():X} receiverVisible={Native.IsWindowVisible(Handle)} receiverMinimized={Native.IsIconic(Handle)} mouse=({point.X},{point.Y}) {movement}\r\n");
        }
        base.WndProc(ref m);
    }

    internal static bool IsReceiverWindow(nint hwnd)
    {
        if (hwnd == 0 || !Native.IsWindow(hwnd)) return false;
        _ = Native.GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using Process process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, "GenshinDialogue.Probe", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Native.GetWindowTitle(hwnd), MakeReceiverTitle((int)pid), StringComparison.Ordinal);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static string MakeReceiverTitle(int pid) => $"{ReceiverTitlePrefix} [pid={pid}]";

    private void Append(string text)
    {
        if (_log.IsDisposed) return;
        _log.AppendText(text);
        string? directory = Path.GetDirectoryName(_logPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.AppendAllText(_logPath, text);
    }
}

internal sealed class ForegroundForm : Form
{
    internal ForegroundForm()
    {
        Text = "Genshin Dialogue Probe Foreground Text";
        Width = 700;
        Height = 300;
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            AcceptsTab = true,
            Font = new Font("Consolas", 12)
        });
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        internal int X;
        internal int Y;
    }

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindow(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW")]
    private static extern int GetWindowText(nint hwnd, System.Text.StringBuilder text, int maxCount);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    internal static string GetWindowTitle(nint hwnd)
    {
        var text = new System.Text.StringBuilder(512);
        _ = GetWindowText(hwnd, text, text.Capacity);
        return text.ToString();
    }
}
