using MoleWorld.Simulation;

internal static class CrossingTests
{
    internal static void Run(DateTimeOffset now)
    {
        var front = new Tile(62, 20);
        var center = new Tile(64, 19);
        var cliff = new Tile(137, 11);
        var snow = new Tile(167, 11);
        Tile[] barrier = [center, cliff, snow];
        var map = new FarmMap(185, 36, new(70, 20), [], barrier, water: [center], clearableSnow: [snow]);
        var game = LivestockTests.FundedProfile(map, now, quest: 59);
        void Advance(int seconds)
        {
            now = now.AddSeconds(seconds);
            game.Update(200, now);
        }
        void Reload() => game = FarmGame.TryLoad(map, game.Save(), now, out var restored)
            ? restored : throw new InvalidOperationException("crossing save failed");
        Check(game.SelectConstruction(15002) && !game.PlaceConstruction(new(74, 20), now) &&
            game.PlaceConstruction(front, now), "long bridge requires river between two banks");
        Advance(0);
        Check(game.IsWalkBlocked(center) && game.CanClaimQuest && game.Coins == 19000 && game.ClaimQuest(),
            "59 counts original bridge purchase before it opens");
        Advance(431999);
        Reload();
        Check(game.IsWalkBlocked(center), "long bridge cannot be crossed early");
        game.Update(0,now.AddMilliseconds(100));
        now = now.AddMilliseconds(1100);
        game.Update(0,now);
        Check(!game.Click(center, now), "a tap on the completed bridge never orders a walker");
        Advance(0);
        Check(game.PetRoute(map.Spawn, center).Last() == center && game.OwnedCount(15002) == 1, "an actor route can use the completed deck");
        Reload();
        Check(!game.IsWalkBlocked(center) && !game.Click(center, now), "restored bridge deck stays walkable without a tap action");

        game = LivestockTests.FundedProfile(map, now, quest: 95);
        Check(!game.ClearSnowfield() && game.SelectConstruction(FarmGame.HighlandStepsId) &&
            !game.PlaceConstruction(new(136, 11), now) && !game.PlaceConstruction(cliff, now, true) &&
            game.PlaceConstruction(cliff, now), "three original stair sites, non-mirrored only");
        Advance(0);
        Advance(7199);
        Check(!game.CanClaimQuest && !game.ClearSnowfield(), "unfinished stairs cannot open snowfield");
        Advance(1);
        Check(game.CanClaimQuest && !game.IsWalkBlocked(cliff) && game.IsWalkBlocked(snow), "quest 95 needs finished stairs");
        Reload();
        Check(game.ClearSnowfield() && !game.ClearSnowfield() && game.Coins == 2000 && !game.IsWalkBlocked(snow),
            "snow barrier clears for 10000 coins once");
        Reload();
        Check(game.SnowfieldOpen && !game.IsWalkBlocked(snow) && !game.ClearSnowfield(), "open snowfield persists");

        game = LivestockTests.FundedProfile(map, now, quest: 201, xp: 90_000_000);
        Check(game.SelectConstruction(FarmGame.HighlandStepsId) && game.PlaceConstruction(cliff, now), "set up snowfield quest");
        Advance(0);
        Advance(7200);
        Check(!game.CanClaimQuest && game.ClearSnowfield() && game.CanClaimQuest && game.ClaimQuest(),
            "201 credits the actual snowfield purchase");
        DedicatedClock(now);
        Console.WriteLine("PASS six bridge models and three stair sites, immediate payment without a worker, first tick, quick closure and cancellation, stable v39/wallet migration, cold final frame, snow access and permanent expansion.");
    }

    private static void DedicatedClock(DateTimeOffset now)
    {
        Tile west = new(62,20), east = new(96,20), first = new(110,13), gym = new(40,19);
        Tile waterWest = new(64,19), waterEast = new(98,19), waterFirst = new(111,13);
        Tile[] deck = [first,waterFirst];
        var map = new FarmMap(185,36,new(70,20),[],[waterWest,waterEast,waterFirst],
            bridgeSites:[new BridgeSite(15001,first,deck,[waterFirst])],water:[waterWest,waterEast,waterFirst]);
        var farm = LivestockTests.FundedProfile(map,now,quest:13,xp:207250);
        int receipts = 0, completes = 0;
        farm.BuildingPurchased += (site,id) => { Check(site == first && id == 15001, "first bridge debit receipt"); receipts++; };
        farm.BuildingCompleted += (site,id,xp,coins) => { Check(site == first && id == 15001 && xp == 162 && coins == 0,
            "actual level-18 wood bridge reward"); completes++; };
        Check(farm.PlaceFirstBridge(now) && !farm.PlaceFirstBridge(now) && farm.Coins == 19850 && farm.CanClaimQuest &&
            farm.ResidenceWorkers.Count == 0 && farm.AvailableResidentCount == 3 &&
            farm.GetCrossingAppearance(first,now) == CrossingAppearance.Preview && receipts == 1, "buy immediately at the fixed site");
        var quote = farm.GetConstructionQuote(first,now)!.Value;
        Check(quote is { DurationSeconds:1800, Shells:1, CanRemoveBridge:false }, "wood bridge cannot be removed by construction dialog");
        farm.Update(0,now.AddMilliseconds(999));
        byte[] projected = farm.Save();
        Check(FarmGame.TryLoad(map,projected,now.AddSeconds(1),out var early) &&
            early.GetCrossingAppearance(first,now.AddSeconds(1)) == CrossingAppearance.Worksite &&
            early.GetConstructionQuote(first,now.AddSeconds(1))!.Value.StartedAtMs == now.AddMilliseconds(999).ToUnixTimeMilliseconds() &&
            farm.GetCrossingAppearance(first,now) == CrossingAppearance.Preview &&
            farm.GetConstructionQuote(first,now)!.Value.StartedAtMs == now.ToUnixTimeMilliseconds(), "state-1 saving projects state 2 only into the archive");
        farm.Update(0,now.AddSeconds(1));
        Check(farm.GetCrossingAppearance(first,now) == CrossingAppearance.Worksite && farm.IsWalkBlocked(waterFirst) &&
            farm.FinishConstruction(quote,now.AddSeconds(2)), "show the worksite for the full natural duration unless paid");
        int shells = farm.BonusCurrency;
        farm.Update(0,now.AddMilliseconds(2499));
        Check(farm.IsWalkBlocked(waterFirst) && completes == 0 && !farm.FinishConstruction(quote,now) &&
            farm.GetConstructionQuote(first,now) == null && !farm.CancelBridgeConstruction(quote,now), "no duplicate or removal during the paid half-second");
        byte[] paid = farm.Save();
        farm.Update(0,now.AddMilliseconds(2500));
        Check(completes == 1 && !farm.IsWalkBlocked(waterFirst) && farm.ResidentBornAreaKey == 5 &&
            farm.Experience == 207412 && farm.ResidentCount == 3 && farm.Coins == 19850, "open east river, one finish");
        Check(FarmGame.TryLoad(map,paid,now.AddDays(2),out var quick) && quick.IsWalkBlocked(waterFirst), "pending quick charge survives restart");
        quick.Update(0,now.AddDays(2).AddMilliseconds(100));
        Check(quick.Experience == farm.Experience && quick.BonusCurrency == shells && !quick.IsWalkBlocked(waterFirst) &&
            FarmGame.TryLoad(map,quick.Save(),now.AddDays(5),out var settled) && settled.Experience == farm.Experience,
            "a settled quick order never opens or rewards twice");

        foreach (int id in Enumerable.Range(15002,5))
        {
            farm = LivestockTests.FundedProfile(map,now,quest:59,xp:90_000_000);
            Check(farm.SelectConstruction(id) && !farm.PlaceConstruction(new(40,20),now) &&
                farm.PlaceConstruction(west,now), $"original river geometry for {id}");
            var firstQuote = farm.GetConstructionQuote(west,now)!.Value;
            Check(firstQuote.DurationSeconds == 432000 && firstQuote.Shells == 20 && firstQuote.CanRemoveBridge &&
                farm.CancelBridgeConstruction(firstQuote,now) && !farm.FinishConstruction(firstQuote,now) &&
                farm.GetCrossingAppearance(west,now) == CrossingAppearance.None && farm.IsWalkBlocked(waterWest),
                $"remove {id} before construction finishes");
            Check(farm.PlaceConstruction(west,now) && farm.MoveStructure(west,east,now) && farm.ResidentBornAreaKey == 1 &&
                !farm.FinishConstruction(firstQuote,now), "moving an unfinished span only changes its bank");
            farm.Update(0,now.AddDays(5));
            Check(farm.ResidentBornAreaKey == 5 && !farm.IsWalkBlocked(waterEast) && farm.IsWalkBlocked(waterWest) &&
                farm.MoveStructure(east,west,now.AddDays(5)) && farm.ResidentBornAreaKey == 7 &&
                farm.IsWalkBlocked(waterEast) && !farm.IsWalkBlocked(waterWest), "finished bridge reopens a new bank; only the physical deck is walkable");
        }
        farm = LivestockTests.FundedProfile(map,now,quest:95);
        Check(farm.SelectConstruction(12001) && farm.PlaceConstruction(gym,now), "gym for stairs");
        farm.Update(150,now);
        foreach (var stair in FarmGame.HighlandStepSites)
        {
            Check(farm.SelectConstruction(16001) && !farm.IsCrossingGuideOccupied(stair) &&
                !farm.CanPreviewPlacement(null,stair,16001,true,false) && farm.PlaceConstruction(stair,now) &&
                farm.IsCrossingGuideOccupied(stair) && farm.GetConstructionQuote(stair,now) is
                { DurationSeconds:3600, Shells:1, CanRemoveBridge:false }, "fixed unflipped stair, gym time and occupied guide");
            farm.ApplyIslandAccountChange(8000,0,0);
        }
        Check(!farm.CanClaimQuest && farm.AvailableResidentCount == 3, "three simultaneous crossings require no actor");
        farm.Update(0,now.AddHours(1));
        Check(farm.OwnedCount(16001) == 3 && farm.CanClaimQuest && farm.ResidentBornAreaKey == 9, "three stairs open one plateau expansion bit");

        farm = LivestockTests.FundedProfile(map,now,quest:156);
        Check(farm.DispatchResidents(now) && farm.AvailableResidentCount == 0 && farm.PlaceFirstBridge(now),
            "all three residents may already be away when the first bridge is ordered");
        farm.SuspendResidenceWorkers(now.AddMilliseconds(600));
        var returns = now.AddHours(2);
        farm.Update(0,returns);
        Check(farm.GetCrossingAppearance(first,returns) == CrossingAppearance.Preview && farm.IsWalkBlocked(waterFirst),
            "a suspended scene does not run the crossing selector");
        farm.ResumeResidenceWorkers(returns);
        farm.Update(0,returns.AddMilliseconds(399));
        Check(farm.IsWalkBlocked(waterFirst), "the unfinished first tick keeps its remaining foreground interval");
        farm.Update(0,returns.AddMilliseconds(400));
        Check(!farm.IsWalkBlocked(waterFirst) && farm.OwnedCount(15001) == 1 && farm.AvailableResidentCount == 0,
            "next tick observes the whole elapsed construction duration and releases no resident");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
