using MoleWorld.Simulation;

internal static class ProgressionTests
{
    public static void Run(DateTimeOffset now)
    {
        var catalog = ManorCatalog.Default;
        Check(catalog.Items.Count == 1063 && catalog.Quests.Count == 386, "all main manor items and quests available");
        Tile[] sites = Enumerable.Range(0, 15).Select(i => new Tile(i * 3 + 2, 4)).ToArray();
        var bridgeFront = new Tile(110, 13);
        Tile[] water = [bridgeFront, new(111, 13), new(110, 12), new(112, 12), new(111, 12)];
        var bridgeSite = new BridgeSite(FarmGame.FirstBridgeId, bridgeFront, [.. water, new(109, 13)], water);
        var map = new FarmMap(125, 20, new(1, 4), sites, bridgeSites: [bridgeSite]);
        var game = new FarmGame(map, now);
        Check(!game.CanSelectConstruction(14046) && !game.CanSelectPlant(3027),
            "new players have not earned the original member-only products");
        var order = LivestockTests.FundedProfile(map, now, quest: 112, xp: 20_000_000);
        Check(order.CanSelectConstruction(14046) && order.CanSelectPlant(3027) && order.CanSelectConstruction(14110),
            "offline progression unlocks required member seeds, street lights and the quest statue");
        Check(!order.CanSelectConstruction(14133), "the next quest's special order is still locked");
        RunVisits(now);
        void Use(int site)
        {
            Check(game.Click(sites[site], now), $"interact with site {site}: {game.Status}");
        }
        void Wait(double seconds) { now = now.AddSeconds(seconds); game.Update(0, now); }
        void Claim(int id)
        {
            Check(game.ActiveQuestId == id && game.CanClaimQuest && game.ClaimQuest() &&
                game.IsQuestCompleted(id), $"complete original quest {id}");
        }
        void Reload()
        {
            Check(FarmGame.TryLoad(map, game.Save(), now, out var copy), "round-trip progression");
            game = copy;
        }

        Check(!game.BeginCutFruit(), "cut fruit level gate");
        Use(0); Use(1); Wait(1); Claim(1);
        Use(0); Claim(2);
        Wait(10); Use(0); Claim(3);
        Check(game.SelectConstruction(5001), "select red roof house");
        Use(2);
        Check(game.GetStructureId(sites[2]) == 5001 && game.GetLand(sites[2]) == LandStage.Building, "house under construction");
        Reload();
        Claim(4);
        int shellsAtHouse = game.BonusCurrency;
        Check(game.Accelerate(sites[2], now) && game.BonusCurrency == shellsAtHouse - 1 && game.ResidentCount == 3,
            "one shell starts quick completion without admitting a resident early");
        Wait(0.5);
        Check(game.GetLand(sites[2]) == LandStage.Ready && game.ResidentCount == 4 && game.BonusCurrency == shellsAtHouse - 1,
            "quick completion admits one resident without charging again");
        Check(!game.Accelerate(sites[2], now), "completed house cannot spend more shells");
        Claim(5);
        Check(game.SelectConstruction(14001), "select flower bush");
        Use(3);
        Check(game.QuestProgress == 1 && !game.ClaimQuest(), "first decoration advances only one step");
        Check(game.SelectConstruction(14002), "select alternate flower");
        Use(4); Claim(6);
        Check(game.DispatchResidents(now) && !game.DispatchResidents(now), "one resident dispatched");
        Wait(9);
        Check(game.WorkRemaining(now) == 1 && !game.CanClaimQuest, "dispatch takes original time");
        Reload(); Wait(1); Claim(7);
        Check(game.DispatchResidents(now), "second resident dispatch");
        now = now.AddSeconds(20); Reload(); Claim(8);
        Check(game.ActiveQuestId == 9 && !game.CanClaimQuest && !game.ClaimQuest(), "client action never issues a reward before it occurs");
        int beforeQuestGift = game.BonusCurrency;
        Check(game.ClaimTutorialLeleGift(now) && !game.ClaimTutorialLeleGift(now) && game.BonusCurrency == beforeQuestGift + 1,
            "quest gift grants exactly one shell");
        Reload();
        Check(!game.CanClaimTutorialLeleGift && !game.CanClaimLeleGift(now) && game.CanClaimLeleGift(now.AddDays(1)),
            "quest shell starts the shared gift cooldown");
        Claim(9);
        Check(game.SelectConstruction(6002), "unlock the bakery"); Use(8); Claim(10);
        Check(!game.ClaimQuest() && game.VisitNpcManor() && !game.CanClaimQuest &&
            game.OpenTutorialFriendRanking() && game.ReturnFromTutorialFriendRanking(), "return from the friends ranking"); Claim(11);
        Check(!game.ClaimQuest() && game.EnterEditMode(), "actual edit-mode entry"); Claim(12);
        Reload();
        Check(game.HasVisitedNpcManor && !game.ClaimQuest(), "unmet bridge order cannot award a quest");

        Check(game.SelectPlant(3004), "select unlocked cabbage from catalogue");
        Use(1);
        var cabbage = catalog.FindItem(3004)!;
        Check(game.GetPlantId(sites[1]) == cabbage.Id && game.SecondsUntilMature(sites[1], now) == cabbage.BuildSeconds,
            "crop timing uses imported row");
        Wait(cabbage.BuildSeconds); Use(1); Reload();
        Check(game.InventoryCount(3004) == 1, "catalogue produce survives reload");
        Check(!game.SelectPlant(3002) && !game.SelectConstruction(10002), "restricted items remain unavailable");

        Check(game.BeginCutFruit() && !game.BeginCutFruit(), "one cut-fruit round at a time");
        int experience = game.Experience, coins = game.Coins;
        Reload();
        Check(game.CutFruitPending && game.CompleteCutFruit(19, 36, 7) && !game.CompleteCutFruit(19, 36, 7) &&
            game.TotalFruit == 19 && game.Experience == experience + 36 && game.Coins == coins + 7, "cut-fruit result settles once");
        Reload();
        Check(!game.CompleteCutFruit(19, 36, 7), "loading a paid cut-fruit round cannot repay it");

        // The minigame supplies the reward; this fixture advances the farm to the ranch's unlock level.
        Check(game.BeginCutFruit() && game.CompleteCutFruit(1, 400000, 4000), "fund ranch fixture");
        Check(game.SelectConstruction(6006), "buy ranch"); Use(5);
        Check(game.SelectConstruction(10001), "buy normal chick"); Use(6);
        Wait(0.1);
        now = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[sites[5]].EndsAt);
        Reload(); Wait(0.1);
        int before = game.Experience;
        Check(game.GetLand(sites[5]) == LandStage.Ready && !game.TryCollectProduction(sites[5], now) && game.Experience == before,
            "ranch cooldown starts at completion");
        Wait(86400); Use(5);
        Check(game.Experience == before + 115, "daily ranch yield plus nearby chick");
        Reload(); Use(5);
        Check(game.Experience == before + 115 && game.OwnedCount(10001) == 1, "ranch cooldown persists");
        int beforeGift = game.BonusCurrency;
        Check(game.ClaimLeleGift(now), "collect ordinary daily decoration");
        int giftId = game.SelectedConstructionId;
        Check(catalog.FindItem(giftId) is { IsLeleGift: true } && game.GiftInventory[giftId] == 1 &&
            game.BonusCurrency == beforeGift, "normal gifts are eligible objects, not shells");
        Reload();
        int beforePlacement = game.Coins;
        Use(10);
        Check(!game.GiftInventory.ContainsKey(giftId) && game.GetStructureId(sites[10]) == giftId && game.Coins == beforePlacement,
            "placing a saved gift consumes its stock without charging");
        Check(game.GetBuildingUpgradeOffer(sites[2]).Lock == BuildingUpgradeLock.EngineeringRoom &&
            !game.UpgradeStructure(sites[2], now), "upgrades require a completed engineering room");
        Check(game.SelectConstruction(FarmGame.EngineeringRoomId), "select engineering room");
        Use(13);
        Check(game.GetLand(sites[13]) == LandStage.Building && !game.UpgradeStructure(sites[2], now),
            "an unfinished engineering room cannot upgrade a house");
        Wait(0.1);
        now = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[sites[13]].EndsAt);
        game.Update(0, now);
        int beforeUpgrade = game.Coins;
        Check(game.UpgradeStructure(sites[2], now) && game.GetUpgradeLevel(sites[2]) == 1 &&
            game.Coins == beforeUpgrade - 500 && game.ResidentCount == 5, "first house upgrade costs coins and grants a resident");
        Reload();
        int upgradeShells = game.BonusCurrency;
        Check(game.GetUpgradeLevel(sites[2]) == 1 && game.UpgradeStructure(sites[2], now) &&
            game.BonusCurrency == upgradeShells - 4, "second house upgrade costs four of the earned shells");
        Check(game.SelectConstruction(FarmGame.FirstBridgeId) && !game.PlaceConstruction(new(111, 13), now) &&
            !game.PlaceConstruction(sites[9], now), "bridge cannot be placed on arbitrary water or land");
        int bridgeBudget = game.Coins;
        Check(water.All(game.IsWalkBlocked) && game.PlaceFirstBridge(now), "river reservation and fixed site");
        Check(game.GetLand(bridgeFront) == LandStage.Building && game.Coins == bridgeBudget - 150, "bridge order costs 150");
        Claim(13);
        Wait(1799); Reload();
        Check(water.All(game.IsWalkBlocked), "unfinished crossing stays blocked after reload");
        Wait(1); Reload();
        Wait(0.1);
        Check(game.GetCrossingAppearance(bridgeFront, now) == CrossingAppearance.RestoredLastPhase && water.All(game.IsWalkBlocked),
            "a cold crossing remains blocked during its final phase");
        Wait(1);
        Check(bridgeSite.Cells.All(t => !game.IsWalkBlocked(t)) && !game.PlaceFirstBridge(now), "bridge opens exactly once");
        Reload();
        Check(game.PetRoute(map.Spawn, bridgeFront).Last() == bridgeFront && !game.Click(bridgeFront, now),
            "a finished bridge remains available to actors after reload");

        var center = new Tile(4, 4);
        var front = new Tile(4, 5);
        var detailed = new FarmMap(11, 10, new(0, 4), [center], [], new Dictionary<Tile, Tile> { [center] = front });
        var walker = new FarmGame(detailed, now);
        walker.Click(center, now);
        walker.Update(200, now);
        Check(walker.GetLand(center) == LandStage.Building && walker.PathToField(detailed.Spawn, center) is { Count: > 0 } route &&
            !walker.IsWalkBlocked(route[^1]), "a real farm worker can reach the outside edge of a 3 by 3 site");
        for (int u = 0; u < 3; u++)
            for (int v = 0; v < 3; v++)
            {
                Tile cell = new(front.X + u - v, front.Y - (u + v) / 2);
                Check(walker.IsWalkBlocked(cell) && walker.ResolveSite(cell) == center, "all nine acquired cells belong to the plot");
            }
        Check(walker.PetRoute(detailed.Spawn, new(10, 4)).All(t => !walker.IsWalkBlocked(t)),
            "actor routes avoid the complete occupied footprint");
        Check(FarmGame.TryLoad(detailed, walker.Save(), now, out var occupied) && occupied.IsWalkBlocked(front),
            "restored buildings recover their occupied cells");
        Tile freeFront = new(7, 8);
        Check(walker.PlaceConstruction(freeFront, now), "build away from archived farm locations");
        walker.Update(30, now);
        Check(walker.FreeSites.Contains(freeFront) && walker.GetStructureId(freeFront) == FarmGame.LandId,
            "free-front placement records the purchased structure");
        var reopenedAt = now.AddSeconds(2);
        Check(FarmGame.TryLoad(detailed, walker.Save(), reopenedAt, out var expansion), "reload pending free placement");
        expansion.Update(0, reopenedAt.AddMilliseconds(100));
        Check(expansion.FreeSites.Contains(freeFront) && expansion.GetLand(freeFront) == LandStage.Ready,
            "free placement survives construction and reload");
        Check(!expansion.PlaceConstruction(freeFront, reopenedAt.AddMilliseconds(100)), "cannot purchase an occupied site twice");
    }

    public static void RunVisits(DateTimeOffset now)
    {
        var map = new FarmMap(9, 7, new(0, 3), []);
        foreach (int visit in new[] { 278, 308, 322, 342 })
        {
            var traveler = LivestockTests.FundedProfile(map, now, quest: visit, xp: 90_000_000);
            Check(!traveler.CanClaimQuest && traveler.VisitGoldenIsland() && traveler.CanClaimQuest &&
                FarmGame.TryLoad(map, traveler.Save(), now, out var returned) && returned.ClaimQuest(),
                $"main quest {visit} uses the original island visit and saves its reward");
        }

        const int xp = 90_000_000;
        var prior = LivestockTests.FundedProfile(map, now, quest: 352, xp: xp);
        Check(prior.VisitNpcManor() && prior.HasVisitedNpcManor, "record Silt's invitation visit before quest 353");
        var silt = TutorialQuestTests.LoadQuest(now, prior.Save(), 353, xp, phase: 2, map: map);
        Check(silt.CanAcceptQuest && !silt.VisitNpcManor() && silt.AcceptQuest(now) && !silt.CanClaimQuest,
            "neither an old visit nor a visit before acceptance completes quest 353");
        Check(!silt.OpenTutorialFriendRanking() && !silt.ReturnFromTutorialFriendRanking() && silt.VisitNpcManor() &&
            silt.CanClaimQuest && !silt.VisitNpcManor(), "quest 353 responds once to a fresh Silt visit");
        Check(FarmGame.TryLoad(map, silt.Save(), now, out var restored) && restored.ClaimQuest() &&
            restored.ActiveQuestId == 354 && restored.Experience == xp + 50,
            "quest 353 restores its unclaimed visit and awards the original XP on confirmation");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
