using System.Numerics;
using MoleWorld.Simulation;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    internal const int IslandGymId = 12001;
    private readonly Dictionary<int,IslandDecor> decorTypes=[];
    private readonly HashSet<IslandTile> aquatic=[];
    private readonly HashSet<IslandTile> decorCells=[];
    internal IslandDecor? PendingDecor { get; private set; }
    internal IslandQuest? CurrentQuest => State.CactusQuestDone ?
        Map.Economy.Quests.FirstOrDefault(q=>q.Id==State.NextQuest) : null;
    internal IslandDecor Decor(int id) => decorTypes[id];
    internal bool IsIslandAnimal(int id) => decorTypes.TryGetValue(id, out var item) && item.IsAnimal;
    internal IslandPatch Ship => Map.Economy.Ship[State.ShipReady ? 1 : 0];
    internal IslandTile? NearestWaterSite(IslandDecor d)
    {
        var b=Visible;
        return aquatic.Where(t=>DecorFootprint(t,d).All(c=>aquatic.Contains(c) && !decorCells.Contains(c) &&
                c.Center.X>=b[0] && c.Center.X<b[2] && c.Center.Y>=b[1] && c.Center.Y<b[3]))
            .OrderBy(t=>Vector2.DistanceSquared(t.Center,Position)).Select(t=>(IslandTile?)t).FirstOrDefault();
    }

    private void InitializeDecor()
    {
        foreach (var item in Map.Economy.Decor) decorTypes.Add(item.Id,item);
        aquatic.UnionWith(Map.Economy.Water.Select(IslandTile.Read));
        State.Decor ??=[];
        if (State.Decor.RemoveAll(d => d.Id == FarmGame.BirdsId) > 0) State.HasBirds = true;
    }

    private static IEnumerable<IslandTile> DecorFootprint(IslandTile site,IslandDecor d) => IslandCells(site,d.Width,d.Height);

    private int Owned(int id)
    {
        if (id == FarmGame.BirdsId) return State.HasBirds ? 1 : 0;
        if (id is >=31001 and <=31004) return State.Expansion>=id-31000 ? 1 : 0;
        if (id==32020) return State.Cacti.Count;
        if (id is >=30101 and <=30105) return State.Shops.Count(s=>s.Id==id && s.ConstructionReady==0);
        return State.Decor.Count(s=>s.Id==id && s.ConstructionReady==0);
    }

    private bool AtDecorLimit(IslandDecor item, bool includeWarehouse = false) =>
        item.Id == FarmGame.BirdsId ? State.HasBirds : item.Limit > 0 &&
        State.Decor.Count(d => d.Id == item.Id) + (includeWarehouse ? State.IslandGoods.GetValueOrDefault(item.Id) : 0) >= item.Limit;

    private bool CanBuyDecor(IslandDecor item)
    {
        if (AtDecorLimit(item, includeWarehouse: true))
        {
            Status = "已达到这件物品的建造上限。";
            return false;
        }
        if (Level < item.Level || State.Coins < item.Coins || State.Potatoes < item.Shells)
        {
            Status = FormatMessage($"{item.Name}需要 {item.Level} 级、{item.Coins} 摩尔豆、{item.Shells} 贝壳。");
            return false;
        }
        if (ClubLevel >= item.VipOnly) return true;
        Status = FormatMessage($"{item.Name}需要会员等级 {item.VipOnly}。");
        return false;
    }

    internal bool Repair(long now)
    {
        AdvanceTimers(now);
        if (State.ShipReady) { Status="探险船已经修复。"; return false; }
        if (State.RepairReady>0) { Status="修复船骸还需 "+Remaining(State.RepairReady-now); return false; }
        if (State.Expansion<4) { Status="请先扩充西部海岸的土地。"; return false; }
        State.RepairReady=now+18000;
        Status="岛民已开始修复船骸，5 小时后完工。";
        return true;
    }

    internal int RepairSpeedCost(long now) => State.RepairReady > now
        ? (int)((Math.Min(18_000, State.RepairReady - now) + 3599) / 3600) : 0;

    internal bool SpeedRepair(long now, long expectedReady)
    {
        AdvanceTimers(now);
        int cost = RepairSpeedCost(now);
        if (State.RepairReady != expectedReady || cost == 0 || State.Potatoes < cost) return false;
        ChangeBalance(shells: -cost);
        State.RepairReady = now;
        AdvanceTimers(now);
        Status = "西岸探险船已修复。";
        return true;
    }

    internal bool BuyAnimal(IslandDecor item, Vector2 origin)
    {
        if (!item.IsAnimal || !item.Store || !CanBuyDecor(item)) return false;
        Cancel();
        ClearPendingPlacement();
        if (item.Id == FarmGame.BirdsId)
        {
            ChangeBalance(coins: -item.Coins, shells: -item.Shells);
            State.HasBirds = true;
            Status = FormatMessage($"已购买{item.Name}。");
            return true;
        }
        // A pet's home distinguishes its cooldown from other pets of the same type.
        // It has no footprint and starts ready to greet the owner.
        var homes = State.Decor.Where(d => d.Id == item.Id).Select(d => d.Site).ToHashSet();
        var site = walkable.Where(t => !homes.Contains(t)).OrderBy(t => Vector2.DistanceSquared(t.Center, origin))
            .Select(t => (IslandTile?)t).FirstOrDefault();
        if (site == null) { Status = "岛上没有空位了。"; return false; }
        State.Decor.Add(new(item.Id, site.Value));
        ChangeBalance(coins: -item.Coins, shells: -item.Shells, experience: item.Xp);
        if (State.HouseUpgradeReady <= clock()) State.Popularity = AddSaturated(State.Popularity, item.Popularity);
        Status = FormatMessage($"已购买{item.Name}。");
        return true;
    }

    internal void ChooseDecor(IslandDecor item, bool fromStore = false)
    {
        CancelPlacement();
        if (item.IsAnimal) return;
        if (item.Id==32020) { TogglePlanting(fromStore); return; }
        if (AtDecorLimit(item)) { Status="已达到这件物品的建造上限。"; return; }
        pendingSouvenir = !fromStore && Stock(item.Id) > 0;
        if (!pendingSouvenir && !item.Store) { Status="这件物品可以通过探险船的远航获得。"; return; }
        if (!pendingSouvenir && !CanBuyDecor(item)) return;
        if (item.NeedsWorker)
        {
            AdvanceTimers(clock());
            if (AvailableStaff < 1) { Status="请先在摩尔公寓雇用一位空闲岛民。"; return; }
        }
        PendingDecor=item;
        Status=item.Kind==36 ? FormatMessage($"点击近海水域放置{item.Name}。") : FormatMessage($"点击空地放置{item.Name}。");
    }

    private bool ConfirmDecor(IslandDecor d, IslandTile site, bool flip)
    {
        if (AtDecorLimit(d)) return false;
        long now = clock();
        if (d.NeedsWorker)
        {
            AdvanceTimers(now);
            if (AvailableStaff < 1) { Status = "需要一位空闲岛民施工。"; return false; }
        }
        bool shipGift = PendingShipGift == d.Id;
        if (shipGift)
        {
            if (!State.Cargo.Remove(d.Id)) return false;
        }
        else if (pendingSouvenir)
        {
            if (Stock(d.Id) == 0) return false;
            State.Souvenirs[d.Id]--;
        }
        else
        {
            if (!d.Store || !CanBuyDecor(d)) return false;
            ChangeBalance(coins: -d.Coins, shells: -d.Shells);
        }
        int duration = NewConstructionSeconds(d.BuildSeconds);
        long ready = duration > 0 ? now + duration : 0;
        State.Decor.Add(new(d.Id, site, flip, ConstructionReady: ready, ConstructionDuration: duration,
            ProductionReady: pendingSouvenir && d.HasScheduledOutput ? now + d.CooldownSeconds : null));
        RecordDaily("building", d.Id, now);
        Credit("building", d.Id);
        if (ready > 0) Status = FormatMessage($"{d.Name}已开工，预计 {Remaining(duration)}");
        else
        {
            Status = FormatMessage($"已放置{d.Name}。");
            CreditCompletedDecor(d, now, pendingSouvenir);
            CheckOwnedQuests();
        }
        return true;
    }

    private void AdvanceDecor(long now)
    {
        AdvanceWashRoom(now);
        for (int i = 0; i < State.Decor.Count; i++)
        {
            var placed = State.Decor[i];
            if (placed.ProductionReady is { } productionReady && decorTypes.TryGetValue(placed.Id, out var producer) &&
                producer.HasScheduledOutput)
            {
                // OutputHanlder starts a full interval from the observed time after a clock rollback.
                long latestReady = now + producer.CooldownSeconds;
                if (productionReady > latestReady)
                    State.Decor[i] = placed = placed with { ProductionReady = latestReady };
            }
            if (placed.ConstructionReady <= 0 || placed.ConstructionReady > now ||
                IsFinishingConstruction(new(placed.Id, placed.Site))) continue;
            State.Decor[i] = placed with { ConstructionReady = 0, ConstructionDuration = 0 };
            CreditCompletedDecor(Decor(placed.Id), now);
        }
    }

    internal IslandShopYield PlacementYield(IslandDecor decor, long now)
    {
        // NewScenePorter.finishBuild: uses the XP card only for XP. Actual buildings
        // credit both XP and popularity via Building.showOutGoldXP on completion.
        if (decor.BuildSeconds > 0 || decor.Kind is 5 or 6 or 12 or 13 or 21)
            return ShopYield(decor.RewardCoins, decor.Xp, decor.Popularity, now);
        var rates = ClubRates;
        int xp = int.CreateSaturating(CardYield(decor.Xp, true, now) * (rates?.Xp ?? 1f));
        int popularity = State.HouseUpgradeReady > now ? 0 :
            int.CreateSaturating(decor.Popularity * (rates?.Popularity ?? 1f));
        return new(decor.RewardCoins, xp, popularity);
    }

    private void CreditCompletedDecor(IslandDecor decor, long now, bool fromStock = false)
    {
        if (decor.Id == ShellTreeId) State.ShellTree = new();
        if (!fromStock || (decor.StoreAble & 1) == 0) CreditShopYield(PlacementYield(decor, now));
        CheckMedals(MedalCondition.BuildDecor | MedalCondition.OwnDecor);
        RecordDaily("own", decor.Id, now);
        CreditCafe("own", decor.Id);
        Credit("own", decor.Id);
    }
}
