using MoleWorld.Client.Regions;

internal static class GoldenIslandQuestTests
{
    internal static void Run(IslandMap map)
    {
        long now = 1_800_000_000;
        var game = new GoldenIslandGame(map, null, 200_000_000, () => now);
        game.State.Staff = 6;
        game.State.Coins = 10_000_000;
        game.State.Potatoes = 5000;
        game.State.HouseLevel = 6;
        foreach (var medal in game.Achievements) game.State.MedalDates[medal.Id] = now;
        var sites = map.Walkable.Select(IslandTile.Read).ToArray();
        new Random(123).Shuffle(sites);
        int id = 1;
        void Check(bool ok, string condition)
        {
            if (!ok) throw new InvalidOperationException($"Island quest {id}, {condition}. {game.Status}");
        }
        void Reload() => game = new GoldenIslandGame(map, game.ExportSave(), clock: () => now);
        void Advance(long deadline)
        {
            Check(deadline >= now, "job started");
            now = deadline;
            game.AdvanceTimers(now);
        }
        void Place(int item, bool completedCounts = false)
        {
            bool shop = item is >= 30101 and <= 30105;
            if (shop) game.ToggleBlueprint(game.Blueprint(item));
            else game.ChooseDecor(game.Decor(item), fromStore: true);
            Check(game.PendingPlacementId == item, $"select {item}");
            var spot = game.PendingDecor?.Kind == 36 ? game.NearestWaterSite(game.Decor(item)) :
                sites.Where(t => game.CanPlacePending(t, false)).Select(t => (IslandTile?)t).FirstOrDefault();
            Check(spot.HasValue && game.ConfirmPlacement(spot.Value, false), $"place {item}");
            long deadline = shop ? game.State.Shops[^1].ConstructionReady :
                item == 32020 ? 0 : game.State.Decor[^1].ConstructionReady;
            if (deadline == 0) return;
            if (completedCounts) Check(game.ReadyBranQuest == 0, "construction alone cannot count as ownership");
            else if (game.CurrentQuest?.Count == 1) Check(game.ReadyBranQuest == id, "construction counts at its start");
            Advance(deadline);
        }
        void Harvest(int item, int count)
        {
            var product = map.Economy.Products.Single(p => p.Id == item);
            var stall = game.State.Shops.First(s => s.Id == product.Shop);
            while (stall.Level < product.Level)
            {
                game.UpgradeShop(stall, now);
                Advance(stall.UpgradeReady);
            }
            game.SelectProduct(stall, item);
            for (int n = 0; n < count; n++)
            {
                if (stall.SaleReady == 0)
                {
                    game.Trade(stall, now);
                    Advance(stall.SaleReady);
                }
                Check(game.ReadyBranQuest == 0 && game.BranRemaining == count - n, "sale still needs collection");
                Check(game.Trade(stall, now) != null, $"collect sale {n + 1}/{count}");
            }
        }

        for (; id <= 91; id++)
        {
            Check(game.BranQuestId == id && !game.BranAccepted && !game.ClaimBranQuest(id), "new offer");
            if (id == 2) Place(32020);
            if (id == 10) Place(32017);
            Check(game.AcceptBranQuest(id, now) && !game.AcceptBranQuest(id, now), "accept exactly once");
            var quest = game.CurrentQuest;
            switch (id)
            {
                case 1: Check(game.CollectHouse(now), "collect house"); break;
                case 2:
                    for (int n = 0; n < map.Rules.CactusQuestCount; n++)
                    {
                        Check(game.BranRemaining == map.Rules.CactusQuestCount - n, "count new cacti only");
                        Place(32020);
                        if (n == 1) Reload();
                    }
                    break;
                case 3: game.Hire(now); break;
                case 4: Check(game.SpeedHire(now), "speed recruitment"); break;
                case 5:
                    var starter = game.State.Shops.Single(s => s.Starter);
                    game.Trade(starter, now);
                    Check(game.SpeedSale(starter, now) && starter.CanCollect(now), "speed a sale");
                    break;
                case 27: case 76: case 77:
                    int expansion = quest!.Targets[0] - 31000;
                    while (game.State.Expansion < expansion)
                    {
                        int current = game.State.Expansion;
                        game.Expand();
                        Check(game.State.Expansion > current, "expand");
                    }
                    break;
                case 79:
                    Check(game.Repair(now), "start ship repairs");
                    Advance(game.State.RepairReady);
                    break;
                default:
                    switch (quest!.Kind)
                    {
                        case "own": case "building":
                            for (int n = 0; n < quest.Count; ++n)
                            {
                                Check(game.BranRemaining == quest.Count - n, "count new placements only");
                                Place(quest.Targets[n % quest.Targets.Length], quest.Kind == "own");
                            }
                            break;
                        case "harvest": Harvest(quest.Targets[0], quest.Count); break;
                        case "work":
                            Check(game.State.DispatchStaff == quest.Targets[0] &&
                                game.State.DispatchReady == now + quest.Count, "dispatch crew");
                            Advance(game.State.DispatchReady);
                            break;
                        default: throw new InvalidOperationException($"Unknown quest type {quest.Kind}");
                    }
                    break;
            }
            Check(game.ReadyBranQuest == id && game.BranQuestId == id, "await confirmation");
            var before = (game.State.Experience, game.State.Potatoes, game.State.Popularity);
            Reload();
            Check(game.ReadyBranQuest == id && !game.ClaimBranQuest(id + 1) && game.ClaimBranQuest(id) &&
                !game.ClaimBranQuest(id) && game.BranQuestId == id + 1, "claim once after reload");
            int xp = id == 1 ? map.Rules.FirstQuestXp : id == 2 ? map.Rules.CactusQuestXp : quest!.Xp;
            int shells = id == 2 ? map.Rules.CactusQuestPotato : quest?.Potatoes ?? 0;
            int popularity = id == 2 ? map.Rules.CactusQuestValue : quest?.Popularity ?? 0;
            if (shells >= 31005) Check(game.State.Fragments.Count(i => i == shells) == 1, "fragment reward");
            Check(game.State.Experience == before.Experience + xp && game.State.Popularity == before.Popularity + popularity &&
                game.State.Potatoes == before.Potatoes + (shells >= 31005 ? 0 : shells), "exact payout");
        }
        Reload();
        Check(game.CurrentQuest == null && !game.AcceptBranQuest(92, now) && !game.ClaimBranQuest(91), "complete");
        Console.WriteLine("Golden Island: all 91 Bran quests completed through gameplay with a reload before each reward.");
    }
}
