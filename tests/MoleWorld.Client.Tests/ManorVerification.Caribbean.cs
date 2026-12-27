using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? CaribbeanSession { get; init; }
    private sealed class FlagRoll : Random
    {
        public override int Next(int maxValue) => 98;
    }

    private IEnumerable<bool> VerifyCaribbean(bool second)
    {
        double nativeTime = 1;
        void NativeAccept()
        {
            void Send(InputGamePadButtons b) => UI.HandleGamepadState(new(71, b, default) { Type = InputGamePadType.Xbox }, nativeTime += .05);
            Send(InputGamePadButtons.None);
            Send(InputGamePadButtons.A);
            Send(InputGamePadButtons.None);
            base.OnUpdate(TimeSpan.FromSeconds(.05));
        }
        void SupplySouls(int count)
        {
            int row = Enumerable.Range(0, ManorCoupons.Offers.Count).Single(i => ManorCoupons.Offers[i].RewardId == FarmGame.SeaSoulItemId);
            Game.AddCoupons(100014, count);
            for (int i = 0; i < count; i += 5)
                Require(Game.ExchangeCoupons(row), "Earn sea souls at the Lahm exchange.");
        }
        void OpenFromHome() { Key((KeyCode)'T'); Tap(new(614, 43)); }
        void Port() => Tap(new(414, 289));
        void Advance() => Tap(new(785, 609));
        void Ten() => Tap(new(612, 454));
        void Five() => Tap(new(409, 454));
        void Yes() => Tap(new(605, 471));
        void No() => Tap(new(410, 471));
        void Ok() => Tap(new(515, 471));
        void Close() => Tap(new(889, 101));
        void Scan() { for (int i = 0; i < 17; ++i) base.OnUpdate(TimeSpan.FromSeconds(.25)); }
        void PlacePrize(int id)
        {
            Require(InManor && EditingObject && Game.PlacingCaribbeanPrize && Game.CaribbeanPrizeId == id,
                "Physical treasure should open the gift editor directly.");
            var site = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, id, false, false)
                        orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                        select tile).First();
            int beans = Game.Coins, shells = Game.BonusCurrency;
            PlaceOnMap(site, keepPlacing: true);
            Require(Game.GetStructureId(site) == id && !EditingObject && Game.CaribbeanPrizeId == 0 &&
                Game.Coins == beans && Game.BonusCurrency == shells, "No extra payment or automatic follow-up for a treasure.");
        }
        void TakePrize()
        {
            int id = Game.CaribbeanPrizeId, count = Game.CaribbeanPrizeCount;
            int Balance() => id switch { 701 => Game.Coins, 702 => Game.Experience, 705 => Game.RewardTickets,
                712 => Game.SeaSouls, _ => Game.OwnedCount(id) };
            int balance = Balance();
            Tap(new(514, 498));
            if (Game.PlacingCaribbeanPrize) PlacePrize(id);
            Require(Game.CaribbeanPrizeId == 0 && Balance() == balance + count, "Credit the selected treasure exactly once.");
            if (InManor) Key((KeyCode)'T');
            Tap(new(614, 43));
        }

        if (!second) SupplyWarehouseFunds();
        Tap(new(512, 686));
        yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "Enter the home manor for the Red Maple.");
        if (!second)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1, 50_000) && Game.BeginCutFruit() &&
                Game.CompleteCutFruit(3, 500, 3000), "Provision the profile through normal gameplay.");
        }
        OpenFromHome();
        yield return true;
        if (second)
        {
            Require(Game.CaribbeanReached == 1 && Game.CaribbeanPrizeId > 0 && Game.CaribbeanRestSeconds(CurrentTime) > 0,
                "Unclaimed salvage and the stop survived process restart.");
            TakePrize();
            yield return true;
            Capture("caribbean-claimed");
            Advance();
            yield return true;
            Capture("caribbean-maintenance");
            int balance = Game.BonusCurrency;
            No();
            Require(Game.CaribbeanRestSeconds(CurrentTime) > 0 && Game.BonusCurrency == balance, "Decline early departure.");
            Advance();
            int price = Game.CaribbeanDeparturePrice(CurrentTime);
            Yes();
            Require(Game.CaribbeanRestSeconds(CurrentTime) == 0 && Game.BonusCurrency == balance - price, "Pay for early departure.");
            SupplySouls(40);
            yield return true;
            Ten(); Ok();
            Require(Game.CaribbeanMiles==1000, $"Activate the newly funded button, miles {Game.CaribbeanMiles} and souls {Game.SeaSouls}.");
            for (int n = 0; n < 3; ++n) { Advance(); Ten(); Ok(); }
            Require(Game.CaribbeanReached == 2 && Game.CaribbeanDistanceLeft == 3000, "Second port opens after 4000 miles.");
            yield return true;
            Capture("caribbean-next-port");

            // The first port is still open during a stop. Use a known draw to exercise
            // the real cancel prompt independently of earlier randomly chosen prizes.
            Close();
            Require(Game.DiveCaribbean(1, 0, CurrentTime, new FlagRoll()) && Game.CaribbeanPrizeId == 16007,
                "Draw a flag back at the first port.");
            Tap(new(614, 43)); yield return true;
            NativeAccept();
            yield return true;
            Capture("caribbean-flag");
            Require(Game.PlacingCaribbeanPrize, "Controller accepts the restored flag.");
            Key(KeyCode.Escape);
            yield return true;
            Capture("caribbean-discard");
            Key(KeyCode.Escape);
            Require(Game.PlacingCaribbeanPrize && EditingObject, "Declining discard leaves the preview active.");
            PlacePrize(16007);
            yield return true;
            Capture("caribbean-placed");
            int owned = Game.OwnedCount(16007), goldBefore = Game.Coins;
            Require(Game.DiveCaribbean(1, 0, CurrentTime, new FlagRoll()), "Use the third shallow attempt.");
            OpenFromHome(); yield return true;
            Tap(new(512, 499)); yield return true;
            TapEditTool(2); yield return true;
            Tap(new(447, 464));
            Require(InManor && !EditingObject && Game.OwnedCount(16007) == owned && Game.CaribbeanPrizeId == 0 &&
                Game.Coins == goldBefore - 500 && Game.CaribbeanAttempts(1, 0, CurrentTime) == 0,
                "Only the explicit discard button forfeits the draw without refund.");
            Game.ApplyIslandAccountChange(-Game.Coins, -Game.BonusCurrency, 0);
            OpenFromHome(); Port(); yield return true;
            Capture("caribbean-exhausted");
            Tap(new(343, 524)); Tap(new(679, 524)); // Both exhausted.
            Tap(new(513, 524)); yield return true;
            Capture("caribbean-shell-shortage");
            No();
            Require(Game.CaribbeanAttempts(1, 1, CurrentTime) == 1 && Game.CaribbeanPrizeId == 0, "Shortage never consumes an attempt.");
            Tap(new(789, 198));
            Tap(new(559, 351)); Tap(new(343, 523)); yield return true;
            Capture("caribbean-bean-shortage");
            No(); Tap(new(789, 198));
            Advance(); Yes(); yield return true;
            Require(Game.CaribbeanRestSeconds(CurrentTime) > 0, "Shortage keeps the maintenance timer running.");
            Yes(); yield return true;
            Require(InShellStore, "The shortage on an early departure opens the actual shell packs.");
            Capture("caribbean-shell-store");
            Console.WriteLine("PASS Red Maple restart, controller, early departure, second port, decline discard, and placement.");
            yield break;
        }

        Require(Game.CaribbeanStarted && Game.CaribbeanReached == 0 && Game.CaribbeanDistanceLeft == 3000,
            "Begin in the manor, before the first port.");
        Capture("caribbean-map");
        Port(); // A locked port is not an active menu item.
        Tap(new(240, 605)); yield return true;
        Capture("caribbean-rules");
        Tap(new(789, 199));
        Advance(); yield return true;
        Capture("caribbean-empty");
        Ten(); Five();
        Require(Game.CaribbeanMiles == 0 && Game.SeaSouls == 0, "Disabled donations cannot spend souls.");
        Tap(new(512, 522));
        base.OnUpdate(TimeSpan.FromSeconds(5.1));
        Tap(new(512, 674));
        Require(Game.DivineRound == 1, "Open Divination from the donation page.");
        Tap(new(512, 384));
        base.OnUpdate(TimeSpan.FromSeconds(5.1));
        Tap(new(405, 678)); ResolveOptionalDivineGift();
        yield return true;
        Require(Game.SeaSouls == 5, "Divination supplies five sea souls.");
        Capture("caribbean-donate");
        Five();
        Require(Game.CaribbeanMiles == 500 && Game.SeaSouls == 0, "Donate five souls.");
        yield return true;
        Capture("caribbean-receipt");
        Five();
        Require(Game.CaribbeanMiles == 500, "Receipt is a modal.");
        Ok();
        base.OnUpdate(TimeSpan.FromSeconds(1));
        yield return true;
        Capture("caribbean-progress");
        Require(Game.ClaimLeleGift(CurrentTime), "Friend gift adds another five souls.");
        Advance(); Five(); Ok();
        SupplySouls(20);
        for (int n = 0; n < 2; ++n) { Advance(); Ten(); Ok(); }
        Require(Game.CaribbeanReached == 1 && Game.CaribbeanRestSeconds(CurrentTime) == 64800, "First port, 18-hour stop.");
        Port();
        yield return true;
        Capture("caribbean-depths");
        int gold = Game.Coins;
        NativeAccept();
        Require(Game.CaribbeanPrizeId > 0 && Game.Coins == gold - 500 && Game.CaribbeanAttempts(1, 0, CurrentTime) == 2,
            "The focused shallow-search button should charge once.");
        Scan(); TakePrize(); Port();
        int shells = Game.BonusCurrency;
        Tap(new(514, 523)); No();
        Require(Game.BonusCurrency == shells && Game.CaribbeanAttempts(1, 1, CurrentTime) == 2, "Declining a midwater search is free.");
        Tap(new(514, 523)); Yes();
        Require(Game.CaribbeanPrizeId > 0 && Game.BonusCurrency == shells - 5 && Game.CaribbeanAttempts(1, 1, CurrentTime) == 1,
            "Midwater search confirmation.");
        Scan(); TakePrize(); Port();
        Tap(new(678, 523));
        yield return true;
        Capture("caribbean-confirm");
        shells = Game.BonusCurrency;
        Yes();
        Require(Game.CaribbeanPrizeId > 0 && Game.BonusCurrency == shells - 10 && Game.CaribbeanAttempts(1, 2, CurrentTime) == 0,
            "Deep search costs ten shells and consumes one attempt.");
        base.OnUpdate(TimeSpan.FromSeconds(.65)); yield return true;
        Capture("caribbean-radar");
        Tap(new(514, 499));
        Require(Game.CaribbeanPrizeId > 0, "Cannot collect during the scan.");
        Scan(); yield return true;
        Capture("caribbean-treasure");
        Close(); Tap(new(986, 43));
        Require(InManor && Game.CaribbeanPrizeId > 0, "Paid treasure remains pending when leaving the game.");
        Console.WriteLine("PASS Red Maple chart, gift sources, voyage, disabled controls, original depths and radar.");
    }
}
