using System.ComponentModel;
using System.Runtime.InteropServices;

namespace GenshinDialogue.Input;

public enum TapStatus
{
    Success,
    InvalidBeforeDown,
    KeyDownFailed,
    InvalidBeforeUp,
    KeyUpFailed,
    ActivationFailed,
    ForegroundChanged
}

public sealed record TapResult(TapStatus Status, int Win32Error = 0, string? Detail = null)
{
    public bool Succeeded => Status == TapStatus.Success;
}

/// <summary>Posts a single F key-down/key-up pair to one caller-validated window.</summary>
public static class FKeyTransport
{
    private const uint VkF = 0x46;
    private const uint MapVkToVsc = 0;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmActivate = 0x0006;
    private const int WaActive = 1;
    private const uint ActivationTimeoutMs = 250;
    private const uint ActivationSendFlags = 0x0001 | 0x0002 | 0x0020; // BLOCK | ABORTIFHUNG | ERRORONEXIT

    /// <summary>
    /// Sends an adjacent F down/up pair. Validation is performed directly before each post.
    /// The target HWND is never replaced or retried here.
    /// </summary>
    public static TapResult SendTap(nint window, Func<bool> canPress, Func<bool>? canRelease = null) =>
        SendTap(window, canPress, canRelease, activateInBackground: false, expectedForeground: 0);

    /// <summary>
    /// Notifies a background target before posting F. If the foreground changes during the tap,
    /// the caller must stop the run. Any key-up remains addressed to the original target.
    /// </summary>
    public static TapResult SendActivatedTap(nint window, Func<bool> canPress, Func<bool> canRelease, nint expectedForeground = 0) =>
        SendTap(window, canPress, canRelease, activateInBackground: true, expectedForeground);

    private static TapResult SendTap(nint window, Func<bool> canPress, Func<bool>? canRelease,
        bool activateInBackground, nint expectedForeground)
    {
        ArgumentNullException.ThrowIfNull(canPress);
        canRelease ??= canPress;

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("FKeyTransport requires Windows.");

        if (window == 0 || window == 0xffff)
            return new(TapStatus.InvalidBeforeDown, Detail: "A specific target HWND is required.");

        uint scanCode = MapVirtualKeyW(VkF, MapVkToVsc);
        if (scanCode == 0)
            return new(TapStatus.KeyDownFailed, Marshal.GetLastWin32Error(), "MapVirtualKeyW returned no scan code.");

        nint downLParam = (nint)(1u | (scanCode << 16));
        TapResult? validation = ValidatePress(canPress);
        if (validation is not null)
            return validation;

        nint foreground = 0;
        if (activateInBackground)
        {
            foreground = GetForegroundWindow();
            if (foreground == 0 || (expectedForeground != 0 && foreground != expectedForeground))
                return new(TapStatus.ForegroundChanged, Detail: "The expected foreground window was unavailable before the tap.");

            if (foreground != window)
            {
                if (SendMessageTimeoutW(window, WmActivate, WaActive, 0, ActivationSendFlags, ActivationTimeoutMs, out _) == 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    return new(TapStatus.ActivationFailed, error,
                        error == 0 ? "WM_ACTIVATE failed or timed out." : ErrorDetail("WM_ACTIVATE", error));
                }

                validation = ValidatePress(canPress);
                if (validation is not null)
                    return validation;

                if (GetForegroundWindow() != foreground)
                    return new(TapStatus.ForegroundChanged, Detail: "Foreground changed during activation. No F messages were posted.");
            }
        }

        if (!PostMessageW(window, WmKeyDown, (nint)VkF, downLParam))
        {
            int error = Marshal.GetLastWin32Error();
            return new(TapStatus.KeyDownFailed, error, ErrorDetail("PostMessageW(WM_KEYDOWN)", error));
        }

        nint upLParam = (nint)(1u | (scanCode << 16) | (1u << 30) | (1u << 31));
        bool releaseIsValid;
        try { releaseIsValid = canRelease(); }
        catch (Exception ex) { return new(TapStatus.InvalidBeforeUp, Detail: $"Release validation failed after key-down: {ex.Message}"); }
        if (!releaseIsValid)
            return new(TapStatus.InvalidBeforeUp, Detail: "Release validation rejected the pinned HWND after key-down; no key-up was posted.");

        if (!PostMessageW(window, WmKeyUp, (nint)VkF, upLParam))
        {
            int error = Marshal.GetLastWin32Error();
            return new(TapStatus.KeyUpFailed, error, ErrorDetail("PostMessageW(WM_KEYUP)", error));
        }

        if (activateInBackground && GetForegroundWindow() != foreground)
            return new(TapStatus.ForegroundChanged, Detail: "Foreground changed during F delivery.");

        return new(TapStatus.Success);
    }

    private static TapResult? ValidatePress(Func<bool> canPress)
    {
        try
        {
            return canPress() ? null
                : new(TapStatus.InvalidBeforeDown, Detail: "Target validation rejected the HWND before key-down.");
        }
        catch (Exception ex)
        {
            return new(TapStatus.InvalidBeforeDown, Detail: $"Target validation failed: {ex.Message}");
        }
    }

    private static string ErrorDetail(string api, int error) =>
        $"{api} failed with Win32 error {error}: {new Win32Exception(error).Message}";

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW", SetLastError = true)]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags,
        uint timeoutMs, out nuint result);
}
