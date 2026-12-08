using Microsoft.Win32;
using System.Security;

namespace GenshinDialogue.Tray;

internal sealed class AppPreferences
{
    internal const int RunLimitMilliseconds = 120_000;
    internal const int DefaultIntervalMilliseconds = 500;
    internal const int MaxIntervalMilliseconds = RunLimitMilliseconds - 1;
    internal const Keys DefaultShortcut = Keys.Control | Keys.Alt | Keys.F9;

    private const string KeyPath = @"Software\GenshinDialogueTray";

    internal bool LaunchInTray { get; private set; }
    internal bool CloseToTray { get; private set; } = true;
    internal Keys Shortcut { get; private set; } = DefaultShortcut;
    internal int IntervalMilliseconds { get; private set; } = DefaultIntervalMilliseconds;

    internal static AppPreferences Load()
    {
        var preferences = new AppPreferences();
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
            preferences.LaunchInTray = key?.GetValue(nameof(LaunchInTray)) is 1;
            preferences.CloseToTray = key?.GetValue(nameof(CloseToTray)) is not 0;
            if (key?.GetValue(nameof(Shortcut)) is int shortcut && GlobalHotKey.IsSupportedShortcut((Keys)shortcut))
            {
                preferences.Shortcut = (Keys)shortcut;
            }

            if (key?.GetValue(nameof(IntervalMilliseconds)) is int interval && interval is >= 1 and <= MaxIntervalMilliseconds)
            {
                preferences.IntervalMilliseconds = interval;
            }
        }
        catch (Exception error) when (IsRegistryError(error))
        {
            // Keep the defaults for values that could not be read.
        }

        return preferences;
    }

    internal bool TrySaveLaunchInTray(bool launchInTray)
    {
        if (!TryWrite(nameof(LaunchInTray), launchInTray ? 1 : 0))
        {
            return false;
        }

        LaunchInTray = launchInTray;
        return true;
    }

    internal bool TrySaveCloseToTray(bool closeToTray)
    {
        if (!TryWrite(nameof(CloseToTray), closeToTray ? 1 : 0))
        {
            return false;
        }

        CloseToTray = closeToTray;
        return true;
    }

    internal bool TrySaveShortcut(Keys shortcut)
    {
        if (!GlobalHotKey.IsSupportedShortcut(shortcut) || !TryWrite(nameof(Shortcut), (int)shortcut))
        {
            return false;
        }

        Shortcut = shortcut;
        return true;
    }

    internal bool TrySaveInterval(int milliseconds)
    {
        if (milliseconds is < 1 or > MaxIntervalMilliseconds || !TryWrite(nameof(IntervalMilliseconds), milliseconds))
        {
            return false;
        }

        IntervalMilliseconds = milliseconds;
        return true;
    }

    private static bool TryWrite(string name, int value)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath);
            key.SetValue(name, value, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception error) when (IsRegistryError(error))
        {
            return false;
        }
    }

    private static bool IsRegistryError(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException;
}
