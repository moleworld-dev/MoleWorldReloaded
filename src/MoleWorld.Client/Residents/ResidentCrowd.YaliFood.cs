using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;
using System.Numerics;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private const int EatFoodAction = 8;
    private sealed class FoodVisit(BedView bed, int item, Walker worker, Stack<Tile> path, Vector2 destination)
    {
        internal readonly BedView Bed = bed;
        internal readonly int Item = item;
        internal readonly Walker Worker = worker;
        internal readonly Stack<Tile> Path = path;
        internal readonly Vector2 Destination = destination;
        internal double Age;
        internal bool PerformingAction;
        internal double? InteractionEnds;
        internal int? BlowingAction;
        internal ParticleSystem? Emitter;
        internal int Action => Item switch
        {
            FarmGame.SnowballId => 20,
            FarmGame.WaterBallId => 22,
            _ when FarmGame.IsResidentCopter(Item) => 13,
            _ => EatFoodAction
        };
    }

    private readonly Dictionary<Tile, FoodVisit> foodVisits = [];
    private readonly Dictionary<Tile, (int Item, double Seen)> foodArrivals = [];
    private BedView[]? foodLayout;
    private BedView[] foodSites = [];
    private ParticleRenderer? blowingRenderer;
    internal Action<CatalogItem>? PlayDecorationSound { get; set; }
    internal Func<FarmGame, Tile, double, double?>? PlayResidentDecoration { get; set; }
    internal Action<FarmGame, Tile>? CancelResidentDecoration { get; set; }

    internal bool CallResidentToDecoration(ManorScene scene, FarmGame game, BedView bed, DateTimeOffset now)
    {
        if (game != currentGame || foodVisits.ContainsKey(bed.Tile) || game.AvailableResidentCount == 0) return false;
        int item = game.GetStructureId(bed.Tile);
        if (!FarmGame.UsesResidentFlag(item) || !(game.IsCopterWaiting(bed.Tile) || game.IsProductionReady(bed.Tile, now))) return false;
        int zone = FieldZone(scene.Pick(bed.Foot));
        foreach (var worker in walkers.OrderBy(w => FieldZone(scene.Pick(w.Position)) != zone)
                     .ThenBy(w => Math.Abs(w.Position.X - bed.Foot.X) + Math.Abs(w.Position.Y - bed.Foot.Y)))
        {
            Tile from = WorkerTile(worker);
            if (game.PathToResidentFood(from, bed.Tile) is not {} path) continue;
            if (!game.TryCallResidentToDecoration(bed.Tile, now)) return false;
            StartObjectApproach(scene, game, bed, item, worker, from, path);
            return true;
        }
        return false;
    }

    internal (Tile Site, int Item, int? Action, Vector2 Position)[] YaliFoodResidents => foodVisits.Values
        .Select(visit => (visit.Bed.Tile, visit.Item, visit.BlowingAction ?? (visit.PerformingAction ? (int?)visit.Action : null), visit.Worker.Position)).ToArray();

    private void ClearYaliFoodWorkers(FarmGame game)
    {
        foreach (Tile site in foodVisits.Keys) game.ReleaseResidentFoodWorker(site);
        foodVisits.Clear();
        foodArrivals.Clear();
        foodLayout = null;
        foodSites = [];
    }

    private void UpdateYaliFood(ManorScene scene, FarmGame game, ASpriteSheet mole, BedView[] sites, double elapsed, double dt,
        bool dispatch, Action<int> sound, Action<Vector2, int> reward, ManorContent content)
    {
        if (!ReferenceEquals(sites, foodLayout))
        {
            foodLayout = sites;
            foodSites = sites.Where(site => FarmGame.IsResidentBall(game.GetStructureId(site.Tile)) ||
                ManorCatalog.Default.FindItem(game.GetStructureId(site.Tile))?.IsResidentFood == true).ToArray();
            foreach (Tile tile in foodArrivals.Keys.Where(tile => foodSites.All(site => site.Tile != tile)).ToArray())
                foodArrivals.Remove(tile);
        }

        foreach (var visit in foodVisits.Values.ToArray())
        {
            Tile site = visit.Bed.Tile;
            bool ball = FarmGame.IsResidentBall(visit.Item);
            if (!(ball && visit.PerformingAction) && (game.GetStructureId(site) != visit.Item || site == previewFurniture))
            {
                if (visit.InteractionEnds.HasValue) CancelResidentDecoration?.Invoke(game, site);
                ReturnYaliFoodWorker(game, visit);
                continue;
            }
            if (!dispatch) continue;
            var worker = visit.Worker;
            visit.Age += dt;
            if (FarmGame.UsesResidentFlag(visit.Item) && visit.Age < .1) continue;
            worker.Clock += dt;
            if (visit.BlowingAction.HasValue)
            {
                if (worker.Clock >= 4) ReturnYaliFoodWorker(game, visit);
                else UpdateBlowing(visit, mole, content, dt);
                continue;
            }
            if (visit.InteractionEnds is double end)
            {
                if (clock >= end) ReturnYaliFoodWorker(game, visit);
                continue;
            }
            if (visit.PerformingAction)
            {
                if (FarmGame.IsResidentCopter(visit.Item))
                {
                    UpdateCopterFlight(game, visit, dt);
                    continue;
                }
                if (worker.Clock < mole.DurationSeconds(visit.Action)) continue;
                if (!ball && game.TryEatResidentFood(site, visit.Item, out int experience)) reward(visit.Bed.Foot, experience);
                ReturnYaliFoodWorker(game, visit);
                continue;
            }
            if (AdvanceFoodApproach(visit, scene, game, dt)) continue;
            if (visit.Path.Count != 0)
            {
                ReturnYaliFoodWorker(game, visit);
                continue;
            }
            if (FarmGame.IsBlowingDecoration(visit.Item))
            {
                visit.BlowingAction = MoleActions.Blow;
                worker.Clock = 0;
                worker.Flip = true;
                continue;
            }
            if (FarmGame.IsResidentDecoration(visit.Item))
            {
                visit.InteractionEnds = PlayResidentDecoration?.Invoke(game, site, clock);
                if (!visit.InteractionEnds.HasValue) ReturnYaliFoodWorker(game, visit);
                continue;
            }
            if (ball && !ThrowBall(game, visit.Bed, visit.Item))
            {
                ReturnYaliFoodWorker(game, visit);
                continue;
            }
            visit.PerformingAction = true;
            worker.Clock = 0;
            if (ball) worker.Flip = true;
            else if (!FarmGame.IsResidentCopter(visit.Item)) sound(112);
        }

        if (!dispatch) return;
        foreach (var bed in foodSites)
        {
            int item = game.GetStructureId(bed.Tile);
            bool ball = FarmGame.IsResidentBall(item);
            if (item == 0 || foodVisits.ContainsKey(bed.Tile) || bed.Tile == previewFurniture) continue;
            if (!foodArrivals.TryGetValue(bed.Tile, out var arrival) || arrival.Item != item)
                foodArrivals[bed.Tile] = arrival = (item, elapsed);
            if (elapsed - arrival.Seen < (ball ? 10 : .1)) continue;
            if (ball) foodArrivals[bed.Tile] = (item, double.PositiveInfinity);
            if (game.AvailableResidentCount == 0) continue;
            var nearest = ball ? NearestResidentForField(scene, bed.Foot) : null;
            foreach (var worker in walkers.OrderBy(worker => worker != nearest).ThenBy(worker => Vector2.DistanceSquared(worker.Position, bed.Foot)))
            {
                Tile from = WorkerTile(worker);
                if (game.PathToResidentFood(from, bed.Tile) is not {} path) continue;
                if (!game.TryAssignResidentFoodWorker(bed.Tile, item)) break;
                if (ball)
                    foreach (var other in walkers)
                        if (other.Visit?.Bed.Tile == bed.Tile && other.Visit.Phase != RestPhase.Playing)
                        {
                            other.Visit = null;
                            if (other != worker) other.ReturnFromField = other.Position;
                        }
                StartObjectApproach(scene, game, bed, item, worker, from, path);
                break;
            }
        }
    }

    private void StartObjectApproach(ManorScene scene, FarmGame game, BedView bed, int item, Walker worker, Tile from, Stack<Tile> path)
    {
        worker.From = worker.To = from;
        ReleaseWanderer(worker);
        worker.BornAt = null;
        worker.Clock = worker.Progress = 0;
        worker.Position = scene.Center(from);
        Vector2 destination = game.ResidentObjectCorner(bed.Tile) is {} corner ? scene.ActorFoot(corner) : bed.Foot;
        foodVisits.Add(bed.Tile, new(bed, item, worker, path, destination));
    }

    private static bool AdvanceFoodApproach(FoodVisit visit, ManorScene scene, FarmGame game, double dt)
    {
        var worker = visit.Worker;
        if (worker.From == worker.To && visit.Path.TryPeek(out Tile next))
        {
            if (game.IsWalkBlocked(next)) return false;
            worker.To = visit.Path.Pop();
            Face(worker, scene.Center(worker.To) - worker.Position);
        }
        Vector2 start = scene.Center(worker.From);
        Vector2 target = worker.From == worker.To ? visit.Destination : scene.Center(worker.To);
        float distance = Vector2.Distance(start, target);
        worker.Progress = distance == 0 ? 1 : Math.Min(1, worker.Progress + dt * 44.7 / distance);
        worker.Position = Vector2.Lerp(start, target, (float)worker.Progress);
        if (worker.Progress < 1) return true;
        if (worker.From == worker.To) return false;
        worker.From = worker.To;
        worker.Progress = 0;
        Face(worker, visit.Destination - worker.Position);
        return true;
    }

    private void ReturnYaliFoodWorker(FarmGame game, FoodVisit visit)
    {
        Tile site = visit.Bed.Tile;
        foodVisits.Remove(site);
        game.ReleaseResidentFoodWorker(site);
        var worker = visit.Worker;
        worker.To = worker.From;
        worker.Clock = worker.Progress = 0;
        worker.WanderRoute.Clear();
        worker.ReturnFromField = worker.Position;
        worker.Pause = .45;
        walkers.Add(worker);
    }

    private bool DrawYaliFoodWorker(DrawingContext g, ASpriteSheet mole, Walker worker, Vector2 at)
    {
        foreach (var visit in foodVisits.Values)
        {
            if (visit.Worker != worker) continue;
            if (visit.InteractionEnds.HasValue) return true;
            if (visit.BlowingAction is int pose)
            {
                double age = pose == MoleActions.Blow ? worker.Clock : worker.Clock - mole.DurationSeconds(MoleActions.Blow);
                mole.Draw(g, pose, age, at.X, at.Y, 1, worker.Flip, loop: pose == MoleActions.IdleFront);
                return true;
            }
            int action = visit.PerformingAction ? visit.Action : worker.Back ? MoleActions.WalkBack : MoleActions.WalkFront;
            mole.Draw(g, action, worker.Clock, at.X, at.Y, 1, worker.Flip, loop: !visit.PerformingAction);
            if (!visit.PerformingAction) DrawWorkerAlarm(g, at + new Vector2(20, -96), visit.Age, true);
            return true;
        }
        return false;
    }

    internal bool HidesYaliFood(Tile site) => foodVisits.GetValueOrDefault(site)?.PerformingAction == true;

    internal bool HasResidentCall(Tile site) => foodVisits.ContainsKey(site);
    internal int BlowingParticleCount(Tile site) => foodVisits.GetValueOrDefault(site)?.Emitter?.Count ?? 0;

    private void UpdateBlowing(FoodVisit visit, ASpriteSheet mole, ManorContent content, double dt)
    {
        double age = visit.Worker.Clock;
        if (age >= mole.DurationSeconds(MoleActions.Blow)) visit.BlowingAction = MoleActions.IdleFront;
        if (age < 1) return;
        if (visit.Emitter == null)
        {
            string effect = visit.Item == FarmGame.DandelionId ? "Dandelion" : "BlowingBubbles";
            visit.Emitter = new ParticleSystem(content.Particle(effect), (uint)random.Next(1, int.MaxValue))
                { PositionType = ParticlePositionType.Grouped };
            PlayDecorationSound?.Invoke(ManorCatalog.Default.FindItem(visit.Item)!);
        }
        visit.Emitter.Update((float)Math.Min(dt, age - 1));
    }

    internal void DrawBlowingParticles(DrawingContext g, ManorContent content, Tile site, Rect body)
    {
        if (foodVisits.GetValueOrDefault(site) is not { Emitter: { Count: > 0 } particles } visit) return;
        blowingRenderer ??= new(g.Context);
        // The iPad emitter is a child of the object, centered ten pixels below its top edge.
        var transform = Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(body.X + body.Width * .5f, body.Y + 10);
        string texture = visit.Item == FarmGame.DandelionId ? "DandelionTexture" : "BlowingBubblesTexture";
        blowingRenderer.Draw(g, particles, content.Picture(texture), transform);
    }

    internal void DrawYaliFoodClock(DrawingContext g, Tile site, Vector2 top)
    {
        if (foodVisits.GetValueOrDefault(site) is { PerformingAction: false, InteractionEnds: null, BlowingAction: null } visit)
            DrawWorkerAlarm(g, top, visit.Age, false);
    }
}
