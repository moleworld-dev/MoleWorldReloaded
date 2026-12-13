using System.Numerics;

namespace MoleWorld.Simulation;

public sealed record PlowWork(int Key, int ObjectId, Tile Site, long OrderedAt, long DispatchedAt,
    long ArrivesAt, long EndsAt, Vector2 Target, IReadOnlyList<Tile> Route)
{
    public Vector2 Origin { get; init; }
}

public sealed partial class FarmGame
{
    public const int PlowCallMilliseconds = 100;
    public const int PlowActionMilliseconds = 1500;
    private readonly Dictionary<Tile, PlowWork> plowWorkers = [];
    private readonly List<PlowWork> finishingPlows = [];
    private readonly Dictionary<Tile, long> coldPlows = [];
    private long? plowsPausedAt;
    private int lastPlowKey;
    public long PlowClockMilliseconds => plowsPausedAt ?? lastTime;
    public bool PlowsPaused => plowsPausedAt.HasValue;
    public bool SceneAssignsPlowWorkers { get; set; }
    public IReadOnlyDictionary<Tile, PlowWork> PlowWorkers => plowWorkers;
    public IReadOnlyList<PlowWork> FinishingPlows => finishingPlows;
    public event Action<Tile, int>? SeedBedPurchased;
    public event Action<Tile, int, int>? SeedBedCompleted;

    public static bool UsesResidentPlacement(int id) => IsSeedBed(id) || UsesBuildingWorker(id);
    public static bool UsesDirectGroundPlacement(int id) => UsesResidentPlacement(id) ||
        ManorCatalog.Default.FindItem(id) is {} item && PlacesWithoutWorker(item);

    // Porter creates ordinary decorations as finished Objects. Timed output, special
    // placement, resident behavior and dedicated Object subclasses have separate paths.
    private static bool PlacesWithoutWorker(CatalogItem item) => item.IsWorkshopDecoration || IsInstantLivestock(item) ||
        IsResidentToy(item.Id) || IsResidentDecoration(item.Id) ||
        item is { Type: 14, BuildSeconds: 0, IsStructure: true } &&
        item.Field("need_farmer_to_build") == 0 && item.Field("rest_place") is not (6 or 9) &&
        (item.Field("use_cool_down") <= 0 || item.Field("update_out_exp") <= 0 && item.Field("update_out_gold") <= 0) &&
        item.Id is not (MermaidId or WaterTowerId or 14502 or 14505 or 32068 or
            14273 or 14276 or 14277 or 14278 or 14279 or >= 14949 and <= 14952 or 14905 or 14906 or 14974 or 14986 or 14987);

    private bool FitsNewFootprint(Tile site, int id, bool flipped)
    {
        var item = Item(id);
        return (!flipped || id == MermaidId || AllowsFlip(item)) && FitsEdit(null, site, item, flipped);
    }

    // Porter.isReachable checks region flags for the base tile, independent of individual worker paths.
    private bool PlacementRegionAllowed(Tile front, CatalogItem item)
    {
        int opened = Map.NativePlacementRegions | unlockedCrossings | (SnowfieldOpen ? 16 : 0);
        if (Map.SouthExpansion != null && (opened & 2) != 0 && front.X < Map.FirstRoadColumn) return false;
        bool needsWorkerRegion = item.Field("need_farmer_to_build") > 0 || item.IsResidentFood ||
            item.Field("rest_place") == 9 || item.Type == 31 || item.Id is 14971 or 14972 or 14977 or 60004;
        return !needsWorkerRegion || Map.NativePlacementRegions == 0 || (opened & Map.NativePlacementRegionFlag(front)) != 0;
    }

    private bool DecorationTileAllowed(Tile cell) => Map.SouthExpansion == null || cell.Y != 0 || (cell.X & 1) == 0;

    public bool PlaceSeedBed(Tile site, DateTimeOffset now, bool flipped = false)
    {
        Observe(now);
        return IsSeedBed(SelectedConstructionId) && PlaceOnFootprint(site, flipped);
    }

    private bool PlaceOnFootprint(Tile site, bool flipped)
    {
        var item = Item(SelectedConstructionId);
        if (!FitsNewFootprint(site, item.Id, flipped))
        {
            Status = !Map.Contains(site) ? "请选择庄园内的空地" :
                LockedSouthFront(Map.FrontOf(site)) ? "请先扩充南部土地" :
                !PlacementRegionAllowed(Map.FrontOf(site), item) ? "请先开通这片区域" :
                Map.Footprint(site, item, flipped).Any(CandyBlocks) ? "请先清理占地的糖果" :
                "这里没有足够的空地，请移动到轮廓变为青色再确认";
            return false;
        }
        return StartConstruction(site, item, flipped, fromLeleGift: item.Id == leleGiftPlacementId);
    }

    private void RegisterPlow(Tile site, int id)
    {
        if (plowWorkers.Remove(site, out var old)) finishingPlows.Add(old);
        plowWorkers.Add(site, new(++lastPlowKey, id, site, PlowClockMilliseconds, NoFieldTime, NoFieldTime, NoFieldTime,
            default, Array.Empty<Tile>()));
    }

    public bool AssignPlowWorker(Tile site, Tile from, DateTimeOffset now, Vector2? origin = null)
    {
        Observe(now);
        if (plowsPausedAt.HasValue || !plowWorkers.TryGetValue(site, out var job) || job.Route.Count != 0 || !Map.Contains(from) ||
            lastTime < job.OrderedAt + PlowCallMilliseconds || AvailableResidentCount == 0) return false;
        if (origin is {} point && (!float.IsFinite(point.X) || !float.IsFinite(point.Y))) return false;
        DispatchPlow(job, from, lastTime, false, origin);
        return true;
    }

    private void DispatchPlow(PlowWork job, Tile from, long dispatched, bool adjacent, Vector2? origin = null)
    {
        // iniFarmPosData takes one of the four side points, skipping the front vertex.
        ReadOnlySpan<Vector2> offsets = [new(60,-30), new(30,-15), new(-30,-15), new(-60,-30)];
        Vector2 target = FieldCenter(Map.FrontOf(job.Site)) + new Vector2(0,15) + offsets[Random.Shared.Next(4)];
        IReadOnlyList<Tile> path = adjacent ? Array.AsReadOnly<Tile>([from]) :
            FieldPath(from, job.Site, target) ?? Array.AsReadOnly<Tile>([from]);
        Vector2 foot = origin ?? FieldCenter(from);
        double distance = path.Count == 1 ? Vector2.Distance(foot, target) :
            Vector2.Distance(foot, FieldCenter(path[1])) + (path.Count - 2) * Math.Sqrt(1125) +
            Vector2.Distance(FieldCenter(path[^1]), target);
        long arrives = adjacent ? dispatched : dispatched + (long)Math.Ceiling(distance * 1000 / 89.4);
        plowWorkers[job.Site] = job with { DispatchedAt = dispatched, ArrivesAt = arrives,
            EndsAt = arrives + PlowActionMilliseconds, Target = target, Route = path, Origin = foot };
        Revision++;
    }

    private void AdvancePlows()
    {
        if (plowsPausedAt.HasValue) return;
        if (coldPlows.Count != 0)
        {
            List<Tile>? restored = null;
            foreach (var (site, dueAt) in coldPlows)
                if (lastTime >= dueAt) (restored ??= []).Add(site);
            if (restored != null)
                foreach (var site in restored)
                    if (coldPlows.Remove(site, out long dueAt)) CompleteSeedBed(site, dueAt, true);
        }
        if (finishingPlows.Count > 0 && finishingPlows.RemoveAll(job => lastTime >= job.EndsAt) > 0) Revision++;
        if (plowWorkers.Count == 0) return;
        List<Tile>? due = null;
        foreach (var (site, job) in plowWorkers)
            if (job.Route.Count == 0 ? !SceneAssignsPlowWorkers && lastTime >= job.OrderedAt + PlowCallMilliseconds :
                building.ContainsKey(site) ? lastTime >= job.ArrivesAt : lastTime >= job.EndsAt)
                (due ??= []).Add(site);
        if (due == null) return;
        foreach (var site in due)
        {
            if (!plowWorkers.TryGetValue(site, out var job)) continue;
            if (job.Route.Count == 0)
            {
                if (AvailableResidentCount == 0) continue;
                Tile from = FieldEdges(site).FirstOrDefault(site);
                DispatchPlow(job, from, job.OrderedAt + PlowCallMilliseconds, true);
                job = plowWorkers[site];
            }
            if (lastTime >= job.ArrivesAt && building.ContainsKey(site)) CompleteSeedBed(site, job.ArrivesAt, false);
            if (lastTime >= job.EndsAt && plowWorkers.TryGetValue(site, out var current) &&
                current.Key == job.Key && plowWorkers.Remove(site)) Revision++;
        }
    }

    public void PausePlows(DateTimeOffset now)
    {
        if (plowsPausedAt.HasValue) return;
        Observe(now);
        plowsPausedAt = lastTime;
    }

    public void ResumePlows(DateTimeOffset now)
    {
        if (plowsPausedAt is not long paused) return;
        long delay = Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - paused;
        foreach (var site in coldPlows.Keys.ToArray()) coldPlows[site] += delay;
        foreach (var site in plowWorkers.Keys.ToArray()) plowWorkers[site] = Shift(plowWorkers[site]);
        for (int i = 0; i < finishingPlows.Count; i++) finishingPlows[i] = Shift(finishingPlows[i]);
        plowsPausedAt = null;
        Observe(now);

        PlowWork Shift(PlowWork job) => job with
        {
            OrderedAt = job.OrderedAt + delay,
            DispatchedAt = Offset(job.DispatchedAt),
            ArrivesAt = Offset(job.ArrivesAt),
            EndsAt = Offset(job.EndsAt)
        };
        long Offset(long time) => time == NoFieldTime ? time : time + delay;
    }

    private void CompleteSeedBed(Tile site, long at, bool restoring)
    {
        int id = GetStructureId(site);
        if (!IsSeedBed(id) || !building.Remove(site, out var job)) return;
        land.Add(site);
        var bed = Item(id);
        int amount = bed.RewardExperience;
        if (AffectedCrop(site, bed.Type)) amount = amount * 5 / 4;
        int xp = MemberYield(BoostedAmount(amount, true, at));
        int before = Experience;
        Experience = AddReward(before, xp);
        if (restoring)
        {
            if (!job.CreditedTutorialLand) RecordMainSeedBedAction(id);
        }
        else
        {
            RecordQuestAction("req_building", id, countMainQuest: !job.CreditedTutorialLand);
            RecordQuestAction("req_own", id);
            RecordDailyAction("build", id);
        }
        Status = FormatMessage($"{bed.Name}已开垦，可以选种");
        Revision++;
        SeedBedCompleted?.Invoke(site, Experience - before, 0);
    }

    private void RecordMainSeedBedAction(int id)
    {
        if (CanProgressQuest && ActiveQuest is { Action: "req_building" } quest &&
            quest.Objects.Contains(id) && QuestProgress < QuestRequired) QuestProgress++;
    }

    private bool RestorePlows()
    {
        // Farm.initWithMapData schedules createCropForMapData after 0.1s. No actor is created.
        foreach (var (site, job) in building)
        {
            int id = GetStructureId(site);
            if (job.CreditedTutorialLand && id != LandId) return false;
            if (IsSeedBed(id)) coldPlows[site] = lastTime + PlowCallMilliseconds;
        }
        return true;
    }

    private void CancelPlow(Tile site)
    {
        coldPlows.Remove(site);
        if (plowWorkers.Remove(site, out var job) && land.Contains(site)) finishingPlows.Add(job);
    }

    private void RelocatePlow(Tile source, Tile destination)
    {
        if (coldPlows.Remove(source, out long dueAt)) coldPlows[destination] = dueAt;
        if (!plowWorkers.Remove(source, out var job)) return;
        if (!building.ContainsKey(destination))
        {
            finishingPlows.Add(job);
            return;
        }
        if (plowWorkers.Remove(destination, out var tail)) finishingPlows.Add(tail);
        plowWorkers.Add(destination, job with { Site = destination });
        if (job.Route.Count == 0) return;
        double remaining = Math.Max(0, PlowClockMilliseconds - job.DispatchedAt) * 89.4 / 1000;
        var (tile, foot) = WalkingPosition(job.Route, job.Origin, job.Target, remaining);
        DispatchPlow(job with { Site = destination }, tile, PlowClockMilliseconds, false, foot);
    }

    private static (Tile Tile, Vector2 Foot) WalkingPosition(IReadOnlyList<Tile> route, Vector2 foot, Vector2 target, double remaining)
    {
        Tile tile = route[0];
        for (int i = 1; i <= route.Count; i++)
        {
            Vector2 next = i == route.Count ? target : FieldCenter(route[i]);
            double distance = Vector2.Distance(foot, next);
            if (remaining < distance)
            {
                foot = Vector2.Lerp(foot, next, (float)(remaining / distance));
                break;
            }
            remaining -= distance;
            foot = next;
            if (i < route.Count) tile = route[i];
        }
        return (tile, foot);
    }
}
