namespace MoleWorld.Client.Regions;

internal sealed class IslandShellTreeProgress
{
    public int Growth { get; set; }
    public long CountdownStarted { get; set; }
    public long FirstHarvestAt { get; set; }
    public int Harvests { get; set; }
}

internal sealed class IslandGuestTreeProgress
{
    public int Growth { get; set; }
    public long CountdownStarted { get; set; }
    public int LastWateredDay { get; set; } = -1;
}

internal sealed partial class IslandSave
{
    public IslandShellTreeProgress? ShellTree { get; set; }
    public Dictionary<string, IslandGuestTreeProgress> GuestShellTrees { get; set; } = [];
    public Dictionary<string, int> ShellTreeWateringExperience { get; set; } = [];
}

internal sealed record IslandShellTreeStatus(IslandTile Site, int Growth, long LifetimeRemainingSeconds,
    long HarvestRemainingSeconds, bool CountingDown, bool Ready, bool Expired)
{
    internal int TargetGrowth => GoldenIslandGame.ShellTreeGrowthTarget;
}

internal readonly record struct IslandGuestShellTreeStatus(int Growth, bool CanWater, long RipeningRemainingSeconds);

internal sealed partial class GoldenIslandGame
{
    internal const int ShellTreeId = 32015;
    internal const int ShellTreeGrowthTarget = 20;
    private const long ShellTreeRipeningSeconds = 36 * 3600;
    private readonly string? visitorEstate;
    private readonly int visitorExperience;

    private static long SecondsLeft(long start, long duration, long now) =>
        duration - Math.Clamp(now - start, 0, duration);

    internal IslandShellTreeStatus? GetShellTree(long now)
    {
        var placed = State.Decor.FirstOrDefault(d => d.Id == ShellTreeId);
        if (placed == null) return null;
        // Earlier saves already paid for this decoration. They start at the native new-tree state.
        var tree = State.ShellTree ??= new();
        int ownerTier = ClubRates?.Level ?? 0;
        int lifetimeDays = ownerTier switch { <= 1 => 8, 2 => 12, 3 => 16, 4 => 24, _ => 32 };
        long lifetime = tree.FirstHarvestAt > 0 ? SecondsLeft(tree.FirstHarvestAt, lifetimeDays * 86400L, now) : -1;
        bool expired = lifetime == 0;
        long ripening = tree.CountdownStarted > 0 ? SecondsLeft(tree.CountdownStarted, ShellTreeRipeningSeconds, now) : 0;
        return new(placed.Site, Math.Clamp(tree.Growth, 0, ShellTreeGrowthTarget), lifetime, ripening,
            !expired && ripening > 0, !expired && tree.CountdownStarted > 0 && ripening == 0, expired);
    }

    internal int HarvestShellTree(long now)
    {
        if (GetShellTree(now) is not { Ready: true }) return 0;
        var tree = State.ShellTree!;
        int award = tree.Harvests switch
        {
            0 => 5,
            1 => 48,
            _ => Random.Shared.Next(100) switch { < 79 => 5, < 91 => 15, < 97 => 30, _ => 48 }
        };
        tree.Harvests = AddSaturated(tree.Harvests, 1);
        if (tree.FirstHarvestAt == 0) tree.FirstHarvestAt = now;
        tree.Growth = 0;
        tree.CountdownStarted = 0;
        ChangeBalance(shells: award);
        return award;
    }

    internal bool RemoveExpiredShellTree(long now)
    {
        if (GetShellTree(now) is not { Expired: true } tree) return false;
        RemoveEditObject(new(ShellTreeId, tree.Site));
        State.ShellTree = null;
        ApplyIslandEdit();
        return true;
    }

    internal IslandGuestShellTreeStatus GetGuestShellTree(string owner, long now)
    {
        if (owner is not ("lele" or "silt")) return default;
        var guest = State.GuestShellTrees.GetValueOrDefault(owner);
        long remaining = guest is { CountdownStarted: > 0 }
            ? SecondsLeft(guest.CountdownStarted, ShellTreeRipeningSeconds, now) : 0;
        // Offline residents collect their own mature fruit. The visitor cannot take it.
        int growth = guest is { CountdownStarted: > 0 } && remaining == 0 ? 0 : guest?.Growth ?? 0;
        return new(growth, visitorEstate != null && remaining == 0 && growth < ShellTreeGrowthTarget &&
            (guest == null || LocalDay(now) > guest.LastWateredDay), remaining);
    }

    internal int WaterGuestShellTree(string owner, long now)
    {
        var before = GetGuestShellTree(owner, now);
        if (!before.CanWater || visitorEstate == null) return 0;
        var guest = State.GuestShellTrees.GetValueOrDefault(owner) ?? new();
        guest.LastWateredDay = LocalDay(now);
        // No membership record for the two local island hosts. Each watering adds one point.
        guest.Growth = before.Growth + 1;
        guest.CountdownStarted = guest.Growth == ShellTreeGrowthTarget ? now : 0;
        State.GuestShellTrees[owner] = guest;

        // One return visit per successful watering. A tree that is already fruiting receives no growth.
        if (GetShellTree(now) is { Ready: false, CountingDown: false, Expired: false } own)
        {
            var tree = State.ShellTree!;
            tree.Growth = Math.Min(ShellTreeGrowthTarget, own.Growth + 1 + (ClubRates?.Level ?? 0));
            if (tree.Growth == ShellTreeGrowthTarget) tree.CountdownStarted = now;
        }
        int tier = State.Account != null ? ClubLevel : Math.Min(6, Simulation.ManorCatalog.Default.LevelAt(visitorExperience) / 5);
        float rate = Map.Economy.ClubOutput?.FirstOrDefault(row => row.Level == tier)?.Xp ?? 1f;
        int xp = (int)(200f * rate);
        var ledger = State.ShellTreeWateringExperience;
        ledger[visitorEstate] = AddSaturated(ledger.GetValueOrDefault(visitorEstate), xp);
        return xp;
    }
}
