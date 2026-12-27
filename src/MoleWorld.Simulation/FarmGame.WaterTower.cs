namespace MoleWorld.Simulation;

public readonly record struct WaterTowerStatus(bool Owned, Tile? Site, bool Expired, bool ExpirationAcknowledged,
    bool CountingDown, bool Ready, int Water, int RemainingSeconds, int HarvestSeconds, int HarvestCount,
    IReadOnlyList<CouponCost> Rewards);

public sealed partial class FarmGame
{
    public const int WaterTowerId = 14956;
    public const int WaterTowerDuration = 432000, WaterTowerHarvestDelay = 3600, WaterTowerCapacity = 10;
    private static readonly IReadOnlyList<CouponCost>[] waterTowerPrizes =
    [
        Array.Empty<CouponCost>(),
        Array.AsReadOnly<CouponCost>([new(100013,15), new(100011,15), new(704,10)]),
        Array.AsReadOnly<CouponCost>([new(100003,10), new(100002,10), new(704,10)]),
        Array.AsReadOnly<CouponCost>([new(14968,1)]),
        Array.AsReadOnly<CouponCost>([new(14969,1)]),
        Array.AsReadOnly<CouponCost>([new(14971,1)])
    ];

    private Tile? waterTowerSite;
    private long? waterTowerPurchase, waterTowerFullAt;
    private int waterTowerWater, waterTowerHarvests, waterTowerPrize;
    private bool waterTowerExpirySeen;
    private readonly int[] npcTowerDays = [-1,-1];

    public static bool IsWaterTowerPrize(int id) => id is 14968 or 14969 or 14971;
    public int WaterTowerDraftId { get; private set; }

    private void ResetWaterTower()
    {
        waterTowerSite = null;
        waterTowerPurchase = waterTowerFullAt = null;
        waterTowerWater = waterTowerHarvests = waterTowerPrize = 0;
        waterTowerExpirySeen = false;
    }

    private static int TowerSeconds(long start, int duration, long now) =>
        (int)Math.Clamp((start + duration * 1000L - now + 999) / 1000, 0, duration);

    public WaterTowerStatus GetWaterTower(DateTimeOffset now)
    {
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        bool owned = waterTowerPurchase.HasValue;
        int life = waterTowerPurchase is long start ? TowerSeconds(start, WaterTowerDuration, time) : 0;
        int harvest = waterTowerFullAt is long full ? TowerSeconds(full, WaterTowerHarvestDelay, time) : WaterTowerHarvestDelay;
        bool ready = waterTowerSite.HasValue && (waterTowerPrize != 0 ||
            life > 0 && waterTowerWater == WaterTowerCapacity && harvest == 0);
        return new(owned, waterTowerSite, owned && life == 0, waterTowerExpirySeen,
            waterTowerFullAt.HasValue, ready, waterTowerWater, life, harvest, waterTowerHarvests, waterTowerPrizes[waterTowerPrize]);
    }

    public bool CanWaterNpcTower(string friend, DateTimeOffset now)
    {
        int index = NpcFriendIndex(friend);
        return index >= 0 && LocalDayNumber(Math.Max(lastTime, now.ToUnixTimeMilliseconds())) > npcTowerDays[index];
    }

    public bool WaterNpcTower(string friend, DateTimeOffset now)
    {
        Observe(now);
        if (!CanWaterNpcTower(friend, now)) return false;
        npcTowerDays[NpcFriendIndex(friend)] = LocalDayNumber(lastTime);
        Experience = AddReward(Experience, 2000);
        var tower = GetWaterTower(now);
        if (tower.Site.HasValue && !tower.Expired && waterTowerWater < WaterTowerCapacity)
        {
            waterTowerWater = Math.Min(WaterTowerCapacity, waterTowerWater + 5);
            if (waterTowerWater == WaterTowerCapacity) waterTowerFullAt = lastTime;
        }
        Revision++;
        return true;
    }

    public bool OpenWaterTowerRewards(DateTimeOffset now)
    {
        Observe(now);
        if (!GetWaterTower(now).Ready) return false;
        if (waterTowerPrize != 0) return true;
        long purchased = waterTowerPurchase!.Value;
        // The retail roll has five percentile ranges. A stable local seed also prevents a restart from rerolling.
        int seed = unchecked((int)(purchased ^ (purchased >> 32) ^ (0x9E3779B9L * (waterTowerHarvests + 1L))));
        int roll = new Random(seed).Next(100);
        waterTowerPrize = roll switch { < 15 => 1, < 30 => 2, < 50 => 3, < 70 => 4, _ => 5 };
        Revision++;
        return true;
    }

    public bool ClaimWaterTowerRewards(DateTimeOffset now)
    {
        Observe(now);
        if (waterTowerSite == null || waterTowerPrize == 0) return false;
        var rewards = waterTowerPrizes[waterTowerPrize];
        // recurrenceReleaseWaterTowerRewards (0x2659b0) removes the prize as soon
        // as mode 16 starts. Cancelling this one placement never adds it to storage.
        if (rewards is [{ Id: var gift, Count: 1 }] && IsWaterTowerPrize(gift))
        {
            if (HasActivityPlacement) return false;
            SelectedConstructionId = WaterTowerDraftId = gift;
            FinishWaterTowerRound();
            return true;
        }
        foreach (var reward in rewards)
        {
            if (reward.Id != 704 && !ValidCoupon(reward.Id)) return false;
            int current = reward.Id == 704 ? BonusCurrency : CouponCount(reward.Id);
            if (current > int.MaxValue - reward.Count) return false;
        }
        foreach (var reward in rewards)
        {
            if (reward.Id == 704) BonusCurrency += reward.Count;
            else AddCoupons(reward.Id,reward.Count);
        }
        FinishWaterTowerRound();
        return true;
    }

    public void CancelWaterTowerPlacement()
    {
        if (WaterTowerDraftId == 0) return;
        WaterTowerDraftId = 0;
        SelectedConstructionId = LandId;
        Revision++;
    }

    public bool DiscardWaterTowerRewards(DateTimeOffset now)
    {
        Observe(now);
        if (!waterTowerSite.HasValue || waterTowerPrize == 0) return false;
        FinishWaterTowerRound();
        return true;
    }

    private void FinishWaterTowerRound()
    {
        waterTowerPrize = waterTowerWater = 0;
        waterTowerFullAt = null;
        waterTowerHarvests++;
        Revision++;
    }

    public bool AcknowledgeExpiredWaterTower(DateTimeOffset now)
    {
        Observe(now);
        var tower = GetWaterTower(now);
        if (!tower.Site.HasValue || !tower.Expired || waterTowerExpirySeen || waterTowerPrize != 0) return false;
        waterTowerExpirySeen = true;
        waterTowerWater = 0;
        waterTowerFullAt = null;
        Revision++;
        return true;
    }

    private void WriteWaterTower(BinaryWriter writer)
    {
        writer.Write(npcTowerDays[0]);
        writer.Write(npcTowerDays[1]);
        writer.Write(waterTowerPurchase.HasValue);
        if (waterTowerPurchase is not long start) return;
        writer.Write(start);
        writer.Write((byte)waterTowerWater);
        writer.Write(waterTowerFullAt ?? long.MinValue);
        writer.Write(waterTowerHarvests);
        writer.Write((byte)waterTowerPrize);
        writer.Write(waterTowerExpirySeen);
    }

    private bool ReadWaterTower(BinaryReader reader, long savedAt)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - 4;
        if (Remaining() < 9) return false;
        for (int i = 0; i < npcTowerDays.Length; i++)
        {
            int day = reader.ReadInt32();
            if (day < -1 || day > LocalDayNumber(savedAt)) return false;
            npcTowerDays[i] = day;
        }
        int owned = reader.ReadByte();
        if (owned == 0) return true;
        if (owned != 1 || Remaining() < 23) return false;
        long start = reader.ReadInt64();
        waterTowerWater = reader.ReadByte();
        long full = reader.ReadInt64();
        waterTowerHarvests = reader.ReadInt32();
        waterTowerPrize = reader.ReadByte();
        int seen = reader.ReadByte();
        if (!ValidTime(start) || start > savedAt || waterTowerWater is not (0 or 5 or 10) ||
            waterTowerHarvests < 0 || waterTowerHarvests > 6 || waterTowerPrize >= waterTowerPrizes.Length || seen > 1) return false;
        if (full == long.MinValue ? waterTowerWater == WaterTowerCapacity :
            waterTowerWater != WaterTowerCapacity || full < start || full > savedAt || full >= start + WaterTowerDuration * 1000L) return false;
        if (waterTowerPrize != 0 && (full == long.MinValue || savedAt - full < WaterTowerHarvestDelay * 1000L)) return false;
        if (seen != 0 && (waterTowerWater != 0 || savedAt - start < WaterTowerDuration * 1000L)) return false;
        waterTowerPurchase = start;
        waterTowerFullAt = full == long.MinValue ? null : full;
        waterTowerExpirySeen = seen == 1;
        return true;
    }

    private bool RestoreWaterTower(bool fromDefaultEstate = false)
    {
        int count = StoredCount(WaterTowerId);
        foreach (var (site,id) in structureKinds)
            if (id == WaterTowerId) { waterTowerSite = site; count++; }
        if (fromDefaultEstate && count == 1) waterTowerPurchase = lastTime;
        return count == (waterTowerPurchase.HasValue ? 1 : 0);
    }
}
