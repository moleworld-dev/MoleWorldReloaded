namespace MoleWorld.Simulation;

public enum CrossingAppearance { None, Preview, Worksite, RestoredLastPhase, Finished }

public sealed partial class FarmGame
{
    public const int HighlandStepsId = 16001, ClearSnowfieldId = 20002;
    public static IReadOnlyList<Tile> HighlandStepSites { get; } = Array.AsReadOnly<Tile>([new(137, 11), new(137, 21), new(137, 31)]);
    public const int ExpandSouthId = 20001;
    public bool SnowfieldOpen { get; private set; }
    public bool SouthExpanded { get; private set; }
    public bool WestBankOpen => ((Map.NativePlacementRegions | unlockedCrossings) & 2) != 0;
    public int? VisibleHeightLimit => !SouthExpanded ? Map.SouthExpansion?.InitialVisibleHeight : null;
    private bool LockedSouthFront(Tile front) => !SouthExpanded && Map.SouthExpansion is {} edge &&
        edge.CenterY(front) > edge.InitialVisibleHeight;
    private bool OutsideSouthWalk(Tile tile) => Map.SouthExpansion is {} edge &&
        edge.CenterY(tile) > (SouthExpanded ? edge.ExtendedWalkHeight : edge.InitialWalkHeight);

    public bool ExpandSouth()
    {
        if (SouthExpanded || Map.SouthExpansion == null || !Pay(Item(ExpandSouthId))) return false;
        SouthExpanded = true;
        Status = "庄园已向南扩充";
        LayoutRevision++;
        Revision++;
        return true;
    }
    public static bool IsCrossing(int id) => id is >= 15001 and <= 15006 or HighlandStepsId;
    public bool IsCrossingGuideOccupied(Tile front) => occupied.ContainsKey(front) || Map.FixedCrossings.Contains(front);
    public CrossingAppearance GetCrossingAppearance(Tile site, DateTimeOffset now)
    {
        site = ResolveSite(site);
        if (!IsCrossing(GetStructureId(site))) return CrossingAppearance.None;
        if (!building.TryGetValue(site, out var job)) return CrossingAppearance.Finished;
        return job.Crossing!.Phase;
    }

    private sealed class CrossingProgress(CrossingAppearance phase, long nextTick)
    {
        public CrossingAppearance Phase = phase;
        public long NextTick = nextTick;
        public bool Quick, Restoring;

        // Crossings use a tagged per-site state with the gym flag in bit 0.
        public byte Encode(bool gym) => (byte)(16 + (Phase == CrossingAppearance.RestoredLastPhase ? 4 : 0) +
            (Quick ? 2 : 0) + (gym ? 1 : 0));
        public static bool IsEncoded(byte value) => value is >= 16 and <= 23;
        public static CrossingProgress Decode(byte value) => new((value & 4) == 0 ? CrossingAppearance.Worksite : CrossingAppearance.RestoredLastPhase, 0)
            { Quick = (value & 2) != 0 };
    }

    private bool FitsNewCrossing(Tile site, CatalogItem item, bool flipped) =>
        Map.Contains(site) && GetStructureId(site) == 0 && CrossingFits(site, item, flipped) &&
        Map.Footprint(site, item, flipped).All(t => Map.Contains(t) && !IsCrossingGuideOccupied(t) &&
            !CandyBlocks(t) && (t == site || !IsReservedSlot(t)));

    private bool PlaceCrossing(Tile site, bool flipped, bool fromStore)
    {
        var item = Item(SelectedConstructionId);
        return FitsNewCrossing(site, item, flipped) && StartConstruction(site, item, flipped, fromStore);
    }

    private bool RestoreCrossings()
    {
        foreach (var (site, job) in building)
        {
            int id = GetStructureId(site);
            if (!IsCrossing(id))
            {
                if (job.Crossing != null) return false;
                continue;
            }
            if (job.QuickResidence || job.Crossing == null) return false;
            job.Crossing.Restoring = true;
            job.Crossing.NextTick = lastTime + 100;
        }
        return true;
    }

    private bool CrossingDue(ConstructionJob job, CatalogItem item)
    {
        var work = job.Crossing!;
        if (ResidencesPaused || lastTime < work.NextTick) return false;
        if (work.Quick) return true;
        long duration = job.Duration(item) * 1000L;
        long elapsed = lastTime - job.StartedAtMs;
        if (work.Restoring)
        {
            work.Restoring = false;
            if (elapsed >= 2 * duration) return true;
            work.Phase = elapsed >= duration ? CrossingAppearance.RestoredLastPhase : CrossingAppearance.Worksite;
            // The first innerupdate: runs a second after the archive reconstruction.
            work.NextTick = lastTime + Math.Max(1, (duration - elapsed + 999) / 1000) * 1000;
            Revision++;
            return false;
        }
        if (elapsed >= duration) return true;
        work.Phase = CrossingAppearance.Worksite;
        long remaining = job.StartedAtMs + duration - work.NextTick;
        work.NextTick += Math.Max(1, (remaining + 999) / 1000) * 1000;
        Revision++;
        return false;
    }

    private void ResumeCrossingTicks(long paused, long delay)
    {
        foreach (var job in building.Values)
        {
            if (job.Crossing is not {} work) continue;
            if (work.Quick || work.Restoring || work.Phase is CrossingAppearance.Preview or CrossingAppearance.RestoredLastPhase)
                work.NextTick += delay;
            else if (work.NextTick > paused)
                work.NextTick = paused + delay + (work.NextTick - paused - 1) % 1000 + 1;
        }
    }
    public IReadOnlyList<Tile> CrossingTiles(Tile site, int id, bool flipped) => Map.Footprint(site, Item(id), flipped);
    private bool ClearedSnow(Tile tile) => SnowfieldOpen && Map.ClearableSnow.Contains(tile);
    private bool TerrainBlocksBuilding(Tile tile) => Map.IsTerrainBlocked(tile) && !ClearedSnow(tile);

    public bool ClearSnowfield()
    {
        if (SnowfieldOpen || Map.ClearableSnow.Count == 0 || !Pay(Item(ClearSnowfieldId))) return false;
        SnowfieldOpen = true;
        RecordQuestAction("req_building", ClearSnowfieldId);
        RecordQuestAction("req_own", ClearSnowfieldId);
        Status = "通往雪原的道路已经打开";
        LayoutRevision++;
        Revision++;
        return true;
    }

    private bool CrossingFits(Tile front, CatalogItem item, bool flipped)
    {
        if (LockedSouthFront(front)) return false;
        if (item.Id == FirstBridgeId) return !flipped && Map.IsBridgeSite(front, item.Id);
        if (item.Id == HighlandStepsId) return !flipped && HighlandStepSites.Contains(front);

        // Porter.isBridgeCanPut checks both ends beyond the deck for dry banks,
        // permits water under the four corners and requires water under the span.
        int width = flipped ? item.SizeX : item.SizeY, height = flipped ? item.SizeY : item.SizeX;
        Tile At(int x, int y) => new(front.X + x - y, front.Y - ((x + y + (front.X & 1)) >> 1));
        bool dryEnds = width > height
            ? Dry(-1, 0) && Dry(-1, height - 1) && Dry(width, 0) && Dry(width, height - 1)
            : Dry(0, -1) && Dry(width - 1, -1) && Dry(0, height) && Dry(width - 1, height);
        if (!dryEnds) return false;
        bool spansWater = false;
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            Tile cell = At(x, y);
            if (!Map.Contains(cell) || Map.IsReservedBridgeCell(cell) || Map.FixedCrossings.Contains(cell) ||
                TerrainBlocksBuilding(cell) && !Map.Water.Contains(cell)) return false;
            if (Map.Water.Contains(cell) && (width > height ? x > 0 && x < width - 1 : y > 0 && y < height - 1))
                spansWater = true;
        }
        return spansWater;

        bool Dry(int x, int y) => Map.Contains(At(x, y)) && !Map.Water.Contains(At(x, y));
    }

    // The legacy estate snapshots contain these two river crossings and the stone
    // bridge. Offer their positions in the editor while accepting other valid banks.
    public (Tile Site, bool Flipped)? SuggestedCrossing(int id)
    {
        if (!IsCrossing(id)) return null;
        if (id == FirstBridgeId)
            return Map.BridgeSites.FirstOrDefault(b => b.Id == id) is {} first ? (first.Front, false) : null;
        (Tile Site, bool Flipped)[] candidates = id switch
        {
            HighlandStepsId => HighlandStepSites.Select(site => (site, false)).ToArray(),
            15006 => [(new(109, 20), true)],
            _ => [(new(62, 20), false), (new(60, 11), true)]
        };
        var item = Item(id);
        foreach (var choice in candidates)
            if (CrossingFits(choice.Site, item, choice.Flipped) && Map.Footprint(choice.Site, item, choice.Flipped)
                .All(t => !occupied.ContainsKey(t) && !Map.FixedCrossings.Contains(t))) return choice;
        return null;
    }
}
