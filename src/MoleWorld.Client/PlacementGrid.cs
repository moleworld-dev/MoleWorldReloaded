using MoleWorld.Simulation;

namespace MoleWorld.Client;

internal static class PlacementGrid
{
    internal static Tile Front(Tile touch, int refX, int refY) =>
        new(touch.X + refY - refX, touch.Y + (1 - (touch.X & 1) + refX + refY) / 2);

    // Porter and NewScenePorter both probe four edges and then four corners.
    // The original offsets use half-tiles with positive Y upwards.
    internal static IEnumerable<Tile> Neighbors(Tile last, int lengthX, int lengthY)
    {
        int x = Math.Max(1, lengthX), y = Math.Max(1, lengthY);
        (int X, int Y)[] offsets =
            [(x, x), (y, -y), (-x, -x), (-y, y), (2*x, 0), (0, -2*y), (-2*x, 0), (0, 2*y)];
        foreach (var (dx, dy) in offsets)
        {
            int column = last.X + dx;
            yield return new(column, last.Y + ((column & 1) - (last.X & 1) - dy) / 2);
        }
    }
}
