using MoleWorld.Simulation;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyKite(bool reload, Action<int, int> touch)
    {
        Require(Game.KiteStarted, "second calendar page opens the kite race");
        const int wind = KiteFestival.WindDance;
        void Acknowledge() => touch(520, 464);
        string receipt = Path.Combine(runRoot, "kite-receipt.txt");
        if (!reload)
        {
            Require(Game.CurrentKiteRound is { Team: 0, Remaining: 42600 }, "new race at noon UTC+8");
            Capture("kite-start");
            touch(245, 167);
            yield return true;
            MatchScreenArt(Capture("kite-help"), "TravelConfirm", 459, 438, 9);
            Acknowledge();
            touch(512, 477);
            yield return true;
            int team = Game.CurrentKiteRound.Team;
            Require(team is >= 1 and <= 3 && Game.CurrentKiteRound.Horns == 5, "tap the lucky star");
            Capture("kite-welcome");
            Acknowledge();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (timer.Elapsed.TotalSeconds < .7) yield return true;
            Capture("kite-team");
            int shells = Game.BonusCurrency;
            touch(505, 578);
            yield return true;
            Capture("kite-cheer");
            Acknowledge();
            for (int i = 0; i < 4; ++i) { touch(510, 574); Acknowledge(); }
            int earned = Game.CurrentKiteRound.Contribution;
            Require(earned is >= 5 and <= 50 && Game.CurrentKiteRound is { Horns: 0, NextHorn: 600 } &&
                Game.BonusCurrency == shells, "five free cheers");
            yield return true;
            Capture("kite-empty");
            touch(510, 574);
            yield return true;
            MatchScreenArt(Capture("kite-confirm"), "TravelCancel", 551, 438, 9);
            touch(604, 464);
            Require(Game.BonusCurrency == shells && Game.CurrentKiteRound.Contribution == earned, "declining costs nothing");
            touch(510, 574); touch(440, 464);
            yield return true;
            Acknowledge();
            Require(Game.CurrentKiteRound.Contribution > earned && Game.BonusCurrency == shells - 3, "one confirmed purchase");
            testTime = testTime.AddSeconds(599);
            yield return true;
            Require(Game.CurrentKiteRound.NextHorn == 1, "one second to refill");
            touch(510, 574);
            testTime = testTime.AddSeconds(1);
            yield return true;
            touch(440, 464);
            yield return true;
            Capture("kite-refill-during-confirm");
            Acknowledge();
            Require(Game.BonusCurrency == shells - 3 && Game.CurrentKiteRound.Horns == 1, "stale purchase does not charge");
            touch(767, 165); touch(266, 247); Key(KeyCode.Right);
            yield return true;
            Capture("kite-rank");
            touch(984, 37);
            yield return true;
            touch(771, 580);
            yield return true;
            Require(InCouponCenter, "activity to exchange");
            Capture("kite-exchange");
            touch(978, 43);
            Require(InActivityCenter && Game.CurrentKiteRound.Team == team, "back from exchange without reroll");
            testTime = testTime.AddMinutes(40);
            yield return true;
            touch(511, 577);
            yield return true;
            Require(Game.CurrentKiteRound is { Open: true, Horns: 5 }, "native :50 lock in a long-lived panel");
            Acknowledge();
            touch(984, 37); touch(278, 264);
            yield return true;
            touch(511, 577); Acknowledge();
            Require(Game.CurrentKiteRound.Horns == 4, "reopening checks the absolute end time");
            testTime = new(2026, 1, 1, 23, 50, 0, TimeSpan.FromHours(8));
            yield return true;
            Capture("kite-finished");
            Require(Game.CurrentKiteRound is { Open: false, Results: false }, "ten-minute wait before rewards");
            var round = Game.CurrentKiteRound;
            File.WriteAllText(receipt, $"{round.Team} {round.Contribution} {Game.BonusCurrency}");
            if (ActivityCenterSession == "kite") yield break;
            testTime = testTime.AddMinutes(10);
            yield return true;
        }

        var previous = Game.CurrentKiteRound;
        Require(previous.Results && File.ReadAllText(receipt) == $"{previous.Team} {previous.Contribution} {Game.BonusCurrency}" &&
            previous.Reward > 0 && Game.CouponCount(wind) == 0, "daily result uses saved cheers");
        Capture("kite-results");
        touch(515, 585);
        yield return true;
        MatchScreenArt(Capture("kite-paid"), "TravelConfirm", 459, 438, 9);
        Require(Game.CouponCount(wind) == previous.Reward && Game.CurrentKiteRound.Team == 0, "credit the correct amount once");
        Acknowledge();
        Require(Game.AddCoupons(wind, 40 - previous.Reward), "fund the test exchange up to its exact price");
        Key((KeyCode)'E');
        yield return true;
        Require(InCouponCenter, "keyboard shortcut to the matching exchange");
        Capture("kite-funded");
        int before = Game.BonusCurrency;
        Key(KeyCode.Return);
        yield return true;
        Require(Game.CouponCount(wind) == 0 && Game.InventoryCount(KiteFestival.LeftGate) == 1, "exchange opens at the left gate");
        Acknowledge();
        yield return true;
        Require(EditingObject && Game.SelectedConstructionId == KiteFestival.LeftGate, "redeemed gate preview");
        var site = (from x in Enumerable.Range(0, Game.Map.Width)
                    from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                    where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, KiteFestival.LeftGate, false, false)
                    orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                    select tile).First();
        PlaceOnMap(site, keepPlacing: true);
        Require(Game.GetStructureId(site) == KiteFestival.LeftGate && Game.InventoryCount(KiteFestival.LeftGate) == 0 &&
            Game.BonusCurrency == before && !EditingObject, "free placement consumes only the exchanged gift");
        yield return true;
        Capture("kite-gate");
    }
}
