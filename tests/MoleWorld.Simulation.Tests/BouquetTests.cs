using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class BouquetTests
{
    internal static void Run(bool placementQuestOnly = false)
    {
        var now = new DateTimeOffset(2026, 3, 5, 9, 0, 0, TimeSpan.FromHours(8));
        Tile studio = new(3, 4), flowerbed = new(9, 7);
        var map = new FarmMap(18, 14, new(6, 10), [studio, flowerbed]);
        var game = FarmGame.CreateEstate(map, now, [new(studio, FarmGame.FlowerStudioId, 0, 4, 0), new(flowerbed, 2001, 0, 4, 0)]);
        // Start at the actual main quest that asks for a placed royal-velvet arrangement.
        byte[] setup = game.Save();
        BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(17), 50_000);
        BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(29), 10_000_000);
        BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(33), 50);
        BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(37), 211);
        Seal(setup);
        Check(FarmGame.TryLoad(map, setup, now, out game), "load levelled studio estate");
        Check(FarmGame.BouquetRecipes.Count == 25 && !game.CanComposeBouquet(3212) && !game.CanSelectConstruction(3212),
            "fresh workshop does not supply free products");
        void Harvest(int flower)
        {
            Check(game.SelectPlant(flower) && game.Click(flowerbed, now), "plant in flower bed");
            game.Update(60, now);
            int grow = ManorCatalog.Default.FindItem(flower)!.BuildSeconds;
            Check(game.GetFlowerFrame(flowerbed, now) == (flower, 0) &&
                game.GetFlowerFrame(flowerbed, now.AddSeconds(grow / 2)) == (flower, 2), "original quarter-stage images");
            now = now.AddSeconds(grow);
            int localHour = now.ToLocalTime().Hour;
            int visibleFlower = flower == 3112 && game.NightEffectsEnabled && localHour is < 7 or >= 19 ? 3113 : flower;
            Check(game.GetFlowerFrame(flowerbed, now) == (visibleFlower, 4), "mature flower frame matches harvest time");
            Check(game.Click(flowerbed, now), "gather grown flowers");
            game.Update(60, now);
        }
        var position = new Tile(12, 10);
        if (placementQuestOnly)
        {
            CheckPlacementQuest();
            return;
        }
        for (int i = 0; i < 12; i++) Harvest(3111);
        Check(!game.ComposeBouquet(3212) && game.InventoryCount(3111) == 12, "missing second ingredient consumes nothing");
        for (int i = 0; i < 16; i++) Harvest(3107);
        Check(game.InventoryCount(3107) == 16 && game.InventoryCount(3111) == 12 &&
            game.ComposeBouquet(3212) && game.InventoryCount(3212) == 1 && game.QuestProgress == 0,
            "six royal velvets and eight yellow carnations per crafted bouquet");
        Check(game.ComposeBouquet(3212) && !game.ComposeBouquet(3212) && game.InventoryCount(3111) == 0 &&
            game.InventoryCount(3107) == 0 && game.QuestProgress == 0, "exactly two products");
        Check(game.SendBouquetToSilt(3212) && game.QuestProgress == 0 && game.InventoryCount(3212) == 1,
            "gifting consumes inventory without satisfying a placement");
        Check(FarmGame.TryLoad(map, game.Save(), now, out var loaded) && loaded.BouquetsForSilt[3212] == 1 &&
            loaded.InventoryCount(3212) == 1 && !loaded.CanSendBouquet(3202), "both inventories survive a restart");
        game = loaded;
        int before = game.Coins;
        Check(game.SelectConstruction(3212) && game.PlaceConstruction(position, now), "choose bouquet position");
        game.Update(60, now);
        Check(game.InventoryCount(3212) == 0 && game.OwnedCount(3212) == 1 && game.CanClaimQuest &&
            game.Coins == before && !game.CanSelectConstruction(3212) && !game.SendBouquetToSilt(3212),
            "placing a crafted piece advances quest 211 once and pays no second purchase price");
        Check(FarmGame.TryLoad(map, game.Save(), now, out loaded) && loaded.OwnedCount(3212) == 1 &&
            loaded.CanClaimQuest && loaded.BouquetsForSilt[3212] == 1, "placed art and quest persist");
        game.NightEffectsEnabled = true;
        foreach (int hour in new[] { 7, 19 })
        {
            var harvestDay = now.LocalDateTime.Date.AddDays(2).AddHours(hour);
            now = new DateTimeOffset(harvestDay).AddSeconds(-86400);
            int xp = game.Experience, beans = game.Coins, shells = game.BonusCurrency;
            Harvest(3112);
            // IDA 0x1BE26C multiplies the day/night XP by the current VIP rate before addXp.
            int expected = hour == 19 ? 2596 : 1298;
            Check(game.Level == 39 && game.InventoryCount(hour == 19 ? 3113 : 3112) == 1 &&
                game.Experience - xp == expected && game.Coins == beans && game.BonusCurrency == shells - 2,
                $"local {hour}:00 moonflower, expected {expected} XP, got {game.Experience-xp}");
        }
        Check(FarmGame.TryLoad(map, game.Save(), now, out loaded) && loaded.InventoryCount(3113) == 1,
            "night flower survives restart");
        byte[] shortGiftRecord = game.Save()[..^3];
        Seal(shortGiftRecord);
        Check(!FarmGame.TryLoad(map, shortGiftRecord, now, out _), "partial gift records rejected");

        MoonflowerTests.Run();
        CheckPlacementQuest();
        Console.WriteLine("PASS 25 bouquet recipes, original costs, placement quests, moonflower day/night rewards, member and card bonuses, single and batch collection, and save recovery.");

        void CheckPlacementQuest()
        {
            // Quest 340 counts a placement after the preceding harvest quest has been claimed.
            BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(29), 100_000_000);
            BinaryPrimitives.WriteInt32LittleEndian(setup.AsSpan(37), 339);
            Seal(setup);
            Check(FarmGame.TryLoad(map, setup, now, out game), "return to quest 339");
            for (int i = 0; i < 36; i++) Harvest(3103);
            for (int i = 0; i < 10; i++) Harvest(3105);
            Check(game.ComposeBouquet(3204), "compose national beauty");
            byte[] beforePlacement = game.Save();
            Check(game.ClaimQuest() && game.ActiveQuestId == 340 && !game.CanClaimQuest, "bagged art is not placed ownership");
            Check(game.SelectConstruction(3204) && game.PlaceConstruction(position, now), "place art after quest begins");
            game.Update(60, now);
            Check(game.CanClaimQuest && game.OwnedCount(3204) == 1, "newly placed art satisfies ownership");
            Check(FarmGame.TryLoad(map, beforePlacement, now, out game) && game.SelectConstruction(3204) &&
                game.PlaceConstruction(position, now), "place before owning quest begins");
            game.Update(60, now);
            Check(game.ClaimQuest() && game.ActiveQuestId == 340 && game.QuestProgress == 0 && !game.CanClaimQuest,
                "previously placed art does not count as a new arrangement");
        }
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Flower studio: " + detail);
    }

    private static void Seal(byte[] save)
    {
        uint hash = 2166136261;
        foreach (byte value in save.AsSpan(0, save.Length - 4)) hash = unchecked((hash ^ value) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(save.Length - 4), hash);
    }
}
