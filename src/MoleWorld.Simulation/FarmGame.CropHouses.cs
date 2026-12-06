namespace MoleWorld.Simulation;

public readonly record struct CropHouseStock(int Empty, int Growing, int Mature, int Withered, int CanSow);

public sealed partial class FarmGame
{
    public const int FieldHouseId = 21001, FlowerHouseId = 14529, FruitHouseId = 14530;
    public static bool IsCropHouse(int id) => id is FieldHouseId or FlowerHouseId or FruitHouseId;
    public static string CropHouseSoilName(int house) => house switch
    {
        FieldHouseId => "普通田", FlowerHouseId => "花圃", FruitHouseId => "苗圃", _ => ""
    };
    public static int CropHouseBed(int house) => house switch
    {
        FieldHouseId => LandId, FlowerHouseId => 2001, FruitHouseId => NurseryId, _ => 0
    };
    public static bool IsCropHouseSeed(int house, CatalogItem seed) => SeedFitsBed(CropHouseBed(house), seed);

    private bool AffectedCrop(Tile plot, int effect) => land.Any(site =>
    {
        var building = Item(GetStructureId(site));
        return building.Field("affect_type") == effect &&
            IsInInfluence(plot, Item(GetStructureId(plot)), Influence(site, building, GetUpgradeLevel(site)));
    });

    private IEnumerable<Tile> CropHouseBeds(int house)
    {
        if (!IsCropHouse(house) || OwnedCount(house) == 0) return [];
        int soil = CropHouseBed(house);
        // getObjectZOrder, for equal-size beds on the staggered grid.
        return land.Where(site => GetStructureId(site) == soil).OrderBy(t => 2 * t.Y - (t.X & 1)).ThenBy(t => t.X);
    }

    public CropHouseStock GetCropHouseStock(int house, int seedId, DateTimeOffset now)
    {
        Observe(now);
        int empty = 0, growing = 0, mature = 0, withered = 0;
        foreach (var site in CropHouseBeds(house))
            switch (GetPlot(site, now))
            {
                case CropStage.Empty: empty++; break;
                case CropStage.Mature: mature++; break;
                case CropStage.Withered: withered++; break;
                default: growing++; break;
            }
        int count = 0;
        if (ManorCatalog.Default.FindItem(seedId) is {} seed && IsCropHouseSeed(house, seed) && CanSelectPlant(seedId))
        {
            count = empty;
            if (seed.CostGold > 0) count = Math.Min(count, Coins / seed.CostGold);
            if (seed.CostVipGold > 0) count = Math.Min(count, BonusCurrency / seed.CostVipGold);
            count = Math.Min(count, AvailableResidentCount / Math.Max(1, seed.Field("need_farmer_to_build")));
        }
        return new(empty, growing, mature, withered, count);
    }

    // BuildingView.cropSelected and updatePlantFarm select a subset of empty beds.
    // Reuse the individual interaction to debit the seed and report each quest event once.
    public int PlantAll(int house, int seedId, DateTimeOffset now, int maxCount = int.MaxValue,
        Action<Tile>? onSown = null, Func<Tile,Tile?>? workerFor = null)
    {
        int limit = Math.Min(maxCount, GetCropHouseStock(house, seedId, now).CanSow);
        int count = 0;
        foreach (var site in CropHouseBeds(house).Where(t => StageAt(t, lastTime) == CropStage.Empty).Take(limit))
        {
            Interact(site, seedId, batch: true, workerFrom:workerFor?.Invoke(site), defaultFieldWorker:workerFor==null);
            if (GetPlantId(site) != seedId) continue;
            onSown?.Invoke(site);
            count++;
        }
        if (count == 0) return 0;
        Status = FormatMessage($"已在 {count} 块地种下{Item(seedId).Name}");
        ActionCompleted?.Invoke(FarmAction.Sow, seedId);
        return count;
    }

    public int HarvestAll(int house, DateTimeOffset now, Action<Tile>? beforeHarvest = null)
    {
        Observe(now);
        int count = 0;
        foreach (var site in CropHouseBeds(house).Where(t => StageAt(t, lastTime) == CropStage.Mature))
        {
            beforeHarvest?.Invoke(site);
            Interact(site, GetPlantId(site), batch: true);
            count++;
        }
        if (count > 0)
        {
            Status = FormatMessage($"已收获 {count} 块{CropHouseSoilName(house)}");
            ActionCompleted?.Invoke(FarmAction.HarvestAll, house);
        }
        return count;
    }
}
