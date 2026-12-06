using MoleWorld.Simulation;

internal static class ManorLevelTests
{
    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(5, 5, new(1, 1), []);
        foreach (var (level, bonus) in new[] { (2, 1), (4, 1), (5, 1), (6, 2), (20, 2), (21, 3), (40, 3), (41, 4) })
        {
            // Version 2 contains XP and the saved balance, with no popup bookmark.
            var game = LivestockTests.FundedProfile(map, now, shells: 17, xp: Threshold(level) - 1);
            int coins = game.Coins;
            Require(game.Level == level - 1 && game.BonusCurrency == 17, "legacy XP never grants past upgrade rewards");
            Require(game.BeginFishing() && game.CompleteFishing(1, 1), "one XP crosses the exact level threshold");
            Require(game.Level == level && game.BonusCurrency == 17 + bonus && game.Coins == coins + (level == 4 ? 200 : 0),
                $"level {level} grants exactly its own reward");
            Require(!game.CompleteFishing(1, 1) && FarmGame.TryLoad(map, game.Save(), now, out var copy) &&
                copy.Level == level && copy.BonusCurrency == game.BonusCurrency && copy.Coins == game.Coins, "repeated award and reload");
        }
        var chain = LivestockTests.FundedProfile(map, now, shells: 0, xp: 0);
        int before = chain.Coins;
        Require(chain.BeginFishing() && chain.CompleteFishing(1, Threshold(7)) && chain.Level == 7 &&
            chain.BonusCurrency == 8 && chain.Coins == before, "one multi-level reward includes every intermediate shell tier");
    }

    private static int Threshold(int level)
    {
        int low = 0, high = int.MaxValue;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (ManorCatalog.Default.LevelAt(middle) >= level) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    private static void Require(bool ok, string contract)
    {
        if (!ok) throw new InvalidOperationException(contract);
    }
}
