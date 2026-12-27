using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    internal string? FreeShellSession { get; init; }

    private IEnumerable<bool> VerifyFreeShells()
    {
        const string receipt = "offline-shells.txt";
        bool reload = FreeShellSession == "free-shells-reload";
        Tap(new(512, 686));
        base.OnUpdate(TimeSpan.Zero);
        if (InMainQuestDialog) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "Reach the manor before opening the free sign.");
        int wallet = Game.BonusCurrency, gold = Game.Coins, xp = Game.Experience, stamps = Game.Footprints;
        void CheckWallet(int expected)
        {
            Require(Game.BonusCurrency == expected && Game.Coins == gold && Game.Experience == xp &&
                Game.Footprints == stamps && !EditingObject, $"Expected only shells to change to {expected}, got {Game.BonusCurrency}.");
            byte[] bytes = Storage.UserData.Read("manor/home.bin")!;
            Require(FarmGame.TryLoad(Game.Map, bytes, CurrentTime, out var saved) && saved.BonusCurrency == expected,
                "The credit is on disk before leaving the screen.");
        }
        if (reload)
        {
            int previous = int.Parse(File.ReadAllText(Path.Combine(runRoot, receipt)));
            Require(wallet == previous, "Restart cannot lose or replay a grant.");
            Tap(new(944, 630)); Tap(new(884, 594));
            CheckWallet(previous + 3500);
            yield return true;
            Capture("free-resumed");
            yield break;
        }

        Tap(new(944, 630));
        yield return true;
        Require(InFreeShells && Game.BonusCurrency == wallet, "The free sign never grants on entry.");
        int[] first = Capture("free-options");
        MatchScreenArt(first, "StoreFreeShell", 388 - 85, 594 - 70, 6);
        void Touch(int id, int x, int y, InputTouchState phase)
        {
            var at = new InputPoint(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(id, at, default, false, phase)));
        }
        Touch(1, 388, 594, InputTouchState.Pressed);
        Touch(2, 884, 594, InputTouchState.Pressed);
        Touch(2, 884, 594, InputTouchState.Released);
        Require(Game.BonusCurrency == wallet, "A second finger cannot replace the held selection.");
        Touch(1, 388, 594, InputTouchState.Released);
        CheckWallet(wallet += 1000);
        yield return true;
        Capture("free-claimed");
        Touch(3, 884, 594, InputTouchState.Pressed);
        Touch(3, 884, 594, InputTouchState.Invalid);
        Touch(3, 884, 594, InputTouchState.Released);
        CheckWallet(wallet);
        int[] counts = [20, 105, 225, 370, 650, 1000, 1500, 3500];
        for (int i = 0; i < counts.Length; ++i)
        {
            Tap(new(140 + 248 * (i % 4), i < 4 ? 336 : 594));
            CheckWallet(wallet += counts[i]);
        }
        for (int i = 0; i < 4; ++i) Tap(new(884, 594));
        CheckWallet(wallet += 4 * 3500);
        Require(ShowingShellReceipt, "The final reward replaces the previous feedback.");
        Tweens.Update(2.5);
        Require(!ShowingShellReceipt, "The latest receipt expires without replaying a payment.");
        CheckWallet(wallet);
        Tap(new(956, 114));
        Require(InManor, "Return to the map without visiting another screen.");

        Tap(new(946, 711)); Tap(new(928, 376));
        yield return true;
        Require(InFreeShells, "The fifth shop category opens the same free page.");
        CheckWallet(wallet);
        Key(KeyCode.Right); Key(KeyCode.Down); Key(KeyCode.Return);
        CheckWallet(wallet += 1000);
        Key(KeyCode.Escape);
        Require(InManor && !ShowingShellReceipt, "Back cancels in-flight feedback.");
        Tweens.Update(3);
        CheckWallet(wallet);
        Tap(new(946, 711)); Tap(new(783, 142)); Tap(new(800, 145));
        yield return true;
        Require(InShellStore && Game.BonusCurrency == wallet, "Recharge goes to the first pack without payment.");
        Capture("free-vip-entry");
        Key(KeyCode.Return);
        yield return true;
        Require(InShellPurchaseNotice, "Keyboard claim opens an offline receipt.");
        CheckWallet(wallet += 20);
        Capture("free-vip-receipt");
        Key(KeyCode.Return);
        Require(!InShellPurchaseNotice, "Closing a receipt cannot collect twice.");
        CheckWallet(wallet);
        for (int i = 0; i < 7; ++i) Key(KeyCode.Right);
        yield return true;
        Require(SelectedShellOffer?.Id == 8, "Free card follows the seven packs.");
        Capture("free-store-link");
        Key(KeyCode.Return);
        Require(InFreeShells, "The eighth card opens the free page.");
        CheckWallet(wallet);
        File.WriteAllText(Path.Combine(runRoot, receipt), wallet.ToString());
        Console.WriteLine("Free shells: eight amounts, repeated taps, touch capture, keyboard, recharge and immediate save passed.");
    }
}
