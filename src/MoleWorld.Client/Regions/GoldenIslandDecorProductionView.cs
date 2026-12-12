using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    internal Rect? DecorProductionFlagBounds(IslandEditTarget target)
    {
        var decor = game.State.Decor.Find(d => d.Id == target.Id && d.Site == target.Site);
        return decor != null && game.DecorProduction(decor, Now()) is { RemainingSeconds: 0 }
            ? DecorProductionFlag(DecorImage(decor.Id, decor.Site, decor.Flipped))
            : null;
    }

    private IEnumerable<IslandEditImage> ReadyDecorProduction(long now)
    {
        foreach (var decor in game.State.Decor)
            if (game.DecorProduction(decor, now) is { RemainingSeconds: 0 })
                yield return DecorImage(decor.Id, decor.Site, decor.Flipped);
    }

    private Rect DecorProductionFlag(IslandEditImage image)
    {
        if (islandPets.TryGetValue(image.Target, out var pet)) return IslandPetFlag(image.Target, pet);
        var body = image.Bounds(image.Target.Site, image.Flipped);
        var icon = content.Picture("HudExperience");
        // The original iPad NpcPrompt hangs 15 pixels above the sprite and bobs by 3 pixels.
        double bob = 3 * (1 - Math.Abs(animation % .8 / .4 - 1));
        int x = (int)Math.Round(body.X + body.Width * .5f - camera.X);
        int bottom = (int)Math.Round(body.Y - 15 - camera.Y - bob);
        return new(x - icon.Width / 2, bottom - icon.Height, icon.Width, icon.Height);
    }

    private void DrawDecorProductionFlags(DrawingContext g, long now)
    {
        if (IsPlacingOnIsland) return;
        var icon = content.Picture("HudExperience");
        foreach (var image in ReadyDecorProduction(now).OrderBy(image => image.Depth))
        {
            var badge = DecorProductionFlag(image);
            if (badge.Intersects(Viewport)) g.DrawImage(icon, badge.X, badge.Y);
        }
    }

    private bool TapDecorProductionFlag(Vector2 click, long now)
    {
        IslandEditImage? top = null;
        foreach (var image in ReadyDecorProduction(now))
            if (image.Depth >= (top?.Depth ?? float.MinValue) && ManorHud.Inside(DecorProductionFlag(image), click))
                top = image;
        return top is {} target && CollectDecorProduction(target, now);
    }

    private bool TapDecorBody(Vector2 world, long now, float otherDepth)
    {
        IslandEditImage? top = null;
        foreach (var image in MapEditImages())
        {
            if (image.Road || image.Depth < otherDepth || islandPets.ContainsKey(image.Target) ||
                !ManorHud.Inside(VisibleEditBounds(image, image.Target.Site, image.Flipped), world)) continue;
            top = image;
            otherDepth = image.Depth;
        }

        if (top is not {} target) return false;
        var decor = game.State.Decor.Find(d => d.Id == target.Target.Id && d.Site == target.Target.Site);
        if (decor == null || decor.ConstructionReady > 0 || decor.Id == ShellTreeId) return false;
        var metadata = game.Decor(decor.Id);
        PlayDecorTouch(target);
        if (metadata.GameId == 8)
        {
            OpenWashRoomBuilding(target);
            return true;
        }
        if (decor.Id == GoldenIslandGame.IslandGymId)
        {
            if (!InviteGymWorker(decor)) game.ReportGymStatus();
            return true;
        }
        if (game.DecorProduction(decor, now) is {} output)
        {
            if (output.RemainingSeconds == 0) CollectDecorProduction(target, now);
            return true;
        }
        return metadata.Music != null || metadata.RestPlace > 0 ||
            decorClips!.TryGetValue(decor.Id, out var clip) && clip.TouchAction.HasValue;
    }

    private bool CollectDecorProduction(IslandEditImage image, long now)
    {
        if (game.CollectDecorProduction(image.Target, now) is not {} reward) return false;
        var origin = islandPets.TryGetValue(image.Target, out var pet) ? pet.Walker.Position - new Vector2(0, 40) :
            image.Target.Site.Center + new Vector2(-18, 15 - 15 * image.Rows);
        PlayIslandOutput(origin, reward);
        playUi(99);
        return true;
    }
}
