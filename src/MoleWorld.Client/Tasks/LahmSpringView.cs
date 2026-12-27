using System.Diagnostics;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

internal sealed class LahmSpringView : FestivalReplay
{
    private static readonly Rect Help = new(171, 145, 166, 50), Wish = new(685, 542, 161, 55);
    private static readonly Rect TakeReward = new(403, 565, 218, 61);
    private static readonly string[] Names = ["浇水", "捉虫", "施肥"];
    private static readonly string[] Bonuses = ["", "成长值额外加1点", "成长值额外加2点", "成长值额外加5点", "成长值翻倍"];
    private static readonly string[] Symbols = ["", "+1", "+2", "+5", "×2"];
    private static readonly Color Ink = new(88, 37, 46), Plum = new(119, 30, 92), Ready = new(166, 32, 19);
    private static Rect Care(int i) => new(165 + 173 * i, 542, 161, 55);
    private static Rect Reward(int i) => new(422 + 141 * i, 373, 134, 140);
    private readonly ManorContent art;
    private readonly ASpriteSheet tree;
    private readonly Stopwatch age = Stopwatch.StartNew();
    private ASpriteSheet? watering;
    private double actionTime = -10;
    private int gained;
    private LahmCare lastAction;
    private bool Busy => age.Elapsed.TotalSeconds - actionTime < .75;

    internal LahmSpringView(ManorContent content)
    {
        art = content;
        using var data = new MemoryStream(art.Data("Scenery_obj_16343_scene_data"), writable: false);
        tree = ASpriteSheet.Load(data, art.Picture("Scenery_obj_16343_scene"));
    }

    internal override object ControlState(FarmGame game) =>
        (Prompt, Busy, game.LahmPreviousItem, game.LahmFinale, game.CanClaimLahm(LahmPrize.Daily),
            game.CanClaimLahm(LahmPrize.Climber), game.CanClaimLahm(LahmPrize.Tree));
    private void Rules() => Notice("浇水、捉虫、施肥间隔 5、10、15 分钟。每日满 120 点领奖。请在达到 840 点前领取 360 点的攀爬架！");

    private bool CanAct(FarmGame game)
    {
        if (Busy || Prompt != null) return false;
        if (game.CanCareForLahm) return true;
        if (game.LahmPreviousItem != 0) Notice("请先领取上次成长值的奖励！");
        else if (game.LahmGrowthToday == LahmSpring.DailyGoal)
            Notice(game.LahmPrizeClaimed(LahmPrize.Daily) ? "今日成长值已满，你已领取奖励！" : "今日成长值已满，赶快领取奖励吧！");
        else Notice("已达到累计成长值上限。");
        return false;
    }

    private void Act(FarmGame game, LahmCare action, DateTimeOffset now)
    {
        if (!CanAct(game)) return;
        int cost = LahmSpring.ClearCost(game.LahmCooldown(action, now));
        if (cost > 0)
        {
            Confirm(art.Format($"你确定要消耗{cost}贝壳来清除倒计时间吗？"), (estate, time) =>
            {
                if (estate.ClearLahmCooldown(action, time, cost)) return;
                if (LahmSpring.ClearCost(estate.LahmCooldown(action, time)) != cost)
                    Notice("倒计时已改变，请重新确认。");
                else if (estate.BonusCurrency < cost)
                    Notice(art.Format($"当前拥有贝壳不足，需要{cost}贝壳可以清除倒计时间。"));
            });
            return;
        }
        gained = game.CareForLahm(action, now);
        if (gained <= 0) return;
        lastAction = action;
        actionTime = age.Elapsed.TotalSeconds;
    }

    private void WishForBlessing(FarmGame game)
    {
        if (!CanAct(game)) return;
        Confirm("使用2贝壳，可以随机获得拉姆王的一种祝福，能大大提高你的成长值哦！", (estate, now) =>
        {
            switch (estate.WishForLahmBlessing(now, out int received))
            {
                case LahmWishResult.Shortage: Notice("你的贝壳不足哦！"); break;
                case LahmWishResult.ConfirmReplacement:
                    Confirm("此次拉姆王的祝福会抵消掉上次未使用的祝福效果，确定要继续吗？",
                        (farm, time) => ShowBlessing(farm.ResolveLahmBlessing(true, time)),
                        (farm, time) => farm.ResolveLahmBlessing(false, time));
                    break;
                case LahmWishResult.Received: ShowBlessing(received); break;
            }
        });
    }

    private void ShowBlessing(int id)
    {
        if (id == 0) return;
        string action = art.Text(Names[id / 100 - 1]), effect = art.Text(Bonuses[id % 100]);
        Notice(art.Format($"恭喜你，获得了“{action}{effect}”的祝福！"));
    }

    private static QuestBookAction Take(FarmGame game, DateTimeOffset now, LahmPrize prize, Action close)
    {
        if (!game.BeginLahmPlacement(prize, now)) return QuestBookAction.None;
        close();
        return QuestBookAction.PlaceGift;
    }

    internal override IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Action close)
    {
        if (Prompt != null || Busy) yield break;
        if (game.LahmPreviousItem != 0 && !game.LahmFinale)
        {
            // NaramGetTodayRewardLayer accepts a tap anywhere (0x414ad0).
            yield return new(new(0, 0, 1024, 768), "领取奖励", () => Take(game, clock(), LahmPrize.Daily, close));
            yield break;
        }
        yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
        if (game.LahmFinale)
        {
            if (game.CanClaimLahm(LahmPrize.Tree))
                yield return new(TakeReward, "领取奖励", () => Take(game, clock(), LahmPrize.Tree, close));
            yield break;
        }
        yield return QuestControl.Command(Help, "活动说明", Rules);
        yield return QuestControl.Command(Wish, "许愿", () => WishForBlessing(game));
        for (int i = 0; i < 3; i++)
        {
            var action = (LahmCare)i;
            yield return QuestControl.Command(Care(i), Names[i], () => Act(game, action, clock()));
            var prize = (LahmPrize)(i + 1);
            if (game.CanClaimLahm(prize))
                yield return new(Reward(i), "领取奖励", () => Take(game, clock(), prize, close));
        }
    }

    internal override QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, Action close)
    {
        if (Prompt != null || Busy) return QuestBookAction.None;
        if (key is KeyCode.Escape or KeyCode.Back or KeyCode.Tab) close();
        else if (game.LahmFinale || game.LahmPreviousItem != 0)
        {
            if (key is KeyCode.Return or KeyCode.Space)
                return Take(game, now, game.LahmFinale ? LahmPrize.Tree : LahmPrize.Daily, close);
        }
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            for (int i = 1; i <= 3; ++i)
                if (game.CanClaimLahm((LahmPrize)i)) return Take(game, now, (LahmPrize)i, close);
            Rules();
        }
        else if (key == (KeyCode)'W') WishForBlessing(game);
        else if ((int)key is >= '1' and <= '3') Act(game, (LahmCare)((int)key - '1'), now);
        return QuestBookAction.None;
    }

    internal override void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        QuestBulletin.Shade(g);
        // The 4.9 board isn't in the supplied atlas. Keep the animated reward
        // tree, action effects and the two independent progress tracks.
        g.PushState();
        g.ColorizeImages = true;
        g.Color = new Color(255, 204, 239);
        g.DrawImage(art.Activities.Get("StampExchangeBoard"), 54, 63, 916, 642);
        g.PopState();
        if (game.LahmFinale || game.LahmPreviousItem != 0)
        {
            DrawAward(g, hud, game);
            return;
        }
        QuestBulletin.Controls(g, content, false, false);
        Label(g, hud, "拉姆之春", 512, 152, 35, 269, Plum);
        Label(g, hud, "历史活动 · 单机重温", 512, 197, 17, 318, Ink);
        Plaque(g, hud, art, Help, "活动说明");
        Picture(g, content, "QuestShell", 716, 168, 42, 42);
        Label(g, hud, game.BonusCurrency.ToString("N0"), 790, 168, 23, 110, Ink);

        DrawTree(g, hud);
        DrawMeter("今日成长值", game.LahmGrowthToday, LahmSpring.DailyGoal, 246);
        DrawMeter("累计成长值", game.LahmGrowthTotal, LahmSpring.TreeGoal, 316);
        DrawPrizes(g, hud, game);
        for (int i = 0; i < 3; ++i)
        {
            var r = Care(i);
            int blessing = game.LahmBlessing((LahmCare)i) % 100;
            Plaque(g, hud, art, r, Names[i], blessing != 0);
            if (blessing != 0) Label(g, hud, Symbols[blessing], r.X + 80, 523, 23, 90, Ready);
            int seconds = game.LahmCooldown((LahmCare)i, now);
            if (seconds > 0) Label(g, hud, $"{seconds / 60:00}:{seconds % 60:00}", r.X + 80, 623, 22, 126, Plum);
        }
        Plaque(g, hud, art, Wish, "许愿");
        Label(g, hud, art.Format($"{LahmSpring.BlessingCost} 贝壳"), 765, 623, 20, 159, Ink);

        void DrawMeter(string title, int value, int target, int y)
        {
            Label(g, hud, title, 521, y, 21, 210, Ink);
            Label(g, hud, $"{value} / {target}", 744, y, 22, 205, Plum);
            DrawProgress(g, content, new(437, y + 18, 393, 22), value, target);
        }
    }

    private void DrawAward(DrawingContext g, ManorHud hud, FarmGame game)
    {
        // showFinalRewardLayer replaces the timers and the earlier rewards
        // with a single animated 16343 and its own receipt (0x437ab8).
        if (game.LahmFinale)
        {
            QuestBulletin.Controls(g, art, false, false);
            Label(g, hud, ManorCatalog.Default.FindItem(LahmSpring.Tree)!.Name, 512, 151, 35, 510, Plum);
            Label(g, hud, art.Format($"累计 {LahmSpring.TreeGoal} 点"), 512, 198, 21, 395, Ink);
            tree.Draw(g, 0, age.Elapsed.TotalSeconds, 512, 551, .92f);
        }
        else
        {
            Label(g, hud, "上次奖励", 512, 151, 35, 450, Plum);
            Label(g, hud, "请先领取上次成长值的奖励！", 512, 199, 21, 655, Ink);
            int id = game.LahmPreviousItem;
            (art.Catalog.World(id) ?? art.Catalog.Icon(id))?.Fit(g, art, new(348, 253, 328, 234));
            Label(g, hud, ManorCatalog.Default.FindItem(id)!.Name, 512, 520, 24, 538, Ink);
        }
        bool received = game.LahmFinale && game.LahmPrizeClaimed(LahmPrize.Tree);
        Plaque(g, hud, art, TakeReward, received ? "已领取" : "领取奖励", !received);
    }

    private void DrawPrizes(DrawingContext g, ManorHud hud, FarmGame game)
    {
        for (int i = 0; i < 3; ++i)
        {
            var prize = (LahmPrize)(i + 1);
            bool canTake = game.CanClaimLahm(prize), taken = game.LahmPrizeClaimed(prize);
            int id = i switch { 0 => game.LahmDailyItem, 1 => LahmSpring.Climber, _ => LahmSpring.Tree };
            int x = Reward(i).X + 67;
            Picture(g, art, "WaterTower_watertower_rewardback", x, 416, 94, 94);
            Item(g, art, id, x, 414, 78, 74);
            if (canTake) Picture(g, art, "FriendsVisitorStar", x + 33, 382, 36, 36);
            string label = taken ? "已领取" : canTake ? "领取奖励" :
                i == 0 ? "今日奖励" : art.Format($"累计 {(i == 1 ? LahmSpring.ClimberGoal : LahmSpring.TreeGoal)} 点");
            Label(g, hud, label, x, 484, 19, 137, canTake ? Ready : Ink);
        }
    }

    private void DrawTree(DrawingContext g, ManorHud hud)
    {
        double time = age.Elapsed.TotalSeconds, elapsed = time - actionTime;
        float bounce = elapsed < .75 ? MathF.Sin((float)elapsed * MathF.PI / .75f) : 0;
        tree.Draw(g, 0, time, 280, 496, .76f + bounce * .04f);
        if (elapsed > 1.35) return;
        if (lastAction == LahmCare.Water && elapsed < .75)
            (watering ??= art.Actor("watering")).Draw(g, 0, elapsed, 364, 305, .82f);
        int y = 412 - (int)(elapsed * 94);
        Picture(g, art, "ShellTreeGrowth", 244, y, 54, 46);
        Label(g, hud, $"+{gained}", 300, y, 35, 76, Ink);
    }
}
