namespace MoleWorld.Simulation;

public enum CropStage
{
    Empty,
    Planted,
    Watered,
    Mature,
    Withered
}

public sealed partial class FarmGame
{
    public Func<FormattableString, string> FormatMessage { get; set; } = static message => message.ToString();

    private long lastTime;
    private readonly Dictionary<Tile, Tile> occupied = [];
    private readonly Dictionary<Tile, List<Tile>> roadsAt = [];
    private readonly HashSet<Tile> freeSites = [];
    private readonly HashSet<Tile> openBridgeCells = [];

    public FarmGame(FarmMap map, DateTimeOffset now)
    {
        Map = map ?? throw new ArgumentNullException(nameof(map));
        lastTime = now.ToUnixTimeMilliseconds();
        yaliCooldownAt = lastTime;
    }

    public FarmMap Map { get; }
    public long Revision { get; private set; }
    public long LayoutRevision { get; private set; }
    public string Status { get; private set; } = "在商店选购土地，再选择地块开垦";

    public bool Click(Tile tile, DateTimeOffset now)
    {
        Observe(now);
        if (!Map.Contains(tile) || openBridgeCells.Contains(tile)) return false;
        tile = ResolveSite(tile);
        int id = GetStructureId(tile);
        if (id == 0) return IsReservedSlot(tile) && PlaceConstructionCore(tile, false);
        if (Item(id).Type == 4 || building.ContainsKey(tile) && UsesResidentPlacement(id)) return false;
        Interact(tile, SelectedPlantId);
        return true;
    }

    // Free placement uses the southern front tile as its origin, as in the map archive.
    public bool PlaceConstruction(Tile front, DateTimeOffset now, bool flipped = false, bool fromStore = false)
    {
        if (PendingYaliGift.HasValue) return PlaceYaliGift(front, now, flipped);
        Observe(now);
        return PlaceConstructionCore(front, flipped, fromStore);
    }

    private bool HasActivityPlacement => placingSeabed || aliceDraft != null || PlacingCaribbeanPrize ||
        springDraft >= 0 || PendingYaliGift.HasValue || ActivityDecorationId != 0;
    private int ActivityDecorationId => PlacingDivinePrize ? PendingDivineItem :
        WaterTowerDraftId != 0 ? WaterTowerDraftId : GreenRicePendingItem != 0 ? GreenRicePendingItem : LahmPendingItem;

    private bool PlaceConstructionCore(Tile front, bool flipped, bool fromStore = false)
    {
        if (placingSeabed) return PlaceSeabedItem(front, flipped);
        if (aliceDraft != null) return PlaceAliceItem(front, flipped);
        if (PlacingCaribbeanPrize) return PlaceCaribbeanItem(front, flipped);
        if (springDraft >= 0) return PlaceSpringItem(front, flipped);
        if (ActivityDecorationId != 0) return PlaceActivityDecoration(front, flipped);
        if (IsCrossing(SelectedConstructionId)) return PlaceCrossing(front, flipped, fromStore);
        if (ReachedHouseLimit(Item(SelectedConstructionId))) { Status = HouseLimitMessage; return false; }
        return PlaceOnFootprint(front, flipped, fromStore);
    }

    public bool ClickNearestPlot(Tile tile, DateTimeOffset now) => NearestPlot(tile) is {} selected && Click(selected, now);

    public Tile? NearestPlot(Tile tile)
    {
        if (!Map.Contains(tile)) return null;
        Tile? bestPlot = null;
        long bestDistance = long.MaxValue;
        foreach (Tile plot in Map.Plots.Concat(freeSites).Where(t => IsReservedSlot(t) || GetStructureId(t) != 0))
        {
            long distance = FarmMap.Distance(tile, plot);
            if (distance >= bestDistance) continue;
            int id = GetStructureId(plot);
            if (id == 0 ? !CanPreviewPlacement(null, plot, SelectedConstructionId, false, false) :
                Item(id).Type == 4 || openBridgeCells.Contains(plot)) continue;
            bestDistance = distance;
            bestPlot = plot;
        }
        return bestPlot;
    }

    public Tile ResolveSite(Tile tile) => occupied.TryGetValue(tile, out var owner) ? owner :
        GetStructureId(tile) == 0 && roadsAt.TryGetValue(tile, out var roads) ? roads[^1] : tile;
    public IReadOnlySet<Tile> FreeSites => freeSites;
    public bool IsWalkBlocked(Tile tile) => OutsideSouthWalk(tile) || CandyBlocks(tile) || !openBridgeCells.Contains(tile) && (Map.IsWalkTerrainBlocked(tile) && !ClearedSnow(tile) ||
        occupied.ContainsKey(tile) || IsReservedSlot(tile) && !roadsAt.ContainsKey(tile));
    private bool IsReservedSlot(Tile tile) => Map.IsPlot(tile) && !vacatedSlots.Contains(tile);
    public bool IsVacatedSlot(Tile tile) => vacatedSlots.Contains(tile);

    private Tile ResidentSpawnFallback(Tile anchor)
    {
        if (!IsWalkBlocked(anchor)) return anchor;
        Tile nearest = anchor;
        long distance = long.MaxValue;
        for (int i = 0; i < Map.Width * Map.Height; i++)
        {
            Tile tile = Map.At(i);
            long d = FarmMap.Distance(tile, anchor);
            if (d >= distance || IsWalkBlocked(tile)) continue;
            nearest = tile;
            distance = d;
        }
        return nearest;
    }

    private void Occupy(Tile site, int id)
    {
        LayoutRevision++;
        if (IsCrossing(id) && land.Contains(site)) RecordCrossing(site, id);
        if (IsBouquet(id)) displayedBouquets.Add(id);
        var item = Item(id);
        foreach (Tile cell in Map.Footprint(site, item, flippedSites.Contains(site)))
        {
            if (!Map.Contains(cell)) continue;
            if (item.Type == 4)
            {
                if (!roadsAt.TryGetValue(cell, out var roads)) roadsAt[cell] = roads = [];
                roads.Add(site);
            }
            else occupied.TryAdd(cell, site);
            if (IsCrossing(id) && land.Contains(site)) openBridgeCells.Add(cell);
        }
    }

    public bool PlaceFirstBridge(DateTimeOffset now)
    {
        var bridge = Map.BridgeSites.FirstOrDefault(site => site.Id == FirstBridgeId);
        return bridge != null && SelectConstruction(FirstBridgeId) && PlaceConstruction(bridge.Front, now);
    }

    public void Update(double seconds, DateTimeOffset now)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        Observe(now);
    }

    private void Observe(DateTimeOffset now)
    {
        lastTime = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        RefreshDaily(lastTime);
        AdvanceAlice(lastTime);
        ReturnEventWorkers();
        AdvanceResidences();
        ReturnMainQuestWorkers();
        CompleteConstruction();
        AdvancePlows();
        AdvanceFieldWorkers();
        AdvanceVipTools();
        UpdateCandyDrops();
    }

    private static int AddReward(int current, int reward) => (int)Math.Min(int.MaxValue, (long)current + reward);
}
