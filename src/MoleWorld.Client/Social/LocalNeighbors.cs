namespace MoleWorld.Client.Social;

// The original recommendation service supplied player profiles and maps. Offline
// residents use named local identities and three layouts from the bundled game.
internal sealed record LocalNeighbor(string Key, string Name, int Number, int Level, int Icon, string Map);

internal static class LocalNeighbors
{
    internal static readonly LocalNeighbor[] All =
    [
        new("neighbor1", "栗子", 550101, 17, 2, "Manor_scene"),
        new("neighbor2", "麦芽", 550102, 14, 6, "Manor_winter_scene"),
        new("neighbor3", "青禾", 550103, 5, 0, "Manor_home"),
        new("neighbor4", "豆苗", 550104, 16, 7, "Manor_scene"),
        new("neighbor5", "小满", 550105, 8, 8, "Manor_home"),
        new("neighbor6", "榛果", 550106, 15, 9, "Manor_winter_scene")
    ];

    internal static LocalNeighbor? Get(VisitDestination destination)
    {
        int index = destination - VisitDestination.Neighbor1;
        return (uint)index < (uint)All.Length ? All[index] : null;
    }
}
