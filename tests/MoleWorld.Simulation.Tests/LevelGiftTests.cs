using MoleWorld.Simulation;

internal static class LevelGiftTests
{
    internal static void Run(FarmMap map, DateTimeOffset now)
    {
        ManorLevelGift[] original = [
            new(5,200,200,2,100014,10), new(10,400,400,4,100014,20), new(15,800,800,6,100014,30),
            new(20,1600,1000,10,100001,8), new(25,2000,1000,12,100014,50), new(30,3000,2000,14,100004,10),
            new(35,4000,3000,16,100010,12), new(40,5000,3000,20,100012,18)
        ];
        Check(FarmGame.LevelGifts.SequenceEqual(original), "all eight rows match 270_0.dat");
        var game = new FarmGame(map, now);
        Check(!game.ClaimLevelGift(5) && !game.ClaimLevelGift(8) && !game.ClaimLevelGift(int.MaxValue), "fresh and invalid tiers are locked");
        SetLevel(game, 40);
        Check(!game.ClaimLevelGift(25), "higher cards wait for the first page");
        foreach (int index in new[] { 2, 3, 0, 1, 7, 5, 6, 4 })
        {
            var g = original[index];
            int xp = game.Experience, coins = game.Coins, shells = game.BonusCurrency, coupons = game.CouponCount(g.CouponId);
            Check(game.ClaimLevelGift(g.Level) && !game.ClaimLevelGift(g.Level) && game.HasClaimedLevelGift(g.Level), $"tier {g.Level} pays once");
            Check(game.Experience == xp + g.Experience && game.Coins == coins + g.Coins && game.BonusCurrency == shells + g.Shells &&
                game.CouponCount(g.CouponId) == coupons + g.Coupons, $"all four balances match tier {g.Level}");
            Check(FarmGame.TryLoad(map, game.Save(), now, out game) && game.HasClaimedLevelGift(g.Level) && !game.ClaimLevelGift(g.Level),
                $"tier {g.Level} stays claimed across load");
        }
        var pending = new FarmGame(map, now);
        SetLevel(pending, 17);
        Check(pending.AddCoupons(100014, 9) && FarmGame.TryLoad(map, pending.Save(), now, out pending) &&
            pending.CanClaimLevelGift(10) && !pending.CanClaimLevelGift(20) && pending.ClaimLevelGift(15) &&
            pending.CouponCount(100014) == 39 && FarmGame.TryLoad(map, pending.Save(), now, out pending) &&
            !pending.ClaimLevelGift(15), "an unclaimed gift survives loading and pays only once");
        var full = new FarmGame(map, now);
        SetLevel(full, 5);
        Check(full.AddCoupons(100014, int.MaxValue), "prepare full wallet");
        var before = full.Save();
        Check(!full.ClaimLevelGift(5) && full.Save().SequenceEqual(before), "wallet overflow cannot partially issue a gift");
        Console.WriteLine("PASS 8 original rows, gates, out-of-order claims, exact balances, 8 reloads, manual entitlement on reload and atomic wallet overflow.");
    }

    private static void SetLevel(FarmGame game, int level)
    {
        int lo = 0, hi = int.MaxValue;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (ManorCatalog.Default.LevelAt(mid) < level) lo = mid + 1;
            else hi = mid;
        }
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(game, lo);
    }
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
