using System.Reflection;
using WindEngine.Input;
using MoleWorld.Simulation;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyAlice(bool reload, Action<int, int> touch)
    {
        Require(Game.AliceStarted, "The sixth calendar row enters Wonderland.");
        void Forward() => touch(875, 327);
        void Back() => touch(954, 71);
        void Ok() => touch(396, 580);
        void Die(int face)
        {
            touch(148 + (face - 1) * 98, 350);
            touch(517, 543);
        }
        int Dice() => Enumerable.Range(1, 6).Sum(Game.AliceDice);
        if (reload)
        {
            Require(Game.AliceTreasure is { Count: 3 }, "Restore the exact three pending rewards on the board.");
            int beans = Game.Coins, xp = Game.Experience;
            Capture("alice-restored-chest");
            Ok();
            yield return true;
            Require(Game.Coins == beans + 300 && Game.Experience == xp + 300 && Game.AliceTreasure == null,
                "Claim the stored box once.");
            Ok();
            Require(Game.Coins == beans + 300, "Button below the board cannot re-claim the treasure.");
            Back();
            Key(KeyCode.Escape); Key(KeyCode.Escape);
            Require(InManor, "Exit to the manor.");
            Key(KeyCode.Tab); Key((KeyCode)'A'); touch(279, 394); touch(279, 524);
            yield return true;
            Capture("alice-from-tasks");
            Require(Game.AliceTreasure == null && Game.Coins == beans + 300, "Task book and activity center share progress.");
            Forward();
            yield return true;
            Capture("alice-resumed-dice");
            Back();
            int fragments = Game.AliceFragments;
            touch(875, 414); touch(320, 270);
            yield return true;
            Require(InManor && EditingObject && Game.AlicePendingItem == 16124 && Game.AliceFragments == fragments,
                "Offer opens the estate editor without charging fragments.");
            Capture("alice-rug-preview");
            Key(KeyCode.Escape);
            Require(!EditingObject && Game.AlicePendingItem == 0 && Game.AliceFragments == fragments,
                "Cancelling the gift releases the draft for free.");
            Key(KeyCode.Tab); Key((KeyCode)'A'); touch(279, 394); touch(279, 524);
            touch(875, 414); touch(320, 270);
            yield return true;
            Require(EditingObject && Game.AlicePendingItem == 16124, "Can choose the same rug again.");
            var cell = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, 16124, false, false)
                        orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                        select tile).First();
            PlaceOnMap(cell, keepPlacing: true);
            yield return true;
            Require(!EditingObject && Game.AlicePendingItem == 0 && Game.GetStructureId(cell) == 16124 &&
                Game.AliceFragments == fragments - 1, "Commit exactly one prize and charge exactly once.");
            Capture("alice-rug-placed");
            yield break;
        }

        Capture("alice-rules");
        Ok(); yield return true;
        Capture("alice-maze");
        Forward(); yield return true;
        Capture("alice-empty-dice");
        Die(4);
        Require(Dice() == 0 && Game.AlicePosition == 0, "No free dice on entry.");
        touch(235, 540);
        base.OnUpdate(TimeSpan.FromSeconds(5.1));
        touch(512, 674);
        Require(Game.DivineRound == 1, "Enter Divination directly from the dice panel.");
        touch(512, 384);
        base.OnUpdate(TimeSpan.FromSeconds(5.1));
        touch(405, 678); ResolveOptionalDivineGift();
        yield return true;
        Require(ActivityLeaf == "Bulletin" && Game.DivineRound == 0 && Dice() == 1,
            "A real draw provides one die and restores the same panel.");
        Capture("alice-dice-from-divination");

        // Model a mature inventory in this test estate before exercising the rest of the UI.
        var state = typeof(FarmGame).GetField("alice", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Game)!;
        var inventory = (int[])state.GetType().GetField("Dice")!.GetValue(state)!;
        Array.Fill(inventory, 40);
        // Put the first chest beyond five rolls, so every run exercises the rest panel.
        var chests = (byte[])state.GetType().GetField("Chests")!.GetValue(state)!;
        new byte[] { 32, 37, 41, 48 }.CopyTo(chests, 0);
        state.GetType().GetField("Fragments")!.SetValue(state, 12);
        Game.AddCoupons(AliceBoard.PetalId, 8);
        Back(); touch(875, 414); yield return true;
        Capture("alice-exchange");
        touch(166, 264);
        Require(Game.AliceHasHeart && Game.AliceFragments == 10, "Two fragments light the heart.");
        touch(166, 264);
        Require(Game.AliceFragments == 10, "Cannot pay for an already-lit heart.");
        Back(); touch(875, 497); yield return true;
        Capture("alice-recycle");
        int coins = Game.Coins;
        touch(227, 273);
        Require(Game.Coins == coins + 1000 && Game.AliceDice(1) == 10, "Recycle thirty one-point dice.");
        Back();
        int target = Game.AliceChest(0);
        for (int n = 0; n < 12 && Game.AlicePosition < target; ++n)
        {
            int distance = Math.Min(6, target - Game.AlicePosition);
            int before = Game.AlicePosition;
            Forward();
            if (Game.AliceRestDeadline > 0)
            {
                yield return true;
                Capture("alice-rest");
                for (int i = 0; i < 4; ++i) Ok();
                Require(Game.AliceRestDeadline == 0, "Spend eight petals to resume immediately.");
                Forward();
            }
            Die(distance);
            Require(Game.AlicePosition == before + distance, "Selecting a face advances exactly that many cells.");
        }
        yield return true;
        Require(Game.AliceTreasure != null && Game.AliceChest(0) == 0, "An opened chest is pending collection.");
        Capture("alice-chest");
    }
}
