using System.Diagnostics;
using System.Runtime.InteropServices;
using GenshinDialogue.Input;

namespace GenshinDialogue.Probe;

internal static class Program
{
    private const int MaxHoldMs = 250;

    private enum ExtraMessage
    {
        None,
        Character,
        Activation
    }

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length == 10 && args[0] == "--activation-run" && args[2] == "--interval-ms"
            && args[4] == "--delay-ms" && args[6] == "--expect-foreground" && args[8] == "--report"
            && int.TryParse(args[1], out int taps) && taps is >= 1 and <= ActivationRun.MaxTaps
            && int.TryParse(args[3], out int interval) && interval is >= 1 and <= ActivationRun.MaxIntervalMs
            && int.TryParse(args[5], out int activationDelay) && activationDelay is >= 0 and <= 30000
            && TryParseHwnd(args[7], out nint foregroundEditor))
        {
            ActivationRun.Run(taps, interval, activationDelay, foregroundEditor, args[9]);
            return;
        }

        ExtraMessage extraMessage = args.LastOrDefault() switch
        {
            "--with-char" => ExtraMessage.Character,
            "--with-activate" => ExtraMessage.Activation,
            _ => ExtraMessage.None
        };
        if (extraMessage != ExtraMessage.None)
        {
            args = args[..^1];
            if (args.Length == 0 || args[0] is not ("--game" or "--send-receiver"))
            {
                PrintUsage();
                return;
            }
        }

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
            SendToReceiver(receiver, Path.GetFullPath(args[3]), delayMs, holdMs, extraMessage);
            return;
        }

        if (args.Length >= 3 && args[0] == "--game" && args[1] == "--report")
        {
            if (args.Length == 3)
            {
                SendToGame(Path.GetFullPath(args[2]), 0, holdMs, extraMessage);
                return;
            }

            if (args.Length == 7 && args[3] == "--delay-ms"
                && int.TryParse(args[4], out int gameDelay) && gameDelay is >= 0 and <= 30000
                && args[5] == "--expect-foreground" && TryParseHwnd(args[6], out nint expectedForeground))
            {
                SendToGame(Path.GetFullPath(args[2]), gameDelay, holdMs, extraMessage, expectedForeground);
                return;
            }
        }

        PrintUsage();
    }

    private static void PrintUsage() => Console.Error.WriteLine($"""
        Usage:
          GenshinDialogue.Probe.exe --receiver <receiver-log-path>
          GenshinDialogue.Probe.exe --foreground
          GenshinDialogue.Probe.exe --send-receiver <HWND> --report <report-path> [--delay-ms <0..30000>] [--hold-ms <0..{MaxHoldMs}>] [--with-char | --with-activate]
          GenshinDialogue.Probe.exe --game --report <report-path> [--delay-ms <0..30000> --expect-foreground <HWND>] [--hold-ms <0..{MaxHoldMs}>] [--with-char | --with-activate]
          GenshinDialogue.Probe.exe --activation-run <1..{ActivationRun.MaxTaps}> --interval-ms <1..{ActivationRun.MaxIntervalMs}> --delay-ms <0..30000> --expect-foreground <HWND> --report <report-path>
        """);

    private static void SendToReceiver(nint hwnd, string reportPath, int delayMs, int holdMs, ExtraMessage extraMessage)
    {
        if (delayMs > 0) Thread.Sleep(delayMs);

        bool IsReceiver() => ReceiverForm.IsReceiverWindow(hwnd);
        SendAndReport("Controlled receiver", reportPath, hwnd, holdMs, extraMessage,
            () => IsReceiver() ? null : "Target is not the controlled receiver.", IsReceiver);
    }

    private static void SendToGame(string reportPath, int delayMs, int holdMs, ExtraMessage extraMessage, nint expectedForeground = 0)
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

        SendAndReport("Genshin one-shot", reportPath, game.Handle, holdMs, extraMessage,
            () => game.IsCurrent(out string refusal) ? null : refusal, game.OwnsHandle, expectedForeground);
    }

    private static void SendAndReport(string label, string reportPath, nint hwnd, int holdMs, ExtraMessage extraMessage,
        Func<string?> checkEligibility, Func<bool> ownsHandle, nint expectedForeground = 0)
    {
        bool withChar = extraMessage == ExtraMessage.Character;
        bool withActivation = extraMessage == ExtraMessage.Activation;
        string? downRefusal = null;
        string? charResult = withChar ? "Skipped" : null;
        string? activationResult = withActivation ? "Skipped" : null;
        Native.GetCursorPos(out Native.Point mouseBefore);
        bool visibleBefore = Native.IsWindowVisible(hwnd);
        bool minimizedBefore = Native.IsIconic(hwnd);
        nint foregroundBeforeActivation = 0;
        nint foregroundAfterActivation = 0;
        nint foregroundBeforeDown = 0;
        nint foregroundBeforeChar = 0;
        nint foregroundBeforeUp = 0;

        bool CanPress()
        {
            downRefusal = checkEligibility();
            if (downRefusal is not null)
            {
                return false;
            }

            nint foreground = Native.GetForegroundWindow();
            if (expectedForeground != 0 && foreground != expectedForeground)
            {
                downRefusal = $"Expected foreground {FormatHwnd(expectedForeground)}, observed {FormatHwnd(foreground)}.";
                return false;
            }

            if (withActivation)
            {
                if (foreground == 0 || foreground == hwnd)
                {
                    downRefusal = "Activation test requires a separate foreground window.";
                    return false;
                }

                foregroundBeforeActivation = foreground;
                bool activationHandled = Native.TrySendActivationMessage(hwnd, out activationResult);
                foregroundAfterActivation = Native.GetForegroundWindow();
                if (!activationHandled)
                {
                    downRefusal = "The activation message did not complete. No F messages were posted.";
                    return false;
                }

                downRefusal = checkEligibility();
                if (downRefusal is not null)
                {
                    return false;
                }

                foreground = Native.GetForegroundWindow();
                if (foregroundBeforeActivation != foregroundAfterActivation || foregroundBeforeActivation != foreground)
                {
                    downRefusal = "The foreground changed after WM_ACTIVATE. No F messages were posted.";
                    return false;
                }
            }

            foregroundBeforeDown = foreground;
            return true;
        }
        bool CanRelease()
        {
            if (holdMs > 0) Thread.Sleep(holdMs);
            if (!ownsHandle())
            {
                return false;
            }

            if (withChar)
            {
                if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
                {
                    charResult = "Skipped because the window is hidden or minimized";
                }
                else
                {
                    foregroundBeforeChar = Native.GetForegroundWindow();
                    charResult = expectedForeground != 0 && foregroundBeforeChar != expectedForeground
                        ? "Skipped because the foreground changed"
                        : Native.PostFCharacter(hwnd);
                }

                // A rejected character post still allows key-up at the original window.
                if (!ownsHandle())
                {
                    return false;
                }
            }

            foregroundBeforeUp = Native.GetForegroundWindow();
            return true;
        }

        TapResult result = FKeyTransport.SendTap(hwnd, CanPress, CanRelease);
        if (result.Status == TapStatus.InvalidBeforeDown && downRefusal is not null)
        {
            result = result with { Detail = downRefusal };
        }

        nint foregroundAfter = Native.GetForegroundWindow();
        Native.GetCursorPos(out Native.Point mouseAfter);
        string error = result.Win32Error == 0 ? "none" : result.Win32Error.ToString();
        string activationReport = activationResult is null
            ? string.Empty
            : $"WM_ACTIVATE (WA_ACTIVE): {activationResult}\nForeground before WM_ACTIVATE: {FormatHwnd(foregroundBeforeActivation)}\nForeground after WM_ACTIVATE: {FormatHwnd(foregroundAfterActivation)}\n";
        string charReport = charResult is null
            ? string.Empty
            : $"WM_CHAR (U+0046): {charResult}\nForeground before WM_CHAR: {FormatHwnd(foregroundBeforeChar)}\n";
        bool foregroundPreserved = foregroundBeforeDown != 0 && foregroundBeforeDown == foregroundBeforeUp
            && foregroundBeforeDown == foregroundAfter && (!withChar || foregroundBeforeDown == foregroundBeforeChar)
            && (!withActivation || foregroundBeforeDown == foregroundBeforeActivation && foregroundBeforeDown == foregroundAfterActivation);
        WriteText(reportPath, $"""
            {label}
            Target HWND: 0x{hwnd.ToInt64():X}
            Requested F hold: {holdMs} ms
            Result: {result.Status}
            Win32 error: {error}
            Detail: {result.Detail ?? "none"}
            {activationReport}Foreground immediately before WM_KEYDOWN: {FormatHwnd(foregroundBeforeDown)}
            {charReport}Foreground immediately before WM_KEYUP: {FormatHwnd(foregroundBeforeUp)}
            Foreground immediately after posts: {FormatHwnd(foregroundAfter)}
            Foreground preserved through pair: {foregroundPreserved}
            Mouse before: ({mouseBefore.X},{mouseBefore.Y})
            Mouse after: ({mouseAfter.X},{mouseAfter.Y})
            Target visible before/after: {visibleBefore}/{Native.IsWindowVisible(hwnd)}
            Target minimized before/after: {minimizedBefore}/{Native.IsIconic(hwnd)}

            """);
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
    private const int WmActivate = 0x0006;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmChar = 0x0102;
    private readonly TextBox _log;
    private readonly string _logPath;
    private Native.Point? _lastMouse;
    private bool _ready;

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
        Shown += (_, _) =>
        {
            Append($"Receiver PID: {Environment.ProcessId}\r\nReceiver HWND: 0x{Handle.ToInt64():X}\r\nReceiver title: {Text}\r\nReceiver visible: {Native.IsWindowVisible(Handle)}; minimized: {Native.IsIconic(Handle)}\r\nStart a separate text app, leave it foreground, then run --send-receiver with this HWND.\r\n");
            _ready = true;
        };
    }

    protected override void WndProc(ref Message m)
    {
        long value = m.WParam.ToInt64();
        if (_ready && m.Msg == WmActivate && value == 1 && m.LParam == 0)
        {
            Append($"{DateTime.Now:HH:mm:ss.fff} WM_ACTIVATE WA_ACTIVE foreground=0x{Native.GetForegroundWindow().ToInt64():X}\r\n");
        }

        string? message = (m.Msg, value) switch
        {
            (WmKeyDown, 'F') => "WM_KEYDOWN VK_F",
            (WmKeyUp, 'F') => "WM_KEYUP VK_F",
            (WmChar, 'F' or 'f') => $"WM_CHAR U+{value:X4}",
            _ => null
        };
        if (message is not null)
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
            Append($"{DateTime.Now:HH:mm:ss.fff} {message} repeat={repeat} scan=0x{scan:X2} previous={previous} transition={transition} foreground=0x{foreground.ToInt64():X} receiverVisible={Native.IsWindowVisible(Handle)} receiverMinimized={Native.IsIconic(Handle)} mouse=({point.X},{point.Y}) {movement}\r\n");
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
    internal static bool TrySendActivationMessage(nint hwnd, out string detail)
    {
        const uint WmActivate = 0x0006;
        const int WaActive = 1;
        const uint Block = 0x0001;
        const uint AbortIfHung = 0x0002;
        const uint ErrorOnExit = 0x0020;
        const uint TimeoutMs = 250;

        // Wait for the handler before checking foreground and deciding whether to post F.
        bool handled = SendMessageTimeoutW(hwnd, WmActivate, WaActive, 0, Block | AbortIfHung | ErrorOnExit, TimeoutMs, out _) != 0;
        detail = handled ? "Handler returned" : $"SendMessageTimeoutW failed or timed out (Win32 {Marshal.GetLastPInvokeError()})";
        return handled;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint SendMessageTimeoutW(nint hwnd, uint message, nint wParam, nint lParam, uint flags, uint timeoutMs, out nuint result);

    internal static string PostFCharacter(nint hwnd)
    {
        const uint WmChar = 0x0102;
        const int UppercaseF = 'F';
        uint scan = MapVirtualKeyW(UppercaseF, 0) & 0xFFu;
        if (scan == 0)
        {
            return "Skipped because F has no mapped scan code";
        }

        nint keyData = (nint)(1u | (scan << 16));
        return PostMessageW(hwnd, WmChar, UppercaseF, keyData)
            ? "Queued"
            : $"PostMessageW failed with Win32 error {Marshal.GetLastPInvokeError()}";
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);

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
