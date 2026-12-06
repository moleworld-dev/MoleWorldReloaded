using System.Numerics;

namespace MoleWorld.Simulation;

public sealed record ResidenceWork(int Key, int ObjectId, Tile Site, long OrderedAt, long DispatchedAt, long ArrivesAt,
    long StartedAt, long EndsAt, Vector2 Origin, Vector2 Target, IReadOnlyList<Tile> Route)
{
    internal long RestoreAt { get; init; } = long.MaxValue;
    internal long LastPhaseTickAt { get; init; } = long.MaxValue;
    internal bool Quick { get; init; }
    internal bool WaitedForWorker { get; init; }
    public bool RestoredFinalFrame => LastPhaseTickAt != long.MaxValue;
    public int? QuickWorksiteProgress { get; init; }
    public bool QuickKeepsResidentClock { get; init; }
    public bool CanCallWorker => !Quick && RestoreAt == long.MaxValue;
}

public sealed partial class FarmGame
{
    private readonly Dictionary<Tile, ResidenceWork> residenceWorkers = [];
    private int lastResidenceKey;
    private long? residencesPausedAt;
    public long ResidenceClockMilliseconds => residencesPausedAt ?? lastTime;
    public bool ResidencesPaused => residencesPausedAt.HasValue;
    public IReadOnlyDictionary<Tile, ResidenceWork> ResidenceWorkers => residenceWorkers;
    public bool SceneAssignsResidenceWorkers { get; set; }
    public int ResidentBornAreaKey => 1 | unlockedCrossings | (SnowfieldOpen ? 16 : 0);
    public event Action<Tile, int>? ResidencePurchased;
    public event Action<Tile, int, int>? ResidenceCompleted;
    public event Action<Tile, int>? BuildingPurchased;
    public event Action<Tile, int, int, int>? BuildingCompleted;
    public event Action<Tile, int>? HouseResidentAdded;

    public static bool IsResidence(int id) => ManorCatalog.Default.FindItem(id)?.Type == 5;
    // In Porter, crops and crossings take dedicated constructors before the timed Building branch.
    public static bool UsesBuildingWorker(int id) => ManorCatalog.Default.FindItem(id) is { BuildSeconds: > 0 } item &&
        item.Type is 5 or 6 or 9 or 12 or 13 or 14 or 21 && !IsManorPet(item);

    private Vector2 ResidenceWorkPoint(Tile site)
    {
        var item = Item(GetStructureId(site));
        bool flipped = IsFlipped(site);
        int width = flipped ? item.SizeX : item.SizeY, height = flipped ? item.SizeY : item.SizeX;
        var front = FieldCenter(Map.FrontOf(site)) + new Vector2(0, 15);
        if (width > 1) return front + new Vector2(30, -15);
        return height > 1 ? front + new Vector2(-30, -15) : front;
    }

    private void RegisterResidence(Tile site, int id)
    {
        residenceWorkers.Add(site, new(++lastResidenceKey, id, site, lastTime, NoFieldTime, NoFieldTime,
            NoFieldTime, NoFieldTime, default, ResidenceWorkPoint(site), Array.Empty<Tile>()));
    }

    public bool AssignResidenceWorker(Tile site, Tile from, DateTimeOffset now, Vector2? origin = null)
    {
        Observe(now);
        if (residencesPausedAt.HasValue || !Map.Contains(from) || AvailableResidentCount == 0 ||
            !residenceWorkers.TryGetValue(site, out var work) || work.Quick || work.RestoreAt != NoFieldTime ||
            work.Route.Count != 0 || lastTime < work.OrderedAt + 100 ||
            origin is {} foot && (!float.IsFinite(foot.X) || !float.IsFinite(foot.Y))) return false;
        DispatchResidence(work, from, origin ?? FieldCenter(from), lastTime);
        return true;
    }

    private void DispatchResidence(ResidenceWork work, Tile from, Vector2 origin, long when)
    {
        var target = ResidenceWorkPoint(work.Site);
        var path = FieldPath(from, work.Site, target) ?? Array.AsReadOnly<Tile>([from]);
        double pixels = path.Count == 1 ? Vector2.Distance(origin, target) :
            Vector2.Distance(origin, FieldCenter(path[1])) + (path.Count - 2) * Math.Sqrt(1125) + Vector2.Distance(FieldCenter(path[^1]), target);
        residenceWorkers[work.Site] = work with { DispatchedAt = when, ArrivesAt = when + (long)Math.Ceiling(pixels * 1000 / 89.4),
            Origin = origin, Target = target, Route = path };
        Revision++;
    }

    private ResidenceWork PlaceResidenceWorkerAtSite(ResidenceWork work, long when, bool restored)
    {
        if (restored)
        {
            var front = Map.FrontOf(work.Site);
            var origin = FieldCenter(front) + new Vector2(0, 15);
            long walkMs = (long)Math.Ceiling(Vector2.Distance(origin, work.Target) * 1000 / 89.4);
            return work with { DispatchedAt = when, ArrivesAt = when + walkMs, Origin = origin, Route = Array.AsReadOnly<Tile>([front]) };
        }
        Tile edge = FieldEdges(work.Site).DefaultIfEmpty(work.Site).MinBy(t => Vector2.DistanceSquared(FieldCenter(t), work.Target));
        return work with { DispatchedAt = when, ArrivesAt = when, Origin = work.Target, Route = Array.AsReadOnly<Tile>([edge]) };
    }

    private ResidenceWork StartResidenceClock(ResidenceWork work, long when) =>
        work with { StartedAt = when, EndsAt = when + building[work.Site].Duration(Item(work.ObjectId)) * 1000L };

    private void AdvanceResidences()
    {
        if (residencesPausedAt.HasValue || residenceWorkers.Count == 0) return;
        List<Tile>? due = null;
        foreach (var (site, work) in residenceWorkers)
        {
            bool transition = work.RestoreAt != NoFieldTime ? lastTime >= work.RestoreAt :
                work.RestoredFinalFrame ? lastTime >= work.LastPhaseTickAt :
                lastTime >= work.EndsAt || !work.Quick && work.StartedAt == NoFieldTime && lastTime >= work.ArrivesAt ||
                !work.Quick && work.Route.Count == 0 && !SceneAssignsResidenceWorkers && lastTime >= work.OrderedAt + 100;
            if (transition) (due ??= []).Add(site);
        }
        if (due == null) return;
        foreach (var site in due)
        {
            if (!residenceWorkers.TryGetValue(site, out var work)) continue;
            bool restoring = work.RestoreAt != NoFieldTime;
            if (lastTime >= work.EndsAt)
            {
                // createBuildingForMapData computes state 2 + floor(elapsed / duration) for
                // two-stage props. State 3 hires an actor and finishes on its first one-second update.
                if (restoring && !work.Quick && Item(work.ObjectId).Type is 9 or 14 &&
                    lastTime - work.EndsAt < work.EndsAt - work.StartedAt)
                {
                    var actor = PlaceResidenceWorkerAtSite(work, lastTime, true);
                    residenceWorkers[site] = actor with { RestoreAt = NoFieldTime, LastPhaseTickAt = actor.ArrivesAt + 1000 };
                    Revision++;
                    continue;
                }
                CompleteBuilding(site, work.EndsAt, restoring);
                continue;
            }
            if (work.Route.Count == 0)
            {
                if (!restoring && AvailableResidentCount == 0)
                {
                    if (!work.WaitedForWorker) residenceWorkers[site] = work with { WaitedForWorker = true };
                    continue;
                }
                work = PlaceResidenceWorkerAtSite(work, restoring || work.WaitedForWorker ? lastTime : work.OrderedAt + 100, restoring);
            }
            if (work.StartedAt == NoFieldTime) work = StartResidenceClock(work, work.ArrivesAt);
            residenceWorkers[site] = work with { RestoreAt = NoFieldTime };
            Revision++;
            if (lastTime >= work.EndsAt) CompleteBuilding(site, work.EndsAt);
        }
    }

    // Saving a waiting site starts its archived clock. Suspension starts the live clock too.
    public void SuspendResidenceWorkers(DateTimeOffset now)
    {
        if (residencesPausedAt.HasValue) return;
        Observe(now);
        foreach (var (site, work) in residenceWorkers.ToArray())
            if (!work.Quick && work.StartedAt == NoFieldTime)
            {
                residenceWorkers[site] = StartResidenceClock(work, lastTime);
                Revision++;
            }
        residencesPausedAt = lastTime;
    }

    public void ResumeResidenceWorkers(DateTimeOffset now)
    {
        if (residencesPausedAt is not long paused) return;
        long delay = Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - paused;
        ResumeCrossingTicks(paused, delay);
        foreach (var (site, work) in residenceWorkers.ToArray())
        {
            if (work.RestoreAt != NoFieldTime) residenceWorkers[site] = work with { RestoreAt = work.RestoreAt + delay };
            else
            {
                var resumed = work;
                if (work.Quick) resumed = resumed with { EndsAt = work.EndsAt + delay };
                if (work.RestoredFinalFrame) resumed = resumed with { LastPhaseTickAt = work.LastPhaseTickAt + delay };
                if (work.Route.Count > 0 && work.ArrivesAt > paused)
                    resumed = resumed with { DispatchedAt = work.DispatchedAt + delay, ArrivesAt = work.ArrivesAt + delay };
                residenceWorkers[site] = resumed;
            }
        }
        residencesPausedAt = null;
        Observe(now);
    }

    private void MoveResidenceWorker(Tile source, Tile destination)
    {
        if (!residenceWorkers.Remove(source, out var work)) return;
        var previousTarget = work.Target;
        work = work with { Site = destination, Target = ResidenceWorkPoint(destination) };
        residenceWorkers.Add(destination, work);
        if (work.Route.Count == 0 || work.Quick) return;
        var (tile, foot) = WalkingPosition(work.Route, work.Origin, previousTarget,
            Math.Max(0, ResidenceClockMilliseconds - work.DispatchedAt) * 89.4 / 1000);
        DispatchResidence(work, tile, foot, ResidenceClockMilliseconds);
    }

    private bool RestoreResidences()
    {
        foreach (var (site, construction) in building)
        {
            int id = GetStructureId(site);
            if (!UsesBuildingWorker(id))
            {
                if (construction.QuickResidence) return false;
                continue;
            }
            RegisterResidence(site, id);
            var work = StartResidenceClock(residenceWorkers[site], construction.StartedAtMs);
            residenceWorkers[site] = work with { OrderedAt = construction.StartedAtMs, RestoreAt = lastTime + 100,
                Quick = construction.QuickResidence, EndsAt = construction.QuickResidence ? lastTime : work.EndsAt };
        }
        return true;
    }
}
