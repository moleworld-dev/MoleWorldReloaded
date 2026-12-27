using WindEngine.Input;
using MoleWorld.Simulation;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyGreenRice(bool reload, Action<int,int> touch)
    {
        Require(Game.GreenRiceStarted, "Open the qingtuan event on the main estate.");
        void Reopen()
        {
            if (InMainQuestDialog) Key(KeyCode.Escape);
            Key(KeyCode.Tab); Key((KeyCode)'A'); touch(279, 394); touch(279, 588);
        }
        if (!reload)
        {
            int[] start = Capture("rice-start");
            using var art = new MoleWorld.Client.ManorContent(Resources);
            MatchScreenArt(start, "CouponAtlas", 341, 122, 5, art.CouponRegions["100025"]);
            MatchScreenArt(start, "CouponAtlas", 610, 129, 5, art.CouponRegions["100026"]);
            touch(608,496);
            yield return true;
            Capture("rice-empty");
            touch(520,464);
            touch(725,496);
            yield return true;
            Capture("rice-zero");
            touch(520,464);
            Require(Game.GreenRiceContribution == 0, "Zero is not a donation.");
            Require(Game.AddCoupons(GreenRice.Mugwort,1) && Game.AddCoupons(GreenRice.Dumpling, 9),
                "seed one offline visit coupon and nine dumplings");
            touch(510,592);
            yield return true;
            Require(InCouponCenter && Game.CouponOffers.Last().RewardId == GreenRice.Dumpling, "open the exchange at the matching row");
            Capture("rice-exchange");
            touch(868,673);
            yield return true;
            Require(Game.CouponCount(GreenRice.Mugwort) == 0 && Game.CouponCount(GreenRice.Dumpling) == 10,
                "exactly one dumpling delivered");
            touch(520,464); touch(978,43);
            Require(InActivityCenter, "return to activity bulletin");
            yield return true;
            for (int i = 0; i < 12; ++i) touch(608,496);
            touch(417,496); touch(725,496);
            yield return true;
            Capture("rice-confirm");
            touch(604,464);
            Require(Game.CouponCount(GreenRice.Dumpling) == 10 && Game.GreenRiceContribution == 0,
                "declined donation stays available");
            touch(725,496); touch(440,464);
            Require(Game.CouponCount(GreenRice.Dumpling) == 1 && Game.GreenRiceContribution == 9,
                "clamp to ten and donate nine");
            touch(328,280);
            Require(!EditingObject, "no early prize");
            touch(608,496); touch(725,496); touch(440,464);
            yield return true;
            Require(Game.GreenRiceContribution == 10 && Game.CouponCount(GreenRice.Dumpling) == 0 &&
                !Game.GreenRiceClaimed(0), "first prize unlocked, not yet received");
            Capture("rice-reward");
            touch(780,175);
            yield return true;
            Capture("rice-team");
            touch(250,175);
            touch(328,279);
            yield return true;
            Require(EditingObject && Game.GreenRicePendingItem == 16061, "first personal prize opens in the manor");
            Capture("rice-preview");
            Key(KeyCode.Escape);
            Require(!EditingObject && !Game.GreenRiceClaimed(0) && Game.InventoryCount(16061) == 0,
                "cancellation keeps the unlock");
            yield break;
        }

        Require(Game.GreenRiceContribution == 10 && !Game.GreenRiceClaimed(0), "new process restores the unlocked prize");
        touch(328,280);
        yield return true;
        Require(EditingObject && Game.GreenRicePendingItem == 16061, "select the open prize after a restart");
        var cell = (from x in Enumerable.Range(0, Game.Map.Width)
                    from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                    where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, 16061, false, false)
                    orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512,450))
                    select tile).First();
        int shells = Game.BonusCurrency;
        PlaceOnMap(cell, keepPlacing:true);
        Require(!EditingObject && Game.GreenRiceClaimed(0) && Game.GetStructureId(cell) == 16061 &&
            Game.BonusCurrency == shells && Game.InventoryCount(16061) == 0, "one free decoration");
        yield return true;
        Capture("rice-placed");
        Reopen();
        yield return true;
        Capture("rice-receipt");
        touch(328,280);
        Require(!EditingObject && Game.GreenRiceClaimed(0), "cannot take a second copy from the task book");
        Require(Game.AddCoupons(GreenRice.Dumpling,60) && Game.ContributeGreenRice(60), "fund remaining tiers");
        yield return true;
        Capture("rice-all");
        Console.WriteLine("Green rice donation, placement and receipt shared between the two activity entries.");
    }
}
