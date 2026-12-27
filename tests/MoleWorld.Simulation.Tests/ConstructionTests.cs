using MoleWorld.Simulation;

internal static class ConstructionTests
{
    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(85, 45, new(35, 22), []);
        var site = new Tile(47, 22);
        var gym = new Tile(37, 15);
        var home = new Tile(57, 18);
        var game = LivestockTests.FundedProfile(map, now, quest: 23);
        void Place(int id, Tile at)
        {
            Check(game.SelectConstruction(id) && game.PlaceConstruction(at, now), $"place {id}");
            game.Update(100, now);
            Check(game.GetStructureId(at) == id, $"worker reaches {id}");
        }
        ConstructionQuote Quote(Tile at) => game.GetConstructionQuote(at, now) ?? throw new Exception("missing work site");

        Place(13001, site);
        var first = Quote(site);
        Check(first is { DurationSeconds: 86400, RemainingSeconds: 86400, Shells: 6, ProgressPercent: 0 } &&
            first.CanInspect && game.QuestProgress == 0, "full priced engineering room");
        now = now.AddMilliseconds(100);
        game.Update(0, now);
        long actualStart = Quote(site).StartedAtMs;
        Check(FarmGame.TryLoad(map, game.Save(), now, out game) && Quote(site) is { DurationSeconds: 86400, Shells: 6 } &&
            Quote(site).StartedAtMs == actualStart && first.StartedAtMs == long.MaxValue,
            "an active site keeps its recorded start while a new site waits for its worker");
        game.Update(0, now.AddMilliseconds(100));

        Place(12001, gym);
        Check(Quote(site).DurationSeconds == 86400, "a new gym does not shorten a job already in progress");
        Place(5001, home);
        var shorter = Quote(home);
        Check(shorter is { DurationSeconds: 60, Shells: 1 }, "gym halves newly started house construction");
        var homeDeadline = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[home].OrderedAt)
            .AddSeconds(shorter.DurationSeconds);
        Check(FarmGame.TryLoad(map, game.Save(), homeDeadline.AddSeconds(-1), out game) &&
            Quote(home) is { RemainingSeconds: 1, ProgressPercent: 98 }, "gym and normal jobs can coexist across restart");
        int before = game.BonusCurrency;
        Check(!game.FinishConstruction(shorter, homeDeadline) && game.BonusCurrency == before &&
            game.GetLand(home) == LandStage.Ready, "natural completion while confirming is free");
        Check(game.GetConstructionQuote(site, now.AddHours(4).AddSeconds(-1))?.Shells == 6 &&
            game.GetConstructionQuote(site, now.AddHours(4))?.Shells == 5, "the fee drops at the exact four-hour boundary");
        var moved = new Tile(65, 24);
        Check(game.MoveStructure(site, moved, now.AddHours(4)) && !game.FinishConstruction(first, now.AddHours(4)),
            "a quote cannot settle a moved work site");
        var valid = game.GetConstructionQuote(moved, now.AddHours(4))!.Value;
        Check(game.FinishConstruction(valid, now.AddHours(8)) && game.BonusCurrency == before - 4 &&
            game.GetLand(moved) == LandStage.Building && !game.CanClaimQuest, "confirm deducts the current lower price");
        game.Update(0, now.AddHours(8).AddMilliseconds(500));
        Check(game.GetLand(moved) == LandStage.Ready && game.CanClaimQuest, "quick completion credits ownership");
        Check(!game.FinishConstruction(valid, now.AddHours(8)), "a repeated confirmation is inert");

        game = LivestockTests.FundedProfile(map, now, shells: 50);
        Place(12001, gym);
        Place(13001, site);
        Check(Quote(site) is { DurationSeconds: 43200, Shells: 3 } && !game.FinishConstruction(Quote(site), now) &&
            game.GetLand(site) == LandStage.Building && game.BonusCurrency == 0, "insufficient funds preserve the job and wallet");
        Check(FarmGame.TryLoad(map, game.Save(), now.AddHours(12), out game), "reload the half-duration job");
        game.Update(0, now.AddHours(12).AddMilliseconds(100));
        Check(game.GetLand(site) == LandStage.Ready, "cold completion honours the job's own recorded deadline");
        CheckBridge(now);
        CheckConstructionMedals(now);
        Console.WriteLine("PASS construction quotes, gym timing, current worker save, stale confirmations, lower price, natural and offline finish, bridge cancellation and reopening");
    }

    private static void CheckConstructionMedals(DateTimeOffset now)
    {
        var map = new FarmMap(110, 60, new(4, 30), []);
        var game = LivestockTests.FundedProfile(map, now, quest: 23, shells: 150, xp: 180_000_000);
        game.ApplyIslandAccountChange(50000, 0, 0);
        for (int count = 1; count <= 50; count++)
        {
            Tile at = new(10 + (count - 1) % 10 * 10, 8 + (count - 1) / 10 * 10);
            Check(game.SelectConstruction(5001) && game.PlaceConstruction(at, now), $"house order {count}");
            var quote = game.GetConstructionQuote(at, now) ?? throw new Exception($"missing quote {count}");
            Check(game.FinishConstruction(quote, now) && !game.FinishConstruction(quote, now),
                $"only one paid speedup for house {count}");
            now = now.AddMilliseconds(500);
            game.Update(0, now);
            game.UpdateAchievements(0);
            Check(game.GetLand(at) == LandStage.Ready &&
                game.AchievementUnlocked(6) == (count >= 10) && game.AchievementUnlocked(50) == (count >= 49) &&
                !game.AchievementUnlocked(4) && !game.AchievementUnlocked(5), $"building speedup medal at {count}");
            if (count is 9 or 10 or 48 or 49)
                Check(FarmGame.TryLoad(map, game.Save(), now, out game), "reload between construction speedups");
        }
    }

    private static void CheckBridge(DateTimeOffset now)
    {
        var bank = new Tile(62, 20);
        var water = new Tile(64, 19);
        var map = new FarmMap(185, 36, new(70,20), [], [water], water: [water]);
        var game = LivestockTests.FundedProfile(map, now, quest: 59);
        void Build()
        {
            Check(game.SelectConstruction(15002) && game.PlaceConstruction(bank, now), "place a long bridge on the river");
            game.Update(200, now);
        }
        Build();
        var first = game.GetConstructionQuote(water, now)!.Value;
        int gold = game.Coins, shells = game.BonusCurrency, xp = game.Experience;
        Check(first.Site == bank && first.CanRemoveBridge && first.Shells == 20 &&
            game.CancelBridgeConstruction(first, now) && game.IsWalkBlocked(water), "cancel from the span and keep the river closed");
        Check(!game.FinishConstruction(first, now) && game.Experience == xp && game.BonusCurrency == shells && game.Coins == gold,
            "demolition pays no reward or refund");
        Build();
        var second = game.GetConstructionQuote(bank, now)!.Value;
        Check(!game.CancelBridgeConstruction(first, now) && game.FinishConstruction(second, now) &&
            game.IsWalkBlocked(water) && game.BonusCurrency == shells - 20, "only the new quote authorizes the rebuilt crossing");
        game.Update(0, now.AddMilliseconds(500));
        Check(!game.IsWalkBlocked(water), "the rebuilt crossing opens at the quick callback");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
