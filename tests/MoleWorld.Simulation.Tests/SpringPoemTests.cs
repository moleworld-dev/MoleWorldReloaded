using MoleWorld.Simulation;

internal static class SpringPoemTests
{
    public static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(60, 40, new(0, 3), []);
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Spring Poem " + reason);
        }
        FarmGame Load(byte[] bytes)
        {
            Check(FarmGame.TryLoad(map, bytes, now, out var result), "open estate");
            return result;
        }

        var game = LivestockTests.FundedProfile(map, now, shells: 550);
        Check(!game.SpringStarted && game.CouponOffers.Count == 8 && !game.BuySpringNote(0, 0) &&
            !game.AddCoupons(100033, 2) && !game.ExchangeCoupons(8), "the replay is opt-in");
        game.SetGoldenIslandSave("""{"Coins":900}""");
        game.OpenAlice(now);
        int chest = game.AliceChest(0);
        var v47 = game.Save();
        // The previous save ends with the same untagged Alice block.
        byte[] previous = [.. v47[..^59], .. v47[^58..]];
        previous[4] = 46;
        game = Load(AliceTests.WithChecksum(previous));
        Check(game.NeedsSaveAfterLoad && game.AliceChest(0) == chest && !game.SpringStarted &&
            game.GoldenIslandSave == """{"Coins":900}""", "v46 progress survives, including the island");
        game.OpenSpringPoem();
        Check(game.SpringStage == 0 && game.CouponOffers.Count == 11 && !game.BeginSpringPlacement(0) &&
            !game.BuySpringNote(0, -1) && !game.BuySpringNote(0, 5) && !game.BuySpringNote(1, 0), "reject unavailable positions");
        Check(game.BeginDivine(now) && game.ClaimDivine() && !game.ClaimDivine() &&
            game.CouponCount(100033) + game.CouponCount(100034) == 1, "Divination delivers one spirit");
        Check(game.ClaimLeleGift(now) && !game.ClaimLeleGift(now) && game.CouponCount(100035) == 1,
            "Lele supplies the third spirit only once");
        int index = game.CouponCount(100033) == 1 ? 8 : 9;
        Check(game.ExchangeCoupons(index) && !game.ExchangeCoupons(index) && game.ExchangeCoupons(10) &&
            game.CouponCount(100038) == 1, "trade through the normal coupon inventory");
        Check(game.OpenSpringPoem() == 2 && game.OpenSpringPoem() == 0 && game.SpringFilled(0, 4) &&
            !game.BuySpringNote(0, 4), "apply only missing notes");
        Check(game.AddCoupons(100036, 4) && game.OpenSpringPoem() is 1 or 2 && game.CouponCount(100036) >= 2,
            "extra notes wait for the next chapter");
        game = Load(game.Save());
        Check(game.AliceChest(0) == chest && game.SpringFilled(0, 4) && game.SpringFilled(0, 0) &&
            game.SpringFilled(0, 1), "independent activity and position masks");
        int[] totals = [5, 7, 10], prizes = [16352, 16364, 16348], rewards = [300, 500, 800];
        int[][] prices = [[5,5,10,10,15], [5,5,5,10,10,15,15], [5,5,5,5,10,10,10,15,15,15]];
        for (int chapter = 0; chapter < 3; ++chapter)
        {
            Check(game.SpringStage == chapter && !game.SpringCanPlay(chapter), "chapter gating");
            game.OpenSpringPoem();
            for (int i = totals[chapter]-1; i >= 0; --i)
            {
                if (game.SpringFilled(chapter, i)) continue;
                int shells = game.BonusCurrency;
                Check(game.BuySpringNote(chapter, i) && !game.BuySpringNote(chapter, i) &&
                    game.BonusCurrency == shells - prices[chapter][i], "charge one note once");
                game = Load(game.Save());
                Check(game.SpringFilled(chapter, i), "the exact note is retained");
            }
            int gold = game.Coins, xp = game.Experience, paid = game.BonusCurrency;
            Check(game.SpringCanPlay(chapter) && game.BeginSpringPlacement(chapter) &&
                game.SpringPendingItem == prizes[chapter] && !game.PlaceConstruction(new Tile(-1, -1), now),
                "activate the original free gift");
            game.CancelSpringPlacement();
            Check(game.Coins == gold && game.Experience == xp && game.BeginSpringPlacement(chapter), "cancel is free");
            game = Load(game.Save());
            Check(game.SpringPendingItem == 0 && game.BeginSpringPlacement(chapter) && game.PlaceConstruction(new(8 + 13 * chapter, 20), now),
                "resume an earned chapter and place once");
            game = Load(game.Save());
            Check(game.Coins == gold + rewards[chapter] && game.Experience == xp + rewards[chapter] &&
                game.BonusCurrency == paid && game.SpringStage == chapter+1 && game.OwnedCount(prizes[chapter]) == 1 &&
                game.SpringCanPlay(chapter) && !game.BeginSpringPlacement(chapter) && !game.BuySpringNote(chapter, 0),
                "replay unlocked without a second prize or shop charge");
        }
        var fresh = LivestockTests.FundedProfile(map, now, shells: 4);
        fresh.OpenSpringPoem();
        Check(!fresh.BuySpringNote(0, 0) && fresh.BonusCurrency == 4 && fresh.SpringNotes == 0, "insufficient funds");
        var bytes = fresh.Save();
        Check(Load(bytes).SpringStarted && !Load(bytes).AliceStarted, "standalone spring replay");
        bytes[^31] = 4;
        Check(!FarmGame.TryLoad(map, AliceTests.WithChecksum(bytes), now, out _), "reject invalid stage");
        bytes[^31] = 0;
        bytes[^30] = 32;
        Check(!FarmGame.TryLoad(map, AliceTests.WithChecksum(bytes), now, out _), "reject a note belonging to the next score");
        Console.WriteLine("PASS Spring Poem 22 positions, sources, 3 chapter prizes, no duplicate charges, v46 migration and v47 round trip.");
    }
}
