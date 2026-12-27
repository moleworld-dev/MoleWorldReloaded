using MoleWorld.Simulation;
using System.Text.Json.Serialization;

namespace MoleWorld.Client.Regions;

internal sealed record IslandExpansion(int Id, int Level, int Coins, int[] Visible, int[][] Extra);
internal sealed record IslandUpgrade(int Level, int House, int Coins, int Seconds);
internal sealed record IslandBlueprint(int Id, string Name, string Art, int Level, int Coins, int Seconds,
    int Width, int Height, int PixelsWide, int PixelsHigh, IslandUpgrade[] Levels,
    int RewardGold = 0, int RewardXp = 0, int RewardPopularity = 0, bool UpgradeShow = false);
internal sealed record IslandProduct(int Id, string Name, int Shop, int Level, int Coins, int Shells,
    int Seconds, int Gold, int Xp, int Popularity);
internal sealed record IslandHouse(int Level, int Coins, int Popularity, int Seconds, int Gold, int Xp,
    int Cooldown, int Workers, int SpeedupShells);
internal sealed record IslandClubOutput(int Level, float Gold, float Xp, int SailSeconds, int SailCooldown, float Popularity = 1f);
internal readonly record struct IslandShopYield(int Gold, int Xp, int Popularity);
internal sealed record IslandDecor(int Id,string Name,string Art,int Level,int Coins,int Shells,int Width,int Height,
    int PixelsWide,int PixelsHigh,int Kind,int Xp,int Popularity,bool Store,int StoreAble=0,bool Destroyable=false,
    int Limit=0,int BuildSeconds=0,bool NeedsWorker=false,int CooldownSeconds=0,int OutputCoins=0,int OutputXp=0,
    int OutputPopularity=0,int RestPlace=0,string? Music=null,bool UpgradeShow=false,int VipOnly=0,
    int GameId=0,int AccelerateSecondsPerShell=0,int RewardCoins=0,int AffectType=0,int DayNightTag=0)
{
    internal bool HasScheduledOutput => Kind is 14 or 36 && BuildSeconds == 0 && CooldownSeconds > 0 &&
        (OutputXp > 0 || OutputCoins > 0);
    internal bool Roaming => RestPlace == 2;
    internal bool IsAnimal => Roaming || Id == FarmGame.BirdsId;
    internal bool BlocksWalking => Kind is not (4 or 36) && !IsAnimal;
}
internal sealed record PlacedDecor(int Id,IslandTile Site,bool Flipped=false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long ConstructionReady=0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ProductionReady=null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ConstructionDuration=0);
internal sealed record IslandQuest(int Id, string Title, string Tip, int Xp, int Potatoes, int Popularity,
    string Kind,int[] Targets,int Count);
internal sealed record IslandEconomy(IslandExpansion[] Expansions, IslandBlueprint[] Buildings,
    IslandProduct[] Products, IslandHouse[] House, IslandQuest[] Quests, int HireSeconds, int HireShellPeriod,
    IslandDecor[] Decor,int[][] Water,IslandPatch[] Ship,IslandVoyages Voyages,IslandDailyQuest[]? Daily = null,
    IslandAchievement[]? Achievements = null, IslandClubOutput[]? ClubOutput = null)
{
    internal IEnumerable<(int Id, string Art)> LevelUnlocks(int level) =>
        Decor.Where(item => item.Store && item.UpgradeShow && item.Level == level).Select(item => (item.Id, item.Art))
            .Concat(Buildings.Where(item => item.UpgradeShow && item.Level == level).Select(item => (item.Id, item.Art)));
}

internal sealed class IslandShop
{
    public int Id { get; set; }
    public IslandTile Site { get; set; }
    public int Level { get; set; } = 1;
    public long ConstructionReady { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ConstructionDuration { get; set; }
    public long UpgradeReady { get; set; }
    public long SaleReady { get; set; }
    // The flag stays on the building after onSaleFinish releases its seller, until onAlarmFlagTouched.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SaleFinished { get; set; }
    internal long JobReady => Math.Max(SaleReady, UpgradeReady);
    internal bool CanCollect(long now) => SaleReady > 0 && (SaleFinished || SaleReady <= now);
    internal int SpeedCost(long now) => SaleFinished || JobReady <= now ? 0 :
        int.CreateSaturating(1 + (JobReady - now - 1) / 3600);
    public int Product { get; set; }
    public bool Flipped { get; set; }
    public bool Starter { get; set; }
}

internal sealed partial class IslandSave
{
    public int Expansion { get; set; }
    public int HouseLevel { get; set; } = 1;
    public long HouseUpgradeReady { get; set; }
    public int Staff { get; set; }
    public int Hiring { get; set; }
    public long HireReady { get; set; }
    public long DispatchReady { get; set; }
    public int NextQuest { get; set; } = 3;
    public int TaskMelons { get; set; }
    public List<IslandShop> Shops { get; set; } = [];
    public List<PlacedDecor> Decor { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasBirds { get; set; }
    public int TaskProgress { get; set; }
    public int DispatchStaff { get; set; }
    public int DispatchSeconds { get; set; }
    public long RepairReady { get; set; }
    public bool ShipReady { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    private readonly Func<long> clock;
    private static readonly IslandTile OriginalShop = new(88,22);
    private static readonly int StarterXp = FindStarterXp();
    private readonly List<IslandObject> buildings = [];
    internal IReadOnlyList<IslandObject> Buildings => buildings;
    internal IslandBlueprint? PendingBuild { get; private set; }
    internal IslandHouse House => Map.Economy.House[State.HouseLevel-1];
    internal IslandHouse? NextHouse => Map.Economy.House.ElementAtOrDefault(State.HouseLevel);
    internal IslandExpansion? NextExpansion => Map.Economy.Expansions.ElementAtOrDefault(State.Expansion);
    internal int[] Visible => State.Expansion == 0 ? Map.Visible : Map.Economy.Expansions[State.Expansion-1].Visible;
    internal int TotalExperience => State.Account?.Experience ?? AddSaturated(State.ManorExperience, State.Experience);
    internal int Level => State.Account?.Level ?? ManorCatalog.Default.LevelAt(TotalExperience);
    internal int ClubLevel => Math.Min(6, (State.Account?.Level ?? ManorCatalog.Default.LevelAt(State.ManorExperience)) / 5);
    internal int AvailableStaff => State.Staff-State.Shops.Count(s => s.ConstructionReady!=0 || s.SaleReady!=0 && !s.SaleFinished)-
                                   State.Decor.Count(d => d.ConstructionReady > 0 && Decor(d.Id).NeedsWorker)-
                                   (State.DispatchReady!=0 ? Math.Max(1,State.DispatchStaff) : 0)-
                                   State.SailingCrew-CafeWorkers-DailyStaff;
    private IslandClubOutput? ClubRates => Map.Economy.ClubOutput?.FirstOrDefault(
        row => row.Level == ClubLevel);

    private static int FindStarterXp()
    {
        int low=0, high=1;
        while (ManorCatalog.Default.LevelAt(high)<18) high*=2;
        while (low<high)
        {
            int mid=low+(high-low)/2;
            if (ManorCatalog.Default.LevelAt(mid)<18) low=mid+1; else high=mid;
        }
        return low;
    }

    private void InitializeEconomy(int manorExperience)
    {
        if (State.Account == null) State.ManorExperience = Math.Max(StarterXp, Math.Max(State.ManorExperience, manorExperience));
        State.Expansion = Math.Clamp(State.Expansion,0,Map.Economy.Expansions.Length);
        State.HouseLevel = Math.Clamp(State.HouseLevel,1,Map.Economy.House.Length);
        if (NextHouse == null) State.HouseUpgradeReady = 0;
        if (State.HouseReady == 0) State.HouseReady = clock();
        State.NextQuest = Math.Clamp(State.NextQuest,3,Map.Economy.Quests[^1].Id+1);
        State.Shops ??= [];
        if (State.EditVersion == 0)
        {
            var starter = State.Shops.FirstOrDefault(s => s.Id == 30101 && s.Site == OriginalShop);
            if (starter == null)
                State.Shops.Insert(0, starter = new() { Id=30101, Site=OriginalShop, Product=30204, SaleReady=State.MelonReady });
            starter.Starter = true;
            State.EditVersion = 1;
        }
        if (State.HasWorker) State.Staff=Math.Max(1,State.Staff);
        InitializeDecor();
        RebuildIslandOccupancy();
        InitializeCharts();
        InitializeCafe();
        ValidateDaily();
        InitializeAchievements();
        InitializeBranQuests();
        AdvanceTimers(clock());
    }

    internal IslandBlueprint Blueprint(int id) => Map.Economy.Buildings.First(b => b.Id == id);
    internal IslandProduct Product(IslandShop shop) => Map.Economy.Products.First(p => p.Id == shop.Product);


    internal void AdvanceTimers(long now)
    {
        if (visitorEstate != null) return;
        RefreshDaily(now);
        RefreshCafe(now);
        ReturnShip(now);
        RefreshDispatchedWorkers(now);
        // NewSceneApartment restarts the current recruitment interval if the clock precedes its start.
        if (State.Hiring > 0 && State.HireReady - now > Map.Economy.HireSeconds)
            State.HireReady = now + Map.Economy.HireSeconds;
        while (State.Hiring > 0 && State.HireReady > 0 && State.HireReady <= now)
        {
            State.Staff++;
            State.HasWorker=true;
            State.Hiring--;
            State.HireReady=State.Hiring==0 ? 0 : State.HireReady+Map.Economy.HireSeconds;
        }
        AdvanceHouse(now);
        foreach (var shop in State.Shops)
        {
            // NewSceneShop.innerupdate: restarts a phase if the clock precedes its recorded start.
            if (shop.ConstructionReady > now)
            {
                int duration = shop.ConstructionDuration > 0 ? shop.ConstructionDuration : Blueprint(shop.Id).Seconds;
                if (shop.ConstructionReady - now > duration) shop.ConstructionReady = now + duration;
            }
            if (shop.ConstructionReady > 0 && shop.ConstructionReady <= now &&
                !IsFinishingConstruction(new(shop.Id, shop.Site)))
            {
                shop.ConstructionReady=0;
                shop.ConstructionDuration=0;
                var plan = Blueprint(shop.Id);
                CreditShopYield(ShopYield(plan.RewardGold, plan.RewardXp, plan.RewardPopularity, now));
                Credit("own", shop.Id);
                CheckMedals(MedalCondition.BuildShop | MedalCondition.OwnShops);
            }
            if (shop.SaleReady > 0 && !shop.SaleFinished)
            {
                if (shop.SaleReady <= now) FinishSale(shop);
                else if (shop.SaleReady - now > Product(shop).Seconds)
                {
                    shop.SaleReady = now + Product(shop).Seconds;
                    if (shop.Starter) State.MelonReady = shop.SaleReady;
                }
            }
            if (shop.UpgradeReady > now && ShopUpgrade(shop) is { } upgrade && shop.UpgradeReady - now > upgrade.Seconds)
                shop.UpgradeReady = now + upgrade.Seconds;
            if (shop.UpgradeReady<=0 || shop.UpgradeReady>now) continue;
            shop.Level++;
            shop.UpgradeReady=0;
            CheckMedals(MedalCondition.UpgradeShop);
        }
        AdvanceDecor(now);
        if (State.RepairReady>0 && now<State.RepairReady-18_000)
            State.RepairReady=now+18_000;
        if (State.RepairReady>0 && State.RepairReady<=now)
        {
            State.RepairReady=0;
            State.ShipReady=true;
        }
        CheckOwnedQuests();
        if (State.Account != null && checkedClubLevel != ClubLevel)
        {
            CheckMedals(MedalCondition.Club);
            checkedClubLevel = ClubLevel;
        }
    }

    internal void Hire(long now)
    {
        AdvanceTimers(now);
        if (State.Hiring>=5) { Status="公寓的五个雇用名额已经排满了。"; return; }
        if (State.Staff+State.Hiring>=House.Workers) { Status="先升级布兰的家，提高岛民上限。"; return; }
        if (State.Hiring==0) State.HireReady=now+Map.Economy.HireSeconds;
        State.Hiring++;
        Status=FormatMessage($"已加入公寓队列，当前 {State.Hiring}/5。");
        MarkBranReady(3);
    }

    internal int HireSpeedCost(long now)
    {
        long remaining = State.HireReady - now;
        if (State.Hiring == 0 || remaining <= 0) return 0;
        // ApartmentView divides whole seconds as unsigned integers before calling ceil (0x325D84).
        return (int)Math.Clamp(remaining / Map.Economy.HireShellPeriod, 1, 5);
    }

    internal void ExchangeShell()
    {
        // One base house collection buys one shell in the offline island economy.
        int cost=Map.Rules.HouseGold;
        if (State.Coins<cost) { Status=FormatMessage($"兑换一枚贝壳需要 {cost} 摩尔豆。"); return; }
        if (State.Potatoes == int.MaxValue) { Status="超级贝壳余额已达上限。"; return; }
        ChangeBalance(coins: -cost, shells: 1);
        Status=FormatMessage($"已用 {cost} 摩尔豆兑换一枚超级贝壳。");
    }

    internal bool SpeedHire(long now, long? expectedHireReady = null)
    {
        AdvanceTimers(now);
        if (State.Hiring==0) { Status="先在公寓雇用一位摩尔。"; return false; }
        if (expectedHireReady.HasValue && State.HireReady != expectedHireReady.Value) return false;
        int cost=HireSpeedCost(now);
        if (State.Potatoes<cost) { Status=FormatMessage($"立即完成需要 {cost} 个超级贝壳。"); return false; }
        ChangeBalance(shells: -cost);
        State.HireReady=now;
        AdvanceTimers(now);
        Status="一位新岛民已到达公寓。";
        MarkBranReady(4);
        return true;
    }

    // The original shop and building both fix the gym bonus when construction starts.
    internal int NewConstructionSeconds(int seconds) =>
        seconds > 0 && Owned(IslandGymId) > 0 ? Math.Max(1, seconds / 2) : seconds;

    internal void ToggleBlueprint(IslandBlueprint b)
    {
        CancelPlacement();
        if (NeedsRestaurantUpgrade(b.Id)) { Status = FormatMessage($"升级布兰的家到{GrillRestaurantLevel}级才能建造哦！"); return; }
        if (Level<b.Level || State.Coins<b.Coins) { Status=FormatMessage($"{b.Name}需要 {b.Level} 级、{b.Coins} 摩尔豆。"); return; }
        if (AvailableStaff<1) { Status="请先在摩尔公寓雇用一位空闲岛民。"; return; }
        PendingBuild=b;
        Status=FormatMessage($"点击空地安放{b.Name}，造价 {b.Coins} 摩尔豆。");
    }

    internal void CancelPlacement()
    {
        Cancel();
        ClearPendingPlacement();
        Status="已取消摆放。";
    }

    private void ClearPendingPlacement()
    {
        pendingSouvenir=false;
        PendingShipGift = 0;
        Planting=false;
        PendingBuild=null;
        PendingDecor=null;
    }

    private bool ConfirmShop(IslandBlueprint plan, IslandTile site, bool flip)
    {
        long now = clock();
        AdvanceTimers(now);
        if (NeedsRestaurantUpgrade(plan.Id) || Level < plan.Level || AvailableStaff < 1 || State.Coins < plan.Coins)
        {
            Status = "摩尔豆或空闲岛民不足。";
            return false;
        }
        int duration = NewConstructionSeconds(plan.Seconds);
        State.Shops.Add(new()
        {
            Id = plan.Id, Site = site, Flipped = flip,
            ConstructionReady = now + duration, ConstructionDuration = duration,
            Product = Map.Economy.Products.Single(p => p.Shop == plan.Id && p.Level == 1).Id
        });
        ChangeBalance(coins: -plan.Coins);
        Credit("building", plan.Id);
        Status = FormatMessage($"{plan.Name}已开工，完工后可营业。");
        return true;
    }

    internal void Expand()
    {
        var next=NextExpansion;
        if (next==null) { Status="黄金岛全部土地已经开放。"; return; }
        if (State.Coins<next.Coins || Level<next.Level) { Status=FormatMessage($"扩地需要 {next.Level} 级和 {next.Coins} 摩尔豆。"); return; }
        ChangeBalance(coins: -next.Coins);
        State.Expansion++;
        CheckMedals(MedalCondition.Expansion);
        CheckOwnedQuests();
        RebuildIslandOccupancy();
        Status="新地块已经开放，可以前去步行和建造。";
    }

    internal IslandUpgrade? ShopUpgrade(IslandShop shop)
    {
        var levels=Blueprint(shop.Id).Levels;
        return levels.Any(a=>a.Level>shop.Level) ? levels.FirstOrDefault(a=>a.Level==shop.Level) : null;
    }

    internal void UpgradeShop(IslandShop shop,long now)
    {
        AdvanceTimers(now);
        var next=ShopUpgrade(shop);
        if (next==null) { Status="商店已经达到最高等级。"; return; }
        if (shop.ConstructionReady!=0 || shop.UpgradeReady!=0 || shop.SaleReady!=0) { Status="请先完成当前工作。"; return; }
        if (State.HouseLevel<=shop.Level || State.Coins<next.Coins) { Status=FormatMessage($"升级需布兰的家 {shop.Level+1} 级、{next.Coins} 摩尔豆。"); return; }
        ChangeBalance(coins: -next.Coins);
        shop.UpgradeReady=now+next.Seconds;
        Status="店铺开始升级。";
    }

    internal void SelectProduct(IslandShop shop,int id)
    {
        var p=Map.Economy.Products.Single(p=>p.Id==id);
        if (p.Shop!=shop.Id || shop.Level<p.Level || shop.SaleReady!=0) { Status="先完成当前销售并达到货物等级。"; return; }
        shop.Product=id;
        Status=FormatMessage($"已选{p.Name}，可以开始进货。");
    }

    private IslandShopYield ShopYield(int gold, int xp, int popularity, long now)
    {
        var rates = ClubRates;
        return new(
            int.CreateSaturating(CardYield(gold, false, now) * (rates?.Gold ?? 1f)),
            int.CreateSaturating(CardYield(xp, true, now) * (rates?.Xp ?? 1f)),
            State.HouseUpgradeReady > now ? 0 : int.CreateSaturating(CardYield(popularity, true, now) * (rates?.Popularity ?? 1f)));
    }

    internal IslandShopYield SaleYield(IslandProduct product, long now) => ShopYield(product.Gold, product.Xp, product.Popularity, now);

    private void CreditShopYield(IslandShopYield income)
    {
        ChangeBalance(coins: income.Gold, experience: income.Xp);
        State.Popularity = AddSaturated(State.Popularity, income.Popularity);
    }

    private void FinishSale(IslandShop shop)
    {
        shop.SaleFinished = true;
        // Both onSaleFinish and onQuickSale post action 14. Action 4 belongs to collection.
        if (shop.Product == 30204) MarkBranReady(5);
    }

    internal IslandShopYield? Trade(IslandShop shop,long now)
    {
        AdvanceTimers(now);
        if (visitorEstate != null || !State.Shops.Contains(shop)) return null;
        if (shop.ConstructionReady!=0 || shop.UpgradeReady!=0) { Status="商店还在施工。"; return null; }
        var p=Product(shop);
        if (shop.SaleReady>now && !shop.SaleFinished) { Status=FormatMessage($"{p.Name}正在销售，还需 ")+Remaining(shop.SaleReady-now); return null; }
        if (shop.SaleReady>0)
        {
            shop.SaleReady=0;
            shop.SaleFinished=false;
            if (shop.Starter) State.MelonReady=0;
            var income = SaleYield(p, now);
            CreditShopYield(income);
            CountMedalSales(p.Id, 1);
            CheckMedals(MedalCondition.Harvest);
            CreditCafe("harvest",p.Id);
            RecordDaily("harvest", p.Id, now);
            Status=FormatMessage($"{p.Name}售完，收入 {income.Gold} 摩尔豆、{income.Xp} 经验和 {income.Popularity} 人气。");
            Credit("harvest", p.Id);

            return income;
        }
        if (AvailableStaff<1) { Status="先在公寓雇用一位空闲岛民看店。"; return null; }
        if (State.Coins<p.Coins || State.Potatoes<p.Shells) { Status="进货资金不足。"; return null; }
        ChangeBalance(coins: -p.Coins, shells: -p.Shells);
        shop.SaleReady=now+p.Seconds;
        Status=FormatMessage($"{p.Name}已经上架。");
        if (shop.Starter) State.MelonReady=shop.SaleReady;
        return null;
    }

    internal bool SpeedSale(IslandShop shop,long now)
    {
        AdvanceTimers(now);
        if (visitorEstate != null || !State.Shops.Contains(shop)) return false;
        if (shop.SaleReady<=now || shop.SaleFinished) { Status="目前没有可加速的订单。"; return false; }
        int cost=shop.SpeedCost(now);
        if (State.Potatoes<cost) { Status=FormatMessage($"加速销售需要 {cost} 个超级贝壳。"); return false; }
        ChangeBalance(shells: -cost);
        shop.SaleReady=now;
        if (shop.Starter) State.MelonReady=now;
        Status="销售已完成，请收取收入。";
        FinishSale(shop);
        return true;
    }

}
