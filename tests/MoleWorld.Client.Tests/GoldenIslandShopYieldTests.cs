using System.Numerics;
using MoleWorld.Client.Regions;

internal static class GoldenIslandShopYieldTests
{
    internal static void Run(IslandMap map)
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }
        long now = 1_800_000_000;
        var game = new GoldenIslandGame(map, null, clock: () => now);
        var state = game.State;
        // Isolate shop income from separate quest and medal rewards.
        foreach (var medal in game.Achievements) state.MedalDates[medal.Id] = now;
        state.NextQuest = map.Economy.Quests[^1].Id + 1;
        state.Staff = 5;
        state.Experience = 15_000_000;
        state.HouseLevel = 5;
        state.XpCardUntil = now + 86_400;
        state.XpCardPercent = 150;
        state.GoldCardUntil = now + 10_800;
        state.GoldCardPercent = 120;
        var shop = state.Shops.Single(s => s.Starter);
        var melon = game.Product(shop);
        Check(game.SaleYield(melon, now) == new IslandShopYield(71, 48, 129), "VIP3 applies separately after each card");
        var initial = (state.Coins, state.Experience, state.Popularity);
        state.HouseUpgradeReady = now + 1800;
        game.Trade(shop, now);
        now += melon.Seconds;
        Check(game.SaleYield(melon, now) == new IslandShopYield(71, 48, 0), "no shop popularity while the hotel is upgrading");
        game.Trade(shop, now);
        Check(state.Coins == initial.Coins - melon.Coins + 71 && state.Experience == initial.Experience + 48 &&
            state.Popularity == initial.Popularity, "normal purchase and sale settle the same rewards as the quote");
        now = state.HouseUpgradeReady;
        game.AdvanceTimers(now);
        Check(game.SaleYield(melon, now).Popularity == 129 && game.SaleYield(melon, state.GoldCardUntil).Gold == 59,
            "popularity resumes when the hotel finishes; expired coin card is omitted from future estimates");
        var plan = game.Blueprint(30105);
        Check(plan is { RewardGold: 0, RewardXp: 1500, RewardPopularity: 2000 } &&
            map.Economy.Buildings.Where(b => b.Id != plan.Id).All(b => b is { RewardGold: 0, RewardXp: 0, RewardPopularity: 0 }),
            "only the barbecue shop has an original completion payout");
        game.ToggleBlueprint(plan);
        foreach (var tile in map.Walkable.Select(IslandTile.Read).OrderBy(t => Vector2.DistanceSquared(t.Center, game.Position)))
        {
            game.ToPoint(tile.Center);
            while (game.Walking) game.Step(1);
            if (game.PendingBuild == null) break;
        }
        var barbecue = state.Shops.Single(s => s.Id == plan.Id);
        var beforeBuild = (state.Coins, state.Experience, state.Popularity);
        Check(barbecue.ConstructionReady == now + plan.Seconds, "barbecue stall ordered through normal construction");
        now = barbecue.ConstructionReady;
        var restored = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        Check(restored.State.Coins == beforeBuild.Coins && restored.State.Experience == beforeBuild.Experience + 2430 &&
            restored.State.Popularity == beforeBuild.Popularity + 3240, "cold load pays finished construction once with XP card and membership");
        var loaded = new GoldenIslandGame(map, restored.ExportSave(), clock: () => now);
        var completed = loaded.State.Shops.Single(s => s.Id == plan.Id);
        Check(completed.ConstructionReady == 0 && loaded.State.Experience == restored.State.Experience &&
            loaded.State.Popularity == restored.State.Popularity, "completed shop does not pay again after reopening");
        loaded.UpgradeShop(completed, now);
        Check(completed.UpgradeReady > now, "barbecue shop upgrade starts");
        now = completed.UpgradeReady;
        loaded.AdvanceTimers(now);
        Check(completed.Level == 2 && loaded.State.Experience == restored.State.Experience &&
            loaded.State.Popularity == restored.State.Popularity, "ordinary shop upgrade does not repeat the construction award");
        CheckGymConstruction(map);
        Console.WriteLine("Golden Island shop yield passed: card rounding, membership, hotel restriction, initial construction, upgrade and cold reload.");
    }

    private static void CheckGymConstruction(IslandMap map)
    {
        long now = 1_800_000_000;
        var game = new GoldenIslandGame(map, null, clock: () => now);
        game.State.Coins = 500_000;
        game.State.Potatoes = 100;
        game.State.Experience = 15_000_000;
        game.State.Staff = 5;
        game.State.HouseLevel = 5;

        void PlaceSelected()
        {
            foreach (var tile in map.Walkable.Select(IslandTile.Read).OrderBy(t => Vector2.DistanceSquared(t.Center, game.Position)))
            {
                game.ToPoint(tile.Center);
                while (game.Walking) game.Step(1);
                if (game.PendingBuild == null && game.PendingDecor == null) return;
            }
            throw new InvalidOperationException("Could not place the selected island facility.");
        }

        var oldPlan = game.Blueprint(30102);
        game.ToggleBlueprint(oldPlan);
        PlaceSelected();
        game.ChooseDecor(game.Decor(GoldenIslandGame.IslandGymId));
        PlaceSelected();
        var newPlan = game.Blueprint(30103);
        game.ToggleBlueprint(newPlan);
        PlaceSelected();
        var wc = game.Decor(32035);
        game.ChooseDecor(wc);
        PlaceSelected();

        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        var oldShop = game.State.Shops.Single(s => s.Id == oldPlan.Id);
        var newShop = game.State.Shops.Single(s => s.Id == newPlan.Id);
        var worksite = game.State.Decor.Single(d => d.Id == wc.Id);
        if (oldShop.ConstructionReady != now + oldPlan.Seconds || newShop.ConstructionReady != now + newPlan.Seconds / 2 ||
            newShop.ConstructionDuration != newPlan.Seconds / 2 || worksite.ConstructionReady != now + wc.BuildSeconds / 2 ||
            worksite.ConstructionDuration != wc.BuildSeconds / 2)
            throw new InvalidOperationException("The gym must halve only new island construction and preserve each job's duration across reload.");
        now = newShop.ConstructionReady;
        game.AdvanceTimers(now);
        var upgrade = game.ShopUpgrade(newShop)!;
        game.UpgradeShop(newShop, now);
        if (newShop.UpgradeReady != now + upgrade.Seconds)
            throw new InvalidOperationException("The gym must leave the separate shop upgrade timer at its original duration.");
    }
}
