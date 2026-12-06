namespace MoleWorld.Client.Regions;

internal sealed record VoyageChart(int Id,string Name,string Art,int[] Fragments);
internal sealed record VoyageGift(int Id,int Weight,int Count);
internal sealed record VoyagePool(int Map,int Crew,int Coins,int Shells,VoyageGift[] Rewards);
internal sealed record VoyageFragment(int Id,string Name,int Shells,bool Store);
internal sealed record CafeContract(int Id,string Tip,string Kind,int Target,int Count,int Gold,int Xp,int Fragment);
internal sealed record IslandVoyages(VoyageChart[] Maps,VoyagePool[] Pools,CafeContract[] Cafe,VoyageFragment[] Fragments,
    int Seconds,int Cooldown);
internal sealed class IslandCafeJob
{
    public int Id { get; set; }
    public int Progress { get; set; }
    public long Due { get; set; }
    public int[]? RemainingGifts { get; set; }
}

internal sealed partial class IslandSave
{
    public List<int> Fragments { get; set; } = [];
    public int SailingMap { get; set; }
    public int SailingCrew { get; set; }
    public long SailStart { get; set; }
    public long SailReady { get; set; }
    public int SailCooldownSeconds { get; set; }
    public long NextSail { get; set; }
    public List<int> Cargo { get; set; } = [];
    public List<int> LastCargo { get; set; } = [];
    public int LastSailingMap { get; set; }
    public int LastSailingCrew { get; set; }
    public Dictionary<int,int> Souvenirs { get; set; } = [];
    public List<IslandCafeJob> CafeJobs { get; set; } = [];
    public List<int> CafeCompleted { get; set; } = [];
    public int CafeVersion { get; set; }
    public bool CafeBookSeen { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    internal IslandVoyages Voyages => Map.Economy.Voyages;
    internal CafeContract Cafe(int id) => Voyages.Cafe.Single(c=>c.Id==id);
    internal VoyagePool Pool(int map,int crew) => Voyages.Pools.Single(p=>p.Map==map && p.Crew==crew);
    internal bool ChartReady(VoyageChart map) => map.Fragments.All(State.Fragments.Contains);
    internal int Stock(int id) => State.Souvenirs.GetValueOrDefault(id);
    internal bool HasReturnedCargo => State.SailReady == 0 && State.Cargo.Count > 0;
    internal int PendingShipGift { get; private set; }
    internal int VoyageSeconds => ClubRates is { SailSeconds: > 0 } rates ? rates.SailSeconds : Voyages.Seconds;
    internal int VoyageCooldown => ClubRates is { SailCooldown: > 0 } rates ? rates.SailCooldown : Voyages.Cooldown;

    private void InitializeCharts()
    {
        // Older builds treated these two object IDs as currency. Backfill the charts
        // idempotently while preserving the actual balance of every existing save.
        if (State.NextQuest>81) AddFragment(31005);
        if (State.NextQuest>83) AddFragment(31007);
    }

    private void AddFragment(int id)
    {
        if (!State.Fragments.Contains(id)) State.Fragments.Add(id);
    }

    internal bool BuyFragment(int id)
    {
        var frag=Voyages.Fragments.Single(f=>f.Id==id);
        if (State.Fragments.Contains(id)) { Status="已经拥有这块地图碎片。"; return false; }
        if (!frag.Store) { Status=id is 31005 or 31007 ? "完成布兰的树海任务可获得此碎片。" : "完成对应的咖啡馆委托可获得此碎片。"; return false; }
        if (State.Potatoes<frag.Shells) { Status=FormatMessage($"这块地图碎片需 {frag.Shells} 枚超级贝壳。"); return false; }
        ChangeBalance(shells: -frag.Shells);
        AddFragment(id);
        Status=FormatMessage($"得到{frag.Name}。");
        return true;
    }

    internal bool Sail(int mapId,int crew,long now,Random? random=null)
    {
        AdvanceTimers(now);
        var map=Voyages.Maps.FirstOrDefault(m=>m.Id==mapId);
        if (!State.ShipReady) { Status="修好西岸的探险船后即可出海。"; return false; }
        if (map == null || !ChartReady(map)) { Status="请选择已开启的探险地图。"; return false; }
        if (State.SailReady!=0 || HasReturnedCargo) { Status="上一次航行尚未交接。"; return false; }
        if (State.NextSail>now) { Status="探险船正在补给，还需 "+Remaining(State.NextSail-now); return false; }
        if (crew is <1 or >4 || AvailableStaff<crew) { Status="空闲岛民不足。"; return false; }
        var pool=Pool(mapId,crew);
        if (State.Coins<pool.Coins || State.Potatoes<pool.Shells) { Status="出航费用不足。"; return false; }
        ChangeBalance(coins: -pool.Coins, shells: -pool.Shells);
        State.SailingMap=mapId;
        State.SailingCrew=crew;
        State.SailStart=now;
        State.SailReady=now+VoyageSeconds;
        State.SailCooldownSeconds=VoyageCooldown;
        State.NextSail=0;
        State.Cargo.Clear();
        random??=Random.Shared;
        int total=pool.Rewards.Sum(r=>r.Weight);
        // getSailGifts (0x361AD0) makes one weighted draw per pool entry and
        // only inserts a reward once. Persist the draw across suspend/restart.
        for (int i=0;i<pool.Rewards.Length;i++)
        {
            int roll=random.Next(total);
            foreach (var gift in pool.Rewards)
            {
                roll-=gift.Weight;
                if (roll>0) continue;
                if (!State.Cargo.Contains(gift.Id)) State.Cargo.Add(gift.Id);
                break;
            }
        }
        Status=FormatMessage($"{crew} 位岛民已启航前往{map.Name}，航程 {VoyageSeconds/60} 分钟。");
        return true;
    }

    private void ReturnShip(long now)
    {
        if (State.SailReady == 0) return;
        if (now < State.SailStart)
        {
            State.SailReady = now + (State.SailReady - State.SailStart);
            State.SailStart = now;
        }
        if (now < State.SailReady) return;
        // The original starts maintenance when the return is observed (0x361DBC).
        // Older tickets promised a fixed interval from their scheduled arrival.
        State.NextSail = State.SailCooldownSeconds > 0
            ? now + State.SailCooldownSeconds : State.SailReady + Voyages.Cooldown;
        State.LastCargo=[..State.Cargo];
        State.LastSailingMap=State.SailingMap;
        State.LastSailingCrew=State.SailingCrew;
        State.SailReady=0;
        State.SailingCrew=0;
        State.SailCooldownSeconds=0;
    }

    internal VoyageGift? ReturnedGift(int id) => HasReturnedCargo && State.Cargo.Contains(id)
        ? Pool(State.LastSailingMap, State.LastSailingCrew).Rewards.FirstOrDefault(gift => gift.Id == id) : null;

    internal bool ClaimShipGift(int id, long now)
    {
        AdvanceTimers(now);
        if (ReturnedGift(id) is not { } gift) return false;
        if (id is >= 701 and <= 704)
        {
            switch (id)
            {
                case 701: ChangeBalance(coins: gift.Count); break;
                case 702: ChangeBalance(experience: gift.Count); break;
                case 703: State.Popularity = AddSaturated(State.Popularity,gift.Count); break;
                case 704: ChangeBalance(shells: gift.Count); break;
            }
            State.Cargo.Remove(id);
        }
        else
        {
            CancelPlacement();
            var item = Decor(id);
            PendingShipGift = id;
            if (id == 32020) Planting = true;
            else PendingDecor = item;
            Status = item.Kind == 36 ? FormatMessage($"点击近海水域摆放{item.Name}。") : FormatMessage($"点击空地摆放{item.Name}。");
        }
        return true;
    }

    internal bool SpeedMaintenance(long now, long expectedNextSail)
    {
        AdvanceTimers(now);
        if (!State.ShipReady || State.SailReady != 0 || HasReturnedCargo || State.NextSail != expectedNextSail ||
            State.NextSail <= now || State.Potatoes < 10) return false;
        ChangeBalance(shells: -10);
        State.NextSail = 0;
        Status = "探险船的维护已完成。";
        return true;
    }

}
