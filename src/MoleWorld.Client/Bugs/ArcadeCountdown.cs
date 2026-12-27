namespace MoleWorld.Client;

/// <summary>One-second scheduler shared by CutFruit, BugGame, MinerGame and Plow.</summary>
internal struct ArcadeCountdown(int seconds)
{
    private int remaining = seconds;
    private double elapsed;
    public int Displayed { get; private set; } = seconds;
    public readonly double SecondsLeft => Math.Max(0, remaining - elapsed);

    // CutFruit.hitFruit: adjusts the counter immediately, but only updateTimer
    // refreshes the label, sounds the warning and ends the round.
    public void Adjust(int amount) => remaining += amount;

    public bool Advance(double step, Action<int>? sound)
    {
        elapsed += step;
        // The caller advances by at most 1/60 s. Discard sub-nanosecond rounding
        // error when an exact second is split across several simulation frames.
        if (elapsed < 1 - 1e-9) return false;
        elapsed = Math.Max(0, elapsed - 1);
        Displayed = remaining = Math.Max(0, remaining - 1);
        if (remaining <= 6) sound?.Invoke(remaining == 0 ? 65 : 64);
        return remaining == 0;
    }
}
