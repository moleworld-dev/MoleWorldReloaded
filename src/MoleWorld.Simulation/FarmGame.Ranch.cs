namespace MoleWorld.Simulation;

public record ProductionContributor(Tile Site, int ItemId, int Experience, int Coins);
public sealed record RanchAnimal(Tile Site, int ItemId, int Experience, int Coins) : ProductionContributor(Site, ItemId, Experience, Coins);
public sealed record ProductionStatus(int ItemId, int IntervalSeconds, int RemainingSeconds,
    int Experience, int Coins, IReadOnlyList<ProductionContributor> Contributors)
{
    public long RemainingMilliseconds { get; init; }
    public IReadOnlyList<RanchAnimal> Animals => ItemId == FarmGame.RanchId ? Contributors.OfType<RanchAnimal>().ToArray() : [];
}

public sealed partial class FarmGame
{
    public const int OpenAirCinemaId = 14146;
    public const int RanchId = 6006;
    public const int LumberMillId = 6003, MineId = 6004;
    public event Action<Tile, ProductionStatus>? ProductionCollected;

    public static int FacilityForContributor(int type) => type switch { 7 => LumberMillId, 8 => MineId, 10 => RanchId, _ => 0 };

    private static bool IsInstantLivestock(CatalogItem item) => item is { Type: 10, BuildSeconds: 0, IsStructure: true };

    public bool CanMoveLivestock(Tile site) => land.Contains(ResolveSite(site)) &&
        ManorCatalog.Default.FindItem(GetStructureId(ResolveSite(site))) is {} item && (item.Type == 10 || item.Id == 14164);

    public bool MoveLivestock(Tile source, Tile destination, DateTimeOffset now) =>
        CanMoveLivestock(source) && MoveStructure(source, destination, now);

    // Animal.exitGiftMode and OutputHanlder.showOutGoldXP restart these objects' own cooldown.
    public static bool IsTimedProducer(CatalogItem item) =>
        (item.Id is RanchId or LumberMillId or MineId || item.Type == 14 && item.Field("rest_place") != 2) &&
        item.Field("use_cool_down") > 0 &&
        (IsRewardBox(item.Id) || IsResidentDecoration(item.Id) || item.Field("update_out_exp") > 0 || item.Field("update_out_gold") > 0);

    private static bool RestartsOutputOnPlacement(CatalogItem item) =>
        item is { Type: 14, BuildSeconds: 0 } && IsTimedProducer(item);

    // RewardBox has its own touch handler. VIP one-key output only targets SpacialObject.
    public static bool IsSpacialProducer(CatalogItem item) => !IsRewardBox(item.Id) && RestartsOutputOnPlacement(item);

    private static long InitialProductionTime(CatalogItem item, long completedAt, bool fromStockReward)
    {
        // SpacialObject and RewardBox (0x39DB6C) share the stock mode mask 0x3E080.
        if (RestartsOutputOnPlacement(item))
            return fromStockReward ? completedAt : Math.Max(DateTimeOffset.MinValue.ToUnixTimeMilliseconds(),
                completedAt - item.Field("use_cool_down") * 1000L - 10_000);
        // Building.onFinishHandler starts fixed output ready, while GameRoomState starts a facility timer.
        return item.Type == 14 && (UsesBuildingWorker(item.Id) || item.Field("rest_place") != 4)
            ? Math.Max(DateTimeOffset.MinValue.ToUnixTimeMilliseconds(), completedAt - item.Field("use_cool_down") * 1000L)
            : completedAt;
    }

    public Tile? MineSite
    {
        get
        {
            // 6004 has limit_count=1 and joins the production timers when construction finishes.
            foreach (Tile site in ranchCollection.Keys)
                if (GetStructureId(site) == MineId) return site;
            return null;
        }
    }

    public bool IsProductionReady(Tile site, DateTimeOffset now)
    {
        site = ResolveSite(site);
        return ranchCollection.TryGetValue(site, out long previous) && !residentFoodWorkers.Contains(site) &&
            Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - previous >= ProductionInterval(site, Item(GetStructureId(site))) * 1000L;
    }

    private int ProductionInterval(Tile site, CatalogItem item) =>
        item.Field("use_cool_down") / (item.Type == 6 && item.Field("update_cost1") > 0 ? 1 << GetUpgradeLevel(site) : 1);

    public ProductionStatus? GetProduction(Tile site, DateTimeOffset now)
    {
        site = ResolveSite(site);
        if (!land.Contains(site) || !ranchCollection.TryGetValue(site, out long previous)) return null;
        CatalogItem item = Item(GetStructureId(site));
        int grade = GetUpgradeLevel(site);
        int interval = ProductionInterval(site, item);
        long observed = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        long remaining = Math.Max(0, previous + interval * 1000L - observed);
        int seconds = (int)((remaining + 999) / 1000);
        if (IsRewardBox(item.Id) || IsResidentDecoration(item.Id))
            return new(item.Id, interval, seconds, 0, 0, []) { RemainingMilliseconds = remaining };
        List<ProductionContributor> contributions = [];
        int experience = BoostedAmount(item.Field("update_out_exp"), true, observed);
        int coins = BoostedAmount(item.Field("update_out_gold"), false, observed);
        if (item.Type == 6)
        {
            var area = Influence(site, item, grade);
            int affectedType = item.Field("affect_type");
            foreach (Tile placed in land)
            {
                CatalogItem contributor = Item(GetStructureId(placed));
                if (contributor.Type != affectedType || !IsInInfluence(placed, contributor, area)) continue;
                int xp = BoostedAmount(contributor.Field("update_out_exp"), true, observed);
                int gold = BoostedAmount(contributor.Field("update_out_gold"), false, observed);
                contributions.Add(item.Id == RanchId ? new RanchAnimal(placed, contributor.Id, xp, gold) :
                    new ProductionContributor(placed, contributor.Id, xp, gold));
                experience = AddReward(experience, xp);
                coins = AddReward(coins, gold);
            }
        }
        else if (item.Field("day_night_tag") > 0)
        {
            int hour = (DateTimeOffset.FromUnixTimeMilliseconds(observed).UtcDateTime.Hour + 8) % 24;
            bool night = hour < 7 || hour >= 19;
            if (item.Field("day_night_tag") == 1 ? !night : night) { experience = AddReward(experience, experience); coins = AddReward(coins, coins); }
        }
        if (item.Type == 14)
        {
            // OutputHanlder pays fixed decorations after the card and day/night adjustments.
            coins = MemberYield(coins);
            experience = MemberYield(experience);
        }
        return new(item.Id, interval, seconds, experience, coins, contributions.AsReadOnly()) { RemainingMilliseconds = remaining };
    }

    public IReadOnlyCollection<Tile> GetRanchArea(Tile site)
    {
        site = ResolveSite(site);
        return GetStructureId(site) == RanchId ? GetProductionArea(site) : Array.Empty<Tile>();
    }

    public IReadOnlyCollection<Tile> GetProductionArea(Tile site)
    {
        site = ResolveSite(site);
        return land.Contains(site) && GetStructureId(site) is RanchId or LumberMillId or MineId
            ? Influence(site, Item(GetStructureId(site)), GetUpgradeLevel(site)) : Array.Empty<Tile>();
    }

    // Building.setAffectedTiles extends the diagonal rectangle; Object.isAffected accepts half coverage.
    private HashSet<Tile> Influence(Tile site, CatalogItem item, int grade)
    {
        int x = item.Field("affected_x") + grade, y = item.Field("affected_y") + grade;
        Tile front = Map.FrontOf(site);
        bool flipped = IsFlipped(site);
        return FarmMap.DiamondArea(new(front.X, front.Y + x), (flipped ? item.SizeX : item.SizeY) + 2 * y,
                (flipped ? item.SizeY : item.SizeX) + 2 * x)
            .Where(Map.Contains).ToHashSet();
    }

    private bool IsInInfluence(Tile site, CatalogItem objectData, HashSet<Tile> area)
    {
        bool flipped = IsFlipped(site);
        Tile[] cells = FarmMap.DiamondArea(Map.FrontOf(site), Math.Max(1, flipped ? objectData.SizeX : objectData.SizeY),
            Math.Max(1, flipped ? objectData.SizeY : objectData.SizeX));
        return cells.Count(area.Contains) * 2 >= cells.Length;
    }

    public bool TryCollectProduction(Tile site, DateTimeOffset now)
    {
        Observe(now);
        return CollectProduction(ResolveSite(site));
    }

    private bool CollectProduction(Tile site)
    {
        if (IsResidentDecoration(GetStructureId(site))) return false;
        var output = GetProduction(site, DateTimeOffset.FromUnixTimeMilliseconds(lastTime));
        if (output == null) return false;
        CatalogItem item = Item(output.ItemId);
        if (IsRewardBox(item.Id))
            return output.RemainingSeconds == 0 && CollectRewardBox(site, item.Id);
        if (output.RemainingSeconds > 0)
        {
            int minutes = (output.RemainingSeconds + 59) / 60;
            Status = minutes >= 60 ? FormatMessage($"{item.Name}还有 {minutes / 60} 小时 {minutes % 60} 分可以领取") :
                FormatMessage($"{item.Name}还有 {minutes} 分钟可以领取");
            return false;
        }
        ranchCollection[site] = lastTime;
        Coins = AddReward(Coins, output.Coins);
        Experience = AddReward(Experience, output.Experience);
        string reward = output.Experience > 0 ? FormatMessage($"{output.Experience} 经验") : "";
        if (output.Coins > 0) reward += (reward.Length > 0 ? "和 " : "") + FormatMessage($"{output.Coins} 摩尔豆");
        Status = FormatMessage($"领取{item.Name}奖励，获得 {reward}");
        Revision++;
        ProductionCollected?.Invoke(site, output);
        ActionCompleted?.Invoke(FarmAction.Collect, item.Id);
        return true;
    }
}
