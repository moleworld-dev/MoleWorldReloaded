using MoleWorld.Simulation;

internal static class ProductionTests
{
    internal static void RunLumberMillQuest(DateTimeOffset start)
    {
        Tile spawn = new(19, 23), mill = new(22, 19), nearLog = new(28, 18), farLog = new(81, 33);
        var map = new FarmMap(90, 45, spawn, [], siteAnchors: new Dictionary<Tile, Tile>());
        var home = FarmGame.CreateEstate(map, start, [], startTutorial: true);
        var game = TutorialQuestTests.LoadQuest(start, home.Save(), 18, xp: 4000, phase: 1, progress: 4, map: map);
        Check(game.ClaimQuest() && game.ActiveQuest is { Id: 19, Action: "req_own", Quantity: 1, TakeLevel: 7, Experience: 180 } quest &&
            quest.Objects.SequenceEqual([FarmGame.LumberMillId]) && game.AwaitingQuestAcceptance && game.AcceptQuest(start),
            "claim #18 and accept the unique finished mill objective #19");
        game.SceneAssignsResidenceWorkers = true;
        int coins = game.Coins, xp = game.Experience;
        Check(game.SelectConstruction(FarmGame.LumberMillId) && game.PlaceConstruction(mill, start) && game.Coins == coins - 200 &&
            game.Experience == xp && game.AvailableResidentCount == 3 && !game.CanClaimQuest &&
            !game.TryCollectProduction(mill, start) && game.GetProduction(mill, start) == null,
            "purchase pays only the price and creates a waiting worksite");
        Check(!game.AssignResidenceWorker(mill, spawn, start.AddMilliseconds(99)) && game.AssignResidenceWorker(mill, spawn, start.AddMilliseconds(100)) &&
            game.AvailableResidentCount == 2, "one resident leaves for the mill after the worksite calls");
        var crew = game.ResidenceWorkers[mill];
        var arrives = DateTimeOffset.FromUnixTimeMilliseconds(crew.ArrivesAt);
        var finish = arrives.AddHours(1);
        game.Update(0, arrives);
        Check(game.ResidenceWorkers[mill].EndsAt == finish.ToUnixTimeMilliseconds(), "the hour starts on the resident's arrival");
        game.Update(0, finish.AddMilliseconds(-1));
        Check(game.AvailableResidentCount == 2 && !game.CanClaimQuest && game.GetProduction(mill, finish) == null,
            "no quest credit or production clock before completion callback");
        game.Update(0, finish);
        Check(game.AvailableResidentCount == 3 && !game.ResidenceWorkers.ContainsKey(mill) && game.Experience == xp + 72 &&
            game.OwnedCount(FarmGame.LumberMillId) == 1 && game.CanClaimQuest && game.GetProduction(mill, finish) is
            { Coins: 30, Experience: 60, RemainingSeconds: 43200, RemainingMilliseconds: 43_200_000 },
            "completion releases the builder, applies construction XP and separately starts the 12-hour production clock");
        Check(game.ClaimQuest() && !game.ClaimQuest() && game.ActiveQuestId == 20 && game.Experience == xp + 72 + 180 &&
            !game.TryCollectProduction(mill, finish), "reward #19 is claimable immediately and independent of production");

        var secondLog = new Tile(28, 20);
        game.ApplyIslandAccountChange(100, 6, 0);
        Check(game.SelectConstruction(7001) && game.PlaceConstruction(nearLog, finish) &&
            game.PlaceConstruction(secondLog, finish) && game.PlaceConstruction(farLog, finish), "place two contributing logs and a distant log");
        var saved = game.Save();
        var ready = finish.AddHours(12);
        var justBefore = ready.AddMilliseconds(-1);
        Check(FarmGame.TryLoad(map, saved, justBefore, out var cooling) && cooling.GetProduction(mill, justBefore) is
            { RemainingSeconds: 1, RemainingMilliseconds: 1 } && !cooling.IsProductionReady(mill, justBefore) &&
            !cooling.TryCollectProduction(mill, justBefore), "the persisted production clock has one millisecond left");
        Check(FarmGame.TryLoad(map, saved, ready, out var restored) && restored.IsProductionReady(mill, ready) &&
            restored.GetProduction(mill, ready) is { Experience: 64, Coins: 30, RemainingMilliseconds: 0 },
            "cold load at the deadline counts only the two in-range logs");
        Check(restored.BuyBoostCard(20201, ready) && restored.BuyBoostCard(20203, ready) &&
            restored.EnrollWhaleEvent(ready) && restored.StartEventQuest(ManorEvent.Whale, ready),
            "apply both card bonuses while two residents are away on another job");
        xp = restored.Experience;
        coins = restored.Coins;
        List<int> actions = [];
        ProductionStatus? payout = null;
        restored.ProductionCollected += (site, output) =>
        {
            Check(payout == null && site == mill && restored.Coins == coins + output.Coins && restored.Experience == xp + output.Experience &&
                !restored.IsProductionReady(site, ready), "collection event runs once after committing balances and cooldown");
            payout = output;
        };
        restored.ActionCompleted += (action, id) => { if (action == FarmAction.Collect) actions.Add(id); };
        var footprintTile = map.Footprint(mill, ManorCatalog.Default.FindItem(FarmGame.LumberMillId)!).First(tile => tile != mill);
        Check(restored.IsProductionReady(footprintTile, ready) && restored.Click(footprintTile, ready) &&
            !restored.TryCollectProduction(mill, ready) &&
            restored.AvailableResidentCount == 1 && actions.SequenceEqual([FarmGame.LumberMillId]),
            "tapping a ready mill body settles immediately without moving or reserving residents");
        Check(payout is { Experience: 78, Coins: 36, Contributors: [{ Experience: 3 }, { Experience: 3 }] },
            "mill and log rewards are separately boosted and the snapshot includes contributions");
        Check(FarmGame.TryLoad(map, restored.Save(), ready, out var settled) && !settled.TryCollectProduction(mill, ready) &&
            settled.GetProduction(mill, ready) is { RemainingMilliseconds: 43_200_000 } && settled.Coins == coins + 36 &&
            settled.Experience == xp + 78 && settled.ActiveQuestId == 20 && !settled.ClaimQuest(),
            "a second save preserves payout and restarts the independent production clock once");
        var later = ready.AddDays(3);
        Check(FarmGame.TryLoad(map, settled.Save(), later, out var offline) && offline.TryCollectProduction(footprintTile, later) &&
            !offline.TryCollectProduction(mill, later) && offline.Experience == settled.Experience + 64 && offline.Coins == settled.Coins + 30,
            "multiple missed cycles expose one current collection and no expired card bonus");
        Console.WriteLine("PASS #19 lumber mill purchase, one worker, exact construction and production clocks, single quest reward, immediate body/flag collection, contributor bonuses, and real save/reload.");
    }

    internal static void Run(DateTimeOffset start)
    {
        var map = new FarmMap(90, 45, new(19, 23), [], siteAnchors: new Dictionary<Tile, Tile>());
        var game = LivestockTests.FundedProfile(map, start, shells: 500);
        List<int> receipts = [];
        void Record(FarmAction action, int item)
        {
            if (action == FarmAction.Collect) receipts.Add(item);
        }
        game.ActionCompleted += Record;
        var now = start;
        Tile mill = new(22, 19), mine = new(55, 25), well = new(34, 34);
        Tile log = new(28, 18), stone = new(61, 23);
        void Place(int id, Tile site)
        {
            Check(game.SelectConstruction(id) && game.PlaceConstruction(site, now), $"start placing {id} on {site}");
            game.Update(120, now);
            Check(game.GetStructureId(site) == id, $"placed {id} on {site}");
        }
        void At(DateTimeOffset when) { now = when; game.Update(0, now); }
        void Click(Tile site) { Check(game.Click(site, now), "walk to producer"); game.Update(120, now); }
        void Reload()
        {
            Check(FarmGame.TryLoad(map, game.Save(), now, out var restored), "production state reloads");
            game = restored;
            game.ActionCompleted += Record;
        }

        Place(FarmGame.EngineeringRoomId, new(74, 14));
        start = start.AddDays(1).AddMilliseconds(100); At(start);
        Place(FarmGame.LumberMillId, mill);
        Place(FarmGame.MineId, mine);
        Place(14122, well);
        Place(7001, log); Place(7001, new(81, 33));
        Place(8001, stone);
        // The headless courtyard dispatches the three idle builders beside their sites after 100ms.
        start = start.AddMilliseconds(100); At(start);
        Check(!game.IsProductionReady(mill, now) && game.GetProduction(well, now) == null, "no production during construction");
        At(start.AddHours(1));
        Check(game.GetProduction(mill, now) is { Experience: 62, Coins: 30, IntervalSeconds: 43200, RemainingSeconds: 43200,
            Contributors: [{ ItemId: 7001 }] } && game.GetProductionArea(mill).Contains(log), "wood within the mill area contributes");
        Check(game.GetProduction(well, now) is { Coins: 2, Experience: 0, RemainingSeconds: 0 }, "well's first reward is ready on completion");
        int coins = game.Coins, xp = game.Experience;
        Click(well); Reload(); Click(well);
        Check(game.Coins == coins + 2 && game.Experience == xp && game.GetProduction(well, now)?.RemainingSeconds == 43200,
            "gold-only well reward settles once");
        Check(receipts.SequenceEqual([14122]), "ready well emits one collection across a reload");
        At(start.AddHours(13).AddSeconds(-1)); Click(mill);
        Check(!game.IsProductionReady(mill, now), "not ready one second early");
        At(start.AddHours(13)); xp = game.Experience; coins = game.Coins;
        Click(mill); Reload(); Click(mill);
        Check(game.Coins == coins + 30 && game.Experience == xp + 62, "restored mill pays once");
        Check(receipts.SequenceEqual([14122, FarmGame.LumberMillId]), "early and repeated mill clicks stay silent");
        Check(game.UpgradeStructure(mill, now) && game.GetProduction(mill, now)?.IntervalSeconds == 21600 &&
            game.UpgradeStructure(mill, now) && game.GetProduction(mill, now)?.IntervalSeconds == 10800, "upgraded mill cooldown");
        At(start.AddDays(1));
        Check(game.GetProduction(mine, now) is { Experience: 201, Coins: 100, RemainingSeconds: 86400,
            Contributors: [{ ItemId: 8001 }] } && !game.UpgradeStructure(mine, now), "mine uses rocks and has no upgrades");
        At(start.AddDays(2)); xp = game.Experience; coins = game.Coins;
        Click(mine); Reload(); Click(mine);
        Check(game.Coins == coins + 100 && game.Experience == xp + 201, "mine collection survives re-entry");
        var previous = game.Save(); now = start.AddDays(9);
        Check(FarmGame.TryLoad(map, previous, now, out var later), "offline production load");
        game = later; coins = game.Coins; xp = game.Experience;
        Click(mine); Click(mine);
        Check(game.Coins == coins + 100 && game.Experience == xp + 201, "one collection after a week offline");

        Place(14152, new(70, 30));
        Check(game.StoreStructure(well, now) && game.StoredCount(14122) == 1, "store the well");
        var stock = game.StoredStructures.Single(s => s.Id == 14122);
        Check(stock.LastCollection.HasValue && FarmGame.TryLoad(map, game.Save(), now, out var restoredStock) &&
            restoredStock.PlaceStored(14122, 0, well, false, now) && restoredStock.StoredCount(14122) == 0 &&
            restoredStock.IsProductionReady(well, now) && !restoredStock.PlaceStored(14122, 0, well, false, now),
            "current stock retains the well's collection timestamp and retrieves once");

        now = new DateTimeOffset(2026, 11, 26, 10, 59, 0, TimeSpan.Zero);
        game = LivestockTests.FundedProfile(map, now);
        Place(14282, well);
        Check(game.GetProduction(well, now) is { Experience: 235, RemainingSeconds: 0 }, "18:59 daylight production with the 18% member bonus");
        At(now.AddMinutes(1)); Reload(); xp = game.Experience; Click(well);
        Check(game.Experience == xp + 471 && !game.IsProductionReady(well, now), "19:00 doubles the base before applying the float32 member rate at collection");

        var pets = LivestockTests.FundedProfile(map, now, xp: 4_000_000, shells: 100);
        Check(pets.BuyBoostCard(20201, now), "activate a growth card before buying the gray dog");
        xp = pets.Experience;
        Check(pets.BuyPet(14157) && pets.BonusCurrency == 22 && pets.Experience == xp + 1000,
            "buying the gray dog costs 75 shells and grants the unmodified catalog purchase XP");
        int dog = pets.ActivePets.Single().Key;
        Check(pets.ClaimPetGift(dog, now) == 707 && pets.Experience == xp + 1707 &&
            FarmGame.TryLoad(map, pets.Save(), now, out var restoredPets) && restoredPets.ClaimPetGift(dog, now) == 0,
            "the separate 500-XP gift pays the growth-card and member bonus once across reload");
        Console.WriteLine("PASS ordinary production: mill and mine contributions, well, offline cooldown, " +
            "235 daytime / 471 nighttime member XP, pet purchase +1000 and card/member gift +707.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
