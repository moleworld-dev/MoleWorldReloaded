using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.UI.Layout;

namespace MoleWorld.Client.Tasks;

internal sealed partial class AliceView
{
    private static void DrawDie(DrawingContext g, int x, int y, int face, bool active)
    {
        ManorHud.Panel(g, new(x - 28, y - 28, 56, 56), active ? Gold : Plum, active ? Color.White : new(236, 210, 205));
        g.Color = face is 1 or 4 ? Red : Plum;
        void Pip(int dx, int dy)
        {
            g.FillRect(x + dx - 4, y + dy - 3, 8, 6);
            g.FillRect(x + dx - 3, y + dy - 4, 6, 8);
        }
        if (face % 2 == 1) Pip(0, 0);
        if (face >= 2) { Pip(15, -15); Pip(-15, 15); }
        if (face >= 4) { Pip(-15, -15); Pip(15, 15); }
        if (face == 6) { Pip(-15, 0); Pip(15, 0); }
    }

    private static void Prize(DrawingContext g, ManorHud hud, ManorContent content, int id, int amount, int x, int y,
        bool compact = false)
    {
        string name = id switch
        {
            701 => "摩尔豆", 702 => "经验", 704 => "超级贝壳", 705 => "占卜券",
            >= 719 and <= 724 => content.Format($"{id - 718}点骰子"),
            _ => ManorCoupons.All.Single(c => c.Id == id).Name
        };
        int half = compact ? 18 : 25;
        if (id >= ManorCoupons.FirstId) content.DrawCoupon(g, id, new(x - half, y - half, half * 2, half * 2));
        else if (id is >= 719 and <= 724) DrawDie(g, x, y, id - 718, true);
        else Sprite(g, content, id switch { 701 => "HudGold", 702 => "QuestXp", 704 => "HudShell", _ => "DivineTicket" },
            x, y, compact ? 43 : 60, half * 2);
        Center(g, hud, $"{content.Text(name)} × {amount}", x, y + (compact ? 34 : 48), 18, 149, Pale);
    }

    private void DrawPage(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game,
        DateTimeOffset now, Screen screen)
    {
        void Copy(string message, int top, int height, int width = 522, int size = 21) =>
            hud.Wrap(g, message, new(406 - width / 2, top, width, height), size, Pale, size + 8, UiHorizontalAlignment.Center);
        void Line(string message, int y, Color color, int width = 520, int size = 22) =>
            Center(g, hud, message, 406, y, size, width, color);
        void Button(string label) => Plaque(g, hud, content, Acknowledge, label);
        switch (screen)
        {
            case Screen.Rules:
                Line("历史活动 · 单机重温", 159, Mint, size: 19);
                Copy("用骰子帮爱丽丝穿过迷宫。走到宝箱所在的格子可以领奖，每次越过终点都能获得一枚勇气之心碎片。", 203, 100);
                Copy("出发后红皇后每20分钟前进一格。被追上会回到起点，红皇后继续前进。每使用5次骰子，爱丽丝需要休息8小时。", 312, 106);
                Copy("重温期间，领取摩乐乐的每日赠礼或占卜奖励可获得一颗随机骰子。每圈的宝箱位置在本机生成。", 433, 104, 505, 19);
                Button("进入仙境");
                break;
            case Screen.Dice:
                int die = SelectedDie(game);
                Line(content.Format($"第 {game.AlicePosition} / 50 格"), 170, Gold);
                Copy("选择一颗骰子，爱丽丝会按点数前进。", 225, 68);
                for (int i = 0; i < 6; i++)
                {
                    int count = game.AliceDice(i + 1);
                    var r = Die(i);
                    if (i + 1 == die) ManorHud.Panel(g, r, Gold, new(143, 60, 88));
                    DrawDie(g, r.X + 45, r.Y + 44, i + 1, count != 0);
                    Center(g, hud, $"× {count}", r.X + 45, r.Y + 98, 22, 84, i + 1 == die ? Gold : Pale);
                }
                Line(notice ?? "每日赠礼和占卜屋都能获得骰子。", 469, Mint, size: 19);
                Plaque(g, hud, content, FindDice, "前往占卜屋");
                Plaque(g, hud, content, UseDie, "使用骰子", enabled: game.AliceDice(die) > 0);
                break;
            case Screen.Exchange:
                Line(game.AliceHasHeart ? "勇气之心已点亮！" : "历史活动 · 单机重温", 157, Mint);
                for (int i = 0; i < AliceBoard.Rewards.Count; ++i)
                {
                    var offer = AliceBoard.Rewards[i];
                    var rect = Offer(i);
                    int x = rect.X + rect.Width / 2;
                    bool heart = offer.Id == AliceBoard.Heart;
                    ManorHud.Panel(g, rect, i == focus ? Gold : Plum, i == focus ? new(255, 222, 143) : Pale);
                    if (heart) Sprite(g, content, "Manor_sprites_object_16130", x, rect.Y + 45, 92, 76);
                    else if (content.Catalog.Icon(offer.Id) is { } icon)
                    {
                        float scale = Math.Min(112f / icon.Source.Width, 74f / icon.Source.Height);
                        int w = (int)(icon.Source.Width * scale), h = (int)(icon.Source.Height * scale);
                        icon.Draw(g, content, new(x - w / 2, rect.Y + 44 - h / 2, w, h));
                    }
                    string name = heart ? "勇气之心" : ManorCatalog.Default.FindItem(offer.Id)!.Name;
                    if (hud.TextWidth(name, 14) > 134)
                        hud.Wrap(g, name, new(x - 67, rect.Y + 80, 134, 36), 13, Plum, 17, UiHorizontalAlignment.Center);
                    else Center(g, hud, name, x, rect.Y + 98, 17, 134, Plum);
                    Center(g, hud, heart && game.AliceHasHeart ? "已点亮" : content.Format($"碎片 × {offer.Cost}"),
                        x, rect.Y + 125, 17, 127, Red);
                }
                Copy(notice ?? "选择装饰后在庄园摆放，确认时扣除碎片。", 551, 86, 491, 19);
                break;
            case Screen.Recycle:
                Line("用多余的骰子兑换奖励", 157, Mint, size: 19);
                for (int i = 0; i < 6; i++)
                {
                    var offer = AliceBoard.Recycle[i];
                    var rect = Recycle(i);
                    int x = rect.X + 83;
                    ManorHud.Panel(g, rect, i == focus ? Gold : Plum, i == focus ? new(143, 60, 88) : new(80, 36, 73));
                    DrawDie(g, x - 38, rect.Y + 36, i + 1, game.AliceDice(i + 1) >= offer.Cost);
                    Center(g, hud, $"{game.AliceDice(i + 1)} / {offer.Cost}", x + 36, rect.Y + 35, 18, 86, Gold);
                    Prize(g, hud, content, offer.Id, offer.Count, x, rect.Y + 86, compact: true);
                }
                Line(notice ?? "选择一种骰子兑换", 574, Gold, 455);
                break;
            case Screen.Rest:
                Copy("每使用5次骰子，爱丽丝需要休息8小时后才能继续前进哦！", 192, 89);
                Line(Time(game.AliceRestLeft(now)), 310, Gold, size: 40);
                content.DrawCoupon(g, AliceBoard.PetalId, new(353, 353, 47, 47));
                Center(g, hud, $"× {game.CouponCount(AliceBoard.PetalId)}", 446, 377, 24, 112, Mint);
                Copy(notice ?? "使用2颗红粉之蕾，可以缩短2小时休息时间。", 425, 98, 488, 20);
                Button("缩短休息时间");
                break;
            case Screen.Treasure:
                Sprite(g, content, "CaribbeanBox3", 406, 226, 122, 103);
                var rewards = game.AliceTreasure!;
                for (int i = 0; i < rewards.Count; i++)
                    Prize(g, hud, content, rewards[i].Id, rewards[i].Count, 406 + 169 * (i - 1), 359);
                Button("领取奖励");
                break;
            case Screen.Finished: case Screen.Captured:
                Sprite(g, content, screen == Screen.Finished ? "Manor_sprites_object_16130" : "Manor_sprites_object_16120",
                    406, 278, 175, 174);
                Copy(screen == Screen.Finished ? "获得1枚\"勇气之心\"碎片!" :
                    "糟糕~红桃皇后追上了爱丽丝，爱丽丝被迫回到起点！", 411, 107, 450, 24);
                Button("确定");
                break;
        }
    }
}
