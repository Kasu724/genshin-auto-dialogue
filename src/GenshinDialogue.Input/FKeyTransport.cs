using System.ComponentModel;
using System.Runtime.InteropServices;

namespace GenshinDialogue.Input;

public enum TapStatus
{
    Success,
    InvalidBeforeDown,
    KeyDownFailed,
    InvalidBeforeUp,
    KeyUpFailed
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

    /// <summary>
    /// Sends an adjacent F down/up pair. Validation is performed directly before each post.
    /// The target HWND is never replaced or retried here.
    /// </summary>
    public static TapResult SendTap(nint window, Func<bool> canPress, Func<bool>? canRelease = null)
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
        bool downIsValid;
        try { downIsValid = canPress(); }
        catch (Exception ex) { return new(TapStatus.InvalidBeforeDown, Detail: $"Target validation failed: {ex.Message}"); }
        if (!downIsValid)
            return new(TapStatus.InvalidBeforeDown, Detail: "Target validation rejected the HWND before key-down.");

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

        return new(TapStatus.Success);
    }

    private static string ErrorDetail(string api, int error) =>
        $"{api} failed with Win32 error {error}: {new Win32Exception(error).Message}";

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW", SetLastError = true)]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}
