using MoleWorld.Simulation;

internal static class VipToolTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile field = new(35, 15), secondField = new(50, 15), flowers = new(30, 24), growingFlowers = new(45, 24),
            fruit = new(60, 24), engineer = new(62, 15), premiumHouse = new(74, 18), mill = new(88, 19), flag = new(100, 18);
        var map = new FarmMap(185, 36, new(74, 23),
            [field, secondField, flowers, growingFlowers, fruit, engineer, premiumHouse, mill, flag]);
        InitialEstateObject[] objects =
        [
            new(field, FarmGame.LandId, 3002, 4, 3_500),
            new(secondField, FarmGame.LandId, 3002, 4, 1_000),
            new(flowers, 2001, 3103, 4, 43_201),
            new(growingFlowers, 2001, 3103, 4, 3_600),
            new(fruit, FarmGame.NurseryId, 1101, 4, 43_201),
            new(engineer, FarmGame.EngineeringRoomId, 0, 2, 3_600),
            new(premiumHouse, 5010, 0, 2, 0),
            new(mill, FarmGame.LumberMillId, 0, 4, 0),
            new(flag, 16007, 0, 4, 0)
        ];

        FarmGame Estate(int experience, int shells)
        {
            var game = FarmGame.CreateEstate(map, now, objects);
            game.ApplyIslandAccountChange(10_000, shells, 0);
            return TutorialQuestTests.LoadQuest(now, game.Save(), 1, experience, phase: 0, map: map);
        }

        var early = Estate(109_850, 100);
        var flowerLock = early.GetVipToolQuote(VipTool.AccelerateFlowers, now);
        Check(early.VipTier == 3 && flowerLock is { RequiredTier: 4, Targets: 0 } &&
            early.UseVipTool(flowerLock, now) == VipToolResult.Locked, "flower acceleration requires the actual fourth tier");
        var poor = Estate(4_000_000, 7);
        var denied = poor.GetVipToolQuote(VipTool.AccelerateCrops, now);
        Check(denied is { Targets: 2, Coins: 0, Shells: 8 } && poor.UseVipTool(denied, now) == VipToolResult.InsufficientFunds &&
            poor.BonusCurrency == 7 && poor.GetPlot(field, now) != CropStage.Mature, "round each field price upward before summing and debit nothing when short");

        var game = Estate(int.MaxValue, 100);
        Check(game.VipTier == 6, "offline VIP tier stays within the native six tiers");
        var harvestFlowers = game.GetVipToolQuote(VipTool.HarvestFlowers, now);
        var harvestFruit = game.GetVipToolQuote(VipTool.HarvestFruit, now);
        Check(harvestFlowers is { RequiredTier: 2, Targets: 1, Shells: 0 } &&
            harvestFruit is { RequiredTier: 2, Targets: 1, Shells: 0 } && game.OwnedCount(FarmGame.FlowerHouseId) == 0 &&
            game.OwnedCount(FarmGame.FruitHouseId) == 0 &&
            game.UseVipTool(harvestFlowers, now) == VipToolResult.Applied && game.InventoryCount(3103) == 0 &&
            game.UseVipTool(harvestFruit, now) == VipToolResult.Applied && game.InventoryCount(1101) == 0 &&
            game.UseVipTool(harvestFlowers, now.AddMilliseconds(41)) == VipToolResult.Busy,
            "independent harvest queues ignore a duplicate tap before the first 1/24 second");
        game.Update(0, now.AddMilliseconds(42));
        Check(game.InventoryCount(3103) == 1 && game.InventoryCount(1101) == 3 &&
            game.UseVipTool(harvestFlowers, now.AddMilliseconds(83)) == VipToolResult.Busy &&
            game.UseVipTool(harvestFlowers, now.AddMilliseconds(84)) == VipToolResult.NoTargets &&
            game.GetPlantId(growingFlowers) == 3103 &&
            game.BonusCurrency == 100, "pick only mature flowers and fruit without either crop house or a shell fee");

        var manual = Estate(int.MaxValue, 100);
        Check(manual.UseVipTool(manual.GetVipToolQuote(VipTool.HarvestFlowers, now), now) == VipToolResult.Applied &&
            manual.FinishField(flowers, now), "collect the flower by hand before its scheduled harvest");
        int afterManual = manual.Coins;
        manual.Update(0, now.AddSeconds(1));
        Check(manual.GetPlantId(flowers) == 0 && manual.InventoryCount(3103) == 1 && manual.Coins == afterManual,
            "a stale harvest never replants or awards a second flower");

        now = now.AddMilliseconds(100);
        Check(game.GetConstructionQuote(premiumHouse, now) is { CanInspect: false, Shells: 0 },
            "ordinary inspection does not expose this premium construction");
        var buildings = game.GetVipToolQuote(VipTool.AccelerateBuildings, now);
        Check(buildings is { Targets: 2, Shells: 7 } && game.UseVipTool(buildings, now) == VipToolResult.Applied &&
            game.BonusCurrency == 93 && game.GetLand(engineer) == LandStage.Building, "bulk quote includes ordinary and premium construction");
        game.Update(0, now.AddMilliseconds(542));
        Check(game.GetLand(engineer) == LandStage.Ready && game.GetLand(premiumHouse) == LandStage.Building,
            "the second building follows the first one tick later");
        game.Update(0, now.AddMilliseconds(584));
        Check(game.GetLand(engineer) == LandStage.Ready && game.GetLand(premiumHouse) == LandStage.Ready &&
            game.GetVipToolQuote(VipTool.AccelerateBuildings, now).Targets == 0, "quick completion releases both native work orders");

        var crops = game.GetVipToolQuote(VipTool.AccelerateCrops, now);
        var confirm = now.AddSeconds(101);
        Check(game.GetVipToolQuote(VipTool.AccelerateCrops, confirm).Shells == 7 &&
            game.UseVipTool(crops, confirm) == VipToolResult.Applied && game.BonusCurrency == 85 &&
            game.IsFinishingCrop(field, confirm) && game.IsFinishingCrop(secondField, confirm) &&
            game.UseVipTool(crops, confirm) == VipToolResult.Busy, "charge the confirmed native quote once even after a price interval elapses");
        var flowersToRipen = game.GetVipToolQuote(VipTool.AccelerateFlowers, confirm);
        Check(flowersToRipen is { Targets: 1, Shells: 4 } &&
            game.UseVipTool(flowersToRipen, confirm) == VipToolResult.Applied && game.BonusCurrency == 81 &&
            game.IsFinishingCrop(growingFlowers, confirm) && game.InventoryCount(3103) == 1,
            "flower acceleration leaves harvesting to the player");
        Check(FarmGame.TryLoad(map, game.Save(), confirm, out var paid) && paid.BonusCurrency == 81 &&
            paid.GetPlot(field, confirm) == CropStage.Mature && paid.GetPlot(secondField, confirm) == CropStage.Mature &&
            paid.GetPlot(growingFlowers, confirm) == CropStage.Mature, "a restart preserves all paid targets before the first visible tick");
        foreach (var tile in new[] { field, secondField, growingFlowers })
        {
            var reveal = confirm.AddMilliseconds(tile == secondField ? 584 : 542);
            Check(game.GetPlot(tile, reveal.AddMilliseconds(-1)) != CropStage.Mature &&
                game.GetPlot(tile, reveal) == CropStage.Mature, "VIP acceleration reveals each crop 500ms after its own tick");
        }

        var ready = now.AddHours(12);
        Check(game.BuyPet(14157) && game.IsProductionReady(mill, ready) && game.IsProductionReady(flag, ready), "prepare three ready timers");
        var output = game.GetVipToolQuote(VipTool.GainAllOutput, ready);
        Check(output is { RequiredTier: 3, Targets: 2, Shells: 0 } && game.UseVipTool(output, ready) == VipToolResult.Applied,
            "output queue starts");
        game.Update(0, ready.AddMilliseconds(42));
        Check(!game.PetGiftReady(game.ActivePets.Single().Key, ready) && game.IsProductionReady(flag, ready),
            "output processes one target per tick");
        ready = ready.AddMilliseconds(125);
        game.Update(0, ready);
        Check(
            FarmGame.TryLoad(map, game.Save(), ready, out game) && game.IsProductionReady(mill, ready) &&
            !game.IsProductionReady(flag, ready) && !game.PetGiftReady(game.ActivePets.Single().Key, ready) &&
            game.UseVipTool(output, ready) == VipToolResult.NoTargets && game.BonusCurrency == 6,
            "collect a flagged pet and special prop once, preserve their cooldowns, and leave ordinary mill production ready");

        Console.WriteLine("PASS VIP harvest, live output, separate tier gates, native shell quote, quick construction and save recovery.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
