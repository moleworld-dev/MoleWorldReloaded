using WindEngine.Graphics.Imaging;
using System.Diagnostics;
using MoleWorld.Client;
using MoleWorld.Client.Bugs;
using MoleWorld.Client.CutFruit;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorJourney
{
    private readonly ManorScene scene;
    private readonly string assets;
    private FarmGame game;
    private DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(8));
    private readonly List<Tile> sites = [];
    private readonly List<Tile> paddocks = [];
    private readonly Tile[] candidates;
    private int rounds, planted, built, fortunes;
    private int lastConstruction;
    private Tile lastSite;

    internal ManorJourney(string assets)
    {
        this.assets = assets;
        scene = ManorScene.Load(File.ReadAllBytes(Path.Combine(assets, "manor", "home.json")));
        game = FarmGame.CreateEstate(scene.Map, now, scene.InitialObjects);
        sites.AddRange(scene.InitialObjects.Select(o => o.Site));
        paddocks.AddRange(sites.Where(t => game.GetStructureId(t) == FarmGame.LandId));
        candidates = (from y in Enumerable.Range(2, scene.Map.Height - 2)
                      from x in Enumerable.Range(8, scene.Map.Width - 8)
                      let t = new Tile(x, y)
                      where !scene.Map.IsBlocked(t)
                      orderby x % 6 == 0 && y % 4 == 0 ? 0 : 1,
                          Math.Abs(x - scene.Map.Spawn.X) + 2 * Math.Abs(y - scene.Map.Spawn.Y)
                      select t).ToArray();
        Check(game.ActiveQuestId == 1 && game.Coins == 300 && game.Experience == 0 && game.BonusCurrency == 0 &&
            game.ResidentCount == 3 && paddocks.Count == 1, "unmodified original new estate");
    }

    internal void Run(int through)
    {
        var watch = Stopwatch.StartNew();
        while (game.ActiveQuestId <= through)
        {
            var q = game.ActiveQuest ?? throw new InvalidOperationException("Unknown quest");
            Earn(q.TakeLevel, 0, 0);
            for (int i = 0; !game.CanClaimQuest && i < Math.Max(10, q.Quantity + 3); i++)
            {
                int previous = game.QuestProgress;
                switch (q.Action)
                {
                    case "req_building": case "req_own":
                        if (q.Id == 5) { Check(game.GetLand(lastSite) == LandStage.Building && lastConstruction == 5001, "new tutorial house"); Finish(lastSite); }
                        else if (q.Objects.Any(FarmGame.IsBouquet)) PlaceBouquet(q);
                        else if (q.Objects.Any(id => id is >= 1201 and <= 1208)) Candy(q);
                        else Build(Choose(q.Objects), q.Action == "req_own");
                        break;
                    case "req_plant": QuestCrops(q.Objects[0], q.Quantity - game.QuestProgress, false); break;
                    case "req_harvest": QuestCrops(q.Objects[0], q.Quantity - game.QuestProgress, true); break;
                    case "req_work":
                        WaitForHands(Math.Min(q.Objects[0], game.ResidentCount));
                        while (game.AvailableResidentCount < q.Objects[0])
                        {
                            Earn(game.Level, 0, Item(19001).CostVipGold);
                            Check(game.RecruitResident(), "recruit an extra resident for dispatch");
                        }
                        Check(game.DispatchResidents(now), "dispatch original residents");
                        workSeconds += q.Quantity;
                        while (q.Id > 51 && game.WorkRemaining(now) >= 86400) ProduceCycle(0);
                        Advance(game.WorkRemaining(now)); break;
                    case "req_update": Upgrade(q); break;
                    case "req_game": Play(q.Objects[0], q.Quantity); break;
                    case "lele_gift": Check(game.ClaimTutorialLeleGift(now), "collect Lele's shell at home"); break;
                    case "friend_ranking":
                        game.OpenTutorialFriendRanking();
                        Check(game.ReturnFromTutorialFriendRanking(), "return from the featured village list");
                        break;
                    case "silt_visit": Check(game.VisitNpcManor(), "return from Silt's manor"); break;
                    case "island_visit": Check(game.VisitGoldenIsland(), "visit Golden Island"); break;
                    case "edit_mode": Check(game.EnterEditMode(), "open estate edit mode"); break;
                    default: throw Failure("original quest action " + q.Action);
                }
                Check(game.QuestProgress > previous, "requested action did not advance " + q.Action);
            }
            Check(game.CanClaimQuest && game.ClaimQuest() && game.ActiveQuestId == q.Id + 1, "claim earned quest");
            if (q.Id != 4 && lastConstruction != 0 && game.GetLand(lastSite) == LandStage.Building) Finish(lastSite);
            Check(FarmGame.TryLoad(scene.Map, game.Save(), now, out var restored) &&
                restored.ActiveQuestId == game.ActiveQuestId && restored.Coins == game.Coins &&
                restored.Experience == game.Experience && restored.BonusCurrency == game.BonusCurrency, "reload after normal claim");
            game = restored;
            if (q.Id % 10 == 0 || q.Id is 5 or 13 or 33 or 51 or 59 or 95 or 201 || q.Id == through)
                Console.WriteLine($"Through {q.Id}  level {game.Level}  xp {game.Experience}  coins {game.Coins}  shells {game.BonusCurrency}  crops {planted}  " +
                    $"beds {CountBeds(1001)}/{CountBeds(2001)}/{CountBeds(1010)}  facilities {facilityClaims}  workshopXP {facilityXp}  " +
                    $"estateActions {interactions}  houseSows {bulkSows}  houseHarvests {bulkHarvests}  batchedBeds {bulkPlots}  " +
                    $"builds {built}  rounds {rounds}  fortunes {fortunes}  workDays {workSeconds / 86400d:F2}  date {now:yyyy-MM-dd}  {watch.Elapsed.TotalSeconds:F1}s");
        }
    }

    private static CatalogItem Item(int id) => ManorCatalog.Default.FindItem(id)!;
    private void Check(bool ok, string reason) { if (!ok) throw Failure(reason); }
    private InvalidOperationException Failure(string reason) => new($"Quest {game.ActiveQuestId} ({game.ActiveQuest?.Title}), " +
        $"level {game.Level}, coins {game.Coins}, shells {game.BonusCurrency}, {game.QuestProgress}/{game.QuestRequired}, " +
        $"residents {game.AvailableResidentCount}/{game.ResidentCount}, {game.Status}: {reason}");
    private void Advance(int seconds)
    {
        now = now.AddSeconds(seconds);
        game.Update(0, now);
    }
    private void Use(Tile t)
    {
        Check(game.Click(t, now), $"interact with {t}");
        game.Update(600, now);
        interactions++;
    }
    private void Finish(Tile t) => Advance(Item(game.GetStructureId(t)).BuildSeconds + 1);
    private int Choose(IReadOnlyList<int> ids) => ids.Select(ManorCatalog.Default.FindItem).OfType<CatalogItem>().Where(i => i.OfflineLevel <= game.Level)
        .OrderByDescending(i => game.GiftInventory.GetValueOrDefault(i.Id) > 0)
        .ThenBy(i => i.CostVipGold).ThenBy(i => i.CostGold).Select(i => i.Id).DefaultIfEmpty(ids[0]).First();

    private void Fortune(bool free = true)
    {
        Check((!free || game.IsDailyDivineFree(now)) && game.BeginDivine(now), "divination at the actual entry price");
        for (int reveal = 2; reveal <= FarmGame.DivineMaxRounds; reveal++)
        {
            Check(game.ContinueDivine(), "reveal next reward");
            if (!game.DivineBlocked) continue;
            Check(game.ChooseDivineConsolation(), "choose one of the earlier rewards after a miss");
            break;
        }
        Check(game.ClaimDivine(), "accept actual randomly drawn rewards");
        while (game.PendingDivineItem != 0)
            Check(game.BeginDivinePlacement() && game.AbandonDivinePlacement(), "decline the optional map gift");
        fortunes++;
    }
    private Tile Build(int id, bool finish = true, IEnumerable<Tile>? preferred = null, bool optional = false)
    {
        var item = Item(id);
        Earn(item.OfflineLevel, item.CostGold, item.CostVipGold);
        WaitForHands(item.Field("need_farmer_to_build"));
        if (id == FarmGame.ClearSnowfieldId) { Check(game.ClearSnowfield(), "clear marked snow"); return default; }
        int prerequisite = item.Field("req_id");
        if (prerequisite > 0 && game.OwnedCount(prerequisite) == 0) Build(prerequisite);
        Earn(item.OfflineLevel, item.CostGold, item.CostVipGold);
        Check(game.SelectConstruction(id), $"select structure {id}");
        Tile? front = null;
        if (FarmGame.IsCrossing(id))
        {
            if (game.SuggestedCrossing(id) is {} bridge && game.PlaceConstruction(bridge.Site, now, bridge.Flipped)) front = bridge.Site;
        }
        else if (id == FarmGame.MermaidId)
        {
            if (scene.Map.MermaidSite is {} sea && game.PlaceConstruction(sea, now, true)) front = sea;
        }
        else
        {
            foreach (var t in preferred ?? candidates)
            {
                if (game.IsWalkBlocked(t) || game.GetStructureId(t) != 0) continue;
                if (!KeepsAccess(t, id)) continue;
                if (game.PlaceConstruction(t, now)) { front = t; break; }
            }
        }
        if (!front.HasValue && optional) return default;
        Check(front.HasValue, $"place {id} {item.Name}");
        Tile site = front!.Value;
        game.Update(600, now);
        Check(game.GetStructureId(site) == id, $"finish walking to build {id} {item.Name} at {site}");
        lastSite = site; lastConstruction = id; built++;
        sites.Add(site);
        if (FarmGame.IsTimedProducer(item)) productionSites.Add(site);
        if (id is FarmGame.LandId or 2001 or FarmGame.NurseryId) paddocks.Add(site);
        if (finish && game.GetLand(site) == LandStage.Building) Finish(site);
        return site;
    }
    private Tile Bed(CatalogItem plant)
    {
        int id = Soil(plant);
        return paddocks.Where(t => game.GetStructureId(t) == id)
            .OrderBy(t => game.GetPlantId(t) == plant.Id ? 0 : game.GetPlantId(t) == 0 ? 1 : 2)
            .Select(t => (Tile?)t).FirstOrDefault() ?? Build(id);
    }
    private void Harvest(int id) => Sow(id, true);
    private void Sow(int id, bool collect)
    {
        var plant = Item(id);
        Tile bed = Bed(plant);
        if (game.GetPlantId(bed) != 0 && (game.GetPlantId(bed) != id || !collect || game.GetPlot(bed, now) == CropStage.Withered))
        {
            Advance(game.SecondsUntilMature(bed, now));
            Use(bed);
        }
        if (game.GetPlantId(bed) == 0)
        {
            Earn(plant.OfflineLevel, plant.CostGold, plant.CostVipGold);
            Check(game.SelectPlant(id), "select seed " + id);
            Use(bed); planted++;
            Check(game.GetPlantId(bed) == id, "sow " + id);
        }
        if (!collect) return;
        Advance(game.SecondsUntilMature(bed, now));
        Use(bed);
        Check(game.GetPlantId(bed) == 0, "gather " + id);
    }

    private void Upgrade(CatalogQuest q)
    {
        if (game.OwnedCount(FarmGame.EngineeringRoomId) == 0) Build(FarmGame.EngineeringRoomId);
        var candidates = sites.Where(t => q.Objects.Contains(game.GetStructureId(t)) && game.GetUpgradeLevel(t) < 2)
            .OrderByDescending(game.GetUpgradeLevel).ToArray();
        Tile t = candidates.Length > 0 ? candidates[0] : Build(Choose(q.Objects));
        int grade = game.GetUpgradeLevel(t);
        int price = Item(game.GetStructureId(t)).Field(grade == 0 ? "update_cost1" : "update_cost2");
        Earn(game.Level, grade == 0 ? price : 0, grade == 1 ? price : 0);
        Check(game.UpgradeStructure(t, now), "upgrade building");
    }

    private void PlaceBouquet(CatalogQuest q)
    {
        if (!game.HasFlowerStudio) Build(FarmGame.FlowerStudioId);
        var recipe = FarmGame.BouquetRecipes.First(r => q.Objects.Contains(r.Id));
        foreach (var m in recipe.Materials)
        {
            while (game.InventoryCount(m.Id) < m.Count)
            {
                if (m.Id is 3112 or 3113)
                {
                    int hour = m.Id == 3112 ? 12 : 20;
                    int wait = (hour * 3600 - (int)now.TimeOfDay.TotalSeconds + 86400) % 86400;
                    Advance(wait);
                }
                Harvest(m.Id == 3113 ? 3112 : m.Id);
            }
        }
        Check(game.ComposeBouquet(recipe.Id), "compose from grown flowers");
        Build(recipe.Id);
    }
    private void Candy(CatalogQuest q)
    {
        if (game.OwnedCount(FarmGame.CandyHouseId) == 0) Build(FarmGame.CandyHouseId);
        Check(game.EnterCandyHouse(), "meet the confectioner");
        if (!game.CandyGuideComplete) Check(game.MixCandy([1101, 1102]) == 1201, "tutorial penguin candy recipe");
        int id = q.Objects.FirstOrDefault(i => game.CandyCount(i) > 0);
        for (int attempt = 0; id == 0 && attempt < 200; attempt++)
        {
            int[] recipe = [1101, 1102];
            foreach (int fruit in recipe) while (game.InventoryCount(fruit) < 5) Harvest(fruit);
            Check(game.MixCandy(recipe) != 0, "compose with real fruit");
            id = q.Objects.FirstOrDefault(i => game.CandyCount(i) > 0);
        }
        Check(id != 0, "find required candy");
        Check(candidates.Any(tile => game.DropCandy(id, tile, now) || game.PlaceWaitingCandy(id, tile, now)),
            "put the candy on the ground for an available or returning resident");
    }

    private void Play(int gameId, int stage)
    {
        if (gameId == 7) { while (!game.CanBeginDivine(now)) ProduceCycle(0); Fortune(false); return; }
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int seed = 1000 + ++rounds;
            using var atlas = new MemoryImage(1, 1); // These rounds exercise simulation without drawing.
            if (gameId == 1)
            {
                using var data = File.OpenRead(Path.Combine(assets, "cutfruit/cutfruit.json"));
                var fruit = CutFruitGame.Load(data, atlas, seed, game.Level);
                for (int i = 1; i < stage; i++) fruit.ChooseRelative(1);
                Check(fruit.StageNumber == stage, $"select cut-fruit stage {stage}");
                fruit.Confirm();
                Check(fruit.HasPlayed && game.BeginCutFruit(), "start cut fruit");
                while (!fruit.IsResult)
                {
                    fruit.Update(.06);
                    fruit.Press(80, 410, 1024, 768);
                    for (int x = 100; x <= 940; x += 20) fruit.Move(x,410,1024,768);
                    fruit.Release(80, 430, 1024, 768);
                }
                Check(game.CompleteCutFruit(fruit.HitCount, fruit.RewardXp, fruit.RewardCoins, fruit.ClearedStage), "settle cut fruit");
            }
            else
            {
                string group = gameId switch { 2 => "bugs", 3 => "mining", 4 => "plow", _ => throw Failure("unknown game") };
                using var data = File.OpenRead(Path.Combine(assets, group, group + ".json"));
                ArcadeBoard board = gameId switch { 2 => BugGame.Load(data, atlas, seed, game.Level),
                    3 => MiningGame.Load(data, atlas, seed, game.Level), _ => PlowGame.Load(data, atlas, seed, game.Level) };
                board.ChooseRelative(stage - 1); board.Confirm();
                Check(board.HasPlayed && (gameId == 2 ? game.BeginBugs() : gameId == 3 ? game.BeginMining() : game.BeginPlow()), "start board");
                int step = 0;
                void Tap(int x, int y) { board.Press(x, y, 1024, 768); board.Release(x, y, 1024, 768); }
                while (!board.IsResult)
                {
                    if (gameId == 3)
                    {
                        int position = step++ / 14 % 12;
                        Tap(200 + (position % 4) * 120, 370 + (position / 4) * 96);
                        board.Update(.315);
                    }
                    else
                    {
                        for (int y = 115; y < 670 && !board.IsResult; y += 33)
                            for (int x = 76; x < 970 && !board.IsResult; x += 33) Tap(x, y);
                        board.Update(.2);
                    }
                }
                bool settled = gameId switch { 2 => game.CompleteBugs(board.HitCount, board.RewardXp, board.RewardCoins, board.ClearedStage),
                    3 => game.CompleteMining(board.HitCount, board.RewardXp, board.RewardCoins, board.ClearedStage),
                    _ => game.CompletePlow(board.HitCount, board.RewardXp, board.RewardCoins, board.ClearedStage) };
                Check(settled, "settle actual earned board score");
            }
            if (game.CanClaimQuest) return;
        }
        throw Failure("eight unsuccessful played rounds");
    }
}
