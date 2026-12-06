using MoleWorld.Simulation;

internal static class MiningQuestHandoffTests
{
    private const int Level16Xp = 109_850, Level17Xp = 152_350;
    private const int Ring = 14071, Bin = 14082, SmallRock = 8001, LargeRock = 8002;
    private static readonly Tile Mine = new(50, 20), Warehouse = new(19, 19);

    internal static void Run(DateTimeOffset now)
    {
        CheckOrders(now);
        CheckMiningAndLargeRock(now);
        Console.WriteLine("PASS #64–65 timed and instant acquisitions, #68 practice and paid mine results, and #69 rock footprint, storage, and production.");
    }

    private static void CheckOrders(DateTimeOffset now)
    {
        Tile oldRing = new(34, 18), oldBin = new(38, 18), ring = new(36, 17), bin = new(39, 22);
        var map = new FarmMap(85, 45, new(34, 29), [], initialDecorations:
            [new(Warehouse, FarmGame.GoodsWarehouseId), new(oldRing, Ring), new(oldBin, Bin)]);
        var game = Profile(map, now, 64, Level16Xp);
        Check(game.StoreStructure(oldRing, now), "the previous ring can be stored before the request");
        game = Reload(game, map, now);
        Check(game.ActiveQuest is { TakeLevel: 16, Story: 29, Experience: 455 } && game.AcceptQuest(now) &&
            game.QuestProgress == 0 && game.PlaceStored(Ring, 0, oldRing, false, now) &&
            game.GetLand(oldRing) == LandStage.Ready && game.Experience == Level16Xp && game.QuestProgress == 0,
            "a stored ring returns finished without new XP or #64 credit");
        int coins = game.Coins;
        Check(game.SelectConstruction(Ring) && game.PlaceConstruction(ring, now) &&
            game.GetLand(ring) == LandStage.Building && game.GetConstructionQuote(ring, now) is { DurationSeconds: 600 } &&
            game.Coins == coins - 250 && game.Experience == Level16Xp && !game.CanStoreStructure(ring) && !game.CanClaimQuest,
            "the new ring costs 250 beans and only counts after its ten-minute construction");
        game.Update(0, now.AddMilliseconds(100));
        var work = game.ResidenceWorkers[ring];
        var due = DateTimeOffset.FromUnixTimeMilliseconds(work.EndsAt);
        game.Update(0, due.AddMilliseconds(-1));
        Check(!game.CanClaimQuest && game.Experience == Level16Xp, "the ring remains unfinished before the precise deadline");
        game.Update(0, due);
        now = due;
        Check(game.GetLand(ring) == LandStage.Ready && game.CanStoreStructure(ring) && game.CanClaimQuest &&
            game.Experience == Level16Xp + 108 && game.ClaimQuest() && game.Experience == Level16Xp + 563 &&
            game.ActiveQuestId == 65 && !game.CanAcceptQuest && !game.CanSelectConstruction(Bin),
            "ring completion grants 108 XP, the quest reward is separate, and bins require level seventeen");

        Check(game.StoreStructure(oldBin, now), "the previous bin can be stored before the request");
        game.ApplyIslandAccountChange(0, 0, Level17Xp - game.Experience);
        Check(game.ActiveQuest is { TakeLevel: 17, Story: 30, Experience: 380 } && game.AcceptQuest(now) &&
            game.PlaceStored(Bin, 0, oldBin, false, now) && game.QuestProgress == 0 &&
            game.Experience == Level17Xp && game.Coins == coins - 250,
            "an old bin leaves the request and account unchanged when retrieved at level seventeen");
        Check(game.SelectConstruction(Bin) && game.PlaceConstruction(bin, now) && game.GetLand(bin) == LandStage.Ready &&
            game.CanClaimQuest && game.GetProduction(bin, now) == null &&
            game.Coins == coins - 350 && game.Experience == Level17Xp + 54,
            "confirming a new 100-bean bin immediately pays 54 placement XP and counts for #65");
    }

    private static void CheckMiningAndLargeRock(DateTimeOffset now)
    {
        Tile small = new(56, 17), previous = new(69, 19), edge = new(63, 19), outside = new(64, 19);
        var map = new FarmMap(90, 45, new(35, 29), [], initialDecorations:
            [new(Mine, FarmGame.MineId), new(Warehouse, FarmGame.GoodsWarehouseId), new(small, SmallRock), new(previous, LargeRock)]);
        var game = Profile(map, now, 68, Level17Xp);
        Check(game.ActiveQuest is { TakeLevel: 17, Action: "req_game", Quantity: 4, Experience: 480 } arcade &&
            arcade.Objects.SequenceEqual([3]) && game.AcceptQuest(now) && game.ArcadeRoomGame(Mine) == 3 &&
            game.GetProduction(Mine, now) is { Experience: 201, Coins: 100, RemainingSeconds: 86400 },
            "the correct mine starts with its own output timer and one existing small-rock contributor");
        int coins = game.Coins;
        Check(game.BeginMining() && game.CompleteArcadeRound(3, null, true, 1, 0, 2, 4, true, now) && !game.CanClaimQuest &&
            game.BeginMining() && game.CompleteArcadeRound(3, Warehouse, true, 1, 0, 2, 4, true, now) && !game.CanClaimQuest,
            "a standalone practice round and a mismatched room cannot report the fourth mine stage");
        Check(game.BeginMining() && game.CompleteArcadeRound(3, Mine, false, 1, 0, 0, 4, true, now) &&
            !game.CanClaimQuest && game.ArcadeCooldownRemaining(Mine, now) == 0,
            "a raw zero-yield fourth-stage round grants neither credit nor the paid-game cooldown");
        var formal = Reload(game, map, now);
        Check(Round(formal, Mine, false, 4, now) && formal.CanClaimQuest && formal.Coins == coins + 2 &&
            formal.ArcadeCooldownRemaining(Mine, now) == 86400,
            "the paid fourth stage reports two coins even when closed through the result cross");
        Check(Round(game, Mine, true, 3, now) && !game.CanClaimQuest && Round(game, Mine, true, 4, now) &&
            game.CanClaimQuest && game.Coins == coins && game.Experience == Level17Xp && game.ArcadeCooldownRemaining(Mine, now) == 0,
            "the original mine practice counts the specified fourth stage and leaves the wallet and game timer unchanged");
        Check(game.StoreStructure(previous, now) && game.ClaimQuest() && game.Experience == Level17Xp + 480 &&
            game.ActiveQuest is { Id: 69, Action: "req_own", TakeLevel: 17, Experience: 310 } acquisition &&
            acquisition.Objects.SequenceEqual([LargeRock]) && game.AcceptQuest(now) && game.QuestProgress == 0,
            "the fourth-stage receipt hands off to the new large rock objective without counting stock");

        game = Reload(game, map, now);
        var rock = ManorCatalog.Default.FindItem(LargeRock)!;
        var area = game.GetProductionArea(Mine);
        Check(!area.Contains(edge) && map.Footprint(edge, rock).Count(area.Contains) == 1 &&
            map.Footprint(edge, rock, true).Count(area.Contains) == 0,
            "the fixture has one covered cell at the boundary, with its anchor beyond the production area");
        Check(game.PlaceStored(LargeRock, 0, edge, false, now) && game.GetProduction(Mine, now) is { Experience: 211, Contributors.Count: 2 } &&
            game.FlipStructure(edge, now) && game.GetProduction(Mine, now) is { Experience: 201, Contributors.Count: 1 } &&
            game.MoveStructure(edge, outside, now) && game.StoreStructure(outside, now) &&
            game.Coins == coins && game.Experience == Level17Xp + 480 && game.QuestProgress == 0,
            "retrieving, flipping, moving and re-storing old stock changes only the mine contribution");
        Check(game.SelectConstruction(LargeRock) && game.PlaceConstruction(edge, now) && game.GetLand(edge) == LandStage.Ready &&
            game.CanClaimQuest && game.Coins == coins - 15 && game.Experience == Level17Xp + 496 &&
            game.GetProduction(edge, now) == null,
            "the new two-cell rock credits and pays placement XP at confirmation without an output clock of its own");
        var due = now.AddDays(1);
        game = Reload(game, map, due);
        Check(game.TryCollectProduction(Mine, due) && !game.TryCollectProduction(Mine, due) &&
            game.Coins == coins + 85 && game.Experience == Level17Xp + 707 &&
            game.ClaimQuest() && game.Experience == Level17Xp + 1017 &&
            game.ActiveQuest is { Id: 70, Action: "req_work", Quantity: 79200, Experience: 550, Story: 32 },
            "one offline mine output adds 100 beans and 211 XP independently of the one-time #69 receipt");
    }

    private static bool Round(FarmGame game, Tile mine, bool practice, int stage, DateTimeOffset now) =>
        game.BeginMining() && game.CompleteArcadeRound(3, mine, practice, 1, 0, 2, stage, true, now, confirmedReward: false);

    private static FarmGame Profile(FarmMap map, DateTimeOffset now, int quest, int xp)
    {
        var origin = FarmGame.CreateEstate(map, now, [], startTutorial: true);
        origin.ApplyIslandAccountChange(1_000, 0, 0);
        return TutorialQuestTests.LoadQuest(now, origin.Save(), quest, xp, phase: 2, map: map);
    }

    private static FarmGame Reload(FarmGame game, FarmMap map, DateTimeOffset now) =>
        FarmGame.TryLoad(map, game.Save(), now, out var restored) ? restored : throw new InvalidOperationException("load manor");

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
