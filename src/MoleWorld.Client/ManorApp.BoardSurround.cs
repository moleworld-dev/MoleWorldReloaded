using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private bool UsesFixedBoard => !UsesManorMapBackdrop && !(page == Page.Title && title.ShowsCover) &&
        page is not (Page.Shop or Page.FreeShells or Page.Island or Page.Visits or Page.Camera or Page.Divine or Page.LevelUp or Page.WashRoom);

    private void DrawBoardSurround(DrawingContext g, Rect view)
    {
        g.Clear(Color.Black);
        if (board != null) { board.DrawSurround(g, view); return; }
        switch (page)
        {
            case Page.Fishing:
                fishing!.DrawSurround(g, view);
                break;
            case Page.CutFruit:
                cutFruit!.DrawSurround(g, view);
                break;
            case Page.Painting:
                ArcadeBackdrop.Fill(g, view, new(239, 228, 205));
                break;
            case Page.Profile:
            case Page.Studio:
            case Page.Menu:
            case Page.Title:
            case Page.Candy:
                Color background = page switch
                {
                    Page.Candy => new(250, 226, 175),
                    Page.Menu => new(240, 181, 89),
                    Page.Title when title.ActiveHandbook == null => new(240, 181, 89),
                    _ => new(239, 170, 66)
                };
                ArcadeBackdrop.Fill(g, view, background);
                var wood = content.Picture("IpadStoreBack");
                ArcadeBackdrop.Extend(g, wood, new(0, 0, wood.Width, wood.Height),
                    new(0, 0, Width, wood.Height), view);
                if (page == Page.Profile)
                {
                    var strip = content.Picture("IpadStoreBottomStrip");
                    g.DrawImage(strip, view.X, Height - IpadUi.StoreItemsback.Y, view.Width, strip.Height);
                }
                break;
            // The original VIP tutorial is a sequence of posters on an opaque black backing.
        }
    }

}
