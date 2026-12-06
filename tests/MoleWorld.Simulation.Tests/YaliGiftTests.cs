using MoleWorld.Simulation;

internal static class YaliGiftTests
{
    private sealed class SelectGift(int index) : Random
    {
        public override int Next(int maxValue) => index;
    }

    internal static void Run(DateTimeOffset start)
    {
        var blocked = new Tile(2, 4);
        var place = new Tile(5, 4);
        var map = new FarmMap(12, 10, new(3, 4), [], [blocked]);
        var game = FarmGame.CreateEstate(map, start, [], startTutorial: true);
        var first = start.AddHours(12);
        var gifts = ManorCatalog.Default.YaliFoodGifts;
        Check(gifts.Select(g => g.Id).SequenceEqual([16193, 16194, 16195, 17003, 17005, 17011, 17014, 17015, 17018, 17020]) &&
            gifts.All(g => g.Field("rest_place") == 6 && g is { SizeX: 1, SizeY: 1, ShopType: 0 }) &&
            ManorCatalog.Default.FindItem(FarmGame.YaliId)?.Field("use_cool_down") == 43200,
            "the native catalogue forms the original ordered ten-gift pool");
        Check(game.Level == 1 && game.ActiveQuestId == 1 && !game.IsYaliGiftPromptReady(first.AddMilliseconds(-1)) &&
            game.IsYaliGiftPromptReady(first) && !game.CanReceiveYaliGift(first) && game.BeginYaliGift(first) == null &&
            game.CanReceiveYaliGift(first.AddMilliseconds(1)) &&
            !game.CanSelectConstruction(17015), "Yali is present from the start and uses the twelve-hour clock instead of shop or quest gates");

        var initialGift = TutorialQuestTests.LoadQuest(first.AddMilliseconds(-1), FarmGame.CreateEstate(map, start, []).Save(),
            1, xp: 0, phase: 2, map: map);
        Check(!initialGift.IsYaliGiftPromptReady(first.AddMilliseconds(-1)) &&
            initialGift.IsYaliGiftPromptReady(first) && initialGift.CanReceiveYaliGift(first.AddMilliseconds(1)),
            "an older profile counts offline time from its saved observation");

        int beans = game.Coins, xp = game.Experience, shells = game.BonusCurrency;
        var firstOffer = first.AddMilliseconds(1);
        Check(game.BeginYaliGift(firstOffer, new SelectGift(7)) == 17015 && game.PendingYaliGift == 17015 &&
            game.SelectedConstructionId == 17015 && game.InventoryCount(17015) == 0 &&
            game.BeginYaliGift(firstOffer) == null && !game.CanPlaceYaliGift(blocked) && !game.PlaceYaliGift(blocked, firstOffer) &&
            game.CanPreviewPlacement(null, place, 17015, false, false),
            "the gifted fries can be previewed at level one, and invalid ground keeps the same edit open");
        Check(FarmGame.TryLoad(map, game.Save(), first.AddMinutes(1), out var interrupted) &&
            interrupted.PendingYaliGift == null && interrupted.SelectedConstructionId == FarmGame.LandId &&
            interrupted.CanReceiveYaliGift(first.AddMinutes(1)) && !interrupted.FinishYaliGift(first.AddMinutes(1)),
            "restarting with the editor open discards the temporary preview before a claim");

        var canceledAt = first.AddMinutes(2);
        var second = canceledAt.AddHours(12);
        Check(game.FinishYaliGift(canceledAt) && !game.FinishYaliGift(canceledAt) && game.PendingYaliGift == null &&
            game.GetStructureId(place) == 0 && game.InventoryCount(17015) == 0 && game.Experience == xp &&
            FarmGame.TryLoad(map, game.Save(), second.AddMilliseconds(-1), out var afterCancel) &&
            !afterCancel.IsYaliGiftPromptReady(second.AddMilliseconds(-1)) && afterCancel.IsYaliGiftPromptReady(second) &&
            afterCancel.CanReceiveYaliGift(second.AddMilliseconds(1)),
            "closing the editor consumes the gift opportunity, starts the clock at close and leaves no inventory item");

        var placedAt = second.AddMinutes(3);
        Check(game.BeginYaliGift(second.AddMilliseconds(1), new SelectGift(7)) == 17015 && game.PlaceYaliGift(place, placedAt, flipped: true) &&
            !game.PlaceYaliGift(place, placedAt) && !game.FinishYaliGift(placedAt) &&
            game.Coins == beans && game.Experience == xp && game.BonusCurrency == shells && game.InventoryCount(17015) == 0 &&
            game.GetLand(place) == LandStage.Ready && game.IsFlipped(place) && !game.CanStoreStructure(place),
            "green-check placement is immediately free on the ground, with XP deferred and no stock copy");
        var third = placedAt.AddHours(12);
        Check(FarmGame.TryLoad(map, game.Save(), third.AddMilliseconds(-1), out var restored) &&
            restored.GetStructureId(place) == 17015 && restored.IsFlipped(place) && restored.OwnedCount(17015) == 1 &&
            !restored.IsYaliGiftPromptReady(third.AddMilliseconds(-1)) && restored.IsYaliGiftPromptReady(third) &&
            restored.CanReceiveYaliGift(third.AddMilliseconds(1)),
            "placement and the close-time cooldown survive together");

        restored.ApplyIslandAccountChange(0, 0, 1750);
        int available = restored.AvailableResidentCount;
        Check(restored.PathToResidentFood(map.Spawn, place) != null && restored.TryAssignResidentFoodWorker(place, 17015) &&
            !restored.TryAssignResidentFoodWorker(place, 17015) && restored.AvailableResidentCount == available - 1,
            "one idle resident reserves the placed food");
        Check(FarmGame.TryLoad(map, restored.Save(), third.AddMilliseconds(-1), out var waitingForWorker) &&
            waitingForWorker.GetStructureId(place) == 17015 && waitingForWorker.AvailableResidentCount == available,
            "loading retains the food and can assign a fresh worker");
        int beforeMealXp = restored.Experience, beforeMealShells = restored.BonusCurrency;
        Check(restored.TryEatResidentFood(place, 17015, out int earned) && earned == 160 && !restored.TryEatResidentFood(place, 17015, out _) &&
            restored.Experience == beforeMealXp + 160 && restored.Coins == beans && restored.BonusCurrency == beforeMealShells &&
            restored.AvailableResidentCount == available && restored.OwnedCount(17015) == 0 && !restored.IsWalkBlocked(place),
            "the resident's meal yields the listed XP once and releases the footprint and the worker");
        CheckSeasonalResidentFood(start);
        CheckNativeFoodRegions(start);
        Console.WriteLine("PASS Yali source pool, twelve-hour clock, cancel/reload, region placement and all resident food categories.");
    }

    private static void CheckSeasonalResidentFood(DateTimeOffset start)
    {
        Tile cake = new(4, 4), dumpling = new(7, 4);
        var map = new FarmMap(12, 10, new(2, 4), [cake, dumpling]);
        var source = FarmGame.CreateEstate(map, start, [new(cake, 17021, 0, 4, 0), new(dumpling, 17023, 0, 4, 0)]);
        Check(FarmGame.TryLoad(map, source.Save(), start, out var restored), "both original seasonal foods survive a map save");
        restored.ApplyIslandAccountChange(0, 0, 1750);
        int xp = restored.Experience, beans = restored.Coins, shells = restored.BonusCurrency;
        int available = restored.AvailableResidentCount;
        foreach (var (site, id) in new[] { (cake, 17021), (dumpling, 17023) })
        {
            Check(ManorCatalog.Default.FindItem(id) is { IsResidentFood: true, IsYaliFoodGift: false,
                ShopType: 0, CostGold: 1500, RewardExperience: 160, RewardGold: 0 } &&
                !restored.CanSelectConstruction(id) && restored.GetStructureId(site) == id &&
                restored.PathToResidentFood(map.Spawn, site) != null &&
                restored.TryAssignResidentFoodWorker(site, id) && restored.AvailableResidentCount == available - 1,
                "a seasonal food already on the ground uses the resident path without enabling a shop or Yali gift");
            Check(restored.TryEatResidentFood(site, id, out int earned) && earned == 160 &&
                !restored.TryEatResidentFood(site, id, out _) && !restored.IsWalkBlocked(site) &&
                restored.AvailableResidentCount == available, "each seasonal meal releases its worker and tile once");
        }
        Check(restored.Experience == xp + 320 && restored.Coins == beans && restored.BonusCurrency == shells,
            "both seasonal meals pay their 160 XP without changing beans or shells");
    }

    private static void CheckNativeFoodRegions(DateTimeOffset start)
    {
        var spawn = new Tile(82, 12);
        var behindFence = new Tile(100, 12);
        var sameRegion = new Tile(98, 12);
        var rightBank = new Tile(120, 12);
        var fence = Enumerable.Range(0, 36).Select(row => new Tile(92, row));
        var map = new FarmMap(185, 36, spawn, [], fence, firstRoadColumn: 8, nativeCrossings: []);
        var game = FarmGame.CreateEstate(map, start, []);
        var ready = start.AddHours(12).AddMilliseconds(1);
        Check(game.BeginYaliGift(ready, new SelectGift(7)) == 17015 &&
            game.CanPreviewPlacement(null, behindFence, 17015, false, false) &&
            !game.CanPreviewPlacement(null, rightBank, 17015, false, false) && !game.PlaceYaliGift(rightBank, ready) &&
            game.PlaceYaliGift(behindFence, ready) && game.PathToResidentFood(spawn, behindFence) == null,
            "the original region admits the isolated tile even though the worker has no route, and rejects the closed right bank");
        Check(game.CanPreviewPlacement(behindFence, sameRegion, 17015, false, false) &&
            game.MoveStructure(behindFence, sameRegion, ready) && !game.MoveStructure(sameRegion, rightBank, ready),
            "moving placed food respects the same region check");

        var opened = new FarmMap(185, 36, spawn, [], fence, firstRoadColumn: 8,
            nativeCrossings: [new(new(110, 13), FarmGame.FirstBridgeId)]);
        var bridged = FarmGame.CreateEstate(opened, start, []);
        Check(bridged.BeginYaliGift(ready, new SelectGift(7)) == 17015 && bridged.PlaceYaliGift(rightBank, ready),
            "the installed original bridge opens the right-bank region");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
