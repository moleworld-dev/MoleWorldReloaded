using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum MapPromptKind { Output, Game, Tower }
    private readonly Dictionary<(Tile Site, MapPromptKind Kind), (int Id, int Grade, bool Flipped, double Start)> mapPromptClocks = [];

    private double PromptAge(Tile site, MapPromptKind kind)
    {
        var key = (site, kind);
        int id = Game.GetStructureId(site), grade = Game.GetUpgradeLevel(site);
        bool flipped = Game.IsFlipped(site);
        if (!mapPromptClocks.TryGetValue(key, out var clock) || clock.Id != id || clock.Grade != grade || clock.Flipped != flipped)
            mapPromptClocks[key] = clock = (id, grade, flipped, animationTime);
        return animationTime - clock.Start;
    }

    private void PruneMapPrompts(DateTimeOffset now)
    {
        foreach (var (key, clock) in mapPromptClocks)
        {
            bool present = Game.GetStructureId(key.Site) == clock.Id && (key.Kind switch
            {
                MapPromptKind.Game => IsArcadeFlagVisible(key.Site, now),
                MapPromptKind.Output => ShowsOutputFlag(key.Site, now),
                MapPromptKind.Tower => WaterTowerHasPrompt(key.Site, Game.GetWaterTower(now)),
                _ => false
            });
            if (!present) mapPromptClocks.Remove(key);
        }
    }

    private static Rect BottomAnchoredPrompt(Vector2 bottom, Image image, float scale = 1)
    {
        int width = (int)MathF.Round(image.Width * scale), height = (int)MathF.Round(image.Height * scale);
        return new((int)MathF.Round(bottom.X - width * .5f), (int)MathF.Round(bottom.Y) - height, width, height);
    }

    private Rect ObjectPromptBounds(Tile site, Vector2 bottom, Image image, MapPromptKind kind = MapPromptKind.Output, float scale = 1)
    {
        float up = (float)(1 - Math.Abs(PromptAge(site, kind) % .8 / .4 - 1));
        return BottomAnchoredPrompt(bottom - new Vector2(0, 3 * up * scale), image, scale);
    }

    private int OriginalOutputModuleHeight(int id, int stillHeight) => scenery.FirstPlacedModuleHeight(id) ?? (id switch
    {
        // StableAnimation.getFirstAFrameSize (0xF9E58) stops after the first module.
        // These IPA stills combine multiple modules and have no imported idle clip.
        14196 => 86, 14266 => 127, 14292 => 114, 14910 => 128, 14936 => 125, 14947 => 61,
        14948 => 111, 14985 => 63, 14986 => 119, 14987 => 100, 16140 => 72, 16156 => 69,
        16157 => 66, 16185 => 53, 16218 => 75, 16219 => 74, 16220 => 71, 16221 => 77,
        16288 or 16319 => 44, 16415 => 221, FarmGame.WhiteWhaleId => 59,
        _ => stillHeight
    });

    private Rect DecorationOutputPromptBounds(BedView bed, CatalogItem item, ArtRegion? art, Image image)
    {
        var foot = bed.Foot - camera;
        int height = art?.Source.Height ?? 0;
        float x = foot.X;
        float gap = 15;
        if (item.Field("rest_place") == 4 && item.Id != 14183)
            height = OriginalOutputModuleHeight(item.Id, height);
        else if (art is {} frame)
        {
            var body = StructureBounds(frame, foot, BuildingAnchor(item), Game.IsFlipped(bed.Tile));
            x = body.X + body.Width * .5f;
            foot.Y = body.Y + body.Height;
            if (item.Id == 14183) gap = 10;
        }

        // NpcPrompt.initWithObjectTarget:selector:tag:frame: (0x1229C8), iPad offsets with Y down.
        // The parent sprite flips its texture while the prompt remains in the same local coordinates.
        Vector2 offset = item.Id switch
        {
            14196 => new(-16, 0),
            14263 or 14503 => new(0, 25),
            14266 => new(0, 30),
            14292 => new(0, -30),
            14504 => new(6, 10),
            14509 => new(6, -15),
            14510 => new(0, -15),
            14512 => new(-10, -15),
            14525 => new(0, 50),
            16118 or 16218 or 16221 => new(0, -50),
            16121 or 22013 => new(0, -40),
            _ => Vector2.Zero
        };
        float scale = item.Id == 14524 ? 1.2f : 1;
        return ObjectPromptBounds(bed.Tile, new Vector2(x, foot.Y) + (offset - new Vector2(0, height + gap)) * scale,
            image, scale: scale);
    }

    private Rect GameRoomFlagBounds(BedView bed, MapPromptKind kind)
    {
        int id = Game.GetStructureId(bed.Tile);
        var art = content.Catalog.Structure(id, Game.GetUpgradeLevel(bed.Tile));
        Vector2 foot = bed.Foot - camera;
        int height = art?.Source.Height ?? 0;
        var item = ManorCatalog.Default.FindItem(id);
        if (item?.Field("rest_place") == 4)
            height = OriginalOutputModuleHeight(id, height);
        else if (art is {} frame)
        {
            var body = StructureBounds(frame, foot, BuildingAnchor(item), Game.IsFlipped(bed.Tile));
            foot = new(body.X + body.Width * .5f, body.Y + body.Height);
        }
        float up = (float)(1 - Math.Abs(PromptAge(bed.Tile, kind) % 2.4 / 1.2 - 1));
        return BottomAnchoredPrompt(foot - new Vector2(0, .68f * height + 35 * up), content.Picture("ProductionFlag"));
    }

    private void DrawGameRoomFlag(DrawingContext g, Rect bounds, string symbol)
    {
        g.DrawImage(content.Picture("ProductionFlag"), bounds.X, bounds.Y);
        var mark = content.Picture(symbol);
        g.DrawImage(mark, bounds.X + (int)MathF.Round((bounds.Width - mark.Width) * .5f),
            bounds.Y + (int)MathF.Round(.4f * bounds.Height - .5f * mark.Height));
    }
}
