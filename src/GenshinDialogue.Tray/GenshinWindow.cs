using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GenshinDialogue.Targeting;

internal sealed class GenshinWindow
{
    private const string ProcessName = "GenshinImpact";
    private const string ImageName = ProcessName + ".exe";
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ErrorInsufficientBuffer = 122;

    private readonly uint _processId;
    private readonly uint _threadId;
    private readonly long _processStartTime;

    private GenshinWindow(nint handle, uint processId, uint threadId, long processStartTime)
    {
        Handle = handle;
        _processId = processId;
        _threadId = threadId;
        _processStartTime = processStartTime;
    }

    internal nint Handle { get; }

    internal static GenshinWindow? Find(out string reason)
    {
        var processIds = new HashSet<uint>();
        foreach (Process process in Process.GetProcessesByName(ProcessName))
        {
            using (process)
            {
                processIds.Add((uint)process.Id);
            }
        }

        GenshinWindow? candidate = null;
        bool ambiguous = false;
        bool minimized = false;
        int? verificationError = null;

        if (processIds.Count == 0)
        {
            reason = "GenshinImpact.exe is closed";
            return null;
        }

        bool enumerated = EnumWindows((window, parameter) =>
        {
            if (!IsWindowVisible(window))
            {
                return true;
            }

            uint threadId = GetWindowThreadProcessId(window, out uint processId);
            if (threadId == 0 || !processIds.Contains(processId))
            {
                return true;
            }

            if (IsIconic(window))
            {
                minimized = true;
                return true;
            }

            using SafeProcessHandle process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (process.IsInvalid)
            {
                verificationError = Marshal.GetLastPInvokeError();
                return true;
            }

            string? image = ReadImageName(process, out int imageError);
            if (image is null)
            {
                verificationError = imageError;
                return true;
            }

            if (!string.Equals(Path.GetFileName(image), ImageName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!GetProcessTimes(process, out long startTime, out _, out _, out _))
            {
                verificationError = Marshal.GetLastPInvokeError();
                return true;
            }

            if (candidate is null)
            {
                candidate = new GenshinWindow(window, processId, threadId, startTime);
            }
            else
            {
                ambiguous = true;
            }

            return true;
        }, 0);

        if (!enumerated)
        {
            reason = $"Window enumeration failed (Win32 {Marshal.GetLastPInvokeError()})";
            return null;
        }

        if (ambiguous)
        {
            reason = "Multiple eligible Genshin windows";
            return null;
        }

        if (verificationError is int error)
        {
            reason = $"Could not verify Genshin window (Win32 {error})";
            return null;
        }

        if (candidate is null)
        {
            reason = minimized ? "Genshin window is minimized" : "No visible Genshin window";
            return null;
        }

        if (!candidate.OwnsHandle() || !IsWindowVisible(candidate.Handle) || IsIconic(candidate.Handle))
        {
            reason = "Genshin window lost eligibility";
            return null;
        }

        reason = string.Empty;
        return candidate;
    }

    internal bool IsCurrent() => IsCurrent(out _);

    internal bool IsCurrent(out string reason)
    {
        GenshinWindow? current = Find(out reason);
        if (current is null)
        {
            return false;
        }

        if (current.Handle != Handle || current._processId != _processId
            || current._threadId != _threadId || current._processStartTime != _processStartTime)
        {
            reason = "Genshin window changed";
            return false;
        }

        return true;
    }

    internal bool OwnsHandle()
    {
        using SafeProcessHandle process = OpenProcess(ProcessQueryLimitedInformation, false, _processId);
        return !process.IsInvalid
            && GetProcessTimes(process, out long startTime, out _, out _, out _)
            && startTime == _processStartTime
            && GetWindowThreadProcessId(Handle, out uint processId) == _threadId
            && processId == _processId;
    }

    private static string? ReadImageName(SafeProcessHandle process, out int error)
    {
        var path = new StringBuilder(260);
        uint length = (uint)path.Capacity;
        if (QueryFullProcessImageNameW(process, 0, path, ref length))
        {
            error = 0;
            return path.ToString();
        }

        error = Marshal.GetLastPInvokeError();
        if (error == ErrorInsufficientBuffer)
        {
            path.EnsureCapacity(32768);
            length = (uint)path.Capacity;
            if (QueryFullProcessImageNameW(process, 0, path, ref length))
            {
                error = 0;
                return path.ToString();
            }

            error = Marshal.GetLastPInvokeError();
        }

        return null;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder path, ref uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);
}
