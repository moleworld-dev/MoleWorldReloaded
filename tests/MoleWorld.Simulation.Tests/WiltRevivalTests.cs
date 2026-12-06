using MoleWorld.Simulation;

internal static class WiltRevivalTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile spinach = new(7,8), flower = new(17,8), fruit = new(27,8);
        Tile growing = new(7,17), mature = new(17,17), empty = new(27,17);
        var map = new FarmMap(39,25,new(1,1),[spinach, flower, fruit, growing, mature, empty]);
        InitialEstateObject[] plots = [new(spinach,FarmGame.LandId,3001,4,310),
            new(flower,2001,3103,4,648_000), new(fruit,FarmGame.NurseryId,1101,4,648_000),
            new(growing,FarmGame.LandId,3001,4,1), new(mature,FarmGame.LandId,3003,4,300),
            new(empty,FarmGame.LandId,0,4,0)];
        var game = FarmGame.CreateEstate(map, now, plots);
        game.Update(0, now);
        Check(game.WitheredCropCount(now) == 3 && game.WitheredCropCount(now) == 3, "three eligible wilted rows and read-only inspection");
        byte[] noShells = game.Save();
        Check(game.ReviveWiltedCrops(now) == 0 && noShells.AsSpan().SequenceEqual(game.Save()), "insufficient shells preserve all rows and balances");
        game.ApplyIslandAccountChange(0, 2, 0);
        int xp = game.Experience, coins = game.Coins, workers = game.AvailableResidentCount;
        int callbacks = 0;
        game.ActionCompleted += (_,_) => callbacks++;
        Check(game.ReviveWiltedCrops(now) == 3 && game.BonusCurrency == 1 && game.WitheredCropCount(now) == 0 &&
            game.ReviveWiltedCrops(now) == 0 && game.BonusCurrency == 1, "one shell for all rows and no second charge");
        Check(game.GetPlot(spinach,now) == CropStage.Mature && game.GetPlot(flower,now) == CropStage.Mature &&
            game.GetPlot(fruit,now) == CropStage.Mature && game.GetFlowerFrame(flower,now) == (3103,4),
            "original crop, flower frame and fruit mature together");
        Check(game.GetPlot(growing,now) == CropStage.Planted && game.SecondsUntilMature(growing,now) == 9 &&
            game.GetPlot(empty,now) == CropStage.Empty && game.GetPlot(mature,now) == CropStage.Mature &&
            game.GetPlot(mature,now.AddSeconds(600)) == CropStage.Withered, "growing, empty and already mature rows retain their own timers");
        Check(game.Experience == xp && game.Coins == coins && game.Harvested == 0 && game.Spinach == 0 &&
            game.InventoryCount(3103) == 0 && game.InventoryCount(1101) == 0 && game.AvailableResidentCount == workers &&
            callbacks == 0, "revival grants no produce, XP, coins, workers or harvest sound");
        var saved = game.Save();
        var deadline = now.AddSeconds(300);
        Check(FarmGame.TryLoad(map,saved,deadline.AddMilliseconds(-1),out var cold) &&
            cold.GetPlot(spinach,deadline.AddMilliseconds(-1)) == CropStage.Mature &&
            cold.GetPlot(spinach,deadline) == CropStage.Withered && cold.GetPlot(flower,deadline) == CropStage.Mature &&
            cold.GetPlot(fruit,deadline) == CropStage.Mature && cold.BonusCurrency == 1, "revived deadlines and wallet survive restart");
        Check(game.FinishField(spinach,now) && !game.FinishField(spinach,now) && game.FinishField(flower,now) &&
            game.FinishField(fruit,now) && game.Harvested == 3 && game.Spinach == 1 && game.InventoryCount(3103) == 1 &&
            game.InventoryCount(1101) == 3 && callbacks == 3, "manual harvest later pays each family exactly once");

        var vip = FarmGame.CreateEstate(map,now,plots);
        vip.ApplyIslandAccountChange(0, 4, 361_849);
        Check(vip.Level == 19 && vip.WitheredCropCount(now) == 3, "one XP under level twenty still permits wilt");
        vip.ApplyIslandAccountChange(0, 0, 1);
        var shells = vip.BonusCurrency;
        Check(vip.Level == 20 && vip.WitheredCropCount(now) == 0 && vip.ReviveWiltedCrops(now) == 0 && vip.BonusCurrency == shells &&
            FarmGame.TryLoad(map,vip.Save(),now.AddDays(60),out var protectedFarm) &&
            new[] {spinach, flower, fruit, growing, mature}.All(site => protectedFarm.GetPlot(site,now.AddDays(60)) == CropStage.Mature),
            "native tier-four protection applies online and when reopening existing crops");
        Console.WriteLine("Wilt revival passed: three field types, one atomic shell payment, maturity timelines, restart, separate harvest and tier-four protection.");
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
