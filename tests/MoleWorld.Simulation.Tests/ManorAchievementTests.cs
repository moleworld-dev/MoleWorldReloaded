using MoleWorld.Simulation;

internal static class ManorAchievementTests
{
    internal static void Run(DateTimeOffset start)
    {
        CheckBouquetMedal(start);
        var map = new FarmMap(8, 8, new(1, 1), []);
        // This is also the estate used by the calendar tests. Distinguish the
        // existing level/club medals from the first event's own transactions.
        var welcome = LivestockTests.FundedProfile(map, start, shells: 80, xp: 109_850);
        welcome.ApplyIslandAccountChange(25_000 - welcome.Coins, 80 - welcome.BonusCurrency, 0);
        Check(welcome.Level == 16 && welcome.VipTier == 3, "opening level and membership");
        welcome.UpdateAchievements(0);
        Check(ManorAchievements.All.Where(m => welcome.AchievementUnlocked(m.Id)).Select(m => m.Id)
                .Order().SequenceEqual([1, 57, 58, 59]) &&
            welcome.Coins == 86_000 && welcome.Experience == 170_350 && welcome.Level == 17 &&
            welcome.BonusCurrency == 80 + 1 + 1 + 2 + 3 + FarmGame.LevelShellReward(17),
            "four medals award 7 shells, and the resulting level-up grants 2");
        welcome = Reload(welcome, map, start);
        welcome.UpdateAchievements(0);
        Check(welcome.Coins == 86_000 && welcome.Experience == 170_350 && welcome.BonusCurrency == 89,
            "no duplicate payouts when reopening");

        var game = LivestockTests.FundedProfile(map, start, xp: 4_000_000);
        Check(ManorAchievements.All.Count == 62 && ManorAchievements.All[0] is
            { Name: "新手毕业", Gold: 1000, Experience: 500, Shells: 1, Threshold: 10 }, "original medal definitions");
        game.UpdateAchievements(0);
        Check(game.AchievementUnlocked(1) && game.AchievementIsNew(1) && game.AchievementUnlockedAt(1) == start &&
            game.AchievementUnlocked(57), "legacy level and local club progress unlock with their first known date");

        for (int i = 0; i < 19; i++)
            Check(game.BeginCutFruit() && game.CompleteCutFruit(0, 0, 0, 0), "completed reward round");
        Check(game.BeginCutFruit() && game.CompleteCutFruit(0, 0, 0, 0, false), "exit round");
        game.UpdateAchievements(0);
        Check(!game.AchievementUnlocked(43), "leaving early does not count");
        game = Reload(game, map, start);
        var reward = ManorAchievements.All.Single(m => m.Id == 43);
        int coins = game.Coins, xp = game.Experience;
        Check(game.BeginCutFruit() && game.CompleteCutFruit(0, 0, 0, 0), "twentieth game");
        game.UpdateAchievements(0);
        Check(game.AchievementIsNew(43) && game.Coins == coins + reward.Gold && game.Experience == xp + reward.Experience,
            "one natural settlement after reload awards the original amounts");
        game.ReadAchievement(43);
        game.ReadAchievement(43);
        var saved = Reload(game, map, start.AddDays(32));
        saved.UpdateAchievements(0);
        Check(!saved.AchievementIsNew(43) && saved.AchievementUnlockedAt(43) == start &&
            saved.Coins == game.Coins && !saved.AchievementUnlocked(10) && !saved.AchievementUnlocked(20),
            "reopening retains date, never repays or counts idle days");

        var clock = new FarmGame(map, start);
        clock.UpdateAchievements(359999.5);
        clock = Reload(clock, map, start.AddDays(50));
        clock.UpdateAchievements(.49);
        Check(!clock.AchievementUnlocked(20), "offline wall time excluded and fractional time preserved");
        clock.UpdateAchievements(.02);
        Check(clock.AchievementUnlocked(20), "100 active hours");
        for (int i = 1; i < 29; i++)
        {
            clock.Update(0, start.AddDays(50 + i));
            clock.UpdateAchievements(0);
        }
        clock.Update(0, start.AddDays(65));
        clock.UpdateAchievements(0);
        Check(!clock.AchievementUnlocked(10), "clock rewind cannot add a visit");
        clock.Update(0, start.AddDays(79));
        clock.UpdateAchievements(0);
        Check(clock.AchievementUnlocked(10), "30 distinct consecutive manor days");

        Tile[] sites = [new(47, 10), new(108, 10), new(137, 11)];
        var islands = new FarmMap(155, 36, new(5, 5), sites, clearableSnow: [new(145, 8)], southExpansion: SouthExpansion.Original);
        var expanded = FarmGame.CreateEstate(islands, start,
            [new(sites[0], 15001, 0, 4, 0), new(sites[1], 15006, 0, 4, 0), new(sites[2], 16001, 0, 4, 0)]);
        expanded.UpdateAchievements(0);
        Check(expanded.ManorExpansionCount == 4 && expanded.AchievementUnlocked(15) && !expanded.AchievementUnlocked(16),
            "base and separate finished crossings use native expansion bits");
        Check(expanded.BeginFishing() && expanded.CompleteFishing(1, 4_000_000) && expanded.BeginCutFruit() &&
            expanded.CompleteCutFruit(1, 0, 10000, 0), "earn resources to open both later areas");
        Check(expanded.ClearSnowfield() && expanded.ExpandSouth(), "open both original expansion gates");
        expanded.UpdateAchievements(0);
        Check(expanded.ManorExpansionCount == 6 && Reload(expanded, islands, start).AchievementUnlocked(16),
            "all six expansion bits unlock the final map medal and survive restart");

    }

    private static void CheckBouquetMedal(DateTimeOffset now)
    {
        // Seventeen kinds and a duplicate. The flower studio gives the missing 3206.
        int[] kinds = [.. Enumerable.Range(3201, 18).Where(id => id != 3206), 3202];
        var sites = kinds.Select((_, i) => new Tile(6 + i % 6 * 8, 7 + i / 6 * 8)).ToArray();
        var map = new FarmMap(65, 38, new(3, 5), sites);
        var game = FarmGame.CreateEstate(map, now, sites.Select((site, i) => new InitialEstateObject(site, kinds[i], 0, 4, 0)));
        game.ApplyIslandAccountChange(20_000, 50, 4_000_000);
        Tile studio = new(53, 14), last = new(20, 31);
        Check(game.SelectConstruction(FarmGame.FlowerStudioId) && game.PlaceConstruction(studio, now), "build a flower studio");
        now = now.AddDays(2);
        game.Update(0, now);
        game.UpdateAchievements(0);
        Check(game.InventoryCount(3206) == 3 && !game.AchievementUnlocked(27),
            "a duplicate and gift inventory do not supply the eighteenth kind");

        Check(game.DiscardStructure(sites[0], now), "remove the only copy of one bouquet");
        var reopened = Reload(game, map, now);
        void Place(FarmGame farm, Tile at)
        {
            Check(farm.SelectConstruction(3206) && farm.PlaceConstruction(at, now), "place a studio bouquet");
            farm.Update(0, now);
            farm.UpdateAchievements(0);
        }
        Place(reopened, last);
        Check(!reopened.AchievementUnlocked(27), "reopening rebuilds the list from visible bouquets");
        Place(game, last);
        Check(game.AchievementUnlocked(27), "the current scene remembers a previously displayed kind");
        var saved = Reload(game, map, now);
        saved.UpdateAchievements(0);
        Check(saved.AchievementUnlocked(27) && saved.Coins == game.Coins, "the medal survives the scene without a second payout");
    }

    private static FarmGame Reload(FarmGame game, FarmMap map, DateTimeOffset now) =>
        FarmGame.TryLoad(map, game.Save(), now, out var loaded) ? loaded : throw new Exception("achievement reload");

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }
}
