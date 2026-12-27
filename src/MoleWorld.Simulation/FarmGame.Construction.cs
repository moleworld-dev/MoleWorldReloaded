namespace MoleWorld.Simulation;

public readonly record struct ConstructionQuote(Tile Site, int ObjectId, long StartedAtMs, int DurationSeconds,
    int RemainingSeconds, int Shells, int ProgressPercent, bool CanInspect, bool CanRemoveBridge)
{
    internal object? Job { get; init; }
    public bool SameJob(ConstructionQuote other) => Job != null && Site == other.Site && ReferenceEquals(Job, other.Job);
}

public sealed partial class FarmGame
{
    private const int GymId = 12001;

    // Building.property bit 0 records whether this job started with a gym in the manor.
    private sealed record ConstructionJob(long StartedAtMs, bool WithGym, bool QuickResidence = false)
    {
        public CrossingProgress? Crossing { get; set; }
        public bool CreditedTutorialLand { get; set; }
        public int Duration(CatalogItem item) => WithGym ? item.BuildSeconds / 2 : item.BuildSeconds;
        public long Deadline(CatalogItem item) => StartedAtMs + Duration(item) * 1000L;
    }

    public ConstructionQuote? GetConstructionQuote(Tile site, DateTimeOffset now) =>
        ConstructionProgress(ResolveSite(site), Math.Max(lastTime, now.ToUnixTimeMilliseconds()), batch: false);

    private ConstructionQuote? ConstructionProgress(Tile site, long current, bool batch)
    {
        if (!building.TryGetValue(site, out var job)) return null;
        var item = Item(GetStructureId(site));
        if (IsSeedBed(item.Id) || job.Crossing?.Quick == true) return null;
        int duration = job.Duration(item);
        long start = job.StartedAtMs;
        long remainingMs = job.Deadline(item) - current;
        if (residenceWorkers.TryGetValue(site, out var residence))
        {
            if (residence.Quick) return null;
            start = residence.StartedAt;
            remainingMs = start == NoFieldTime ? duration * 1000L : residence.EndsAt - current;
        }
        if (remainingMs <= 0 || duration == 0) return null;

        // Building.processTouched handles the bank separately. CropInfoView.showWithTarget
        // accepts only the following shell-priced objects in the player's manor.
        bool inspect = !IsSeedBed(item.Id) && item.Id != 60004 && (item.CostVipGold == 0 ||
            item.Id is 14978 or 16002 or 16163 or 16181 or 16201 or 16289 or 16321 or 16434 or 31166);
        long durationMs = duration * 1000L;
        // CropInfoView.updateObjectProgress uses float32 elapsed seconds for both the bar and price.
        float elapsed = (float)((durationMs - remainingMs) / 1000.0);
        float remaining = duration - elapsed;
        int perShell = item.Field("accelerate_seconds_per_super_potato");
        int shells = (inspect || batch) && perShell > 0 ? (int)MathF.Ceiling(remaining / perShell) : 0;
        int percent = (int)(elapsed / duration * 100f);
        return new ConstructionQuote(site, item.Id, start, duration, (int)remaining, shells, percent,
            inspect, inspect && item.Type == 15 && item.Field("destroyable") != 0) { Job = job };
    }

    public bool FinishConstruction(ConstructionQuote quote, DateTimeOffset now)
    {
        Observe(now);
        if (GetConstructionQuote(quote.Site, now) is not { CanInspect: true, Shells: > 0 } current ||
            !SameConstruction(quote, current) || current.Shells > quote.Shells || BonusCurrency < current.Shells)
            return false;
        BonusCurrency -= current.Shells;
        CountAchievement(128, 3);
        StartQuickConstruction(current);
        return true;
    }

    private void StartQuickConstruction(ConstructionQuote current, long delayMs = 0)
    {
        if (residenceWorkers.TryGetValue(current.Site, out var residence))
        {
            residenceWorkers[current.Site] = residence with { Quick = true, EndsAt = lastTime + delayMs + 500, RestoreAt = NoFieldTime,
                QuickWorksiteProgress = current.ProgressPercent,
                QuickKeepsResidentClock = residence.StartedAt == NoFieldTime && lastTime - residence.OrderedAt >= 100 };
            Revision++;
        }
        else if (building[current.Site].Crossing is {} crossing)
        {
            crossing.Quick = true;
            crossing.Restoring = false;
            crossing.NextTick = lastTime + delayMs + 500;
            Revision++;
        }
        else CompleteBuilding(current.Site, lastTime);
    }

    public bool CancelBridgeConstruction(ConstructionQuote quote, DateTimeOffset now)
    {
        Observe(now);
        if (GetConstructionQuote(quote.Site, now) is not { CanRemoveBridge: true } current ||
            !SameConstruction(quote, current)) return false;
        building.Remove(current.Site);
        ReleaseSite(current.Site, Item(current.ObjectId));
        Revision++;
        return true;
    }

    private static bool SameConstruction(ConstructionQuote expected, ConstructionQuote current) =>
        expected.SameJob(current);
}
