using MoleWorld.Simulation;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    private sealed class LahmRoll(int percentile) : Random
    {
        public override int Next(int maxValue) => percentile - 1;
    }

    private IEnumerable<bool> VerifyLahmSpring(bool reload, Action<int,int> touch)
    {
        Require(Game.LahmStarted, "Calendar page two opens Lahm Spring.");
        int id = Game.LahmDailyItem;
        string receipt = Path.Combine(runRoot, "lahm-wallet.txt");
        if (!reload)
        {
            Require(Game.LahmGrowthTotal == 0, "fresh event");
            int balance = Game.BonusCurrency;
            File.WriteAllText(receipt, (balance - 10).ToString());
            Capture("lahm-start");
            touch(260,165);
            yield return true;
            Capture("lahm-help");
            touch(520,464);
            touch(245,565);
            touch(245,565);
            int growth = Game.LahmGrowthToday;
            Require(growth is >= 1 and <= 3 && Game.LahmCooldown(LahmCare.Water,CurrentTime) == 300, "water exactly once");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            yield return true;
            Capture("lahm-watering");
            while (timer.Elapsed.TotalSeconds < .84) yield return true;
            touch(245,565);
            yield return true;
            Capture("lahm-skip");
            touch(604,464);
            Require(Game.BonusCurrency == balance && Game.LahmCooldown(LahmCare.Water,CurrentTime) == 300, "decline clear");
            touch(245,565); touch(440,464);
            Require(Game.BonusCurrency == balance - 2 && Game.LahmCooldown(LahmCare.Water,CurrentTime) == 0 &&
                Game.LahmGrowthToday == growth, "clear without granting extra growth");
            touch(765,565);
            yield return true;
            Capture("lahm-wish");
            touch(604,464);
            Require(Game.BonusCurrency == balance - 2, "decline a blessing");
            touch(765,565); touch(440,464);
            yield return true;
            Capture("lahm-blessed");
            touch(520,464);
            Require(Game.BonusCurrency == balance - 4, "one blessing");
            for (int i = 0; i < 3; ++i)
                if (Game.LahmBlessing((LahmCare)i) == 0)
                    Require(Game.WishForLahmBlessing(CurrentTime, out _, new LahmRoll(1 + i*15)) == LahmWishResult.Received,
                        "seed one blessing for each action");
            touch(765,565); touch(440,464);
            yield return true;
            Capture("lahm-replace");
            touch(604,464);
            Require(Game.BonusCurrency == balance - 8, "declined replacement costs nothing");
            touch(765,565); touch(440,464); touch(440,464);
            yield return true;
            Require(Game.BonusCurrency == balance - 10, "a declined replacement does not trap later wishes");
            touch(520,464);
            touch(417,565);
            timer.Restart();
            while (timer.Elapsed.TotalSeconds < .84) yield return true;
            touch(590,565);
            timer.Restart();
            while (timer.Elapsed.TotalSeconds < .84) yield return true;
            Require(Game.LahmCooldown(LahmCare.CatchWorm,CurrentTime) == 600 && Game.LahmCooldown(LahmCare.Fertilize,CurrentTime) == 900 &&
                Game.LahmBlessing(LahmCare.Water) != 0 && Game.LahmBlessing(LahmCare.CatchWorm) == 0 && Game.LahmBlessing(LahmCare.Fertilize) == 0,
                "independent timers and blessing consumption");
            if (ActivityCenterSession == "lahm-spring-en")
            {
                Loop.Post(() => ResizeHudWindow!(1248, 600));
                for (int i = 0; i < 10; ++i) yield return true;
            }
            Capture("lahm-cooldowns");
            for (int i = 0; i < 12 && Game.LahmGrowthToday < 120; ++i)
            {
                testTime = testTime.AddMinutes(15);
                Require(Game.CareForLahm(LahmCare.Fertilize,CurrentTime,new LahmRoll(100)) > 0, "advance to daily award");
            }
            yield return true;
            Capture("lahm-ready");
            touch(590,565);
            yield return true;
            Capture("lahm-full");
            touch(520,464);
            touch(490,418);
            yield return true;
            Require(EditingObject && Game.LahmPendingItem == id, "daily prize to placement");
            Capture("lahm-preview");
            Key(KeyCode.Escape);
            Require(!EditingObject && Game.CanClaimLahm(LahmPrize.Daily) && Game.InventoryCount(id) == 0, "cancel without consuming the award");
            yield break;
        }

        int savedBalance = int.Parse(File.ReadAllText(receipt));
        Require(Game.CanClaimLahm(LahmPrize.Daily) && Game.BonusCurrency == savedBalance && Game.LahmBlessing(LahmCare.Water) != 0,
            "a cold restart restores the daily reward and unused blessing");
        touch(490,418);
        yield return true;
        Require(EditingObject && Game.LahmPendingItem == id, "select gift again");
        var site = (from x in Enumerable.Range(0, Game.Map.Width)
                    from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x,y)
                    where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null,tile,id,false,false)
                    orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512,450))
                    select tile).First();
        PlaceOnMap(site, keepPlacing:true);
        yield return true;
        Require(Game.GetStructureId(site) == id && Game.InventoryCount(id) == 0 && !EditingObject &&
            Game.LahmPrizeClaimed(LahmPrize.Daily) && Game.BonusCurrency == savedBalance, "daily prize placed once");
        Capture("lahm-placed");
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Key(KeyCode.Tab); Key((KeyCode)'A'); touch(278,394); Key(KeyCode.Right); Key(KeyCode.Return);
        yield return true;
        Capture("lahm-receipt");
        touch(490,418);
        Require(!EditingObject && Game.LahmPrizeClaimed(LahmPrize.Daily), "task book shares daily receipt");
        Key(KeyCode.Escape); Key(KeyCode.Left);
        yield return true;
        Capture("lahm-return");
        Key(KeyCode.Right); Key(KeyCode.Return);
        var start = testTime;
        void Feed(int day, int turns)
        {
            for (int turn = 0; turn < turns; ++turn)
            {
                testTime = start.AddDays(day).AddMinutes(turn * 15);
                Require(Game.CareForLahm(LahmCare.Fertilize, CurrentTime, new LahmRoll(100)) == 10,
                    $"advance day {day}, turn {turn}");
            }
        }
        Feed(1,12);
        int previous = Game.LahmDailyItem;
        testTime = start.AddDays(2);
        Game.OpenLahmSpring(CurrentTime);
        yield return true;
        Capture("lahm-yesterday");
        touch(254, 563);
        yield return true;
        Require(EditingObject && Game.LahmPendingItem == previous, "the entire panel gives priority to yesterday's reward");
        var carried = (from x in Enumerable.Range(0, Game.Map.Width)
                       from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x,y)
                       where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null,tile,previous,false,false)
                       orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512,450))
                       select tile).First();
        PlaceOnMap(carried, keepPlacing:true);
        Require(Game.LahmPreviousItem == 0 && !Game.LahmPrizeClaimed(LahmPrize.Daily), "today is still open");
        yield return true;
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Key(KeyCode.Tab); Key((KeyCode)'A'); touch(278,394); Key(KeyCode.Right); Key(KeyCode.Return);
        for (int d = 2; d <= 6; ++d) Feed(d,11);
        Require(Game.LahmGrowthTotal == 790 && Game.CanClaimLahm(LahmPrize.Climber), "climber is still available");
        Feed(7,5);
        // A draw can run between fixed updates. Publish the simulated week to the input router.
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(Game.LahmFinale && Game.CanClaimLahm(LahmPrize.Tree) && !Game.CanClaimLahm(LahmPrize.Climber), "840 replaces earlier buttons");
        Capture("lahm-finale");
        touch(245,565);
        Require(!EditingObject && Game.LahmGrowthToday == 50, "water button removed");
        touch(513,592);
        yield return true;
        Require(EditingObject && Game.LahmPendingItem == 16343, "the only available prize is the tree");
        Capture("lahm-tree");
        Key(KeyCode.Escape);
    }
}
