using System.Numerics;
using MoleWorld.Simulation;

internal static class BuildingWorkTests
{
    private static readonly Tile Site = new(24,18), Spawn = new(5,24);
    private static readonly FarmMap Map = new(60,40,Spawn,[]);

    internal static void Run(DateTimeOffset now)
    {
        var items = ManorCatalog.Default.Items.Where(i => i.Type != 5 && FarmGame.UsesBuildingWorker(i.Id)).ToArray();
        Check(items.Length == 66 && items.Count(i => i.Type is 6 or 12 or 13 or 21) == 11 &&
            items.All(i => i.RewardGold == 0 && i.Field("need_farmer_to_build") == 1), "66 timed non-residential buildings");
        Check(!FarmGame.UsesBuildingWorker(1001) && !FarmGame.UsesBuildingWorker(15001) &&
            !FarmGame.UsesBuildingWorker(12001) && !FarmGame.UsesBuildingWorker(3003), "dedicated constructors and instant items");
        var game = LivestockTests.FundedProfile(Map, now, quest:23, xp:207250);
        game.SceneAssignsResidenceWorkers = true;
        int receipts = 0, finishes = 0, residents = 0;
        game.BuildingPurchased += (tile,id) => { Check(tile == Site && id == 13001, "purchase receipt"); receipts++; };
        game.BuildingCompleted += (tile,id,xp,beans) => { Check(tile == Site && id == 13001 && xp == 86 && beans == 0,
            "engineering completion credits"); finishes++; };
        game.HouseResidentAdded += (_,n) => residents += n;
        Check(game.Level == 18 && game.SelectConstruction(13001) && game.PlaceConstruction(Site,now) &&
            !game.PlaceConstruction(Site,now) && receipts == 1 && game.Coins == 19500 && game.HouseCount == 0 &&
            game.AvailableResidentCount == 3 &&
            !game.CanClaimQuest && game.ArcadeRoomGame(Site) == 0, "pay before the builder is called");
        var quote = game.GetConstructionQuote(Site,now)!.Value;
        Check(!game.AssignResidenceWorker(Site,Spawn,now.AddMilliseconds(99)) &&
            game.AssignResidenceWorker(Site,Spawn,now.AddMilliseconds(100)), "one worker is called after 100ms");
        var job = game.ResidenceWorkers[Site];
        var arrives = DateTimeOffset.FromUnixTimeMilliseconds(job.ArrivesAt);
        game.Update(0, arrives.AddMilliseconds(-1));
        Check(job.Route.Count > 1 && game.AvailableResidentCount == 2 && game.GetConstructionQuote(Site, arrives) is
            { StartedAtMs: long.MaxValue, RemainingSeconds: 86400 }, "route time does not shorten construction");
        game.Update(0,arrives);
        var ending = arrives.AddDays(1);
        Check(quote.SameJob(game.GetConstructionQuote(Site,arrives)!.Value) &&
            game.ResidenceWorkers[Site].EndsAt == ending.ToUnixTimeMilliseconds(), "same order, deadline measured from arrival");
        game.Update(0,ending.AddMilliseconds(-1));
        Check(finishes == 0 && game.ArcadeRoomGame(Site) == 0, "no premature gameplay");
        game.Update(0,ending);
        game.Update(0,ending.AddSeconds(10));
        Check(finishes == 1 && residents == 0 && game.ResidentCount == 3 && game.AvailableResidentCount == 3 &&
            game.HouseCount == 0 && game.Coins == 19500 && game.CanClaimQuest && game.ArcadeRoomGame(Site) == 4 &&
            game.ArcadeCooldownRemaining(Site,ending) == 0, "natural completion pays once, releases the worker and opens the game");
        MillAndReload(now);
        Furniture(now);
        Studio(now);
        Console.WriteLine("PASS 66 ordinary buildings, engineering work and quest, cold mill cooldown, " +
            "two-stage final frame, rectangular work points, stored furniture and flower studio starters.");
    }

    private static void MillAndReload(DateTimeOffset now)
    {
        const int constructionXp = 75; // The mill's 70 base XP with the 8 percent membership bonus.
        var game = LivestockTests.FundedProfile(Map, now, xp: 207_000);
        Check(game.SelectConstruction(6003) && game.PlaceConstruction(Site, now), "place the mill");
        game.Update(0, now.AddMilliseconds(100));
        long starts = game.ResidenceWorkers[Site].StartedAt;
        var loadedAt = DateTimeOffset.FromUnixTimeMilliseconds(starts).AddMinutes(10);
        byte[] snapshot = game.Save();
        int coins = game.Coins, xp = game.Experience;
        game = Load(snapshot, loadedAt);
        Check(game.Coins == coins &&
            game.GetConstructionQuote(Site,loadedAt) is { RemainingSeconds:3000 } && game.GetProduction(Site,loadedAt) == null,
            "preserve the engineer's payment and deadline");
        game.Update(0,loadedAt.AddMilliseconds(100));
        Check(game.ResidenceWorkers[Site].Route.Count == 1 && game.AvailableResidentCount == 2, "recover one attendant");
        loadedAt = now.AddDays(5);
        game = Load(snapshot,loadedAt);
        game.Update(0,loadedAt.AddMilliseconds(99));
        Check(game.GetLand(Site) == LandStage.Building, "overdue cold site has its native preparation callback");
        var settled = loadedAt.AddMilliseconds(100);
        game.Update(0,settled);
        Check(game.GetProduction(Site,settled) is { RemainingSeconds:43200 } && game.Coins == coins &&
            game.Experience == xp + constructionXp && game.AvailableResidentCount == 3, "first production starts on the actual finish callback");
        game = Load(game.Save(),settled.AddHours(11));
        Check(game.GetProduction(Site,settled.AddHours(11)) is { RemainingSeconds:3600 } &&
            game.IsProductionReady(Site,settled.AddHours(12)) && game.Experience == xp + constructionXp,
            "subsequent loads preserve the independent production clock");
    }

    private static void Furniture(DateTimeOffset now)
    {
        var game = LivestockTests.FundedProfile(Map,now);
        game.SceneAssignsResidenceWorkers = true;
        Check(game.SelectConstruction(14021) && game.PlaceConstruction(Site,now), "buy a 2-by-1 chair");
        var front = new Vector2(750,585);
        var a = game.ResidenceWorkers[Site];
        Check(a.Target == front + new Vector2(-30,-15) && game.AssignResidenceWorker(Site,Spawn,now.AddMilliseconds(100)) &&
            game.FlipStructure(Site,now.AddSeconds(1)), "the raw width selects the west point; flip while en route");
        var b = game.ResidenceWorkers[Site];
        Check(b.Key == a.Key && b.Target == front + new Vector2(30,-15) && b.Route.Count > 0 &&
            game.AvailableResidentCount == 2 && !game.CanStoreStructure(Site), "flip keeps the worker and moves the station east");
        var stored = game.Save();
        var read = now.AddSeconds(350);
        var recovered = Load(stored,read);
        recovered.Update(0,read.AddMilliseconds(100));
        var last = recovered.ResidenceWorkers[Site];
        Check(last.RestoredFinalFrame && last.Origin == front && last.ArrivesAt - last.DispatchedAt == 376 &&
            recovered.AvailableResidentCount == 2 && recovered.GetConstructionQuote(Site,read) == null,
            "two-stage prop restores the intermediate frame with no sellable time left");
        var finish = DateTimeOffset.FromUnixTimeMilliseconds(last.ArrivesAt + 1000);
        recovered.Update(0,finish.AddMilliseconds(-1));
        Check(recovered.GetLand(Site) == LandStage.Building, "last restored frame persists to the worker's update");
        recovered.Update(0,finish);
        Check(recovered.OwnedCount(14021) == 1 && recovered.AvailableResidentCount == 3, "no additional chair construction period");
        var late = Load(stored,now.AddHours(1));
        late.Update(0,now.AddHours(1).AddMilliseconds(100));
        Check(late.OwnedCount(14021) == 1, "past twice the job duration the native cold callback finishes directly");

        int xp = recovered.Experience, beans = recovered.Coins;
        Check(recovered.SelectConstruction(14152) && recovered.PlaceConstruction(new(42,17),finish), "place a goods warehouse");
        recovered.Update(100,finish);
        Check(recovered.StoreStructure(Site,finish) && recovered.PlaceStored(14021,0,Site,true,finish) &&
            recovered.ResidenceWorkers.Count == 0 && recovered.Coins == beans && recovered.Experience == xp &&
            recovered.StoredCount(14021) == 0, "taking the finished chair from stock requires no reconstruction or payment");
        var sign = new Tile(34,30);
        Check(recovered.SelectConstruction(14030) && recovered.PlaceConstruction(sign,finish) &&
            recovered.ResidenceWorkers[sign].Target == new Vector2(1050,945), "1-by-1 sign uses the front point");

        var hive = new Tile(40,31);
        Check(recovered.SelectConstruction(14131) && recovered.PlaceConstruction(hive,finish), "place the animated beehive");
        var later = finish.AddDays(2);
        var snapshot = recovered.Save();
        var resumed = Load(snapshot,later);
        resumed.Update(0,later.AddMilliseconds(100));
        Check(resumed.GetProduction(hive,later.AddMilliseconds(100)) is { RemainingSeconds:0 }, "timed beehive's first harvest is ready at completion");
    }

    private static void Studio(DateTimeOffset now)
    {
        var game = LivestockTests.FundedProfile(Map,now);
        int xp = game.Experience;
        Check(game.SelectConstruction(6010) && game.PlaceConstruction(Site,now) && !game.HasFlowerStudio &&
            game.InventoryCount(3106) == 0 && game.InventoryCount(3206) == 0, "studio stock is unavailable on purchase");
        var quote = game.GetConstructionQuote(Site,now)!.Value;
        Check(game.FinishConstruction(quote,now) && !game.FinishConstruction(quote,now), "single quick authorization");
        var due = now.AddMilliseconds(500);
        var cold = Load(game.Save(),now.AddDays(1));
        cold.Update(0,now.AddDays(1).AddMilliseconds(100));
        game.Update(0,due);
        Check(game.HasFlowerStudio && game.InventoryCount(3106) == 3 && game.InventoryCount(3206) == 3 &&
            game.Experience > xp && game.Experience == cold.Experience && cold.InventoryCount(3206) == 3 &&
            game.BonusCurrency == cold.BonusCurrency, "paid save and live completion grant the same three of each starter");
        Check(game.SelectConstruction(3206) && game.PlaceConstruction(new(35,26),due), "place one starter bouquet");
        game.Update(100,due);
        Check(game.InventoryCount(3206) == 2 && game.MoveStructure(Site,new(45,19),due), "relocate the finished studio");
        var again = Load(game.Save(),due.AddDays(2));
        Check(again.InventoryCount(3206) == 2 && again.InventoryCount(3106) == 3, "moving and reloading cannot replenish spent stock");

        Tile[] beds = [new(8,10),new(18,10),new(28,10),new(38,10)];
        var garden = new FarmMap(60,40,Spawn,beds);
        var grower = FarmGame.CreateEstate(garden,now,beds.Select(t => new InitialEstateObject(t,2001,3106,4,21600)));
        grower.ApplyIslandAccountChange(5000,50,207250);
        Check(beds.All(t => grower.FinishField(t,now)) && grower.InventoryCount(3106) == 4 &&
            grower.SelectConstruction(6010) && grower.PlaceConstruction(Site,now) &&
            grower.FinishConstruction(grower.GetConstructionQuote(Site,now)!.Value,now), "build after harvesting four yellow gerberas");
        grower.Update(0,due);
        Check(grower.InventoryCount(3106) == 4 && grower.InventoryCount(3206) == 3,
            "the studio's starter quantity preserves more flowers already earned");
    }

    private static FarmGame Load(byte[] saved, DateTimeOffset now) =>
        FarmGame.TryLoad(Map,saved,now,out var game) ? game : throw new InvalidDataException("Invalid building test save");

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
