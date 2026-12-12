using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal static class QuestBulletin
{
    internal static readonly Rect Back = new(955, 0, 69, 69);
    internal static readonly Rect Previous = new(6, 306, 58, 157), Next = new(960, 306, 58, 157);
    internal static void CenterLayer(DrawingContext g, ManorContent content, bool previous, bool next)
    {
        Shade(g);
        Controls(g, content, previous, next);
    }

    internal static void Shade(DrawingContext g) => ManorHud.ShadeViewport(g, new(20, 20, 20, 200));

    internal static void Controls(DrawingContext g, ManorContent content, bool previous, bool next, int inset = 0)
    {
        g.SetColorizeImages(false);
        g.DrawImage(content.Picture("QuestClose"), Back.X, Back.Y);
        var arrow = content.Picture("QuestPageArrow");
        if (previous) g.DrawImage(arrow, Previous.X + inset, Previous.Y);
        if (next) g.DrawImageMirror(arrow, new Rect(Next.X - inset, Next.Y, Next.Width, Next.Height), new(0, 0, arrow.Width, arrow.Height), true);
    }
    internal static void Background(DrawingContext g, ManorContent content, bool previous = false, bool next = true, bool embedded = false)
    {
        if (!embedded) CenterLayer(g, content, previous, next);
        g.DrawImage(content.Picture("QuestBulletin"), 80, 75);
    }
    // ActivityBulletinLayer.displayUI places the buttons inside the 864 × 618 board.
    internal static Rect Row(int index) => new(181, (int)Math.Round(75 + 618 * (.20 + index * .105) - 18.5), 195, 37);
    internal static void Button(DrawingContext g, ManorHud hud, ManorContent content, int index, string text, bool selected)
    {
        var r = Row(index);
        g.DrawImage(content.Picture(selected ? "QuestActivitySelected" : "QuestActivityRow"), r.X, r.Y);
        hud.Text(g, text, r.X + (r.Width - hud.TextWidth(text, IpadUi.QuestBottomFontSize)) / 2, r.Y + 6,
            IpadUi.QuestBottomFontSize, ManorHud.Ink);
    }
}
