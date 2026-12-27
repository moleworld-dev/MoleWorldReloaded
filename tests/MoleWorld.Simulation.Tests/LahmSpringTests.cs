using MoleWorld.Simulation;

internal static class LahmSpringTests
{
    private sealed class Roll(int percentile) : Random
    {
        public override int Next(int bound) => bound == 100 && percentile is >= 1 and <= 100
            ? percentile - 1 : throw new InvalidOperationException("percentile expected");
    }

    private static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("Lahm spring: " + why);
    }

    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(140, 50, new(8, 21), []);
        FarmGame Reload(FarmGame source, DateTimeOffset time)
        {
            Check(FarmGame.TryLoad(map, source.Save(), time, out var result), "valid saved event");
            return result;
        }
        var all = Enumerable.Range(1,100);
        foreach (var (action, low, counts) in new[]
        {
            (LahmCare.Water, 1, new[] { 40,50,10 }),
            (LahmCare.CatchWorm, 2, new[] { 10,10,20,50,10 }),
            (LahmCare.Fertilize, 5, new[] { 3,7,10,15,25,40 })
        })
        {
            int[] values = all.Select(i => LahmSpring.Growth(action, i)).ToArray();
            Check(values.SequenceEqual(counts.SelectMany((n,i) => Enumerable.Repeat(low+i,n))), $"all {action} rolls");
            int id = ((int)action + 1) * 100;
            Check(LahmSpring.Growth(action,1,id+1) == low+1 && LahmSpring.Growth(action,1,id+2) == low+2 &&
                LahmSpring.Growth(action,1,id+3) == low+5 && LahmSpring.Growth(action,1,id+4) == low*2,
                "one blessing per type");
        }
        int[] blessingIds = [101,201,301,102,202,302,103,203,303,104,204,304];
        int[] blessingCounts = [15,15,15,10,10,10,5,5,5,4,3,3];
        Check(all.Select(LahmSpring.Blessing).SequenceEqual(blessingIds.SelectMany((id,i) => Enumerable.Repeat(id,blessingCounts[i]))),
            "all twelve blessing ranges");
        Check(new[] { -1,0,1,300,301,600,601,900,901 }.Select(LahmSpring.ClearCost).SequenceEqual([0,0,2,2,4,4,6,6,0]),
            "shell quote boundaries");
        var game = LivestockTests.FundedProfile(map, now, shells: 22);
        Check(!game.LahmStarted && game.CareForLahm(LahmCare.Water,now) == 0, "only after opening");
        game.OpenLahmSpring(now);
        Check(game.WishForLahmBlessing(now,out int received,new Roll(1)) == LahmWishResult.Received && received == 101 &&
            game.WishForLahmBlessing(now,out _,new Roll(91)) == LahmWishResult.ConfirmReplacement &&
            game.ResolveLahmBlessing(false,now) == 0 && game.LahmBlessing(LahmCare.Water) == 101 &&
            game.BonusCurrency == 20, "declining replacement keeps the old blessing and balance");
        Check(game.WishForLahmBlessing(now,out _,new Roll(94)) == LahmWishResult.ConfirmReplacement &&
            game.ResolveLahmBlessing(true,now) == 104 && game.ResolveLahmBlessing(true,now) == 0 &&
            game.WishForLahmBlessing(now,out received,new Roll(100)) == LahmWishResult.Received && received == 304 &&
            game.BonusCurrency == 16, "replacement and a different action stack");
        game = Reload(game,now);
        Check(game.CareForLahm(LahmCare.CatchWorm, now,new Roll(100)) == 6 &&
            game.CareForLahm(LahmCare.Water,now,new Roll(100)) == 6 &&
            game.CareForLahm(LahmCare.Fertilize,now,new Roll(100)) == 20 &&
            game.LahmGrowthTotal == 32 && game.CareForLahm(LahmCare.Water,now) == 0, "actions and consumed bonuses");
        var lastSecond = now.AddMinutes(5).AddMilliseconds(-1);
        game = Reload(game,lastSecond);
        Check(game.LahmCooldown(LahmCare.Water,lastSecond) == 1 && game.LahmCooldown(LahmCare.CatchWorm,lastSecond) == 301 &&
            game.LahmCooldown(LahmCare.Fertilize,lastSecond) == 601 && game.CareForLahm(LahmCare.Water,now.AddDays(-1)) == 0,
            "three independent clocks and rollback");
        var next = now.AddMinutes(5);
        Check(game.CareForLahm(LahmCare.Water,next,new Roll(1)) == 1 && !game.ClearLahmCooldown(LahmCare.Fertilize,next,6) &&
            game.ClearLahmCooldown(LahmCare.Fertilize,next,4) && !game.ClearLahmCooldown(LahmCare.Fertilize,next,4) &&
            game.LahmGrowthTotal == 33 && game.BonusCurrency == 12 && game.LahmCooldown(LahmCare.CatchWorm,next) == 300,
            "clear only the selected clock, no automatic care or stale charge");
        var poor = LivestockTests.FundedProfile(map,now,shells:1);
        poor.OpenLahmSpring(now);
        Check(poor.WishForLahmBlessing(now,out _) == LahmWishResult.Shortage &&
            poor.CareForLahm(LahmCare.Fertilize,now,new Roll(100)) == 10 &&
            !poor.ClearLahmCooldown(LahmCare.Fertilize,now,6) && poor.BonusCurrency == 1, "no overdraft");

        game = LivestockTests.FundedProfile(map, now, shells: 16);
        game.OpenGreenRice();
        game.OpenSpringPoem();
        game.OpenAlice(now);
        game.OpenLahmSpring(now);
        int shells = game.BonusCurrency;
        int money = game.Coins;
        int dest = 0;
        void Place(LahmPrize prize, DateTimeOffset date, int id)
        {
            var site = new Tile(12 + 12 * dest++, 23);
            Check(game.BeginLahmPlacement(prize,date) && game.LahmPendingItem == id &&
                !game.PlaceConstruction(new(-1,0),date), $"preview {id}");
            game.CancelLahmPlacement();
            game = Reload(game,date);
            Check(game.BeginLahmPlacement(prize,date) && game.CanPreviewPlacement(null,site,id,false,false) &&
                game.PlaceConstruction(site,date) && !game.BeginLahmPlacement(prize,date), $"place {id} once");
            game = Reload(game,date);
            Check(game.GetStructureId(site) == id && game.InventoryCount(id) == 0 &&
                game.Coins == money && game.BonusCurrency == shells, "free direct placement and restart");
        }

        int previous = 0;
        for (int day = 0; day < 7; ++day)
        {
            var start = now.AddDays(day);
            game = Reload(game,start);
            if (day == 1)
            {
                Check(game.LahmPreviousItem == previous && game.CareForLahm(LahmCare.Fertilize,start) == 0,
                    "the previous day's free item takes priority");
                Place(LahmPrize.Daily,start,previous);
                Check(!game.LahmPrizeClaimed(LahmPrize.Daily) && game.LahmPreviousItem == 0, "carried item never consumes today's flag");
            }
            Check(game.LahmGrowthToday == 0, "new day");
            int daily = game.LahmDailyItem;
            for (int turn = 0; turn < 12; ++turn)
            {
                var at = start.AddMinutes(turn*15);
                Check(!game.CanClaimLahm(LahmPrize.Daily) && game.CareForLahm(LahmCare.Fertilize,at,new Roll(100)) == 10,
                    $"day {day} turn {turn}");
            }
            var end = start.AddMinutes(165);
            Check(game.LahmGrowthToday == 120 && game.LahmGrowthTotal == (day+1)*120 &&
                game.CareForLahm(LahmCare.Water,end) == 0 && !game.ClearLahmCooldown(LahmCare.Fertilize,end,6) &&
                game.CanClaimLahm(LahmPrize.Daily) == (day < 6), "final page replaces daily and intermediate rewards");
            if (day == 0)
            {
                previous = daily;
                var midnight = Reload(game,end);
                Check(midnight.BeginLahmPlacement(LahmPrize.Daily,end) &&
                    midnight.PlaceConstruction(new(54,23),now.AddDays(1)) && midnight.GetStructureId(new(54,23)) == daily &&
                    midnight.LahmPreviousItem == 0 && !midnight.LahmPrizeClaimed(LahmPrize.Daily), "carry an open preview through midnight");
            }
            else if (day < 6) Place(LahmPrize.Daily,end,daily);
            if (day == 2) Place(LahmPrize.Climber,end,16339);
            if (day == 6)
            {
                game = Reload(game, end.AddDays(1));
                Check(game.LahmFinale && game.LahmPreviousItem == 0 && !game.BeginLahmPlacement(LahmPrize.Daily, end.AddDays(1)),
                    "the finale remains the only active reward after midnight");
                Place(LahmPrize.Tree,end.AddDays(1),16343);
            }
        }
        game = Reload(game,now.AddDays(8));
        Check(game.LahmPrizeClaimed(LahmPrize.Climber) && game.LahmPrizeClaimed(LahmPrize.Tree) &&
            game.GreenRiceStarted && game.AliceStarted && game.SpringStarted && !game.CanCareForLahm,
            "permanent receipt bits and all independent replays");
        Console.WriteLine("PASS Lahm spring: every percentile, three timers, twelve blessings, 120/360/840, carryover and reload.");
    }
}
