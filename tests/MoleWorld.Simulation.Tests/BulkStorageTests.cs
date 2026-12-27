using MoleWorld.Simulation;

internal static class BulkStorageTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile[] sites = Enumerable.Range(0, 9).Select(i => new Tile(12 + 10 * i, 20)).ToArray();
        Tile first = sites[0], second = sites[1], other = sites[2], goods = sites[3], houses = sites[4],
            small = sites[5], large = sites[6], construction = sites[7], timed1 = new(25, 34), timed2 = new(55, 34);
        var map = new FarmMap(110, 45, new(3, 23), sites,
            initialDecorations: [new(timed1, 14051), new(timed2, 14051)]);
        InitialEstateObject[] fixtures = [new(first, 7001, 0, 4, 0), new(second, 7001, 0, 4, 0),
            new(other, 14001, 0, 4, 0), new(goods, FarmGame.GoodsWarehouseId, 0, 4, 0),
            new(houses, FarmGame.HouseWarehouseId, 0, 4, 0), new(small, 5001, 0, 4, 0), new(large, 5001, 0, 6, 0),
            new(sites[8], FarmGame.WaterTowerId, 0, 4, 0)];
        var game = FarmGame.CreateEstate(map, now, fixtures);
        Check(game.BeginFishing() && game.CompleteFishing(1, 949) && game.Level == 4 &&
            game.CanStoreStructure(first) && !game.CanStoreAllOfKind(first) && StoreAll(game, first, now) == 0,
            "level four keeps individual storage but cannot collect all");
        Check(game.BeginFishing() && game.CompleteFishing(1, 1) && game.Level == 5 && game.CanStoreAllOfKind(first),
            "the first offline member tier unlocks at level five");
        Check(!game.CanStoreAllOfKind(goods) && StoreAll(game, houses, now) == 0, "warehouses stay in the manor");
        Check(game.CanStoreStructure(sites[8]) && StoreAll(game, sites[8], now) == 0 &&
            game.GetStructureId(sites[8]) == FarmGame.WaterTowerId, "the original limited water tower remains individually storable");
        Check(game.FlipStructure(second, now), "different orientations of one item");
        var beforeBatch = game.Save();
        Check(FarmGame.TryLoad(map, beforeBatch, now, out var duplicate), "read a second independent manor");
        var pending = duplicate.PlanStoreAllOfKind(second);
        Check(pending.Count == 2 && !duplicate.StoreNextOfKind(pending[1], 7001, now) &&
            !duplicate.StoreNextOfKind(pending[0], 14001, now) && duplicate.StoreNextOfKind(pending[0], 7001, now),
            "only the queued object and expected ID can be collected each tick");
        Check(FarmGame.TryLoad(map, duplicate.Save(), now, out var interrupted) && interrupted.StoredCount(7001) == 1 &&
            interrupted.GetStructureId(pending[0]) == 0 && interrupted.GetStructureId(pending[1]) == 7001 &&
            !interrupted.StoreNextOfKind(pending[1], 7001, now), "cold start after one tick keeps only the committed item");
        Check(StoreAll(interrupted, pending[1], now) == 1 &&
            duplicate.PlaceStored(7001, 0, pending[0], false, now) &&
            !duplicate.StoreNextOfKind(pending[1], 7001, now), "replan after restart; changing layout invalidates the former queue");
        Check(FarmGame.TryLoad(map, beforeBatch, now, out duplicate), "restore the unchanged comparison profile");
        int xp = game.Experience, coins = game.Coins, shells = game.BonusCurrency;
        Check(StoreAll(game, first, now) == 2 && game.StoredCount(7001) == 2 &&
            game.GetStructureId(other) == 14001 && game.GetStructureId(goods) == FarmGame.GoodsWarehouseId &&
            game.GetStructureId(first) == 0 && game.GetStructureId(second) == 0 &&
            StoreAll(game, first, now) == 0 && !game.CanStoreAllOfKind(first), "exact ID, all sites, once");
        Check(StoreAll(duplicate, second, now) == 2 &&
            duplicate.StoredStructures.SequenceEqual(game.StoredStructures), "depth order survives reload and selected instance");
        Check(game.Experience == xp && game.Coins == coins && game.BonusCurrency == shells, "storing is free and gives no award");
        Check(game.SelectConstruction(5001) && game.PlaceConstruction(construction, now), "start a third matching house");
        game.Update(120, now);
        int residents = game.HousedResidentCount;
        Check(game.GetLand(construction) == LandStage.Building && !game.CanStoreAllOfKind(construction) &&
            StoreAll(game, small, now) == 2 && game.GetLand(construction) == LandStage.Building &&
            game.WarehouseContents(FarmGame.HouseWarehouseId).Select(r => (r.Grade, r.Count)).SequenceEqual([(0, 1), (2, 1)]) &&
            game.HousedResidentCount == residents, "built houses retain grade and residents, unfinished house stays outside");
        var later = now.AddMinutes(10);
        Check(game.GetProduction(timed1, later)!.RemainingSeconds == 42600, "the existing chess set ran for ten minutes");
        Check(StoreAll(game, timed2, later) == 2, "two fixed producers enter together");
        Check(FarmGame.TryLoad(map, game.Save(), later, out var loaded) &&
            loaded.StoredStructures.SequenceEqual(game.StoredStructures) &&
            loaded.StoredStructures.Count(s => s.Id == 7001 && s.Flipped) == 1 &&
            loaded.PlaceStored(14051, 0, timed1, true, later) && loaded.GetProduction(timed1, later)!.RemainingSeconds == 43200,
            "inventory and orientation survive cold load and mode-seven retrieval starts a new 12-hour interval");
        Check(FarmGame.TryLoad(map, loaded.Save(), later.AddMinutes(1), out loaded) &&
            loaded.GetProduction(timed1, later.AddMinutes(1))!.RemainingSeconds == 43140,
            "cold-loading a placed chess set preserves its clock");
        var noWarehouses = FarmGame.CreateEstate(map, now, fixtures.Where(o => o.Site != houses && o.Site != goods));
        Check(noWarehouses.BeginFishing() && noWarehouses.CompleteFishing(1, 950) &&
            !noWarehouses.CanStoreAllOfKind(first) && StoreAll(noWarehouses, large, now) == 0,
            "missing corresponding warehouse blocks the action");
        var legacyHouses = FarmGame.CreateEstate(map, now, sites.Take(8).Select((site, index) =>
            new InitialEstateObject(site, 5001, 0, index == 7 ? 6 : 4, 0))
            .Append(new InitialEstateObject(sites[8], FarmGame.HouseWarehouseId, 0, 4, 0)));
        Check(legacyHouses.BeginFishing() && legacyHouses.CompleteFishing(1, 950) && StoreAll(legacyHouses, first, now) == 6 &&
            legacyHouses.WarehouseContents(FarmGame.HouseWarehouseId).Select(r => (r.Grade, r.Count)).SequenceEqual([(0, 5), (2, 1)]) &&
            !legacyHouses.CanStoreAllOfKind(sites[5]) && legacyHouses.GetStructureId(sites[6]) == 5001,
            "legacy houses over the current limit keep two live homes when the matching grade reaches its five-room quota");
        Console.WriteLine("PASS member bulk storage, working sites, both depots, costs, orientation, production clocks and cold load");
    }

    private static int StoreAll(FarmGame game, Tile source, DateTimeOffset now)
    {
        int id = game.GetStructureId(source);
        int count = 0;
        foreach (Tile site in game.PlanStoreAllOfKind(source))
            if (game.StoreNextOfKind(site, id, now)) count++;
        return count;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
