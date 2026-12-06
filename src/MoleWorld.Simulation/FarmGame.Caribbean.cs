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
    public int CaribbeanReached { get; private set; }
    public int SeaSouls { get; private set; }
    public int CaribbeanMiles { get; private set; }
    public long CaribbeanRestUntil { get; private set; }
    public int CaribbeanPrizeId { get; private set; }
    public int CaribbeanPrizeCount { get; private set; }
    public const int CaribbeanLegMiles=1000;
    public const int SeaSoulItemId = 712;
    private const byte SeaSoulBalanceBeforeVoyage = 0x80;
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
        if (CaribbeanReached!=0) return;
        CaribbeanReached=1;
        Status="红枫号已靠泊月光岭。";
        Revision++;
    }

    private void EarnSeaSouls()
    {
        if (CaribbeanReached>0) SeaSouls=AddReward(SeaSouls,5);
    }

    public int CaribbeanAttempts(int site,int depth,DateTimeOffset now) =>
        site is <1 or >5 || depth is <0 or >2 ? 0 : CaribbeanLimit(depth)-
            (LocalDayNumber(Math.Max(lastTime,now.ToUnixTimeMilliseconds()))==caribbeanDay ? caribbeanUsed[(site-1)*3+depth] : 0);

    public long CaribbeanRestSeconds(DateTimeOffset now) =>
        Math.Max(0,(CaribbeanRestUntil-Math.Max(lastTime,now.ToUnixTimeMilliseconds())+999)/1000);

    public bool AdvanceCaribbean(int souls,DateTimeOffset now)
    {
        Observe(now);
        if (CaribbeanReached is <1 or >=5 || souls is not (5 or 10)) return false;
        if (CaribbeanRestSeconds(now)>0) { Status="红枫号正在靠港维护。"; return false; }
        if (SeaSouls<souls) { Status="海之魂不足。可通过占卜领奖、拉姆家园兑换或摩乐乐的礼物获得。"; return false; }
        if (souls*100>CaribbeanLegMiles-CaribbeanMiles) { Status="距下一站只需 5 颗海之魂。"; return false; }
        SeaSouls-=souls;
        CaribbeanMiles+=souls*100;
        int earned=souls==5 ? 50 : 120;
        Coins=AddReward(Coins,earned);
        Experience=AddReward(Experience,earned);
        Status=FormatMessage($"前进 {souls*100} 海里，获得 {earned} 摩尔豆和 {earned} 经验。");
        if (CaribbeanMiles==CaribbeanLegMiles)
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
        long remaining=CaribbeanRestSeconds(now);
        if (remaining==0) return false;
        int price=(int)(remaining/3600)+1;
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
        if (id==0) return false;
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
                else gifts[id]=AddReward(gifts.GetValueOrDefault(id),count);
                break;
        }
        CaribbeanPrizeId=CaribbeanPrizeCount=0;
        Status=FormatMessage($"已领取{CaribbeanPrizeName(id)} ×{count}。");
        Revision++;
        return true;
    }

    public static string CaribbeanPrizeName(int id) => id switch { 701=>"摩尔豆",702=>"经验",705=>"占卜券",SeaSoulItemId=>"海之魂",
        _=>ManorCatalog.Default.FindItem(id)!.Name };

    private void WriteCaribbean(BinaryWriter writer)
    {
        if (CaribbeanReached==0)
        {
            writer.Write(SeaSouls > 0 ? SeaSoulBalanceBeforeVoyage : (byte)0);
            if (SeaSouls > 0) writer.Write(SeaSouls);
            return;
        }
        writer.Write((byte)CaribbeanReached);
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
        CaribbeanReached=station;
        if (CaribbeanReached==0) return true;
        if (CaribbeanReached>5 || end-reader.BaseStream.Position<43) return false;
        SeaSouls=reader.ReadInt32(); CaribbeanMiles=reader.ReadInt32(); CaribbeanRestUntil=reader.ReadInt64();
        CaribbeanPrizeId=reader.ReadInt32(); CaribbeanPrizeCount=reader.ReadInt32(); caribbeanDay=reader.ReadInt32();
        if (reader.Read(caribbeanUsed)!=caribbeanUsed.Length || SeaSouls<0 || CaribbeanMiles is not (0 or 500) ||
            CaribbeanReached==5 && CaribbeanMiles!=0 || CaribbeanRestUntil<0 || CaribbeanRestUntil>stamp+18*3600_000L ||
            caribbeanDay<0 || caribbeanDay>LocalDayNumber(stamp)) return false;
        for (int i=0;i<caribbeanUsed.Length;i++)
            if (caribbeanUsed[i]>CaribbeanLimit(i%3) || (i/3>=CaribbeanReached || caribbeanDay==0) && caribbeanUsed[i]!=0) return false;
        return CaribbeanPrizeId==0 ? CaribbeanPrizeCount==0 : CaribbeanSites.Take(CaribbeanReached).SelectMany(s=>s.Pools)
            .SelectMany(p=>p).Any(p=>p.Id==CaribbeanPrizeId && p.Count==CaribbeanPrizeCount);
    }
}
