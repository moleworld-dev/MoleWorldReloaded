using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private sealed class TillingVisit(Tile site, PlowWork order, float frontX, Vector2? origin)
    {
        internal readonly int Key = order.Key, BedId = order.ObjectId;
        internal readonly Tile Site = site;
        internal readonly IReadOnlyList<Tile> Route = order.Route;
        internal readonly Vector2 Target = order.Target;
        internal readonly Vector2? Origin = origin;
        internal readonly bool FaceRight = order.Target.X < frontX;
        internal int Action;
    }

    private readonly Dictionary<int, Walker> tillingActors = [];
    private readonly HashSet<int> activeTilling = [];
    private readonly List<int> finishedTilling = [];
    private readonly List<Tile> pendingTilling = [];

    internal (int Key, Tile Site, int BedId, int Action, Vector2 Position)[] TillingResidents =>
        tillingActors.Values.Select(w =>
        {
            var visit = w.Tilling!;
            return (visit.Key, visit.Site, visit.BedId, visit.Action, w.Position);
        }).ToArray();

    // The original 0.1s hireWorkerToPlawFarm callback also runs while the player has a window open.
    internal void UpdateTilling(ManorScene scene, FarmGame game, DateTimeOffset time)
    {
        if (game.PlowWorkers.Count == 0 && game.FinishingPlows.Count == 0 && tillingActors.Count == 0) return;
        SetResidentScene(scene, game, clock);
        long now = game.PlowsPaused ? game.PlowClockMilliseconds : time.ToUnixTimeMilliseconds();
        pendingTilling.Clear();
        activeTilling.Clear();
        foreach (var (site, order) in game.PlowWorkers)
        {
            if (order.Route.Count != 0 && now < order.EndsAt) activeTilling.Add(order.Key);
            else if (order.Route.Count == 0 && now - order.OrderedAt >= FarmGame.PlowCallMilliseconds) pendingTilling.Add(site);
        }
        foreach (var order in game.FinishingPlows)
            if (now < order.EndsAt) activeTilling.Add(order.Key);
        finishedTilling.Clear();
        foreach (var (key, worker) in tillingActors)
        {
            var visit = worker.Tilling!;
            if (activeTilling.Contains(key)) continue;
            // A hidden scene can pass both arrival and the end of action 11 between rendered frames.
            worker.Position = visit.Target;
            worker.Tilling = null;
            ReturnFieldWorker(worker, scene, game);
            finishedTilling.Add(key);
        }
        foreach (int key in finishedTilling) tillingActors.Remove(key);
        if (!game.PlowsPaused && pendingTilling.Count > 0 && game.AvailableResidentCount > 0)
        {
            FillIdleResidents(scene, game, game.AvailableResidentCount);
            // Preserve purchase order when more than one bed becomes eligible on the same tick.
            pendingTilling.Sort((a, b) => game.PlowWorkers[a].Key.CompareTo(game.PlowWorkers[b].Key));
            foreach (var site in pendingTilling)
            {
                if (walkers.Count == 0 || game.AvailableResidentCount == 0) break;
                var front = scene.BedFoot(site);
                var worker = NearestResidentForField(scene, front)!;
                if (!game.AssignPlowWorker(site, WorkerTile(worker), time, worker.Position)) continue;
                ReleaseWanderer(worker);
                var job = game.PlowWorkers[site];
                worker.Tilling = new(site, job, front.X, worker.Position);
                tillingActors.Add(job.Key, worker);
            }
        }
        foreach (var order in game.PlowWorkers.Values) UpdateWorker(order);
        foreach (var order in game.FinishingPlows) UpdateWorker(order);

        void UpdateWorker(PlowWork order)
        {
            if (order.Route.Count == 0 || now >= order.EndsAt) return;
            if (!tillingActors.TryGetValue(order.Key, out var worker))
            {
                worker = CreateResident(order.Route[0], 0);
                worker.Tilling = new(order.Site, order, scene.BedFoot(order.Site).X, null);
                tillingActors.Add(order.Key, worker);
            }
            else if (worker.Tilling!.Site != order.Site || worker.Tilling.Route != order.Route)
                worker.Tilling = new(order.Site, order, scene.BedFoot(order.Site).X, worker.Position);
            var visit = worker.Tilling!;
            if (now < order.ArrivesAt)
            {
                double elapsed = Math.Max(0, now - order.DispatchedAt) / 1000d;
                visit.Action = ApproachField(scene, worker, order.Route, order.Target, visit.Origin, elapsed, timeFromFoot: true);
            }
            else
            {
                worker.From = worker.To = order.Route[^1];
                worker.Position = order.Target;
                worker.Flip = visit.FaceRight;
                worker.Clock = (now - order.ArrivesAt) / 1000d;
                visit.Action = MoleActions.Till;
            }
        }
    }

    private void DrawTillingResident(DrawingContext g, ASpriteSheet mole, Walker worker, Vector2 at)
    {
        int action = worker.Tilling!.Action;
        mole.Draw(g, action, worker.Clock, at.X, at.Y, 1, worker.Flip, loop: action != MoleActions.Till);
        if (action != MoleActions.Till) DrawWorkerAlarm(g, at + new Vector2(20, -96), worker.Clock, true);
    }

    internal void DrawTillingClock(DrawingContext g, Tile site, Vector2 foot, int artHeight, DateTimeOffset time)
    {
        if (currentGame == null || !currentGame.PlowWorkers.TryGetValue(site, out var order)) return;
        long now = currentGame.PlowsPaused ? currentGame.PlowClockMilliseconds : time.ToUnixTimeMilliseconds();
        double age = (now - order.OrderedAt - FarmGame.PlowCallMilliseconds) / 1000d;
        if (age < 0 || now >= order.ArrivesAt) return;
        DrawPropertyWorkerAlarm(g, foot - new Vector2(0, artHeight * .5f), artHeight, age);
    }

    private void DrawPropertyWorkerAlarm(DrawingContext g, Vector2 basePoint, int parentHeight, double age)
    {
        const double period = .8;
        double step = age / period % 2;
        float rise = (float)(parentHeight * .2 * (step <= 1 ? step : 2 - step));
        DrawWorkerAlarmAt(g, basePoint - new Vector2(0, rise), age, 1, period);
    }
}
