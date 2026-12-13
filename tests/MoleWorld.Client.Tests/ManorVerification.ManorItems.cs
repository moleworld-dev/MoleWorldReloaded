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
        const int firework = 14952;
        Require(Game.SelectConstruction(firework), "select firework");
        var sites = from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                    let tile = new Tile(x, y) let point = ToScreen(tile)
                    where point.X > 435 && point.X < 655 && point.Y > 430 && point.Y < 570
                    orderby Math.Abs(point.X - 550) + Math.Abs(point.Y - 500)
                    select tile;
        var site = sites.First(t => Game.PlaceConstruction(t, CurrentTime));
        base.OnUpdate(TimeSpan.FromSeconds(10));
        yield return true;
        Tap(ToScreen(site));
        Require(Game.GetStructureId(site) == 0, "tap launches firework");
        base.OnUpdate(TimeSpan.FromSeconds(.95));
        yield return true;
        Capture("firework");

        InputPoint At(int x, int y) => new(Viewport.Transform.LogicalToPixels(x, y));
        void Wheel(int value) => Input.Dispatch(InputEvent.Mouse(new(At(530, 420),
            InputButtonState.Released, InputButtonState.Released, value)));
        void Touch(int id, int x, InputTouchState state) =>
            Input.Dispatch(InputEvent.Touch(new(id, At(x, 410), default, id == 11, state)));
        Wheel(0);
        Wheel(-120);
        Require(ManorZoom == 1 && Game.ExpandSouth(), "only enable zoom after expansion");
        Wheel(-600);
        yield return true;
        Require(ManorZoom is > .68f and < .8f, "wheel zooms out to expanded map");
        Capture("expanded");
        Touch(11, 430, InputTouchState.Pressed);
        Touch(12, 580, InputTouchState.Pressed);
        Touch(12, 690, InputTouchState.Moved);
        Touch(11, 430, InputTouchState.Released);
        Touch(12, 690, InputTouchState.Released);
        yield return true;
        Require(ManorZoom > 1 && InManor, "pinch zoom without a stray tap");
        Capture("pinched");
        Require(Game.SelectConstruction(firework) && Game.PlaceConstruction(site, CurrentTime), "place while zoomed");
        base.OnUpdate(TimeSpan.FromSeconds(10));
        yield return true;
        Tap(MapToScreen(ToScreen(site)));
        Require(Game.GetStructureId(site) == 0, "tap correct tile after pinch");
    }
}
