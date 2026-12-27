using MoleWorld.Simulation;

internal static class KiteTests
{
    private sealed class Roll(int result) : Random
    {
        public override int Next(int bound) => result > 0 && result <= bound
            ? result - 1 : throw new InvalidOperationException("Invalid kite roll");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("Kite: " + message);
    }

    internal static void Run()
    {
        const int wind = KiteFestival.WindDance;
        var map = new FarmMap(95, 50, new(4, 8), []);
        var midnight = new DateTimeOffset(2026, 4, 2, 0, 0, 0, TimeSpan.FromHours(8));
        var now = midnight.AddHours(15).ToUniversalTime();
        var cutoff = midnight.AddSeconds(85800);
        var tomorrow = midnight.AddDays(1);
        FarmGame Load(byte[] bytes, DateTimeOffset time)
        {
            Check(FarmGame.TryLoad(map, bytes, time, out var loaded), "save round trip");
            return loaded;
        }
        var game = LivestockTests.FundedProfile(map, now);
        game.OpenLahmSpring(now);
        game.OpenGreenRice();
        game.OpenSpringPoem();
        game.OpenAlice(now);
        int chest = game.AliceChest(0);
        byte[] old = game.Save();
        old[4] = 48;
        game = Load(AliceTests.WithChecksum(old), now);
        Check(game.NeedsSaveAfterLoad && !game.KiteStarted && game.LahmStarted && game.SpringStarted && game.GreenRiceStarted &&
            game.AliceChest(0) == chest && !game.AddCoupons(wind, 5) && game.JoinKiteTeam(now) == 0, "dormant on v48 migration");
        int first = game.CouponOffers.Count;
        game.OpenKiteFestival(now);
        Check(game.CouponOffers.Count == first + 2 && game.CouponOffers[first].RewardId == KiteFestival.LeftGate &&
            !game.ExchangeCoupons(first) && game.CheerForKite(now, 0) == 0, "no crystals or team granted by opening");
        Check(game.JoinKiteTeam(now, new Roll(2)) == 2 && game.JoinKiteTeam(now) == 0 &&
            game.CurrentKiteRound is { Team: 2, Remaining: 31800, Horns: 5, NextHorn: 0 }, "lucky star and UTC+8");
        int balance = game.BonusCurrency;
        for (int i = 1; i <= 5; ++i)
            Check(game.CheerForKite(now.AddSeconds(i - 1), 0, new Roll(i)) == i, "consume one horn");
        Check(game.CurrentKiteRound is { Contribution: 15, Horns: 0, NextHorn: 596 } &&
            !game.CollectKiteReward(now) && game.CheerForKite(now, 0) == 0 && game.BonusCurrency == balance, "five free actions");
        game = Load(game.Save(), now.AddSeconds(599));
        Check(game.CurrentKiteRound.NextHorn == 1 && game.CheerForKite(now, 3, new Roll(10)) == 10 &&
            game.BonusCurrency == balance - 3 && game.CurrentKiteRound.NextHorn == 1, "paid action doesn't reset the timer");
        Check(game.CheerForKite(now.AddSeconds(600), 3) == 0 && game.BonusCurrency == balance - 3 &&
            game.CurrentKiteRound is { Horns: 1, NextHorn: 600 }, "stale payment when a horn regrows");
        game = Load(game.Save(), now.AddMinutes(65));
        Check(game.CurrentKiteRound is { Horns: 5, NextHorn: 0 } &&
            game.CheerForKite(now.AddMinutes(65), 0, new Roll(1)) == 1 && game.CurrentKiteRound.NextHorn == 600,
            "full stock does not accumulate spare time");
        var before = cutoff.AddSeconds(-1);
        Check(game.CheerForKite(before, 0, new Roll(10)) == 10 && game.CurrentKiteRound.Remaining == 1, "last second");
        Check(game.CheerForKite(cutoff, 0) == 0 && !game.CollectKiteReward(tomorrow.AddMilliseconds(-1)) &&
            game.CurrentKiteRound is { Open: false, Results: false }, "ten-minute pause");
        game = Load(game.Save(), tomorrow);
        var result = game.CurrentKiteRound;
        Check(result is { Results: true, Team: 2, Contribution: 36, Reward: > 0 } && game.JoinKiteTeam(tomorrow) == 0 &&
            game.CheerForKite(tomorrow, 0) == 0 && game.CouponCount(wind) == 0, "receipt before the next join");
        Check(game.CollectKiteReward(tomorrow) && !game.CollectKiteReward(tomorrow) &&
            game.CouponCount(wind) == result.Reward && game.CurrentKiteRound.Team == 0, "claim exactly once");
        game = Load(game.Save(), midnight);
        Check(game.CouponCount(wind) == result.Reward && !game.CollectKiteReward(tomorrow) &&
            game.AliceChest(0) == chest && game.CurrentKiteRound.Remaining == 85800, "clock reversal does not replay a receipt");
        Check(game.AddCoupons(wind, 80 - result.Reward) && game.ExchangeCoupons(first) &&
            game.ExchangeCoupons(first + 1) && !game.ExchangeCoupons(first) && game.CouponCount(wind) == 0, "both exchange offers");
        game = Load(game.Save(), tomorrow);
        int shells = game.BonusCurrency;
        Check(game.SelectConstruction(KiteFestival.LeftGate) && game.PlaceConstruction(new(19, 10), tomorrow) &&
            game.OwnedCount(KiteFestival.LeftGate) == 1 && game.InventoryCount(KiteFestival.RightGate) == 1 &&
            game.BonusCurrency == shells, "redeemed gate survives reload and costs no shells to place");

        Check(KiteFestival.ResolveTies(100, 100, 100) == (100, 101, 102) &&
            KiteFestival.ResolveTies(55, 55, 90) == (65, 75, 90) &&
            KiteFestival.ResolveTies(22, 73, 22) == (32, 73, 42) &&
            KiteFestival.ResolveTies(8, 17, 17) == (8, 27, 37), "original team tie adjustments");
        Check(KiteFestival.TeamPrize(1) == 10 && KiteFestival.TeamPrize(2) == 5 && KiteFestival.TeamPrize(3) == 2 &&
            KiteFestival.ContributionPrize(150, false) == 0 && KiteFestival.ContributionPrize(151, false) == 8 &&
            KiteFestival.ContributionPrize(150, true) == 10 && KiteFestival.ContributionPrize(151, true) == 18,
            "team ranks, top ten, and the original off-by-one at 150");
        var poor = new FarmGame(map, now);
        poor.OpenKiteFestival(now);
        Check(poor.JoinKiteTeam(now, new Roll(3)) == 3, "third team");
        for (int i = 0; i < 5; ++i) poor.CheerForKite(now, 0);
        int height = poor.CurrentKiteRound.Contribution;
        Check(poor.CheerForKite(now, 3) == 0 && poor.CurrentKiteRound.Contribution == height, "insufficient funds");
        byte[] corrupt = poor.Save();
        corrupt[^13] = 6;
        Check(!FarmGame.TryLoad(map, AliceTests.WithChecksum(corrupt), now, out _), "invalid horn stock");
        var empty = new FarmGame(map, now);
        empty.OpenKiteFestival(now);
        Check(empty.JoinKiteTeam(cutoff) == 0 && empty.JoinKiteTeam(tomorrow, new Roll(1)) == 1 &&
            empty.CollectKiteReward(tomorrow.AddDays(1)) && empty.CouponCount(wind) == 0, "no phantom prizes");
        Console.WriteLine("PASS kite: UTC+8, three teams, free and paid cheers, refill, ties, rewards, exchange, save and v48 migration.");
    }
}
