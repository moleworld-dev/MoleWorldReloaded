using System.Buffers.Binary;

namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private const uint SaveMagic = 0x464C4F4D; // MOLF, little endian.
    public const byte SaveVersion = 49;
    private const byte LegacyDivineVersion = 44;
    private const int SaveHeaderBytes = 29;
    private const int SaveCropBytes = 21;
    public bool NeedsSaveAfterLoad { get; private set; }

    public byte[] Save()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(SaveMagic);
        writer.Write(SaveVersion);
        writer.Write(lastTime);
        writer.Write(Seeds);
        writer.Write(Coins);
        writer.Write(Harvested);
        writer.Write(crops.Count);
        foreach (var (tile, crop) in crops.OrderBy(entry => entry.Key.Y).ThenBy(entry => entry.Key.X))
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            bool hasWork = fieldWorkers.TryGetValue(tile,out var work);
            writer.Write((byte)(hasWork ? CropStage.Watered : crop.Stage));
            writer.Write(hasWork ? Math.Min(lastTime,work!.GrowsAt) : crop.PlantedAt);
            writer.Write(crop.PlantId);
        }
        writer.Write(Experience);
        writer.Write(BonusCurrency);
        writer.Write(ActiveQuestId);
        writer.Write(QuestProgress);
        writer.Write(Spinach);
        writer.Write(Potatoes);
        writer.Write(SelectedPlantId);
        writer.Write(land.Count + building.Count);
        foreach (Tile tile in land.Concat(building.Keys).OrderBy(tile => tile.Y).ThenBy(tile => tile.X))
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            if (building.TryGetValue(tile, out var job))
            {
                bool hasWorkerOrder = residenceWorkers.TryGetValue(tile, out var work);
                // GameData.saveMapData archives a state-1 bridge/stair as state 2 from snapshot time.
                bool projectFirstTick = job.Crossing?.Phase == CrossingAppearance.Preview;
                byte state = job.Crossing != null ? job.Crossing.Encode(job.WithGym) :
                    hasWorkerOrder && work!.Quick ? (byte)(job.WithGym ? 5 : 4) :
                    job.CreditedTutorialLand ? (byte)6 : job.WithGym ? (byte)2 : (byte)1;
                writer.Write(state);
                writer.Write(hasWorkerOrder ? Math.Min(lastTime, work!.StartedAt) : projectFirstTick ? lastTime : job.StartedAtMs);
            }
            else
            {
                writer.Write((byte)0);
                writer.Write(0L);
            }
        }
        writer.Write(TotalFish);
        writer.Write(FishingPending);
        // Activity editor reservations end with this session.
        writer.Write(HasActivityPlacement ? LandId : SelectedConstructionId);
        writer.Write(structureKinds.Count);
        foreach (var (tile, id) in structureKinds.OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X))
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            writer.Write(id);
        }
        writer.Write(produce.Count);
        foreach (var (id, amount) in produce.OrderBy(pair => pair.Key))
        {
            writer.Write(id);
            writer.Write(amount);
        }
        writer.Write(ranchCollection.Count);
        foreach (var (tile, time) in ranchCollection.OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X))
        {
            writer.Write(tile.X);
            writer.Write(tile.Y);
            writer.Write(time);
        }
        writer.Write(workStarted.HasValue);
        if (workStarted.HasValue) writer.Write(workStarted.Value);
        writer.Write(TotalFruit);
        writer.Write(CutFruitPending);
        writer.Write(HasVisitedNpcManor);
        writer.Write(lastGift.HasValue);
        if (lastGift.HasValue) writer.Write(lastGift.Value);
        writer.Write(freeSites.Count);
        foreach (Tile site in freeSites.OrderBy(tile => tile.Y).ThenBy(tile => tile.X))
        {
            writer.Write(site.X);
            writer.Write(site.Y);
        }
        writer.Write(upgrades.Count);
        foreach (var (site, grade) in upgrades.OrderBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X))
        {
            writer.Write(site.X);
            writer.Write(site.Y);
            writer.Write(grade);
        }
        writer.Write(gifts.Count);
        foreach (var (id, quantity) in gifts.OrderBy(pair => pair.Key))
        {
            writer.Write(id);
            writer.Write(quantity);
        }
        writer.Write(TotalBugs);
        writer.Write(BugsPending);
        writer.Write(TotalMining);
        writer.Write(MiningPending);
        writer.Write(RecruitedResidentCount);
        writer.Write(initialHousedResidents);
        WriteEditing(writer);
        WriteWorkshopState(writer);
        WriteDailyState(writer);
        WriteWashRoom(writer);
        WriteOrchard(writer);
        WriteBouquetState(writer);
        writer.Write(SnowfieldOpen);
        writer.Write(SouthExpanded);
        WriteEvents(writer);
        WriteCaribbean(writer);
        WritePrincess(writer);
        WriteAchievements(writer);
        WriteArcadeRooms(writer);
        WriteSpecialFish(writer);
        WriteMusicHall(writer);
        writer.Write(exchangedStampRows);
        WriteCoupons(writer);
        writer.Write(levelGiftMask);
        WriteSeabed(writer);
        WriteActivityPets(writer);
        WriteActivityCodes(writer);
        WriteWaterTower(writer);
        WriteHouseSweeps(writer);
        WriteBoostCard(writer, true);
        WriteBoostCard(writer, false);
        writer.Write(islandWateringExperienceCredited);
        WriteCandyResidents(writer);
        WriteWaitingCandy(writer);
        WriteFieldWorkers(writer);
        WriteFriendVisits(writer);
        writer.Write(yaliCooldownAt);
        writer.Write((byte)(AwaitingQuestAcceptance ? 2 : explicitQuestAcceptance ? 1 : 0));
        writer.Write(giftPreviewId);
        WriteGoldenIsland(writer);
        WriteSeasonalActivities(writer);
        uint checksum = Checksum(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        writer.Write(checksum);
        return stream.ToArray();
    }

    public static bool TryLoad(FarmMap map, ReadOnlySpan<byte> data, DateTimeOffset now, out FarmGame game)
    {
        game = new FarmGame(map, now);
        if (data.Length < SaveHeaderBytes + sizeof(uint) || BinaryPrimitives.ReadUInt32LittleEndian(data) != SaveMagic ||
            data[4] is < LegacyDivineVersion or > SaveVersion ||
            Checksum(data[..^4]) != BinaryPrimitives.ReadUInt32LittleEndian(data[^4..]))
            return false;

        using var reader = new BinaryReader(new MemoryStream(data.ToArray(), writable: false));
        reader.BaseStream.Position = 5;
        long timestamp = reader.ReadInt64();
        int seeds = reader.ReadInt32();
        int coins = reader.ReadInt32();
        int harvested = reader.ReadInt32();
        int count = reader.ReadInt32();
        long prefixBytes = SaveHeaderBytes + (long)SaveCropBytes * count;
        if (!ValidTime(timestamp) || seeds < 0 || coins < 0 || harvested < 0 || count < 0 ||
            prefixBytes + 32 + sizeof(uint) > data.Length) return false;

        var restored = new FarmGame(map, now);
        restored.lastTime = Math.Max(restored.lastTime, timestamp);
        HashSet<Tile> seen = [];
        for (int i = 0; i < count; i++)
        {
            var tile = new Tile(reader.ReadInt32(), reader.ReadInt32());
            var stage = (CropStage)reader.ReadByte();
            long plantedAt = reader.ReadInt64();
            int plantId = reader.ReadInt32();
            if (!seen.Add(tile) || tile.X < 0 || tile.Y < 0) return false;
            if (!ValidTime(plantedAt) || plantedAt > timestamp || ManorCatalog.Default.FindItem(plantId) is not { IsPlant: true }) return false;
            if (stage is not (CropStage.Planted or CropStage.Watered)) return false;
            restored.crops.Add(tile, new Crop(plantId, stage, plantedAt));
        }

        restored.Seeds = seeds;
        restored.Coins = coins;
        restored.Harvested = harvested;
        if (!restored.ReadProgress(reader, timestamp, data[4])) return false;
        foreach (Tile site in restored.land.Concat(restored.building.Keys))
            restored.Occupy(site, restored.GetStructureId(site));
        restored.nextCandyTransition = long.MinValue;
        restored.RefreshCandyObstacles();
        if (!restored.RestoreWaterTower()) return false;
        restored.Status = "已返回庄园";

        long revisionBeforeRecovery = restored.Revision;
        restored.RestoreWildlife();
        restored.CollectVisitCoupons();
        if (!restored.RestorePlows() || !restored.RestoreResidences() || !restored.RestoreCrossings()) return false;
        restored.CheckObjectQuest();
        restored.CheckUniqueUpgradeQuest();
        restored.Observe(DateTimeOffset.FromUnixTimeMilliseconds(restored.lastTime));
        restored.RestoreFieldAttendants();
        restored.RestoreLivePetQuest();
        restored.NeedsSaveAfterLoad = data[4] < SaveVersion || restored.Revision != revisionBeforeRecovery;
        game = restored;
        return true;
    }

    private bool ReadProgress(BinaryReader reader, long timestamp, byte version)
    {
        experience = reader.ReadInt32();
        BonusCurrency = reader.ReadInt32();
        ActiveQuestId = reader.ReadInt32();
        QuestProgress = reader.ReadInt32();
        Spinach = reader.ReadInt32();
        Potatoes = reader.ReadInt32();
        SelectedPlantId = reader.ReadInt32();
        int count = reader.ReadInt32();
        int lastQuest = ManorCatalog.Default.Quests[^1].Id;
        if (Experience < 0 || BonusCurrency < 0 || ActiveQuestId < 1 || ActiveQuestId > lastQuest + 1 ||
            QuestProgress < 0 || QuestProgress > QuestRequired || Spinach < 0 || Potatoes < 0 ||
            ManorCatalog.Default.FindItem(SelectedPlantId) is not { IsPlant: true } ||
            count < 0 || count * 17L + 9 > reader.BaseStream.Length - reader.BaseStream.Position)
            return false;
        HashSet<Tile> seen = [];
        for (int i = 0; i < count; i++)
        {
            var tile = new Tile(reader.ReadInt32(), reader.ReadInt32());
            byte pending = reader.ReadByte();
            long started = reader.ReadInt64();
            bool crossing = CrossingProgress.IsEncoded(pending);
            if (tile.X < 0 || tile.Y < 0 || !seen.Add(tile) ||
                !crossing && (pending == 3 || pending > 6) ||
                (pending == 0 ? started != 0 : !ValidTime(started) || started > timestamp))
                return false;
            if (crossing) building.Add(tile, new(started,(pending & 1) != 0) { Crossing = CrossingProgress.Decode(pending) });
            else if (pending != 0) building.Add(tile, new(started, pending is 2 or 5, QuickResidence: pending is 4 or 5)
                { CreditedTutorialLand = pending == 6 });
            else land.Add(tile);
        }
        TotalFish = reader.ReadInt32();
        byte fishing = reader.ReadByte();
        if (TotalFish < 0 || fishing > 1) return false;
        FishingPending = fishing == 1;
        if (!ReadCatalogState(reader, seen, timestamp) || reader.BaseStream.Length - reader.BaseStream.Position < 9) return false;
        TotalFruit = reader.ReadInt32();
        byte fruit = reader.ReadByte();
        if (TotalFruit < 0 || fruit > 1) return false;
        CutFruitPending = fruit == 1;
        if (!ReadSocialAndPlacement(reader, timestamp, seen) || !ReadUpgradesAndGifts(reader, seen) ||
            reader.BaseStream.Length - reader.BaseStream.Position < 22) return false;

        TotalBugs = reader.ReadInt32();
        byte bugs = reader.ReadByte();
        TotalMining = reader.ReadInt32();
        byte mining = reader.ReadByte();
        RecruitedResidentCount = reader.ReadInt32();
        initialHousedResidents = reader.ReadInt32();
        if (TotalBugs < 0 || TotalMining < 0 || bugs > 1 || mining > 1 || initialHousedResidents is < 0 or > 3 ||
            RecruitedResidentCount < 0 || RecruitedResidentCount > 107 + initialHousedResidents) return false;
        BugsPending = bugs == 1;
        MiningPending = mining == 1;

        if (!ReadEditing(reader, timestamp, seen) || !ReadWorkshopState(reader, timestamp, version) || !ReadDailyState(reader) ||
            !ReadWashRoom(reader) || !ReadOrchard(reader, timestamp) || !ReadBouquetState(reader) ||
            reader.BaseStream.Length - reader.BaseStream.Position < 6) return false;
        byte snow = reader.ReadByte(), south = reader.ReadByte();
        if (snow > 1 || south > 1) return false;
        SnowfieldOpen = snow == 1;
        SouthExpanded = south == 1;
        if (!ReadEvents(reader, timestamp) || !ReadCaribbean(reader, timestamp) || !ReadPrincess(reader, timestamp) ||
            !ReadAchievements(reader, timestamp) || !ReadArcadeRooms(reader, timestamp) || !ReadSpecialFish(reader) ||
            !ReadMusicHall(reader) || !ReadStampExchange(reader) || !ReadCoupons(reader) || !ReadLevelGifts(reader) ||
            !ReadSeabed(reader) || !ReadActivityPets(reader) || !ReadActivityCodes(reader) || !ReadWaterTower(reader, timestamp) ||
            !ReadHouseSweeps(reader, timestamp) || !ReadBoostCard(reader, true, timestamp, out experienceCard) ||
            !ReadBoostCard(reader, false, timestamp, out goldCard) ||
            reader.BaseStream.Length - reader.BaseStream.Position < sizeof(int) + sizeof(uint)) return false;
        islandWateringExperienceCredited = reader.ReadInt32();
        if (islandWateringExperienceCredited < 0 || !ReadCandyResidents(reader, timestamp) || !ReadWaitingCandy(reader, timestamp) ||
            !ReadFieldWorkers(reader, timestamp) || !ReadFriendVisits(reader, timestamp) ||
            reader.BaseStream.Length - reader.BaseStream.Position < sizeof(long) + 1 + sizeof(int) + sizeof(uint)) return false;
        yaliCooldownAt = reader.ReadInt64();
        if (!ValidTime(yaliCooldownAt) || yaliCooldownAt > timestamp) return false;
        byte stage = reader.ReadByte();
        if (stage > 2 || stage == 2 && (QuestProgress != 0 || IsWorking || ActiveQuest is not { IsAutomatic: true })) return false;
        explicitQuestAcceptance = stage > 0;
        AwaitingQuestAcceptance = stage == 2;
        giftPreviewId = reader.ReadInt32();
        if (giftPreviewId != 0 && ManorCatalog.Default.FindItem(giftPreviewId) is not { IsLeleGift: true }) return false;
        if (!ReadGoldenIsland(reader) || !ReadSeasonalActivities(reader, version, timestamp)) return false;
        // Field bookings refer to the saved crop and land, so remove obsolete sites only after reading both.
        foreach (Tile removed in seen.Where(tile => !Map.IsPlot(tile) && !freeSites.Contains(tile)))
        {
            CatalogItem item = Item(structureKinds.GetValueOrDefault(removed, LandId));
            Coins = AddReward(Coins, item.CostGold);
            BonusCurrency = AddReward(BonusCurrency, item.CostVipGold);
            structureKinds.Remove(removed);
            land.Remove(removed);
            building.Remove(removed);
            ranchCollection.Remove(removed);
            upgrades.Remove(removed);
            fieldWorkers.Remove(removed);
            if (crops.Remove(removed, out Crop crop))
            {
                Coins = AddReward(Coins, Item(crop.PlantId).CostGold);
                BonusCurrency = AddReward(BonusCurrency, Item(crop.PlantId).CostVipGold);
            }
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length - 4) return false;
        foreach (Tile site in land)
            if (IsTimedProducer(Item(GetStructureId(site)))) ranchCollection.TryAdd(site, timestamp);
        return crops.Keys.All(land.Contains);
    }

    private bool ReadCatalogState(BinaryReader reader, HashSet<Tile> savedSites, long timestamp)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - 4;
        bool Count(int stride, out int count)
        {
            count = 0;
            if (Remaining() < sizeof(int)) return false;
            count = reader.ReadInt32();
            return count >= 0 && (long)count * stride <= Remaining();
        }

        if (Remaining() < 4) return false;
        SelectedConstructionId = reader.ReadInt32();
        // RestoreWildlife converts old placement selections and sites after the complete map has loaded.
        if (!IsWildlife(SelectedConstructionId) &&
            ManorCatalog.Default.FindItem(SelectedConstructionId) is not { IsStructure: true, IsResidentFood: false }) return false;
        if (!Count(12, out int kinds)) return false;
        for (int i = 0; i < kinds; i++)
        {
            var tile = new Tile(reader.ReadInt32(), reader.ReadInt32());
            int id = reader.ReadInt32();
            if (!savedSites.Contains(tile) || id == LandId || !IsWildlife(id) && ManorCatalog.Default.FindItem(id) is not { IsStructure: true } ||
                !structureKinds.TryAdd(tile, id)) return false;
        }
        if (!Count(8, out int inventory)) return false;
        for (int i = 0; i < inventory; i++)
        {
            int id = reader.ReadInt32();
            int amount = reader.ReadInt32();
            if (amount <= 0 || id is SpinachId or PotatoId || (id == MiningPickId || IsWildlife(id)) && amount != 1 ||
                id is not (3113 or MiningPickId or FishId or BirdsId) && ManorCatalog.Default.FindItem(id) is not { IsPlant: true } ||
                !produce.TryAdd(id, amount)) return false;
        }
        if (!Count(16, out int ranches)) return false;
        for (int i = 0; i < ranches; i++)
        {
            var tile = new Tile(reader.ReadInt32(), reader.ReadInt32());
            long time = reader.ReadInt64();
            if (!ValidTime(time) || time > timestamp || !savedSites.Contains(tile) ||
                ManorCatalog.Default.FindItem(structureKinds.GetValueOrDefault(tile)) is not {} producer || !IsTimedProducer(producer))
                return false;
            if (land.Contains(tile) && !ranchCollection.TryAdd(tile, time)) return false;
        }
        if (Remaining() < 1) return false;
        byte work = reader.ReadByte();
        if (work == 0) return true;
        if (work != 1 || Remaining() < 8 || ActiveQuest is not { Action: "req_work" } || QuestProgress != 0) return false;
        long started = reader.ReadInt64();
        if (!ValidTime(started) || started > timestamp) return false;
        workStarted = started;
        return true;
    }

    private bool ReadSocialAndPlacement(BinaryReader reader, long timestamp, HashSet<Tile> savedSites)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - 4;
        if (Remaining() < 6) return false;
        byte visited = reader.ReadByte();
        byte gift = reader.ReadByte();
        if (visited > 1 || gift > 1) return false;
        HasVisitedNpcManor = visited == 1;
        if (gift == 1)
        {
            if (Remaining() < 12) return false;
            long time = reader.ReadInt64();
            if (!ValidTime(time) || time > timestamp) return false;
            lastGift = time;
        }
        int count = reader.ReadInt32();
        if (count < 0 || count * 8L > Remaining()) return false;
        for (int i = 0; i < count; i++)
        {
            var site = new Tile(reader.ReadInt32(), reader.ReadInt32());
            if (!savedSites.Contains(site)) return false;
            if (Map.Contains(site) && !Map.IsPlot(site) && !freeSites.Add(site)) return false;
        }
        return true;
    }

    private bool ReadUpgradesAndGifts(BinaryReader reader, HashSet<Tile> sites)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - 4;
        if (Remaining() < 8) return false;
        int count = reader.ReadInt32();
        if (count < 0 || count * 12L + 4 > Remaining()) return false;
        for (int i = 0; i < count; i++)
        {
            var site = new Tile(reader.ReadInt32(), reader.ReadInt32());
            int grade = reader.ReadInt32();
            if (!sites.Contains(site) || grade is < 1 or > 2) return false;
            if (land.Contains(site) && !upgrades.TryAdd(site, grade)) return false;
        }
        count = reader.ReadInt32();
        if (count < 0 || count * 8L > Remaining()) return false;
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32(), quantity = reader.ReadInt32();
            if (quantity <= 0 || id != WhiteWhaleId && !IsWaterTowerPrize(id) && !IsBouquet(id) && !caribbeanObjects.Contains(id) &&
                !IsRewardBox(id) && !KiteFestival.Offers.Any(offer => offer.RewardId == id) &&
                !ManorCoupons.Offers.Any(offer => offer.RewardId == id && id != 701) && ManorCatalog.Default.FindItem(id) is not { IsLeleGift: true } ||
                !gifts.TryAdd(id, quantity)) return false;
        }
        return true;
    }

    private static bool ValidTime(long time) =>
        time >= DateTimeOffset.MinValue.ToUnixTimeMilliseconds() && time <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    // FNV-1a detects accidental damage before any state is applied.
    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint hash = 2166136261;
        foreach (byte value in bytes) hash = unchecked((hash ^ value) * 16777619);
        return hash;
    }
}
