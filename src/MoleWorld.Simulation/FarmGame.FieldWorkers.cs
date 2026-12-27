using System.Numerics;

namespace MoleWorld.Simulation;

public sealed record FieldWork(int Key, int PlantId, long OrderedAt, long DispatchedAt, long ArrivesAt,
    long GrowsAt, long EndsAt, IReadOnlyList<Tile> Route)
{
    public int WorkPoint { get; init; } = -1;
    internal int? PhaseBeforeQuick { get; init; }
    internal bool QuickRipening => PhaseBeforeQuick.HasValue;
}

public sealed partial class FarmGame
{
    private const long NoFieldTime = long.MaxValue;
    private readonly Dictionary<Tile, FieldWork> fieldWorkers = [];
    private int lastFieldKey;
    private long nextFieldTransition = NoFieldTime;
    public IReadOnlyDictionary<Tile, FieldWork> FieldWorkers => fieldWorkers;

    public bool IsFinishingCrop(Tile plot, DateTimeOffset now) =>
        fieldWorkers.TryGetValue(plot, out var job) && job.QuickRipening && job.EndsAt > Math.Max(lastTime, now.ToUnixTimeMilliseconds());

    // Farm.innerupdate: (0x48590) divides the unrounded elapsed time into four stages.
    public int GetCropPhase(Tile plot, DateTimeOffset now)
    {
        if (!crops.TryGetValue(plot, out var crop)) return 0;
        long time = Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        if (fieldWorkers.TryGetValue(plot, out var job) && job.PhaseBeforeQuick is int phase && time < job.EndsAt)
            return phase;
        long start = job?.GrowsAt ?? crop.PlantedAt;
        if (time < start) return -1;
        long duration = GrowTime(crop.PlantId) * 1000L;
        return time - start >= duration ? 4 : (int)((time - start) * 4 / duration);
    }

    private Tile[] FieldFootprint(Tile plot) => Map.Footprint(plot, Item(GetStructureId(plot)), IsFlipped(plot));
    private static Vector2 FieldCenter(Tile tile) => new(30 + 30 * tile.X, 30 + 30 * tile.Y - 15 * (tile.X & 1));

    public IReadOnlyList<Vector2> FieldWorkPoints(Tile plot)
    {
        int id = GetStructureId(plot);
        if (!IsSeedBed(id)) return Array.Empty<Vector2>();
        Vector2 front = FieldCenter(Map.FrontOf(plot)) + new Vector2(0, 15);
        Vector2 a = new(30, -15), b = new(-30, -15);
        int n = Item(id).SizeX;
        Vector2 left = front + n * b, right = front + n * a, back = front + n * (a + b);
        return n == 2 ? [left + a / 3.5f, left + a, back, right + b, right + b / 3.5f, front] :
            [left, left + a, left + 2 * a, back, right + 2 * b, right + b, right, front];
    }

    private static int PickWorkPoint(int id)
    {
        if (id == 2001) return Random.Shared.Next(1, 4) is 1 ? 1 : 3;
        int corner = Random.Shared.Next(7);
        return corner == 3 ? 4 : corner;
    }

    public IReadOnlyList<Tile>? PathToField(Tile from, Tile plot)
    {
        return IsSeedBed(GetStructureId(plot)) ? FieldPath(from, plot, null) : null;
    }

    private IReadOnlyList<Tile>? FieldPath(Tile from, Tile plot, Vector2? workPoint)
    {
        if (!Map.Contains(from) || !UsesResidentPlacement(GetStructureId(plot))) return null;
        var search = new WalkSearch(Map, from, IsWalkBlocked);
        if (!search.TryApproach(FieldFootprint(plot), out var end, out _)) return null;
        if (workPoint is { } point)
        {
            float nearest = float.PositiveInfinity;
            foreach (var edge in FieldEdges(plot))
            {
                float distance = Vector2.DistanceSquared(FieldCenter(edge), point);
                if (distance >= nearest || !search.CanReach(edge)) continue;
                end = edge;
                nearest = distance;
            }
            if (!float.IsFinite(nearest)) return null;
        }
        return Array.AsReadOnly<Tile>([from, .. search.PathTo(end)]);
    }

    private IEnumerable<Tile> FieldEdges(Tile plot)
    {
        Tile[] footprint = FieldFootprint(plot);
        foreach (var tile in footprint)
            foreach (var direction in FarmMap.Directions)
            {
                var edge = FarmMap.Neighbor(tile, direction.X, direction.Y);
                if (!IsWalkBlocked(edge) && Array.IndexOf(footprint, edge) < 0) yield return edge;
            }
    }

    private long FieldGrowthStart(Tile plot, Crop crop) =>
        fieldWorkers.TryGetValue(plot, out var job) ? job.GrowsAt : crop.PlantedAt;

    private FieldWork UnassignedField(int plant, long ordered) =>
        new(++lastFieldKey, plant, ordered, NoFieldTime, NoFieldTime, NoFieldTime, NoFieldTime, Array.Empty<Tile>());

    private void RegisterFieldWorker(Tile plot, int plant, Tile? from, bool defaultWorker)
    {
        var job = UnassignedField(plant, lastTime);
        fieldWorkers.Add(plot, job);
        // Model-only callers without a resident scene can supply the farmer already next to this field.
        if (defaultWorker) from = FieldEdges(plot).Select(t => (Tile?)t).FirstOrDefault();
        if (from.HasValue) TryDispatchFieldWorker(plot, job, from.Value, defaultWorker);
    }

    public bool AssignFieldWorker(Tile plot, Tile from, DateTimeOffset now)
    {
        Observe(now);
        if (!fieldWorkers.TryGetValue(plot, out var job) || job.QuickRipening || job.Route.Count > 0 || AvailableResidentCount == 0 ||
            !TryDispatchFieldWorker(plot, job, from, false)) return false;
        Revision++;
        return true;
    }

    private bool TryDispatchFieldWorker(Tile plot, FieldWork job, Tile from, bool alreadyAtField)
    {
        int point = PickWorkPoint(GetStructureId(plot));
        var target = FieldWorkPoints(plot)[point];
        if (!Map.Contains(from)) return false;
        // FindPath for a booked field worker falls back to its actual work point if its tile path fails.
        IReadOnlyList<Tile> path = alreadyAtField ? Array.AsReadOnly<Tile>([from]) :
            FieldPath(from, plot, target) ?? Array.AsReadOnly<Tile>([from]);
        double distance = (path.Count - 1) * Math.Sqrt(1125) + Vector2.Distance(FieldCenter(path[^1]), target);
        long arrival = alreadyAtField ? lastTime : lastTime + (long)Math.Ceiling(distance * 1000 / 89.4);
        long grows = job.GrowsAt == NoFieldTime ? arrival : job.GrowsAt;
        long ends = grows + 1000L * GrowTime(job.PlantId);
        fieldWorkers[plot] = job with { DispatchedAt = lastTime, ArrivesAt = arrival, GrowsAt = grows, EndsAt = ends, Route = path, WorkPoint = point };
        nextFieldTransition = Math.Min(nextFieldTransition, Math.Min(grows, ends));
        return true;
    }

    // Ordinary snapshots promote only the output image. Application-resign also changes the live field.
    public void SuspendFieldWorkers(DateTimeOffset now)
    {
        Observe(now);
        foreach (var (tile, job) in fieldWorkers.Where(p => p.Value.GrowsAt > lastTime).ToArray())
        {
            var updated = job with { GrowsAt = lastTime, EndsAt = lastTime + GrowTime(job.PlantId) * 1000L };
            if (job.Route.Count > 0) updated = updated with { Route = Array.AsReadOnly<Tile>([job.Route[^1]]), DispatchedAt = lastTime, ArrivesAt = lastTime };
            fieldWorkers[tile] = updated;
            crops[tile] = crops[tile] with { PlantedAt = lastTime, Stage = CropStage.Watered };
            nextFieldTransition = Math.Min(nextFieldTransition, updated.EndsAt);
            Revision++;
        }
    }

    private void MoveFieldWorker(Tile site, FieldWork previous)
    {
        if (previous.QuickRipening) { fieldWorkers[site] = previous; return; }
        // A moving bed retains the same paid crop and resident. Find the resident's last completed tile.
        var work = previous with { Route = Array.Empty<Tile>(), DispatchedAt = NoFieldTime, ArrivesAt = NoFieldTime, WorkPoint = -1 };
        if (previous.GrowsAt > lastTime) work = work with { GrowsAt = NoFieldTime, EndsAt = NoFieldTime };
        fieldWorkers[site] = work;
        if (previous.Route.Count == 0) return;
        long elapsed = Math.Max(0, lastTime - previous.DispatchedAt);
        int step = (int)Math.Min(previous.Route.Count - 1, Math.Floor(elapsed * 89.4 / (Math.Sqrt(1125) * 1000)));
        TryDispatchFieldWorker(site, work, previous.Route[step], false);
    }

    private void AdvanceFieldWorkers()
    {
        if (lastTime < nextFieldTransition) return;
        nextFieldTransition = NoFieldTime;
        List<Tile>? finished = null;
        foreach (var (tile, job) in fieldWorkers)
        {
            if (job.GrowsAt > lastTime)
            {
                nextFieldTransition = Math.Min(nextFieldTransition, job.GrowsAt);
                continue;
            }
            if (crops.TryGetValue(tile, out var crop) && (crop.Stage != CropStage.Watered || crop.PlantedAt != job.GrowsAt))
            {
                crops[tile] = crop with { Stage = CropStage.Watered, PlantedAt = job.GrowsAt };
                Revision++;
            }
            if (lastTime >= job.EndsAt) (finished ??= []).Add(tile);
            else nextFieldTransition = Math.Min(nextFieldTransition, job.EndsAt);
        }
        if (finished == null) return;
        foreach (var tile in finished) fieldWorkers.Remove(tile);
        Revision++;
    }

    private void InitializeFieldWorkers(long timestamp)
    {
        // Seed the attendant beside each still-growing crop in the authored starting estate.
        foreach (var (site, crop) in crops)
        {
            long ends = crop.PlantedAt + GrowTime(crop.PlantId) * 1000L;
            if (ends <= timestamp || !IsSeedBed(GetStructureId(site))) continue;
            var job = UnassignedField(crop.PlantId, crop.PlantedAt) with { GrowsAt = crop.PlantedAt, EndsAt = ends };
            fieldWorkers.Add(site, job);
            nextFieldTransition = Math.Min(nextFieldTransition, ends);
        }
    }
}
