using MoleWorld.Simulation;

internal static class ArcadeRoomTests
{
    internal static void RunQuestStages(DateTimeOffset now)
    {
        const int level22Xp = 598_850;
        Tile fruit = new(14, 14), bakery = new(23, 15);
        var map = new FarmMap(60, 38, new(5, 5), [fruit, bakery]);
        var estate = FarmGame.CreateEstate(map, now, [new(fruit, 6001, 0, 4, 0), new(bakery, 6002, 0, 4, 0)], startTutorial: true);
        estate.ApplyIslandAccountChange(0, 50, 0);
        var game = TutorialQuestTests.LoadQuest(now, estate.Save(), 99, level22Xp, phase: 2, map: map);

        bool Round(int id, Tile? room, bool practice, int stage, int xp, bool completed = true) =>
            (id == 2 ? game.BeginBugs() : game.BeginCutFruit()) &&
            game.CompleteArcadeRound(id, room, practice, xp > 0 ? 1 : 0, xp, 0, stage, completed, now,
                confirmedReward: false);

        Check(game.ActiveQuest is { TakeLevel: 22, Action: "req_game", Quantity: 3, Experience: 1068 } bugsQuest &&
            bugsQuest.Objects.SequenceEqual([2]) && game.AcceptQuest(now) && game.FindArcadeRoom(2) == bakery,
            "#99 asks for the bakery's Bug game stage three");
        int coins = game.Coins;
        Check(Round(2, null, true, 3, 25) && Round(2, fruit, true, 3, 25) && Round(2, bakery, true, 2, 15) &&
            Round(2, bakery, false, 3, 0) && !game.CanClaimQuest && game.Experience == level22Xp &&
            game.ArcadeCooldownRemaining(bakery, now) == 0,
            "standalone practice, the wrong room or stage, and raw zero yields do not qualify");
        Check(game.BuyBoostCard(20202, now) && Round(2, bakery, false, 3, 25) && game.CanClaimQuest &&
            game.Experience == level22Xp + 38 && game.Coins == coins && game.ArcadeCooldownRemaining(bakery, now) == 86400 &&
            game.ArcadeCooldownRemaining(fruit, now) == 0 && game.ClaimQuest() && game.Experience == level22Xp + 1106,
            "one stage-three catch qualifies and the result cross pays formal boosted XP before the separate receipt");

        Check(game.ActiveQuest is { Id: 100, TakeLevel: 22, Action: "req_game", Quantity: 3, Experience: 1175, Story: 46 } fruitQuest &&
            fruitQuest.Objects.SequenceEqual([1]) && game.AcceptQuest(now) && game.FindArcadeRoom(1) == fruit,
            "#100 asks for the fruit drink house's Cut Fruit stage three, with a chapter after the reward");
        int earnedXp = game.Experience;
        Check(Round(1, null, true, 3, 1) && Round(1, bakery, true, 3, 1) && Round(1, fruit, false, 3, 1, completed: false) &&
            Round(1, fruit, false, 3, 0) && !game.CanClaimQuest && game.Experience == earnedXp &&
            game.ArcadeCooldownRemaining(fruit, now) == 0,
            "only a complete, productive round bound to the fruit house can report the stage");
        Check(Round(1, fruit, true, 3, 1) && game.CanClaimQuest && game.Experience == earnedXp &&
            game.Coins == coins && game.ArcadeCooldownRemaining(fruit, now) == 0,
            "one cut qualifies at zero live stars without practice XP or a paid-game cooldown");
        Check(Round(1, fruit, false, 3, 1) && game.Experience == earnedXp + 2 &&
            FarmGame.TryLoad(map, game.Save(), now, out game) && game.ArcadeCooldownRemaining(fruit, now) == 86400 &&
            game.CanClaimQuest && game.ClaimQuest() && game.Experience == earnedXp + 1177 && game.ActiveQuestId == 101,
            "formal fruit XP and the one-time #100 receipt persist independently across reload");

        int[] resultCounts = [0, 1, 10, 11, 40, 41, 84];
        Check(resultCounts.Select(hits => FarmGame.CutFruitResultBadge(hits, 10, 40)).SequenceEqual([1, 1, 1, 2, 2, 3, 3]),
            "fruit uses inclusive result badge thresholds independently of live stars");
        Console.WriteLine("PASS #99 bakery bugs and #100 fruit stage three, room-bound settlement, raw rewards, and fruit result badge boundaries.");
    }

    internal static void RunEngineeringQuest(DateTimeOffset now)
    {
        Tile workshop = new(14, 14), mine = new(26, 16);
        var map = new FarmMap(60, 38, new(5, 5), [workshop, mine]);
        var estate = FarmGame.CreateEstate(map, now, [new(workshop, 13001, 0, 4, 0), new(mine, 6004, 0, 4, 0)], startTutorial: true);
        const int level25Xp = 1_194_250;
        var game = TutorialQuestTests.LoadQuest(now, estate.Save(), 115, level25Xp, phase: 2, map: map);
        Check(game.Level == 25 && game.AcceptQuest(now) && game.FindArcadeRoom(4) == workshop,
            "#115 can be accepted and the engineering house opens Plow");

        bool Play(Tile? room, int stage, int xp, bool finished = true) =>
            game.BeginPlow() && game.CompleteArcadeRound(4, room, true, xp > 0 ? 1 : 0, xp, 0, stage, finished, now);

        Check(Play(null, 2, 7) && Play(mine, 2, 7) && Play(workshop, 3, 9) &&
            Play(workshop, 2, 0) && Play(workshop, 2, 7, finished: false) && !game.CanClaimQuest,
            "the standalone shortcut, wrong room, wrong stage, an empty result and quitting give no stage credit");
        Check(Play(workshop, 2, 7) && game.CanClaimQuest && game.Experience == level25Xp &&
            game.ArcadeCooldownRemaining(workshop, now) == 0 && FarmGame.TryLoad(map, game.Save(), now, out game) &&
            game.CanClaimQuest && game.ClaimQuest() && game.Experience == level25Xp + 1330 && game.ActiveQuestId == 116,
            "productive stage two in engineering-house practice credits the saved quest and pays its receipt once");
        Console.WriteLine("PASS #115 engineering house, correct stage, practice settlement and saved handoff to #116.");
    }

    internal static void Run(DateTimeOffset now)
    {
        Tile fruit = new(14, 14), pond = new(23, 15), mine = new(33, 16);
        var map = new FarmMap(60, 38, new(5, 5), [fruit, pond, mine]);
        var game = FarmGame.CreateEstate(map, now, [new(fruit, 6001, 0, 0, 0), new(pond, 6008, 0, 0, 0), new(mine, 6004, 0, 0, 0)]);
        Check(game.BeginFishing() && game.CompleteFishing(0, 13000), "eligible manor");
        Check(game.FindArcadeRoom(1) == fruit && game.FindArcadeRoom(5) == pond &&
            game.ArcadeCooldownDuration(mine) == 86400 && game.ArcadeCooldownDuration(pond) == 21600, "native room intervals");
        byte[] ready = game.Save();
        Check(FarmGame.TryLoad(map, ready, now, out game) && game.ArcadeCooldownRemaining(fruit, now) == 0 &&
            game.SpecialFishHistory.All(n => n == 0), "current estate opens with buildings ready and empty fish history");
        var baseline = (game.Coins, game.Experience, game.TotalFruit);
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruit, false, 7, 9, 11, 1, false, now), "abandon pending round");
        Check((game.Coins, game.Experience, game.TotalFruit) == baseline && game.ArcadeCooldownRemaining(fruit, now) == 0, "abandon pays nothing");
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruit, false, 0, 0, 0, 0, true, now) &&
            game.ArcadeCooldownRemaining(fruit, now) == 0, "scoring zero keeps the reward flag");
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruit, false, 7, 9, 11, 1, true, now) &&
            !game.CompleteArcadeRound(1, fruit, false, 7, 9, 11, 1, true, now), "single confirmation");
        var earned = (game.Coins, game.Experience);
        Check(earned == (baseline.Coins + 11, baseline.Experience + 9) && game.TotalFruit == baseline.TotalFruit + 7 &&
            game.ArcadeCooldownRemaining(fruit, now) == 86400 && game.ArcadeCooldownRemaining(pond, now) == 0, "only the paying room cools");
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruit, true, 5, 12, 6, 1, true, now) &&
            game.BeginCutFruit() && game.CompleteArcadeRound(1, fruit, false, 5, 12, 6, 1, true, now) &&
            earned == (game.Coins, game.Experience), "practice and a stale reward request cannot repay");
        Check(FarmGame.TryLoad(map, ready, now, out var medals), "independent medal fixture");
        for (int i = 0; i < 19; i++)
            Check(medals.BeginCutFruit() && medals.CompleteArcadeRound(1, fruit, false, 0, 0, 0, 0, true, now), "confirm result");
        Check(medals.BeginCutFruit() && medals.CompleteArcadeRound(1, fruit, true, 1, 4, 0, 0, true, now) &&
            medals.BeginCutFruit() && medals.CompleteArcadeRound(1, fruit, false, 1, 4, 0, 0, true, now, confirmedReward: false),
            "a practice and the upper-right result exit are distinct from confirming a reward");
        medals.UpdateAchievements(0);
        Check(!medals.AchievementUnlocked(43) && medals.ArcadeCooldownRemaining(fruit, now) == 86400,
            "closing the board pays out without adding to the 20-game medal");
        Check(medals.ResetArcadeCooldown(fruit, now) && medals.BeginCutFruit() &&
            medals.CompleteArcadeRound(1, fruit, false, 0, 0, 0, 0, true, now), "twentieth confirmation");
        medals.UpdateAchievements(0);
        Check(medals.AchievementUnlocked(43), "the confirm button counts the twentieth result");
        while (medals.BonusCurrency > 0)
            Check(medals.BeginCutFruit() && medals.CompleteArcadeRound(1, fruit, false, 0, 0, 1, 0, true, now) &&
                medals.ResetArcadeCooldown(fruit, now), "one shell per replay");
        Check(medals.BeginCutFruit() && medals.CompleteArcadeRound(1, fruit, false, 0, 0, 1, 0, true, now) &&
            !medals.ResetArcadeCooldown(fruit, now) && medals.ArcadeCooldownRemaining(fruit, now) == 86400,
            "a player without shells keeps their balance and existing timer");
        Check(game.BeginFishing() && game.CompleteArcadeRound(5, pond, false, 2, 12, 0, 0, true, now, [0, 1, 1, 0]), "reward at second building");
        byte[] save = game.Save();
        Check(FarmGame.TryLoad(map, save, now.AddHours(5), out game) && game.ArcadeCooldownRemaining(pond, now.AddHours(-2)) == 3600 &&
            game.ArcadeCooldownRemaining(fruit, now.AddHours(5)) == 68400 && game.SpecialFishHistory.SequenceEqual([0, 1, 1, 0]), "reload and clock rollback");
        int shells = game.BonusCurrency;
        Check(!game.ResetArcadeCooldown(mine, now.AddHours(5)) && game.ResetArcadeCooldown(fruit, now.AddHours(5)) &&
            !game.ResetArcadeCooldown(fruit, now.AddHours(5)) && game.BonusCurrency == shells - 1, "exactly one shell when a cooldown exists");
        Tile moved = new(42, 19);
        Check(game.MoveStructure(pond, moved, now.AddHours(5)) && FarmGame.TryLoad(map, game.Save(), now.AddHours(5), out game) &&
            game.ArcadeCooldownRemaining(pond, now.AddHours(5)) == 0 && game.ArcadeCooldownRemaining(moved, now.AddHours(5)) == 3600 &&
            game.ArcadeCooldownRemaining(moved, now.AddHours(6).AddMilliseconds(-1)) == 1 &&
            game.ArcadeCooldownRemaining(moved, now.AddHours(6)) == 0, "moving a house cannot skip the final second");
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
