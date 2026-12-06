using MoleWorld.Simulation;

internal static class DuckQuestTests
{
    internal static void Run(DateTimeOffset start)
    {
        const int plainDuck = 10003, memberDuck = 10004, level16Xp = 109_850;
        Tile ranch = new(40, 20), warehouse = new(19, 19), oldDuck = new(58, 22);
        Tile plainSite = new(36, 22), memberSite = new(44, 20);
        var map = new FarmMap(85, 45, new(34, 29), [], initialDecorations:
            [new(ranch, FarmGame.RanchId), new(warehouse, FarmGame.GoodsWarehouseId), new(oldDuck, plainDuck)]);
        var estate = FarmGame.CreateEstate(map, start, [], startTutorial: true);
        estate.ApplyIslandAccountChange(1000, 30, 0);
        var game = TutorialQuestTests.LoadQuest(start, estate.Save(), 60, level16Xp, phase: 2, map: map);
        Check(game.ActiveQuest is { TakeLevel: 16, Action: "req_own", Quantity: 1, Experience: 500 } quest &&
            quest.Objects.SequenceEqual([plainDuck, memberDuck]) && game.AcceptQuest(start) && game.QuestProgress == 0 &&
            Enumerable.Range(10001, 6).All(FarmGame.UsesDirectGroundPlacement),
            "all six pasture animals use instant placement and the old duck does not count for #60");

        int coins = game.Coins, xp = game.Experience, shells = game.BonusCurrency;
        Check(game.MoveLivestock(oldDuck, plainSite, start) && game.GetProduction(ranch, start) is { Experience: 115, Animals.Count: 1 } &&
            game.StoreStructure(plainSite, start) && game.GetProduction(ranch, start) is { Experience: 100, Animals.Count: 0 },
            "a moved duck contributes from inside the ranch boundary until stored");
        Check(FarmGame.TryLoad(map, game.Save(), start, out game) && game.StoredCount(plainDuck) == 1 &&
            game.PlaceStored(plainDuck, 0, plainSite, false, start) &&
            game.GetProduction(ranch, start) is { Experience: 115, Animals.Count: 1 } &&
            game.MoveLivestock(plainSite, oldDuck, start) && game.QuestProgress == 0 &&
            game.Experience == xp && game.Coins == coins && game.BonusCurrency == shells,
            "retrieving a saved duck restores its ranch contribution without purchase XP or quest credit");

        Check(game.SelectConstruction(plainDuck), "a basic duck can be selected after accepting #60");
        game = TutorialQuestTests.LoadQuest(start, game.Save(), 60, level16Xp, phase: 1, map: map);
        Check(game.SelectedConstructionId == plainDuck && game.GetLand(plainSite) == LandStage.Unopened && game.Coins == coins,
            "a saved pre-placement selection retains its purchase and costs nothing before confirmation");
        int workers = game.AvailableResidentCount;
        var receipts = new List<(int Id, int Progress, int Coins, int Xp, int Reward)>();
        game.BuildingPurchased += (_, id) => receipts.Add((id, game.QuestProgress, game.Coins, game.Experience, 0));
        game.BuildingCompleted += (_, id, reward, _) => receipts.Add((id, game.QuestProgress, game.Coins, game.Experience, reward));
        Check(game.CanPreviewPlacement(null, plainSite, plainDuck, false, false) && game.PlaceConstruction(plainSite, start) &&
            game.GetLand(plainSite) == LandStage.Ready &&
            game.AvailableResidentCount == workers && game.CanClaimQuest && game.Experience == xp + 16 && game.Coins == coins - 100 &&
            receipts.SequenceEqual([(plainDuck, 1, coins - 100, xp, 0), (plainDuck, 1, coins - 100, xp + 16, 16)]),
            "a confirmed duck credits acquisition, debits the wallet and pays membership-adjusted XP before returning");
        Check(game.SelectConstruction(memberDuck) && game.PlaceConstruction(memberSite, start) &&
            game.GetLand(memberSite) == LandStage.Ready && game.QuestProgress == 1 && game.Experience == xp + 70 &&
            game.Coins == coins - 300 && game.BonusCurrency == shells &&
            game.GetProduction(plainSite, start) == null && game.GetProduction(memberSite, start) == null,
            "the member duck has different purchase XP and neither duck has an individual output clock");

        Check(game.GetProduction(ranch, start) is { Experience: 140, Coins: 0, Animals.Count: 2, IntervalSeconds: 86400 } &&
            game.ClaimQuest() && game.ActiveQuestId == 61 && game.Experience == xp + 570 && !game.ClaimQuest(),
            "base ranch yield is 100 + 15 + 25 while the #60 reward is paid once and separately");
        var due = start.AddDays(1);
        Check(FarmGame.TryLoad(map, game.Save(), due, out game) && game.BuyBoostCard(20202, due) &&
            game.GetProduction(ranch, due) is { Experience: 211, Coins: 0, Animals.Count: 2 } boosted &&
            boosted.Animals.OrderBy(a => a.ItemId).Select(a => a.Experience).SequenceEqual([23, 38]) &&
            game.TryCollectProduction(ranch, due) && game.Experience == xp + 781 && !game.TryCollectProduction(ranch, due),
            "the ranch boosts each contribution before summing and applies no further membership multiplier");

        var gifted = TutorialQuestTests.LoadQuest(start, estate.Save(), 60, level16Xp, phase: 1, map: map, giftPreview: plainDuck);
        int purchases = 0;
        gifted.BuildingPurchased += (_, _) => purchases++;
        Check(gifted.PreviewLeleDailyGift(start) == plainDuck && gifted.ClaimLeleDailyGift(plainDuck, start) &&
            gifted.PlaceConstruction(plainSite, start) && gifted.GetLand(plainSite) == LandStage.Ready &&
            gifted.CanClaimQuest && gifted.Coins == coins && gifted.Experience == xp + 16 && purchases == 0 &&
            !gifted.ClaimLeleDailyGift(plainDuck, start),
            "a new duck from Lele credits acquisition and placement XP without a purchase or a second gift claim");
        Console.WriteLine("PASS #60 duck placement and rewards (purchase and Lele gift), old stock and move parity, and ranch per-object boost rounding.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
