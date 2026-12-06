using System.Numerics;
using MoleWorld.Client.Regions;

internal static class GoldenIslandInteractiveShopTests
{
    internal static void Run(IslandMap map)
    {
        long now = 1_800_000_000;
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
        Require(game.DecorConstructionSpeedCost(worksite, now) == 6, "the WC quotes six shells at the start of its 12-hour build");
        long originalReady = worksite.ConstructionReady;
        now = originalReady - 7_200;
        int beforeShells = game.State.Potatoes;
        Require(game.DecorConstructionSpeedCost(worksite, now) == 1 &&
            game.SpeedDecorConstruction(worksite, now) && game.State.Potatoes == beforeShells - 1 &&
            game.AvailableStaff == 1 && game.BeachWashRoom != null && !game.SpeedDecorConstruction(worksite, now),
            "construction acceleration rechecks the stored worksite, spends once and releases its worker");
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
        var placedPet = Buy(pet);
        var petTarget = new IslandEditTarget(pet.Id, placedPet.Site);
        Require(pet.Roaming && game.CanResidentWalk(placedPet.Site) && game.DecorApproach(placedPet, game.Position) != null,
            "a bought roaming pet has an editable home and allows actors to walk through it");
        var production = game.DecorProduction(placedPet, now);
        var expectedYield = production.GetValueOrDefault().Yield;
        Require(production is { RemainingSeconds: 0, IntervalSeconds: 86_400 } &&
            game.CollectDecorProduction(petTarget, now) == expectedYield &&
            game.CollectDecorProduction(petTarget, now) == null, "the pet's first payout collects once");
        game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now + 86_399);
        Require(game.CollectDecorProduction(petTarget, now + 86_399) == null &&
            game.CollectDecorProduction(petTarget, now + 86_400) == expectedYield,
            "a roaming pet's exact cooldown survives a cold load");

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

    private static void Require(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }
}
