using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private sealed class FieldVisit(Tile site, FieldWork order, IReadOnlyList<Vector2> points, Vector2? origin)
    {
        internal readonly int Key = order.Key, PlantId = order.PlantId;
        internal readonly Tile Site = site;
        internal readonly IReadOnlyList<Vector2> Points = points;
        internal readonly Vector2? Origin = origin;
        internal readonly Random Motion = new(order.Key);
        internal int Index, Destination, NextIndex, Action;
        internal double Start, End, Walked;
        internal bool Watering, ViaFront;
        internal long CareStarted = long.MinValue;
        internal double? DispatchSeconds;
    }

    private readonly Dictionary<Tile, Walker> fieldActors = [];
    private readonly List<Tile> releasedFields = [];
    private readonly Dictionary<int, Walker> movedFieldWorkers = [];
    private Walker? selectedFieldWorker;
    private readonly Queue<Walker> batchFieldWorkers = [];
    private Tile? selectedFieldSite;
    private double nextFieldRetry;
    private int previousFieldKey, idleAtFieldRetry;

    internal (int Key, Tile Site, int PlantId, int Action, Vector2 Position)[] FieldResidents =>
        fieldActors.Values.Select(w =>
        {
            var visit = w.Field!;
            return (visit.Key, visit.Site, visit.PlantId, visit.Action, w.Position);
        }).ToArray();

    internal Tile? SelectFieldWorker(FarmGame game, Tile site)
    {
        selectedFieldSite = site;
        selectedFieldWorker = null;
        if (game != currentGame || currentScene == null || walkers.Count == 0 || game.AvailableResidentCount == 0 ||
            !FarmGame.IsSeedBed(game.GetStructureId(site))) return null;
        // ActorManager.findNearestActor prefers the field's native map zone, then Manhattan distance.
        // Path availability is separate: FindWorkTask can still move directly to a booked field.
        Vector2 target = game.FieldWorkPoints(site)[^1];
        selectedFieldWorker = NearestResidentForField(currentScene, target);
        return selectedFieldWorker == null ? null : WorkerTile(selectedFieldWorker);
    }

    private Walker? NearestResidentForField(ManorScene scene, Vector2 target)
    {
        int zone = FieldZone(scene.Pick(target));
        return walkers.MinBy(w => (FieldZone(scene.Pick(w.Position)) != zone,
            Math.Abs(w.Position.X - target.X) + Math.Abs(w.Position.Y - target.Y)));
    }

    internal void BeginBatchFieldWorkers(FarmGame game)
    {
        batchFieldWorkers.Clear();
        if (currentGame != game || currentScene == null) return;
        // BuildingView.updatePlantFarm orders the available actor list once in Cocos world coordinates.
        int height = currentScene.PixelHeight;
        foreach (var worker in walkers.OrderByDescending(w => Math.Abs(w.Position.X) + Math.Abs(height - w.Position.Y)))
            batchFieldWorkers.Enqueue(worker);
    }

    internal Tile? SelectBatchFieldWorker(FarmGame game, Tile site)
    {
        selectedFieldSite = site;
        selectedFieldWorker = currentGame == game && batchFieldWorkers.TryDequeue(out var worker) ? worker : null;
        return selectedFieldWorker == null ? null : WorkerTile(selectedFieldWorker);
    }

    internal void BindFieldWorker(FarmGame game, Tile site)
    {
        if (game != currentGame || !game.FieldWorkers.TryGetValue(site, out var order) || order.Route.Count == 0) return;
        if (fieldActors.TryGetValue(site, out var bound))
        {
            if (bound.Field!.Key == order.Key) return;
            ReturnFieldWorker(bound, currentScene!, game);
            fieldActors.Remove(site);
        }
        Walker? worker = selectedFieldSite == site ? selectedFieldWorker : null;
        selectedFieldSite = null;
        selectedFieldWorker = null;
        if (worker == null || WorkerTile(worker) != order.Route[0] || !ReleaseWanderer(worker)) return;
        worker.Field = new(site, order, game.FieldWorkPoints(site), worker.Position);
        fieldActors[site] = worker;
    }

    private void ClearFieldResidents()
    {
        fieldActors.Clear();
        movedFieldWorkers.Clear();
        batchFieldWorkers.Clear();
        selectedFieldWorker = null;
        selectedFieldSite = null;
        nextFieldRetry = 0;
        previousFieldKey = idleAtFieldRetry = 0;
    }

    private void UpdateFieldResidents(ManorScene scene, FarmGame game, DateTimeOffset time, ASpriteSheet mole)
    {
        if (fieldActors.Count == 0 && game.FieldWorkers.Count == 0) return;
        long now = time.ToUnixTimeMilliseconds();
        releasedFields.Clear();
        movedFieldWorkers.Clear();
        foreach (var (site, walker) in fieldActors)
        {
            if (game.FieldWorkers.TryGetValue(site, out var order) && order.Key == walker.Field!.Key &&
                order.Route.Count > 0 && now < order.EndsAt)
                continue;
            int oldKey = walker.Field!.Key;
            if (game.FieldWorkers.Values.Any(job => job.Key == oldKey && job.Route.Count > 0 && now < job.EndsAt))
                movedFieldWorkers.Add(oldKey, walker);
            else ReturnFieldWorker(walker, scene, game);
            releasedFields.Add(site);
        }
        foreach (var site in releasedFields) fieldActors.Remove(site);

        RetryWaitingField(game, time);
        foreach (var (site, order) in game.FieldWorkers)
        {
            if (order.Route.Count == 0 || now >= order.EndsAt) continue;
            if (!fieldActors.TryGetValue(site, out var worker))
            {
                // Moving a planted bed retains its worker; a restored order brings its own worker from disk.
                bool moved = movedFieldWorkers.TryGetValue(order.Key, out worker);
                worker ??= CreateResident(order.Route[0], 0);
                worker.Field = new(site, order, game.FieldWorkPoints(site), moved ? worker.Position : null);
                fieldActors.Add(site, worker);
            }
            UpdateFieldWorker(worker, scene, order, now, mole.DurationSeconds(MoleActions.Water));
        }
    }

    private void RetryWaitingField(FarmGame game, DateTimeOffset now)
    {
        if (walkers.Count == 0 || game.FieldWorkers.Values.All(o => o.Route.Count != 0)) return;
        int free = game.AvailableResidentCount;
        if (free == 0) { idleAtFieldRetry = 0; return; }
        if (clock < nextFieldRetry && free <= idleAtFieldRetry) return;
        idleAtFieldRetry = free;
        var pending = game.FieldWorkers.Where(p => p.Value.Route.Count == 0)
            .MinBy(p => (p.Value.Key <= previousFieldKey, p.Value.Key));
        previousFieldKey = pending.Value.Key;
        nextFieldRetry = clock + 1;
        if (SelectFieldWorker(game, pending.Key) is not {} from || !game.AssignFieldWorker(pending.Key, from, now)) return;
        BindFieldWorker(game, pending.Key);
        nextFieldRetry = clock + .2;
    }

    private static void UpdateFieldWorker(Walker worker, ManorScene scene, FieldWork order, long now, double waterTime)
    {
        var visit = worker.Field!;
        var route = order.Route;
        int workPoint = order.WorkPoint;
        Vector2 station = visit.Points[workPoint];
        if (now < order.ArrivesAt)
        {
            double elapsed = Math.Max(0, now - order.DispatchedAt) / 1000d;
            visit.Action = ApproachField(scene, worker, route, station, visit.Origin, elapsed);
            visit.DispatchSeconds = elapsed;
            return;
        }
        worker.From = worker.To = route[^1];
        worker.Progress = 0;
        visit.DispatchSeconds = null;
        double seconds = (now - order.ArrivesAt) / 1000d;
        if (visit.CareStarted != order.ArrivesAt)
        {
            visit.CareStarted = order.ArrivesAt;
            visit.Index = workPoint;
            visit.Destination = 0;
            visit.Start = visit.Walked = 0;
            visit.ViaFront = workPoint == visit.Points.Count - 2;
            if (workPoint == 0) StartWatering(visit, waterTime);
            else StartFieldStep(visit);
        }
        while (seconds >= visit.End)
        {
            visit.Start = visit.End;
            if (visit.Watering)
                StartWalkingRoundField(visit);
            else
            {
                visit.Index = visit.NextIndex;
                if (visit.Index == visit.Destination) StartWatering(visit, waterTime);
                else StartFieldStep(visit);
            }
        }
        worker.Clock = seconds - visit.Start;
        if (visit.Watering)
        {
            worker.Position = visit.Points[visit.Index];
            visit.Action = MoleActions.Water;
            worker.Flip = visit.Index <= 2;
        }
        else
        {
            var from = visit.Points[visit.Index];
            var to = visit.Points[visit.NextIndex];
            worker.Position = Vector2.Lerp(from, to, (float)(worker.Clock / (visit.End - visit.Start)));
            Face(worker, to - from);
            visit.Action = worker.Back ? MoleActions.WalkBack : MoleActions.WalkFront;
        }
    }

    private static int ApproachField(ManorScene scene, Walker worker, IReadOnlyList<Tile> route, Vector2 station,
        Vector2? origin, double elapsed, bool timeFromFoot = false)
    {
        double step = new Vector2(scene.TileWidth * .5f, scene.TileHeight * .5f).Length();
        double distance = elapsed * 89.4;
        Vector2 cell = scene.Center(route[0]);
        Vector2 from = origin ?? cell;
        Vector2 to = route.Count == 1 ? station : scene.Center(route[1]);
        double length = Vector2.Distance(timeFromFoot ? from : cell, to);
        int segment = 0;
        if (route.Count > 1 && distance >= length)
        {
            distance -= length;
            segment = Math.Min(1 + (int)(distance / step), route.Count - 1);
            distance -= (segment - 1) * step;
            from = scene.Center(route[segment]);
            to = segment + 1 < route.Count ? scene.Center(route[segment + 1]) : station;
            length = Vector2.Distance(from, to);
        }
        worker.From = route[segment];
        worker.To = segment + 1 < route.Count ? route[segment + 1] : worker.From;
        float fraction = length > 0 ? (float)Math.Clamp(distance / length, 0, 1) : 1;
        worker.Position = Vector2.Lerp(from, to, fraction);
        Face(worker, to - from);
        worker.Clock = elapsed;
        return worker.Back ? MoleActions.WalkBack : MoleActions.WalkFront;
    }

    private static void StartWatering(FieldVisit visit, double duration)
    {
        // PlantingTask.executeTask counts the time spent moving between watering positions.
        double left = ManorCatalog.Default.FindItem(visit.PlantId)!.BuildSeconds - visit.Walked;
        int limit = Math.Min(20, (int)(2 * left / (3 * duration)));
        if (limit == 0) { StartWalkingRoundField(visit); return; }
        int repeats = limit < 0 ? 1 : visit.Motion.Next(1, limit + 1);
        visit.Watering = true;
        visit.End = visit.Start + duration * repeats;
    }

    private static void StartWalkingRoundField(FieldVisit visit)
    {
        int count = visit.Points.Count, half = count / 2;
        visit.Destination = visit.Index >= half - 1 ? visit.Motion.Next(half - 1) : visit.Motion.Next(half, count - 1);
        visit.ViaFront = visit.Index == count - 2 && visit.Destination == 0;
        StartFieldStep(visit);
    }

    private static void StartFieldStep(FieldVisit visit)
    {
        visit.NextIndex = visit.ViaFront ? (visit.Index + 1) % visit.Points.Count :
            visit.Index + Math.Sign(visit.Destination - visit.Index);
        double seconds = Vector2.Distance(visit.Points[visit.Index], visit.Points[visit.NextIndex]) / 44.7;
        visit.Watering = false;
        visit.Walked += seconds;
        visit.End = visit.Start + seconds;
    }

    private void ReturnFieldWorker(Walker worker, ManorScene scene, FarmGame game)
    {
        Tile closest = scene.Pick(worker.Position - new Vector2(0, scene.TileHeight * .5f));
        if (game.IsWalkBlocked(closest))
        {
            // The authored path around a bed runs along its outline, between its occupied and walkable cells.
            Tile fallback = game.IsWalkBlocked(worker.From) ? NearestWalkableGround(game, closest) : worker.From;
            var nearest = fallback;
            float distance = Vector2.DistanceSquared(worker.Position, scene.ActorFoot(fallback));
            for (int dx = -2; dx <= 2; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                Tile tile = new(closest.X + dx, closest.Y + dy);
                float candidate = Vector2.DistanceSquared(worker.Position, scene.ActorFoot(tile));
                if (candidate >= distance || game.IsWalkBlocked(tile)) continue;
                nearest = tile; distance = candidate;
            }
            closest = nearest;
        }
        worker.From = worker.To = closest;
        worker.BornAt = null;
        worker.Field = null;
        worker.WanderRoute.Clear();
        worker.ReturnFromField = worker.Position;
        worker.Clock = worker.Progress = worker.Steps = 0;
        worker.Pause = .5;
        walkers.Add(worker);
    }

    private static bool WalkOffField(Walker worker, ManorScene scene, FarmGame game, double dt)
    {
        Vector2 start = worker.ReturnFromField!.Value;
        Vector2 target = scene.ActorFoot(worker.From);
        float distance = Vector2.Distance(start, target);
        if (!game.IsWalkBlocked(worker.From) && distance > 0)
        {
            worker.Clock += dt;
            float fraction = (float)Math.Min(1, worker.Clock * 44.7 / distance);
            worker.Position = Vector2.Lerp(start, target, fraction);
            Face(worker, target - start);
            if (fraction < 1) return true;
        }
        worker.ReturnFromField = null;
        return false;
    }

    private void DrawFieldResident(DrawingContext g, ASpriteSheet mole, Walker worker, Vector2 at)
    {
        var visit = worker.Field!;
        mole.Draw(g, visit.Action, worker.Clock, at.X, at.Y, 1, worker.Flip);
        if (visit.DispatchSeconds is {} seconds) DrawWorkerAlarm(g, at + new Vector2(20, -96), seconds, true);
    }
}
