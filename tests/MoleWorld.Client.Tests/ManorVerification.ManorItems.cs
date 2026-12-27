using MoleWorld.Simulation;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    internal bool ManorItemsSession { get; init; }
    internal override int? WildlifeSeed => ManorItemsSession ? 3161 : null;

    private void VerifyRiverPaths()
    {
        using var art = new MoleWorld.Client.ManorContent(Resources);
        using var data = System.Text.Json.JsonDocument.Parse(art.Data("Scenery_fish_paths"));
        foreach (var row in data.RootElement.EnumerateArray())
        {
            var path = new MoleWorld.Client.Scenery.ManorScenery.RiverPath(row);
            for (int i = 0; i < path.Length; i++)
            {
                var start = path[i].Position;
                var end = path[(i + 1) % path.Length].Position;
                Require(System.Numerics.Vector2.Distance(path.Heading(i), System.Numerics.Vector2.Normalize(end - start)) < .0001f,
                    "Use the incoming direction for the end of a leg.");
                for (int step = 0; step <= 10; step++)
                {
                    float t = step / 10f;
                    var expected = System.Numerics.Vector2.Lerp(start, end, t);
                    Require(System.Numerics.Vector2.Distance(expected, path.Position(i, t)) < .001f,
                        "The path matches the source river including the wrap segment.");
                }
            }
        }
    }

    private IEnumerable<bool> VerifyManorItems()
    {
        VerifyRiverPaths();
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
        yield return true;
        Capture("store-unit-price");
        int balance = Game.Coins;
        Tap(new(266, 683));
        Require(EditingObject && Game.Coins == balance, "start placement without prepayment");
        var first = (from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                     let tile = new Tile(x, y) let p = ToScreen(tile)
                     where p.X > 500 && p.X < 670 && p.Y > 400 && p.Y < 555 &&
                         Game.CanPreviewPlacement(null, tile, flag, false, false) &&
                         Game.CanPreviewPlacement(null, FarmMap.Neighbor(FarmMap.Neighbor(tile, 1, -1), 1, -1), flag, false, false)
                     select tile).First();
        Tap(ToScreen(FarmMap.Neighbor(first, 1, -1)));
        Require(PreviewTile == first && Game.Coins == balance, "a two-cell decoration centers its footprint on the tap");
        Tap(ToScreen(first) - new System.Numerics.Vector2(0, 65));
        Require(PreviewTile != first && Game.Coins == balance, "tapping on the flag above its footprint only repositions it");
        DragBuilding(PreviewTile!.Value, first);
        TapEditTool(0);
        Require(EditingObject && Game.GetStructureId(first) == flag && Game.Coins == balance - 200 &&
            PreviewTile is {} preview && preview != first && Game.CanPreviewPlacement(null, preview, flag, false, false),
            "one purchase suggests a free adjacent site");
        yield return true;
        Capture("next-placement");
        Tap(ToScreen(PreviewTile!.Value));
        Require(EditingObject && Game.OwnedCount(flag) == 2 && Game.Coins == balance - 400,
            "a tap on the suggested footprint confirms a second copy without reopening the shop");
        TapEditTool(2);
        Require(!EditingObject && Game.Coins == balance - 400, "cancel the next draft without charge");
        Key((KeyCode)'H');
        const int wall = 14920;
        var edge = (from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                    let tile = new Tile(x, y) let p = ToScreen(tile)
                    where p.X is > 120 and < 385 && p.Y is > 365 and < 470 &&
                        Game.CanPreviewPlacement(null, tile, wall, false, false) &&
                        Game.CanPreviewPlacement(null, FarmMap.Neighbor(tile, 1, -1), wall, false, false)
                    select tile).First();
        var beyond = FarmMap.Neighbor(edge, 1, -1);
        PanManorTo(edge, new(1000, 420));
        Require(ToScreen(beyond).X > Width, "the preferred neighboring tile starts beyond the screen");
        Tap(new(946, 711));
        SelectStoreItem(wall);
        Tap(new(266, 683));
        PlaceOnMap(edge, keepPlacing: true);
        Require(PreviewTile == beyond && ToScreen(beyond).X == Width / 2 && Game.GetStructureId(edge) == wall &&
            Game.Coins == balance - 470, "continue across a screen edge and center the new draft on the first legal tile");
        yield return true;
        Capture("next-placement-edge");
        TapEditTool(2);
        Key((KeyCode)'H');
        Game.ApplyIslandAccountChange(0, 0, 5674250);
        int shells = Game.BonusCurrency;
        Require(!Game.BuyPet(14157, shells / 75 + 1) && Game.BonusCurrency == shells, "insufficient shells never partially purchase");
        Game.ApplyIslandAccountChange(0, 75, 0);
        Tap(new(946, 711));
        SelectStoreItem(14157);
        yield return true;
        int petBalance = Game.BonusCurrency, petXp = Game.Experience;
        Tap(new(266, 683));
        Require(!InManor && Game.OwnedCount(14157) == 0 && Game.BonusCurrency == petBalance,
            "adopting the gray puppy waits for shell confirmation");
        Tap(new(447, 464));
        Require(InManor && !EditingObject && Game.BonusCurrency == petBalance - 75 && Game.OwnedCount(14157) == 1 &&
            Game.Experience == petXp + 1000 && Game.ActivePets.Any(pet => pet.Id == 14157),
            "one confirmation creates one roaming pet, awards its XP and never opens a ground preview");
        Tap(new(946, 711));
        SelectStoreItem(flag);
        Tap(new(266, 683));
        Require(EditingObject, "another flag is previewed");
        int beforeShortcut = Game.Coins;
        Key((KeyCode)'B');
        Require(!EditingObject && Game.Coins == beforeShortcut, "the shop shortcut discards an unpaid preview");
        SelectStoreItem(FarmGame.FishId);
        yield return true;
        Capture("store-fish");
        int xp = Game.Experience;
        balance = Game.Coins;
        shells = Game.BonusCurrency;
        var layout = Game.LayoutRevision;
        Tap(new(266, 683));
        Require(InManor && !EditingObject && Game.OwnedCount(FarmGame.FishId) == 1 && Game.Coins == balance - 500,
            $"fish go directly to the rivers, manor {InManor}, preview {EditingObject}, owned {Game.OwnedCount(FarmGame.FishId)}, " +
            $"coins {balance} -> {Game.Coins}, {Game.Status}");
        Tap(new(946, 711));
        SelectStoreItem(FarmGame.FishId);
        Tap(new(266, 683));
        yield return true;
        Require(!InManor && Game.Coins == balance - 500 && Game.InventoryCount(FarmGame.FishId) == 0 &&
            Game.OwnedCount(FarmGame.FishId) == 1, "buying the same wildlife twice is blocked before payment");
        Capture("store-fish-owned");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Tap(new(946, 711));
        SelectStoreItem(FarmGame.BirdsId);
        Tap(new(266, 683));
        Require(!InManor && Game.BonusCurrency == shells && Game.OwnedCount(FarmGame.BirdsId) == 0, "birds require shell confirmation");
        Tap(new(447, 464));
        Require(InManor && !EditingObject && Game.OwnedCount(FarmGame.BirdsId) == 1 && Game.BonusCurrency == shells - 15 &&
            Game.Experience == xp && Game.LayoutRevision == layout,
            $"Birds must not place or award XP. Manor={InManor}, draft={EditingObject}, owned={Game.OwnedCount(FarmGame.BirdsId)}, " +
            $"shells {shells}->{Game.BonusCurrency}, XP {xp}->{Game.Experience}, layout {layout}->{Game.LayoutRevision}; {Game.Status}");
        yield return true;
        base.OnUpdate(TimeSpan.FromSeconds(4));
        yield return true;
        // This seed starts a red fish upstream in the visible eastern river. Check the actual water
        // pixels on two frames so that a persisted flag without a moving sprite cannot pass.
        float RedFishY(int[] frame)
        {
            int pixels = 0, sum = 0;
            for (int y = 140; y < 220; y++)
            for (int x = 612; x < 664; x++)
            {
                int c = frame[y * Width + x];
                if ((c & 255) < 110 || (c >> 8 & 255) > 60 || (c >> 16 & 255) > 60) continue;
                sum += y;
                pixels++;
            }
            Require(pixels > 28, $"a red fish is swimming in the eastern river ({pixels} red pixels)");
            return (float)sum / pixels;
        }
        float firstY = RedFishY(Capture("wildlife"));
        base.OnUpdate(TimeSpan.FromSeconds(1));
        yield return true;
        float secondY = RedFishY(Capture("wildlife-upstream"));
        Require(firstY - secondY is > 25 and < 45, $"river fish follows the bend at the original speed, Y {firstY} -> {secondY}");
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
        Require(Render.RenderTargets.Statistics is { InUse: 0, Idle: > 0 }, "Zoom releases its target after drawing.");
        Touch(11, 430, InputTouchState.Pressed);
        Touch(12, 580, InputTouchState.Pressed);
        Touch(12, 690, InputTouchState.Moved);
        Touch(11, 430, InputTouchState.Released);
        Touch(12, 690, InputTouchState.Released);
        yield return true;
        Require(ManorZoom > 1 && InManor, "pinch zoom without a stray tap");
        Capture("pinched");
        Require(Render.RenderTargets.Statistics.InUse == 0, "Pinch does not retain an active pool lease.");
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
