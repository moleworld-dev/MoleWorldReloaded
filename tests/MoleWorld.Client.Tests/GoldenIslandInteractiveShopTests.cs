using System.Numerics;
using MoleWorld.Client.Regions;

internal static class GoldenIslandInteractiveShopTests
{
    internal static void Run(IslandMap map)
    {
        long now = 1_800_000_000;
        VerifyDecorCatalog(map, now);
        VerifyPlacementSources(map, now);
        var game = new GoldenIslandGame(map, null, clock: () => now);
        var land = map.Walkable.Select(IslandTile.Read).ToArray();
        game.State.Coins = 200_000;
        game.State.Potatoes = 250;
        game.State.Experience = 15_000_000;
        game.State.NextQuest = map.Economy.Quests[^1].Id + 1;
        foreach (var medal in game.Achievements) game.State.MedalDates[medal.Id] = now;

        PlacedDecor Buy(IslandDecor item)
        {
            game.ChooseDecor(item);
            Require(game.PendingDecor == item, $"selected {item.Id}");
            return PlaceSelected(item);
        }

        PlacedDecor PlaceSelected(IslandDecor item)
        {
            foreach (var site in land.OrderBy(site => Vector2.DistanceSquared(game.Position, site.Center)))
            {
                game.ToPoint(site.Center);
                while (game.Walking) game.Step(1);
                if (game.PendingDecor == null) return game.State.Decor.Last(placed => placed.Id == item.Id);
            }
            throw new InvalidOperationException($"No land placement for {item.Id}");
        }

        var wc = game.Decor(GoldenIslandGame.BeachWashRoomId);
        Require(wc is { GameId: 8, BuildSeconds: 43_200, AccelerateSecondsPerShell: 7_200, NeedsWorker: true, Limit: 1 },
            "the beach WC has its original game, build duration and one worker");
        game.ChooseDecor(wc);
        Require(game.PendingDecor == null, "the beach WC cannot be selected without an available worker");
        game.State.Staff = 1;
        var worksite = Buy(wc);
        var room = new IslandEditTarget(wc.Id, worksite.Site);
        Require(game.State.Coins == 200_000 - wc.Coins && game.AvailableStaff == 0 &&
            !game.CanResidentWalk(worksite.Site) && worksite.ConstructionReady == now + wc.BuildSeconds &&
            game.FinishWashRoomRound(room, false, 5, 2, now) == null,
            "purchase reserves the footprint and worker, and the worksite cannot play a reward game");

        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        worksite = game.State.Decor.Single(placed => placed.Id == wc.Id);
        var quote = game.InspectConstruction(room, now) ?? throw new InvalidOperationException("No beach WC quote.");
        Require(!quote.Removable && quote.Shells(now) == 6, "the WC quotes six shells at the start of its 12-hour build");
        long originalReady = worksite.ConstructionReady;
        now = originalReady - 7_200;
        int beforeShells = game.State.Potatoes;
        Require(quote.Shells(now) == 1 && game.SpeedConstruction(quote, now) && game.State.Potatoes == beforeShells - 1 &&
            game.AvailableStaff == 0 && game.BeachWashRoom == null && !game.SpeedConstruction(quote, now),
            "construction acceleration rechecks the worksite and spends once before the worker is released");
        var restored = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        restored.AdvanceTimers(now);
        Require(restored.AvailableStaff == 1 && restored.BeachWashRoom != null && restored.State.Potatoes == beforeShells - 1,
            "a cold restart during the animation keeps the payment and settles the completed room");
        game.AdvanceConstruction(.499);
        game.AdvanceTimers(now);
        Require(game.AvailableStaff == 0 && game.BeachWashRoom == null, "no early completion at 499 ms");
        game.AdvanceConstruction(.001);
        game.AdvanceTimers(now);
        Require(game.AvailableStaff == 1 && game.BeachWashRoom != null && !game.SpeedConstruction(quote, now),
            "the 500 ms completion releases the worker and invalidates the quote");
        game.ChooseDecor(wc);
        Require(game.PendingDecor == null, "only one finished beach WC can be purchased");
        Require(game.FinishWashRoomRound(room, false, 0, 0, now) == new IslandShopYield() && game.WashRoomRemaining(now) == 0,
            "zero-score rounds leave the available challenge intact");
        Require(game.FinishWashRoomRound(room, false, 15, 6, now) == new IslandShopYield(6, 15, 0) &&
            game.WashRoomRemaining(now) == 43_200, "only a positive completed reward round starts the 12-hour cooldown");
        Require(game.FinishWashRoomRound(room, true, 15, 6, now) == new IslandShopYield() &&
            game.FinishWashRoomRound(room, false, 15, 6, now) == new IslandShopYield() &&
            game.WashRoomRemaining(now) == 43_200, "practice and replay cannot claim a second award");

        Buy(game.Decor(32021));
        Require(game.StoreEdit(room), "the completed beach WC follows the original storable flag");
        game.ChooseDecor(wc);
        Require(game.PendingDecor == null && game.PlaceWarehouse(room.Id, room.Site, false),
            "storage preserves the one-copy shop limit and allows re-placement");
        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        Require(game.WashRoomRemaining(now + 43_199) == 1 && game.WashRoomRemaining(now + 43_200) == 0,
            "moving through storage and cold load preserve the reward deadline");
        beforeShells = game.State.Potatoes;
        Require(game.ResetWashRoom(now) && game.WashRoomRemaining(now) == 0 && game.State.Potatoes == beforeShells - 1 &&
            !game.ResetWashRoom(now), "challenge reset spends one shell only during a cooldown");

        var pet = game.Decor(14157);
        game.ChooseDecor(pet);
        int petXp = game.State.Experience, petPopularity = game.State.Popularity;
        beforeShells = game.State.Potatoes;
        Require(game.PendingDecor == null && game.BuyAnimal(pet, game.Position) &&
            game.State.Experience == petXp + pet.Xp && game.State.Popularity == petPopularity + pet.Popularity &&
            game.State.Potatoes == beforeShells - pet.Shells, "animal purchase grants the catalog values without a placement");
        var placedPet = game.State.Decor.Single(d => d.Id == pet.Id);
        var petTarget = new IslandEditTarget(pet.Id, placedPet.Site);
        Require(pet.Roaming && game.CanResidentWalk(placedPet.Site) && !game.IsEditTarget(petTarget),
            "a bought roaming pet has no editable footprint");
        var production = game.DecorProduction(placedPet, now);
        var expectedYield = production.GetValueOrDefault().Yield;
        Require(production is { RemainingSeconds: 0, IntervalSeconds: 86_400 } &&
            game.CollectDecorProduction(petTarget, now) == expectedYield &&
            game.CollectDecorProduction(petTarget, now) == null, "the pet's first payout collects once");
        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now + 86_399);
        Require(game.CollectDecorProduction(petTarget, now + 86_399) == null &&
            game.CollectDecorProduction(petTarget, now + 86_400) == expectedYield,
            "a roaming pet's exact cooldown survives a cold load");

        var birds = game.Decor(14182);
        beforeShells = game.State.Potatoes;
        game.State.Decor.Add(new(birds.Id, placedPet.Site));
        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        Require(game.State.HasBirds && game.State.Decor.All(d => d.Id != birds.Id) && game.CanResidentWalk(placedPet.Site) &&
            !game.BuyAnimal(birds, game.Position) && game.State.Potatoes == beforeShells,
            "older island birds migrate without occupying a tile, a new payment or a duplicate flock");

        const int directGiftId = 32065;
        var directGift = game.Decor(directGiftId);
        var giftPool = map.Economy.Voyages.Pools.First(pool => pool.Rewards.Any(gift => gift.Id == directGiftId));
        game.State.LastSailingMap = giftPool.Map;
        game.State.LastSailingCrew = giftPool.Crew;
        game.State.Cargo.Add(directGiftId);
        Require(game.ClaimShipGift(directGiftId, now), "select a recurring decoration directly from returned cargo");
        var giftPlacement = PlaceSelected(directGift);
        Require(game.DecorProduction(giftPlacement, now) is { RemainingSeconds: 0 } && !game.State.Cargo.Contains(directGiftId),
            "direct voyage placement starts its first batch ready and consumes the cargo once");

        var fragment = map.Economy.Voyages.Fragments.First(row => row.Store);
        beforeShells = game.State.Potatoes;
        Require(game.BuyFragment(fragment.Id) && !game.BuyFragment(fragment.Id) &&
            game.State.Potatoes == beforeShells - fragment.Shells && game.State.Expansion == 0,
            "map fragment purchase charges once and leaves land ownership intact");
        Require(map.Economy.LevelUnlocks(29).Select(item => item.Id).Order().SequenceEqual([14117, 14204]) &&
            map.Economy.LevelUnlocks(18).Any(item => item.Id == 30101) &&
            !map.Economy.LevelUnlocks(18).Any(item => item.Id == wc.Id),
            "the level-up panel uses the original level-specific unlock flags for decorations and shops");
        Console.WriteLine("Golden Island interactive shop passed: washroom placement, stock limits, cooldown, reward eligibility, pet output, map fragments.");
    }

    private static void VerifyDecorCatalog(IslandMap map, long now)
    {
        var land = map.Walkable.Select(IslandTile.Read).ToArray();
        var water = map.Economy.Water.Select(IslandTile.Read).ToArray();
        var full = new GoldenIslandGame(map, null, 151_689_441, () => now);
        full.State.Coins = 300_000_000;
        full.State.Potatoes = 100_000;
        full.State.Staff = 1;
        int repeated = 0, aquatic = 0;
        foreach (var item in map.Economy.Decor)
        {
            // NewSceneVillageMenuLayer.canBuyMultiple: requires zero build time on the island.
            bool draft = item.Store && item.RestPlace != 2 && item.Id != 14182;
            bool repeat = draft && (item.Id is >= 17101 and <= 17104 ||
                item.BuildSeconds == 0 && !item.NeedsWorker && item.Limit == 0 && item.Shells == 0);
            full.ChooseDecor(item, fromStore: true);
            Check(full.PendingPlacementId == (draft ? item.Id : 0) && full.State.Coins == 300_000_000 &&
                full.State.Potatoes == 100_000, $"island draft and balance for {item.Id}: {full.Status}");
            Check(full.CanBuyAnother(item.Id) == repeat, $"island repeat rule for {item.Id}");
            if (!repeat) continue;

            var game = new GoldenIslandGame(map, null, 151_689_441, () => now);
            foreach (var medal in game.Achievements) game.State.MedalDates[medal.Id] = now;
            game.State.NextQuest = map.Economy.Quests[^1].Id + 1;
            game.State.Coins = item.Coins - 1;
            Check(item.Coins > 0 && !game.CanBuyAnother(item.Id), $"island {item.Id} stops one bean short");
            game.State.Coins = 2 * item.Coins;
            IslandTile PlaceOne()
            {
                game.ChooseDecor(item, fromStore: true);
                Check(game.PendingPlacementId == item.Id, $"start island draft {item.Id}: {game.Status}");
                var sites = item.Kind == 36 ? water : land;
                var site = sites.First(t => game.CanPlacePending(t, false));
                Check(game.ConfirmPlacement(site, false), $"place island item {item.Id}: {game.Status}");
                return site;
            }
            var first = PlaceOne();
            Check(game.State.Coins == item.Coins && game.CanBuyAnother(item.Id), $"island {item.Id} at exact price");
            var second = PlaceOne();
            var copy = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
            bool Present(IslandTile site) => item.Id == 32020 ? copy.State.Cacti.Contains(site) :
                copy.State.Decor.Any(d => d.Id == item.Id && d.Site == site);
            Check(first != second && Present(first) && Present(second) && copy.State.Coins == 0 &&
                !copy.CanBuyAnother(item.Id), $"island {item.Id} saved both orders and spent the balance");
            if (item.Kind == 36) aquatic++;
            repeated++;
        }
        Console.WriteLine($"Island decor: {map.Economy.Decor.Count(i => i.Store)} retail items, " +
            $"{repeated} placed twice and reloaded including {aquatic} water items.");
    }

    private static void VerifyPlacementSources(IslandMap map, long now)
    {
        var game = new GoldenIslandGame(map, null, 15_000_000, () => now);
        var decor = game.Decor(14218);
        game.State.XpCardPercent = 150;
        game.State.XpCardUntil = now + 3600;
        int xp = game.State.Experience, popularity = game.State.Popularity;
        game.State.Coins = 2 * decor.Coins;
        game.State.Souvenirs[decor.Id] = 1;
        foreach (var medal in game.Achievements) game.State.MedalDates[medal.Id] = now;
        IslandTile Free() => map.Walkable.Select(IslandTile.Read).First(t => game.CanPlacePending(t, false));
        game.ChooseDecor(decor, fromStore: true);
        var first = Free();
        Require(game.ConfirmPlacement(first, false) && game.CanBuyAnother(decor.Id) &&
            game.State.Coins == decor.Coins && game.Stock(decor.Id) == 1, "the store keeps voyage stock separate from paid orders");
        Require(game.State.Experience == xp + (int)(75 * 1.18f) && game.State.Popularity == popularity + (int)(80 * 1.18f),
            "ordinary decor uses the XP card before the club rate and only the club rate for popularity");
        popularity = game.State.Popularity;
        game.State.HouseUpgradeReady = now + 1000;
        game.ChooseDecor(decor, fromStore: true);
        Require(!game.ConfirmPlacement(first, false) && game.PendingDecor == decor && game.State.Coins == decor.Coins,
            "invalid repeat leaves both funds and the preview intact");
        Require(game.ConfirmPlacement(Free(), true) && game.State.Decor[^1].Flipped && game.State.Coins == 0 &&
            !game.CanBuyAnother(decor.Id) && game.Stock(decor.Id) == 1, "the final affordable copy stops the sequence");
        Require(game.State.Popularity == popularity, "placement pauses popularity during a restaurant upgrade");
        game.State.HouseUpgradeReady = 0;
        xp = game.State.Experience;
        game.ChooseDecor(decor);
        Require(game.ConfirmPlacement(Free(), false) && game.Stock(decor.Id) == 0 && game.State.Coins == 0 &&
            game.State.Experience == xp && game.State.Popularity == popularity,
            "explicit placement from stock costs nothing and cannot repeat placement rewards");
        game.State.Coins = 100_000;
        game.State.Potatoes = 200;
        Require(game.CanBuyAnother(32020) && !game.CanBuyAnother(22012) && !game.CanBuyAnother(12001) &&
            !game.CanBuyAnother(14137) && !game.CanBuyAnother(14162), "only eligible island store items repeat");
        game.State.Staff = 1;
        var plan = game.Blueprint(30105);
        game.State.HouseLevel = 4;
        game.ToggleBlueprint(plan);
        Require(game.PendingBuild == null, "a level-four restaurant cannot unlock the grill");
        game.State.HouseLevel = 5;
        game.ToggleBlueprint(plan);
        var building = Free();
        game.State.Staff = 0;
        Require(!game.ConfirmPlacement(building, false) && game.State.Coins == 100_000,
            "recheck the reserved worker before charging for construction");
        game.State.Staff = 1;
        Require(game.ConfirmPlacement(building, false) && game.State.Coins == 100_000 - plan.Coins && game.PendingBuild == null,
            "an unlocked shop charges once at confirmation");
    }

    private static void Check(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException(label);
    }

    private static void Require(bool passed, string label)
    {
        Check(passed, label);
        Console.WriteLine("PASS " + label);
    }
}
