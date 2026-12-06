using System.Numerics;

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
    }

    private static IEnumerable<IslandTile> DecorFootprint(IslandTile site,IslandDecor d) => IslandCells(site,d.Width,d.Height);

    private int Owned(int id)
    {
        if (id is >=31001 and <=31004) return State.Expansion>=id-31000 ? 1 : 0;
        if (id==32020) return State.Cacti.Count;
        if (id is >=30101 and <=30105) return State.Shops.Count(s=>s.Id==id && s.ConstructionReady==0);
        return State.Decor.Count(s=>s.Id==id && s.ConstructionReady==0);
    }

    private bool AtDecorLimit(IslandDecor item) => item.Limit > 0 && State.Decor.Count(d => d.Id == item.Id) >= item.Limit;

    private bool CanBuyDecor(IslandDecor item)
    {
        if (item.Limit > 0 && State.Decor.Count(placed => placed.Id == item.Id) +
            State.IslandGoods.GetValueOrDefault(item.Id) >= item.Limit)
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

    private void CheckOwnedQuests()
    {
        while (CurrentQuest is { Kind:"own" } q && q.Targets.Sum(Owned)>=q.Count) AwardQuest(q.Id);
        if (State.NextQuest==79 && State.ShipReady) AwardQuest(79);
    }

    private void Credit(string kind,int id)
    {
        if (CurrentQuest is not {} q || q.Id<10 || q.Kind!=kind || !q.Targets.Contains(id)) return;
        if (++State.TaskProgress>=q.Count) AwardQuest(q.Id);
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

    internal void ChooseDecor(IslandDecor item)
    {
        CancelPlacement();
        if (item.Id==32020) { TogglePlanting(); return; }
        if (AtDecorLimit(item)) { Status="已达到这件物品的建造上限。"; return; }
        if (Stock(item.Id)==0 && !item.Store) { Status="这件物品可以通过探险船的远航获得。"; return; }
        if (Stock(item.Id)==0 && !CanBuyDecor(item)) return;
        if (item.NeedsWorker)
        {
            AdvanceTimers(clock());
            if (AvailableStaff < 1) { Status="请先在摩尔公寓雇用一位空闲岛民。"; return; }
        }
        PendingDecor=item;
        Status=item.Kind==36 ? FormatMessage($"点击近海水域放置{item.Name}。") : FormatMessage($"点击空地放置{item.Name}。");
    }

    private void PlaceDecor(Vector2 point)
    {
        var d=PendingDecor!;
        var choices=d.Kind==36 ? aquatic : BaseIslandLand();
        var invalidSite=d.Kind==36 ? "请选择已开放水域内完整的空位。" : "这里没有足够的空间。";
        if (choices.Count==0) { Status=invalidSite; return; }
        var site=choices.MinBy(t=>Vector2.DistanceSquared(t.Center,point));
        var cells=DecorFootprint(site,d).ToHashSet();
        if (Vector2.DistanceSquared(site.Center,point)>32*32 || cells.Contains(IslandTile.Read(Map.Spawn)) ||
            !CanPutEdit(d.Id,site,false,null))
        {
            Status=invalidSite;
            return;
        }
        void Purchase()
        {
            if (PendingDecor != d || AtDecorLimit(d) || !CanPutEdit(d.Id,site,false,null)) return;
            long now = clock();
            if (d.NeedsWorker)
            {
                AdvanceTimers(now);
                if (AvailableStaff < 1) { Status="需要一位空闲岛民施工。"; return; }
            }
            bool shipGift = PendingShipGift == d.Id;
            bool fromStock = shipGift || Stock(d.Id) > 0;
            if (shipGift)
            {
                if (!State.Cargo.Remove(d.Id)) return;
                PendingShipGift = 0;
            }
            else if (fromStock) State.Souvenirs[d.Id]--;
            else
            {
                if (!d.Store || !CanBuyDecor(d)) return;
                ChangeBalance(coins: -d.Coins, shells: -d.Shells);
            }
            int duration = NewConstructionSeconds(d.BuildSeconds);
            long ready = duration > 0 ? now + duration : 0;
            State.Decor.Add(new(d.Id, site, ConstructionReady: ready, ConstructionDuration: duration,
                ProductionReady: !shipGift && fromStock && d.HasScheduledOutput ? now + d.CooldownSeconds : null));
            decorCells.UnionWith(cells);
            if (d.BlocksWalking) walkable.ExceptWith(cells);
            PendingDecor=null;
            if (ready > 0) Status=FormatMessage($"{d.Name}已开工，预计 {Remaining(duration)}");
            else
            {
                Status=FormatMessage($"已放置{d.Name}。");
                CreditCompletedDecor(d, now, fromStock);
                CheckOwnedQuests();
            }
        }
        if (d.Kind==36) { Purchase(); return; }
        IEnumerable<IslandTile> approach=cells.SelectMany(c=>c.Neighbors()).Where(t=>!cells.Contains(t));
        if (d.Kind==4) approach=walkable.Contains(site) ? [site] : cells.Concat(approach);
        Route(approach,Purchase);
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
            if (placed.ConstructionReady <= 0 || placed.ConstructionReady > now) continue;
            State.Decor[i] = placed with { ConstructionReady = 0, ConstructionDuration = 0 };
            CreditCompletedDecor(Decor(placed.Id), now);
        }
    }

    private void CreditCompletedDecor(IslandDecor decor, long now, bool fromStock = false)
    {
        bool isShellTree = decor.Id == ShellTreeId;
        if (isShellTree) State.ShellTree = new();
        if (isShellTree || decor.HasScheduledOutput)
        {
            if (isShellTree || !fromStock || (decor.StoreAble & 1) == 0)
            {
                // NewScenePorter uses the XP card only for placement, and pauses placement popularity during upgrades.
                var rates = ClubRates;
                int xp = int.CreateSaturating(CardYield(decor.Xp, true, now) * (rates?.Xp ?? 1f));
                int popularity = State.HouseUpgradeReady > now ? 0 :
                    int.CreateSaturating(decor.Popularity * (rates?.Popularity ?? 1f));
                CreditShopYield(new(decor.RewardCoins, xp, popularity));
            }
        }
        else if (decor.BuildSeconds > 0)
            CreditShopYield(ShopYield(decor.RewardCoins, decor.Xp, decor.Popularity, now));
        else
        {
            ChangeBalance(coins: decor.RewardCoins, experience: decor.Xp);
            State.Popularity = AddSaturated(State.Popularity, decor.Popularity);
        }
        CheckMedals(MedalCondition.BuildDecor | MedalCondition.OwnDecor);
        RecordDaily("building", decor.Id, now);
        CreditCafe("own", decor.Id);
        Credit("building", decor.Id);
    }
}
