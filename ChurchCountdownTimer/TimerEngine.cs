using System.Diagnostics;

namespace ChurchCountdownTimer;

public enum TimerMode { Countdown = 0, UntilTime = 1, CountUp = 2 }

/// <summary>
/// Keeps time from a stopwatch instead of counting ticks, so a 45-minute sermon timer
/// is still exact at the end even if the PC is busy (the old version lost time on every tick).
/// </summary>
public sealed class TimerEngine
{
    private readonly Stopwatch _sw = new();
    private TimeSpan _banked;
    private DateTime _armedAt = DateTime.Now;

    public TimerMode Mode { get; private set; } = TimerMode.Countdown;
    public TimeSpan Duration { get; private set; } = TimeSpan.FromMinutes(5);
    public DateTime Target { get; private set; } = DateTime.Now.AddMinutes(10);
    public bool IsRunning => _sw.IsRunning;
    public bool StoppedAtZero { get; private set; }

    public TimeSpan Elapsed => _banked + _sw.Elapsed;

    /// <summary>Signed time left. Negative means overtime. In count-up mode this is the time elapsed.</summary>
    public TimeSpan Remaining => Mode switch
    {
        TimerMode.Countdown => Duration - Elapsed,
        TimerMode.UntilTime => Target - DateTime.Now,
        _ => Elapsed,
    };

    /// <summary>The countdown has been started and has run out, or the clock time has come.</summary>
    public bool TimeUp => Mode switch
    {
        TimerMode.Countdown => Remaining <= TimeSpan.Zero && (StoppedAtZero || Elapsed > TimeSpan.Zero),
        TimerMode.UntilTime => Remaining <= TimeSpan.Zero,
        _ => false,
    };

    public double Progress
    {
        get
        {
            double p = Mode switch
            {
                TimerMode.Countdown => Duration.TotalSeconds > 0 ? Elapsed.TotalSeconds / Duration.TotalSeconds : 1,
                TimerMode.UntilTime => (Target - _armedAt).TotalSeconds > 0
                    ? 1 - Remaining.TotalSeconds / (Target - _armedAt).TotalSeconds : 1,
                _ => 0,
            };
            return Math.Clamp(p, 0, 1);
        }
    }

    public void SetMode(TimerMode mode) { Mode = mode; Reset(); }

    public void SetDuration(TimeSpan d)
    {
        Duration = d < TimeSpan.Zero ? TimeSpan.Zero : d;
        bool wasRunning = IsRunning;
        Reset();
        if (wasRunning) Start();
    }

    public void SetTarget(DateTime target) { Target = target; _armedAt = DateTime.Now; }

    public void Start()
    {
        if (Mode == TimerMode.UntilTime) return;
        if (Mode == TimerMode.Countdown && Remaining <= TimeSpan.Zero && StoppedAtZero) return;
        StoppedAtZero = false;
        _sw.Start();
    }

    public void Pause() => _sw.Stop();

    public void Toggle() { if (IsRunning) Pause(); else Start(); }

    public void Reset() { _sw.Reset(); _banked = TimeSpan.Zero; StoppedAtZero = false; }

    /// <summary>Hold the countdown at exactly 00:00 (used when overtime counting is switched off).</summary>
    public void StopAtZero() { _sw.Reset(); _banked = Duration; StoppedAtZero = true; }

    /// <summary>Add (or with a negative value, take away) time without restarting.</summary>
    public void Adjust(TimeSpan delta)
    {
        switch (Mode)
        {
            case TimerMode.Countdown:
                bool wasStoppedAtZero = StoppedAtZero;
                Duration = Duration + delta < TimeSpan.Zero ? TimeSpan.Zero : Duration + delta;
                if (wasStoppedAtZero && Remaining > TimeSpan.Zero) { StoppedAtZero = false; _sw.Start(); }
                break;
            case TimerMode.UntilTime:
                Target += delta;
                break;
            case TimerMode.CountUp:
                _banked += delta;
                if (Elapsed < TimeSpan.Zero) _banked -= Elapsed;
                break;
        }
    }

    public static string Format(TimeSpan t, TimerMode mode)
    {
        if (mode == TimerMode.CountUp) return Hms((long)Math.Floor(Math.Max(0, t.TotalSeconds)));
        if (t.Ticks > 0) return Hms((long)Math.Ceiling(t.TotalSeconds - 1e-9));
        return "00:00";   // and there it stays: the time over is a line of its own
    }

    /// <summary>How far past 00:00, as "−01:25". Empty until a whole second has gone by.</summary>
    public static string FormatOver(TimeSpan remaining)
    {
        long over = (long)Math.Floor(-remaining.TotalSeconds);
        return over < 1 ? "" : "\u2212" + Hms(over);
    }

    private static string Hms(long s)
    {
        long h = s / 3600, m = s % 3600 / 60, x = s % 60;
        return h > 0 ? $"{h}:{m:00}:{x:00}" : $"{m:00}:{x:00}";
    }
}
