using MoleWorld.Simulation;

internal static class FieldWorkerTests
{
    private static readonly Tile Field = new(18, 8), Second = new(29, 8), Flower = new(18, 17), Fruit = new(29, 17), House = new(5, 5);
    private static readonly Tile[] Beds = [Field, Second, Flower, Fruit, House];
    private static readonly FarmMap Map = new(42, 22, new(2, 11), Beds, siteAnchors: Beds.ToDictionary(p => p));
    private static DateTimeOffset At(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);
    private static void Check(bool pass, string title)
    {
        if (!pass) throw new InvalidOperationException(title);
    }
    private static FarmGame Estate(DateTimeOffset now) => FarmGame.CreateEstate(Map, now,
        [new(Field,1001,0,4,0),new(Second,1001,0,4,0),new(Flower,2001,0,4,0),
         new(Fruit,1010,0,4,0),new(House,FarmGame.FieldHouseId,0,4,0)]);
    private static FarmGame Load(FarmGame game, DateTimeOffset now)
    {
        Check(FarmGame.TryLoad(Map, game.Save(), now, out var copy), "field save reload");
        return copy;
    }
    private static void CheckSpeedupMedals(DateTimeOffset now)
    {
        var game = Estate(now);
        game.ApplyIslandAccountChange(20000, 500, 4000000);
        for (int i = 1; i <= 50; i++)
        {
            Check(game.SowField(Field, 3001, now, Map.Spawn) && game.Accelerate(Field, now) &&
                !game.Accelerate(Field, now), $"One paid field speedup per crop ({i})");
            Check(game.SowField(Flower, 3103, now, Map.Spawn) && game.Accelerate(Flower, now), $"Flower speedup {i}");
            now = now.AddMilliseconds(500);
            game.Update(0, now);
            Check(game.FinishField(Field, now) && game.FinishField(Flower, now), $"Harvest speedup pair {i}");
            game.UpdateAchievements(0);
            Check(game.AchievementUnlocked(4) == (i >= 10) && game.AchievementUnlocked(5) == (i >= 10) &&
                game.AchievementUnlocked(48) == (i >= 49) && game.AchievementUnlocked(49) == (i >= 49) &&
                !game.AchievementUnlocked(6) && !game.AchievementUnlocked(50), $"Original speedup thresholds at {i}");
            if (i is 9 or 10 or 48 or 49) game = Load(game, now);
        }
    }

    internal static void Run(DateTimeOffset now)
    {
        CheckSpeedupMedals(now);
        long start = now.ToUnixTimeMilliseconds();
        var farm = Estate(now);
        int seeds = farm.Seeds, coins = farm.Coins, workers = farm.AvailableResidentCount;
        int sow = 0;
        farm.ActionCompleted += (action, _) => { if (action == FarmAction.Sow) sow++; };
        Check(farm.SowField(Field, 3001, now, Map.Spawn) && !farm.SowField(Field, 3001, now, Map.Spawn) &&
            farm.Seeds == Math.Max(0, seeds - 1) && farm.Coins == coins && sow == 1, "single paid sow action");
        var job = farm.FieldWorkers[Field];
        Check(job.Route[0] == Map.Spawn && job.Route.Count > 1 && job.WorkPoint is 0 or 1 or 2 or 4 or 5 or 6 &&
            job.ArrivesAt == job.GrowsAt && job.EndsAt == job.ArrivesAt + 10000 && job.ArrivesAt > start + 500 &&
            farm.AvailableResidentCount == workers - 1, "assigned actual route and chosen original perimeter");
        farm.TendSownFields(now.AddMilliseconds(500));
        Check(farm.GetPlot(Field, now) == CropStage.Planted && farm.SecondsUntilMature(Field, now) == 10 &&
            !farm.PlanReminders(now, 2).Any(r => r.Id == "crop-mature"), "half-second tick cannot start a distant field");
        var early = Load(farm, now.AddMilliseconds(500));
        Check(farm.FieldWorkers[Field] == job && farm.GetPlot(Field, now) == CropStage.Planted &&
            early.GetPlot(Field, now) == CropStage.Watered && early.FieldWorkers[Field].GrowsAt == start + 500 &&
            early.FieldWorkers[Field].Route.Count == 1 && early.FieldWorkers[Field].Key == job.Key && early.Seeds == farm.Seeds,
            "ordinary snapshot starts its copy while the actual villager remains en route");
        farm.Update(0, At(job.ArrivesAt));
        Check(farm.GetCropProgress(Field, At(job.GrowsAt + 499)) == (4, 9, 1) &&
            farm.GetCropProgress(Field, At(job.EndsAt - 1)) == (99, 0, 1) &&
            farm.GetCropProgress(Field, At(job.EndsAt)) == (100, 0, 0),
            "the progress percentage and text truncate separately from the shell price");
        Check(farm.GetPlot(Field, At(job.ArrivesAt)) == CropStage.Watered && farm.SecondsUntilMature(Field, At(job.ArrivesAt)) == 10 &&
            farm.PlanReminders(At(job.ArrivesAt), 2).Single(r => r.Id == "crop-mature").Due == At(job.EndsAt), "arrival starts timer and reminder together");
        var cold = Load(farm, At(job.EndsAt - 1));
        Check(cold.GetPlot(Field, At(job.EndsAt - 1)) == CropStage.Watered && cold.FieldWorkers[Field].Key == job.Key &&
            cold.FieldWorkers[Field].GrowsAt == job.GrowsAt && cold.AvailableResidentCount == workers - 1, "unripe cold field keeps original deadline");
        cold.Update(0, At(job.EndsAt));
        Check(cold.GetPlot(Field, At(job.EndsAt)) == CropStage.Mature && cold.FieldWorkers.Count == 0 &&
            cold.AvailableResidentCount == workers && cold.Harvested == 0 && cold.FinishField(Field, At(job.EndsAt)) &&
            !cold.FinishField(Field, At(job.EndsAt)) && cold.Harvested == 1, "maturity releases before the separately paid harvest");

        var waiting = Estate(now);
        Check(waiting.SowField(Field, 3001, now, null) && waiting.SowField(Second, 3001, now, null) &&
            waiting.AvailableResidentCount == workers && waiting.FieldWorkers[Field].EndsAt == long.MaxValue, "no route or grow clock before assignment");
        waiting.Update(0, now.AddDays(1));
        Check(waiting.GetPlot(Field, now.AddDays(1)) == CropStage.Planted && waiting.SecondsUntilMature(Field, now.AddDays(1)) == 10 &&
            waiting.AssignFieldWorker(Second, Map.Spawn, now.AddDays(1)) && !waiting.AssignFieldWorker(Second, Map.Spawn, now.AddDays(1)),
            "unassigned live field waits until one real resident can take it");
        waiting.SuspendFieldWorkers(now.AddDays(1));
        Check(waiting.FieldWorkers.Values.All(w => w.GrowsAt == start + 86400000 && w.EndsAt == start + 86410000) &&
            waiting.GetPlot(Field, now.AddDays(1)) == CropStage.Watered &&
            Load(waiting, now.AddDays(1).AddSeconds(10)).FieldWorkers.Count == 0, "suspension starts both in-memory and durable timers");

        var bulk = Estate(now);
        bulk.ApplyIslandAccountChange(2000, 20, 2_000_000);
        var selected = new List<Tile>();
        Check(bulk.PlantAll(FarmGame.FieldHouseId, 3001, now, onSown: selected.Add, workerFor: plot => plot == Field ? Map.Spawn : new Tile(40, 12)) == 2 &&
            selected.SequenceEqual([Second, Field]) && bulk.FieldWorkers[Field].Route[0] == Map.Spawn &&
            bulk.FieldWorkers[Second].Route[0] == new Tile(40, 12) && bulk.AvailableResidentCount == 1 &&
            bulk.FieldWorkers.Values.Select(w => w.Key).Distinct().Count() == 2, "one selected resident per batch bed in depth order");
        Check(bulk.SowField(Flower, 3103, now, Map.Spawn) && bulk.FieldWorkers[Flower].WorkPoint is 1 or 3 &&
            bulk.FieldWorkPoints(Flower).Count == 6 && !bulk.SowField(Fruit, 1101, now, Map.Spawn) &&
            bulk.AvailableResidentCount == 0, "two-size flower geometry and pre-sale population gate");
        Check(bulk.RemoveGrowingCrop(Flower, 3103, now) && !bulk.FieldWorkers.ContainsKey(Flower) && bulk.AvailableResidentCount == 1,
            "early crop removal releases only its own booked worker");
        bulk.ApplyIslandAccountChange(0, 10, 1_000_000);
        int before = bulk.BonusCurrency;
        Check(bulk.SowField(Fruit, 1101, now, Map.Spawn) && bulk.FieldWorkPoints(Fruit).Count == 8 &&
            bulk.Accelerate(Fruit, now) && bulk.AvailableResidentCount == 0 && bulk.BonusCurrency < before &&
            bulk.GetCropPhase(Fruit, now) == -1, "pay while the resident is en route and retain the preview");
        int paid = bulk.BonusCurrency;
        var beforeReveal = now.AddMilliseconds(499);
        bulk.SuspendFieldWorkers(beforeReveal);
        Check(bulk.IsFinishingCrop(Fruit, beforeReveal) && !bulk.Accelerate(Fruit, beforeReveal) &&
            !bulk.RemoveGrowingCrop(Fruit, 1101, beforeReveal) && !bulk.FinishField(Fruit, beforeReveal) &&
            bulk.BonusCurrency == paid && bulk.FieldWorkers.ContainsKey(Fruit) && bulk.AvailableResidentCount == 0,
            "the half-second quick-crop callback cannot be paid twice, harvested or interrupted");
        Check(FarmGame.TryLoad(Map, bulk.Save(), beforeReveal, out var quickSave) && quickSave.BonusCurrency == paid &&
            quickSave.GetPlot(Fruit, beforeReveal) == CropStage.Mature && !quickSave.FieldWorkers.ContainsKey(Fruit) &&
            quickSave.AvailableResidentCount == 1, "a save projects the paid crop without its transient worker");
        var due = now.AddMilliseconds(500);
        bulk.Update(0, due);
        Check(!bulk.FieldWorkers.ContainsKey(Fruit) && bulk.AvailableResidentCount == 1 &&
            bulk.GetPlot(Fruit, due) == CropStage.Mature && bulk.Harvested == 0, "one resident returns at 500ms before harvest");

        var barrier = new FarmMap(42, 22, Map.Spawn, [Field], Enumerable.Range(0, 22).Select(y => new Tile(8, y)));
        var blocked = FarmGame.CreateEstate(barrier, now, [new(Field, 1001, 0, 4, 0)]);
        Check(blocked.PathToField(Map.Spawn, Field) == null && blocked.SowField(Field, 3001, now, Map.Spawn) &&
            blocked.FieldWorkers[Field].Route.SequenceEqual([Map.Spawn]), "assigned resident takes direct fallback on disconnected field");
        job = blocked.FieldWorkers[Field];
        var delta = blocked.FieldWorkPoints(Field)[job.WorkPoint] - new System.Numerics.Vector2(90, 360);
        Check(job.ArrivesAt == start + (long)Math.Ceiling(delta.Length() * 1000d / 89.4), "fallback duration is true screen distance at 89.4 pixels per second");
    }
}
