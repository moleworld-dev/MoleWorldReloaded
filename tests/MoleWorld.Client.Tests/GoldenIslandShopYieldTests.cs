using System.Numerics;
using MoleWorld.Client.Regions;

internal static class GoldenIslandShopYieldTests
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    internal static void Run(IslandMap map)
    {
        GoldenIslandOnlineTests.Run(map);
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
        CheckStalls(map);
        CheckSales(map);
        CheckDailyBuild(map);
        Console.WriteLine("Golden Island shops passed: five stalls, 20 products, construction, membership, upgrades, staff, quests and cold reload.");
    }

    private static GoldenIslandGame StaffOne(IslandMap map, Func<long> clock)
    {
        var game = new GoldenIslandGame(map, null, clock: clock);
        foreach (var medal in game.Achievements) game.State.MedalDates[medal.Id] = clock();
        game.State.Staff = 1;
        game.State.Coins = 1_000_000;
        game.State.Potatoes = 100;
        game.State.Experience = 15_000_000;
        game.State.HouseLevel = 5;
        return game;
    }

    private static IslandShop Construct(GoldenIslandGame game, IslandBlueprint plan)
    {
        game.ToggleBlueprint(plan);
        var spot = game.Map.Walkable.Select(IslandTile.Read).First(tile => game.CanPlacePending(tile, false));
        Check(game.ConfirmPlacement(spot, false), $"Place stall {plan.Id}");
        return game.State.Shops.Single(s => s.Site == spot);
    }

    private static void CheckStalls(IslandMap map)
    {
        int products = 0;
        foreach (var plan in map.Economy.Buildings)
        {
            long now = 1_800_000_000;
            var game = StaffOne(map, () => now);
            var state = game.State;
            var shop = Construct(game, plan);
            var target = new IslandEditTarget(shop.Id, shop.Site);
            var site = game.InspectConstruction(target, now)!.Value;
            Check(site.Removable && site.Duration == (plan.Id <= 30102 ? 1800 : 3600) &&
                site.Shells(now) == 1 && game.AvailableStaff == 0, $"Construction quote {plan.Id}");
            int afterOrder = state.Coins;
            Check(game.DeleteEdit(target) && state.Coins == afterOrder && game.AvailableStaff == 1 &&
                !game.SpeedConstruction(site, now), "Removing a worksite releases its builder and invalidates its quote.");
            now++;
            shop = Construct(game, plan);
            target = new(shop.Id, shop.Site);
            site = game.InspectConstruction(target, now)!.Value;
            state.Potatoes = 0;
            Check(!game.SpeedConstruction(site, now) && shop.ConstructionReady == site.ReadyAt, "Cannot pay with zero shells.");
            state.Potatoes = 100;
            Check(game.SpeedConstruction(site, now) && game.AvailableStaff == 0 && !game.CanDeleteEdit(target) &&
                !game.SpeedConstruction(site, now) && state.Potatoes == 99, "Only one pending payment per stall.");
            var loaded = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
            Check(loaded.AvailableStaff == 1 && loaded.State.Potatoes == 99 &&
                loaded.State.Shops.Single(s => s.Site == target.Site).ConstructionReady == 0, "Paid work survives closing immediately.");
            game.AdvanceConstruction(.499);
            game.AdvanceTimers(now);
            Check(game.AvailableStaff == 0 && shop.ConstructionReady > 0, "A builder is still occupied at 499 ms.");
            game.AdvanceConstruction(.001);
            game.AdvanceTimers(now);
            Check(game.AvailableStaff == 1 && shop.ConstructionReady == 0 && state.Experience == loaded.State.Experience &&
                state.Popularity == loaded.State.Popularity, "Live and cold quick-build settle the same reward.");
            foreach (var product in map.Economy.Products.Where(p => p.Shop == plan.Id).OrderBy(p => p.Level))
            {
                if (product.Level > shop.Level)
                {
                    var upgrade = game.ShopUpgrade(shop)!;
                    game.UpgradeShop(shop, now);
                    Check(shop.UpgradeReady == now + upgrade.Seconds && game.AvailableStaff == 1, "Upgrading needs no seller.");
                    now = shop.UpgradeReady - 1;
                    int before = state.Potatoes;
                    Check(game.FinishShopUpgrade(shop, now) && !game.FinishShopUpgrade(shop, now) &&
                        shop.Level == product.Level && state.Potatoes == before - 1, "Upgrade a grade once.");
                }
                game.SelectProduct(shop, product.Id);
                int gold = state.Coins, shells = state.Potatoes;
                game.Trade(shop, now);
                Check(shop.SaleReady == now + product.Seconds && game.AvailableStaff == 0 &&
                    state.Coins == gold - product.Coins && state.Potatoes == shells - product.Shells &&
                    shop.SpeedCost(now) == (product.Seconds + 3599) / 3600, $"Sale quote {product.Id}");
                if (product.Seconds > 3600)
                    Check(shop.SpeedCost(shop.SaleReady - 3601) == 2 && shop.SpeedCost(shop.SaleReady - 3600) == 1,
                        "Round up each partial hour.");
                now = shop.SaleReady - 1;
                Check(game.SpeedSale(shop, now) && !game.SpeedSale(shop, now) && shop.CanCollect(now) &&
                    game.AvailableStaff == 1 && state.Potatoes == shells - product.Shells - 1 &&
                    state.Coins == gold - product.Coins, "Quick sale releases the worker before collection.");
                var expected = game.SaleYield(product, now);
                Check(game.Trade(shop, now) == expected && shop.JobReady == 0 && !shop.SaleFinished &&
                    state.Coins == gold - product.Coins + expected.Gold && game.AvailableStaff == 1, $"Collect {product.Id}");
                products++;
            }
        }
        Check(products == 20, "All shop products covered.");
    }

    private static void CheckSales(IslandMap map)
    {
        long now = 1_800_000_000;
        var game = StaffOne(map, () => now);
        var other = Construct(game, game.Blueprint(30102));
        now -= 60;
        game.AdvanceTimers(now);
        Check(other.ConstructionReady == now + 1800, "A clock rollback restarts only the current job.");
        now = other.ConstructionReady;
        game.AdvanceTimers(now);
        var first = game.State.Shops.Single(s => s.Starter);
        game.State.HasCollected = game.State.CactusQuestDone = true;
        game.State.NextQuest = 5;
        Check(game.AcceptBranQuest(5, now), "Accept the sale quest.");
        game.Trade(first, now);
        now -= 90;
        game.AdvanceTimers(now);
        Check(first.SaleReady == now + 300 && game.State.MelonReady == first.SaleReady, "Rollback restarts melon sale.");
        now = first.SaleReady - 1;
        game.Trade(other, now);
        int coins = game.State.Coins;
        Check(other.JobReady == 0 && game.AvailableStaff == 0 && game.State.NextQuest == 5, "Seller is still occupied.");
        now++;
        game.AdvanceTimers(now);
        Check(game.AvailableStaff == 1 && game.ReadyBranQuest == 5 && game.State.NextQuest == 5 && game.State.Coins == coins,
            "Natural sale posts action 14 without collecting the sale.");
        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        Check(game.ReadyBranQuest == 5 && !game.ClaimBranQuest(6) && game.ClaimBranQuest(5) &&
            !game.ClaimBranQuest(5) && game.AcceptBranQuest(6, now), "Claim the offline sale only once before collecting the flag.");
        first = game.State.Shops.Single(s => s.Starter);
        other = game.State.Shops.Single(s => !s.Starter);
        game.CancelShopSale(first, now);
        game.Trade(other, now);
        Check(first.CanCollect(now) && !game.SpeedSale(first, now) && other.SaleReady > now && game.AvailableStaff == 0,
            "A seller can work a second stall while the first flag stays on screen after reloading.");
        Check(game.Trade(first, now) != null && game.ReadyBranQuest == 6 && game.AvailableStaff == 0 &&
            game.ClaimBranQuest(6) && game.State.NextQuest == 7,
            "Action 4 pays the first flag without releasing the seller twice.");
    }

    private static void CheckDailyBuild(IslandMap map)
    {
        long now = 1_800_000_000;
        foreach (bool started in new[] { false, true })
        {
            var game = StaffOne(map, () => now);
            game.OpenDaily(now);
            var state = game.State;
            state.DailyQueue = [9];
            if (!started) Check(game.AcceptDaily(state.DailyDay, 9, now), "Accept before building.");
            game.ChooseDecor(game.Decor(14249), fromStore: true);
            var tile = map.Walkable.Select(IslandTile.Read).First(t => game.CanPlacePending(t, false));
            Check(game.ConfirmPlacement(tile, false) && state.Decor.Single().ConstructionReady > now, "Start the sun lounger.");
            if (started) Check(game.AcceptDaily(state.DailyDay, 9, now), "Accept during construction.");
            Check(state.DailyProgress == 1, "Building credits the start of construction.");
            now = state.Decor.Single().ConstructionReady;
            var restored = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
            Check(restored.State.DailyProgress == 1 && restored.State.Decor.Single().ConstructionReady == 0,
                "Completion after reload cannot double-credit construction.");
        }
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
