using WindEngine.Input;
using System.Collections;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Client.Mining;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool MiningFourHandoffSession { get; init; }

    private IEnumerable<bool> VerifyMiningFourHandoff()
    {
        const string saveKey = "manor/home.bin";
        const int rockId = 8002, startingXp = 155000, startingCoins = 590, miningQuestXp = 480, rockQuestXp = 310;
        const int placementXp = 16; // 15 base XP at offline level 17's 8% bonus.
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Tile mine = new(94, 9);
        var catalog = ManorCatalog.Default;
        var rock = catalog.FindItem(rockId)!;
        Require(catalog.FindQuest(68) is { TakeLevel: 17, Action: "req_game", Quantity: 4, Experience: miningQuestXp } mining &&
            mining.Objects.SequenceEqual([3]) && catalog.FindQuest(69) is { Action: "req_own", Quantity: 1, Experience: rockQuestXp } owning &&
            owning.Objects.SequenceEqual([rockId]) && rock is { SizeX: 2, SizeY: 1, CostGold: 15, RewardExperience: 15 },
            "original tasks and two-cell big rock catalog data");
        var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, [new(mine, FarmGame.MineId, 0, 4, 0)], startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 68);
        var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        experience.SetValue(estate, startingXp);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startingCoins);
        experience.SetValue(estate, startingXp);
        Storage!.UserData.Write(saveKey, estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        void Tick(double dt = .016) => base.OnUpdate(TimeSpan.FromSeconds(dt));
        FarmGame ReadDisk()
        {
            Require(FarmGame.TryLoad(scene.Map, Storage.UserData.Read(saveKey)!, CurrentTime, out var restored), "read the actual manor file");
            return restored;
        }
        Vector2 questConfirm = new(893, 703);
        EnterWithPrimaryTouch(); yield return true;
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.Level == 17 && Game.ActiveQuestId == 68 && Game.QuestProgress == 0 &&
            Game.AwaitingQuestAcceptance, $"fourth mining district offer: level {Game.Level}, XP {Game.Experience}, quest {Game.ActiveQuestId}, " +
            $"awaiting {Game.AwaitingQuestAcceptance}, main dialog {InMainQuestDialog}, campaign {InCampaign}");
        Tap(questConfirm); yield return true;
        Require(InManor && !Game.AwaitingQuestAcceptance, "accepting task 68 returns to the manor");
        Tap(ToScreen(mine));
        Require(InArcadeRoom, "the completed mine opens its usual game room");
        Tap(new(854, 657));
        for (int i = 0; i < 3; i++) Key(KeyCode.Right);
        Key(KeyCode.Return); Tick();
        var round = WorkshopBoard<MiningGame>();
        Require(round.HasPlayed && round.StageNumber == 4 && !round.Practice && Game.MiningPending,
            "select and start the actual fourth mineral district for rewards");
        yield return true; Capture("01-fourth-mining-district");

        // Inspect the generated vein positions to make the play deterministic without altering their contents.
        var stones = (IList)typeof(MiningGame).GetField("stones", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(round)!;
        int Kind(object stone) => (int)stone.GetType().GetField("Mineral")!.GetValue(stone)!;
        object target = stones.Cast<object>().Where(stone => Kind(stone) != 1)
            .OrderByDescending(stone => Kind(stone) == 5).First();
        var position = (Vector2)target.GetType().GetField("Position")!.GetValue(target)!;
        for (int strike = 0; strike < 14; strike++) { Tap(position); Tick(.315); }
        int mineral = Kind(target);
        var reward = MiningGame.MineralReward(mineral);
        for (int second = 0; second < 60 && !round.IsResult; second++) Tick(1);
        Require(round.IsResult && round.CompletedRound && round.RewardXp == reward.Xp && round.RewardCoins == reward.Coins &&
            round.RewardXp + round.RewardCoins > 0 && round.ClearedStage == 4 && round.HitCount == 1 &&
            Game.QuestProgress == 0 && Game.Coins == startingCoins && Game.Experience == startingXp,
            "the timer produces one payable stage-four result, with the wallet and quest untouched until dismissal");
        yield return true; Capture("02-stage-four-payable-result");
        Tap(new(950, 732)); Tick(); yield return true;
        Require(round.ConfirmedReward && !Game.MiningPending && Game.QuestProgress == 1 && Game.CanClaimQuest &&
            Game.Coins == startingCoins + reward.Coins && Game.Experience == startingXp + reward.Xp &&
            Game.ArcadeCooldownRemaining(mine, CurrentTime) == 86400, "the real result pays once and credits #68");
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog, "#68 opens its separate manual receipt");
        Capture("03-claim-mining-task-68");
        Tap(questConfirm);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.IsQuestCompleted(68) && Game.ActiveQuestId == 69 &&
            Game.AwaitingQuestAcceptance && Game.Experience == startingXp + reward.Xp + miningQuestXp,
            "the #68 receipt pays 480 XP and offers task 69");

        Tap(questConfirm); yield return true;
        Require(!InManor && !Game.AwaitingQuestAcceptance, "accepting #69 focuses the normal shop's big rock");
        Capture("04-big-rock-shelf");
        Tap(new(266, 683)); yield return true;
        Require(EditingObject && Game.SelectedConstructionId == rockId && Game.QuestProgress == 0, "buy opens an unpaid big-rock preview");
        var influence = Game.GetProductionArea(mine).ToHashSet();
        Tile[] Cells(Tile cell) => Game.Map.Footprint(cell, rock);
        var candidates = from x in Enumerable.Range(0, Game.Map.Width)
                         from y in Enumerable.Range(0, Game.Map.Height)
                         let site = new Tile(x, y)
                         let cells = Cells(site)
                         where cells.Length == 2 && cells.Count(influence.Contains) == 1 && InMapView(ToScreen(site)) && Game.CanPreviewPlacement(null, site, rockId, false, false)
                         orderby Vector2.DistanceSquared(ToScreen(site), new Vector2(590, 425))
                         select site;
        Tile edge = candidates.First();
        if (PreviewTile is {} origin && origin != edge) DragBuilding(origin, edge);
        Require(PreviewTile == edge, "the two-cell draft straddles the mine boundary by exactly one cell");
        yield return true; Capture("05-half-covered-rock-preview");
        int beforeRock = Game.Experience;
        TapEditTool(0);
        Tile nextRock = PlacementGrid.Neighbors(edge, rock.SizeX, rock.SizeY)
            .First(site => Game.CanPreviewPlacement(null, site, rockId, false, false));
        Require(InManor && EditingObject && PreviewTile == nextRock && Game.GetStructureId(nextRock) == 0 &&
            Game.OwnedCount(rockId) == 1 && Game.QuestProgress == 1 && Game.CanClaimQuest &&
            Game.GetStructureId(edge) == rockId && Cells(edge).All(cell => Game.ResolveSite(cell) == edge) &&
            Game.Coins == startingCoins + reward.Coins - 15 && Game.Experience == beforeRock + placementXp &&
            Game.GetProduction(mine, CurrentTime) is { Coins: 100, Experience: 210, Contributors.Count: 1 },
            $"confirm half-covered large rock at {edge}: manor {InManor}, editing {EditingObject}, next {PreviewTile}/{nextRock}, " +
            $"quest {Game.QuestProgress}/{Game.CanClaimQuest}, structure {Game.GetStructureId(edge)}, cells {string.Join(",", Cells(edge).Select(Game.ResolveSite))}, " +
            $"coins {Game.Coins}/{startingCoins + reward.Coins - 15}, XP {Game.Experience}/{beforeRock + placementXp}, production {Game.GetProduction(mine, CurrentTime)}");
        var placedDisk = ReadDisk();
        Require(placedDisk.ActiveQuestId == 69 && placedDisk.CanClaimQuest && placedDisk.GetStructureId(edge) == rockId &&
            placedDisk.GetProduction(mine, CurrentTime) is { Coins: 100, Experience: 210, Contributors.Count: 1 } restoredYield &&
            restoredYield.Contributors[0] == new ProductionContributor(edge, rockId, 10, 0),
            "a cold read retains the confirmed rock, task credit and mine contributor");

        yield return true;
        Capture("05a-second-rock-preview");
        Require(!InMainQuestDialog && EditingObject, "the task receipt waits for the second, unpaid rock preview");
        TapEditTool(2);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.OwnedCount(rockId) == 1 && Game.Coins == placedDisk.Coins &&
            Game.Experience == placedDisk.Experience, "#69 gives a manual receipt after canceling the extra preview");
        Capture("06-claim-big-rock-task-69");
        Key(KeyCode.Escape);
        testTime = testTime.AddHours(24); Tick(); yield return true;
        Require(Game.IsProductionReady(mine, CurrentTime) && Game.CanClaimQuest && InManor, "the original mine output matures on its separate timer");
        Rect flag = ProductionFlagAt(mine);
        Capture("07-mine-ready-output");
        int coinsBeforeOutput = Game.Coins, xpBeforeOutput = Game.Experience;
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        Require(InManor && Game.Coins == coinsBeforeOutput + 100 && Game.Experience == xpBeforeOutput + 210 &&
            !Game.IsProductionReady(mine, CurrentTime), "clicking the actual banner pays 100 beans and 210 XP once");
        yield return true; Capture("08-mine-output-paid");
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 69 && Game.CanClaimQuest, "reopen the unclaimed task after collecting");
        Tap(questConfirm);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 70 && Game.AwaitingQuestAcceptance && Game.IsQuestCompleted(69) &&
            Game.Experience == xpBeforeOutput + 210 + rockQuestXp, "manual #69 receipt pays 310 XP and opens the cleanup dispatch offer");
        Capture("09-task-70-offer");
        var finalDisk = ReadDisk();
        Require(finalDisk.ActiveQuestId == 70 && finalDisk.IsQuestCompleted(69) && finalDisk.GetStructureId(edge) == rockId &&
            finalDisk.Experience == Game.Experience && finalDisk.Coins == Game.Coins && !finalDisk.IsProductionReady(mine, CurrentTime),
            "final save retains both proceeds and the handoff");
        Console.WriteLine($"Stage 4 mineral {mineral}: +{reward.Coins} beans, +{reward.Xp} XP. Task 68 +480 XP. " +
            $"8002 at {edge}, one of two cells covered: -15 beans, +{placementXp} XP; mine +100 beans, +210 XP; task 69 +310 XP, then task 70 offer.");
    }
}
