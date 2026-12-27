using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> ResizeIslandWide()
    {
        Loop.Post(() => ResizeHudWindow!(1100, 600));
        for (int frame = 0; frame < 90 && Viewport.Transform.OffsetX == 0; frame++) yield return true;
        yield return true;
    }

    private IEnumerable<bool> VerifyIslandViewport(Action travel)
    {
        using var art = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(32) - Game.Experience), "prepare island departure");
        var seed = new GoldenIslandGame(map, null, Game.Experience, () => CurrentTime.ToUnixTimeSeconds());
        seed.State.Coins = 100_000;
        seed.State.HasCollected = true;
        seed.State.Story = new() { LastQuestChapter = 2 };
        InstallIslandFixture(seed.State);
        travel();
        yield return true;

        var island = ActiveIslandView!;
        Require(island.ShowingMap && PresentedFrameImage.Width == Width, "the island opens in the original 4:3 view");
        Capture("island-map-4x3");
        foreach (bool frame in ResizeIslandWide()) yield return frame;
        int left = Viewport.EnclosingLogicalBounds.X;
        int right = Viewport.EnclosingLogicalBounds.X + Viewport.EnclosingLogicalBounds.Width;
        Require(left < -81 && right > Width + 78 && PresentedFrameImage.Width == right - left,
            "the island presents terrain to the actual wide window edges");

        var probe = new IslandTile(84, 33);
        Vector2 Camera() => probe.Center - island.IslandTileScreen(probe);
        void Sweep(KeyCode horizontal, KeyCode vertical)
        {
            for (int i = 0; i < 25; i++) Key(horizontal);
            for (int i = 0; i < 25; i++) Key(vertical);
        }
        void CheckLimits(int[] bounds)
        {
            Sweep(KeyCode.Left, KeyCode.Up);
            Require(Camera() == new Vector2(bounds[0] - left, bounds[1]), "camera stops at the unlocked north and west coast");
            Sweep(KeyCode.Right, KeyCode.Down);
            Require(Camera() == new Vector2(bounds[2] - right, bounds[3] - Height), "camera stops at the unlocked south and east coast");
        }

        CheckLimits(map.Visible);
        Require(island.IslandTileScreen(probe).Y >= Height, "the southern plot stays beyond the locked view");
        yield return true;
        Capture("island-map-wide-locked", presented: true);
        var lockedCamera = Camera();
        int wallet = Game.BonusCurrency;
        Tap(new(right - 78, 630));
        yield return true;
        Require(InFreeShells && Game.BonusCurrency == wallet, "The free sign on a wide island opens without a credit.");
        Capture("island-free-wide", presented: true);
        Tap(new(right - 66, 100));
        Require(island.ShowingMap && !InManor && Camera() == lockedCamera, "Close the shell page without moving the island camera.");
        Tap(new(right - 78, 718));
        yield return true;
        Require(island.InIslandStore && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "the right-edge hammer opens the full-width store without shrinking or shifting the map");
        Capture("island-store-wide", presented: true);

        Tap(new(right - 159, 131));
        yield return true;
        Require(InStoreCamera && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "the island camera presents the same full-width coastline");
        Capture("island-camera-wide", presented: true);
        Key(KeyCode.Escape);
        Require(island.InIslandStore, "closing the camera returns to the island store");

        Tap(new(right - 323, 131));
        yield return true;
        Require(island.InIslandEdit && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "editing retains the full viewport and the unlocked-coast camera position");
        Capture("island-edit-wide", presented: true);
        Tap(new(left + 80, 718));
        Tap(new(right - 78, 718));
        Require(island.InIslandStore && !island.InIslandEdit, "the window-edge editing controls are clickable");

        Tap(new(left + 96, 376));
        Tap(new(left + 787 * (right - left) / 1024f, 621));
        Require(island.SelectedStoreId != 0, "the last wide category opens the original booster and land shelf");
        yield return true;
        Capture("island-shelf-wide", presented: true);
        Tap(new(1120, 369));
        Require(island.SelectedStoreId == 20203, "the third visible column accepts a pointer click");
        Key(KeyCode.Down);
        Key(KeyCode.Left);
        var expansion = map.Economy.Expansions[0];
        Require(island.SelectedStoreId == expansion.Id, "select the first original land offer");
        Tap(new(left + 266 + (right - left - 1024 - 215) / 4, 683));
        yield return true;
        Require(island.ShowingMap && ReadAccountIsland().Expansion == 1 && PresentedFrameImage.Width == right - left,
            "buying the first expansion returns to the same wide map");

        CheckLimits(expansion.Visible);
        var tile = island.IslandTileScreen(probe);
        Require(tile.Y < Height && tile.X > left && tile.X < right, "the newly unlocked southern plot enters the viewport");
        Tap(tile);
        for (int i = 0; i < 160; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        Require(ReadAccountIsland().Position == probe, "walking to the newly unlocked plot updates the island save");
        yield return true;
        Capture("island-map-wide-idle", presented: true);
        Tap(new(left + 80, 717));
        Require(ActiveIslandView == island && island.ShowingMap, "The hidden friends sign does not handle the wake tap");
        base.OnUpdate(TimeSpan.FromSeconds(.35));
        yield return true;
        Capture("island-map-wide-open", presented: true);
        Tap(new(left + 80, 717));
        yield return true;
        Require(ActiveIslandView == null && !InManor && PresentedFrameImage.Width == right - left,
            "The left-edge friends button opens the full-width directory");
        Capture("island-friends-wide", presented: true);
        Tap(new(left + 70, 717));
        Require(InManor, "The friends return sign leads back to the manor");
        Console.WriteLine("Golden Island viewport passed: 4:3 and wide terrain, edge controls, store, camera, editor, and walkable expansion.");
    }
}
