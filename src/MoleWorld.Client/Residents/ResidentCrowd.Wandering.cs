using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private const double ResidentWalkSpeed = 44.7;
    internal IEnumerable<(int Id, int Edge, Tile From, Tile[] Path)> ResidentWanderRoutes =>
        walkers.Where(w => w.Visit == null && w.From != w.To)
            .Select(w => (w.ResidentId, w.LastWanderEdge, w.From, w.WanderRoute.Prepend(w.To).ToArray()));

    // Native rectangles are measured upwards from the bottom of the original iPad map.
    private static Tile SampleGround(ManorScene scene, FarmGame game, Rect area, Random source)
    {
        int offset = 36 * scene.TileWidth / 2;
        Tile tile;
        int attempts = 0;
        do
        {
            int x = source.Next(area.X, area.X + area.Width + 1);
            int y = source.Next(area.Y, area.Y + area.Height + 1);
            tile = scene.Pick(new(x + offset, scene.PixelHeight - y));
        } while (game.IsWalkBlocked(tile) && ++attempts < 1002);
        return tile;
    }

    private static Tile PickWanderTarget(ManorScene scene, FarmGame game, Walker walker, Random source)
    {
        (int left, int width) = game.ResidentBornAreaKey switch
        {
            3 => (-870, 3120),
            5 => (750, 2250),
            7 => (-870, 4020),
            13 => (750, 3120),
            15 => (-870, 4740),
            29 => (750, 3720),
            31 => (-870, 5340),
            _ => (750, 1500)
        };
        int bottom = game.SouthExpanded ? 50 : 350;
        const int top = 1050;
        int edge = source.Next(4);
        walker.LastWanderEdge = edge == walker.LastWanderEdge ? (edge + 1) % 4 : edge;
        Rect strip = walker.LastWanderEdge switch
        {
            0 => new(left, bottom, scene.TileWidth, top - bottom),
            1 => new(left + width - scene.TileWidth, bottom, scene.TileWidth, top - bottom),
            2 => new(left, top - scene.TileHeight, width, scene.TileHeight),
            _ => new(left, bottom, width, scene.TileHeight)
        };
        return SampleGround(scene, game, strip, source);
    }

    // WanderTask, NWanderTask and AWanderTask use the same four strips.
    private void WalkToMapEdge(ManorScene scene, FarmGame game, Walker walker, double dt, double speed,
        bool mirrorFacing = false, bool keepPosition = false, bool canRest = false, Random? source = null)
    {
        walker.Clock += dt;
        if ((!keepPosition && game.IsWalkBlocked(walker.From)) || (walker.To != walker.From && game.IsWalkBlocked(walker.To)))
        {
            if (!keepPosition) walker.From = NearestWalkableGround(game, walker.From);
            walker.To = walker.From;
            walker.WanderRoute.Clear();
            walker.Progress = 0;
        }
        double remaining = dt - Math.Max(0, walker.Pause);
        walker.Pause = Math.Max(0, walker.Pause - dt);
        while (remaining > 0)
        {
            if (walker.From == walker.To)
            {
                if (canRest && --walker.Steps <= 0)
                {
                    walker.Steps = random.Next(2, 8);
                    if (TryBeginRest(walker, game)) { walker.WanderRoute.Clear(); return; }
                }
                if (!walker.WanderRoute.TryPeek(out Tile next) || game.IsWalkBlocked(next))
                {
                    Tile target = PickWanderTarget(scene, game, walker, source ?? random);
                    walker.WanderRoute = game.WanderRoute(walker.From, target);
                }
                if (!walker.WanderRoute.TryPop(out next)) { walker.Pause = 1; return; }
                walker.To = next;
                Vector2 direction = scene.Center(next) - scene.Center(walker.From);
                walker.Flip = direction.X > 0 ^ mirrorFacing;
                walker.Back = direction.Y < 0;
            }
            double step = Vector2.Distance(scene.Center(walker.From), scene.Center(walker.To)) / speed;
            double left = (1 - walker.Progress) * step;
            if (remaining < left) { walker.Progress += remaining / step; return; }
            remaining -= left;
            walker.From = walker.To;
            walker.Progress = 0;
        }
    }
}
