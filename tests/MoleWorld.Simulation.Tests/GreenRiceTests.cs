using MoleWorld.Simulation;

internal static class GreenRiceTests
{
    private sealed class Receipt(bool succeeds) : Random
    {
        public override int Next(int maxValue) => succeeds ? 0 : maxValue - 1;
    }

    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(110, 45, new(10, 20), []);
        var game = LivestockTests.FundedProfile(map, now);
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Green rice: " + message);
        }
        FarmGame Reload(byte[] bytes)
        {
            Check(FarmGame.TryLoad(map, bytes, now, out var result), "load");
            return result;
        }

        game.OpenSpringPoem();
        game.OpenAlice(now);
        int chest = game.AliceChest(0);
        game.SetGoldenIslandSave("""{"Coins":808}""");
        byte[] old = game.Save();
        old[4] = 47;
        game = Reload(AliceTests.WithChecksum(old));
        Check(!game.GreenRiceStarted && game.SpringStarted && game.AliceChest(0) == chest &&
            game.GoldenIslandSave == """{"Coins":808}""" && !game.AddCoupons(GreenRice.Mugwort, 2),
            "v47 migration leaves the old activity dormant");
        var yes = new Receipt(true);
        var no = new Receipt(false);
        Check(game.BeginNpcHouseSweeps("silt", [new(10,4)],now).Count == 1 &&
            game.SweepNpcHouse("silt",10,now,yes) == 10 && game.PendingMugwort == 0, "no drops in ordinary 5.5.0 play");
        game.OpenGreenRice();
        Check(game.AddNeighborFriend("neighbor1") &&
            game.BeginNpcHouseSweeps("neighbor1", [new(1,4),new(2,4)],now).Count == 2 &&
            game.BeginFriendAnimalCare("neighbor1",[new(3,14164)],now).Count == 1, "two visit jobs and one soap flag");
        Check(game.SweepNpcHouse("neighbor1",1,now,no) > 0 && game.PendingMugwort == 0, "no-drop response");
        Check(game.SweepNpcHouse("neighbor1",2,now,yes) > 0 && game.SweepNpcHouse("neighbor1",2,now,yes) == 0 &&
            game.CareFriendAnimal("neighbor1",3,now,yes) == 200 && game.CareFriendAnimal("neighbor1",3,now,yes) == 0 &&
            game.PendingMugwort == 2 && game.CouponCount(GreenRice.Mugwort) == 0, "two receipts stay pending until return");
        var interrupted = Reload(game.Save());
        Check(interrupted.PendingMugwort == 0 && interrupted.CouponCount(GreenRice.Mugwort) == 2 &&
            interrupted.CollectVisitCoupons() == 0 && interrupted.NeedsSaveAfterLoad, "cold return settles once");
        Check(game.CollectVisitCoupons() == 2 && game.CollectVisitCoupons() == 0, "normal return settles once");
        game = Reload(game.Save());
        int offer = game.CouponOffers.Count - 1;
        Check(game.CouponOffers[offer].RewardId == GreenRice.Dumpling && game.ExchangeCoupons(offer) &&
            game.ExchangeCoupons(offer) && !game.ExchangeCoupons(offer) && game.CouponCount(GreenRice.Dumpling) == 2 &&
            !game.ContributeGreenRice(0) && !game.ContributeGreenRice(-1) && !game.ContributeGreenRice(3),
            "exact payments and impossible quantities");
        Check(game.AddCoupons(GreenRice.Dumpling,68), "fund remaining donations");
        int previous = 0, money = game.Coins, shells = game.BonusCurrency;
        int[] ids = [16061,16118,16294,16286,16288], thresholds = [10,20,35,50,70];
        for (int i = 0; i < ids.Length; i++)
        {
            Check(game.ContributeGreenRice(thresholds[i] - previous - 1) && !game.BeginGreenRicePlacement(i) &&
                game.ContributeGreenRice(1) && game.BeginGreenRicePlacement(i) && game.GreenRicePendingItem == ids[i],
                $"threshold {thresholds[i]}");
            game.CancelGreenRicePlacement();
            game = Reload(game.Save());
            var site = new Tile(16 + i*16, 22);
            Check(!game.GreenRiceClaimed(i) && game.BeginGreenRicePlacement(i) &&
                game.CanPreviewPlacement(null, site, ids[i], false, false) &&
                !game.PlaceConstruction(new(-1, 0), now) && game.GreenRicePendingItem == ids[i] &&
                game.PlaceConstruction(site, now), $"cancel and retry, reject illegal placement for {ids[i]}");
            game = Reload(game.Save());
            Check(game.GetStructureId(site) == ids[i] && game.GreenRiceClaimed(i) && !game.BeginGreenRicePlacement(i) &&
                game.Coins == money && game.BonusCurrency == shells && game.InventoryCount(ids[i]) == 0,
                "only placement claims the prize");
            previous = thresholds[i];
        }
        Check(!game.ClaimGreenRiceTeamPrize() && game.AddCoupons(GreenRice.Dumpling, 12_800_000 - 70) &&
            game.ContributeGreenRice(12_800_000 - 71) && !game.ClaimGreenRiceTeamPrize() &&
            game.ContributeGreenRice(1) && game.ClaimGreenRiceTeamPrize() && !game.ClaimGreenRiceTeamPrize(),
            "team progress and bit five");
        game = Reload(game.Save());
        Check(game.BonusCurrency == shells + 10 && game.SpringStarted && game.AliceChest(0) == chest &&
            game.GoldenIslandSave == """{"Coins":808}""" && !game.ClaimGreenRiceTeamPrize() &&
            game.CouponCount(GreenRice.Dumpling) == 0, "independent receipts survive restart");
        byte[] corrupt = game.Save();
        corrupt[^59] = 0x80;
        Check(!FarmGame.TryLoad(map, AliceTests.WithChecksum(corrupt), now, out _), "reject unknown claim bit");
        Console.WriteLine("PASS green rice: opt-in visits, delayed receipts, exchange, five personal tiers, team, v47 migration.");
    }
}
