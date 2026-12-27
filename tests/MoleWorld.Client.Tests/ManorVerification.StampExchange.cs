using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? StampSession { get; init; }

    private IEnumerable<bool> VerifyStampExchange()
    {
        bool restart=StampSession=="stamp-exchange-reload";
        if (restart) testTime=testTime.AddDays(1);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        void Calendar()
        {
            Key(KeyCode.Tab);
            Key((KeyCode)'A');
            Tap(new(986,384));
        }
        void Shelf() => Tap(new(803,369));
        if (!restart)
        {
            Calendar(); Shelf(); yield return true;
            Tap(new(269,313)); yield return true;
            Require(Game.Footprints==0 && Game.StoredStructures.Count==0,"zero stamps cannot redeem");
            Capture("stamps-insufficient");
            Tap(new(516,463)); Tap(new(833,180)); Tap(new(271,525));
            Require(Game.Footprints==1,"daily stamp from original calendar");
            Tap(new(521,480));
            Tap(new(986,35));
            testTime=testTime.AddDays(1);
            Calendar(); Tap(new(271,525)); Tap(new(521,480)); Shelf(); yield return true;
            Require(Game.Footprints==2 && Game.StampOfferCount==4,"Friday rack and second daily stamp");
            Capture("stamps-friday");
            Tap(new(434,313)); yield return true; Capture("stamps-confirm-pair");
            Tap(new(600,462));
            var pair=Game.StampOfferAt(1);
            Require(Game.Footprints==2 && Game.StoredCount(pair.ItemId)==0 && !Game.ExchangedStampRow(1),"cancel confirmation is free");
            Tap(new(434,313)); Tap(new(445,462)); yield return true;
            Require(InManor && EditingObject && Game.Footprints==0 && Game.StoredCount(pair.ItemId)==2 &&
                    Game.ExchangedStampRow(1),"confirmed pair is safely in stock before moving either item");
            Capture("stamps-gift-placement");
            TapEditTool(2); yield return true;
            Require(!EditingObject && Game.StoredCount(pair.ItemId)==2,"cancel placement retains both gifts");
            Calendar(); Shelf(); Tap(new(434,313)); yield return true;
            Capture("stamps-already-received");
            Tap(new(516,463)); Tap(new(986,35));
        }
        else
        {
            Game.OpenDaily(CurrentTime);
            var pair=Game.StampOfferAt(1);
            Require(Game.ExchangedStampRow(1) && Game.Footprints==0 && Game.StoredCount(pair.ItemId)==2,"new process restores balance, claimed row and unplaced units");
            Key((KeyCode)'B'); Tap(new(512,375)); Tap(new(400,146)); yield return true;
            Capture("stamps-shared-warehouse");
            Tap(new(260,680)); yield return true;
            Require(EditingObject,"warehouse can deploy the gift without a warehouse building");
            var destination=(from y in Enumerable.Range(0,Game.Map.Height)
                             from x in Enumerable.Range(0,Game.Map.Width)
                             let t=new Tile(x,y)
                             where InMapView(ToScreen(t)) && Game.CanPreviewPlacement(null,t,pair.ItemId,false,true)
                             orderby System.Numerics.Vector2.DistanceSquared(ToScreen(t), new(512, 450))
                             select t).First();
            PlaceOnMap(destination, keepPlacing: true); yield return true;
            Require(EditingObject && Game.GetStructureId(destination)==pair.ItemId && Game.StoredCount(pair.ItemId)==1,
                $"placing one copy leaves the other in shared stock (expected {pair.ItemId} at {destination}, found " +
                $"{Game.GetStructureId(destination)}, stock {Game.StoredCount(pair.ItemId)}, editing {EditingObject}, {Game.Status})");
            Capture("stamps-gift-deployed");
            TapEditTool(2);
            Require(!InManor && !EditingObject && Game.StoredCount(pair.ItemId)==1,
                "canceling the second gift returns to inventory without consuming it");
            Key(KeyCode.Escape);
            Require(InManor, "leave inventory before reopening the calendar");
            Calendar(); Shelf(); yield return true;
            testTime=testTime.AddDays(1); yield return true;
            Require(Game.StampOfferCount==8 && Game.StampOfferAt(1).ItemId!=pair.ItemId && !Game.ExchangedStampRow(1),
                "Saturday redraws eight current offers");
            Capture("stamps-weekend");
            Tap(new(833,180)); Tap(new(271,525)); Tap(new(521,480)); Shelf(); Tap(new(269,313)); Tap(new(445,462));
            Require(EditingObject && Game.ExchangedStampRow(0) && Game.Footprints==0,"one new daily stamp buys the first gift");
        }
        Console.WriteLine("D3D11 stamp exchange "+StampSession+" passed.");
    }
}
