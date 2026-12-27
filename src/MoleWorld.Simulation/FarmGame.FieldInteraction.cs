namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int CropRevivalShells = 1;

    public static bool IsSeedBed(int id) => id is LandId or 2001 or NurseryId;

    public static bool SeedFitsBed(int bed, CatalogItem seed) => seed.IsPlant && bed == (seed.Type switch
    {
        30 => NurseryId,
        26 => 2001,
        _ => LandId
    });

    public bool SowField(Tile plot, int plantId, DateTimeOffset now) => SowField(plot,plantId,now,null,true);
    public bool SowField(Tile plot, int plantId, DateTimeOffset now, Tile? workerFrom) =>
        SowField(plot,plantId,now,workerFrom,false);

    private bool SowField(Tile plot, int plantId, DateTimeOffset now, Tile? workerFrom, bool defaultWorker)
    {
        Observe(now);
        if (GetLand(plot) != LandStage.Ready || crops.ContainsKey(plot) ||
            ManorCatalog.Default.FindItem(plantId) is not {} seed || !SeedFitsBed(GetStructureId(plot), seed) ||
            !CanSelectPlant(plantId) || seed.CostGold > Coins || seed.CostVipGold > BonusCurrency ||
            seed.Field("need_farmer_to_build") > AvailableResidentCount) return false;
        SelectPlant(plantId);
        Interact(plot, plantId, workerFrom:workerFrom, defaultFieldWorker:defaultWorker);
        return GetPlantId(plot) == plantId;
    }

    public void TendSownFields(DateTimeOffset now) => Observe(now);

    public bool FinishField(Tile plot, DateTimeOffset now)
    {
        Observe(now);
        if (StageAt(plot, lastTime) is not (CropStage.Mature or CropStage.Withered)) return false;
        Interact(plot, GetPlantId(plot));
        return !crops.ContainsKey(plot);
    }

    public int WitheredCropCount(DateTimeOffset now)
    {
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        int count = 0;
        foreach (Tile plot in crops.Keys)
            if (IsWiltedField(plot, time)) count++;
        return count;
    }

    private bool IsWiltedField(Tile plot, long time) =>
        IsSeedBed(GetStructureId(plot)) && StageAt(plot, time) == CropStage.Withered;

    public int ReviveWiltedCrops(DateTimeOffset now)
    {
        Observe(now);
        if (BonusCurrency < CropRevivalShells) return 0;
        var wilted = crops.Keys.Where(plot => IsWiltedField(plot, lastTime)).ToArray();
        if (wilted.Length == 0) return 0;
        BonusCurrency -= CropRevivalShells;
        foreach (Tile plot in wilted)
        {
            Crop crop = crops[plot];
            // Farm.reviveCrop sets beginTime to now - matureTime, starting a fresh harvest window.
            crops[plot] = crop with { PlantedAt = lastTime - GrowTime(crop.PlantId) * 1000L };
        }
        Revision++;
        return wilted.Length;
    }

    public bool RemoveGrowingCrop(Tile plot, int expectedPlant, DateTimeOffset now)
    {
        Observe(now);
        if (expectedPlant <= 0 || GetPlantId(plot) != expectedPlant || IsFinishingCrop(plot, now) || Item(expectedPlant).Field("destroyable") == 0 ||
            StageAt(plot, lastTime) is not (CropStage.Planted or CropStage.Watered)) return false;
        crops.Remove(plot);
        fieldWorkers.Remove(plot);
        Status = "已移除作物，可以重新播种";
        Revision++;
        return true;
    }
}
