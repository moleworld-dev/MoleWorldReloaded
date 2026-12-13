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
        Game.ApplyIslandAccountChange(100000, 100, 0);
        const int flag = 22023;
        Tap(new(946, 711));
        SelectStoreItem(flag);
        Tap(new(425, 610));
        Tap(new(425, 610));
        yield return true;
        Capture("quantity");
        int balance = Game.Coins;
        Tap(new(266, 683));
        Require(EditingObject && Game.Coins == balance, $"order three without prepayment {EditingObject} {balance} -> {Game.Coins} {Game.Status}");
        var first = (from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                     let tile = new Tile(x, y) let p = ToScreen(tile)
                     where p.X > 500 && p.X < 670 && p.Y > 400 && p.Y < 555 &&
                         Game.CanPreviewPlacement(null, tile, flag, false, false) &&
                         Game.CanPreviewPlacement(null, FarmMap.Neighbor(FarmMap.Neighbor(tile, 1, -1), 1, -1), flag, false, false)
                     select tile).First();
        Tap(ToScreen(first));
        TapEditTool(0);
        Require(EditingObject && Game.GetStructureId(first) == flag && Game.Coins == balance - 200, "first of three");
        yield return true;
        Capture("batch");
        TapEditTool(0);
        Require(EditingObject && Game.OwnedCount(flag) == 2 && Game.Coins == balance - 400, "second without reopening shop");
        Tap(new(870, 44));
        Require(!EditingObject && Game.Coins == balance - 400, "unplaced remainder canceled without charge");
        Game.ApplyIslandAccountChange(0, 0, 5674250);
        int shells = Game.BonusCurrency;
        Require(!Game.BuyPet(14157, shells / 75 + 1) && Game.BonusCurrency == shells, "insufficient shells never partially purchase");
        Game.ApplyIslandAccountChange(0, 150, 0);
        Require(Game.BuyPet(14157, 2) && Game.BonusCurrency == shells && Game.OwnedCount(14157) == 2,
            "bulk pet purchase");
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

        const int koala = 14196;
        Require(Game.SelectConstruction(koala), "choose animated koala");
        var tree = sites.First(t => Game.PlaceConstruction(t, CurrentTime));
        base.OnUpdate(TimeSpan.FromSeconds(3.2));
        yield return true;
        var koalaPoint = MapToScreen(ToScreen(tree));
        var before = Capture("koala-a");
        var region = new WindEngine.Rect((int)koalaPoint.X - 52, (int)koalaPoint.Y - 86, 94, 80);
        int changes = 0;
        for (int frame = 1; frame <= 9; frame++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.28));
            yield return true;
            changes = Math.Max(changes, Changed(before, ReadFrame(), region));
        }
        Capture("koala-b");
        Require(changes > 50, $"placed koala has motion without a tap ({changes} at {koalaPoint})");
        Tap(MapToScreen(ToScreen(tree) - new System.Numerics.Vector2(0, 59)));
        Require(PlacedInteractionPlayback(tree).HasValue, "touch upper artwork outside the footprint");
    }
}
