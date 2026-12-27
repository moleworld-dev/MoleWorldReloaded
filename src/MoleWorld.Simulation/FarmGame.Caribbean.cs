using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record CaribbeanPrize(int Id,int Count,int Weight);
public sealed record CaribbeanSite(string Name,int[] Featured,CaribbeanPrize[][] Pools);

public sealed partial class FarmGame
{
    public static IReadOnlyList<CaribbeanSite> CaribbeanSites { get; }=LoadCaribbean();
    private static readonly HashSet<int> caribbeanObjects=CaribbeanSites.SelectMany(s=>s.Pools)
        .SelectMany(p=>p).Select(p=>p.Id).Where(id=>id>1000).ToHashSet();
    public static bool IsCaribbeanObject(int id)=>caribbeanObjects.Contains(id);
    private readonly byte[] caribbeanUsed=new byte[15];
    private int caribbeanDay;
    public bool CaribbeanStarted { get; private set; }
    public int CaribbeanReached { get; private set; }
    public int SeaSouls { get; private set; }
    public int CaribbeanMiles { get; private set; }
    public long CaribbeanRestUntil { get; private set; }
    public int CaribbeanPrizeId { get; private set; }
    public int CaribbeanPrizeCount { get; private set; }
    public bool PlacingCaribbeanPrize { get; private set; }
    // CaribbeanMainLayer.init (0x3f6fa8). curIsland is the number of unlocked ports.
    // The ship starts at the estate, one leg before the first salvage site.
    private static ReadOnlySpan<int> CaribbeanDistances => [3000, 4000, 3000, 5000, 4000];
    public int CaribbeanLegMiles => CaribbeanReached < CaribbeanDistances.Length ? CaribbeanDistances[CaribbeanReached] : 0;
    public int CaribbeanDistanceLeft => CaribbeanLegMiles - CaribbeanMiles;
    public static int CaribbeanDiveDistance(int depth) => depth switch { 0 => 500, 1 => 3000, 2 => 20000, _ => 0 };
    public static int CaribbeanDonationReward(int souls) => souls switch { 5 => 50, 10 => 120, _ => 0 };
    public const int SeaSoulItemId = 712;
    private const byte SeaSoulBalanceBeforeVoyage = 0x80;
    private const byte SailingToFirstPort = 0x81;
    // The server sent one counter per depth for the requested site. These are the
    // offline allowances, independent for each of the five sites.
    public static int CaribbeanLimit(int depth) => depth switch { 0=>3,1=>2,2=>1,_=>0 };

    private static CaribbeanSite[] LoadCaribbean()
    {
        using var stream=typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.Caribbean.json")!;
        using var doc=JsonDocument.Parse(stream);
        return doc.RootElement.EnumerateArray().Select(s=>new CaribbeanSite(s.GetProperty("name").GetString()!,
            s.GetProperty("featured").EnumerateArray().Select(v=>v.GetInt32()).ToArray(),
            s.GetProperty("pools").EnumerateArray().Select(p=>p.EnumerateArray()
                .Select(e=>new CaribbeanPrize(e[0].GetInt32(),e[1].GetInt32(),e[2].GetInt32())).ToArray()).ToArray())).ToArray();
    }

    public void EnterCaribbean()
    {
        if (CaribbeanStarted) return;
        CaribbeanStarted=true;
        Status="红枫号从摩尔庄园出发，前往月光岭。";
        Revision++;
    }

    private void EarnSeaSouls()
    {
        if (CaribbeanStarted) SeaSouls=AddReward(SeaSouls,5);
    }

    public int CaribbeanAttempts(int site,int depth,DateTimeOffset now) =>
        site < 1 || site > CaribbeanReached || depth is <0 or >2 ? 0 : CaribbeanLimit(depth)-
            (LocalDayNumber(Math.Max(lastTime,now.ToUnixTimeMilliseconds()))==caribbeanDay ? caribbeanUsed[(site-1)*3+depth] : 0);

    public long CaribbeanRestSeconds(DateTimeOffset now) =>
        Math.Max(0,(CaribbeanRestUntil-Math.Max(lastTime,now.ToUnixTimeMilliseconds())+999)/1000);

    public int CaribbeanDeparturePrice(DateTimeOffset now)
    {
        long remaining=CaribbeanRestSeconds(now);
        return remaining==0 ? 0 : (int)(remaining/3600)+1;
    }

    public bool AdvanceCaribbean(int souls,DateTimeOffset now)
    {
        Observe(now);
        int earned=CaribbeanDonationReward(souls);
        if (!CaribbeanStarted || CaribbeanLegMiles==0 || earned==0 || CaribbeanPrizeId!=0) return false;
        if (CaribbeanRestSeconds(now)>0) { Status="红枫号正在靠港维护。"; return false; }
        if (SeaSouls<souls) { Status="海之魂不足。可通过占卜领奖、拉姆家园兑换或摩乐乐的礼物获得。"; return false; }
        SeaSouls-=souls;
        CaribbeanMiles+=souls*100;
        CaribbeanRestUntil=0;
        Coins=AddReward(Coins,earned);
        Experience=AddReward(Experience,earned);
        Status=FormatMessage($"前进 {souls*100} 海里，获得 {earned} 摩尔豆和 {earned} 经验。");
        // shipAdvanceSuccess (0x3f8e50) opens one port on >= and starts the next
        // leg at zero. The excess does not shorten the following journey.
        if (CaribbeanMiles>=CaribbeanLegMiles)
        {
            CaribbeanReached++;
            CaribbeanMiles=0;
            CaribbeanRestUntil=CaribbeanReached==5 ? 0 : lastTime+18*3600_000;
            Status=FormatMessage($"已抵达{CaribbeanSites[CaribbeanReached-1].Name}，可以在本站寻宝。");
        }
        Revision++;
        return true;
    }

    public bool ResumeCaribbean(DateTimeOffset now)
    {
        Observe(now);
        int price=CaribbeanDeparturePrice(now);
        if (price==0 || CaribbeanPrizeId!=0) return false;
        if (BonusCurrency<price) { Status=FormatMessage($"立即启程需要 {price} 个超级贝壳。"); return false; }
        BonusCurrency-=price;
        CaribbeanRestUntil=0;
        Status="维护已完成，可以向下一站前进。";
        Revision++;
        return true;
    }

    public bool DiveCaribbean(int site,int depth,DateTimeOffset now,Random? random=null)
    {
        Observe(now);
        if (site<1 || site>CaribbeanReached || depth is <0 or >2 || CaribbeanPrizeId!=0) return false;
        if (CaribbeanAttempts(site,depth,now)==0) { Status="本站这一深度的今日寻宝次数已用完。"; return false; }
        int gold=depth==0 ? 500 : 0, shells=depth*5;
        if (Coins<gold || BonusCurrency<shells) { Status=depth==0 ? "浅海寻宝需要 500 摩尔豆。" : FormatMessage($"寻宝需要 {shells} 个超级贝壳。"); return false; }
        int day=LocalDayNumber(lastTime);
        if (day!=caribbeanDay) { Array.Clear(caribbeanUsed); caribbeanDay=day; }
        caribbeanUsed[(site-1)*3+depth]++;
        Coins-=gold;
        BonusCurrency-=shells;
        // TreasureHuntPopLayer.generatePresentId uses a zero-based roll and <= 0.
        int roll=(random??Random.Shared).Next(100);
        foreach (var item in CaribbeanSites[site-1].Pools[depth])
        {
            roll-=item.Weight;
            if (roll>0) continue;
            CaribbeanPrizeId=item.Id;
            CaribbeanPrizeCount=item.Count;
            break;
        }
        Status="雷达已经发现宝物。";
        Revision++;
        return true;
    }

    public bool ClaimCaribbean()
    {
        int id=CaribbeanPrizeId,count=CaribbeanPrizeCount;
        if (id == 0 || HasActivityPlacement) return false;
        switch(id)
        {
            case 701: Coins=AddReward(Coins,count); break;
            case 702: Experience=AddReward(Experience,count); break;
            case 705: RewardTickets=AddReward(RewardTickets,count); break;
            case SeaSoulItemId: SeaSouls=AddReward(SeaSouls,count); break;
            default:
                var item = Item(id);
                if (IsManorPet(item))
                {
                    if (!HasRoomForPets(item, count))
                    {
                        Status = "该宠物已达到数量上限，奖励仍可稍后领取。";
                        return false;
                    }
                    for (int i = 0; i < count; i++) ReceivePet(item);
                }
                else
                {
                    // WrapperManager.addIceCreamActivityRewardToMap (0x26650c) opens
                    // the estate gift editor. Keep the paid draw pending until commit.
                    if (!item.IsStructure || count!=1) return false;
                    PlacingCaribbeanPrize=true;
                    SelectedConstructionId=id;
                    Revision++;
                    return true;
                }
                break;
        }
        CaribbeanPrizeId=CaribbeanPrizeCount=0;
        Status=FormatMessage($"已领取{CaribbeanPrizeName(id)} ×{count}。");
        Revision++;
        return true;
    }

    public void SuspendCaribbeanPlacement()
    {
        if (!PlacingCaribbeanPrize) return;
        PlacingCaribbeanPrize=false;
        SelectedConstructionId=LandId;
        Revision++;
    }

    public bool AbandonCaribbeanPlacement()
    {
        if (!PlacingCaribbeanPrize) return false;
        CaribbeanPrizeId=CaribbeanPrizeCount=0;
        SuspendCaribbeanPlacement();
        return true;
    }

    private bool PlaceCaribbeanItem(Tile destination,bool flipped)
    {
        if (CaribbeanPrizeId==0 || CaribbeanPrizeId!=SelectedConstructionId) return false;
        var item=Item(CaribbeanPrizeId);
        if (flipped && !AllowsFlip(item) || !FitsEdit(null,destination,item,flipped)) return false;
        land.Add(destination);
        InstallSite(destination,item,0,flipped,IsTimedProducer(item) ? lastTime : null);
        RecordQuestAction("req_building",item.Id);
        RecordDailyAction("build",item.Id);
        CaribbeanPrizeId=CaribbeanPrizeCount=0;
        SuspendCaribbeanPlacement();
        Status=FormatMessage($"已摆放{item.Name}");
        return true;
    }

    public static string CaribbeanPrizeName(int id) => id switch { 701=>"摩尔豆",702=>"经验",705=>"占卜券",SeaSoulItemId=>"海之魂",
        _=>ManorCatalog.Default.FindItem(id)!.Name };

    private void WriteCaribbean(BinaryWriter writer)
    {
        if (!CaribbeanStarted)
        {
            writer.Write(SeaSouls > 0 ? SeaSoulBalanceBeforeVoyage : (byte)0);
            if (SeaSouls > 0) writer.Write(SeaSouls);
            return;
        }
        writer.Write(CaribbeanReached==0 ? SailingToFirstPort : (byte)CaribbeanReached);
        writer.Write(SeaSouls); writer.Write(CaribbeanMiles); writer.Write(CaribbeanRestUntil);
        writer.Write(CaribbeanPrizeId); writer.Write(CaribbeanPrizeCount); writer.Write(caribbeanDay);
        writer.Write(caribbeanUsed);
    }

    private bool ReadCaribbean(BinaryReader reader,long stamp)
    {
        long end=reader.BaseStream.Length-sizeof(uint);
        if (reader.BaseStream.Position>=end) return false;
        byte station=reader.ReadByte();
        if (station==SeaSoulBalanceBeforeVoyage)
        {
            if (end-reader.BaseStream.Position<sizeof(int)) return false;
            SeaSouls=reader.ReadInt32();
            return SeaSouls>0;
        }
        if (station==0) return true;
        // Existing saves retain their open ports, earned miles, and remaining stop.
        CaribbeanStarted=true;
        CaribbeanReached=station==SailingToFirstPort ? 0 : station;
        if (CaribbeanReached>5 || end-reader.BaseStream.Position<43) return false;
        SeaSouls=reader.ReadInt32(); CaribbeanMiles=reader.ReadInt32(); CaribbeanRestUntil=reader.ReadInt64();
        CaribbeanPrizeId=reader.ReadInt32(); CaribbeanPrizeCount=reader.ReadInt32(); caribbeanDay=reader.ReadInt32();
        if (reader.Read(caribbeanUsed)!=caribbeanUsed.Length || SeaSouls<0 || CaribbeanMiles<0 || CaribbeanMiles%500!=0 ||
            (CaribbeanLegMiles==0 ? CaribbeanMiles!=0 : CaribbeanMiles>=CaribbeanLegMiles) ||
            (CaribbeanReached is 0 or 5 && CaribbeanRestUntil!=0) || (CaribbeanReached==0 && caribbeanDay!=0) ||
            CaribbeanRestUntil<0 || CaribbeanRestUntil>stamp+18*3600_000L ||
            caribbeanDay<0 || caribbeanDay>LocalDayNumber(stamp)) return false;
        for (int i=0;i<caribbeanUsed.Length;i++)
            if (caribbeanUsed[i]>CaribbeanLimit(i%3) || (i/3>=CaribbeanReached || caribbeanDay==0) && caribbeanUsed[i]!=0) return false;
        return CaribbeanPrizeId==0 ? CaribbeanPrizeCount==0 : CaribbeanSites.Take(CaribbeanReached).SelectMany(s=>s.Pools)
            .SelectMany(p=>p).Any(p=>p.Id==CaribbeanPrizeId && p.Count==CaribbeanPrizeCount);
    }
}
