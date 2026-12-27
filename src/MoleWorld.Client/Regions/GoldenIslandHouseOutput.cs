using WindEngine.Graphics.Drawing;
using System.Globalization;
using Vector2 = System.Numerics.Vector2;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private sealed record IslandOutput(Vector2 Origin, IslandShopYield Reward, double Start, int Coins, int Shells);
    private readonly List<IslandOutput> islandOutput = [];

    private void PlayHouseOutput(IslandObject house, int coins, int xp)
    {
        // 30002 has a 5 × 5 footprint. GoldSprite and XPSprite anchor at the
        // building sprite's feet, half its length_y above the base, 18px left.
        var origin = new Vector2(new IslandTile(house.X, house.Y).Center.X - 18,
            house.Top + house.Height - 5 * 30 / 2);
        PlayIslandOutput(origin, new(coins, xp, 0));
    }

    private void PlayIslandOutput(Vector2 origin, IslandShopYield reward, int coins = 0, int shells = 0) =>
        islandOutput.Add(new(origin, reward, animation, coins, shells));

    private void DrawIslandOutput(DrawingContext g)
    {
        islandOutput.RemoveAll(output => animation - output.Start >= 3);
        if (islandOutput.Count == 0) return;
        g.PushState();
        g.ColorizeImages = true;
        foreach (var output in islandOutput)
        {
            double elapsed = animation - output.Start;
            var at = output.Origin - camera;
            int x = (int)Math.Round(at.X);
            int y = (int)Math.Round(at.Y - 30 * elapsed);
            int alpha = (int)Math.Round(255 * (1 - elapsed / 3));
            var reward = output.Reward;
            if (output.Coins > 0)
                DrawOutputRow("HudGold", null, -output.Coins, x, y - 30, new Color(229,0,0,alpha), alpha);
            if (output.Shells > 0)
                DrawOutputRow("HudShell", null, -output.Shells, x, y - 60, new Color(229,0,0,alpha), alpha);
            if (reward.Gold > 0)
                DrawOutputRow("HudGold", null, reward.Gold, x, y - (int)(1.2f * IpadUi.FontHeight), new Color(255,240,0,alpha), alpha);
            if (reward.Xp > 0)
                DrawOutputRow("QuestXp", null, reward.Xp, x, y, new Color(0,255,255,alpha), alpha);
            if (reward.Popularity > 0)
            {
                LoadShopArt();
                DrawOutputRow("GoldenShopAtlas", shopFrames["star"], reward.Popularity, x,
                    y + (int)(1.3f * IpadUi.FontHeight), new Color(48,197,168,alpha), alpha);
            }
        }
        g.PopState();

        void DrawOutputRow(string sprite, Rect? frame, int amount, int x, int bottom, Color tint, int alpha)
        {
            var icon = content.Picture(sprite);
            var src = frame ?? new Rect(0, 0, icon.Width, icon.Height);
            g.Color = new Color(255,255,255,alpha);
            g.DrawImage(icon, new Rect(x - src.Width / 2, bottom - src.Height, src.Width, src.Height), src);
            g.Color = tint;
            int left = x + 20;
            int top = bottom - (src.Height + IpadUi.FontHeight) / 2;
            var atlas = content.Picture("HudNumbers");
            int w = IpadUi.FontWidth, h = IpadUi.FontHeight, columns = atlas.Width / w;
            foreach (char digit in amount.ToString("+0;-0;0", CultureInfo.InvariantCulture))
            {
                int index = digit - 32;
                g.DrawImage(atlas, new Rect(left,top,w,h), new Rect(index % columns * w,index / columns * h,w,h));
                left += w;
            }
        }
    }
}
