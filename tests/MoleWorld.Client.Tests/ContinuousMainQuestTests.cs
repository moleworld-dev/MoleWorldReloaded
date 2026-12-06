using MoleWorld.Client;
using MoleWorld.Simulation;

internal static class ContinuousMainQuestTests
{
    internal static void Run(string homePath, int lastQuest)
    {
        if (lastQuest is < 1 or > 386) throw new ArgumentOutOfRangeException(nameof(lastQuest));
        var home = ManorScene.Load(File.ReadAllBytes(homePath));
        var assets = Directory.GetParent(Path.GetDirectoryName(Path.GetFullPath(homePath))!)!.FullName;
        new RunEstate(home, assets).PlayThrough(lastQuest);
    }

    private sealed class RunEstate
    {
        private static readonly ManorCatalog Catalog = ManorCatalog.Default;
        private static readonly HashSet<int> RestartAfter = [3, 7, 12, 13, 22, 33, 48, 68, 100, 150, 200, 250, 300, 350, 375, 386];
        private static readonly CatalogItem[] ProfitCrops = Catalog.Items.Where(item =>
            item.IsPlant && item.Type == 3 && item.CostVipGold == 0 && item.RewardGold > item.CostGold).ToArray();
        private static readonly CatalogItem[] ExperienceCrops = ProfitCrops.OrderByDescending(item => item.RewardExperience)
            .ThenBy(item => item.BuildSeconds).ToArray();
        private static readonly CatalogItem[] MoneyCrops = ProfitCrops.OrderByDescending(item => item.RewardGold - item.CostGold)
            .ThenBy(item => item.BuildSeconds).ToArray();
        private readonly FarmMap map;
        private readonly string assets;
        private readonly Tile[] sites;
        private readonly Dictionary<int, List<Tile>> placed = [];
        private readonly HashSet<Tile> fieldAccess = [];
        private readonly Random candyMixer = new(386);
        private static readonly DateTimeOffset SeedTime = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        private DateTimeOffset now = SeedTime;
        private FarmGame game;
        private int reloads, harvests;

        internal RunEstate(ManorScene home, string assets)
        {
            map = home.Map;
            this.assets = assets;
            sites = (from y in Enumerable.Range(0, map.Height)
                     from x in Enumerable.Range(0, map.Width)
                     let tile = new Tile(x, y)
                     orderby Math.Abs(x - map.Spawn.X) + 2 * Math.Abs(y - map.Spawn.Y)
                     select tile).ToArray();
            game = FarmGame.CreateEstate(map, now, home.InitialObjects, startTutorial: true);
            foreach (var item in home.InitialObjects) Track(item.Id, item.Site);
        }

        internal void PlayThrough(int lastQuest)
        {
            Need(game.ActiveQuestId == 1 && game.Experience == 0 && game.Coins == 300 && game.BonusCurrency == 0,
                "the original new home started with the tutorial and starter wallet");
            for (int id = 1; id <= lastQuest; id++)
            {
                var quest = game.ActiveQuest ?? throw Blocked($"expected quest {id}, active record is missing");
                Need(quest.Id == id, $"expected consecutive quest {id}");
                if (id is 32 or 120 or 180) ExpandFarm(id switch { 32 => 7, 120 => 12, _ => 22 });
                Earn(quest.TakeLevel, 0);
                Need(game.AcceptQuest(now), quest.Action == "req_work" ? "dispatch requires available residents" : "normal task-book acceptance failed");
                if (!game.CanClaimQuest) Perform(quest);
                int beforeXp = game.Experience;
                int beforeShells = game.BonusCurrency;
                int beforeLevel = game.Level;
                Need(game.CanClaimQuest && game.ClaimQuest() && game.IsQuestCompleted(id) && game.ActiveQuestId == id + 1,
                    $"ordinary reward claim failed for {quest.Action}");
                int levelShells = Enumerable.Range(beforeLevel + 1, game.Level - beforeLevel).Sum(FarmGame.LevelShellReward);
                Need(game.Experience == beforeXp + quest.Experience && game.BonusCurrency == beforeShells + quest.BonusCurrency + levelShells,
                    $"quest {id} did not settle the catalog XP and shells exactly once");
                if (RestartAfter.Contains(id) || id == lastQuest) Restart();
                Console.WriteLine($"PASS #{id:D3} {quest.Action}, level {game.Level}, XP {game.Experience}, coins {game.Coins}, shells {game.BonusCurrency}");
            }
            if (lastQuest == 386)
                Need(game.ActiveQuest == null && !game.CanAcceptQuest && !game.ClaimQuest(), "the completed chain must end after quest 386");
            Console.WriteLine($"Continuous original home, quests 1–{lastQuest}, {reloads} save/reloads, {harvests} ripe harvests, " +
                $"{(now - SeedTime).Days} simulated days. Next quest {game.ActiveQuestId}.");
        }

        private void Perform(CatalogQuest quest)
        {
            int target = quest.Objects.FirstOrDefault();
            switch (quest.Action)
            {
                case "req_building":
                case "req_own":
                    for (int attempts = 0; !game.CanClaimQuest && attempts < quest.Quantity + 2; attempts++)
                    {
                        if (quest.Action == "req_own" && FinishPendingConstruction(quest.Objects)) continue;
                        if (target == FarmGame.ClearSnowfieldId)
                        {
                            Earn(game.Level, Item(target).CostGold);
                            Need(game.ClearSnowfield(), "the normal snowfield purchase failed");
                            break;
                        }
                        if (FarmGame.IsBouquet(target))
                        {
                            PlaceBouquet(Item(target));
                            continue;
                        }
                        if (target is >= 1201 and <= 1208)
                        {
                            PlaceCandy(quest.Objects);
                            continue;
                        }
                        var item = quest.Objects.Select(Catalog.FindItem).OfType<CatalogItem>()
                            .Where(item => item.IsStructure && (game.CanSelectConstruction(item.Id) ||
                                FarmGame.IsManorPet(item) && item.ShopType is 1 or 2))
                            .OrderBy(item => item.CostVipGold).ThenBy(item => item.CostGold).FirstOrDefault();
                        if (item == null) throw Blocked($"no buildable target for {quest.Action} [{string.Join(",", quest.Objects)}]");
                        // The tutorial's fifth quest expects the new house to finish after acceptance.
                        Build(item, finish: quest.Id != 4);
                    }
                    break;
                case "req_plant":
                    var cropToPlant = Item(target);
                    EnsureCrop(cropToPlant);
                    for (int attempts = 0; !game.CanClaimQuest && attempts < quest.Quantity * 2; attempts++)
                        if (!TryPlant(cropToPlant)) Grow(cropToPlant, 1);
                    break;
                case "req_harvest":
                    EnsureCrop(Item(target));
                    for (int attempts = 0; !game.CanClaimQuest && attempts < quest.Quantity; attempts++)
                        Grow(Item(target), quest.Quantity - game.QuestProgress);
                    break;
                case "req_work":
                    Need(game.IsWorking, "dispatch should have started at acceptance");
                    if (RestartAfter.Contains(quest.Id)) Restart();
                    Tick(TimeSpan.FromSeconds(game.WorkRemaining(now)));
                    Need(!game.IsWorking, "dispatched residents should return before settlement");
                    break;
                case "req_update":
                    Upgrade(Item(target), quest.Quantity);
                    break;
                case "lele_gift":
                    Need(game.ClaimTutorialLeleGift(now), "Lele quest gift not available");
                    break;
                case "friend_ranking":
                    Need(game.OpenTutorialFriendRanking() && game.ReturnFromTutorialFriendRanking(),
                        "opening the friend ranking and returning did not complete the visit");
                    break;
                case "edit_mode":
                    Need(game.EnterEditMode(), "editor entry did not complete the task");
                    break;
                case "silt_visit":
                    Need(game.VisitNpcManor(), "the documented Silt visit did not register");
                    break;
                case "island_visit":
                    Need(game.VisitGoldenIsland(), "the Golden Island landing did not register");
                    break;
                case "req_game":
                    if (game.FindArcadeRoom(target) is {} room && game.ArcadeCooldownRemaining(room, now) is > 0 and var cooldown)
                        Tick(TimeSpan.FromSeconds(cooldown));
                    if (target == 7 && !game.IsDailyDivineFree(now)) Tick(TimeSpan.FromDays(1));
                    Need(ContinuousQuestArcade.TryComplete(game, quest, now, assets), $"played game {target} stage {quest.Quantity} did not settle");
                    break;
                default:
                    throw Blocked($"continuous runner has no player action for {quest.Action} [{string.Join(",", quest.Objects)}] / {quest.Quantity}");
            }
        }

        private void Earn(int level, int coins)
        {
            int rounds = 0;
            while (game.Level < level || game.Coins < coins)
            {
                Need(++rounds <= 100_000, $"crop funding could not reach level {level} and {coins} coins in 100,000 batches");
                bool needLevel = game.Level < level;
                var crop = (needLevel ? ExperienceCrops : MoneyCrops).First(item =>
                    item.CostGold <= game.Coins && game.CanSelectPlant(item.Id));
                int before = needLevel ? game.Experience : game.Coins;
                Grow(crop, game.ResidentCount);
                Need((needLevel ? game.Experience : game.Coins) > before, $"funding stalled on crop {crop.Id}");
            }
        }

        private void ExpandFarm(int target)
        {
            while (game.ResidentCount < target && game.BonusCurrency >= 35 && game.CanRecruitResident)
                Need(game.RecruitResident(), "normal resident recruitment failed");
            while (placed[FarmGame.LandId].Count < Math.Min(target, game.ResidentCount))
                Build(Item(FarmGame.LandId));
        }

        private static CatalogItem Item(int id) =>
            Catalog.FindItem(id) ?? throw new InvalidDataException($"Missing source catalog item {id}.");

        private Tile[] BedsFor(CatalogItem crop)
        {
            int bedId = crop.Type switch { 26 => 2001, 30 => FarmGame.NurseryId, _ => FarmGame.LandId };
            return placed.GetValueOrDefault(bedId)?.Where(site => game.GetStructureId(site) == bedId &&
                game.GetLand(site) == LandStage.Ready).ToArray() ?? [];
        }

        private void EnsureCrop(CatalogItem crop)
        {
            Earn(crop.OfflineLevel, crop.CostGold);
            int bedId = crop.Type switch { 26 => 2001, 30 => FarmGame.NurseryId, _ => FarmGame.LandId };
            if (bedId == FarmGame.NurseryId && game.OwnedCount(FarmGame.CandyHouseId) == 0)
                Build(Item(FarmGame.CandyHouseId));
            if (BedsFor(crop).Length == 0) Build(Item(bedId));
        }

        private void PlaceCandy(IReadOnlyList<int> targets)
        {
            if (game.OwnedCount(FarmGame.CandyHouseId) == 0) Build(Item(FarmGame.CandyHouseId));
            Need(game.EnterCandyHouse(), "the completed candy house could not open");
            int candy = targets.FirstOrDefault(id => game.CandyCount(id) > 0);
            int[] fruit = [1101, 1102];
            for (int attempt = 0; candy == 0 && attempt < 40; attempt++)
            {
                foreach (int id in fruit) HarvestIngredient(Item(id), 5);
                int made = game.MixCandy(fruit, candyMixer);
                Need(made != 0, "the native banana and pineapple mixture did not produce a candy");
                if (targets.Contains(made)) candy = made;
            }
            Need(candy != 0, $"could not make catalog candy [{string.Join(",", targets)}]");
            foreach (var site in sites.Where(site => !fieldAccess.Contains(site) && game.CanPlaceCandy(candy, site)))
            {
                var from = Adjacent(site).Where(tile => !game.IsWalkBlocked(tile)).Select(tile => (Tile?)tile).FirstOrDefault();
                if (from is not {} workerLocation) continue;
                Need(game.PlaceWaitingCandy(candy, site, now), $"the editor could not place candy {candy} at {site}");
                Need(game.AssignWaitingCandy(site, workerLocation, now), $"no resident could approach candy {candy} at {site}");
                Tick(DateTimeOffset.FromUnixTimeMilliseconds(game.CandyDrops[site].EatsAt) - now);
                return;
            }
            throw Blocked($"no accessible placement for earned candy {candy}");
        }

        private void PlaceBouquet(CatalogItem bouquet)
        {
            if (!game.HasFlowerStudio) Build(Item(FarmGame.FlowerStudioId));
            if (game.GiftInventory.GetValueOrDefault(bouquet.Id) == 0)
            {
                var recipe = FarmGame.BouquetRecipes.Single(recipe => recipe.Id == bouquet.Id);
                foreach (var material in recipe.Materials)
                    HarvestIngredient(Item(material.Id), material.Count);
                Need(game.ComposeBouquet(bouquet.Id), $"could not compose earned flowers into {bouquet.Id}");
            }
            Build(bouquet);
        }

        private void HarvestIngredient(CatalogItem crop, int amount)
        {
            EnsureCrop(crop);
            while (game.InventoryCount(crop.Id) < amount)
            {
                int before = game.InventoryCount(crop.Id);
                Grow(crop, amount - before);
                Need(game.InventoryCount(crop.Id) > before, $"harvest did not supply ingredient {crop.Id}");
            }
        }

        private bool TryPlant(CatalogItem crop)
        {
            return BedsFor(crop).Any(site => game.GetPlantId(site) == 0 && game.SowField(site, crop.Id, now));
        }

        private void Grow(CatalogItem crop, int count)
        {
            var beds = BedsFor(crop);
            foreach (var site in beds)
            {
                CropStage stage = game.GetPlot(site, now);
                if (stage != CropStage.Withered && (stage != CropStage.Mature || game.GetPlantId(site) == crop.Id)) continue;
                Need(game.FinishField(site, now), $"clear previous crop at {site}");
                if (stage == CropStage.Mature) harvests++;
            }
            foreach (var site in beds)
            {
                if (game.GetPlantId(site) != crop.Id || game.GetPlot(site, now) != CropStage.Mature) continue;
                Need(game.FinishField(site, now), $"harvest ready crop {crop.Id} at {site}");
                harvests++;
                return;
            }
            var planted = beds.Where(site => game.GetPlantId(site) == crop.Id).ToList();
            foreach (var site in beds)
            {
                if (planted.Count >= count || game.AvailableResidentCount == 0) break;
                if (game.GetPlantId(site) != 0 || !game.SowField(site, crop.Id, now)) continue;
                planted.Add(site);
            }
            Need(planted.Count > 0, $"could not sow crop {crop.Id} on any of {beds.Length} matching beds");
            var deadlines = planted.Select(site => game.FieldWorkers.GetValueOrDefault(site)?.EndsAt ?? 0).ToArray();
            Need(deadlines.All(deadline => deadline != long.MaxValue), $"crop {crop.Id} has no reachable field worker");
            long readyAt = deadlines.Max();
            if (readyAt > now.ToUnixTimeMilliseconds()) Tick(DateTimeOffset.FromUnixTimeMilliseconds(readyAt) - now);
            foreach (var site in planted)
            {
                Need(game.GetPlot(site, now) == CropStage.Mature && game.FinishField(site, now),
                    $"crop {crop.Id} did not reach ripe harvest at {site}");
                harvests++;
            }
        }

        private void Build(CatalogItem item, bool finish = true)
        {
            if (game.GiftInventory.GetValueOrDefault(item.Id) == 0) Earn(item.OfflineLevel, item.CostGold);
            if (FarmGame.IsManorPet(item))
            {
                Need(game.BuyPet(item.Id), $"normal pet purchase for {item.Id} failed");
                return;
            }
            if (FarmGame.IsSeedBed(item.Id) && game.OwnedCount(FarmGame.LandId) + game.OwnedCount(2001) +
                game.OwnedCount(FarmGame.NurseryId) >= game.ResidentCount)
                Need(game.RecruitResident(), $"no eligible resident to work another seed bed {item.Id}");
            Need(game.SelectConstruction(item.Id), $"construction {item.Id} was locked");
            if (item.Id == FarmGame.FirstBridgeId)
            {
                Need(game.PlaceFirstBridge(now), "normal bridge placement at its original foundation failed");
                var front = map.BridgeSites.Single(bridge => bridge.Id == item.Id).Front;
                Track(item.Id, front);
                FinishBuilding(front, item);
                return;
            }
            foreach (var site in sites)
                if (game.CanPreviewPlacement(null, site, item.Id, false, false) &&
                    !map.Footprint(site, item).Any(fieldAccess.Contains) &&
                    (!FarmGame.IsSeedBed(item.Id) || FieldEdges(site, item).Any()) &&
                    game.PlaceConstruction(site, now))
                {
                    if (finish) FinishBuilding(site, item);
                    Track(item.Id, site);
                    return;
                }
            throw Blocked($"no legal affordable footprint for {item.Id}");
        }

        private bool FinishPendingConstruction(IReadOnlyList<int> objects)
        {
            foreach (int id in objects)
                foreach (var site in placed.GetValueOrDefault(id) ?? [])
                    if (game.GetLand(site) == LandStage.Building)
                    {
                        FinishBuilding(site, Item(id));
                        return true;
                    }
            return false;
        }

        private void FinishBuilding(Tile site, CatalogItem item)
        {
            Tick(TimeSpan.FromSeconds(2));
            if (game.ResidenceWorkers.TryGetValue(site, out var worker) && worker.EndsAt > now.ToUnixTimeMilliseconds())
                Tick(DateTimeOffset.FromUnixTimeMilliseconds(worker.EndsAt) - now);
            if (game.GetLand(site) != LandStage.Ready)
                Tick(TimeSpan.FromSeconds(item.BuildSeconds + 2));
            Need(game.GetLand(site) == LandStage.Ready && game.GetStructureId(site) == item.Id, $"dated build {item.Id} failed to finish at {site}");
        }

        private void Upgrade(CatalogItem item, int quantity)
        {
            for (int attempt = 0; !game.CanClaimQuest && attempt < quantity; attempt++)
            {
                var houses = placed.GetValueOrDefault(item.Id) ?? [];
                var choice = houses.Select(site => (Site: site, Offer: game.GetBuildingUpgradeOffer(site)))
                    .Where(target => target.Offer.Lock is BuildingUpgradeLock.None or BuildingUpgradeLock.Coins)
                    .OrderBy(target => target.Offer.Grade).ToArray();
                if (choice.Length == 0) throw Blocked($"no eligible upgrade for {item.Id}");
                var (site, offer) = choice[0];
                if (!offer.UsesShells) Earn(game.Level, offer.Price);
                Need(game.UpgradeStructure(site, now), $"normal upgrade for {item.Id} failed");
            }
        }

        private void Tick(TimeSpan duration)
        {
            now += duration;
            game.Update(0, now);
        }

        private void Track(int id, Tile site)
        {
            if (!placed.TryGetValue(id, out var list)) placed.Add(id, list = []);
            list.Add(site);
            if (FarmGame.IsSeedBed(id))
                foreach (var edge in FieldEdges(site, Item(id)).Take(2))
                    fieldAccess.Add(edge);
        }

        private IEnumerable<Tile> FieldEdges(Tile site, CatalogItem bed)
        {
            var cells = map.Footprint(site, bed).ToHashSet();
            foreach (var cell in cells)
                foreach (var edge in Adjacent(cell))
                    if (!cells.Contains(edge) && !game.IsWalkBlocked(edge)) yield return edge;
        }

        private static IEnumerable<Tile> Adjacent(Tile site)
        {
            yield return FarmMap.Neighbor(site, -1, -1);
            yield return FarmMap.Neighbor(site, -1, 1);
            yield return FarmMap.Neighbor(site, 1, -1);
            yield return FarmMap.Neighbor(site, 1, 1);
        }

        private void Restart()
        {
            var receipt = (game.ActiveQuestId, game.QuestProgress, game.IsWorking, game.Experience, game.Coins, game.BonusCurrency);
            Need(FarmGame.TryLoad(map, game.Save(), now, out var reopened), "serialized estate failed to reload");
            game = reopened;
            Need(receipt == (game.ActiveQuestId, game.QuestProgress, game.IsWorking, game.Experience, game.Coins, game.BonusCurrency),
                "estate reload changed the current quest, earned progress or wallet");
            reloads++;
        }

        private void Need(bool passed, string message)
        {
            if (!passed) throw Blocked(message);
        }

        private InvalidOperationException Blocked(string message) =>
            new($"Continuous main quest blocked at #{game.ActiveQuestId}, level {game.Level}, " +
                $"XP {game.Experience}, coins {game.Coins}, shells {game.BonusCurrency}: {message}. Last action: {game.Status}");
    }
}
