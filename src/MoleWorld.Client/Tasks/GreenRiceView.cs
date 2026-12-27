using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

internal sealed class GreenRiceView : FestivalReplay
{
    private static readonly Rect Personal = new(164, 155, 174, 50), Team = new(686, 155, 174, 50);
    private static readonly Rect Minus = new(391, 470, 52, 52), Plus = new(582, 470, 52, 52);
    private static readonly Rect Send = new(660, 466, 155, 58), Exchange = new(406, 565, 212, 60);
    private static readonly Color Green = new(25, 88, 43), Deep = new(104, 43, 11), Red = new(166, 30, 24);
    private bool team;
    private int quantity;

    private static Rect Reward(int index) => new(277 + 110 * index, 234, 102, 126);
    internal override object ControlState(FarmGame game) =>
        (team, quantity, Prompt, game.GreenRiceContribution, game.CouponCount(GreenRice.Dumpling), game.Revision);

    private void Adjust(FarmGame game, int delta)
    {
        int available = game.CouponCount(GreenRice.Dumpling);
        if (available == 0 && delta > 0) Notice("你当前没有青团哦！");
        quantity = (int)Math.Clamp((long)quantity + delta, 0L, available);
    }

    private void Contribute()
    {
        if (quantity < 1) { Notice("小摩尔你所贡献的青团不能为0哦！点击加号按钮增加吧！"); return; }
        int count = quantity;
        Confirm("小摩尔确定要贡献这些青团吗？", (game, _) =>
        {
            if (game.ContributeGreenRice(count)) quantity = 0;
        });
    }

    private static bool CanTake(FarmGame game, int index) => !game.GreenRiceClaimed(index) &&
        game.GreenRiceContribution >= GreenRice.Prizes[index].Required;

    private static QuestBookAction Take(FarmGame game, int index, Action close)
    {
        if (!game.BeginGreenRicePlacement(index)) return QuestBookAction.None;
        close();
        return QuestBookAction.PlaceGift;
    }

    private void TeamReward(FarmGame game)
    {
        if (game.GreenRiceClaimed(5) || game.GreenRiceTeamTotal < GreenRice.TeamGoal) return;
        Notice("你为团体做出了卓越贡献，恭喜你获得10贝壳！", (estate, _) => estate.ClaimGreenRiceTeamPrize());
    }

    internal override IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Action close)
    {
        if (Prompt != null) yield break;
        yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
        yield return QuestControl.Command(Personal, "个人目标", () => team = false);
        yield return QuestControl.Command(Team, "团体目标", () => team = true);
        if (team)
        {
            if (!game.GreenRiceClaimed(5) && game.GreenRiceTeamTotal >= GreenRice.TeamGoal)
                yield return QuestControl.Command(Exchange, "领取奖励", () => TeamReward(game));
            yield break;
        }
        yield return QuestControl.Command(Minus, "减少", () => Adjust(game, -1));
        yield return QuestControl.Command(Plus, "增加", () => Adjust(game, 1));
        yield return QuestControl.Command(Send, "贡献青团", Contribute);
        yield return new(Exchange, "拉姆家园", () => QuestBookAction.OpenGreenRiceExchange);
        for (int i = 0; i < GreenRice.Prizes.Count; ++i)
        {
            if (!CanTake(game, i)) continue;
            int index = i;
            yield return new(Reward(i), ManorCatalog.Default.FindItem(GreenRice.Prizes[i].ItemId)!.Name,
                () => Take(game, index, close));
        }
    }

    internal override QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, Action close)
    {
        if (Prompt != null) return QuestBookAction.None;
        if (key is KeyCode.Back or KeyCode.Escape or KeyCode.Tab) close();
        else if (key == KeyCode.Left) team = false;
        else if (key == KeyCode.Right) team = true;
        else if (team && key is KeyCode.Return or KeyCode.Space) TeamReward(game);
        else if (!team)
        {
            if (key is KeyCode.Up or KeyCode.Down) Adjust(game, key == KeyCode.Up ? 1 : -1);
            else if (key == (KeyCode)'E') return QuestBookAction.OpenGreenRiceExchange;
            else if (key is KeyCode.Return or KeyCode.Space)
            {
                if (quantity == 0)
                    for (int i = 0; i < GreenRice.Prizes.Count; ++i)
                        if (CanTake(game, i)) return Take(game, i, close);
                Contribute();
            }
        }
        return QuestBookAction.None;
    }

    internal override void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        QuestBulletin.Shade(g);
        // The 4.7 event-only board is absent from the 5.5 bundle. Use the estate's
        // reward frames and its surviving 100025 / 100026 crystal sprites.
        g.PushState();
        g.ColorizeImages = true;
        g.Color = new Color(195, 255, 172);
        g.DrawImage(content.Activities.Get("StampExchangeBoard"), 54, 63, 916, 642);
        g.PopState();
        g.ColorizeImages = false;
        g.DrawImage(content.Picture("QuestClose"), QuestBulletin.Back.X, QuestBulletin.Back.Y);
        Plaque(g, hud, content, Personal, "个人目标", !team);
        Plaque(g, hud, content, Team, "团体目标", team);
        Label(g, hud, "青团行动", 512, 157, 36, 186, Green);
        content.DrawCoupon(g, GreenRice.Mugwort, new(341, 122, 76, 61));
        content.DrawCoupon(g, GreenRice.Dumpling, new(610, 129, 62, 50));
        Label(g, hud, "历史活动 · 单机重温", 512, 202, 17, 310, Deep);
        if (team) DrawTeam(g, hud, content, game);
        else DrawPersonal(g, hud, content, game);
    }

    private void DrawPersonal(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game)
    {
        // The next threshold is revealed in advance. Later bubbles stay unknown (0x142ef8).
        int count = game.GreenRiceContribution;
        Item(g, content, 16287, 207, 303, 112, 147);
        for (int i = 0; i < GreenRice.Prizes.Count; i++)
        {
            var prize = GreenRice.Prizes[i];
            var r = Reward(i);
            int x = r.X + r.Width / 2;
            bool known = i == 0 || count >= GreenRice.Prizes[i - 1].Required;
            bool earned = count >= prize.Required;
            bool claimed = game.GreenRiceClaimed(i);
            Picture(g, content, "WaterTower_watertower_rewardback", x, 282, 98, 98);
            if (known) Item(g, content, prize.ItemId, x, 278, 77, 72);
            else Label(g, hud, "?", x, 280, 46, 70, Deep);
            if (earned && !claimed) Picture(g, content, "FriendsVisitorStar", x + 35, 243, 36, 36);
            string text = claimed ? "已领取" : earned ? "领取奖励" : prize.Required.ToString();
            Label(g, hud, text, x, 344, 19, 104, claimed ? Deep : earned ? Red : Green);
        }
        DrawProgress(g, content, new(275, 368, 548, 23), count, GreenRice.Prizes[^1].Required);
        Label(g, hud, content.Format($"已贡献 {count} 个青团"), 513, 415, 22, 480, Green);
        content.DrawCoupon(g, GreenRice.Mugwort, new(184, 435, 76, 61));
        content.DrawCoupon(g, GreenRice.Dumpling, new(191, 501, 62, 50));
        Label(g, hud, $"× {game.CouponCount(GreenRice.Mugwort)}", 299, 469, 23, 95, Deep);
        Label(g, hud, $"× {game.CouponCount(GreenRice.Dumpling)}", 299, 522, 23, 95, Deep);
        Picture(g, content, "BuildingMinus", 417, 496, 52, 52);
        Picture(g, content, "BuildingAdd", 608, 496, 52, 52);
        Label(g, hud, quantity.ToString(), 512, 496, 31, 121, Green);
        Plaque(g, hud, content, Send, "贡献青团");
        Plaque(g, hud, content, Exchange, "拉姆家园");
        Label(g, hud, "帮好友打扫房屋或给动物洗澡有机会获得艾草。", 512, 651, 18, 624, Green);
    }

    private static void DrawTeam(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game)
    {
        bool claimed = game.GreenRiceClaimed(5);
        int count = game.GreenRiceTeamTotal;
        for (int i = 0; i < 5; ++i)
            Item(g, content, 16285 + i, 266 + i * 123, i % 2 == 0 ? 304 : 286, 110, 128);
        DrawProgress(g, content, new(212, 392, 600, 25), count, GreenRice.TeamGoal);
        Label(g, hud, $"{count:N0} / {GreenRice.TeamGoal:N0}", 512, 445, 26, 556, Green);
        Label(g, hud, "单机重温只统计本庄园贡献的青团。", 512, 498, 19, 628, Deep);
        Plaque(g, hud, content, Exchange, claimed ? "已领取" : count >= GreenRice.TeamGoal ? "领取奖励" : "团体奖励", !claimed && count >= GreenRice.TeamGoal);
        Label(g, hud, "10 贝壳", 512, 649, 20, 294, Green);
    }
}
