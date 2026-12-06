using System.Numerics;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;

internal static class GoldenIslandMedalTests
{
    internal static void Run(IslandMap map)
    {
        static void Require(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
        }
        static int ManorXp(int level) => Enumerable.Range(0, 1_000_000).First(x => ManorCatalog.Default.LevelAt(x) == level);
        long now = 1_800_000_000;
        var game = new GoldenIslandGame(map, null, ManorXp(18), () => now);
        Require(game.Achievements.Select(m => m.Id).SequenceEqual(Enumerable.Range(1, 29)), "All 29 original medals loaded.");
        Require(game.State.MedalDates.Keys.Order().SequenceEqual(new[] { 1, 24, 25, 26 }) &&
            game.State is { Coins: 62_600, Experience: 60_500, Popularity: 61_000, Potatoes: 7 }, "First arrival and three offline club tiers.");
        Require(game.AchievementNew(1) && game.AchievementUnlockedAt(1) == now && !game.AchievementUnlocked(8), "Initial shop is a gift.");
        game.ReadAchievement(1);
        game.State.Experience = 1_000_000;
        var saved = game.ExportSave();
        now++;
        game = new(map, saved, ManorXp(19), () => now);
        Require(!game.AchievementNew(1) && game.AchievementNew(24) && game.State.Coins == 62_600 &&
            game.Level > 20 && !game.AchievementUnlocked(28), "New flags persist. Island XP does not count as mainland membership.");
        game.State.Experience = 60_500;
        game = new(map, game.ExportSave(), ManorXp(20), () => now);
        Require(game.AchievementUnlockedAt(28) == now && game.State is { Coins: 102_600, Experience: 100_500, Potatoes: 11 },
            "Return with mainland level 20 grants tier four exactly once.");
        saved = game.ExportSave();
        Require(new GoldenIslandGame(map, saved, ManorXp(20), () => now + 1).ExportSave() == saved, "Idempotent club and arrival settlement.");

        var old = new GoldenIslandGame(map, """{"Coins":70,"Potatoes":4,"CactusQuestDone":true,"NextQuest":29,"TaskProgress":3}""", ManorXp(18), () => now);
        Require(old.State.Coins == 70 + 61_000 + 1_500 && old.State.Potatoes == 4 + 7 + 1 &&
            old.State.MedalSaleCounts.GetValueOrDefault(15) == 9 && old.State.MedalSaleCounts.GetValueOrDefault(17) == 10 &&
            old.AchievementUnlocked(8) && !old.AchievementUnlocked(10), "Legacy wallet, verified task sales, no invented store variety.");
        saved = old.ExportSave();
        Require(new GoldenIslandGame(map, saved, clock: () => now + 10).ExportSave() == saved, "Legacy migration is one-time.");

        game.State.Coins = 15_000_000;
        game.State.Popularity = 10_000_000;
        game.State.Potatoes = 20_000;
        game.State.Staff = 8;
        game.State.Experience = 15_000_000;
        int[] expansions = [6, 7, 22, 23];
        foreach (int id in expansions)
        {
            Require(!game.AchievementUnlocked(id), "Next land medal is locked.");
            game.Expand();
            Require(game.AchievementUnlockedAt(id) == now, "Expansion population-bit threshold " + id);
        }
        int[] levels = [2, 3, 4, 5, 21];
        foreach (int id in levels)
        {
            game.UpgradeHouse(now);
            now = game.State.HouseUpgradeReady - 1;
            game.AdvanceTimers(now);
            Require(!game.AchievementUnlocked(id), "A pending hotel upgrade cannot earn a medal.");
            game.AdvanceTimers(++now);
            Require(game.AchievementUnlockedAt(id) == now, "Finished hotel upgrade " + id);
        }
        var sites = map.Walkable.Concat(map.Economy.Expansions.SelectMany(e => e.Extra)).Select(IslandTile.Read).Distinct().ToArray();
        void Place(Func<bool> placed)
        {
            foreach (var cell in sites.OrderBy(t => Vector2.DistanceSquared(t.Center, game.Position)))
            {
                game.ToPoint(cell.Center);
                while (game.Walking) game.Step(1);
                if (placed()) return;
            }
            throw new Exception("Could not place a source island item.");
        }

        int[] storeMedals = [13, 11, 12, 9, 19];
        for (int i = 0; i < storeMedals.Length; i++)
        {
            int id = 30101 + i;
            var plan = game.Blueprint(id);
            game.ToggleBlueprint(plan);
            Require(game.PendingBuild == plan, "Start a purchased shop.");
            Place(() => game.PendingBuild == null);
            var shop = game.State.Shops[^1];
            Require(shop.Id == id && shop.ConstructionReady > now, "Store is under construction.");
            if (i == 0) Require(!game.AchievementUnlocked(8), "Groundbreaking does not grant first-shop medal.");
            if (i < 3) Require(!game.AchievementUnlocked(10), "Fewer than three completed shop types.");
            now = shop.ConstructionReady;
            game.AdvanceTimers(now);
            Require(game.AchievementUnlocked(8) && game.AchievementUnlocked(10) == (i >= 2), "Completed shop count and distinct type count.");
            for (int tier = 2; tier <= 4; tier++)
            {
                game.UpgradeShop(shop, now);
                Require(shop.UpgradeReady > now && !game.AchievementUnlocked(storeMedals[i]), "Shop award waits for upgrade completion.");
                now = shop.UpgradeReady;
                game.AdvanceTimers(now);
                Require(game.AchievementUnlocked(storeMedals[i]) == (tier == 4), "Correct store ID and tier.");
            }
        }
        foreach (var medal in game.Achievements.Where(m => m.Type == 2048))
        {
            var product = map.Economy.Products.Single(p => p.Id == medal.Targets[0]);
            var shop = game.State.Shops.Last(s => s.Id == product.Shop);
            game.SelectProduct(shop, product.Id);
            for (int sale = 1; sale <= 100; sale++)
            {
                game.Trade(shop, now);
                Require(shop.SaleReady > now, "Stock purchased.");
                game.Trade(shop, now);
                now = shop.SaleReady;
                int coins = game.State.Coins;
                game.Trade(shop, now);
                Require(game.State.MedalSaleCounts[medal.Id] == sale && game.AchievementUnlocked(medal.Id) == (sale == 100) &&
                    game.State.Coins == coins + game.SaleYield(product, now).Gold + (sale == 100 ? medal.Gold : 0), "Only settled sales count and pay at exactly 100.");
                if (sale == 99)
                {
                    game = new(map, game.ExportSave(), clock: () => now);
                    shop = game.State.Shops.Last(s => s.Id == product.Shop);
                }
            }
        }
        foreach (var medal in game.Achievements.Where(m => m.Type is 16 or 64))
        {
            for (int i = 0; i < medal.Targets.Length; i++)
            {
                int id = medal.Targets[i];
                var item = game.Decor(id);
                if (id == 32065)
                {
                    Require(!item.Store && map.Economy.Voyages.Pools.Any(p => p.Rewards.Any(r => r.Id == id)), "Club soldier has an actual voyage source.");
                    game.State.Souvenirs[id] = 1;
                    Require(!game.AchievementUnlocked(medal.Id), "Unplaced cargo cannot complete the set.");
                }
                else Require(item.Store, "Other achievement decor has a retail shop entry.");
                game.ChooseDecor(item);
                Require(game.PendingDecor == item && !game.AchievementUnlocked(medal.Id), "Selecting an item does not count.");
                Place(() => game.PendingDecor == null);
                Require(game.AchievementUnlocked(medal.Id) == (i == medal.Targets.Length - 1), "Every distinct placed item is required.");
            }
        }
        Require(game.State.MedalDates.Count == 29 && game.State.NewMedals.Count == 28, "All medals can be earned through island actions.");
        saved = game.ExportSave();
        var resumed = new GoldenIslandGame(map, saved, clock: () => now + 300);
        Require(resumed.ExportSave() == saved, "All 29 timestamps, sale totals, balances and read flags survive restart.");
        Console.WriteLine("29 Golden Island medals passed: first arrival, four mainland club tiers, hotel, land, construction, five shop upgrades, 500 sales, shell tree, both complete sets, legacy migration and replay.");
    }
}
