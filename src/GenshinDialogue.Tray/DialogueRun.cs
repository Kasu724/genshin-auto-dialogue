using System.Diagnostics;
using GenshinDialogue.Input;
using GenshinDialogue.Targeting;
using Timer = System.Windows.Forms.Timer;

namespace GenshinDialogue.Tray;

internal sealed class DialogueRun : ITrayRun
{
    private static readonly TimeSpan TapInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(2);

    private readonly bool _backgroundInputVerified;
    private readonly Timer _timer = new();
    private readonly Stopwatch _clock = new();
    private GenshinWindow? _target;
    private TimeSpan _nextTap;

    public DialogueRun(bool backgroundInputVerified)
    {
        _backgroundInputVerified = backgroundInputVerified;
        _timer.Tick += OnTick;
    }

    public bool IsRunning => _target is not null;
    public string Status { get; private set; } = "Off";
    public event EventHandler? StatusChanged;

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        if (!_backgroundInputVerified)
        {
            SetStatus("Off — live background F unverified");
            return;
        }

        _target = GenshinWindow.Find(out string reason);
        if (_target is null)
        {
            SetStatus($"Off — {reason}");
            return;
        }

        _nextTap = TapInterval;
        _clock.Restart();
        ScheduleTick();
        SetStatus("Running");
    }

    public void Stop() => Finish("Off");

    public void Dispose()
    {
        _timer.Dispose();
        _target = null;
        _clock.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_target is not GenshinWindow target)
        {
            return;
        }

        TimeSpan elapsed = _clock.Elapsed;
        if (elapsed >= RunLimit)
        {
            Finish("Off — two-minute limit reached");
            return;
        }

        if (elapsed >= _nextTap)
        {
            string stopReason = string.Empty;
            TapResult tap = FKeyTransport.SendTap(target.Handle, CanPress, target.OwnsHandle);
            if (tap.Status != TapStatus.Success)
            {
                Finish($"Off — {GetTapFailure(tap, stopReason)}");
                return;
            }

            // Schedule from this tap, so a delayed timer never makes up missed taps.
            _nextTap = _clock.Elapsed + TapInterval;

            bool CanPress()
            {
                if (!target.IsCurrent(out stopReason))
                {
                    return false;
                }

                if (_clock.Elapsed >= RunLimit)
                {
                    stopReason = "two-minute limit reached";
                    return false;
                }

                return true;
            }
        }

        ScheduleTick();
    }

    private void ScheduleTick()
    {
        TimeSpan deadline = _nextTap < RunLimit ? _nextTap : RunLimit;
        _timer.Interval = Math.Max(1, (int)Math.Ceiling((deadline - _clock.Elapsed).TotalMilliseconds));
        _timer.Start();
    }

    private static string GetTapFailure(TapResult tap, string stopReason)
    {
        if (tap.Status == TapStatus.InvalidBeforeDown && stopReason.Length > 0)
        {
            return stopReason;
        }

        if (tap.Win32Error == 5)
        {
            string message = tap.Status == TapStatus.KeyUpFailed ? "F key-up" : "F key-down";
            return $"{message} access denied (Win32 5). Check elevation";
        }

        return tap.Detail ?? tap.Status.ToString();
    }

    private void Finish(string status)
    {
        _timer.Stop();
        _target = null;
        _clock.Stop();
        SetStatus(status);
    }

    private void SetStatus(string status)
    {
        if (Status != status)
        {
            Status = status;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
