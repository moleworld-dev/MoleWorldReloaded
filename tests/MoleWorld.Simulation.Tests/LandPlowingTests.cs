using System.Numerics;
using MoleWorld.Simulation;

internal static class LandPlowingTests
{
    private static readonly Tile Site = new(18, 8), Spawn = new(2, 11);
    private static readonly FarmMap Map = new(42, 22, Spawn, [Site]);
    private static DateTimeOffset At(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    private static void Check(bool pass, string what)
    {
        if (!pass) throw new InvalidOperationException(what);
    }

    internal static void Run(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now) { SceneAssignsPlowWorkers = true };
        int purchases = 0, finishes = 0;
        game.SeedBedPurchased += (tile, id) => { Check(tile == Site && id == 1001, "paid site and item"); purchases++; };
        game.SeedBedCompleted += (tile, xp, gold) =>
        {
            Check(tile == Site && xp == 10 && gold == 0, "actual settlement only");
            finishes++;
        };
        Check(game.Click(Site, now) && !game.Click(Site, now) && game.Coins == 290 &&
            game.Experience == 0 && game.QuestProgress == 0 && game.AvailableResidentCount == 3 &&
            game.GetConstructionQuote(Site, now) == null && purchases == 1, "purchase charges once before dispatch");
        Check(!game.AssignPlowWorker(Site, Spawn, now.AddMilliseconds(99)) &&
            game.AssignPlowWorker(Site, Spawn, now.AddMilliseconds(100)) &&
            !game.AssignPlowWorker(Site, Spawn, now.AddMilliseconds(100)), "one worker after 0.1 seconds");
        var job = game.PlowWorkers[Site];
        Check(job.Route[0] == Spawn && job.Route.Count > 1 && job.EndsAt == job.ArrivesAt + 1500 &&
            game.AvailableResidentCount == 2, "original walking and animation duration");
        Check(!game.SowField(Site, 3001, At(job.ArrivesAt - 1)) && game.GetLand(Site) == LandStage.Building &&
            finishes == 0 && game.QuestProgress == 0, "construction duration is arrival, not table build_time");
        game.Update(0, At(job.ArrivesAt));
        Check(game.GetLand(Site) == LandStage.Ready && game.QuestProgress == 1 && finishes == 1 &&
            game.Experience == 10 && game.AvailableResidentCount == 2, "ready and quest progress on arrival");
        Check(game.SowField(Site, 3001, At(job.ArrivesAt), Spawn) && game.AvailableResidentCount == 1 &&
            game.FieldWorkers.ContainsKey(Site), "a second resident can sow during action 11");
        game.Update(0, At(job.EndsAt - 1));
        Check(game.PlowWorkers.ContainsKey(Site) && game.AvailableResidentCount == 1, "last millisecond of action 11");
        game.Update(0, At(job.EndsAt));
        Check(!game.PlowWorkers.ContainsKey(Site) && game.AvailableResidentCount == 2 && finishes == 1 &&
            game.QuestProgress == 1 && game.Coins == 290, "release without any second payment or award");
        CheckRestore(now);
        CheckFocus(now);
        CheckKinds(now);
        CheckEditAndRoute(now);
        Console.WriteLine("PASS paid soil placement, dispatch, arrival, action 11, second resident, three soil types and XP, " +
            "area/card/member, interrupted work, free move and unreachable terrain");
    }

    private static void CheckFocus(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now) { SceneAssignsPlowWorkers = true };
        Check(game.PlaceSeedBed(Site, now), "purchase before losing focus");
        game.PausePlows(now.AddMilliseconds(50));
        var resume = now.AddHours(3).AddMilliseconds(50);
        game.SuspendFieldWorkers(resume);
        Check(game.PlowsPaused && game.PlowClockMilliseconds == now.AddMilliseconds(50).ToUnixTimeMilliseconds() &&
            !game.AssignPlowWorker(Site, Spawn, resume) && game.GetLand(Site) == LandStage.Building &&
            game.Coins == 290 && game.Experience == 0 && game.AvailableResidentCount == 3, "background cannot dispatch or settle");
        game.ResumePlows(resume);
        Check(!game.AssignPlowWorker(Site, Spawn, resume.AddMilliseconds(49)) &&
            game.AssignPlowWorker(Site, Spawn, resume.AddMilliseconds(50)), "remaining 50ms to dispatch");
        var job = game.PlowWorkers[Site];
        game.PausePlows(At(job.ArrivesAt - 120));
        game.Update(0, At(job.ArrivesAt + 1_000_000));
        Check(game.Experience == 0 && game.AvailableResidentCount == 2, "sleeping while walking");
        game.ResumePlows(At(job.ArrivesAt + 1_000_000));
        var shifted = game.PlowWorkers[Site];
        Check(shifted.Key == job.Key && shifted.ArrivesAt == job.ArrivesAt + 1_000_120, "resume keeps the same job");
        game.Update(0, At(shifted.ArrivesAt));
        game.PausePlows(At(shifted.EndsAt - 87));
        game.Update(0, At(shifted.EndsAt + 70_000));
        Check(game.Experience == 10 && game.AvailableResidentCount == 2, "animation paused without releasing resident");
        game.ResumePlows(At(shifted.EndsAt + 70_000));
        game.Update(0, At(shifted.EndsAt + 70_086));
        Check(game.AvailableResidentCount == 2, "one millisecond of action 11 left");
        game.Update(0, At(shifted.EndsAt + 70_087));
        Check(game.AvailableResidentCount == 3 && game.QuestProgress == 1, "resumed once");
    }

    private static void CheckRestore(DateTimeOffset now)
    {
        var live = new FarmGame(Map, now) { SceneAssignsPlowWorkers = true };
        Check(live.ClickNearestPlot(Site, now), "keyboard purchase");
        live.SuspendFieldWorkers(now.AddSeconds(10));
        byte[] pending = live.Save();
        Check(live.Experience == 0 && live.GetLand(Site) == LandStage.Building, "suspend and save preserve unplowed soil");
        var late = now.AddDays(4);
        Check(FarmGame.TryLoad(Map, pending, late, out var restored), "cold load");
        Check(restored.PlowWorkers.Count == 0 && restored.GetLand(Site) == LandStage.Building &&
            restored.AvailableResidentCount == 3 && restored.QuestProgress == 0, "cold state 1 without an actor");
        int shown = 0;
        restored.SeedBedCompleted += (_, xp, gold) => { Check(xp == 10 && gold == 0, "cold floating XP"); shown++; };
        restored.Update(0, late.AddMilliseconds(99));
        Check(shown == 0 && restored.Experience == 0, "first frame before restore callback");
        restored.Update(0, late.AddMilliseconds(100));
        Check(shown == 1 && restored.GetLand(Site) == LandStage.Ready && restored.QuestProgress == 1 &&
            restored.Experience == 10 && restored.Coins == 290 && restored.AvailableResidentCount == 3,
            "cold settlement without employee reservation or second debit");
        Check(FarmGame.TryLoad(Map, restored.Save(), late.AddDays(1), out var again), "reload completed land");
        again.Update(0, late.AddDays(2));
        Check(again.Experience == 10 && again.QuestProgress == 1, "no replay from state 2");

    }

    private static void CheckKinds(DateTimeOffset now)
    {
        Tile workshop = new(5, 6), house = new(17, 8);
        var map = new FarmMap(42, 22, Spawn, [Site, workshop, house]);
        foreach (var (bed, prerequisite, influencer, price, areaXp) in new[]
        {
            (1001, 5001, FarmGame.FieldHouseId, 10, 12), (2001, 6010, FarmGame.FlowerHouseId, 50, 62),
            (1010, 6013, FarmGame.FruitHouseId, 200, 125)
        })
        {
            var game = FarmGame.CreateEstate(map, now, [new(workshop, prerequisite, 0, 4, 0), new(house, influencer, 0, 4, 0)]);
            game.ApplyIslandAccountChange(1000, 50, 100_000_000);
            Check(game.SelectConstruction(bed) && game.BuyBoostCard(20201, now), "seed bed and XP card eligible " + bed);
            int coins = game.Coins, xp = game.Experience, expected = (int)(Math.Ceiling(areaXp * 1.2) * 1.18f);
            Check(game.PlaceConstruction(Site, now) && game.Coins == coins - price && game.Experience == xp,
                "normal map entry charges original cost " + bed);
            game.Update(0, now.AddMilliseconds(100));
            Check(game.Experience == xp + expected && game.Coins == coins - price && game.Harvested == 0,
                $"soil {bed} area/card/member XP: got {game.Experience-xp}, expected {expected}");
        }
    }

    private static void CheckEditAndRoute(DateTimeOffset now)
    {
        var blocked = new FarmMap(42, 22, Spawn, [Site], Enumerable.Range(0, 22).Select(y => new Tile(8, y)));
        var game = new FarmGame(blocked, now) { SceneAssignsPlowWorkers = true };
        var foot = new Vector2(92, 363);
        Check(game.CanPreviewPlacement(null, Site, 1001, false, false) && game.PlaceConstruction(Site, now) &&
            game.AssignPlowWorker(Site, Spawn, now.AddMilliseconds(100), foot), "legal soil across disconnected terrain");
        var job = game.PlowWorkers[Site];
        Check(job.Route.SequenceEqual([Spawn]) && job.ArrivesAt - job.DispatchedAt ==
            (long)Math.Ceiling(Vector2.Distance(foot,job.Target) * 1000d / 89.4), "direct fallback from actual foot position");
        var editable = new FarmGame(Map, now) { SceneAssignsPlowWorkers = true };
        var destination = new Tile(27, 10);
        Check(editable.PlaceSeedBed(Site, now) && editable.AssignPlowWorker(Site, Spawn, now.AddMilliseconds(100)),
            "editable work order");
        int key = editable.PlowWorkers[Site].Key;
        Check(editable.MoveStructure(Site, destination, now.AddMilliseconds(300)) &&
            editable.PlowWorkers[destination].Key == key && editable.Coins == 290 && editable.Experience == 0, "move preserves order");
        var moved = editable.PlowWorkers[destination];
        editable.Update(0, At(moved.ArrivesAt));
        int xp = editable.Experience;
        Check(editable.MoveStructure(destination, new(31, 13), At(moved.ArrivesAt)) && editable.FinishingPlows.Single().Key == key &&
            editable.AvailableResidentCount == 2 && editable.Experience == xp && editable.Coins == 290, "move finished soil during animation");
        editable.Update(0, At(moved.EndsAt));
        Check(editable.FinishingPlows.Count == 0 && editable.AvailableResidentCount == 3, "return detached original actor");
    }
}
