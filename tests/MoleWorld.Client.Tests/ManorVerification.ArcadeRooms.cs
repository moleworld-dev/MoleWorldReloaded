using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? ArcadeRoomSession { get; init; }

    private IEnumerable<bool> VerifyArcadeRoom(bool fromDisk)
    {
        var pond = new Tile(94, 9);
        if (!fromDisk)
        {
            using var art = new ManorContent(Resources);
            var map = ManorScene.Load(art.Data("Manor_home")).Map;
            var fixture = FarmGame.CreateEstate(map, CurrentTime, [new(pond, 6008, 0, 0, 0)]);
            Require(fixture.BeginFishing() && fixture.CompleteFishing(0, 13000), "Prepare an eligible built lake.");
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        var center = ToScreen(pond);
        File.WriteAllText(Path.Combine(runRoot, "arcade-pond.txt"), $"{(int)center.X},{(int)center.Y}");
        if (!fromDisk)
        {
            Tap(ToScreen(pond)); yield return true;
            Require(InArcadeRoom, "The building opens its own panel.");
            Capture("lake-ready");
            Key(KeyCode.Escape); yield return true;
            Require(InManor, $"Closing the room restores the map before the flag click (quest dialog: {InMainQuestDialog}).");
            // The service ribbon overlays the center of this fixture's lake flag.
            Rect fold = ManorHud.UserBoardHandle(folded: false);
            Tap(new(fold.X + fold.Width / 2, fold.Y + fold.Height / 2)); yield return true;
            Rect flag = ArcadeFlagAt(pond);
            Capture("lake-flag-before-click");
            Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2)); yield return true;
            Require(ActiveFishing is { Practice: false },
                $"Touching the floating flag enters the reward round directly (flag: {flag}, manor: {InManor}, quest dialog: {InMainQuestDialog}).");
            Tap(new(980, 40)); base.OnUpdate(TimeSpan.FromSeconds(.03));
            Require(InManor && Game.ArcadeCooldownRemaining(pond, CurrentTime) == 0, "Leaving instructions costs nothing.");
            // Other sessions play the full fishing round. Arrange one known payout to exercise the house controls.
            Require(Game.BeginFishing() && Game.CompleteArcadeRound(5, pond, false, 1, 6, 0, 0, true, CurrentTime), "One settled catch.");
        }
        int xp = Game.Experience, shells = Game.BonusCurrency;
        Require(Game.ArcadeCooldownRemaining(pond, CurrentTime) is > 21590 and <= 21600, "The actual lake has its six-hour cooldown.");
        Tap(ToScreen(pond)); yield return true;
        Require(InArcadeRoom, "A cooling house still opens its original panel.");
        Capture(fromDisk ? "lake-cooldown-reloaded" : "lake-cooldown");
        Tap(new(936, 680)); yield return true;
        Capture(fromDisk ? "lake-payment-reloaded" : "lake-payment");
        Tap(new(610, 463)); yield return true;
        Require(InArcadeRoom && Game.BonusCurrency == shells && Game.ArcadeCooldownRemaining(pond, CurrentTime) > 0, "Cancel retains the balance and timer.");
        if (!fromDisk)
        {
            SetFixtureBalance(Game, shells: 0);
            Tap(new(936, 680)); yield return true;
            Capture("lake-missing-shells");
            Tap(new(974, 40));
            Tap(new(610, 463));
            Require(InArcadeRoom && Game.BonusCurrency == 0 && Game.ArcadeCooldownRemaining(pond, CurrentTime) == 21600,
                "the shortage dialog blocks the side panel and cancel leaves the room and cooldown alone");
            Tap(new(936, 680)); yield return true;
            Tap(new(446, 462)); yield return true;
            Require(InShellStore && ActiveFishing == null && Game.ArcadeCooldownRemaining(pond, CurrentTime) == 21600,
                "the shortage confirmation opens the shell page without starting a challenge");
            for (int i = 0; i < 3 && !InManor; i++) Key(KeyCode.Escape);
            Require(InManor, "the room detaches before opening the shell page");
            SetFixtureBalance(Game, shells: shells);
            Tap(ToScreen(pond)); yield return true;
            Tap(new(790, 681)); yield return true;
            Require(ActiveFishing is { Practice: true }, "The left button starts free practice.");
            Tap(new(980, 40)); base.OnUpdate(TimeSpan.FromSeconds(.03));
            Require(InManor && Game.Experience == xp && Game.BonusCurrency == shells, "Practice returns with the saved reward intact.");
        }
        else
        {
            Key(KeyCode.Right); Key(KeyCode.Return); yield return true;
            Key(KeyCode.Escape); yield return true;
            Require(InArcadeRoom && Game.BonusCurrency == shells, "Keyboard cancel keeps the shell.");
            Tap(new(936, 680)); yield return true;
            Tap(new(446, 462)); yield return true;
            Require(ActiveFishing is { Practice: false } && Game.BonusCurrency == shells - 1 &&
                Game.ArcadeCooldownRemaining(pond, CurrentTime) == 0, "Confirming spends one shell and starts the paid mode.");
            Tap(new(980, 40)); base.OnUpdate(TimeSpan.FromSeconds(.03));
            Tap(ToScreen(pond)); yield return true;
            Require(InArcadeRoom && Game.Experience == xp && Game.BonusCurrency == shells - 1, "Returning early never consumes a second shell.");
            Capture("lake-after-reset");
        }
        Console.WriteLine($"Windows D3D11 lake, reward flag, cooldown and {(fromDisk ? "paid reset after process restart" : "free practice and cancel")} passed.");
    }
}
