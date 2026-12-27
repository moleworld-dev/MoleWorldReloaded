namespace MoleWorld.Simulation;

public enum LandStage { Unopened, Building, Ready }
public enum FarmAction { Sow, Water, Harvest, HarvestAll, Collect, TendLahm }

public sealed partial class FarmGame
{
    public event Action<FarmAction, int>? ActionCompleted;
    public event Action<Tile, int, int, int>? CropHarvested;
    private readonly record struct Crop(int PlantId, CropStage Stage, long PlantedAt);
    private readonly Dictionary<Tile, Crop> crops = [];
    public IReadOnlyCollection<Tile> PlantedTiles => crops.Keys;
    private readonly HashSet<Tile> land = [];
    private readonly Dictionary<Tile, ConstructionJob> building = [];
    private readonly Dictionary<Tile, int> structureKinds = [];
    private readonly Dictionary<int, int> produce = [];
    private readonly Dictionary<Tile, long> ranchCollection = [];
    private readonly Dictionary<Tile, int> upgrades = [];
    private readonly Dictionary<int, int> gifts = [];
    private long? workStarted;
    private long? lastGift;
    private int giftPreviewId;
    private int leleGiftPlacementId;

    // property.dat rows 1001 and 3001, farmquest.dat rows 1 to 3.
    public const int LandId = 1001;
    public const int FirstBridgeId = 15001;
    public const int MermaidId = 14506;
    public static bool IsBouquet(int id) => id is >= 3201 and <= 3225;
    public const int SpinachId = 3001;
    public const int PotatoId = 3003;
    public const int LandCost = 10;
    public const int GrowthSeconds = 10;
    public const int CoinsPerHarvest = 1;
    public int Coins { get; private set; } = 300;
    public int Seeds { get; private set; }
    public int Harvested { get; private set; }
    public int Spinach { get; private set; }
    public int Potatoes { get; private set; }
    public int SelectedPlantId { get; private set; } = SpinachId;
    public int SelectedConstructionId { get; private set; } = LandId;
    public int TotalFish { get; private set; }
    public bool FishingPending { get; private set; }
    public int TotalFruit { get; private set; }
    public bool CutFruitPending { get; private set; }
    public int TotalBugs { get; private set; }
    public int TotalMining { get; private set; }
    public bool BugsPending { get; private set; }
    public bool MiningPending { get; private set; }
    private int experience;
    public int Experience
    {
        get => experience;
        private set
        {
            int before = Level;
            experience = value;
            int after = Level;
            for (int level = before + 1; level <= after; level++)
                BonusCurrency = AddReward(BonusCurrency, LevelShellReward(level));
            if (before < 4 && after == 4) Coins = AddReward(Coins, 200);
            if (after > before && ActiveQuest is {} quest && before < quest.TakeLevel && after >= quest.TakeLevel)
            {
                CheckObjectQuest();
                CheckUniqueUpgradeQuest();
            }
        }
    }

    public static int LevelShellReward(int level) => level switch
    {
        < 2 => 0, <= 5 => 1, <= 20 => 2, <= 40 => 3, _ => 4
    };

    // 250_1.dat has identical exp_add and gold_add per tier. The client multiplies in float32.
    private int MemberYield(int amount)
    {
        ReadOnlySpan<float> rates = [1f, 1.03f, 1.05f, 1.08f, 1.12f, 1.15f, 1.18f];
        return int.CreateSaturating(amount * rates[Math.Min(Level / 5, rates.Length - 1)]);
    }
    public int BonusCurrency { get; private set; }
    public int ActiveQuestId { get; private set; } = 1;
    private bool explicitQuestAcceptance;
    public bool AwaitingQuestAcceptance { get; private set; }
    public bool AwaitingTutorialAcceptance => AwaitingQuestAcceptance;
    public bool CanAcceptQuest => AwaitingQuestAcceptance && ActiveQuest is { IsAutomatic: true } quest && Level >= quest.TakeLevel;
    private bool CanProgressQuest => !AwaitingQuestAcceptance && ActiveQuest is { Supported: true } quest && Level >= quest.TakeLevel;
    public int QuestProgress { get; private set; }
    public CatalogQuest? ActiveQuest => ManorCatalog.Default.FindQuest(ActiveQuestId);
    public int QuestRequired => ActiveQuest is { Supported: true } q ? q.Action is "req_work" or "req_game" ? 1 : q.Quantity : 0;
    public bool CanClaimQuest => CanProgressQuest && QuestProgress >= QuestRequired;
    public bool IsQuestCompleted(int id) => id > 0 && id < ActiveQuestId && ManorCatalog.Default.FindQuest(id) != null;
    public int Level => ManorCatalog.Default.LevelAt(Experience);
    public bool IsWorking => workStarted.HasValue;
    public DateTimeOffset? LastGiftUtc => lastGift is long t ? DateTimeOffset.FromUnixTimeMilliseconds(t) : null;
    public IReadOnlyDictionary<int, int> GiftInventory => gifts;
    public bool HasVisitedNpcManor { get; private set; }
    public int RecruitedResidentCount { get; private set; }
    private int initialHousedResidents;
    public int HousedResidentCount => land.Where(t => IsResidence(GetStructureId(t)) && GetStructureId(t) != 60004).Sum(t => 1 + GetUpgradeLevel(t)) +
        StoredHouseResidents;
    public int ResidentCount => 3 - initialHousedResidents + RecruitedResidentCount + HousedResidentCount;
    public int AvailableResidentCount => Math.Max(0, ResidentCount - candyDrops.Count - candyEffects.Count - candyForms.Count -
        residentFoodWorkers.Count - DailyWorkingResidents - EventWorkers - MainQuestWorkingResidents -
        building.Keys.Where(t => !UsesResidentPlacement(GetStructureId(t))).Sum(t => Item(GetStructureId(t)).Field("need_farmer_to_build")) -
        residenceWorkers.Values.Count(work => work.Route.Count != 0) -
        plowWorkers.Values.Count(work => work.Route.Count != 0 && PlowClockMilliseconds < work.EndsAt) -
        finishingPlows.Count(work => PlowClockMilliseconds < work.EndsAt) -
        crops.Where(p => (!fieldWorkers.TryGetValue(p.Key,out var job) || job.Route.Count>0) &&
                StageAt(p.Key, lastTime) is CropStage.Planted or CropStage.Watered)
            .Sum(p => Item(p.Value.PlantId).Field("need_farmer_to_build")));
    public bool AtRecruitmentLimit => ResidentCount - HousedResidentCount >= 110;
    public bool CanRecruitResident => !AtRecruitmentLimit && BonusCurrency >= Item(19001).CostVipGold;
    public bool RecruitResident()
    {
        if (!CanRecruitResident || !Pay(Item(19001))) return false;
        RecruitedResidentCount++;
        Revision++;
        Status = "新居民已来到庄园";
        return true;
    }
    private static CatalogItem Item(int id) => ManorCatalog.Default.FindItem(id) ?? throw new InvalidDataException($"Unknown item {id}.");

    private bool Eligible(CatalogItem item)
    {
        if (item.Type == 5 && item.ShopType == 0 && item.FirstOrderQuest == 0 ||
            item.OfflineLevel > Level || !item.HasPrice ||
            item is not { Type: 3, ShopType: 5 } && item.Fields.ContainsKey("invalid") ||
            item.FirstOrderQuest > ActiveQuestId) return false;
        int requires = item.Field("req_id");
        return requires == 0 || OwnedCount(requires) > 0;
    }

    public bool CanSelectPlant(int id) => ManorCatalog.Default.FindItem(id) is { IsPlant: true } item && Eligible(item);
    public bool CanSelectConstruction(int id) => !PendingYaliGift.HasValue && ManorCatalog.Default.FindItem(id) is { IsStructure: true } item &&
        !item.IsResidentFood && !IsManorPet(item) && !IsWildlife(id) && (id != WaterTowerId || !waterTowerPurchase.HasValue) &&
        (Eligible(item) || gifts.ContainsKey(id)) && !ReachedHouseLimit(item);

    public bool SelectConstruction(int id)
    {
        if (!CanSelectConstruction(id)) return false;
        if (placingSeabed) CancelSeabedPlacement();
        CancelAlicePlacement();
        SuspendCaribbeanPlacement();
        SuspendDivinePlacement();
        CancelWaterTowerPlacement();
        CancelGreenRicePlacement();
        CancelLahmPlacement();
        CancelSpringPlacement();
        leleGiftPlacementId = 0;
        if (id != SelectedConstructionId) { SelectedConstructionId = id; Revision++; }
        return true;
    }

    public bool SelectPlant(int id)
    {
        if (!CanSelectPlant(id)) return false;
        if (SelectedPlantId != id)
        {
            SelectedPlantId = id;
            Revision++;
        }
        return true;
    }

    public int InventoryCount(int id) => id switch
    {
        SpinachId => Spinach,
        PotatoId => Potatoes,
        // ObjectManager.addUnvisbleObject: flags share the produce section of old saves, not its inventory.
        FishId or BirdsId or MiningPickId => gifts.GetValueOrDefault(id),
        _ => produce.GetValueOrDefault(id) + gifts.GetValueOrDefault(id)
    };
    private static int GrowTime(int id) => Item(id).BuildSeconds;

    public int GetStructureId(Tile tile) => land.Contains(tile) || building.ContainsKey(tile) ? structureKinds.GetValueOrDefault(tile, LandId) : 0;
    public int OwnedCount(int id) => id switch
    {
        >= 1201 and <= 1208 => CandyCount(id),
        FishId or BirdsId or MiningPickId => produce.GetValueOrDefault(id),
        ClearSnowfieldId => SnowfieldOpen ? 1 : 0,
        ExpandSouthId => SouthExpanded ? 1 : 0,
        _ when IsManorPet(ManorCatalog.Default.FindItem(id)) => activePets.Count(p=>p.Id==id)+storedPets.GetValueOrDefault(id),
        _ => land.Count(tile => GetStructureId(tile) == id)
    };
    public int GetUpgradeLevel(Tile tile) => upgrades.GetValueOrDefault(ResolveSite(tile));

    public bool NeedsBuilder(CatalogItem item) =>
        item.Field("need_farmer_to_build") is > 0 and var count && count > AvailableResidentCount;

    public bool AtSeedBedLimit => SeedBedCount() >= ResidentCount;
    private int SeedBedCount() => land.Concat(building.Keys).Count(t => GetStructureId(t) is 1001 or 2001 or 1010);
    private int ConstructionCount(int id) => OwnedCount(id) + StoredCount(id) +
        building.Keys.Count(site => GetStructureId(site) == id);

    public bool AtConstructionLimit(CatalogItem item)
    {
        int limit = item.Field("limit_count");
        return item.Id == WaterTowerId && waterTowerPurchase.HasValue ||
            limit > 0 && ConstructionCount(item.Id) >= limit;
    }

    public bool UpgradeStructure(Tile tile, DateTimeOffset now)
    {
        Observe(now);
        tile = ResolveSite(tile);
        var offer = GetBuildingUpgradeOffer(tile);
        if (offer.Lock != BuildingUpgradeLock.None) return false;
        CatalogItem item = Item(GetStructureId(tile));
        if (offer.UsesShells) BonusCurrency -= offer.Price;
        else Coins -= offer.Price;
        upgrades[tile] = offer.Grade + 1;
        RecordQuestAction("req_update", item.Id);
        CheckUniqueUpgradeQuest();
        Status = FormatMessage($"{item.Name}已升级");
        Revision++;
        if (item.Type == 5 && item.Id != 60004) HouseResidentAdded?.Invoke(tile, 1);
        return true;
    }

    public LandStage GetLand(Tile tile) =>
        building.ContainsKey(tile) ? LandStage.Building : land.Contains(tile) ? LandStage.Ready : LandStage.Unopened;

    public int GetPlantId(Tile tile) => crops.TryGetValue(tile, out Crop crop) ? crop.PlantId : 0;

    public CropStage GetPlot(Tile tile, DateTimeOffset now) =>
        StageAt(tile, Math.Max(lastTime, now.ToUnixTimeMilliseconds()));

    private CropStage StageAt(Tile tile, long time)
    {
        if (!crops.TryGetValue(tile, out Crop crop)) return CropStage.Empty;
        fieldWorkers.TryGetValue(tile, out var work);
        if (work?.PhaseBeforeQuick is int phase && time < work.EndsAt)
            return phase < 0 ? CropStage.Planted : CropStage.Watered;
        long start = work?.GrowsAt ?? crop.PlantedAt;
        if (time < start) return CropStage.Planted;
        long age = time - start;
        int growing = GrowTime(crop.PlantId);
        int wilt = Item(crop.PlantId).WiltSeconds;
        // Farm.cropWitherHandler and the map-load path keep all three bed types mature at membership tier four.
        if (wilt > 0 && age >= (growing + (long)wilt) * 1000L && Level / 5 < 4) return CropStage.Withered;
        if (age >= growing * 1000L) return CropStage.Mature;
        return work != null && work.OrderedAt != work.GrowsAt ? CropStage.Watered : crop.Stage;
    }

    public int SecondsUntilMature(Tile tile, DateTimeOffset now)
    {
        if (!crops.TryGetValue(tile, out Crop crop)) return 0;
        long time=Math.Max(lastTime,now.ToUnixTimeMilliseconds()), start=FieldGrowthStart(tile,crop);
        long elapsed = time>start ? time-start : 0;
        return (int)((Math.Max(0, GrowTime(crop.PlantId) * 1000L - elapsed) + 999) / 1000);
    }

    // CropInfoView.updateFarmProgress: (0xc2480) truncates the display clock, floors
    // progress independently, and rounds the charge up even during the last second.
    public (int Percent, int Seconds, int Shells) GetCropProgress(Tile tile, DateTimeOffset now)
    {
        if (!crops.TryGetValue(tile, out var crop)) return default;
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        long duration = GrowTime(crop.PlantId) * 1000L;
        long elapsed = Math.Clamp(time - FieldGrowthStart(tile, crop), 0, duration);
        int percent = duration == 0 ? 100 : (int)MathF.Floor((float)(elapsed * 100.0 / duration));
        CropAccelerationPrice(tile, time, batch: false, out int cost);
        return (percent, (int)((duration - elapsed) / 1000), cost);
    }

    private void Interact(Tile plot, int targetItem, bool batch = false, Tile? workerFrom = null, bool defaultFieldWorker = true)
    {
        switch (GetLand(plot))
        {
            case LandStage.Building:
                Status = FormatMessage($"{Item(GetStructureId(plot)).Name}正在建造");
                return;
        }
        int structureId = GetStructureId(plot);
        if (IsTimedProducer(Item(structureId))) { CollectProduction(plot); return; }
        if (structureId is not (LandId or 2001 or NurseryId))
        {
            Status = Item(structureId).Name;
            return;
        }
        (FarmAction Type, int Item)? completed = null;
        switch (StageAt(plot, lastTime))
        {
            case CropStage.Empty:
                var selected = Item(targetItem);
                if (lastFieldKey == int.MaxValue) return;
                if (selected.Field("need_farmer_to_build") > AvailableResidentCount)
                {
                    Status = "空闲居民不足，暂时无法播种";
                    return;
                }
                if (structureId != (selected.Type == 30 ? NurseryId : selected.Field("plant_cond") == 2 ? 2001 : LandId))
                {
                    Status = selected.Type == 30 ? "果树需要苗圃" : selected.Field("plant_cond") == 2 ? "该植物需要花圃" : "该作物需要土地";
                    return;
                }
                if (!Pay(selected)) return;
                if (selected.Id == SpinachId && Seeds > 0) Seeds--;
                crops.Add(plot, new(selected.Id, CropStage.Planted, lastTime));
                RegisterFieldWorker(plot,selected.Id,workerFrom,defaultFieldWorker);
                RecordQuestAction("req_plant", selected.Id);
                Status = FormatMessage($"已种下{selected.Name}，{selected.BuildSeconds} 秒后可收获");
                completed = (FarmAction.Sow, selected.Id);
                break;
            case CropStage.Planted:
                if (fieldWorkers.TryGetValue(plot,out var work) && (work.QuickRipening || lastTime < work.GrowsAt)) return;
                crops[plot] = crops[plot] with { Stage = CropStage.Watered };
                Status = "已浇水，作物正在生长";
                completed = (FarmAction.Water, GetPlantId(plot));
                break;
            case CropStage.Watered:
                Status = "作物正在生长";
                return;
            case CropStage.Mature:
                crops.Remove(plot, out Crop harvested);
                fieldWorkers.Remove(plot);
                Harvested = AddReward(Harvested, 1);
                var product = Item(harvested.PlantId);
                // The mature-crop handlers report the harvest before paying its XP.
                RecordQuestAction("req_harvest", product.Id);
                RecordDailyAction("harvest", product.Id);
                var (produceId, experience) = product.Type == 26 ? FlowerYield(plot, product) : (product.Id, product.RewardExperience);
                int gold = product.Type == 26 ? 0 : product.RewardGold;
                if ((product.Type == 30 && AffectedCrop(plot, 29)) || (product.Type == 3 && AffectedCrop(plot, 1)))
                {
                    experience = experience * 5 / 4;
                    gold = gold * 5 / 4;
                }
                // Range and nighttime flower bonuses are rounded before cards, then membership.
                experience = MemberYield(BoostedExperience(experience));
                if (product.Type != 26) gold = BoostedGold(gold);
                if (product.Id == SpinachId) Spinach = AddReward(Spinach, 1);
                else if (product.Id == PotatoId) Potatoes = AddReward(Potatoes, 1);
                else produce[produceId] = AddReward(produce.GetValueOrDefault(produceId), product.Type == 30 ? 3 : 1);
                // FruitFarm grants XP first and re-reads membership before paying for the fruit.
                int previousExperience = Experience;
                if (product.Type == 30) Experience = AddReward(Experience, experience);
                gold = MemberYield(gold);
                Coins = AddReward(Coins, gold);
                if (product.Type != 30) Experience = AddReward(Experience, experience);
                CountAchievement(512, product.Id);
                if (product.Type == 26)
                {
                    int earned = Experience - previousExperience;
                    Status = FormatMessage($"收获{Item(produceId).Name}一枝，获得 {earned} 经验");
                    FlowerHarvested?.Invoke(plot, produceId, earned);
                }
                else
                {
                    Status = FormatMessage($"收获{Item(produceId).Name}{(product.Type == 30 ? " ×3" : "")}，获得 {gold} 摩尔豆和 {experience} 经验");
                    CropHarvested?.Invoke(plot, produceId, gold, experience);
                }
                AwardHarvestCoupons(plot, product);
                completed = (FarmAction.Harvest, product.Id);
                break;
            case CropStage.Withered:
                crops.Remove(plot);
                fieldWorkers.Remove(plot);
                Status = "已清理枯萎的作物，可以重新播种";
                break;
        }
        Revision++;
        if (!batch && completed is {} action) ActionCompleted?.Invoke(action.Type, action.Item);
    }

    private bool StartConstruction(Tile plot, CatalogItem structure, bool flipped, bool fromStore)
    {
        if (structure.IsResidentFood) return false;
        if (IsSeedBed(structure.Id) && lastPlowKey == int.MaxValue || UsesBuildingWorker(structure.Id) && lastResidenceKey == int.MaxValue) return false;
        if (Map.Footprint(plot, structure, flipped).Any(CandyBlocks)) return false;
        if (ReachedHouseLimit(structure))
        {
            Status = HouseLimitMessage;
            return false;
        }
        if (NeedsBuilder(structure))
        {
            Status = "空闲居民不足，等待居民归来后再建造";
            return false;
        }
        if (IsSeedBed(structure.Id) && AtSeedBedLimit)
        {
            Status = "每块地都需要一个摩尔来照看";
            return false;
        }
        if (AtConstructionLimit(structure))
        {
            Status = "已达到建造数量上限";
            return false;
        }
        bool instantLivestock = IsInstantLivestock(structure);
        // A paid store order and a gift can refer to exactly the same object.
        int quantity = fromStore ? 0 : gifts.GetValueOrDefault(structure.Id);
        bool gifted = quantity > 0;
        if (gifted)
        {
            if (quantity == 1) gifts.Remove(structure.Id);
            else gifts[structure.Id] = quantity - 1;
        }
        else
        {
            if (!CanPay(structure)) return false;
            if (!instantLivestock) Charge(structure);
        }
        if (!Map.IsPlot(plot)) freeSites.Add(plot);
        if (structure.Id != LandId) structureKinds.Add(plot, structure.Id);
        bool withGym = structure.BuildSeconds > 0 && !IsSeedBed(structure.Id) && OwnedCount(GymId) > 0;
        building.Add(plot, new(lastTime, withGym));
        if (flipped) flippedSites.Add(plot);
        Occupy(plot, structure.Id);
        if (IsSeedBed(structure.Id))
        {
            RegisterPlow(plot,structure.Id);
            Revision++;
            Status = FormatMessage($"正在开垦{structure.Name}");
            if (!gifted) SeedBedPurchased?.Invoke(plot,structure.Id);
            return true;
        }
        Status = FormatMessage($"正在建造{structure.Name}");
        if (IsCrossing(structure.Id))
        {
            building[plot].Crossing = new(CrossingAppearance.Preview, lastTime + 1000);
            if (structure.Id != HighlandStepsId) RecordQuestAction("req_building", structure.Id);
            Revision++;
            if (!gifted) BuildingPurchased?.Invoke(plot, structure.Id);
            return true;
        }
        RecordQuestAction("req_building", structure.Id);
        RecordDailyAction("build", structure.Id);
        if (instantLivestock)
        {
            // The original animal's immediate Object initializer reports acquisition before payment and XP.
            CompleteBuilding(plot, lastTime, chargeInstantPurchase: !gifted);
            return true;
        }
        if (UsesBuildingWorker(structure.Id))
        {
            RegisterResidence(plot, structure.Id);
            Revision++;
            if (!gifted)
            {
                BuildingPurchased?.Invoke(plot, structure.Id);
                if (structure.Type == 5) ResidencePurchased?.Invoke(plot, structure.Id);
            }
            return true;
        }
        if (!gifted && PlacesWithoutWorker(structure)) BuildingPurchased?.Invoke(plot, structure.Id);
        if (RestartsOutputOnPlacement(structure))
        {
            bool fromLeleGift = leleGiftPlacementId == structure.Id;
            if (fromLeleGift) leleGiftPlacementId = 0;
            CompleteBuilding(plot, lastTime, fromStockReward: gifted && !fromLeleGift);
            return true;
        }
        CompleteConstruction();
        Revision++;
        return true;
    }

    private void CompleteConstruction()
    {
        if (building.Count == 0) return;
        List<(Tile Site, long Deadline)>? finished = null;
        foreach (var (tile, construction) in building)
        {
            if (UsesResidentPlacement(GetStructureId(tile))) continue;
            long deadline = construction.Deadline(Item(GetStructureId(tile)));
            bool ready = construction.Crossing != null ? CrossingDue(construction,Item(GetStructureId(tile))) : lastTime >= deadline;
            if (ready) (finished ??= []).Add((tile, deadline));
        }
        if (finished is null) return;
        foreach (var (site, deadline) in finished) CompleteBuilding(site, deadline);
    }

    private void CompleteBuilding(Tile tile, long completedAt, bool restoringResidence = false, bool chargeInstantPurchase = false,
        bool fromStockReward = false)
    {
        var completed = Item(GetStructureId(tile));
        var job = building[tile];
        building.Remove(tile);
        bool hadBuilder = residenceWorkers.Remove(tile);
        land.Add(tile);
        if (IsCrossing(completed.Id)) Occupy(tile, completed.Id);
        bool showsRewards = hadBuilder || IsCrossing(completed.Id);
        // Instant decorations finish in the placement initializer, before Porter pays their XP.
        bool instantPlacement = !showsRewards && completed.BuildSeconds == 0;
        if (instantPlacement) RecordQuestAction("req_own", completed.Id);
        if (chargeInstantPurchase)
        {
            Charge(completed);
            BuildingPurchased?.Invoke(tile, completed.Id);
        }
        int previousCoins = Coins;
        if (showsRewards && completed.RewardGold > 0) Coins = AddReward(Coins, MemberYield(BoostedGold(completed.RewardGold)));
        int earnedCoins = Coins - previousCoins;
        int previousXp = Experience;
        Experience = AddReward(Experience, MemberYield(BoostedExperience(completed.RewardExperience)));
        int earnedXp = Experience - previousXp;
        if (IsTimedProducer(completed)) ranchCollection[tile] = InitialProductionTime(completed, hadBuilder ? lastTime : completedAt, fromStockReward);
        if (completed.Id == PrincessVillaId) princessCooldown ??= completedAt;
        if (completed.Id == WaterTowerId) { waterTowerPurchase ??= job.StartedAtMs; waterTowerSite = tile; }
        if (completed.Id == FlowerStudioId)
        {
            // The native finish callback sets both starter stacks to three. Keep any larger earned stack.
            produce[3106] = Math.Max(3, produce.GetValueOrDefault(3106));
            gifts[3206] = Math.Max(3, gifts.GetValueOrDefault(3206));
        }
        if (completed.Id == HighlandStepsId)
        {
            RecordQuestAction("req_building", completed.Id);
            RecordDailyAction("build", completed.Id);
        }
        if (!instantPlacement) RecordQuestAction("req_own", completed.Id);
        Status = FormatMessage($"{completed.Name}已建成");
        Revision++;
        if (showsRewards || PlacesWithoutWorker(completed)) BuildingCompleted?.Invoke(tile, completed.Id, earnedXp, earnedCoins);
        if (hadBuilder && completed.Type == 5)
        {
            ResidenceCompleted?.Invoke(tile, completed.Id, earnedXp);
            if (!restoringResidence && completed.Id != 60004) HouseResidentAdded?.Invoke(tile, 1);
        }
    }

    private bool Pay(CatalogItem item)
    {
        if (!CanPay(item)) return false;
        Charge(item);
        return true;
    }

    private bool CanPay(CatalogItem item)
    {
        if (Eligible(item) && Coins >= item.CostGold && BonusCurrency >= item.CostVipGold) return true;
        Status = FormatMessage($"购买{item.Name}所需的等级、前置条件或货币不足");
        return false;
    }

    private void Charge(CatalogItem item)
    {
        Coins -= item.CostGold;
        BonusCurrency -= item.CostVipGold;
    }

    private void RecordQuestAction(string action, int itemId, bool countMainQuest = true)
    {
        RecordEventAction(action, itemId);
        if (countMainQuest && CanProgressQuest && ActiveQuest is { } quest && quest.Action == action &&
            quest.Objects.Contains(itemId) && QuestProgress < QuestRequired) QuestProgress++;
    }

    public bool AcceptTutorialQuest() => AcceptQuest();

    public bool AcceptTutorialQuest(DateTimeOffset now) => AcceptQuest(now);

    public bool AcceptQuest() => AcceptQuest(DateTimeOffset.FromUnixTimeMilliseconds(lastTime));

    public bool AcceptQuest(DateTimeOffset now)
    {
        if (!CanAcceptQuest || ActiveQuest is not { } quest) return false;
        if (quest.Action == "req_work") return DispatchResidents(now);
        Observe(now);
        AwaitingQuestAcceptance = false;
        // Quest.accept counts unfinished non-unique land in ObjectManager. Record the exact
        // placements so their later arrival or cold-start completion cannot count them twice.
        if (quest.Id == 1)
            foreach (var (site, job) in building)
                if (QuestProgress < quest.Quantity && GetStructureId(site) == LandId)
                {
                    job.CreditedTutorialLand = true;
                    QuestProgress++;
                }
        CheckObjectQuest();
        CheckUniqueUpgradeQuest();
        Revision++;
        return true;
    }

    public bool ClaimQuest()
    {
        if (!CanClaimQuest) return false;
        var quest = ActiveQuest!;
        Experience = AddReward(Experience, quest.Experience);
        BonusCurrency = AddReward(BonusCurrency, quest.BonusCurrency);
        Status = quest.BonusCurrency > 0 ? FormatMessage($"获得 {quest.Experience} 经验和 {quest.BonusCurrency} 个超级贝壳") : FormatMessage($"获得 {quest.Experience} 经验");
        ActiveQuestId++;
        QuestProgress = 0;
        AwaitingQuestAcceptance = explicitQuestAcceptance && ActiveQuest is { IsAutomatic: true };
        CheckObjectQuest();
        CheckUniqueUpgradeQuest();
        Revision++;
        return true;
    }

    private void CheckObjectQuest()
    {
        if (!CanProgressQuest || ActiveQuest is not { Action: "req_building" or "req_own", Id: not 5 } quest || QuestProgress >= quest.Quantity) return;
        int count = 0;
        foreach (int id in quest.Objects)
        {
            var item = ManorCatalog.Default.FindItem(id);
            bool unique = item?.Field("limit_count") == 1;
            if (quest.Action == "req_building")
            {
                // Quest.accept counts unfinished placements, plus finished ones for single-copy properties.
                if (!IsSeedBed(id)) count += building.Keys.Count(tile => GetStructureId(tile) == id);
                if (unique) count += OwnedCount(id);
            }
            else if (unique || item?.Type is 16 or 20 || id == ClearSnowfieldId)
            {
                count += OwnedCount(id);
            }
            if (count >= quest.Quantity) break;
        }
        // A saved action may refer to a structure that has since finished, moved or been removed.
        QuestProgress = Math.Max(QuestProgress, Math.Min(count, quest.Quantity));
    }

    private void CheckUniqueUpgradeQuest()
    {
        if (!CanProgressQuest || ActiveQuest is not { Action: "req_update", Quantity: >= 2 } quest) return;
        if (upgrades.Any(pair => pair.Value >= quest.Quantity - 1 && Item(GetStructureId(pair.Key)).Type == 6 &&
            quest.Objects[0] == GetStructureId(pair.Key))) QuestProgress = quest.Quantity;
    }

    public bool Accelerate(Tile plot, DateTimeOffset now)
    {
        plot = ResolveSite(plot);
        if (GetConstructionQuote(plot, now) is {} quote) return FinishConstruction(quote, now);
        Observe(now);
        if (!CropAccelerationPrice(plot, lastTime, batch: false, out int cost) || BonusCurrency < cost) return false;
        BonusCurrency -= cost;
        if (GetStructureId(plot) is LandId or 2001) CountAchievement(128, GetStructureId(plot) == 2001 ? 2 : 1);
        RipenCrop(plot);
        return true;
    }

    private bool CropAccelerationPrice(Tile plot, long time, bool batch, out int cost)
    {
        cost = 0;
        if (fieldWorkers.TryGetValue(plot, out var work) && work.QuickRipening) return false;
        if (StageAt(plot, time) is not (CropStage.Planted or CropStage.Watered)) return false;
        Crop crop = crops[plot];
        CatalogItem item = Item(crop.PlantId);
        long elapsed = Math.Max(0, time - FieldGrowthStart(plot, crop));
        int reduction = item.Field("accelerate_seconds_per_super_potato");
        if (reduction <= 0) return false;
        long remaining = item.BuildSeconds * 1000L - elapsed;
        cost = batch ? (int)MathF.Ceiling((item.BuildSeconds - (float)(elapsed / 1000.0)) / reduction) :
            (int)((remaining + reduction * 1000L - 1) / (reduction * 1000L));
        return cost > 0;
    }

    private void RipenCrop(Tile plot, long delayMs = 0)
    {
        CatalogItem item = Item(GetPlantId(plot));
        // Farm.quickCrop (0x4a894) backdates the crop now. onQuickCrop: (0x48f18)
        // shows the mature frame and releases the resident half a second later.
        int phase = GetCropPhase(plot, DateTimeOffset.FromUnixTimeMilliseconds(lastTime));
        long adjusted = lastTime - (item.BuildSeconds + 1L) * 1000;
        long ready = lastTime + delayMs + 500;
        crops[plot] = crops[plot] with { PlantedAt = adjusted, Stage = CropStage.Watered };
        var work = fieldWorkers.GetValueOrDefault(plot) ?? UnassignedField(item.Id, lastTime);
        fieldWorkers[plot] = work with { GrowsAt = adjusted, EndsAt = ready, PhaseBeforeQuick = phase };
        nextFieldTransition = Math.Min(nextFieldTransition, ready);
        Status = FormatMessage($"{item.Name}已成熟");
        Revision++;
    }

    public bool BuyCoinPack(int id)
    {
        if (ManorCatalog.Default.FindItem(id) is not { Type: 25, ShopType: 3, CostVipGold: > 0, RewardGold: > 0 } item ||
            !Pay(item)) return false;
        Coins = AddReward(Coins, item.RewardGold);
        Status = FormatMessage($"兑换了 {item.RewardGold} 摩尔豆");
        Revision++;
        return true;
    }

    public bool DispatchResidents(DateTimeOffset now)
    {
        Observe(now);
        if (IsWorking || CanClaimQuest || ActiveQuest is not { Action: "req_work", Objects.Count: 1 } job ||
            Level < job.TakeLevel || AvailableResidentCount < job.Objects[0]) return false;
        workStarted = lastTime;
        AwaitingQuestAcceptance = false;
        Status = FormatMessage($"已派遣 {job.Objects[0]} 名居民");
        Revision++;
        NotifyMainQuestWorkers(-job.Objects[0]);
        return true;
    }

    public int WorkRemaining(DateTimeOffset now) => workStarted is long start && ActiveQuest is { } job
        ? (int)Math.Max(0, (job.Quantity * 1000L - (Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - start) + 999) / 1000) : 0;

    public bool BeginFishing()
    {
        if (FishingPending) return false;
        FishingPending = true;
        Revision++;
        return true;
    }

    public bool CompleteFishing(int catchCount, int rewardXp)
    {
        if (!FishingPending || catchCount < 0 || rewardXp < 0) return false;
        FishingPending = false;
        TotalFish = AddReward(TotalFish, catchCount);
        Experience = AddReward(Experience, rewardXp);
        Revision++;
        return true;
    }

    public bool BeginCutFruit()
    {
        if (Level < 3 || CutFruitPending) return false;
        CutFruitPending = true;
        Revision++;
        return true;
    }

    public bool CompleteCutFruit(int hitCount, int rewardXp, int rewardCoins) => CompleteCutFruit(hitCount, rewardXp, rewardCoins, 0);

    public bool CompleteCutFruit(int hitCount, int rewardXp, int rewardCoins, int clearedStage) =>
        CompleteCutFruit(hitCount, rewardXp, rewardCoins, clearedStage, true);

    public bool CompleteCutFruit(int hitCount, int rewardXp, int rewardCoins, int clearedStage, bool completedRound)
    {
        if (!CutFruitPending || hitCount < 0 || rewardXp < 0 || rewardCoins < 0 || clearedStage is < 0 or > 5) return false;
        CutFruitPending = false;
        TotalFruit = AddReward(TotalFruit, hitCount);
        Experience = AddReward(Experience, rewardXp);
        Coins = AddReward(Coins, rewardCoins);
        RecordClearedStage(1, clearedStage);
        if (completedRound) CountAchievement(1024, 1);
        Revision++;
        return true;
    }

    public bool BeginBugs()
    {
        if (Level < 4 || BugsPending) return false;
        BugsPending = true;
        Revision++;
        return true;
    }

    public bool BeginMining()
    {
        if (Level < 11 || MiningPending) return false;
        MiningPending = true;
        Revision++;
        return true;
    }

    public bool CompleteBugs(int hitCount, int rewardXp, int rewardCoins, int clearedStage) =>
        CompleteBugs(hitCount, rewardXp, rewardCoins, clearedStage, true);

    public bool CompleteBugs(int hitCount, int rewardXp, int rewardCoins, int clearedStage, bool completedRound) =>
        CompleteWorkshop(2, hitCount, rewardXp, rewardCoins, clearedStage, completedRound);

    public bool CompleteMining(int hitCount, int rewardXp, int rewardCoins, int clearedStage) =>
        CompleteMining(hitCount, rewardXp, rewardCoins, clearedStage, true);

    public bool CompleteMining(int hitCount, int rewardXp, int rewardCoins, int clearedStage, bool completedRound) =>
        CompleteWorkshop(3, hitCount, rewardXp, rewardCoins, clearedStage, completedRound);

    private bool CompleteWorkshop(int gameId, int count, int xp, int coins, int clearedStage, bool completedRound)
    {
        if (!(gameId == 2 ? BugsPending : MiningPending) || count < 0 || xp < 0 || coins < 0 || clearedStage is < 0 or > 5)
            return false;
        if (gameId == 2) { BugsPending = false; TotalBugs = AddReward(TotalBugs, count); }
        else { MiningPending = false; TotalMining = AddReward(TotalMining, count); }
        Experience = AddReward(Experience, xp);
        Coins = AddReward(Coins, coins);
        RecordClearedStage(gameId, clearedStage);
        if (completedRound) CountAchievement(1024, gameId);
        Revision++;
        return true;
    }

    private void RecordClearedStage(int gameId, int stage)
    {
        if (stage > 0) RecordEventAction("req_game", gameId, stage);
        if (stage > 0) RecordDailyAction("game", gameId, stage);
        if (stage > 0 && CanProgressQuest && ActiveQuest is { Action: "req_game" } q && q.Objects[0] == gameId &&
            q.Quantity == stage) QuestProgress = 1;
    }

    private static long ManorDay(long timestamp) => (long)Math.Floor((timestamp + 28_800_000L) / 86_400_000d);
    private bool CanTakeDailyGift(DateTimeOffset now) => !CanClaimTutorialLeleGift && (!lastGift.HasValue ||
        Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - lastGift.Value >= Item(24001).Field("use_cool_down") * 1000L) &&
        EligibleGiftCount() > 0;

    private int EligibleGiftCount()
    {
        var pool = ManorCatalog.Default.GiftPool;
        int level = Level, count = 0;
        while (count < pool.Count && pool[count].Level < level) count++;
        return count;
    }

    public bool CanClaimTutorialLeleGift => CanProgressQuest && ActiveQuestId == 9 && !CanClaimQuest;

    public bool ClaimTutorialLeleGift(DateTimeOffset now)
    {
        Observe(now);
        if (!CanClaimTutorialLeleGift || !ReportClientAction("lele_gift")) return false;
        lastGift = lastTime;
        giftPreviewId = 0;
        BonusCurrency = AddReward(BonusCurrency, 1);
        Status = "摩乐乐送了你 1 个超级贝壳";
        Revision++;
        return true;
    }

    public bool CanClaimLeleGift(DateTimeOffset now) => CanTakeDailyGift(now);

    public int? PreviewLeleDailyGift(DateTimeOffset now)
    {
        Observe(now);
        if (!CanTakeDailyGift(now)) return null;
        if (giftPreviewId != 0 && Item(giftPreviewId).Level < Level) return giftPreviewId;
        giftPreviewId = ManorCatalog.Default.GiftPool[Random.Shared.Next(EligibleGiftCount())].Id;
        Revision++;
        return giftPreviewId;
    }

    public bool ClaimLeleGift(DateTimeOffset now) => PreviewLeleDailyGift(now) is int id && ClaimLeleDailyGift(id,now);

    public bool ClaimLeleDailyGift(int id, DateTimeOffset now)
    {
        Observe(now);
        if (!CanTakeDailyGift(now) || id <= 0 || id != giftPreviewId ||
            Item(id).Level >= Level) return false;
        lastGift = lastTime;
        giftPreviewId = 0;
        EarnSeaSouls();
        EarnSpringSpirit(friendGift: true);
        EarnAliceDie();
        CatalogItem item = Item(id);
        gifts[item.Id] = AddReward(gifts.GetValueOrDefault(item.Id), 1);
        SelectedConstructionId = item.Id;
        leleGiftPlacementId = IsSpacialProducer(item) ? item.Id : 0;
        Status = FormatMessage($"摩乐乐送了你一件{item.Name}，可以放在庄园里");
        Revision++;
        return true;
    }

    public bool VisitGoldenIsland()
    {
        if (!ReportClientAction("island_visit")) return false;
        Revision++;
        return true;
    }

    // The archived summer and winter layouts both belong to Silt.
    public bool VisitNpcManor()
    {
        bool completedQuest = ReportClientAction("silt_visit");
        if (HasVisitedNpcManor && !completedQuest) return false;
        HasVisitedNpcManor = true;
        Revision++;
        return true;
    }

    // WrapperManager.hasVisitedNPC exists only while returning from the ranking page.
    private bool openedTutorialFriendRanking;
    public bool OpenTutorialFriendRanking()
    {
        if (openedTutorialFriendRanking || !CanProgressQuest || ActiveQuest is not { Action: "friend_ranking" } || CanClaimQuest)
            return false;
        openedTutorialFriendRanking = true;
        return true;
    }

    public bool ReturnFromTutorialFriendRanking()
    {
        if (!openedTutorialFriendRanking) return false;
        openedTutorialFriendRanking = false;
        if (!ReportClientAction("friend_ranking")) return false;
        Revision++;
        return true;
    }

    public bool EnterEditMode()
    {
        if (!ReportClientAction("edit_mode")) return false;
        Revision++;
        return true;
    }

    private bool ReportClientAction(string action)
    {
        if (!CanProgressQuest || ActiveQuest is not { } quest || quest.Action != action || CanClaimQuest) return false;
        QuestProgress = 1;
        return true;
    }
}
