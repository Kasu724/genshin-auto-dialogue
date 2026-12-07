using System.Diagnostics;
using GenshinDialogue.Input;
using GenshinDialogue.Targeting;

namespace GenshinDialogue.Probe;

internal static class ActivationRun
{
    internal const int MaxTaps = 8;
    internal const int MaxIntervalMs = 5_000;

    internal static void Run(int taps, int intervalMs, int delayMs, nint editor, string reportPath)
    {
        string fullPath = Path.GetFullPath(reportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        using var report = new StreamWriter(fullPath) { AutoFlush = true };
        report.WriteLine($"Requested {taps} taps, {intervalMs} ms apart. Expected foreground HWND: 0x{editor:X}.");
        Thread.Sleep(delayMs);

        GenshinWindow? game = GenshinWindow.Find(out string reason);
        if (game is null)
        {
            report.WriteLine($"Stopped before input. {reason}");
            return;
        }

        if (game.Handle == editor || Native.GetForegroundWindow() != editor)
        {
            report.WriteLine("Stopped before input. The separate editor must be foreground.");
            return;
        }

        var clock = Stopwatch.StartNew();
        for (int tap = 1; tap <= taps; tap++)
        {
            Thread.Sleep(intervalMs);
            nint before = Native.GetForegroundWindow();
            Native.GetCursorPos(out Native.Point mouseBefore);
            TapResult result = FKeyTransport.SendActivatedTap(game.Handle, () => game.IsCurrent(out reason), game.OwnsHandle, editor);
            nint after = Native.GetForegroundWindow();
            Native.GetCursorPos(out Native.Point mouseAfter);
            report.WriteLine($"{DateTime.Now:HH:mm:ss.fff} Tap {tap}/{taps} at {clock.ElapsedMilliseconds} ms. {result.Status}. "
                + $"Foreground 0x{before:X} to 0x{after:X}. Cursor ({mouseBefore.X},{mouseBefore.Y}) to ({mouseAfter.X},{mouseAfter.Y}).");
            if (!result.Succeeded || before != editor || after != editor)
            {
                report.WriteLine($"Stopped. {(string.IsNullOrEmpty(reason) ? result.Detail : reason)}");
                return;
            }
        }

        report.WriteLine("Finished all requested taps.");
    }
}
