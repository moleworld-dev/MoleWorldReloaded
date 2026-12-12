using WindEngine.Graphics.Drawing;
using System.Globalization;
using WindEngine;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView
{
    // UserInfoLayer.init, iPad. The lower plaque overlaps the upper plaque by eight pixels.
    private static readonly Rect PraisePlaque = new(IpadUi.Userinfo.X,
        768 - IpadUi.Userinfo.Y + 148 - 8, 165, 49);
    private static readonly int PraiseCenterX = PraisePlaque.X + (PraisePlaque.Width + 1) / 2;
    private static readonly int PraiseCenterY = PraisePlaque.Y + (PraisePlaque.Height + 1) / 2 + 4;
    private static readonly Rect PraiseHeart = new(PraiseCenterX - 40 - 23, PraiseCenterY - 29, 45, 57);

    private void DrawPraiseBoard(DrawingContext g, ManorContent content, DateTimeOffset now)
    {
        g.PushState();
        g.Translate(controlsViewport.X, controlsViewport.Y);
        g.DrawImage(content.Picture("HudWorkerBoard"), PraisePlaque.X, PraisePlaque.Y);
        var heart = content.Picture("ProfileLike");
        bool available = praises.CanPraise(guest, now);
        int w = available ? heart.Width : (int)Math.Round(heart.Width * .8);
        int h = available ? heart.Height : (int)Math.Round(heart.Height * .8);
        g.DrawImage(heart, PraiseCenterX - 40 - w / 2, PraiseCenterY - h / 2, w, h);

        var numbers = content.Picture("HudNumbers");
        string count = praises.Count(guest).ToString(CultureInfo.InvariantCulture);
        for (int i = 0; i < count.Length; i++)
        {
            int glyph = count[i] - 32;
            int x = PraiseCenterX + (int)Math.Round(i * 19.2);
            g.DrawImage(numbers, new Rect(x, PraiseCenterY - 12, 19, 24), new Rect(glyph % 16 * 16, glyph / 16 * 20, 16, 20));
        }
        g.PopState();
    }
}
