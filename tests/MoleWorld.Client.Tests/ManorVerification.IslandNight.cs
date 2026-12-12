using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Client.Scenery;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandNight(Action travel)
    {
        const int moonId = 14511, smallId = 22028, largeId = 22029;
        Directory.CreateDirectory(images);
        static DateTimeOffset At(int hour, int minute, int second = 0)
        {
            var local = new DateTime(2026, 11, 26, hour, minute, second);
            return new(local, TimeZoneInfo.Local.GetUtcOffset(local));
        }

        shopTestTime = At(18, 59, 59);
        using var art = new ManorContent(Resources);
        var map = art.IslandMap;
        using var lightData = JsonDocument.Parse(art.Data("Scenery_night_positions"));
        var lights = ManorNight.ReadLightBindings(lightData.RootElement);
        var seed = new GoldenIslandGame(map, null, IslandStoryLevelXp(29), () => shopTestTime.ToUnixTimeSeconds());
        seed.State.Coins = 100_000;
        seed.State.Potatoes = 300;
        seed.State.HasCollected = true;
        seed.State.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
        seed.State.Decor.Add(new(32021, new(74, 21)));
        var fountain = new PlacedDecor(moonId, new(93, 18));
        var small = new PlacedDecor(smallId, new(96, 14), true);
        var large = new PlacedDecor(largeId, new(86, 15), true);
        seed.State.Decor.AddRange([fountain, small, large]);
        InstallIslandFixture(seed.State, IslandStoryLevelXp(29));
        travel();
        yield return true;
        var view = ActiveIslandView!;
        Require(view.ShowingMap && NightEffectsEnabled, "A daylit island opens with the shared night setting enabled.");

        Vector2 Center(PlacedDecor lamp, int lightIndex)
        {
            var item = seed.Decor(lamp.Id);
            var point = view.IslandTileScreen(lamp.Site);
            float anchor = item.Height / (float)(item.Width + item.Height);
            var bounds = new Rect((int)MathF.Round(point.X - item.PixelsWide * (lamp.Flipped ? 1 - anchor : anchor)),
                (int)point.Y + 15 - item.PixelsHigh, item.PixelsWide, item.PixelsHigh);
            return lights[(lamp.Id, 0)][lightIndex].Center(bounds, lamp.Flipped, anchor, lamp.Id == moonId);
        }

        bool Lighter(int[] frame, int[] before, Vector2 center)
        {
            int x = (int)center.X, y = (int)center.Y;
            return x is >= 0 and < Width && y is >= 0 and < Height && IsLit(frame, x, y, before[y * Width + x]);
        }

        var day = Capture("island-night-day");
        shopTestTime = At(21, 30);
        for (int i = 0; i < 8; i++) { base.OnUpdate(TimeSpan.FromSeconds(.2)); yield return true; }
        var night = Capture("island-night-glows");
        VerifyTerrainShade(day, night, (21, 36, 64));
        var moon = Center(fountain, 0);
        Require(Lighter(night, day, moon), "The moon fountain emits from its original footprint point.");
        Require(Lighter(night, day, Center(small, 0)) && Lighter(night, day, Center(small, 1)) &&
            Lighter(night, day, Center(large, 0)), "Both original lanterns follow their mirrored light offsets.");

        Tap(new(945, 718)); Tap(new(701, 131));
        Require(view.InIslandEdit, "The normal edit route is available at night.");
        Tap(view.IslandObjectScreen(moonId, fountain.Site));
        Require(view.IslandEditSite == fountain.Site, "Select the lit fountain on the map.");
        var store = view.IslandEditTool(3);
        Tap(new(store.X + store.Width / 2, store.Y + store.Height / 2));
        if (ReadAccountIsland().IslandGoods.GetValueOrDefault(moonId) == 0) Tap(new(447, 466));
        Require(ReadAccountIsland().IslandGoods.GetValueOrDefault(moonId) == 1,
            "Storing the lit fountain removes its map placement.");
        Tap(new(946, 718)); Tap(new(964, 100));
        yield return true;
        var stored = Capture("island-night-fountain-stored");
        int x = (int)moon.X, y = (int)moon.Y;
        Require(Changed(night, stored, new Rect(x - 22, y - 22, 44, 44)) > 300 &&
            !Lighter(stored, day, moon) && Lighter(stored, day, Center(large, 0)),
            "A stored fountain leaves no night glow while neighboring lights remain live.");

        Key(KeyCode.Escape); Key(KeyCode.Escape);
        Tap(new(982, 725)); Tap(new(905, 596)); Tap(new(768, 499));
        Require(!NightEffectsEnabled && Storage!.UserData.Read("manor/options.bin") is [2, 0, 15],
            "Turning off the original night setting persists from the title.");
        Key(KeyCode.Escape); Key(KeyCode.Escape);
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        travel();
        yield return true;
        Require(ActiveIslandView?.ShowingMap == true, "The island opens again with the persisted night setting turned off.");
        var disabled = Capture("island-night-setting-off");
        VerifyTerrainShade(day, disabled, (128, 128, 128));
        Console.WriteLine("D3D11 Golden Island night terrain, original mirrored lanterns, fountain storage and setting-off passed.");
    }
}
