namespace Keeb.Core;

/// <summary>
/// Typing statistics: counts only, never what was typed. Nothing is counted in password fields or incognito.
/// Time counts the gaps between key presses that are under <see cref="IdleMs"/>, so pauses don't lower the speed.
/// </summary>
public sealed class KeyTime
{
    public long Keys { get; set; }
    public double TotalMs { get; set; }
    public long Slow { get; set; }
    public double MaxMs { get; set; }
    public double AverageMs => Keys == 0 ? 0 : TotalMs / Keys;
}

public sealed class Stats
{
    public const int IdleMs = 5000;

    public long Words { get; set; }
    public long Characters { get; set; }
    /// <summary>Suggestions picked from the strip.</summary>
    public long Picked { get; set; }
    /// <summary>Characters the picked suggestions typed for you.</summary>
    public long Saved { get; set; }
    public long Corrections { get; set; }
    public long Swiped { get; set; }
    public long TypingMs { get; set; }
    public DateTime Since { get; set; } = DateTime.Today;

    /// <summary>
    /// How long the keyboard took to handle a key press, per day ("2026-12-04"), for the last <see cref="KeyTimeDays"/>
    /// days: so a slowdown over days of use shows as a number, not a feeling. Timings only, never what was typed.
    /// </summary>
    public Dictionary<string, KeyTime> KeyTimes { get; set; } = [];
    public const int KeyTimeDays = 14;
    /// <summary>A key press slower than this missed a frame (60 Hz).</summary>
    public const double SlowMs = 16;

    public void NoteKeyTime(DateTime day, double ms)
    {
        var d = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (!KeyTimes.TryGetValue(d, out var t))
        {
            KeyTimes[d] = t = new KeyTime();
            foreach (var old in KeyTimes.Keys.Order().SkipLast(KeyTimeDays).ToList()) KeyTimes.Remove(old);
        }
        t.Keys++;
        t.TotalMs += ms;
        if (ms > SlowMs) t.Slow++;
        if (ms > t.MaxMs) t.MaxMs = ms;
    }

    /// <summary>Words per minute over the time spent typing.</summary>
    public double Wpm => TypingMs < 1000 ? 0 : Words / (TypingMs / 60_000.0);
}
