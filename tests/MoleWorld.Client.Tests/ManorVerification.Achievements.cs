using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool AchievementSession { get; init; }

    private IEnumerable<bool> VerifyAchievements()
    {
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor, "Enter the initial manor.");
        Tap(new(315, 40));
        yield return true;
        Require(!InManor, "Original HUD achievement ribbon opens the medal list.");
        var first = Capture("achievements-locked");
        var balance = (Game.Coins, Game.Experience, Game.BonusCurrency);
        Tap(new(170, 199));
        Require(balance == (Game.Coins, Game.Experience, Game.BonusCurrency), "Selecting a locked badge does not award its reward.");
        Key(KeyCode.Down);
        yield return true;
        Require(!SameAlbumRows(first, Capture("achievements-keyboard")), "Down moves by one original cell.");
        var scale = Render.ScreenScales;
        InputPoint wheelPoint = new(scale.TransX + 510 * scale.ScaleRatioX, scale.TransY + 355 * scale.ScaleRatioY);
        Input.Dispatch(InputEvent.Mouse(new(wheelPoint, InputButtonState.Released, InputButtonState.Released, 0)));
        Input.Dispatch(InputEvent.Mouse(new(wheelPoint, InputButtonState.Released, InputButtonState.Released, 120)));
        yield return true;
        Require(SameAlbumRows(first, Capture("achievements-wheel-return")), "One positive wheel step restores the original rows.");
        Tap(new(976, 40));
        yield return true;
        Require(InManor, "Close from the locked album.");
        // The fixture advances the foreground-play accumulator to the specific threshold in 115_0.dat.
        var medal = ManorAchievements.All.Single(a => a.Type == 16);
        Game.UpdateAchievements(medal.Threshold * 3600);
        Require(Game.AchievementUnlocked(medal.Id) && Game.AchievementIsNew(medal.Id), "The play-time medal unlocked before its row was selected.");
        var earned = (Game.Coins, Game.Experience, Game.BonusCurrency);
        for (int i = 0; Game.AchievementIsNew(medal.Id) && i < 600; i++) yield return true;
        Require(!Game.AchievementIsNew(medal.Id), "The native new-medal board consumes its pending label at presentation.");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < .8) yield return true;
        Capture("achievements-notice");
        Tap(new(100, 280));
        yield return true;
        Require(!InManor, "Tapping the real new-medal board opens the focused list.");
        var active = Capture("achievements-unlocked");
        Require(!SameAlbumRows(first, active), "The notice opened another group and the original unlocked badge.");
        Tap(new(170, 199));
        Require(!Game.AchievementIsNew(medal.Id), "The earned achievement stays read.");
        Tap(new(170, 199));
        Require(earned == (Game.Coins, Game.Experience, Game.BonusCurrency), "Repeated selection preserves the rewarded balance.");
        var scales = Render.ScreenScales;
        InputPoint At(int x, int y) => new(scales.TransX + x * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY);
        Input.Dispatch(InputEvent.Touch(new(5, At(500, 660), default, true, InputTouchState.Pressed)));
        Input.Dispatch(InputEvent.Touch(new(5, At(500, 260), default, true, InputTouchState.Moved)));
        Input.Dispatch(InputEvent.Touch(new(5, At(500, 260), default, true, InputTouchState.Released)));
        yield return true;
        Require(!SameAlbumRows(active, Capture("achievements-dragged")), "Touch drag moves the list.");
        Tap(new(976, 40));
        yield return true;
        Require(InManor, "iPad close item returns to the manor.");
        Console.WriteLine("D3D11 manor achievement ribbon, locked and earned badge art, native touch scrolling, single reward and close passed.");
    }

    private static bool SameAlbumRows(int[] left, int[] right)
    {
        for (int y = 142; y < 600; y++)
            if (!left.AsSpan(y * 1024 + 142, 738).SequenceEqual(right.AsSpan(y * 1024 + 142, 738))) return false;
        return true;
    }
}
