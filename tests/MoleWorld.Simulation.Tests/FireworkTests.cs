using MoleWorld.Simulation;

internal static class FireworkTests
{
    internal static void Run(DateTimeOffset now)
    {
        var warehouse = new Tile(6, 7);
        var vendor = new Tile(16, 10);
        var map = new FarmMap(40, 34, new(1, 1), [],
            initialDecorations: [new(warehouse, FarmGame.GoodsWarehouseId), new(vendor, 14973)]);
        var game = FarmGame.CreateEstate(map, now, []);
        game.ApplyIslandAccountChange(500, 2, 0);
        var tile = new Tile(21, 19);
        for (int id = 14949; id <= 14952; id++)
        {
            if (!game.SelectConstruction(id) || !game.PlaceConstruction(tile, now))
                throw new Exception($"Cannot buy {id}: {game.Status}");
            now = now.AddMinutes(1);
            game.Update(0, now);
            if (!game.ShowsStorageTool(tile) || !game.StoreStructure(tile, now) || game.LaunchFirework(tile) ||
                !FarmGame.TryLoad(map, game.Save(), now, out game) || game.StoredCount(id) != 1 ||
                !game.PlaceStored(id, 0, tile, false, now) || !game.LaunchFirework(tile) ||
                game.LaunchFirework(tile) || game.LaunchFirework(vendor) ||
                !FarmGame.TryLoad(map, game.Save(), now, out game) ||
                game.GetStructureId(tile) != 0 || game.StoredCount(id) != 0 || game.IsWalkBlocked(tile))
                throw new Exception($"Cannot store, restore and launch {id} exactly once");
        }
    }
}
