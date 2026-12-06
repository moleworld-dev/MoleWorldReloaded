using MoleWorld.Simulation;

internal sealed partial class ManorJourney
{
    private readonly List<Tile> productionSites = [];
    private long workSeconds, facilityXp;
    private int facilityClaims;
    private int plannedForLevel;
    private int incomeCycles, interactions;
    private int bulkSows, bulkHarvests, bulkPlots;
    private static int Soil(CatalogItem plant) => plant.Type == 30 ? FarmGame.NurseryId :
        plant.Field("plant_cond") == 2 ? 2001 : FarmGame.LandId;
    private int CountBeds(int id) => paddocks.Count(t => game.GetStructureId(t) == id);
    private bool KeepsAccess(Tile front, int id)
    {
        if (Item(id).Type == 4) return true;
        var occupied = game.CrossingTiles(front, id, false).ToHashSet();
        if (occupied.Contains(scene.Map.Spawn) || occupied.Any(game.IsWalkBlocked)) return false;
        var queue = new Queue<Tile>();
        var floor = new HashSet<Tile> { scene.Map.Spawn };
        queue.Enqueue(scene.Map.Spawn);
        Tile[] directions = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
        while (queue.TryDequeue(out var p))
            foreach (var d in directions)
            {
                Tile t = FarmMap.Neighbor(p, d.X, d.Y);
                if (!occupied.Contains(t) && !game.IsWalkBlocked(t) && floor.Add(t)) queue.Enqueue(t);
            }
        return floor.Contains(scene.Map.Spawn) && paddocks.Concat(productionSites).All(site =>
            game.CrossingTiles(site, game.GetStructureId(site), false).Any(cell =>
                directions.Any(d => floor.Contains(FarmMap.Neighbor(cell, d.X, d.Y)))));
    }

    private void Earn(int level, int coins, int shells)
    {
        int cycles = 0;
        while (game.Level < level || game.Coins < coins || game.BonusCurrency < shells)
        {
            if (++cycles > 12000) throw Failure("economic target exceeded 12000 farming cycles");
            if (game.ActiveQuestId > 13 && plannedForLevel < game.Level)
            {
                plannedForLevel = game.Level;
                ExpandFarm();
            }
            ProduceCycle(coins);
        }
    }

    private void ExpandFarm()
    {
        (int fields, int flowers, int trees) = game.Level switch
        {
            < 13 => (5, 0, 0),
            < 23 => (8, 5, 0),
            < 32 => (10, 14, 4),
            < 40 => (12, 28, 6),
            _ => (16, 48, 8)
        };
        if (game.Level >= 24 && !game.SouthExpanded && game.BonusCurrency >= Item(FarmGame.ExpandSouthId).CostVipGold + 10)
            Check(game.ExpandSouth(), "unlock additional farmland at the original shell price");
        foreach (var (id, target) in new[] { (1001, fields), (2001, flowers), (1010, trees) })
        {
            int required = Item(id).Field("req_id");
            if (required > 0 && game.OwnedCount(required) == 0)
            {
                if (!game.CanSelectConstruction(required) || game.Coins < Item(required).CostGold + 2500) continue;
                Build(required);
            }
            while (CountBeds(id) < target && game.CanSelectConstruction(id) && game.Coins > Item(id).CostGold + 500)
            {
                // Each plot needs its own resident. Housing is bought from the original shop.
                if (paddocks.Count >= game.ResidentCount)
                {
                    if (game.BonusCurrency >= 12 && game.CanRecruitResident)
                        Check(game.RecruitResident(), "hire a farm worker");
                    else if (game.CanSelectConstruction(5001)) Build(5001);
                    else break;
                }
                if (Build(id, optional: true) == default) break;
            }
        }
        // Six-hour and eight-hour facilities are collected alongside crops. Keep
        // money for seeds, mandatory construction, and the original order prices.
        if (game.Level >= 18) SupplyFacility(FarmGame.MineId, 8003);
        if (game.Level >= 25) SupplyFacility(FarmGame.LumberMillId, 7003);
        if (game.Level >= 28) SupplyFacility(FarmGame.RanchId, 10006);
    }

    private void WaitForHands(int needed)
    {
        while (game.AvailableResidentCount < needed && paddocks
            .Where(t => game.GetPlot(t, now) is CropStage.Planted or CropStage.Watered)
            .Select(t => game.SecondsUntilMature(t, now)).Where(s => s > 0).DefaultIfEmpty().Min() is > 0 and var wait)
            Advance(wait);
    }

    private void Invest()
    {
        if (game.Level < 20 || game.AvailableResidentCount == 0) return;
        if (game.Level >= 25 && !game.SouthExpanded && game.BonusCurrency >= 65)
            Check(game.ExpandSouth(), "extend the working estate");
        foreach (int house in new[] { FarmGame.FlowerHouseId, FarmGame.FieldHouseId, FarmGame.FruitHouseId })
            if (game.OwnedCount(house) == 0 && game.CanSelectConstruction(house) && game.BonusCurrency >= Item(house).CostVipGold + 4)
                Build(house, optional: true);
        if (game.OwnedCount(14513) < 16 && game.BonusCurrency >= 75 && game.CanSelectConstruction(14513))
            Build(14513, optional: true);
        if (game.Level >= 27 && game.OwnedCount(14216) < 16 && game.Coins >= 35_000 && game.CanSelectConstruction(14216))
            Build(14216, optional: true);
        if (game.Level >= 36 && game.OwnedCount(16203) < 24 && game.Coins >= 75_000 && game.CanSelectConstruction(16203))
            Build(16203, optional: true);
    }

    private void SupplyFacility(int facility, int contributor)
    {
        Tile site = productionSites.FirstOrDefault(t => game.GetStructureId(t) == facility);
        if (site == default || game.GetProduction(site, now) is not {} status || status.Contributors.Count >= 18 ||
            !game.CanSelectConstruction(contributor) || game.Coins < Item(contributor).CostGold + 5000) return;
        var area = game.GetProductionArea(site).ToHashSet();
        var positions = area.Where(t => game.CrossingTiles(t, contributor, false).All(area.Contains))
            .OrderByDescending(t => Math.Abs(t.X - site.X)).ThenBy(t => t.Y).ToArray();
        Build(contributor, preferred: positions, optional: true);
    }

    private void CollectFacilities()
    {
        foreach (var site in productionSites)
        {
            if (!game.IsProductionReady(site, now)) continue;
            int xp = game.Experience;
            Use(site);
            Check(!game.IsProductionReady(site, now), "collect the ready facility");
            facilityXp += game.Experience - xp;
            facilityClaims++;
        }
    }

    private int[] FieldSeeds(int targetCoins) => game.Coins <= targetCoins + 6000 ?
        [3026, 3033, 3005, 3004, 3003, 3001] : [3025, 3033, 3018, 3013, 3005, 3004, 3003, 3001];

    private void ProduceCycle(int requiredCoins)
    {
        CollectFacilities();
        if (++incomeCycles % 14 == 0) Invest();
        int next = 0, sown = 0, index = 0;
        var batch = new Dictionary<int, int>();
        if (game.OwnedCount(FarmGame.FieldHouseId) > 0) batch.Add(1001, FarmGame.FieldHouseId);
        if (game.OwnedCount(FarmGame.FlowerHouseId) > 0) batch.Add(2001, FarmGame.FlowerHouseId);
        if (game.OwnedCount(FarmGame.FruitHouseId) > 0) batch.Add(1010, FarmGame.FruitHouseId);
        foreach (int house in batch.Values) GatherBatch(house);
        foreach (var bed in paddocks.ToArray())
        {
            if (game.GetLand(bed) != LandStage.Ready) continue;
            if (batch.ContainsKey(game.GetStructureId(bed)))
            {
                if (game.GetPlot(bed, now) == CropStage.Withered) Use(bed);
                next = Math.Max(next, game.SecondsUntilMature(bed, now));
                continue;
            }
            if (game.GetPlantId(bed) != 0)
            {
                var state = game.GetPlot(bed, now);
                if (state is CropStage.Mature or CropStage.Withered) Use(bed);
                else { next = Math.Max(next, game.SecondsUntilMature(bed, now)); continue; }
            }
            if (game.AvailableResidentCount < (paddocks.Count > 8 ? 2 : 1)) continue;
            int soil = game.GetStructureId(bed), id;
            if (soil == 1001)
            {
                // A fully matured crop always pays its property-table output.
                id = FieldSeeds(requiredCoins).First(i => game.CanSelectPlant(i) && Item(i).CostGold <= game.Coins);
            }
            else if (soil == 2001)
            {
                bool moon = game.BonusCurrency > 80 && now.Hour is < 7 or >= 19;
                id = moon && index++ < 2 && game.CanSelectPlant(3112) ? 3112 :
                    new[] { 3111, 3103, 3107, 3114, 3102, 3106 }.FirstOrDefault(i => game.CanSelectPlant(i) && game.Coins >= Item(i).CostGold + 300);
            }
            else id = game.Coins < requiredCoins + 4000 ? 1103 : 1101;
            if (id == 0 || !game.CanSelectPlant(id) || Item(id).CostGold > game.Coins) continue;
            Check(game.SelectPlant(id), "select production crop");
            Use(bed);
            Check(game.GetPlantId(bed) == id, "parallel farming " + id);
            next = Math.Max(next, Item(id).BuildSeconds);
            planted++; sown++;
        }
        foreach (int house in batch.Values)
        {
            int[] choices = house switch
            {
                FarmGame.FieldHouseId => FieldSeeds(requiredCoins),
                FarmGame.FruitHouseId => game.Coins < requiredCoins + 4000 ? [1103, 1101] : [1101, 1103],
                _ => [3111, 3103, 3107, 3114, 3102, 3106]
            };
            int seed = choices.FirstOrDefault(i => game.CanSelectPlant(i) && game.Coins >= Item(i).CostGold);
            if (seed == 0) continue;
            int n = SowBatch(house, seed);
            if (n > 0) { sown += n; next = Math.Max(next, Item(seed).BuildSeconds); }
        }
        Check(next > 0 && (sown > 0 || paddocks.Any(t => game.GetPlantId(t) != 0)), "no growing crops");
        // Attend at most every six hours during a normal production day.
        // Longer-growing beds keep their own clocks across the two daily planting rounds.
        int cycle = Math.Min(next, 43200), half = Math.Min(cycle, 21600);
        Advance(half);
        CollectFacilities();
        Advance(cycle - half);
        foreach (int house in batch.Values) GatherBatch(house);
        foreach (var t in paddocks)
            if (game.GetPlot(t, now) is CropStage.Mature or CropStage.Withered) Use(t);
        CollectFacilities();
        // Free draws follow legitimate crop/work time. No calendar-only advance.
        if (game.ActiveQuestId > 51 && game.IsDailyDivineFree(now)) Fortune();
    }

    private int SowBatch(int house, int seed)
    {
        int count = game.PlantAll(house, seed, now);
        if (count > 0) { planted += count; bulkPlots += count; bulkSows++; interactions++; }
        return count;
    }

    private void GatherBatch(int house)
    {
        int count = game.HarvestAll(house, now);
        if (count > 0) { bulkPlots += count; bulkHarvests++; interactions++; }
    }

    private void QuestCrops(int id, int remaining, bool collect)
    {
        if (game.ActiveQuestId < 14) { Sow(id, collect); return; }
        var plant = Item(id);
        Tile initial = Bed(plant);
        var beds = paddocks.Where(t => game.GetStructureId(t) == Soil(plant)).OrderByDescending(t => game.GetPlantId(t) == id).Take(remaining).ToArray();
        Check(beds.Length > 0 && paddocks.Contains(initial), "required garden is open");
        Earn(plant.OfflineLevel, plant.CostGold * beds.Length, plant.CostVipGold * beds.Length);
        int house = Soil(plant) switch { 2001 => FarmGame.FlowerHouseId, 1010 => FarmGame.FruitHouseId, _ => FarmGame.FieldHouseId };
        if (game.OwnedCount(house) > 0 && remaining >= 6)
        {
            int wait = paddocks.Where(t => game.GetStructureId(t) == Soil(plant)).Max(t => game.SecondsUntilMature(t, now));
            Advance(wait);
            GatherBatch(house);
            if (game.CanClaimQuest) return;
            foreach (var t in beds) if (game.GetPlot(t, now) == CropStage.Withered) Use(t);
            WaitForHands(1);
            if (SowBatch(house, id) > 0)
            {
                if (collect) { Advance(plant.BuildSeconds); GatherBatch(house); }
                return;
            }
        }
        int max = 0;
        foreach (Tile t in beds)
        {
            if (game.GetPlantId(t) != 0 && (!collect || game.GetPlantId(t) != id || game.GetPlot(t, now) == CropStage.Withered))
            {
                Advance(game.SecondsUntilMature(t, now));
                Use(t);
            }
            if (game.GetPlantId(t) == 0)
            {
                WaitForHands(1);
                Check(game.SelectPlant(id), "select requested crop " + id);
                Use(t);
                Check(game.GetPlantId(t) == id, "sow requested crop " + id);
                planted++;
            }
            max = Math.Max(max, game.SecondsUntilMature(t, now));
        }
        if (!collect) return;
        Advance(max);
        foreach (Tile t in beds) Use(t);
    }
}
