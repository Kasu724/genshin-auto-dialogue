namespace GenshinDialogue.Tray;

/// <summary>Controls the active dialogue run shown by the tray application.</summary>
internal interface ITrayRun : IDisposable
{
    bool IsRunning { get; }

    string Status { get; }

    event EventHandler? StatusChanged;

    void Start();

    void Stop();
}
