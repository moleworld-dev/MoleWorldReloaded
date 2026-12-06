using MoleWorld.Simulation;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    // Map.setBkgTiles stores the last column for each native map row. These are the
    // four resulting tables from MoleWorld 5.5.0; no placed building changes a boundary.
    private static readonly int[] leftRiver = [
        31,31,31,31,30,29,29,29,27,27,25,24,23,23,23,24,25,26,
        28,30,30,30,30,30,29,27,26,26,26,27,28,28,32,33,34,34];
    private static readonly int[] rightRiver = [
        70,70,71,71,71,70,69,70,72,74,74,75,76,76,75,75,75,74,
        74,73,72,71,70,69,68,68,68,68,70,72,73,74,75,75,75,75];
    private static readonly int[] highland = [
        103,103,103,103,102,102,102,102,102,102,103,103,103,103,102,102,102,102,
        102,102,103,103,103,103,102,102,102,102,102,102,103,103,103,103,102,102];
    private static readonly int[] snowBoundary = [
        128,130,132,132,134,134,135,133,133,134,134,133,132,132,132,134,134,133,
        134,134,133,133,134,132,133,132,132,133,134,134,133,134,134,134,133,133];

    private static int FieldZone(Tile tile)
    {
        int row = Math.Clamp(tile.Y, 0, 35);
        int column = tile.X - 36;
        if (column < -28) return 5;
        if (column < leftRiver[row]) return 0;
        if (column < rightRiver[row]) return 1;
        if (column < highland[row]) return 2;
        return column < snowBoundary[row] ? 3 : 4;
    }
}
