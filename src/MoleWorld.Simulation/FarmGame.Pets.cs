namespace MoleWorld.Simulation;

public readonly record struct ManorPet(int Key, int Id, Tile Site, long GiftAt);
public readonly record struct PetStock(int Id, int Active, int Stored)
{
    public int Total => Active + Stored;
}

public sealed partial class FarmGame
{
    public const int PetHomeId = 16073;
    private readonly List<ManorPet> activePets = [];
    private readonly Dictionary<int,int> storedPets = [];
    private int lastPetKey;
    public IReadOnlyList<ManorPet> ActivePets => activePets;
    public static bool IsManorPet(CatalogItem? item) => item is {Type:14} && item.Field("rest_place")==2 &&
        item.Id is not (>=1301 and <=1307 or 14165 or 14166);

    public PetStock[] PetHomeStock() => activePets.Select(p=>p.Id).Concat(storedPets.Keys).Distinct().Order()
        .Select(id=>new PetStock(id,activePets.Count(p=>p.Id==id),storedPets.GetValueOrDefault(id))).ToArray();

    private void SpawnPet(int id, Tile origin, long giftAt) => activePets.Add(new(++lastPetKey,id,origin,giftAt));
    private static long PetTime(long start,int seconds) => Math.Min(DateTimeOffset.MaxValue.ToUnixTimeMilliseconds(),start+1000L*seconds);

    public bool BuyPet(int id, int amount = 1)
    {
        var item=ManorCatalog.Default.FindItem(id);
        if (item is null || !IsManorPet(item)) return false;
        if (!HasRoomForPets(item, amount))
        {
            Status="该宠物已达到数量上限";
            return false;
        }
        if (gifts.TryGetValue(id,out var quantity))
        {
            if (amount > quantity) return false;
            if (quantity == amount) gifts.Remove(id); else gifts[id] = quantity - amount;
        }
        else
        {
            if (item.ShopType is not (1 or 2) || !CanPay(item) ||
                (long)item.CostGold * amount > Coins || (long)item.CostVipGold * amount > BonusCurrency) return false;
            Coins -= item.CostGold * amount;
            BonusCurrency -= item.CostVipGold * amount;
        }
        for (int i = 0; i < amount; i++) ReceivePet(item);
        return true;
    }

    private bool HasRoomForPets(CatalogItem item, int quantity)
    {
        int limit = item.Field("limit_count");
        return quantity > 0 && quantity <= int.MaxValue - lastPetKey &&
            (limit <= 0 || (long)OwnedCount(item.Id) + quantity <= limit);
    }

    private void ReceivePet(CatalogItem item)
    {
        int id = item.Id;
        // VillageMenuLayer.addNewObject2Map:gift: makes a new pet's first interaction immediately available.
        SpawnPet(id, ResidentSpawnFallback(Map.Spawn), lastTime);
        Experience=AddReward(Experience,item.RewardExperience);
        RecordQuestAction("req_building",id);
        RecordQuestAction("req_own",id);
        RecordDailyAction("build",id);
        Revision++;
        Status=FormatMessage($"{item.Name}已来到庄园");
    }

    public bool PetGiftReady(int key,DateTimeOffset now) => activePets.Any(p=>p.Key==key &&
        Item(p.Id).Field("update_out_exp")>0 && Math.Max(lastTime,now.ToUnixTimeMilliseconds())>=p.GiftAt);

    public int ClaimPetGift(int key,DateTimeOffset now)
    {
        Observe(now);
        return ClaimReadyPetGift(key);
    }

    private int ClaimReadyPetGift(int key)
    {
        int index=activePets.FindIndex(p=>p.Key==key);
        if (index<0) return 0;
        var pet=activePets[index];
        var item=Item(pet.Id);
        int xp=MemberYield(BoostedExperience(item.Field("update_out_exp")));
        if (xp<=0 || lastTime<pet.GiftAt) return 0;
        activePets[index]=pet with {GiftAt=PetTime(lastTime,item.Field("use_cool_down"))};
        Experience=AddReward(Experience,xp);
        Revision++;
        Status=FormatMessage($"收到{item.Name}的礼物，获得 {xp} 经验");
        ActionCompleted?.Invoke(FarmAction.Collect,pet.Id);
        return xp;
    }

    public bool StorePet(int id)
    {
        if (OwnedCount(PetHomeId)==0) return false;
        int at=activePets.FindIndex(p=>p.Id==id);
        if (at<0 || storedPets.GetValueOrDefault(id)==int.MaxValue) return false;
        activePets.RemoveAt(at);
        storedPets[id]=storedPets.GetValueOrDefault(id)+1;
        Revision++;
        return true;
    }

    public bool ReleasePet(int id,DateTimeOffset now)
    {
        if (OwnedCount(PetHomeId)==0 || lastPetKey==int.MaxValue || !storedPets.TryGetValue(id,out int count)) return false;
        Observe(now);
        if (count==1) storedPets.Remove(id); else storedPets[id]=count-1;
        SpawnPet(id, ResidentSpawnFallback(Map.Spawn), PetTime(lastTime,Item(id).Field("use_cool_down")));
        RecordQuestAction("req_own", id);
        Revision++;
        return true;
    }

    public void RestoreLivePetQuest()
    {
        if (!CanProgressQuest || ActiveQuest is not { Action: "req_own" } quest || CanClaimQuest) return;
        // The original map loader recreates each active animal and dispatches the ownership action.
        int matches = activePets.Count(pet => quest.Objects.Contains(pet.Id));
        if (matches == 0) return;
        QuestProgress += Math.Min(matches, QuestRequired - QuestProgress);
        Revision++;
    }

    private void WriteActivityPets(BinaryWriter writer)
    {
        writer.Write(lastPetKey);
        writer.Write(activePets.Count);
        foreach (var pet in activePets)
        {
            writer.Write(pet.Key); writer.Write(pet.Id); writer.Write(pet.Site.X); writer.Write(pet.Site.Y); writer.Write(pet.GiftAt);
        }
        writer.Write(storedPets.Count);
        foreach (var (id,count) in storedPets.OrderBy(p=>p.Key)){writer.Write(id);writer.Write(count);}
    }

    private bool ReadActivityPets(BinaryReader reader)
    {
        long Remaining()=>reader.BaseStream.Length-reader.BaseStream.Position-4;
        if (Remaining()<12) return false;
        lastPetKey=reader.ReadInt32();
        int count=reader.ReadInt32();
        if (lastPetKey<0 || count<0 || count>lastPetKey || count>(Remaining()-4)/24) return false;
        int previous=0;
        for(int i=0;i<count;i++)
        {
            int key=reader.ReadInt32(),id=reader.ReadInt32();
            Tile site=new(reader.ReadInt32(),reader.ReadInt32());
            long ready=reader.ReadInt64();
            if (key<=previous || key>lastPetKey || !IsManorPet(ManorCatalog.Default.FindItem(id)) || !Map.Contains(site) || !ValidTime(ready)) return false;
            activePets.Add(new(key,id,site,ready));
            previous=key;
        }
        count=reader.ReadInt32();
        if (count<0 || count>Remaining()/8) return false;
        long total=activePets.Count;
        for(int i=0;i<count;i++)
        {
            int id=reader.ReadInt32(),amount=reader.ReadInt32();
            if (!IsManorPet(ManorCatalog.Default.FindItem(id)) || amount<=0 || !storedPets.TryAdd(id,amount)) return false;
            total+=amount;
        }
        return total<=lastPetKey;
    }
}
