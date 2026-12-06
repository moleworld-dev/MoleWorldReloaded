using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class QuestObjectiveCreditTests
{
    private const int Level43Xp = 15_674_250;
    private static readonly Tile Rock = new(106, 15), A = new(78, 15), B = new(85, 15), C = new(94, 15);
    private static readonly FarmMap Map = new(185, 36, new(83, 20), [],
        initialDecorations: [new(Rock, 8001), new(new(70, 20), FarmGame.GoodsWarehouseId)]);

    internal static void Run(DateTimeOffset now)
    {
        CheckMiningRocks(now);
        CheckFestivalDecorations(now);
        CheckYaliProperties(now);
        CheckTables(now);
        CheckSingleCopyAndTutorial(now);
        Quest95Tests.Run(now);
        // This workshop test checks both sides of the placement timing for quest 340.
        BouquetTests.Run(placementQuestOnly: true);
        Console.WriteLine("Objective credit passed. Verified quests 37–39, new, existing and warehoused objects, preserved partial/claimed rewards, early/late 42-to-43 activation, pre-existing and completed construction, quest 5, unique bridges, steps, snow clearance and bouquets.");
    }

    internal static void RunHousingAndRanch(DateTimeOffset now)
    {
        const int roundHouse = 5005, tent = 14034, chick = 10001;
        const int level18Xp = 207_250, level19Xp = 276_450;
        Tile formerHouse = new(30, 12), remodel = new(42, 17), tentSite = new(56, 20), ranch = new(68, 21);
        var map = new FarmMap(90, 45, new(33, 29), [formerHouse, remodel], initialDecorations: [new(new(60, 15), chick)]);
        var origin = FarmGame.CreateEstate(map, now,
            [new(formerHouse, roundHouse, 0, 4, 0), new(remodel, 5002, 0, 6, 0)], startTutorial: true);
        origin.ApplyIslandAccountChange(4000, 0, 0);
        var game = TutorialQuestTests.LoadQuest(now, origin.Save(), 72, level18Xp, phase: 2, map: map);
        Check(game.ActiveQuest is { TakeLevel: 18, Experience: 600, Story: 33 } && game.OwnedCount(roundHouse) == 1 &&
            game.AcceptQuest(now) && game.QuestProgress == 0,
            "#72 does not count the existing ordinary red round house on acceptance");
        int residents = game.ResidentCount, idle = game.AvailableResidentCount, coins = game.Coins, newResidents = 0;
        game.HouseResidentAdded += (_, count) => newResidents += count;
        Check(game.GetUpgradeLevel(remodel) == 2 && game.RemodelHouse(remodel, roundHouse, now) &&
            game.GetStructureId(remodel) == roundHouse && game.GetUpgradeLevel(remodel) == 2 &&
            game.ResidentCount == residents && game.AvailableResidentCount == idle && newResidents == 0 &&
            game.Coins == coins - 500 && game.Experience == level18Xp + 200 && game.CanClaimQuest,
            "remodeling a different house reports the acquisition without changing grade or residents");
        Check(game.ClaimQuest() && game.Experience == level18Xp + 800 &&
            game.ActiveQuest is { Id: 73, Experience: 620, Story: 34 } camping &&
            camping.Objects.SequenceEqual([14033, tent, 14035]) && game.AcceptQuest(now) &&
            game.SelectConstruction(tent) && game.PlaceConstruction(tentSite, now) && !game.CanClaimQuest,
            "the separate #72 receipt hands off to the three-color tent objective");
        game.Update(0, now.AddMilliseconds(100));
        var tentDue = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[tentSite].EndsAt);
        game.Update(0, tentDue);
        Check(game.GetLand(tentSite) == LandStage.Ready && game.CanClaimQuest && game.ClaimQuest() && game.ActiveQuestId == 74,
            "finishing the second tent color satisfies #73 and permits its separate receipt");

        var before = TutorialQuestTests.LoadQuest(now, origin.Save(), 77, level19Xp, phase: 2, map: map);
        Check(before.ActiveQuest is { TakeLevel: 19, Experience: 600, Story: 36 } && before.SelectConstruction(FarmGame.RanchId) &&
            before.PlaceConstruction(ranch, now), "the unique ranch can be ordered before accepting #77");
        var assigned = now.AddMilliseconds(100);
        before.Update(0, assigned);
        var ranchDue = DateTimeOffset.FromUnixTimeMilliseconds(before.ResidenceWorkers[ranch].EndsAt);
        Check(FarmGame.TryLoad(map, before.Save(), assigned, out var pending) &&
            pending.GetLand(ranch) == LandStage.Building && pending.AcceptQuest(assigned) && pending.QuestProgress == 0,
            "an already placed but unfinished unique ranch does not count on acceptance");
        pending.Update(0, ranchDue);
        Check(pending.GetLand(ranch) == LandStage.Ready && pending.CanClaimQuest,
            "finishing that ranch during the task fulfills it through the ordinary callback");

        before.Update(0, ranchDue);
        int completeXp = before.Experience;
        Check(before.GetLand(ranch) == LandStage.Ready && before.QuestProgress == 0 && before.AcceptQuest(ranchDue) &&
            before.CanClaimQuest && before.Experience == completeXp && before.ClaimQuest() && before.Experience == completeXp + 600,
            "an already finished unique ranch counts on acceptance without replaying its construction reward");
        Check(before.ActiveQuest is { Id: 78, Experience: 480, Story: 37 } hens && hens.Objects.SequenceEqual([chick, 10002]) &&
            before.OwnedCount(chick) == 1 && before.AcceptQuest(ranchDue) && before.QuestProgress == 0,
            "the following ordinary chicken objective does not pre-count an existing chicken");
        Console.WriteLine("PASS #72 remodel preserves grade and residents, #73 alternate tent, #77 finished and unfinished unique ranch, #78 existing chicken.");
    }

    private static void CheckYaliProperties(DateTimeOffset now)
    {
        const int pot = 14052, pinkHouse = 5004, levelElevenXp = 17350, levelThirteenXp = 37750;
        Tile oldPot = new(75, 15), redHouse = new(94, 15), oldPinkHouse = new(98, 25), pinkSite = new(80, 9), potSite = new(76, 22);
        var map = new FarmMap(185, 36, new(83, 20), [oldPot, redHouse, oldPinkHouse]);
        var original = FarmGame.CreateEstate(map, now, [new(oldPot, pot, 0, 4, 0), new(redHouse, 5001, 0, 5, 0),
            new(oldPinkHouse, pinkHouse, 0, 4, 0)], startTutorial: true);
        original.ApplyIslandAccountChange(2000, 0, 0);
        var game = TutorialQuestTests.LoadQuest(now, original.Save(), 41, levelElevenXp, phase: 2, map: map);
        Check(game.Level == 11 && game.ActiveQuest is { Id: 41, TakeLevel: 13, Quantity: 1 } &&
            !game.CanAcceptQuest && !game.CanSelectConstruction(pot) && game.CanSelectConstruction(pinkHouse),
            "the pink roof is a normal level-eleven retail design while the flowerpot and its quest unlock at thirteen");
        Check(game.BeginFishing() && game.CompleteFishing(1, levelThirteenXp - game.Experience) && game.Level == 13 &&
            game.AcceptQuest(now) && game.OwnedCount(pot) == 1 && !game.CanClaimQuest,
            "the pre-existing flowerpot does not count when #41 is accepted at its original level");
        int coins = game.Coins, xp = game.Experience, workers = game.AvailableResidentCount;
        Check(game.SelectConstruction(pot) && game.PlaceConstruction(potSite, now) && game.GetLand(potSite) == LandStage.Ready &&
            game.CanClaimQuest && game.Coins == coins - 200 && game.Experience == xp + 78 && game.AvailableResidentCount == workers &&
            game.GetProduction(potSite, now) == null,
            "placing a new flowerpot is immediate and supplies no separate crop, employee or production timer");
        game = Reload(game, now);
        Check(game.GetStructureId(potSite) == pot && game.CanClaimQuest && game.ClaimQuest() && game.ActiveQuestId == 42 &&
            game.Experience == xp + 78 + 240, "the placed flowerpot and unclaimed receipt survive disk, with one manual reward");

        game = TutorialQuestTests.LoadQuest(now, game.Save(), 43, game.Experience, phase: 2, map: map);
        Check(game.ActiveQuest is { Id: 43, TakeLevel: 13, Story: 17 } && game.AcceptQuest(now) &&
            game.OwnedCount(pinkHouse) == 1 && !game.CanClaimQuest, "already finished ordinary pink roofs do not count for #43");
        var remodel = Reload(game, now);
        workers = remodel.ResidentCount;
        coins = remodel.Coins;
        Check(remodel.RemodelHouse(redHouse, pinkHouse, now) && remodel.GetStructureId(redHouse) == pinkHouse &&
            remodel.GetUpgradeLevel(redHouse) == 1 && remodel.ResidentCount == workers && remodel.Coins == coins - 500 &&
            remodel.CanClaimQuest && Reload(remodel, now).CanClaimQuest,
            "remodeling an existing house to the original pink design reports an acquisition without a second household or build timer");

        coins = game.Coins;
        xp = game.Experience;
        workers = game.ResidentCount;
        Check(game.SelectConstruction(pinkHouse) && game.PlaceConstruction(pinkSite, now) &&
            game.GetLand(pinkSite) == LandStage.Building && game.OwnedCount(pinkHouse) == 1 && !game.CanClaimQuest &&
            game.GetConstructionQuote(pinkSite, now) is { DurationSeconds: 3600 } && game.Coins == coins - 500,
            "new retail purchase costs 500 beans but grants neither acquisition credit nor a new resident while under construction");
        game.Update(0, now.AddMilliseconds(100));
        long due = game.ResidenceWorkers[pinkSite].EndsAt;
        var saved = game.Save();
        var before = DateTimeOffset.FromUnixTimeMilliseconds(due - 1);
        Check(FarmGame.TryLoad(map, saved, before, out game) && !game.CanClaimQuest && game.GetLand(pinkSite) == LandStage.Building,
            "a cold load less than one second before the deadline keeps the pink roof and its quest unfinished");
        var finished = DateTimeOffset.FromUnixTimeMilliseconds(due + 100);
        game.Update(0, finished);
        Check(game.GetLand(pinkSite) == LandStage.Ready && game.GetStructureId(pinkSite) == pinkHouse && game.CanClaimQuest &&
            game.OwnedCount(pinkHouse) == 2 && game.Coins == coins - 500 && game.Experience == xp + 262 && game.ResidentCount == workers + 1,
            "the restored worksite produces one ordinary new household, one acquisition, and the construction XP only once");
        game = Reload(game, finished);
        Check(game.CanClaimQuest && game.ClaimQuest() && game.ActiveQuestId == 44 && game.Experience == xp + 262 + 240 && !game.CanClaimQuest,
            "a restored completed pink roof permits one 240-XP receipt and advances to #44");
        Console.WriteLine("PASS #41 and #43: independently gated products, direct flowerpot placement, newly constructed pink roof, alternative remodel and disk receipts.");
    }

    private static void CheckMiningRocks(DateTimeOffset now)
    {
        var game = PreviousQuest(Map, now, 31, 20_000);
        Check(game.GetStructureId(Rock) == 8001 && game.ClaimQuest() && game.ActiveQuestId == 32 &&
            game.QuestProgress == 0, "native starter rock does not advance 32");
        Build(game, 8001, A, now);
        Check(game.QuestProgress == 1 && game.StoreStructure(A, now) && game.StoredCount(8001) == 1,
            "newly placed rock credited before storage");
        game = Reload(game, now);
        Check(game.QuestProgress == 1 && game.PlaceStored(8001, 0, A, false, now) && game.QuestProgress == 1,
            "cold load or warehouse retrieval cannot re-award the same placement");
        Build(game, 8001, B, now);
        Check(!game.CanClaimQuest && game.QuestProgress == 2, "two purchases and the starter are insufficient");
        Build(game, 8001, C, now);
        int xp = game.Experience;
        Check(game.ClaimQuest() && game.ActiveQuestId == 33 && game.Experience == xp + 216, "third purchase earns exactly one reward");
        game = Reload(game, now);
        Check(!game.ClaimQuest() && game.ActiveQuestId == 33 && game.Experience == xp + 216, "already claimed 32 stays claimed");

        game = PreviousQuest(Map, now, 31, 20_000);
        Build(game, 8001, A, now);
        Check(game.StoreStructure(A, now) && game.ClaimQuest() && game.QuestProgress == 0,
            "ordinary rock owned before acceptance in either location does not count");
        Check(game.PlaceStored(8001, 0, B, false, now) && !game.CanClaimQuest && game.QuestProgress == 0,
            "previously owned item taken out of warehouse remains the same object");
        game = TutorialQuestTests.LoadQuest(now, game.Save(), 32, game.Experience, phase: 1, progress: 2, map: Map);
        Build(game, 8001, C, now);
        Check(game.CanClaimQuest && game.ClaimQuest(), "existing player continues from saved progress");
    }

    private static void CheckTables(DateTimeOffset now)
    {
        var game = PreviousQuest(Map, now, 334, Level43Xp - 21_000);
        Build(game, 9003, A, now);
        Check(game.ClaimQuest() && game.ActiveQuestId == 335 && game.Level == 42 && game.QuestProgress == 0,
            "pre-existing worksite is not credited before level 43");
        Build(game, 9003, B, now);
        Check(game.QuestProgress == 0, "second site started after quest 334 but below activation level");
        var below = game.Save();
        void LevelUp() => Check(game.BeginFishing() && game.CompleteFishing(1, Level43Xp - game.Experience),
            "earn remaining XP through a separate action");
        LevelUp();
        Check(game.QuestProgress == 2 && game.CanClaimQuest && game.GetLand(A) == LandStage.Building,
            "42 to 43 recognizes both active ordinary construction sites");
        game = Reload(game, now.AddSeconds(1200));
        Check(game.QuestProgress == 2 && game.ClaimQuest() && !game.ClaimQuest(), "completion and cold load do not replay credit");

        var finishedTime = now.AddSeconds(1200);
        Check(FarmGame.TryLoad(Map, below, finishedTime, out game) && game.Level == 42 && game.QuestProgress == 0,
            "both jobs can instead finish before acceptance");
        game.Update(0, finishedTime.AddMilliseconds(100));
        Check(game.ResidenceWorkers[A].RestoredFinalFrame && game.ResidenceWorkers[B].RestoredFinalFrame && game.QuestProgress == 0,
            "the restored tables enter the last worksite phase below the activation level");
        finishedTime = DateTimeOffset.FromUnixTimeMilliseconds(
            Math.Max(game.ResidenceWorkers[A].ArrivesAt, game.ResidenceWorkers[B].ArrivesAt) + 1000);
        game.Update(0, finishedTime);
        Check(game.GetLand(A) == LandStage.Ready && game.GetLand(B) == LandStage.Ready, "both sites finish while still below level 43");
        LevelUp();
        Check(game.Level == 43 && !game.CanClaimQuest && game.QuestProgress == 0, "already finished non-unique tables are excluded");
        Build(game, 9003, C, finishedTime);
        Check(game.QuestProgress == 1 && !game.CanClaimQuest, "new worksite after activation increments exactly once");
    }

    private static void CheckFestivalDecorations(DateTimeOffset now)
    {
        const int Wheat = 14048, YellowFlag = 14038, PinkFlag = 14039, Chair = 14021;
        Tile spawn = new(83, 20), oldWheat = new(72, 12), oldFlag = new(78, 12), oldChair = new(84, 12);
        Tile moved = new(72, 22), retrieved = new(78, 22), wheatSite = new(84, 25), chairSite = new(96, 17);
        Tile firstFlag = new(90, 12), secondFlag = new(96, 12);
        Tile[] aroundSpawn = [FarmMap.Neighbor(spawn, -1, -1), FarmMap.Neighbor(spawn, -1, 1),
            FarmMap.Neighbor(spawn, 1, -1), FarmMap.Neighbor(spawn, 1, 1)];
        var map = new FarmMap(185, 36, spawn, [], aroundSpawn, initialDecorations:
            [new(oldWheat, Wheat), new(oldFlag, PinkFlag), new(oldChair, Chair), new(new(70, 20), FarmGame.GoodsWarehouseId)]);
        var house = FarmGame.CreateEstate(map, now, [], startTutorial: true);
        var game = TutorialQuestTests.LoadQuest(now, house.Save(), 36, xp: 40_000, phase: 2, map: map);
        game.ApplyIslandAccountChange(500, 0, 0);
        Check(FarmGame.UsesDirectGroundPlacement(14052) && !FarmGame.UsesDirectGroundPlacement(FarmGame.OpenAirCinemaId) &&
            !FarmGame.UsesDirectGroundPlacement(FarmGame.MermaidId) && !FarmGame.UsesDirectGroundPlacement(14949),
            "ordinary decorative flowers share direct placement, unlike producing props, mermaids and fireworks");
        Check(game.AcceptQuest(now) && game.WorkRemaining(now) == 43_200, "dispatch the resident for quest 36");
        now = now.AddHours(12);
        game.Update(0, now);
        Check(game.ClaimQuest() && game.ActiveQuest is { Id: 37, Story: 15 } && game.CanAcceptQuest &&
            game.OwnedCount(Wheat) == 1 && game.AcceptQuest(now) && game.QuestProgress == 0,
            "the next offer unlocks at level 12 and existing wheat grants no credit");

        int coins = game.Coins, xp = game.Experience;
        Check(!game.UpgradeStructure(oldWheat, now) && game.MoveStructure(oldWheat, moved, now) && game.StoreStructure(moved, now) &&
            game.PlaceStored(Wheat, 0, retrieved, false, now) && game.QuestProgress == 0 &&
            game.Coins == coins && game.Experience == xp, "wheat has no upgrade and moving/retrieving pays no rewards");
        Check(aroundSpawn.All(game.IsWalkBlocked) && game.SelectConstruction(Wheat) &&
            game.CanPreviewPlacement(null, wheatSite, Wheat, false, false) && game.PlaceConstruction(wheatSite, now) &&
            game.GetLand(wheatSite) == LandStage.Ready && game.QuestProgress == 1 && game.CanClaimQuest &&
            game.Coins == coins - 100 && game.Experience == xp + 52,
            "wheat confirmation purchases and completes the decoration on the same call without a route");
        Check(!game.PlaceConstruction(wheatSite, now) && game.Coins == coins - 100 && game.QuestProgress == 1,
            "reconfirming an occupied footprint does not spend or credit again");
        game = Reload(game, now);
        xp = game.Experience;
        Check(game.CanClaimQuest && game.ClaimQuest() && game.Experience == xp + 190 &&
            game.IsQuestCompleted(37) && game.ActiveQuest is { Id: 38, Quantity: 2 } flags &&
            flags.Objects.SequenceEqual([YellowFlag, PinkFlag, 14040]) && game.AcceptQuest(now) && game.QuestProgress == 0,
            "claim quest 37 and accept the native three-alternative flag objective without counting the existing flag");

        Check(game.SelectConstruction(YellowFlag) && game.PlaceConstruction(firstFlag, now) &&
            game.QuestProgress == 1 && !game.CanClaimQuest && game.StoreStructure(firstFlag, now), "the first new flag counts once");
        game = Reload(game, now);
        Check(game.QuestProgress == 1 && game.SelectedConstructionId == YellowFlag &&
            game.PlaceStored(YellowFlag, 0, firstFlag, false, now) && game.QuestProgress == 1,
            "a saved partial count survives storage and retrieval");
        var mixedFlags = Reload(game, now);
        Check(mixedFlags.SelectConstruction(PinkFlag) && mixedFlags.PlaceConstruction(secondFlag, now) &&
            mixedFlags.CanClaimQuest && mixedFlags.QuestProgress == 2, "different eligible flag colors satisfy the same counter");
        Check(game.PlaceConstruction(secondFlag, now) && game.OwnedCount(YellowFlag) == 2 &&
            game.CanClaimQuest && game.QuestProgress == 2, "two newly placed flags of the same color satisfy the shared count");
        xp = game.Experience;
        Check(game.ClaimQuest() && game.Experience == xp + 325 && game.ActiveQuest is { Id: 39, Quantity: 1 } chairs &&
            chairs.Objects.SequenceEqual([Chair, 14022, 14023]) && game.AcceptQuest(now) &&
            game.GetLand(oldChair) == LandStage.Ready && game.QuestProgress == 0 && !game.CanClaimQuest,
            "claim quest 38 once, then accept quest 39 without any progress from the existing chair");

        Check(game.SelectConstruction(Chair) && game.PlaceConstruction(chairSite, now) &&
            game.GetLand(chairSite) == LandStage.Building && game.QuestProgress == 0 && !game.CanClaimQuest,
            "a newly paid chair has a worksite and grants no req_own credit at confirmation");
        game = Reload(game, now.AddMinutes(2));
        Check(game.GetLand(chairSite) == LandStage.Building && game.QuestProgress == 0,
            "a cold load within the five-minute chair build keeps the quest incomplete");
        now = now.AddMinutes(11);
        game = Reload(game, now);
        game.Update(0, now.AddMilliseconds(100));
        Check(game.GetLand(chairSite) == LandStage.Ready && game.CanClaimQuest && game.QuestProgress == 1,
            "the overdue construction callback grants one credit for the new chair");
        xp = game.Experience;
        Check(game.ClaimQuest() && game.Experience == xp + 225 && game.ActiveQuestId == 40 && !game.ClaimQuest(),
            "the chair reward pays once and offers quest 40");
        game = Reload(game, now.AddMilliseconds(100));
        Check(game.IsQuestCompleted(39) && game.ActiveQuestId == 40 && game.CanAcceptQuest && !game.CanClaimQuest &&
            game.Experience == xp + 225, "the claimed quest and XP remain settled after restart");
    }

    private static void CheckSingleCopyAndTutorial(DateTimeOffset now)
    {
        var home = new FarmMap(185, 36, new(70, 20), [], [new(64, 19), new(137, 11), new(167, 11)],
            water: [new(64, 19)], clearableSnow: [new(167, 11)]);
        var game = PreviousQuest(home, now, 58, 1_000_000);
        Build(game, 15002, new(62,20), now);
        var beforeBridge = game.Save();
        Check(game.ClaimQuest() && game.ActiveQuestId == 59 && game.CanClaimQuest, "unique bridge counts during construction");
        Check(FarmGame.TryLoad(home, beforeBridge, now.AddDays(6), out game) && game.ClaimQuest() && game.CanClaimQuest,
            "same unique bridge also counts after completion");
        game = PreviousQuest(home, now, 200, 10_000_000);
        Build(game, FarmGame.HighlandStepsId, new(137,11), now);
        game.Update(1, now.AddHours(2));
        Check(game.ClearSnowfield() && game.ClaimQuest() && game.ActiveQuestId == 201 && game.CanClaimQuest,
            "existing permanent snow clearance counts at acceptance");
        var tutorial = LivestockTests.FundedProfile(Map, now, quest: 4, xp: 3_000);
        Build(tutorial, 5001, A, now);
        var underConstruction = tutorial.Save();
        Check(tutorial.ClaimQuest() && tutorial.ActiveQuestId == 5 && !tutorial.CanClaimQuest, "quest 5 awaits new house completion");
        tutorial.Update(0, now.AddMilliseconds(120100));
        Check(tutorial.CanClaimQuest, "new red house completing while quest 5 is active counts");
        Check(FarmGame.TryLoad(Map, underConstruction, now.AddSeconds(120), out tutorial), "restore an overdue house");
        tutorial.Update(0, now.AddMilliseconds(120100));
        Check(tutorial.ClaimQuest() &&
            tutorial.ActiveQuestId == 5 && !tutorial.CanClaimQuest, "an already completed house cannot bypass quest 5");
    }

    private static FarmGame PreviousQuest(FarmMap map, DateTimeOffset now, int quest, int xp)
    {
        var game = LivestockTests.FundedProfile(map, now, quest, shells: 2_000, xp: xp);
        return WithProgress(game, now, game.QuestRequired);
    }

    private static FarmGame WithProgress(FarmGame game, DateTimeOffset now, int progress)
    {
        byte[] bytes = game.Save();
        SetProgress(bytes, progress);
        if (!FarmGame.TryLoad(game.Map, bytes, now, out var restored)) throw new InvalidOperationException("quest fixture");
        return restored;
    }

    private static void SetProgress(byte[] bytes, int progress)
    {
        int crops = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(25));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(41 + crops * 21), progress);
        uint checksum = 2166136261;
        foreach (byte b in bytes.AsSpan(0, bytes.Length - 4)) checksum = unchecked((checksum ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4), checksum);
    }

    private static void Build(FarmGame game, int id, Tile tile, DateTimeOffset now)
    {
        Check(game.SelectConstruction(id) && game.PlaceConstruction(tile, now), $"start construction of {id} at {tile}");
        game.Update(1000, now);
        Check(game.GetStructureId(tile) == id, $"arrive and place {id}: {game.Status}");
    }

    private static FarmGame Reload(FarmGame game, DateTimeOffset now) => FarmGame.TryLoad(game.Map, game.Save(), now, out var restored)
        ? restored : throw new InvalidOperationException("quest cold load");

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
