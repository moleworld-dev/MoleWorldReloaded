using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifySouthExpansion()
    {
        void PanSouth()
        {
            InputPoint At(int y) => new(Viewport.Transform.LogicalToPixels(500, y));
            Input.Dispatch(InputEvent.Mouse(new(At(600), InputButtonState.Pressed, InputButtonState.Released, 0)));
            Input.Dispatch(InputEvent.Mouse(new(At(170), InputButtonState.Pressed, InputButtonState.Released, 0)));
            Input.Dispatch(InputEvent.Mouse(new(At(170), InputButtonState.Released, InputButtonState.Released, 0)));
        }
        Require(InManor, "enter the expansion test from the map");
        Tile reference = new(Game.Map.Spawn.X, 30);
        PanSouth(); yield return true;
        Require(Game.IsWalkBlocked(reference) && ToScreen(reference).Y > Height, "locked south is beyond the original camera boundary");
        int shells = Game.BonusCurrency, coins = Game.Coins;
        Key((KeyCode)'B'); SelectStoreItem(FarmGame.ExpandSouthId);
        yield return true; Capture("south-expansion-counter");
        Tap(new(266, 683));
        yield return true; Capture("south-expansion-confirm");
        Require(!InManor && !Game.SouthExpanded && Game.BonusCurrency == shells, "wait for shell confirmation");
        Tap(new(447, 464));
        Require(InManor && Game.SouthExpanded && Game.Coins == coins && Game.BonusCurrency == shells - 50, "purchase the southern estate once");
        Key((KeyCode)'B'); SelectStoreItem(FarmGame.ExpandSouthId);
        yield return true; Capture("south-expansion-shop");
        Tap(new(266, 683));
        Require(Game.Coins == coins && Game.BonusCurrency == shells - 50, "repeat shop input leaves the wallet intact");
        Key(KeyCode.Escape);
        Require(!InManor, "dismiss the ownership notice without closing the shop");
        Key(KeyCode.Escape);
        Require(InManor, "close the shop before panning into the expansion");
        PanSouth(); yield return true;
        Require(ToScreen(reference).Y < Height - 100, "camera now shows the original southern terrain");
        var target = (from y in Enumerable.Range(29, 4)
                      from x in Enumerable.Range(0, Game.Map.Width)
                      let t = new Tile(x, y)
                      where InMapView(ToScreen(t)) && !Game.IsWalkBlocked(t)
                      orderby Math.Abs(x - reference.X) select t).First();
        var cameraBeforeTap = ManorCameraReference();
        Tap(ToScreen(target));
        Require(InManor && ManorCameraReference() == cameraBeforeTap, "empty ground in the unlocked area leaves the camera in place");
        Capture("south-expansion-visible");
        Require(FarmGame.TryLoad(Game.Map, Game.Save(), CurrentTime, out var loaded) && loaded.SouthExpanded &&
            !loaded.IsWalkBlocked(target) && loaded.BonusCurrency == shells - 50 && !loaded.ExpandSouth(), "save round-trip and one-time purchase");
        Console.WriteLine("D3D11 southern expansion: 50 shells, original camera extension, unlocked terrain and save reload passed.");
    }
}
