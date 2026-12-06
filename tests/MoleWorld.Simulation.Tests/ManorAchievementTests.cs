using MoleWorld.Simulation;

internal static class ManorAchievementTests
{
    internal static void Run(DateTimeOffset start)
    {
        var map = new FarmMap(8, 8, new(1, 1), []);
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

    private static FarmGame Reload(FarmGame game, FarmMap map, DateTimeOffset now) =>
        FarmGame.TryLoad(map, game.Save(), now, out var loaded) ? loaded : throw new Exception("achievement reload");

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }
}
