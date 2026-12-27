namespace MoleWorld.Simulation;

public readonly record struct StoredStructure(int Id, int Grade, bool Flipped, long? LastCollection);
public readonly record struct StoredStack(int Id, int Grade, int Count, bool Flipped);

public sealed partial class FarmGame
{
    private sealed class StorageRun(CatalogItem item, List<Tile> sites, long layout)
    {
        internal readonly CatalogItem Item = item;
        internal readonly IReadOnlyList<Tile> Sites = sites.AsReadOnly();
        internal long Layout = layout;
        internal int Next;
    }

    private StorageRun? storageRun;
    private readonly HashSet<Tile> flippedSites = [];
    private readonly HashSet<Tile> vacatedSlots = [];
    private readonly List<StoredStructure> storedStructures = [];
    public IReadOnlyList<StoredStructure> StoredStructures => storedStructures.AsReadOnly();
    public int StoredCount(int id) => storedStructures.Count(s => s.Id == id);
    public const int GoodsWarehouseId = 14152, HouseWarehouseId = 16059;
    public int StoredHouseCount => storedStructures.Count(s => Item(s.Id).Type == 5);
    public int StoredHouseResidents => storedStructures.Where(s => IsResidence(s.Id) && s.Id != 60004).Sum(s => s.Grade + 1);
    public int HouseCount => land.Count(t => Item(GetStructureId(t)).Type == 5) +
        building.Keys.Count(t => Item(GetStructureId(t)).Type == 5) + StoredHouseCount;
    public const string HouseLimitMessage = "你的居民房已经达到庄园的极限了哦，不能继续建啦。";
    public bool ReachedHouseLimit(CatalogItem item) => item.Type == 5 && HouseCount >= Level;
    public bool NeedsWorkerToRetrieve(CatalogItem item) =>
        item.Type != 5 && item.BuildSeconds > 0 && AvailableResidentCount == 0;
    public StoredStack[] GetStoredStacks() => storedStructures.GroupBy(s => (s.Id, s.Grade))
        .OrderBy(group => group.Key.Id).ThenBy(group => group.Key.Grade)
        .Select(group => new StoredStack(group.Key.Id, group.Key.Grade, group.Count(), group.First().Flipped)).ToArray();
    public StoredStack[] WarehouseContents(int warehouseId) => GetStoredStacks()
        .Where(row => WarehouseFor(Item(row.Id)) == warehouseId).ToArray();
    private static int WarehouseFor(CatalogItem item) => item.Type == 5 ? HouseWarehouseId : GoodsWarehouseId;
    public bool IsFlipped(Tile tile) => flippedSites.Contains(GetStructureId(tile) == 0 ? ResolveSite(tile) : tile);

    // ObjectManager.canBeEditedObject excludes actors, currencies and specific event props.
    private static bool Editable(CatalogItem item) => item.IsStructure && item.Field("rest_place") != 2 &&
        item.Type is not (20 or 25 or 28) && item.Id > 1000 && !IsWildlife(item.Id) && item.Id is not (20002 or 20101 or FirstBridgeId or MermaidId) &&
        item.Id is not (>= 31001 and <= 31012);
    public bool CanMoveStructure(Tile tile) => ManorCatalog.Default.FindItem(GetStructureId(ResolveSite(tile))) is {} item && Editable(item);
    public static bool AllowsFlip(CatalogItem item) => Editable(item) && item.Id is not (>= 14067 and <= 14070 or HighlandStepsId);
    public bool CanFlipStructure(Tile tile) => ManorCatalog.Default.FindItem(GetStructureId(ResolveSite(tile))) is {} item && AllowsFlip(item);
    public static bool IsFirework(int id) => id is >= 14949 and <= 14952;

    public bool LaunchFirework(Tile site)
    {
        site = ResolveSite(site);
        int id = GetStructureId(site);
        if (!land.Contains(site) || !IsFirework(id)) return false;
        ReleaseSite(site, Item(id));
        Revision++;
        Status = $"燃放了{Item(id).Name}";
        return true;
    }

    private static bool IsStorable(CatalogItem item) => Editable(item) &&
        (IsFirework(item.Id) || (item.Field("store_able") & 1) != 0) &&
        (item.Field("limit_count") == 0 || item.Id == WaterTowerId);

    public bool CanStoreStructure(Tile tile)
    {
        tile = ResolveSite(tile);
        if (!land.Contains(tile) || crops.ContainsKey(tile)) return false;
        CatalogItem item = Item(GetStructureId(tile));
        if (!IsStorable(item) || OwnedCount(WarehouseFor(item)) == 0) return false;
        if (item.Type != 5) return true;
        int grade = GetUpgradeLevel(tile);
        return storedStructures.Count(s => s.Id == item.Id && s.Grade == grade) < Level;
    }

    private CatalogItem? BulkStorageItem(Tile source)
    {
        source = ResolveSite(source);
        if (Level < 5 || !ShowsStorageTool(source)) return null;
        CatalogItem item = Item(GetStructureId(source));
        return item.Field("limit_count") == 0 && OwnedCount(WarehouseFor(item)) > 0 ? item : null;
    }

    private int[] StoredHouseGradeCounts(int id)
    {
        int[] counts = new int[3];
        foreach (var stored in storedStructures)
            if (stored.Id == id) counts[stored.Grade]++;
        return counts;
    }

    public bool CanStoreAllOfKind(Tile source)
    {
        if (BulkStorageItem(source) is not {} item) return false;
        if (item.Type != 5) return true;
        int[] counts = StoredHouseGradeCounts(item.Id);
        int limit = Level;
        return land.Any(site => GetStructureId(site) == item.Id && counts[GetUpgradeLevel(site)] < limit);
    }

    public IReadOnlyList<Tile> PlanStoreAllOfKind(Tile source)
    {
        storageRun = null;
        if (BulkStorageItem(source) is not {} item) return [];
        // The original queues completed objects of one ID, sorted by their map depth.
        var sites = land.Where(site => GetStructureId(site) == item.Id && !crops.ContainsKey(site))
            .OrderBy(site => FarmMap.HalfRow(Map.FrontOf(site))).ThenBy(site => site.X).ToList();
        if (item.Type == 5)
        {
            int[] counts = StoredHouseGradeCounts(item.Id);
            int limit = Level;
            sites.RemoveAll(site =>
            {
                int grade = GetUpgradeLevel(site);
                counts[grade]++;
                return counts[grade] > limit;
            });
        }
        if (sites.Count == 0) return [];
        storageRun = new(item, sites, LayoutRevision);
        return storageRun.Sites;
    }

    public bool StoreNextOfKind(Tile site, int expectedId, DateTimeOffset now)
    {
        if (storageRun is not {} run || run.Item.Id != expectedId || run.Sites[run.Next] != site) return false;
        Observe(now);
        // A move, removal or replacement invalidates the plan, even when the new item has the same ID.
        if (LayoutRevision != run.Layout || !land.Contains(site) || GetStructureId(site) != expectedId)
        {
            storageRun = null;
            return false;
        }
        StoreAt(site, run.Item);
        run.Layout = LayoutRevision;
        if (++run.Next == run.Sites.Count) storageRun = null;
        Status = FormatMessage($"已将{run.Next}件{run.Item.Name}放入仓库");
        Revision++;
        return true;
    }

    public bool ShowsStorageTool(Tile site)
    {
        site = ResolveSite(site);
        return land.Contains(site) && !crops.ContainsKey(site) && IsStorable(Item(GetStructureId(site)));
    }

    public bool CanDiscardStructure(Tile site)
    {
        site = ResolveSite(site);
        return CanMoveStructure(site) && ManorCatalog.Default.FindItem(GetStructureId(site)) is { Type: not 31 } item &&
            item.Field("destroyable") > 0 && (item.Id != WaterTowerId || waterTowerPrize == 0);
    }

    public bool DiscardStructure(Tile site, DateTimeOffset now)
    {
        Observe(now);
        site = ResolveSite(site);
        if (!CanDiscardStructure(site)) return false;
        CatalogItem item = Item(GetStructureId(site));
        if (IsSeedBed(item.Id)) CancelPlow(site);
        residenceWorkers.Remove(site);
        building.Remove(site);
        crops.Remove(site);
        fieldWorkers.Remove(site);
        ranchCollection.Remove(site);
        lastArcadeReward.Remove(site);
        ReleaseSite(site, item);
        if (item.Id == WaterTowerId) ResetWaterTower();
        Revision++;
        return true;
    }

    public bool CanPreviewPlacement(Tile? source, Tile destination, int id, bool flipped, bool fromStock)
    {
        if (!Map.Contains(destination) || ManorCatalog.Default.FindItem(id) is not { IsStructure: true } item ||
            IsManorPet(item)) return false;
        if (source == destination && flipped == IsFlipped(destination)) return true;
        if (source.HasValue || fromStock || placingSeabed && id == PendingSeabedItem || id == AlicePendingItem ||
            PlacingCaribbeanPrize && id == CaribbeanPrizeId || id == SpringPendingItem ||
            id == ActivityDecorationId)
            return FitsEdit(source, destination, item, flipped);
        if (item.IsResidentFood) return id == PendingYaliGift && CanPlaceYaliGift(destination, flipped);
        if (ReachedHouseLimit(item) || item.Type == 5 && NeedsBuilder(item)) return false;
        if (IsCrossing(id)) return FitsNewCrossing(destination,item,flipped);
        return FitsNewFootprint(destination, id, flipped);
    }

    // Activity rewards place finished decorations without spending stored copies.
    private bool PlaceActivityDecoration(Tile destination, bool flipped)
    {
        int id = ActivityDecorationId;
        if (id == 0 || SelectedConstructionId != id) return false;
        var item = Item(id);
        if (flipped && !AllowsFlip(item) || !FitsEdit(null, destination, item, flipped)) return false;
        land.Add(destination);
        InstallSite(destination, item, 0, flipped, IsTimedProducer(item) ? lastTime : null);
        RecordQuestAction("req_building", item.Id);
        RecordDailyAction("build", item.Id);
        if (PlacingDivinePrize) FinishDivineItem();
        else if (riceDraft >= 0)
        {
            // EditMenuLayer.onButtonOkSelected: (0x4d964) sends prize index + 1 here.
            greenRice!.Claimed |= (byte)(1 << riceDraft);
            CancelGreenRicePlacement();
        }
        else if (lahmDraft != 0) FinishLahmPrize();
        else CancelWaterTowerPlacement();
        Status = FormatMessage($"已摆放{item.Name}");
        return true;
    }

    private bool FitsEdit(Tile? source, Tile destination, CatalogItem item, bool flipped)
    {
        if (!Map.Contains(destination) || destination != source && GetStructureId(destination) != 0) return false;
        Tile front = Map.FrontOf(destination);
        if (LockedSouthFront(front) || !PlacementRegionAllowed(front, item) ||
            item.Id == MermaidId && (destination != Map.MermaidSite || !flipped)) return false;
        Tile[] cells = Map.Footprint(destination, item, flipped);
        if (cells.Any(CandyBlocks)) return false;
        bool road = item.Type == 4;
        bool crossing = IsCrossing(item.Id);
        bool decoration = PlacesWithoutWorker(item);
        if (decoration && cells.Any(t => !DecorationTileAllowed(t))) return false;
        if (crossing && !CrossingFits(destination, item, flipped)) return false;
        foreach (Tile tile in cells)
            if (road ? !Map.Contains(tile) || tile.X < Map.FirstRoadColumn :
                !Map.Contains(tile) || (crossing ? Map.FixedCrossings.Contains(tile) : TerrainBlocksBuilding(tile)) ||
                tile != source && tile != destination && IsReservedSlot(tile) ||
                occupied.TryGetValue(tile, out Tile other) && source != other) return false;
        return true;
    }

    public bool MoveStructure(Tile source, Tile destination, DateTimeOffset now) => EditStructure(source, destination, IsFlipped(source), now);
    public bool FlipStructure(Tile source, DateTimeOffset now)
    {
        source = ResolveSite(source);
        return CanFlipStructure(source) && EditStructure(source, source, !IsFlipped(source), now);
    }
    public bool EditStructure(Tile source, Tile destination, bool flipped, DateTimeOffset now)
    {
        Observe(now);
        source = ResolveSite(source);
        if (!CanMoveStructure(source) || source == destination && flipped == IsFlipped(source) ||
            flipped != IsFlipped(source) && !CanFlipStructure(source)) return false;
        CatalogItem item = Item(GetStructureId(source));
        if (!FitsEdit(source, destination, item, flipped)) return false;
        int grade = GetUpgradeLevel(source);
        building.Remove(source, out var placed);
        bool planted = crops.Remove(source, out Crop crop);
        bool producing = ranchCollection.Remove(source, out long previous);
        if (lastArcadeReward.Remove(source, out long played)) lastArcadeReward[destination] = played;
        ReleaseSite(source, item);
        if (placed != null) building.Add(destination, placed); else land.Add(destination);
        if (planted) crops[destination] = crop;
        InstallSite(destination, item, grade, flipped, producing ? previous : null);
        if (IsSeedBed(item.Id)) RelocatePlow(source, destination);
        if (UsesBuildingWorker(item.Id)) MoveResidenceWorker(source, destination);
        if (planted && fieldWorkers.Remove(source,out var work))
            MoveFieldWorker(destination,work);
        Status = FormatMessage($"已调整{item.Name}的位置和朝向");
        Revision++;
        return true;
    }

    public bool StoreStructure(Tile source, DateTimeOffset now)
    {
        Observe(now);
        source = ResolveSite(source);
        if (!CanStoreStructure(source)) return false;
        CatalogItem item = Item(GetStructureId(source));
        StoreAt(source, item);
        Status = FormatMessage($"已将{item.Name}放入仓库");
        Revision++;
        return true;
    }

    private void StoreAt(Tile site, CatalogItem item)
    {
        int grade = GetUpgradeLevel(site);
        bool flipped = flippedSites.Contains(site);
        bool producing = ranchCollection.Remove(site, out long previous);
        ReleaseSite(site, item);
        storedStructures.Add(new(item.Id, grade, flipped, producing && !RestartsOutputOnPlacement(item) ? previous : null));
    }

    public bool PlaceStored(int id, int grade, Tile destination, bool flipped, DateTimeOffset now)
    {
        Observe(now);
        int index = storedStructures.FindIndex(e => e.Id == id && e.Grade == grade);
        if (index < 0) return false;
        StoredStructure stored = storedStructures[index];
        CatalogItem item = Item(id);
        if (NeedsWorkerToRetrieve(item) || !FitsEdit(null, destination, item, flipped) ||
            flipped != stored.Flipped && id is >= 14067 and <= 14070) return false;
        storedStructures.RemoveAt(index);
        land.Add(destination);
        long? collected = stored.LastCollection ?? (RestartsOutputOnPlacement(item) ? lastTime : null);
        InstallSite(destination, item, grade, flipped, collected);
        Status = FormatMessage($"已从仓库取出{item.Name}");
        Revision++;
        return true;
    }

    private void ReleaseSite(Tile site, CatalogItem item)
    {
        if (item.Id == WaterTowerId) waterTowerSite = null;
        foreach (Tile cell in Map.Footprint(site, item, flippedSites.Contains(site)))
        {
            if (IsCrossing(item.Id)) openBridgeCells.Remove(cell);
            if (item.Type == 4 && roadsAt.TryGetValue(cell, out var roads))
            {
                roads.Remove(site);
                if (roads.Count == 0) roadsAt.Remove(cell);
            }
            else if (occupied.TryGetValue(cell, out Tile owner) && owner == site) occupied.Remove(cell);
        }
        land.Remove(site);
        freeSites.Remove(site);
        flippedSites.Remove(site);
        structureKinds.Remove(site);
        upgrades.Remove(site);
        if (Map.IsPlot(site)) vacatedSlots.Add(site);
        LayoutRevision++;
    }

    private void InstallSite(Tile site, CatalogItem item, int grade, bool flipped, long? collected)
    {
        if (item.Id == WaterTowerId) waterTowerSite = site;
        if (!Map.IsPlot(site)) freeSites.Add(site);
        if (item.Id != LandId) structureKinds[site] = item.Id;
        if (grade != 0) upgrades[site] = grade;
        if (flipped) flippedSites.Add(site);
        if (collected is long previous) ranchCollection[site] = previous;
        Occupy(site, item.Id);
    }

    private void AddInitialDecorations(long timestamp)
    {
        foreach (var seed in Map.InitialDecorations)
        {
            CatalogItem item = Item(seed.Id);
            // An authored structure takes priority over an overlapping starting decoration.
            if (GetStructureId(seed.Site) != 0 || Map.Footprint(seed.Site, item).Any(occupied.ContainsKey))
            {
                if (IsStorable(item)) storedStructures.Add(new(item.Id, 0, false,
                    IsTimedProducer(item) && !RestartsOutputOnPlacement(item) ? timestamp : null));
                continue;
            }
            land.Add(seed.Site);
            InstallSite(seed.Site, item, 0, false, IsTimedProducer(item) ? timestamp : null);
        }
    }

    private void WriteEditing(BinaryWriter writer)
    {
        void WriteTiles(HashSet<Tile> set)
        {
            writer.Write(set.Count);
            foreach (Tile t in set.OrderBy(t => t.Y).ThenBy(t => t.X)) { writer.Write(t.X); writer.Write(t.Y); }
        }
        WriteTiles(vacatedSlots);
        WriteTiles(flippedSites);
        writer.Write(storedStructures.Count);
        foreach (var stored in storedStructures)
        {
            writer.Write(stored.Id);
            writer.Write(stored.Grade);
            writer.Write(stored.Flipped);
            writer.Write(stored.LastCollection ?? long.MinValue);
        }
    }

    private bool ReadEditing(BinaryReader r, long timestamp, HashSet<Tile> saved)
    {
        bool Count(int stride, out int count)
        {
            count = 0;
            if (r.BaseStream.Length - r.BaseStream.Position < 8) return false;
            count = r.ReadInt32();
            return count >= 0 && count * (long)stride <= r.BaseStream.Length - r.BaseStream.Position - sizeof(uint);
        }
        if (!Count(8, out int vacated)) return false;
        for (int i = 0; i < vacated; i++)
        {
            var tile = new Tile(r.ReadInt32(), r.ReadInt32());
            if (tile.X < 0 || tile.Y < 0 || Map.IsPlot(tile) && !vacatedSlots.Add(tile)) return false;
        }
        if (!Count(8, out int flipped)) return false;
        for (int i = 0; i < flipped; i++)
        {
            var tile = new Tile(r.ReadInt32(), r.ReadInt32());
            if (!saved.Contains(tile) || Map.Contains(tile) && !flippedSites.Add(tile)) return false;
        }
        if (!Count(17, out int stored)) return false;
        for (int i = 0; i < stored; i++)
        {
            int id = r.ReadInt32(), grade = r.ReadInt32(), flip = r.ReadByte();
            long time = r.ReadInt64();
            if (ManorCatalog.Default.FindItem(id) is not {} item || !IsStorable(item) && !IsDivineDecoration(id)) return false;
            bool keepsCollection = IsTimedProducer(item) && !RestartsOutputOnPlacement(item);
            bool validCollection = keepsCollection ? ValidTime(time) && time <= timestamp : time == long.MinValue;
            if (grade is < 0 or > 2 || flip > 1 ||
                grade > 0 && item.Field("update_cost1") <= 0 ||
                !validCollection) return false;
            storedStructures.Add(new(id, grade, flip == 1, time == long.MinValue ? null : time));
        }
        return true;
    }
}
