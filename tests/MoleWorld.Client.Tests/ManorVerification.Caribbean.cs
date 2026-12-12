using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? CaribbeanSession { get; init; }

    private IEnumerable<bool> VerifyCaribbean(bool second)
    {
        double nativeTime=1;
        void NativeAccept()
        {
            void Send(InputGamePadButtons b) => UI.HandleGamepadState(new(71,b,default){Type=InputGamePadType.Xbox},nativeTime+=.05);
            Send(InputGamePadButtons.None);
            Send(InputGamePadButtons.A);
            Send(InputGamePadButtons.None);
            base.OnUpdate(TimeSpan.FromSeconds(.05));
        }
        if (!second) SupplyWarehouseFunds();
        Tap(new(512,686));
        yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor,"Could not enter the home manor for the Red Maple.");
        if (!second)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1,50_000) && Game.BeginCutFruit() &&
                Game.CompleteCutFruit(3,500,3000),"Could not provision the profile through normal gameplay.");
        }
        Key((KeyCode)'T');
        Tap(new(614,43));
        yield return true;
        if (second)
        {
            Require(Game.CaribbeanReached==2 && Game.CaribbeanPrizeId>0 && Game.CaribbeanRestSeconds(CurrentTime)>0,
                "Paid unclaimed salvage or the next port disappeared on restart.");
            int id=Game.CaribbeanPrizeId,n=Game.CaribbeanPrizeCount;
            int Balance()=>id switch {701=>Game.Coins,702=>Game.Experience,705=>Game.RewardTickets,712=>Game.SeaSouls,
                _=>FarmGame.IsManorPet(ManorCatalog.Default.FindItem(id)) ? Game.OwnedCount(id) : Game.InventoryCount(id)};
            int balance=Balance();
            NativeAccept();
            Require(Game.CaribbeanPrizeId==0 && Balance()==balance+n,"The focused native claim button did not credit the original reward type.");
            yield return true;
            Capture("caribbean-claimed");
            Tap(new(889,101));
            Tap(new(550,486)); Tap(new(766,486));
            Require(Game.CaribbeanRestSeconds(CurrentTime)==0,"The confirmation button could not pay for early departure.");
            Require(Game.BeginDivine(CurrentTime) && Game.ClaimDivine() && Game.BeginDivine(CurrentTime) && Game.ClaimDivine(),
                "Two more divination prizes could not provision the third port.");
            // Return to Travel, reopen the journal with a fresh controller focus.
            Tap(new(889,101));
            yield return true;
            Tap(new(614,43));
            yield return true;
            Tap(new(766,486));
            Require(Game.CaribbeanReached==3,"The ten-soul button could not advance the ship after reopening the journal.");
            Tap(new(889,101));
            Tap(new(986,43));
            Require(InManor,"Controller B could not leave the activity and travel journal.");
            Console.WriteLine("D3D11 Caribbean: pending reward, wallet and 18-hour stop survived process restart.");
            yield break;
        }
        Require(Game.CaribbeanReached==1,"Travel atlas did not enter the first Caribbean port.");
        MatchScreenArt(Capture("caribbean-map"),"CaribbeanShip",595,194,9);
        Tap(new(751,98));
        yield return true;
        MatchScreenArt(Capture("caribbean-rules"),"CaribbeanRulesTitle",470,175,9);
        Tap(new(889,101));
        Tap(new(196,559));
        base.OnUpdate(TimeSpan.FromSeconds(5.1)); // The first-visit guide blocks the draw button.
        Tap(new(512,674));
        Require(Game.DivineRound == 1, "The chart opens the divination room.");
        Tap(new(512,384));
        Require(DivineIsAnimating, "The crystal starts a reveal from the chart.");
        base.OnUpdate(TimeSpan.FromSeconds(5.1));
        Tap(new(405,678)); Tap(new(405,678));
        Require(Game.SeaSouls==5,"Divination did not supply sea souls and return to the chart.");
        Tap(new(550,486));
        Require(Game.CaribbeanMiles==500 && Game.SeaSouls==0,"Five soul donation failed in the window.");
        Require(Game.ClaimLeleGift(CurrentTime),"Friend gift could not supply the other five sea souls.");
        Tap(new(550,486));
        Require(Game.CaribbeanReached==2 && Game.CaribbeanRestSeconds(CurrentTime)==64800,"Second site or maintenance timer failed.");
        Tap(new(687,260));
        Tap(new(752,550));
        yield return true;
        Capture("caribbean-depths");
        int gold=Game.Coins;
        NativeAccept();
        Require(Game.CaribbeanPrizeId>0 && Game.Coins==gold-500 && Game.CaribbeanAttempts(2,0,CurrentTime)==2,
            "The focused native shallow-search button failed.");
        for (int i=0;i<17;i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        Tap(new(746,551));
        int moderateFunds=Game.BonusCurrency;
        Tap(new(651,387));
        Tap(new(550,486));
        Require(Game.BonusCurrency==moderateFunds && Game.CaribbeanAttempts(2,1,CurrentTime)==2,"Declining charged for a moderate dive.");
        Tap(new(651,387)); Tap(new(766,486));
        Require(Game.CaribbeanPrizeId>0 && Game.BonusCurrency==moderateFunds-5 && Game.CaribbeanAttempts(2,1,CurrentTime)==1,
            "The moderate-search confirmation could not collect its fee.");
        for (int i=0;i<17;i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        Tap(new(746,551));
        Tap(new(651,446));
        yield return true;
        Capture("caribbean-confirm");
        int shells=Game.BonusCurrency;
        Tap(new(766,486));
        Require(Game.BonusCurrency==shells-10 && Game.CaribbeanPrizeId>0 && Game.CaribbeanAttempts(2,2,CurrentTime)==0,
            "The native modal could not pay for a deep dive at the newly reached port.");
        yield return true;
        MatchScreenArt(Capture("caribbean-radar"),"CaribbeanRadarFront",612,263,9);
        Tap(new(746,551));
        Require(Game.CaribbeanPrizeId>0,"Cargo was collectable before the radar finished.");
        for (int i=0;i<17;i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        yield return true;
        Capture("caribbean-treasure");
        Tap(new(889,101));
        Tap(new(986,43));
        Require(InManor,"Unclaimed treasure should survive leaving the journal.");
        Console.WriteLine("D3D11 Caribbean: original art, port controls, gamepad focus and native payment dialogs passed.");
    }
}
