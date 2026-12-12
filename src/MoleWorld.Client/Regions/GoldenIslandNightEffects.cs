using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Scenery;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private ManorNight? islandNight;
    internal Func<bool>? IsNightEffectsEnabled { get; init; }
    internal Func<ManorNight>? CreateIslandNight { get; init; }

    private DrawingContext BeginIslandWorld(DrawingContext graphics, Rect view, long now)
    {
        // HolidayVillageLayer.showNightVillage uses the shared NightLayer and local-time option.
        int stage = IsNightEffectsEnabled?.Invoke() == true ? ManorNight.Stage(DateTimeOffset.FromUnixTimeSeconds(now)) : -1;
        if (stage >= 0) islandNight ??= CreateIslandNight?.Invoke();
        islandNight?.Begin(stage, animation);
        return islandNight?.Active == true ? islandNight.BeginWorld(view) : graphics;
    }

    private void FinishIslandWorld(DrawingContext graphics, Rect view, Rect terrain, IEnumerable<SceneProp> props, long now)
    {
        if (islandNight?.Active != true) return;
        foreach (var prop in props)
        {
            if (prop.Edit is not {} item || item.ConstructionReady > now || item.Shop?.ConstructionReady > now) continue;
            var bounds = item.Bounds(item.Target.Site, item.Flipped);
            bounds.X -= (int)camera.X;
            bounds.Y -= (int)camera.Y;
            float anchor = item.Rows / (float)(item.Columns + item.Rows);
            var site = item.Target.Site;
            int objectKey = (site.Y * game.Map.Width + site.X) * 2 + (item.Road ? 1 : 0);
            islandNight.RegisterObjectLight(item.Target.Id, 0, bounds, item.Flipped, anchor, objectKey);
        }
        islandNight.Finish(graphics, camera, game.Map.Height, view, terrain);
    }

    public void Dispose()
    {
        islandNight?.Dispose();
        islandNight = null;
    }
}
