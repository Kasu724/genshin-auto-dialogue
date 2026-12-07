using Microsoft.Win32;
using System.Security;

namespace GenshinDialogue.Tray;

internal static class StartupPreference
{
    private const string KeyPath = @"Software\GenshinDialogueTray";
    private const string ValueName = "LaunchInTray";

    internal static bool ReadLaunchInTray()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is 1;
        }
        catch (Exception error) when (IsRegistryError(error))
        {
            return false;
        }
    }

    internal static bool TrySaveLaunchInTray(bool launchInTray)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath);
            key.SetValue(ValueName, launchInTray ? 1 : 0, RegistryValueKind.DWord);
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
