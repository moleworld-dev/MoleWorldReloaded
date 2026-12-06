using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private enum RestPhase { Approach, ToDoor, Enter, Changing, Resting, Playing, Leave, ToFloor }

    private sealed class RestVisit(BedView bed, CatalogItem item, int slot, bool flipped, Stack<Tile> path)
    {
        internal readonly BedView Bed = bed;
        internal readonly CatalogItem Item = item;
        internal readonly bool Flipped = flipped;
        internal readonly int Slot = slot;
        internal readonly Stack<Tile> Path = path;
        internal RestPhase Phase;
        internal Vector2 Target, Pose, Edge, Door, Destination, Start;
        internal float Depth;
        internal bool PoseFlipped;
        internal double Time, CrossingTime;
        internal int PoseAction;
        internal int? Action => Phase is RestPhase.Resting or RestPhase.Playing ? PoseAction : null;
        internal bool Moving => Phase is RestPhase.ToDoor or RestPhase.Enter or RestPhase.Leave or RestPhase.ToFloor;
        internal bool CanGreet => Phase == RestPhase.Approach || Item.Field("rest_place") == 8 &&
            (Phase is RestPhase.ToDoor or RestPhase.Enter || Phase == RestPhase.Changing && Time < .5);
    }

    private BedView[]? furnitureLayout;
    private Tile? previewFurniture;
    private readonly List<(BedView Bed, CatalogItem Item)> furniture = [];
    private readonly List<(BedView Bed, CatalogItem Item)> communalFurniture = [];
    private readonly List<(BedView Bed, CatalogItem Item)> balls = [];
    private readonly Dictionary<Tile, (double Start, bool Flipped)> springCurtains = [];

    internal IEnumerable<(Tile Site, int? Action, Vector2 Position)> RestActivity =>
        walkers.Where(w => w.Visit != null).Select(w => (w.Visit!.Bed.Tile, w.Visit.Action, w.Position));

    private void RefreshFurniture(FarmGame game, BedView[] sites)
    {
        if (ReferenceEquals(sites, furnitureLayout)) return;
        furnitureLayout = sites;
        furniture.Clear();
        communalFurniture.Clear();
        balls.Clear();
        foreach (var site in springCurtains.Keys.ToArray())
            if (game.GetStructureId(site) != FarmGame.VacationSpringId || game.IsFlipped(site) != springCurtains[site].Flipped ||
                clock - springCurtains[site].Start >= 1.6) springCurtains.Remove(site);
        foreach (BedView bed in sites)
        {
            var item = ManorCatalog.Default.FindItem(game.GetStructureId(bed.Tile));
            if (item != null && FarmGame.IsResidentBall(item.Id)) balls.Add((bed, item));
            if (item == null || FarmGame.ResidentFurnitureCapacity(item) == 0) continue;
            (item.Field("rest_place") == 8 ? communalFurniture : furniture).Add((bed, item));
        }
    }

    private bool TryBeginRest(Walker walker, FarmGame game)
    {
        if (canPickUpBall)
            foreach (var (bed, item) in balls)
            {
                if (previewFurniture == bed.Tile || game.GetStructureId(bed.Tile) != item.Id || foodVisits.ContainsKey(bed.Tile) ||
                    walkers.Any(w => w.Visit?.Bed.Tile == bed.Tile)) continue;
                if (game.PathToResidentFood(walker.From, bed.Tile) is not {} path) continue;
                walker.Visit = new(bed, item, 0, game.IsFlipped(bed.Tile), path);
                return true;
            }
        if (furniture.Count + communalFurniture.Count == 0) return false;
        int roll = random.Next(100);
        if (roll < 20) return false;
        bool communal = roll >= 60;
        var candidates = communal ? communalFurniture : furniture;
        int first = communal && candidates.Count > 1 ? random.Next(candidates.Count) : 0;
        for (int index = 0; index < candidates.Count; index++)
        {
            var (bed, item) = candidates[(first + index) % candidates.Count];
            if (previewFurniture == bed.Tile || game.GetLand(bed.Tile) != LandStage.Ready) continue;
            for (int slot = 0; slot < FarmGame.ResidentFurnitureCapacity(item); slot++)
            {
                if (walkers.Any(w => w.Visit is {} v && v.Bed.Tile == bed.Tile && v.Slot == slot)) continue;
                if (game.PathToResidentFurniture(walker.From, bed.Tile, slot) is not {} path) continue;
                walker.Visit = new(bed, item, slot, game.IsFlipped(bed.Tile), path);
                return true;
            }
        }
        return false;
    }

    private bool UpdateRest(Walker walker, ManorScene scene, FarmGame game, ASpriteSheet actor, double dt)
    {
        RestVisit visit = walker.Visit!;
        walker.Clock += dt;
        if (visit.Phase == RestPhase.Playing)
        {
            if (walker.Clock >= actor.DurationSeconds(visit.PoseAction))
            {
                walker.Visit = null;
                walker.ReturnFromField = walker.Position;
            }
            return true;
        }
        if (visit.Phase == RestPhase.Approach)
        {
            if (walker.From == walker.To)
            {
                if (visit.Path.TryPop(out Tile next))
                {
                    if (game.IsWalkBlocked(next)) { walker.Visit = null; return false; }
                    walker.To = next;
                    Face(walker, scene.Center(next) - scene.Center(walker.From));
                }
                else
                {
                    PlaceRestPose(visit, scene, walker.From);
                    if (Vector2.DistanceSquared(visit.Edge, visit.Door) > .01f)
                        BeginRestStep(walker, visit, RestPhase.ToDoor, visit.Door);
                    else BeginRestStep(walker, visit, RestPhase.Enter, visit.Target);
                }
            }
            if (walker.From != walker.To)
            {
                Vector2 from = scene.ActorFoot(walker.From), to = scene.ActorFoot(walker.To);
                walker.Progress = Math.Min(1, walker.Progress + dt * ResidentWalkSpeed / Vector2.Distance(from, to));
                walker.Position = Vector2.Lerp(from, to, (float)walker.Progress);
                if (walker.Progress >= 1) { walker.From = walker.To; walker.Progress = 0; }
                return true;
            }
        }
        if (visit.Phase == RestPhase.Resting)
        {
            visit.Time -= dt;
            if (visit.Time > 0) return true;
            if (visit.Item.Id == FarmGame.VacationSpringId) walker.Position = visit.Door;
            else if (visit.Item.Id != FarmGame.ReadingMatId) walker.Position = visit.Target;
            BeginRestStep(walker, visit, RestPhase.Leave, visit.Door);
        }
        if (visit.Phase == RestPhase.Changing)
        {
            double previous = visit.Time;
            visit.Time += dt;
            if (previous < .5 && visit.Time >= .5)
                springCurtains[visit.Bed.Tile] = (clock - (visit.Time - .5), visit.Flipped);
            if (visit.Time >= 3) BeginFurniturePose(walker, visit, actor);
            return true;
        }
        visit.Time += dt;
        float progress = (float)Math.Min(1, visit.Time / visit.CrossingTime);
        walker.Position = Vector2.Lerp(visit.Start, visit.Destination, progress);
        if (progress < 1) return true;
        switch (visit.Phase)
        {
            case RestPhase.ToDoor:
                BeginRestStep(walker, visit, RestPhase.Enter, visit.Target);
                break;
            case RestPhase.Enter when FarmGame.IsResidentBall(visit.Item.Id):
                if (ThrowBall(game, visit.Bed, visit.Item.Id))
                {
                    visit.Phase = RestPhase.Playing;
                    visit.PoseAction = visit.Item.Id == FarmGame.SnowballId ? 20 : 19;
                    walker.Clock = 0;
                    walker.Flip = true;
                }
                else walker.Visit = null;
                break;
            case RestPhase.Enter when visit.Item.Id == FarmGame.VacationSpringId:
                visit.Phase = RestPhase.Changing;
                visit.Time = 0;
                break;
            case RestPhase.Enter:
                BeginFurniturePose(walker, visit, actor);
                break;
            case RestPhase.Leave when visit.Door != visit.Edge:
                BeginRestStep(walker, visit, RestPhase.ToFloor, visit.Edge);
                break;
            default:
                walker.Visit = null;
                walker.Pause = .5;
                break;
        }
        return true;
    }

    private bool CanContinueRest(Walker walker, RestVisit visit, FarmGame game)
    {
        if (visit.Phase == RestPhase.Playing) return true;
        Tile site = visit.Bed.Tile;
        return site != previewFurniture && game.GetLand(site) == LandStage.Ready &&
            game.GetStructureId(site) == visit.Item.Id && game.IsFlipped(site) == visit.Flipped &&
            !game.IsWalkBlocked(walker.From) && !game.IsWalkBlocked(walker.To);
    }

    internal int SpringCurtainFrame(Tile site)
    {
        // bathAnim runs on the furniture even if the resident gets called away.
        if (!springCurtains.TryGetValue(site, out var curtain)) return 0;
        double elapsed = clock - curtain.Start;
        if (elapsed < 1.6) return Math.Clamp((int)(elapsed * 10), 0, 15);
        springCurtains.Remove(site);
        return 0;
    }

    private static void BeginRestStep(Walker walker, RestVisit visit, RestPhase phase, Vector2 destination)
    {
        visit.Phase = phase;
        visit.Time = 0;
        visit.Start = walker.Position;
        visit.Destination = destination;
        visit.CrossingTime = Math.Max(.01, Vector2.Distance(visit.Start, destination) / ResidentWalkSpeed);
        Face(walker, destination - visit.Start);
    }

    private void BeginFurniturePose(Walker walker, RestVisit visit, ASpriteSheet actor)
    {
        visit.Phase = RestPhase.Resting;
        walker.Position = visit.Pose;
        walker.Flip = visit.PoseFlipped;
        walker.Clock = 0;
        visit.Time = actor.DurationSeconds(visit.PoseAction) * random.Next(60, 210);
    }

    private static void Face(Walker walker, Vector2 movement)
    {
        walker.Flip = movement.X > 0;
        walker.Back = movement.Y < 0;
    }

    private static void PlaceRestPose(RestVisit visit, ManorScene scene, Tile edge)
    {
        visit.Edge = visit.Door = scene.ActorFoot(edge);
        if (FarmGame.IsResidentBall(visit.Item.Id))
        {
            visit.Target = visit.Bed.Foot - new Vector2(0, scene.TileHeight);
            return;
        }
        if (visit.Item.Field("rest_place") == 8)
        {
            bool bath = visit.Item.Id == FarmGame.VacationSpringId;
            float entrySide = bath ? (visit.Flipped ? -1 : 1) : (visit.Slot == 0 ? -1 : 1);
            Vector2 halfTile = new(scene.TileWidth * .5f, scene.TileHeight * .5f);
            float steps = bath ? visit.Item.SizeX : 2;
            visit.Door = visit.Bed.Foot + new Vector2(entrySide * steps, -steps) * halfTile;
            // getWashingPosByID uses the equal-width/height branch for the square spring.
            Vector2 seat = (bath, visit.Slot) switch
            {
                (true, 0) => new(-1, -6),
                (true, 1) => new(1, -6),
                (true, _) => new(0, -9),
                (false, 0) => new(-1, -5),
                _ => new(.7f, -5)
            };
            visit.Pose = visit.Bed.Foot + seat * halfTile;
            visit.Target = bath ? visit.Door + new Vector2(-3 * entrySide, -2) * halfTile : visit.Pose;
            visit.PoseFlipped = visit.Target.X > visit.Door.X;
            visit.PoseAction = bath ? 9 : 15;
            visit.Depth = MathF.BitIncrement(visit.Bed.Depth);
            return;
        }
        int width = visit.Flipped ? visit.Item.SizeX : visit.Item.SizeY;
        int height = visit.Flipped ? visit.Item.SizeY : visit.Item.SizeX;
        int along = width >= height ? Math.Max(1, width / 2) : height / 2;
        int side = width >= height ? along : -along;
        visit.Target = visit.Bed.Foot + new Vector2(side * scene.TileWidth * .5f, -along * scene.TileHeight * .5f);
        bool lie = visit.Item.Field("rest_place") == 10;
        bool flip = lie ? width < height || width == height && !visit.Flipped : width >= height;
        visit.PoseFlipped = flip;
        visit.PoseAction = lie ? 10 : 1;
        Vector2 offset;
        if (!lie)
            offset = flip ? width == 1 && height == 1 ? new(-25, 0) : new(-15, -7) : new(15, -7);
        else
            offset = visit.Item.Id switch
            {
                14225 or 14226 => new(flip ? 23 : -23, -25),
                14221 => flip ? new(-30, -60) : new(-34, -55),
                _ => flip ? new(25, -20) : new(-25, -15)
            };
        visit.Pose = visit.Target + offset;
        visit.Depth = width == 1 && height == 1 ? visit.Bed.Depth + .1f : Math.Max(visit.Target.Y, visit.Bed.Depth + .1f);
    }
}
