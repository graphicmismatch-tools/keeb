namespace Keeb.Core;

/// <summary>
/// Typing statistics: counts only, never what was typed. Nothing is counted in password fields or incognito.
/// Time counts the gaps between key presses that are under <see cref="IdleMs"/>, so pauses don't lower the speed.
/// </summary>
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

    /// <summary>Words per minute over the time spent typing.</summary>
    public double Wpm => TypingMs < 1000 ? 0 : Words / (TypingMs / 60_000.0);
}
