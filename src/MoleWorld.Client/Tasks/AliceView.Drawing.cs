using System.Diagnostics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;

namespace MoleWorld.Client.Tasks;

internal sealed partial class AliceView
{
    private static readonly Color Gold = new(255, 228, 114), Pale = new(255, 242, 220),
        Plum = new(76, 28, 64), Red = new(177, 31, 58), Mint = new(128, 248, 224);
    private readonly Stopwatch animation = Stopwatch.StartNew();

    private static void Center(DrawingContext g, ManorHud hud, string text, int x, int y, int size, int width, Color ink)
    {
        while (size > 11 && hud.TextWidth(text, size) > width) size--;
        hud.Text(g, text, x - hud.TextWidth(text, size) / 2, y - hud.LineHeight(size) / 2, size, ink);
    }

    private static void Sprite(DrawingContext g, ManorContent content, string image, int x, int y, int w, int h)
    {
        var art = content.Picture(image);
        float scale = Math.Min((float)w / art.Width, (float)h / art.Height);
        int width = (int)(art.Width * scale), height = (int)(art.Height * scale);
        g.DrawImage(art, x - width / 2, y - height / 2, width, height);
    }

    private static void Plaque(DrawingContext g, ManorHud hud, ManorContent content, Rect r, string text,
        bool highlighted = false, bool enabled = true)
    {
        g.DrawImage(content.Picture("DivineActionBoard"), r.X, r.Y, r.Width, r.Height);
        Center(g, hud, text, r.X + r.Width / 2, r.Y + r.Height / 2 - 1, 23, r.Width - 48,
            !enabled ? new(158, 135, 107) : highlighted ? Red : ManorHud.Brown);
        if (highlighted) Sprite(g, content, "FriendsVisitorStar", r.X + 6, r.Y + r.Height / 2, 35, 35);
    }

    private static string Time(int seconds) => $"{seconds / 3600:00} ∶ {seconds / 60 % 60:00} ∶ {seconds % 60:00}";
    private static (int X, int Y) At(int step)
    {
        var cell = AliceBoard.Route[step];
        return (-58 + (int)Math.Round(10.55 * cell.X), 709 - (int)Math.Round(7.4 * cell.Y));
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        var screen = Current(game);
        QuestBulletin.Shade(g);
        // The event-only atlas was downloaded separately. The local replay uses the
        // estate's Wonderland objects and the original gift locket as the game board.
        g.DrawImage(content.Activities.Get("LevelGiftBackground"), 6, 18);
        g.DrawImage(content.Picture("QuestClose"), Close.X, Close.Y);
        string title = screen switch
        {
            Screen.Rules => "活动规则", Screen.Dice => "选择骰子", Screen.Exchange => "兑换宝藏",
            Screen.Recycle => "骰子回收", Screen.Rest => "恢复体力", Screen.Treasure => "迷宫宝箱",
            _ => ActionLabel
        };
        Center(g, hud, title, 413, 103, 37, 355, Plum);
        Center(g, hud, title, 413, 100, 37, 355, Gold);
        if (screen == Screen.Maze)
        {
            DrawMaze(g, hud, content, game, now);
            for (int i = 0; i < Actions.Length; i++)
                Plaque(g, hud, content, Choice(i), i == 0 && game.AliceRestLeft(now) > 0 ? "恢复体力" : Actions[i], i == focus);
        }
        else
        {
            DrawPage(g, hud, content, game, now, screen);
            Sprite(g, content, "Manor_sprites_object_16132", 875, 452, 246, 210);
            Sprite(g, content, "Manor_sprites_object_16118", 856, 556, 118, 148);
        }
        Sprite(g, content, "Manor_sprites_object_16130", 874, 176, 114, 136);
        Plaque(g, hud, content, new(754, 220, 235, 64), content.Format($"勇气碎片 × {game.AliceFragments}"));
    }

    private void DrawMaze(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        int lift = (int)Math.Round(3 * Math.Sin(animation.Elapsed.TotalSeconds * 3.5));
        Sprite(g, content, "Manor_sprites_object_16132", 172, 212, 250, 198);
        Sprite(g, content, "Manor_sprites_object_16123", 232, 266, 92, 83);
        Sprite(g, content, "Manor_sprites_object_16119", 614, 518, 111, 122);
        Center(g, hud, "历史活动 · 单机重温", 415, 146, 18, 258, Pale);
        var square = content.Picture("Manor_sprites_object_16129");
        for (int i = 0; i <= AliceBoard.Finish; i++)
        {
            (int x, int y) = At(i);
            g.DrawImage(square, x - 30, y - 15, 60, 31);
        }
        for (int i = 1; i < AliceBoard.Finish; i++)
        {
            (int x, int y) = At(i);
            if (i % 5 == 0)
            {
                ManorHud.Panel(g, new(x - 12, y - 10, 24, 19), Plum, Gold);
                Center(g, hud, i.ToString(), x, y, 14, 21, Plum);
            }
            else
            {
                g.Color = Plum;
                g.FillRect(x - 4, y - 4, 8, 8);
                g.Color = i <= game.AlicePosition ? Mint : Gold;
                g.FillRect(x - 3, y - 3, 6, 6);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            int index = game.AliceChest(i);
            if (index == 0) continue;
            var (x, y) = At(index);
            Sprite(g, content, "CaribbeanBox3", x, y - 10, 36, 34);
        }
        var finish = At(AliceBoard.Finish);
        Sprite(g, content, "Manor_sprites_object_16130", finish.X, finish.Y - 29 + lift, 58, 70);
        var start = At(0);
        var player = At(game.AlicePosition);
        var queen = At(game.AliceQueen);
        if (game.AlicePatrolDeadline == 0)
        {
            queen = (start.X - 82, start.Y + 4);
            Center(g, hud, "Zzz…", queen.X - 52, queen.Y - 41, 17, 54, Gold);
        }
        Sprite(g, content, "Manor_sprites_object_16120", queen.X, queen.Y - 28, 66, 70);
        Sprite(g, content, "Manor_sprites_object_16118", player.X, player.Y - 30 + lift, 62, 75);
        Center(g, hud, content.Format($"第 {game.AlicePosition} / 50 格"), 307, 594, 23, 201, Gold);
        Center(g, hud, content.Format($"行动 {game.AliceMoves} / 5"), 519, 594, 23, 191, Gold);
        string wait = game.AlicePatrolDeadline == 0 ? "出发后红皇后开始巡逻" :
            content.Format($"红皇后前进倒计时 {Time(game.AlicePatrolLeft(now))}");
        Center(g, hud, wait, 413, 639, 18, 383, Pale);
    }
}
