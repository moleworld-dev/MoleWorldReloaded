using System.Numerics;
using MoleWorld.Simulation;

internal static class ResidenceWorkTests
{
    private static readonly Tile Site = new(18, 8), Spawn = new(2, 11);
    private static readonly FarmMap Map = new(42, 22, Spawn, [Site]);
    private static DateTimeOffset At(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static FarmGame Buy(DateTimeOffset now)
    {
        var farm = LivestockTests.FundedProfile(Map, now, quest: 4, shells: 10, xp: 50);
        farm.SceneAssignsResidenceWorkers = true;
        int receipts = 0;
        farm.ResidencePurchased += (tile, id) => { Check(tile == Site && id == 5001, "house receipt"); receipts++; };
        Check(farm.SelectConstruction(5001) && farm.CanPreviewPlacement(null, Site, 5001, false, false) &&
            farm.PlaceConstruction(Site, now) && !farm.PlaceConstruction(Site, now), "one normal purchase");
        Check(farm.Coins == 19970 && farm.HouseCount == 1 && farm.QuestProgress == 1 && farm.CanClaimQuest &&
            farm.HousedResidentCount == 0 && farm.ResidentCount == 3 && farm.AvailableResidentCount == 3 &&
            farm.Experience == 50 && receipts == 1, "immediate debit, room slot and construction quest");
        return farm;
    }

    internal static void Run(DateTimeOffset now)
    {
        var busy = LivestockTests.FundedProfile(new FarmMap(60, 30, Spawn, []), now);
        busy.SceneAssignsResidenceWorkers = true;
        Check(busy.SelectConstruction(5001), "choose house for the worker availability check");
        for (int i = 0; i < 3; i++)
        {
            var site = new Tile(12 + 10 * i, 12);
            Check(busy.PlaceConstruction(site, now) && busy.AssignResidenceWorker(site, Spawn, now.AddSeconds(i + 1)),
                "assign one resident to each current build");
        }
        var next = new Tile(43, 12);
        int balance = busy.Coins;
        Check(busy.NeedsBuilder(ManorCatalog.Default.FindItem(5001)!) &&
            !busy.CanPreviewPlacement(null, next, 5001, false, false) &&
            !busy.PlaceConstruction(next, now.AddSeconds(4)) && busy.Status.Contains("居民") && busy.Coins == balance,
            "shop, preview and confirmation agree when every builder is busy");

        var farm = Buy(now);
        var first = farm.GetConstructionQuote(Site, now)!.Value;
        Check(first is { DurationSeconds: 120, RemainingSeconds: 120, ProgressPercent: 0, Shells: 1 } &&
            !farm.AssignResidenceWorker(Site, Spawn, now.AddMilliseconds(99)), "full quote and delayed hire");
        var foot = new Vector2(91, 362);
        Check(farm.AssignResidenceWorker(Site, Spawn, now.AddMilliseconds(100), foot), "dispatch real worker");
        var work = farm.ResidenceWorkers[Site];
        Check(work.Route.Count > 1 && work.Route[0] == Spawn && work.Origin == foot && work.Target == new Vector2(600, 270) &&
            work.StartedAt == long.MaxValue && farm.AvailableResidentCount == 2 &&
            !farm.AssignResidenceWorker(Site, Spawn, now.AddMilliseconds(100)), "original house work point and single employee");
        farm.Update(0, At(work.ArrivesAt - 1));
        Check(farm.GetConstructionQuote(Site, At(work.ArrivesAt - 1))!.Value.ProgressPercent == 0, "travelling earns no construction time");
        farm.Update(0, At(work.ArrivesAt));
        work = farm.ResidenceWorkers[Site];
        Check(work.StartedAt == work.ArrivesAt && work.EndsAt == work.ArrivesAt + 120000 &&
            first.SameJob(farm.GetConstructionQuote(Site, At(work.ArrivesAt))!.Value), "first arrival starts same paid job");
        farm.Update(0, At(work.StartedAt + 60000));
        Check(farm.GetConstructionQuote(Site, At(work.StartedAt+60000)) is { RemainingSeconds: 60, ProgressPercent: 50 },
            "halfway to completion");
        int completed = 0, movedIn = 0;
        farm.ResidenceCompleted += (tile, id, xp) => { Check(tile == Site && id == 5001 && xp == 15, "floating reward"); completed++; };
        farm.HouseResidentAdded += (_, count) => movedIn += count;
        farm.Update(0, At(work.EndsAt - 1));
        Check(completed == 0 && farm.AvailableResidentCount == 2, "last millisecond before occupancy");
        farm.Update(0, At(work.EndsAt));
        farm.Update(0, At(work.EndsAt + 1000));
        Check(farm.ResidentCount == 4 && farm.AvailableResidentCount == 4 && completed == 1 && movedIn == 1 &&
            farm.Experience == 65 && farm.Coins == 19970 && farm.HouseCount == 1 && farm.QuestProgress == 1,
            "builder is free and one new resident moves in once");
        CheckArchive(now);
        CheckQuickAndMove(now);
        CheckGymAndBank(now);
        Console.WriteLine("PASS residence purchase, builder, wall-clock phases, room limit and population, move, gym, " +
            "500ms paid completion, suspend, save projection, 100ms cold settlement.");
    }

    private static void CheckArchive(DateTimeOffset now)
    {
        var farm = Buy(now);
        var snapshot = now.AddSeconds(9);
        farm.Update(0, snapshot);
        Check(FarmGame.TryLoad(Map, farm.Save(), snapshot.AddSeconds(20), out var loaded) &&
            farm.ResidenceWorkers[Site].StartedAt == long.MaxValue &&
            loaded.ResidenceWorkers[Site].StartedAt == snapshot.ToUnixTimeMilliseconds(), "normal save promotes only the archived waiting house");
        var read = snapshot.AddSeconds(20);
        loaded.Update(0, read.AddMilliseconds(99));
        Check(loaded.ResidenceWorkers[Site].Route.Count == 0, "restoration callback is delayed");
        loaded.Update(0, read.AddMilliseconds(100));
        Check(loaded.AvailableResidentCount == 2 && loaded.ResidenceWorkers[Site].Route.Count == 1 &&
            loaded.GetConstructionQuote(Site,read.AddMilliseconds(100)) is { RemainingSeconds: 99 }, "cold worker beside active site");
        farm.SuspendResidenceWorkers(snapshot);
        farm.Update(0, snapshot.AddDays(2));
        Check(farm.ResidenceWorkers[Site].StartedAt == snapshot.ToUnixTimeMilliseconds() && farm.Experience == 50, "suspend starts live clock");
        farm.ResumeResidenceWorkers(snapshot.AddDays(2));
        Check(farm.Experience == 65 && farm.ResidentCount == 4, "resume after absolute deadline");
    }

    private static void CheckQuickAndMove(DateTimeOffset now)
    {
        var farm = Buy(now);
        var first = farm.GetConstructionQuote(Site, now)!.Value;
        var changed = new Tile(26, 12);
        Check(farm.MoveStructure(Site, changed, now) && !farm.FinishConstruction(first, now), "old address cannot authorize payment");
        var quote = farm.GetConstructionQuote(changed, now)!.Value;
        Check(farm.FinishConstruction(quote, now) && !farm.FinishConstruction(quote, now) &&
            farm.BonusCurrency == 9 && farm.Experience == 50 && farm.ResidenceWorkers[changed].QuickWorksiteProgress == 0,
            "quick finish authorized once before dispatch");
        farm.Update(0, now.AddMilliseconds(499));
        Check(farm.GetLand(changed) == LandStage.Building, "retain real construction for half a second");
        Check(FarmGame.TryLoad(Map, farm.Save(), now.AddHours(1), out var recovered), "read paid unfinished quick build");
        recovered.Update(0, now.AddHours(1).AddMilliseconds(100));
        farm.Update(0, now.AddMilliseconds(500));
        Check(farm.Experience == 65 && recovered.Experience == 65 && recovered.ResidentCount == 4 &&
            recovered.BonusCurrency == 9 && recovered.Coins == 19970, "saving in 500ms window never loses receipt");
    }

    private static void CheckGymAndBank(DateTimeOffset now)
    {
        Tile gym = new(2, 3), bank = new(30, 16), depot = new(33, 5), extra = new(11, 12);
        var map = new FarmMap(42, 22, Spawn, [gym, bank, Site, depot, extra]);
        var farm = FarmGame.CreateEstate(map, now, [new(gym,12001,0,4,0), new(bank,60004,0,4,0),
            new(depot,16059,0,4,0)]);
        farm.ApplyIslandAccountChange(0, 10, 50);
        Check(farm.HouseCount == 1 && farm.HousedResidentCount == 0 && farm.ResidentCount == 3, "bank occupies room limit but supplies no resident");
        Check(farm.SelectConstruction(5001) && farm.ClickNearestPlot(Site, now) && !farm.PlaceConstruction(extra,now) &&
            farm.HouseCount == 2 && farm.GetConstructionQuote(Site, now) is { DurationSeconds:60 }, "room limit and gym locked in at purchase");
        farm.Update(0, now.AddMilliseconds(100));
        var work = farm.ResidenceWorkers[Site];
        farm.Update(0, At(work.StartedAt + 30000));
        Check(farm.MoveStructure(Site, extra, At(work.StartedAt + 30000)) &&
            farm.ResidenceWorkers[extra].Key == work.Key && farm.ResidenceWorkers[extra].EndsAt == work.EndsAt, "moving a half-built house neither restarts nor shortcuts it");
        farm.Update(0, At(work.EndsAt));
        int xp = farm.Experience, beans = farm.Coins;
        Check(farm.StoreStructure(extra, At(work.EndsAt)) && farm.StoredHouseResidents == 1 && farm.ResidentCount == 4 &&
            farm.PlaceStored(5001, 0, Site, false, At(work.EndsAt)) && farm.AvailableResidentCount == 4 &&
            farm.Experience == xp && farm.Coins == beans && farm.ResidenceWorkers.Count == 0, "storing and retrieving house preserve inhabitants without a new job");
    }
}
