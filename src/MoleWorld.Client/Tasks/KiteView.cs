using System.Diagnostics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Input;

namespace MoleWorld.Client.Tasks;

internal sealed class KiteView(ManorContent art, FarmGame initial) : FestivalReplay
{
    private static readonly Rect Rules = new(172, 143, 150, 51), Rankings = new(700, 143, 151, 51);
    private static readonly Rect Star = new(370, 429, 284, 139), Cheer = new(430, 548, 164, 60);
    private static readonly Rect Exchange = new(676, 550, 183, 56), Claim = new(403, 553, 218, 64);
    private static Rect Tab(int team) => new(166 + 239 * (team - 1), 222, 213, 49);
    private static readonly string[] Names = ["", "丫丽队", "乐乐队", "么么队"];
    private static readonly string[] Faces = ["", "StoryFace_yali", "StoryFace_molele", "StoryFace_momo"];
    private static readonly string[] Greetings =
    [
        "", "欢迎加入丫丽队！放风筝我最拿手啦！哼～哼～哈！",
        "哟呼～欢迎加入乐乐队！第一名非我们莫属！",
        "欢迎加入么么队！谁说公主不会放风筝呢～加油吧！"
    ];
    private static readonly Color Ink = new(39, 58, 95), Blue = new(18, 82, 131), Red = new(156, 47, 25);
    private readonly Stopwatch age = Stopwatch.StartNew();
    private double starStart = -5;
    private int ranking;
    private KiteRound opened = initial.CurrentKiteRound;

    // updateCountDown: tests the minutes/seconds remainder (R8 at 0x3C583E).
    // A window left open through :50 stops taking cheers. Opening it again
    // consults the absolute 23:50 cutoff like displayUI (0x3C1840).
    private bool Closed(KiteRound round) => !round.Open ||
        (round.Day == opened.Day && (round.Second + 600) / 3600 > (opened.Second + 600) / 3600);

    internal override object ControlState(FarmGame game) =>
        (Prompt, ranking, game.CurrentKiteRound.Team, game.CurrentKiteRound.Results);

    private void Instructions() => Notice("点击幸运星随机入队。每10分钟恢复1个小喇叭，最多5个。每次加油增加1到10点高度。东八区23点50分结束，次日领奖。");

    private void TakePart(FarmGame game, DateTimeOffset time)
    {
        var round = game.CurrentKiteRound;
        if (round.Results) { Collect(game, time); return; }
        if (Closed(round))
        {
            Notice(round.Team == 0 ? "本轮比赛已结束，10分钟以后可加入，尽请期待！" : "本轮比赛已结束，不能进行加油哦！");
            return;
        }
        if (round.Team == 0)
        {
            int team = game.JoinKiteTeam(time);
            if (team > 0) Notice(Greetings[team], (_, _) => starStart = age.Elapsed.TotalSeconds);
        }
        else if (round.Horns > 0) Boost(game, time, 0);
        else if (game.BonusCurrency < KiteFestival.CheerPrice)
            Notice("花3贝壳就能为本队加油,你的贝壳不足哦！");
        else Confirm("你现在没有小喇叭哟！你愿意花3贝壳为本队加油一次么？",
            (estate, now) => Boost(estate, now, KiteFestival.CheerPrice));
    }

    private void Boost(FarmGame game, DateTimeOffset time, int price)
    {
        int gain = Closed(game.CurrentKiteRound) ? 0 : game.CheerForKite(time, price);
        if (gain > 0) Notice(art.Format($"成功为本队加油1次！本次加油让本队风筝高度增加{gain}"));
        else if (Closed(game.CurrentKiteRound)) Notice("本轮比赛已结束，不能进行加油哦！");
        else if (game.CurrentKiteRound.Horns > 0) Notice("小喇叭已恢复，请重新加油。");
        else Notice("花3贝壳就能为本队加油,你的贝壳不足哦！");
    }

    private void Collect(FarmGame game, DateTimeOffset time)
    {
        int reward = game.CurrentKiteRound.Reward;
        if (!game.CollectKiteReward(time)) return;
        ranking = 0;
        opened = game.CurrentKiteRound;
        if (reward > 0) Notice(art.Format($"恭喜你在上一轮比赛中获得风之舞{reward}个"));
    }

    private void ShowRankings(KiteRound round) => ranking = round.Team == 0 ? 1 : round.Team;

    internal override IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Action close)
    {
        if (Prompt != null) yield break;
        var round = game.CurrentKiteRound;
        if (round.Results)
        {
            yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
            yield return QuestControl.Command(Claim, "领取奖励", () => Collect(game, clock()));
            yield break;
        }
        if (ranking != 0)
        {
            yield return QuestControl.Command(QuestBulletin.Back, "返回", () => ranking = 0);
            for (int team = 1; team <= 3; ++team)
            {
                int id = team;
                yield return QuestControl.Command(Tab(id), Names[id], () => ranking = id);
            }
            yield break;
        }
        yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
        yield return QuestControl.Command(Rules, "比赛说明", Instructions);
        yield return QuestControl.Command(Rankings, "贡献排行", () => ShowRankings(round));
        yield return new(Exchange, "拉姆家园", () => QuestBookAction.OpenKiteExchange);
        yield return QuestControl.Command(round.Team == 0 ? Star : Cheer, round.Team == 0 ? "幸运星" : "加油",
            () => TakePart(game, clock()));
    }

    internal override QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, Action close)
    {
        if (Prompt != null) return QuestBookAction.None;
        var round = game.CurrentKiteRound;
        if (key is KeyCode.Back or KeyCode.Escape or KeyCode.Tab)
        {
            if (ranking != 0 && !round.Results) ranking = 0;
            else close();
        }
        else if (ranking != 0 && !round.Results)
        {
            if (key == KeyCode.Left) ranking = (ranking + 1) % 3 + 1;
            if (key == KeyCode.Right) ranking = ranking % 3 + 1;
        }
        else if (key is KeyCode.Return or KeyCode.Space) TakePart(game, now);
        else if (!round.Results)
        {
            if (key == (KeyCode)'E') return QuestBookAction.OpenKiteExchange;
            if (key == (KeyCode)'R') ShowRankings(round);
            if (key == (KeyCode)'H') Instructions();
        }
        return QuestBookAction.None;
    }

    internal override void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        QuestBulletin.Shade(g);
        // The event-only Kite atlas was retired. Its team portraits, the kite
        // in 14290 and the original Wind Dance crystal remain in the main pack.
        g.ColorizeImages = false;
        g.DrawImage(art.Activities.Get("StampExchangeBoard"), 54, 63, 916, 642);
        g.DrawImage(art.Picture("QuestClose"), QuestBulletin.Back.X, QuestBulletin.Back.Y);
        var round = game.CurrentKiteRound;
        string title = round.Results ? "上轮比赛结果" : ranking > 0 ? "贡献排行" : "筝先恐后";
        Label(g, hud, title, 512, 150, 35, 322, Ink);
        if (round.Results) { DrawReceipt(g, hud, round); return; }
        if (ranking != 0) { DrawLeaders(g, hud, round); return; }
        Plaque(g, hud, art, Rules, "比赛说明");
        Plaque(g, hud, art, Rankings, "贡献排行");
        bool closed = Closed(round);
        if (closed)
            Label(g, hud, "本轮比赛已结束,10分钟后可查看结果", 512, 206, 20, 580, Red);
        else
        {
            Label(g, hud, "距本轮比赛结束", 445, 197, 20, 238, Blue);
            Label(g, hud, TimeSpan.FromSeconds(round.Remaining).ToString(@"hh\:mm\:ss"), 618, 197, 24, 126, Red);
        }
        for (int team = 1; team <= 3; ++team)
        {
            int x = 512 + (team - 2) * 225;
            bool own = round.Team == team;
            Label(g, hud, Names[team], x - 43, 251, 23, 123, own ? Red : Ink);
            Label(g, hud, round.Team == 0 ? "—" : round.TeamHeight(team).ToString(), x - 43, 285, 22, 142, Blue);
            DrawKite(g, x, team);
            Picture(g, art, Faces[team], x - 36, 371, 99, 125);
            if (own)
            {
                double t = Math.Clamp((age.Elapsed.TotalSeconds - starStart) / .65, 0, 1);
                int sx = (int)Math.Round(512 + (x + 26 - 512) * t);
                int sy = (int)Math.Round(482 - 98 * t - Math.Sin(t * Math.PI) * 136);
                Picture(g, art, "FriendsVisitorStar", sx, sy, 56, 56);
            }
        }
        if (round.Team == 0)
        {
            Picture(g, art, "FriendsVisitorStar", 512, 481, 76 + Wave(0, 4), 76 + Wave(0, 4));
            Label(g, hud, "点击幸运星加入一支队伍", 512, 536, 24, 428, Ink);
        }
        else
        {
            Label(g, hud, art.Format($"我所贡献的高度 {round.Contribution}"), 512, 461, 21, 500, Ink);
            for (int i = 0; i < 5; ++i) DrawHorn(g, 512 + (i - 2) * 51, 497, i < round.Horns);
            if (round.NextHorn > 0 && !closed)
                Label(g, hud, TimeSpan.FromSeconds(round.NextHorn).ToString(@"mm\:ss"), 512, 532, 20, 112, Red);
            Plaque(g, hud, art, Cheer, "加油");
        }
        art.DrawCoupon(g, KiteFestival.WindDance, new(183, 549, 66, 62));
        Label(g, hud, "×" + game.CouponCount(KiteFestival.WindDance), 298, 581, 24, 123, Ink);
        Plaque(g, hud, art, Exchange, "拉姆家园");
    }

    private int Wave(int team, int distance) =>
        (int)Math.Round(Math.Sin(age.Elapsed.TotalSeconds * 2 + team * 2) * distance);

    private void DrawKite(DrawingContext g, int x, int team)
    {
        if (art.Catalog.World(14290) is not {} sprite) return;
        int left = x + 27 + Wave(team, 3), top = 225 + Wave(team + 1, 7);
        g.Color = Ink;
        g.DrawLine(x - 18, 380, left + 7, top + 54);
        g.DrawImage(art.Picture(sprite.Id), new Rect(left, top, 76, 102),
            new Rect(sprite.Source.X + 111, sprite.Source.Y, 80, 107));
    }

    private static void DrawHorn(DrawingContext g, int x, int y, bool full)
    {
        Color rim = full ? new(115, 50, 12) : new(61, 106, 139);
        Color brass = full ? new(255, 205, 56) : new(170, 199, 216);
        g.Color = rim;
        g.FillRect(x - 9, y, 7, 15);
        g.FillRect(x - 15, y - 4, 11, 9);
        g.Color = full ? new(238, 86, 32) : new(128, 159, 187);
        g.FillRect(x - 7, y + 3, 3, 10);
        g.Color = brass;
        g.FillRect(x - 14, y - 2, 8, 5);
        for (int dx = -9; dx < 12; ++dx)
        {
            int height = 5 + (dx + 9) / 3;
            g.Color = rim;
            g.FillRect(x + dx, y - height, 1, height * 2 + 1);
            g.Color = brass;
            g.FillRect(x + dx, y - height + 2, 1, height * 2 - 3);
        }
        g.Color = rim;
        g.FillRect(x + 9, y - 13, 6, 27);
        g.Color = full ? new(254, 109, 37) : new(136, 169, 198);
        g.FillRect(x + 11, y - 11, 2, 23);
        g.Color = full ? new(255, 252, 199) : new(199, 219, 238);
        g.DrawLine(x - 6, y - 3, x + 7, y - 7);
    }

    private void DrawLeaders(DrawingContext g, ManorHud hud, KiteRound round)
    {
        Label(g, hud, "单机榜 · 本队贡献前十名", 512, 193, 19, 530, Blue);
        for (int team = 1; team <= 3; ++team)
            Plaque(g, hud, art, Tab(team), Names[team], ranking == team);

        var entries = Enumerable.Range(0, 10).Select(i => (Member: i, Height: round.MemberHeight(ranking, i)));
        if (round.Team == ranking && round.Contribution > 0) entries = entries.Append((-1, round.Contribution));
        int row = 0;
        foreach (var entry in entries.OrderByDescending(e => e.Height).Take(10))
        {
            int x = 195 + row / 5 * 347, y = 308 + row % 5 * 49;
            var ink = entry.Member == -1 ? Red : Ink;
            string name = entry.Member < 0 ? "我" : art.Format($"队员 {entry.Member + 1}");
            Label(g, hud, (row + 1).ToString(), x + 9, y, 20, 39, ink);
            Label(g, hud, name, x + 114, y, 19, 155, ink);
            Label(g, hud, entry.Height.ToString(), x + 242, y, 20, 89, ink);
            row++;
        }
        g.Color = Blue;
        g.DrawLine(512, 291, 512, 527);
        Label(g, hud, "我的名次", 292, 576, 21, 190, Ink);
        Label(g, hud, round.PersonalRank == 0 ? "无" : round.PersonalRank.ToString(), 408, 576, 22, 54, Red);
        Label(g, hud, art.Format($"我所贡献的高度 {round.Contribution}"), 664, 576, 21, 340, Ink);
    }

    private void DrawReceipt(DrawingContext g, ManorHud hud, KiteRound round)
    {
        Label(g, hud, art.Format($"我所贡献的高度 {round.Contribution}"), 512, 194, 20, 496, Blue);
        var results = round.Standings();
        int place = 1;
        foreach (int team in Enumerable.Range(1, 3).OrderByDescending(t => results[t - 1]))
        {
            int y = 252 + (place - 1) * 54;
            bool mine = team == round.Team && round.Contribution > 0;
            Label(g, hud, place.ToString(), 230, y, 23, 45, Blue);
            Picture(g, art, Faces[team], 297, y, 42, 51);
            Label(g, hud, Names[team], 395, y, 21, 138, mine ? Red : Ink);
            Label(g, hud, results[team - 1].ToString(), 544, y, 20, 143, mine ? Red : Ink);
            Prize(g, hud, y, KiteFestival.TeamPrize(place), mine);
            place++;
        }

        g.Color = Blue;
        g.DrawLine(215, 395, 809, 395);
        Label(g, hud, "本队贡献TOP10", 410, 431, 21, 350, Ink);
        Prize(g, hud, 431, 10, round.PersonalRank is >= 1 and <= 10);
        Label(g, hud, "贡献高度满150", 410, 480, 21, 350, Ink);
        Prize(g, hud, 480, 8, round.Contribution >= 151);
        Label(g, hud, art.Format($"风之舞合计 {round.Reward}"), 512, 529, 24, 400, Red);
        Plaque(g, hud, art, Claim, round.Reward == 0 ? "确定" : "领取奖励");
    }

    private void Prize(DrawingContext g, ManorHud hud, int y, int amount, bool won)
    {
        art.DrawCoupon(g, KiteFestival.WindDance, new(622, y - 23, 50, 46));
        Label(g, hud, "×" + amount, 714, y, 21, 72, won ? Red : Ink);
        if (won) Picture(g, art, "FriendsVisitorStar", 786, y, 43, 43);
    }
}
