namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int VacationSpringId = 14187, ReadingMatId = 14520;

    public static int ResidentFurnitureCapacity(CatalogItem item) => item.Id switch
    {
        VacationSpringId => 3,
        ReadingMatId => 2,
        _ => item.Field("rest_place") is 1 or 10 ? 1 : 0
    };

    public Stack<Tile>? PathToResidentFurniture(Tile from, Tile site, int slot = 0)
    {
        if (GetLand(site) != LandStage.Ready ||
            ManorCatalog.Default.FindItem(GetStructureId(site)) is not {} item ||
            (uint)slot >= ResidentFurnitureCapacity(item) || !Map.Contains(from) || IsWalkBlocked(from))
            return null;
        var search = new WalkSearch(Map, from, IsWalkBlocked);
        if (item.Id is VacationSpringId or ReadingMatId)
        {
            bool spring = item.Id == VacationSpringId;
            int side = spring ? (IsFlipped(site) ? -1 : 1) : (slot == 0 ? -1 : 1);
            Tile door = Map.FrontOf(site);
            for (int i = 0; i < (spring ? item.SizeX : 2); i++)
                door = FarmMap.Neighbor(door, side, -1);
            // The mat's doorway is on its occupied edge. Approach it from the adjoining floor.
            if (!spring) door = FarmMap.Neighbor(door, side, 1);
            return search.CanReach(door) ? search.PathTo(door) : null;
        }
        var cells = Map.Footprint(site, item, IsFlipped(site));
        return search.TryApproach(cells, out Tile edge, out _) ? search.PathTo(edge) : null;
    }
}
