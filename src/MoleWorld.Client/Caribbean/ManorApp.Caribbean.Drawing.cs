using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.UI.Layout;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static readonly Color CaribInk = new(93, 45, 22);
    private static readonly Color CaribRed = new(169, 44, 13);

    private string CaribText(string key, params object[] args)
    {
        string message = content.Strings("CaribbeanStrings")["CARIBBEAN_" + key];
        foreach (var value in args)
        {
            int at = message.IndexOf('%');
            if (at < 0) break;
            message = message[..at] + value + message[(at + 2)..];
        }
        return message;
    }

    private void CaribLine(DrawingContext g, string text, int x, int y, int size, int width, bool accent = false)
    {
        while (size > 11 && hud.TextWidth(text, size) > width) size--;
        hud.Text(g, text, x - hud.TextWidth(text, size) / 2, y - hud.LineHeight(size) / 2,
            size, accent ? CaribRed : CaribInk);
    }

    private void CaribArt(DrawingContext g, string name, Rect rect) =>
        g.DrawImage(content.Picture("Caribbean" + name), rect.X, rect.Y, rect.Width, rect.Height);

    private void CaribButton(DrawingContext g, Rect rect, string word, string caption, bool enabled = true)
    {
        CaribArt(g, "Button", rect);
        if (language.Culture == ManorLanguage.Simplified && word.Length > 0)
        {
            var label = content.Picture("Caribbean" + word);
            g.DrawImage(label, rect.X + (rect.Width - label.Width) / 2, rect.Y + (rect.Height - label.Height) / 2 - 1);
        }
        else
        {
            int size = 20;
            while (size > 11 && hud.TextWidth(caption, size) > rect.Width - 16) size--;
            hud.Text(g, caption, rect.X + (rect.Width - hud.TextWidth(caption, size)) / 2,
                rect.Y + (rect.Height - hud.LineHeight(size)) / 2, size, CaribInk);
        }
        if (!enabled) CaribArt(g, "Disabled", rect);
    }

    private void DrawCaribbean(DrawingContext g)
    {
        DrawScene(g);
        ManorHud.ShadeViewport(g, new(34, 41, 41, 190));
        CaribArt(g, "Chart", CaribChart);
        CaribArt(g, "Title", new(150, 42, 725, 95));
        if (!CaribbeanModal) CaribLine(g, "历史活动 · 单机重温", 512, 175, 19, 306);
        for (int i = 0; i < CaribPorts.Length; ++i)
        {
            var r = CaribPortBounds(i);
            bool unlocked = i < Game.CaribbeanReached;
            if (language.Culture == ManorLanguage.Simplified)
            {
                CaribArt(g, "Find", r);
                if (!unlocked) CaribArt(g, "FindLocked", r);
            }
            else CaribButton(g, r, "Find", "寻宝！", unlocked);
        }
        CaribArt(g, "RulesButton", CaribRules);
        if (language.Culture == ManorLanguage.Simplified) CaribArt(g, "Advance", CaribAdvance);
        else CaribButton(g, new(CaribAdvance.X, CaribAdvance.Y + 9, 160, 59), "", "全速前进");
        DrawCaribRuler(g);
        g.DrawImage(content.Picture("QuestClose"), CaribBack.X, CaribBack.Y);
        var panel = ActiveCaribPanel;
        if (panel == CaribPanel.Chart) return;
        ManorHud.ShadeViewport(g, new(30, 16, 7, 125));
        if (panel == CaribPanel.Radar)
        {
            DrawCaribRadar(g);
            g.DrawImage(content.Picture("QuestClose"), CaribBack.X, CaribBack.Y);
            return;
        }
        if (panel is CaribPanel.Rules or CaribPanel.Depths or CaribPanel.Donate)
        {
            CaribArt(g, "Paper", new(208, 175, 608, 418));
            if (panel == CaribPanel.Rules) DrawCaribRules(g);
            else if (panel == CaribPanel.Depths) DrawCaribDepths(g);
            else DrawCaribDonation(g);
            g.DrawImage(content.Picture("QuestClose"), CaribClose.X, CaribClose.Y);
        }
        else DrawCaribMessage(g, panel);
    }

    private void DrawCaribRuler(DrawingContext g)
    {
        // shipAdvanceSuccess moves the ship along the ruler for two seconds.
        // Once docked it begins the next leg at the left end, bobbing once per two seconds.
        const int x = 328, y = 599, width = 369;
        CaribArt(g, "Ruler", new(x, y, width, 22));
        float progress = Game.CaribbeanLegMiles == 0 ? 1 : (float)Game.CaribbeanMiles / Game.CaribbeanLegMiles;
        double elapsed = animationTime - caribMoveStart;
        if (caribPanel == CaribPanel.Receipt) progress = caribMoveFrom;
        else if (elapsed < 2) progress = caribMoveFrom + (caribMoveTo - caribMoveFrom) * (float)(elapsed / 2);
        int bounce = (int)Math.Round(3 * Math.Cos(animationTime * Math.PI));
        CaribArt(g, "Ship", new(x + (int)Math.Round(width * progress) - 13, y - 13 + bounce, 27, 35));
        CaribLine(g, Game.CaribbeanLegMiles == 0 ? "红枫号已抵达藏宝海湾" :
            CaribText("NEXT_SITE_DISTANCE", Game.CaribbeanDistanceLeft), 512, 636, 20, 359);
    }

    private void DrawCaribRules(DrawingContext g)
    {
        CaribArt(g, "RulesTitle", new(396, 165, 232, 64));
        CaribArt(g, "Soul", new(281, 257, 52, 36));
        string[] rules = ["每颗海之魂可让红枫号前进 100 海里。", "占卜领奖、拉姆家园兑换或领取好友礼物可获得海之魂。",
            "靠港后可在该站寻宝，维护 18 小时后启程。"];
        for (int i = 0; i < rules.Length; ++i)
            CaribLine(g, rules[i], 548, 248 + 27 * i, 18, 406);
        CaribLine(g, "可在这些站点找到宝物", 512, 342, 21, 360, true);
        for (int i = 0; i < 5; ++i)
        {
            int cx = 320 + 96 * i;
            var site = FarmGame.CaribbeanSites[i];
            for (int row = 0; row < 2; ++row)
            {
                int top = 364 + row * 80;
                CaribArt(g, "Frame", new(cx - 38, top, 76, 76));
                content.Catalog.Icon(site.Featured[row])?.Fit(g, content, new(cx - 33, top + 5, 66, 66));
            }
            CaribLine(g, site.Name, cx, 543, 17, 92);
        }
    }

    private void DrawCaribDonation(DrawingContext g)
    {
        if (language.Culture == ManorLanguage.Simplified) CaribArt(g, "AdvanceTitle", new(395, 165, 234, 66));
        else CaribLine(g, "全速前进", 512, 223, 32, 324, true);
        hud.Wrap(g, CaribText("SEA_SOUL_EXPLANATION", Game.CaribbeanDistanceLeft / 100),
            new(288, 251, 448, 106), 20, CaribInk, 26, UiHorizontalAlignment.Center);
        CaribArt(g, "Soul", new(373, 361, 61, 43));
        CaribLine(g, content.Format($"海之魂　{Game.SeaSouls}"), 547, 382, 24, 218, true);
        CaribButton(g, CaribFive, "Five", "使用5颗", Game.SeaSouls >= 5);
        CaribButton(g, CaribTen, "Ten", "使用10颗", Game.SeaSouls >= 10);
        CaribButton(g, CaribDivine, "", "前往占卜屋");
    }

    private void DrawCaribDepths(DrawingContext g)
    {
        var site = FarmGame.CaribbeanSites[caribSite - 1];
        CaribArt(g, "DiveTitle", new(394, 163, 237, 67));
        CaribLine(g, site.Name, 435, 251, 23, 285, true);
        string[] hint = CaribText("TREASURE_HUNT_EXPLANATION").Split('\n');
        for (int i = 0; i < hint.Length; i++)
            CaribLine(g, hint[i], 435, 282 + i * 25, 18, 306);
        for (int i = 0; i < 2; i++)
        {
            int x = 594 + i * 81;
            CaribArt(g, "Frame", new(x, 247, 76, 76));
            content.Catalog.Icon(site.Featured[i])?.Fit(g, content, new(x + 5, 252, 66, 66));
        }
        string[] keys = ["SURFACE", "MODERATE", "DEEP"];
        string[] words = ["Shallow", "Middle", "Deep"];
        string[] titles = ["浅层寻宝", "中层寻宝", "深层寻宝"];
        for (int i = 0; i < 3; ++i)
        {
            int cx = 344 + i * 168;
            int left = Game.CaribbeanAttempts(caribSite, i, CurrentTime);
            CaribArt(g, "Depth", new(cx - 80, 346, 160, 170));
            CaribArt(g, $"Box{i + 1}", new(cx - 28, 337, 57, 56));
            var lines = CaribText("TREASURE_HUNT_" + keys[i], left).Split('\n');
            for (int j = 0; j < lines.Length; j++)
                CaribLine(g, lines[j], cx, 421 + 32 * j, 18, 146, j == 0 && left == 0);
            CaribButton(g, CaribDepth(i), words[i], titles[i], left > 0);
        }
    }

    private void DrawCaribMessage(DrawingContext g, CaribPanel panel)
    {
        CaribArt(g, "Note", new(277, 220, 470, 322));
        long seconds = Game.CaribbeanRestSeconds(CurrentTime);
        string time = language.Culture switch
        {
            ManorLanguage.English => $"{seconds / 3600:00}h {seconds / 60 % 60:00}m {seconds % 60:00}s",
            ManorLanguage.Traditional => $"\n{seconds / 3600}小時{seconds / 60 % 60:00}分{seconds % 60:00}秒",
            _ => $"\n{seconds / 3600}小时{seconds / 60 % 60:00}分{seconds % 60:00}秒"
        };
        int earned = FarmGame.CaribbeanDonationReward(caribDonation);
        string message = panel switch
        {
            CaribPanel.Receipt => CaribText("SEA_SOUL_USED_FEEDBACK", caribDonation, caribDonation * 100, earned, earned),
            CaribPanel.Maintenance => CaribText("TIME_COUNT_DOWN", time, Game.CaribbeanDeparturePrice(CurrentTime)),
            CaribPanel.Destination => CaribText("DESTINATION_ARRIVALED"),
            CaribPanel.Beans => "摩尔豆不足，去商店兑换吗？",
            CaribPanel.Shells => "超级贝壳不足，去商店看看吗？",
            _ => CaribText("USE_VIP_GOLD_TO_HUNT", caribDepth * 5)
        };
        if (panel is CaribPanel.Receipt or CaribPanel.Destination)
        {
            CaribArt(g, "Ship", new(491, 253, 42, 54));
            CaribButton(g, CaribOk, "Word3", "确认");
        }
        else
        {
            CaribLine(g, content.Format($"摩尔豆 {Game.Coins}　贝壳 {Game.BonusCurrency}"), 512, 282, 19, 350, true);
            CaribButton(g, CaribNo, "", "取消");
            CaribButton(g, CaribYes, "", panel == CaribPanel.Maintenance ? "立即启程" : "确认");
        }
        hud.Wrap(g, message, new(335, 322, 354, 114), 20, CaribInk, 27, UiHorizontalAlignment.Center);
    }

    private void DrawCaribRadar(DrawingContext g)
    {
        CaribArt(g, "Note", new(280, 218, 464, 331));
        bool scanning = CaribbeanScanning;
        string text = scanning ? CaribText("TREASURE_HUNT_START", FarmGame.CaribbeanDiveDistance(caribDepth)) :
            CaribText("TREASURE_HUNT_GIFT");
        CaribLine(g, text, 512, 258, 21, 360);
        CaribArt(g, "Radar", new(435, 281, 155, 155));
        if (scanning)
        {
            double elapsed = Math.Clamp(4 + animationTime - caribScanEnd, 0, 4);
            // Two sweeps, each a one-second 180° turn fading in and another fading out.
            double phase = elapsed % 2;
            float alpha = (float)Math.Clamp((phase < 1 ? phase : 1.5 - phase) * 2, 0, 1);
            g.PushState();
            g.ColorizeImages = true;
            g.Color = new Color(255, 255, 255, (int)(alpha * 255));
            g.DrawImageRotatedF(content.Picture("CaribbeanRadarSweep"), 512, 358, elapsed * Math.PI, 52, 72);
            g.PopState();
            void Pulse(int x, int y, double period, double scale)
            {
                double t = elapsed < period * 3 ? 1 - Math.Abs(elapsed % period * 2 / period - 1) : 0;
                int r = 7 + (int)Math.Round(7 * t * scale);
                CaribArt(g, "RadarDot", new(x - r, y - r, 2 * r, 2 * r));
            }
            Pulse(484, 339, 1.6, 1);
            Pulse(541, 386, 1.2, .5);
        }
        else
        {
            int id = Game.CaribbeanPrizeId;
            if (id == FarmGame.SeaSoulItemId) CaribArt(g, "Soul", new(472, 330, 80, 56));
            else if (DivineBalancePicture(id) is { } picture) g.DrawImage(content.Picture(picture), 474, 320, 76, 76);
            else content.Catalog.Icon(id)?.Fit(g, content, new(462, 308, 100, 100));
            string name = content.Text(FarmGame.CaribbeanPrizeName(id));
            CaribLine(g, caribHint.Length > 0 ? caribHint : $"{name} × {Game.CaribbeanPrizeCount}", 512, 452, 20, 346, true);
            CaribArt(g, "Take", CaribClaim);
        }
        CaribArt(g, "RadarFront", new(435, 281, 155, 155));
    }
}
