namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public Stack<Tile> PetRoute(Tile from, Tile destination) => WanderRoute(from, destination);

    public Stack<Tile> WanderRoute(Tile from, Tile destination)
    {
        if (!Map.Contains(from) || !Map.Contains(destination)) return [];
        var search = new WalkSearch(Map, from, IsWalkBlocked);
        return search.PathTo(search.ClosestFloor(destination));
    }
}
