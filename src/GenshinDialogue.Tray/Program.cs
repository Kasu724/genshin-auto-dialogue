namespace GenshinDialogue.Tray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(false, @"Local\GenshinDialogue.Tray", out bool firstInstance);
        if (!firstInstance)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        AppPreferences preferences = AppPreferences.Load();

        // Change only after normal dialogue and response selection pass the live background checks.
        using var tray = new TrayApplicationContext(new DialogueRun(preferences, backgroundInputVerified: false), preferences);
        Application.Run(tray);
    }
}
