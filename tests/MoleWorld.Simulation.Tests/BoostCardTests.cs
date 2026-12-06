using MoleWorld.Simulation;

internal static class BoostCardTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile fruitRoom = new(14, 14);
        var map = new FarmMap(70, 38, new(5, 5), [], initialDecorations: [new(fruitRoom, 6001)]);
        var game = LivestockTests.FundedProfile(map, now, quest: 22, xp: 40500, shells: 80);
        int originalXp = game.Experience, originalGold = game.Coins;
        Check(game.BuyBoostCard(20201, now) && game.BuyBoostCard(20204, now), "one card of each kind");
        Check(game.BonusCurrency == 53 && game.Experience == originalXp && game.Coins == originalGold,
            "card percentages are not immediate payouts");
        Check(!game.BuyBoostCard(20202, now) && !game.BuyBoostCard(20201, now) &&
            !game.BuyBoostCard(20203, now) && !game.BuyBoostCard(60005, now) && game.BonusCurrency == 53,
            "active kind rejects either tier and bank gift cannot be bought");
        var saved = game.Save();
        Check(saved[4] >= 29 && FarmGame.TryLoad(map, saved, now.AddMinutes(20), out game) &&
            game.GetActiveBoostCard(true, now) == 20201 && game.BoostCardRemainingSeconds(true, now) == 9600 &&
            game.GetActiveBoostCard(false, now) == 20204 && game.BoostCardRemainingSeconds(false, now) == 85200,
            "each slot preserves its original deadline across restart and clock rollback");

        var t = now.AddMinutes(20);
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruitRoom, false, 7, 9, 11, 1, true, t) &&
            game.Experience == originalXp + 11 && game.Coins == originalGold + 17,
            "reward mode rounds XP and gold up independently");
        Check(game.BeginCutFruit() && game.CompleteArcadeRound(1, fruitRoom, true, 7, 9, 11, 1, true, t) &&
            game.Experience == originalXp + 11 && game.Coins == originalGold + 17, "practice gives no boosted payout");
        Check(game.DispatchResidents(t) && game.QuoteWorkRecall(t) is {} quote && game.RecallWorkers(quote, t) &&
            game.ClaimQuest() && game.Experience == originalXp + 11 + 318, "fixed main-quest reward stays 318");
        var boundary = now.AddHours(3);
        Check(game.BoostCardRemainingSeconds(true, boundary.AddMilliseconds(-1)) == 1 &&
            game.GetActiveBoostCard(true, boundary) == 0 && game.GetActiveBoostCard(false, boundary) == 20204 &&
            game.BuyBoostCard(20202, boundary) && game.BoostCardRemainingSeconds(true, boundary) == 86400,
            "the XP slot reopens without cancelling the longer gold card");
        Check(FarmGame.TryLoad(map, saved, now.AddDays(2), out var expired) &&
            expired.GetActiveBoostCard(true, now) == 0 && expired.GetActiveBoostCard(false, now) == 0 &&
            expired.BuyBoostCard(20203, now.AddDays(2)) && expired.BonusCurrency == 50, "both cards expire offline");
        var poor = LivestockTests.FundedProfile(map, now, xp: 40500, shells: 2);
        Check(!poor.BuyBoostCard(20201, now) && poor.GetActiveBoostCard(true, now) == 0 && poor.BonusCurrency == 2,
            "insufficient balance cannot activate a card");
        Console.WriteLine("PASS home boost cards: both slots, both prices, persistence, expiry, rounding, reward/practice arcade and fixed quest reward.");
    }

    private static void Check(bool valid, string reason)
    {
        if (!valid) throw new InvalidOperationException(reason);
    }
}
