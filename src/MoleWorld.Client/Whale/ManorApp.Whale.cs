using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private ASpriteSheet? whaleBaby;

    private void DrawWhaleBaby(DrawingContext g, BedView bed, Vector2 foot)
    {
        if (whaleBaby == null)
        {
            using var stream = new MemoryStream(content.Data("WhaleBabyAnimation"),false);
            whaleBaby = ASpriteSheet.Load(stream,content.Picture("WhaleBabySheet"));
        }
        whaleBaby.Draw(g,0,animationTime,foot.X,foot.Y,1,Game.IsFlipped(bed.Tile));
    }

    private Tile? PickWhaleBaby(Vector2 point)
    {
        if (Game.OwnedCount(FarmGame.WhiteWhaleId) == 0) return null;
        var sites = VisibleSites();
        for (int i = sites.Length-1; i>=0; i--)
        {
            var site = sites[i];
            int id = Game.GetStructureId(site.Tile);
            if (Game.GetLand(site.Tile) != LandStage.Ready || content.Catalog.Structure(id,Game.GetUpgradeLevel(site.Tile)) is not {} art) continue;
            var item = ManorCatalog.Default.FindItem(id);
            if (item == null || item.Type == 4) continue;
            float anchor = item.SizeX+item.SizeY > 0 ? (float)item.SizeX/(item.SizeX+item.SizeY) : .5f;
            if (Game.IsFlipped(site.Tile)) anchor = 1-anchor;
            Vector2 foot = site.Foot-camera;
            Rect bounds = new((int)MathF.Round(foot.X-art.Source.Width*anchor),(int)MathF.Round(foot.Y-art.Source.Height),
                art.Source.Width,art.Source.Height);
            if (ManorHud.Inside(bounds,point)) return id == FarmGame.WhiteWhaleId ? site.Tile : null;
        }
        return null;
    }

}
