using System.Numerics;

namespace MoleWorld.Client.Regions;

internal sealed class IslandMapWalker(IslandTile site, int seed)
{
    private readonly Queue<IslandTile> route = new();
    private IslandTile current = site;
    internal Random Random { get; } = new(seed);
    internal Vector2 Position { get; private set; } = site.Center;
    internal IslandTile Tile => current;
    internal bool Walking => route.Count > 0;
    internal bool BackFacing { get; private set; }
    internal bool FacingLeft { get; private set; }
    internal double Idle { get; set; }

    internal void Go(GoldenIslandGame game, IslandTile site)
    {
        Reset(game);
        game.ResidentRoute(current, site, route);
    }

    internal void Reset(GoldenIslandGame game)
    {
        if (!game.CanResidentWalk(current)) current = game.NearestResidentTile(Position);
        route.Clear();
        Position = current.Center;
    }

    internal void Wander(GoldenIslandGame game, double dt, float speed)
    {
        if (Idle > 0)
        {
            Idle -= dt;
            return;
        }
        if (!Walking) Go(game, game.ResidentDestination(Random));
        Move(game, dt, speed);
        if (!Walking) Idle = .6 + Random.NextDouble() * 1.6;
    }

    internal void Move(GoldenIslandGame game, double dt, float speed)
    {
        if (!game.CanResidentWalk(current))
        {
            Reset(game);
            return;
        }
        float budget = (float)dt * speed;
        while (route.TryPeek(out var next))
        {
            if (!game.CanResidentWalk(next))
            {
                Reset(game);
                return;
            }
            var delta = next.Center - Position;
            float distance = delta.Length();
            if (distance > 0)
            {
                BackFacing = delta.Y < 0;
                FacingLeft = delta.X < 0;
                if (distance > budget)
                {
                    Position += delta * (budget / distance);
                    return;
                }
            }
            current = route.Dequeue();
            Position = current.Center;
            budget -= distance;
        }
    }
}

internal sealed partial class GoldenIslandGame
{
    internal IslandTile? DecorApproach(PlacedDecor placement, Vector2 from)
    {
        var cells = EditCells(new(placement.Id, placement.Site), placement.Flipped).ToHashSet();
        var edges = cells.SelectMany(tile => tile.Neighbors()).Where(tile => !cells.Contains(tile) && walkable.Contains(tile));
        return edges.OrderBy(tile => Vector2.DistanceSquared(tile.Center, from)).Select(tile => (IslandTile?)tile).FirstOrDefault();
    }
}
