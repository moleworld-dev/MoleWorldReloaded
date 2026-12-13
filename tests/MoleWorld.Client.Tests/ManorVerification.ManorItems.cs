using MoleWorld.Simulation;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    internal bool ManorItemsSession { get; init; }

    private IEnumerable<bool> VerifyManorItems()
    {
        frameClockPaused = true;
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) Tap(new(893, 703));
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(InManor, "entered manor");
        Game.ApplyIslandAccountChange(100000, 100, 5674250);
        Require(Game.BuyWildlife(FarmGame.FishId) && Game.BuyWildlife(FarmGame.BirdsId), "activate wildlife");
        base.OnUpdate(TimeSpan.FromSeconds(4));
        yield return true;
        Capture("wildlife");
    }
}
