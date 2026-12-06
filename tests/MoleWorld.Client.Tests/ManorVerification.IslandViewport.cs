using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> ResizeIslandWide()
    {
        var scales = Render.ScreenScales;
        Loop.Post(() => ResizeHudWindow!(1100, 600));
        for (int frame = 0; frame < 90 && scales.TransX == 0; frame++) yield return true;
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
        var scales = Render.ScreenScales;
        int left = (int)MathF.Floor(scales.InvMapTouchX(0));
        int right = (int)MathF.Ceiling(scales.InvMapTouchX(scales.Width) - .001f);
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
        Tap(new(right - 78, 718));
        yield return true;
        Require(island.InIslandStore && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "the right-edge hammer opens the centered store without shrinking or shifting the map");
        Capture("island-store-wide", presented: true);

        Tap(new(865, 131));
        yield return true;
        Require(InStoreCamera && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "the island camera presents the same full-width coastline");
        Capture("island-camera-wide", presented: true);
        Key(KeyCode.Escape);
        Require(island.InIslandStore, "closing the camera returns to the island store");

        Tap(new(701, 131));
        yield return true;
        Require(island.InIslandEdit && PresentedFrameImage.Width == right - left && Camera() == lockedCamera,
            "editing retains the full viewport and the unlocked-coast camera position");
        Capture("island-edit-wide", presented: true);
        Tap(new(left + 80, 718));
        Tap(new(right - 78, 718));
        Require(island.InIslandStore && !island.InIslandEdit, "the window-edge editing controls are clickable");

        Tap(new(96, 376));
        Tap(new(787, 621));
        Key(KeyCode.Down);
        Key(KeyCode.Down);
        var expansion = map.Economy.Expansions[0];
        Require(island.SelectedStoreId == expansion.Id, "select the first original land offer");
        Tap(new(266, 683));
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
        Capture("island-map-wide-open", presented: true);
        Tap(new(left + 80, 717));
        Require(InManor, "the left-edge return sign leads back to the manor");
        Console.WriteLine("Golden Island viewport passed: 4:3 and wide terrain, edge controls, store, camera, editor, and walkable expansion.");
    }
}
