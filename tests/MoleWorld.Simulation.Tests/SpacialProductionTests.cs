using MoleWorld.Simulation;

internal static class SpacialProductionTests
{
    private const int PirateFlag = 16007, GiftTruck = 14123, Interval = 28_800;
    private sealed class RewardRoll : Random
    {
        public override int Next(int maxValue) => 98;
    }

    internal static void Run(DateTimeOffset start)
    {
        Tile existing = new(33, 15), first = new(50, 16), moved = new(53, 20), warehouse = new(19, 18),
            prizeSite = new(45, 12), truckSite = new(31, 30);
        var map = new FarmMap(85, 45, new(36, 19), [], initialDecorations:
            [new(existing, PirateFlag), new(warehouse, FarmGame.GoodsWarehouseId)]);
        var estate = FarmGame.CreateEstate(map, start, [], startTutorial: true);
        estate.ApplyIslandAccountChange(1_500, 100, 0);
        var game = TutorialQuestTests.LoadQuest(start, estate.Save(), 60, 109_850, phase: 2, map: map);

        Check(game.GetProduction(existing, start) is { RemainingSeconds: Interval } &&
            !game.TryCollectProduction(existing, start), "an existing archived property starts with its saved timestamp");
        Check(game.SelectConstruction(PirateFlag) && game.PlaceConstruction(first, start), "buy the original flag at the shop");
        game.Update(200, start);
        var output = game.GetProduction(first, start);
        Check(output is { RemainingSeconds: 0 },
            "the very first output after a real purchase is immediately ready");
        int xp = game.Experience;
        int rewardXp = output!.Experience;
        Check(game.TryCollectProduction(first, start) && !game.TryCollectProduction(first, start) &&
            game.Experience == xp + rewardXp, "the first batch pays once at the ready flag");

        var shifting = start.AddSeconds(61);
        Check(game.MoveStructure(first, moved, shifting) && game.GetProduction(first, shifting) == null &&
            game.GetProduction(moved, shifting) is { RemainingSeconds: Interval - 61 },
            "relocation retains elapsed time without retaining the original footprint");
        game = Reload(game.Save(), map, shifting);
        Check(game.GetProduction(moved, shifting) is { RemainingSeconds: Interval - 61 } && game.StoreStructure(moved, shifting) &&
            game.StoredStructures is [{ Id: PirateFlag, LastCollection: null }], "new stock stores the original count rather than a running cooldown");
        byte[] stock = game.Save();
        var retrieving = shifting.AddHours(12);
        game = Reload(stock, map, retrieving);
        Check(game.PlaceStored(PirateFlag, 0, moved, false, retrieving) && game.GetProduction(moved, retrieving) is { RemainingSeconds: Interval } &&
            !game.TryCollectProduction(moved, retrieving.AddSeconds(Interval).AddMilliseconds(-1)) &&
            game.TryCollectProduction(moved, retrieving.AddSeconds(Interval)),
            "mode-seven retrieval starts a new interval at confirmation, regardless of time in storage");

        var rewardTime = retrieving.AddSeconds(Interval);
        game.EnterCaribbean();
        CaribbeanTests.SupplySeaSouls(game, 30);
        for (int i = 0; i < 3; i++)
            Check(game.AdvanceCaribbean(10, rewardTime), "sail to Moonlight Ridge before searching for the flag");
        Check(game.DiveCaribbean(1, 0, rewardTime, new RewardRoll()) && game.CaribbeanPrizeId == PirateFlag && game.ClaimCaribbean(),
            "draw the same item from its actual Caribbean stock reward");
        game = Reload(game.Save(), map, rewardTime);
        int shells = game.BonusCurrency;
        Check(game.ClaimCaribbean() && game.PlacingCaribbeanPrize && game.PlaceConstruction(prizeSite, rewardTime),
            "restore and place the pending draw directly on the estate");
        game.Update(200, rewardTime);
        Check(game.BonusCurrency == shells && game.GetProduction(prizeSite, rewardTime) is { RemainingSeconds: Interval },
            "the stock award is free and begins its timer instead of inheriting the purchase's ready flag");

        var lele = TutorialQuestTests.LoadQuest(start, estate.Save(), 60, 109_850, phase: 2, map: map, giftPreview: GiftTruck);
        Check(lele.ClaimLeleDailyGift(GiftTruck, start) && lele.PlaceConstruction(truckSite, start) &&
            lele.GetLand(truckSite) == LandStage.Ready && lele.SelectConstruction(FarmGame.LandId),
            "the real Lele placement puts the gift down before the editor closes");
        Check(lele.GetProduction(truckSite, start) is { RemainingSeconds: 0 }, "the new Lele gift initializes its timer in the ready mode");
        Console.WriteLine("PASS SpacialObject first output for shop, prebuilt land, relocation, warehouse retrieval, and Caribbean and Lele rewards.");
    }

    private static FarmGame Reload(byte[] bytes, FarmMap map, DateTimeOffset now) =>
        FarmGame.TryLoad(map, bytes, now, out var game) ? game : throw new InvalidOperationException("load production archive");

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
