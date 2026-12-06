using MoleWorld.Simulation;

internal static class LivestockTests
{
    internal static void Run(DateTimeOffset now)
    {
        var ranch = new Tile(40, 20);
        var halfCow = new Tile(48, 17);
        var quarterCow = new Tile(52, 19);
        var premiumCow = new Tile(34, 24);
        var map = new FarmMap(85, 45, new(35, 22), [], siteAnchors: new Dictionary<Tile, Tile>());
        var game = FundedProfile(map, now);
        void Place(int id, Tile site)
        {
            Check(game.SelectConstruction(id) && game.PlaceConstruction(site, now), $"place {id} at {site}");
            game.Update(100, now);
            Check(game.GetStructureId(site) == id, "purchase has reached the world");
        }
        void Reload()
        {
            Check(FarmGame.TryLoad(map, game.Save(), now, out var restored), "reload livestock");
            game = restored;
        }
        void Wait(double seconds) { now = now.AddSeconds(seconds); game.Update(0, now); }
        void Use(Tile site) { Check(game.Click(site, now), "visit livestock"); game.Update(100, now); }

        Check(game.ResidentCount == 3 && game.AvailableResidentCount == 3 && game.CanRecruitResident &&
            game.RecruitResident() && game.BonusCurrency == 95, "original residents and recruitment price");
        Place(FarmGame.EngineeringRoomId, new(71, 17)); Wait(0.1); Wait(86400);
        Place(FarmGame.RanchId, ranch);
        Wait(0.1);
        Check(game.AvailableResidentCount == 3 && game.ResidentCount == 4, "ranch builder occupies one resident");
        var ranchDeadline = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[ranch].EndsAt);
        Place(10005, halfCow);
        Place(10005, quarterCow);
        Place(14164, premiumCow);
        Reload();
        Wait(0.1);
        Check(game.RecruitedResidentCount == 1 && game.AvailableResidentCount == 3 &&
            game.GetProduction(premiumCow, now) is { Experience: 590, RemainingSeconds: 0 }, "resident and the new member cow's ready production persist");
        now = ranchDeadline;
        game.Update(0, now);
        Check(game.AvailableResidentCount == 4, "completed ranch releases its worker");
        var production = game.GetProduction(ranch, now);
        Check(production is { Experience: 150, RemainingSeconds: 86400, Animals.Count: 1 } &&
            production.Animals[0].Site == halfCow, "half of a 2x2 cow contributes; a quarter does not");
        Check(game.IsProductionReady(premiumCow, now), "independent cow gift is ready");
        var relocatedCow = new Tile(29, 24);
        Check(game.MoveLivestock(premiumCow, relocatedCow, now) && game.IsProductionReady(relocatedCow, now) &&
            !game.IsProductionReady(premiumCow, now), "moving a producing animal preserves its elapsed cooldown");
        Reload();
        int xp = game.Experience;
        Use(relocatedCow); Use(relocatedCow);
        Check(game.Experience == xp + 590, "the black-and-white cow pays 500 base XP with the level-32 profile's 18% bonus once");
        Check(game.UpgradeStructure(ranch, now) && game.GetProduction(ranch, now) is
            { Experience: 200, IntervalSeconds: 43200, Animals.Count: 2 }, "first ranch upgrade expands area and halves interval");
        Check(!game.MoveLivestock(quarterCow, ranch, now), "livestock cannot overwrite occupied ranch");
        Check(game.UpgradeStructure(ranch, now) && game.GetProduction(ranch, now) is
            { Experience: 200, IntervalSeconds: 21600, RemainingSeconds: 21600 }, "second upgrade quarters original interval");
        Wait(21599); Use(ranch);
        xp = game.Experience;
        Check(!game.IsProductionReady(ranch, now), "no payout a second early");
        Wait(1); Use(ranch); Reload(); Use(ranch);
        Check(game.Experience == xp + 200, "upgraded ranch gives exactly one base plus each contributing cow");
        Wait(604800);
        xp = game.Experience;
        Use(ranch);
        Check(game.Experience == xp + 200, "offline production holds one ready collection");
        Check(game.BeginBugs() && game.BeginMining() && !game.BeginBugs() && !game.BeginMining(), "open each minigame once");
        Reload();
        int cash = game.Coins;
        xp = game.Experience;
        Check(game.BugsPending && game.MiningPending && !game.CompleteBugs(1, 2, 3, -1) &&
            game.CompleteBugs(8, 15, 4, 1) && game.CompleteMining(6, 25, 10, 2), "validate and settle two restored game rounds");
        Reload();
        Check(game.TotalBugs == 8 && game.TotalMining == 6 && game.Experience == xp + 40 && game.Coins == cash + 14 &&
            !game.CompleteBugs(8, 15, 4, 1) && !game.CompleteMining(6, 25, 10, 2), "settled game rewards cannot replay");
        var newGame = new FarmGame(map, now);
        Check(!newGame.BeginMining() && !newGame.BeginBugs(), "minigame level gates");
        var miningQuest = FundedProfile(map, now, 33);
        Check(miningQuest.BeginBugs() && miningQuest.CompleteBugs(5, 1, 0, 1) && !miningQuest.CanClaimQuest &&
            miningQuest.BeginMining() && miningQuest.CompleteMining(5, 1, 0, 2) && !miningQuest.CanClaimQuest,
            "wrong game or wrong stage cannot complete the mining quest");
        Check(miningQuest.BeginMining() && miningQuest.CompleteMining(5, 1, 0, 1) && miningQuest.ClaimQuest() &&
            miningQuest.IsQuestCompleted(33), "quest 33 requires mining stage one");
        var bugsQuest = FundedProfile(map, now, 99);
        Check(bugsQuest.BeginBugs() && bugsQuest.CompleteBugs(5, 1, 0, 3) && bugsQuest.ClaimQuest() &&
            bugsQuest.IsQuestCompleted(99), "quest 99 requires bug stage three");
        Residents(now);
    }

    private static void Residents(DateTimeOffset now)
    {
        Tile home = new(20, 5);
        Tile[] sites = [new(2, 5), new(6, 5), new(10, 5), new(14, 5), home];
        var map = new FarmMap(25, 12, new(1, 5), sites);
        var game = FarmGame.CreateEstate(map, now, [new(home, 5001, 0, 6, 7200)]);
        Check(game.ResidentCount == 3 && game.HousedResidentCount == 3, "original starter home contains the starting residents");
        for (int i = 0; i < 3; i++) Check(game.Click(sites[i], now), "order one of three fields");
        now = now.AddMilliseconds(100);
        game.Update(0, now);
        Check(game.AvailableResidentCount == 0 && !game.Click(sites[3], now) &&
            game.GetLand(sites[3]) == LandStage.Unopened, "three concurrent workers");
        now = now.AddMilliseconds(1500);
        game.Update(0, now);
        Check(game.AvailableResidentCount == 3 && !game.Click(sites[3], now) && game.OwnedCount(1001) == 3,
            "each permanent crop plot needs a resident");
        for (int i = 0; i < 3; i++) Check(game.SowField(sites[i], FarmGame.SpinachId, now), "sow one of three fields");
        Check(game.AvailableResidentCount == 0, "growing spinach occupies each worker");
        Check(FarmGame.TryLoad(map, game.Save(), now.AddSeconds(10), out var matured) &&
            matured.AvailableResidentCount == 3 && matured.HousedResidentCount == matured.ResidentCount,
            "maturity releases workers even before harvest and initial housing survives restart");
    }

    internal static FarmGame FundedProfile(FarmMap map, DateTimeOffset now, int quest = 1, int shells = 100, int xp = 4_000_000)
    {
        var estate = FarmGame.CreateEstate(map, now, []);
        estate.ApplyIslandAccountChange(19_700, shells, 0);
        return TutorialQuestTests.LoadQuest(now, estate.Save(), quest, xp, phase: 0, map: map);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
