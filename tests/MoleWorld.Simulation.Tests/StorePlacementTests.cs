using MoleWorld.Simulation;

internal static class StorePlacementTests
{
    internal static void Run(DateTimeOffset now)
    {
        static void Check(bool passed, string description)
        {
            if (!passed) throw new InvalidOperationException(description);
        }

        Tile studio = new(5, 22), fireworks = new(13, 22);
        var map = new FarmMap(50, 30, new(1, 1), [studio, fireworks]);
        var game = FarmGame.CreateEstate(map, now,
            [new(studio, FarmGame.FlowerStudioId, 0, 0, 0), new(fireworks, 14973, 0, 0, 0)]);
        game.ApplyIslandAccountChange(100, 500, 5_674_250);
        const int flag = 22023;
        var first = new Tile(12, 10);
        var second = new Tile(20, 10);
        Check(game.SelectConstruction(flag) && game.Coins == 400 &&
            game.PlaceConstruction(first, now) && game.CanBuyAnother(flag) && game.Coins == 200,
            "exactly one unit of money left permits the next flag");
        Check(!game.PlaceConstruction(first, now) && game.Coins == 200 && game.CanBuyAnother(flag),
            "a blocked footprint neither charges nor ends a repeat purchase");
        Check(game.PlaceConstruction(second, now) && game.Coins == 0 && !game.CanBuyAnother(flag) &&
            game.OwnedCount(flag) == 2, "a depleted wallet ends the purchase");
        Check(FarmGame.TryLoad(map, game.Save(), now, out var reloaded) && reloaded.OwnedCount(flag) == 2 &&
            reloaded.Coins == 0, "both confirmations survive a restart");

        var gifts = FarmGame.CreateEstate(map, now, [new(fireworks, 14973, 0, 0, 0)]);
        gifts.ApplyIslandAccountChange(5_000, 0, 50);
        Check(gifts.ClaimLeleGift(now), "receive a level-one decoration from Lele");
        int idFromGift = gifts.SelectedConstructionId;
        gifts.ApplyIslandAccountChange(0, 0, 5_674_250); // Keep the two placements clear of level-up rewards.
        int price = ManorCatalog.Default.FindItem(idFromGift)!.CostGold;
        int before = gifts.Coins;
        Check(gifts.SelectConstruction(idFromGift) && gifts.PlaceConstruction(first, now, fromStore: true) &&
            gifts.Coins == before - price && gifts.GiftInventory[idFromGift] == 1 && gifts.CanBuyAnother(idFromGift),
            $"buying {idFromGift} pays the unit price and keeps a matching gift");
        Check(gifts.PlaceConstruction(second, now) && gifts.Coins == before - price &&
            !gifts.GiftInventory.ContainsKey(idFromGift) && gifts.OwnedCount(idFromGift) == 2,
            $"placing the gift {idFromGift} consumes only the free copy (owned {gifts.OwnedCount(idFromGift)}, " +
            $"remaining {gifts.GiftInventory.GetValueOrDefault(idFromGift)}, {gifts.Coins} coins, {gifts.Status})");

        game.ApplyIslandAccountChange(100_000, 0, 0);
        Check(game.CanBuyAnother(7001) && game.CanBuyAnother(17101) && game.CanBuyAnother(14949),
            "unlimited ordinary goods, copters and bean fireworks repeat");
        foreach (int id in new[] { 5001, 6002, 14952, 17110, FarmGame.WaterTowerId, FarmGame.FirstBridgeId,
                     FarmGame.MermaidId, FarmGame.FishId, FarmGame.BirdsId, FarmGame.MiningPickId })
            Check(!game.CanBuyAnother(id), $"item {id} cannot start another paid draft");

        game.SceneAssignsPlowWorkers = true;
        var flower = new Tile(28, 12);
        var soil = new Tile(36, 12);
        Check(game.SelectConstruction(2001) && game.PlaceConstruction(flower, now) &&
            game.SelectConstruction(FarmGame.LandId) && game.PlaceConstruction(soil, now), "place mixed beds");
        var dispatch = now.AddMilliseconds(100);
        Check(game.AssignPlowWorker(flower, map.Spawn, dispatch) && game.AvailableResidentCount == 2 &&
            game.CanBuyAnother(FarmGame.LandId), "two available residents permit another bed");
        Check(game.AssignPlowWorker(soil, map.Spawn, dispatch) && game.AvailableResidentCount == 1 &&
            !game.CanBuyAnother(2001) && !game.AtSeedBedLimit, "one idle resident stops automatic repetition only");
        game.Update(0, now.AddMinutes(1));
        Check(game.CanBuyAnother(2001) && game.PlaceConstruction(new(42, 15), now.AddMinutes(1)) &&
            game.AtSeedBedLimit && !game.CanBuyAnother(FarmGame.LandId) && !game.CanBuyAnother(2001),
            "completed and unfinished beds share one limit");
        Console.WriteLine("PASS single-unit confirmations, failed placement, wallet, worker and mixed bed limits.");
    }
}
