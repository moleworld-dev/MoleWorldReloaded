using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal static class QuestDialog
{
    private static readonly Color DarkRed = new(102, 0, 0), Rust = new(153, 51, 0), Green = new(88, 154, 16);
    internal static readonly Rect Ok = At(IpadUi.QuestOkButton, 122, 52);
    internal static readonly Rect Send = At(IpadUi.QuestSendButton, 163, 52);
    internal static readonly Rect Later = At(IpadUi.QuestLaterButton, 163, 52);
    internal static Rect At(IpadUi.Placement p, int width, int height) =>
        new(p.X - width / 2, ManorApp.Height - p.Y - height / 2, width, height);

    internal static void Image(DrawingContext g, ManorContent content, string id, IpadUi.Placement p)
    {
        var image = content.Picture(id);
        g.DrawImage(image, p.X - image.Width / 2, ManorApp.Height - p.Y - image.Height / 2);
    }

    private static void Label(DrawingContext g, ManorHud hud, string text, IpadUi.Placement p, int size, Color color, bool left = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        int top = ManorApp.Height - p.Y - p.Height / 2;
        if (left) hud.Wrap(g, text.Trim(), new(p.X, top, p.Width, p.Height), size, color);
        else
        {
            int width = hud.TextWidth(text, size);
            hud.Text(g, text, p.X - width / 2, top, size, color);
        }
    }

    private static void DrawSpeaker(DrawingContext g, ManorContent content, string face)
    {
        g.ColorizeImages = false;
        Image(g, content, "DialogBack", IpadUi.QuestBox);
        Image(g, content, "StoryFace_" + face, IpadUi.QuestNpc);
    }

    internal static void DrawPutiHelp(DrawingContext g, ManorHud hud, ManorContent content, string body)
    {
        DrawSpeaker(g, content, "puti");
        var text = IpadUi.QuestContent;
        text = text with { Height = text.Height + 2 * IpadUi.QuestContentFontSize };
        Label(g, hud, body, text, IpadUi.QuestContentFontSize, DarkRed, left: true);
        Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
    }

    internal static void Draw(DrawingContext g, ManorHud hud, ManorContent content, string face, string title,
        string body, string hint, string progress, int experience = 0, int shells = 0, bool redShellCount = false)
    {
        DrawSpeaker(g, content, face);
        Label(g, hud, title, IpadUi.QuestTitle, IpadUi.QuestTopFontSize, DarkRed);
        Label(g, hud, body, IpadUi.QuestContent, IpadUi.QuestContentFontSize, DarkRed, left: true);
        Label(g, hud, hint, IpadUi.QuestTips, IpadUi.QuestBottomFontSize, Rust);
        Label(g, hud, progress, IpadUi.QuestHelpInfo, IpadUi.QuestContentFontSize, Green);
        if (experience > 0)
        {
            Image(g, content, "QuestXp", shells > 0 ? IpadUi.QuestXp2 : IpadUi.QuestXp);
            Number(g, content, shells > 0 ? IpadUi.QuestXpCount2 : IpadUi.QuestXpCount, experience);
        }
        if (shells > 0)
        {
            Image(g, content, "QuestShell", IpadUi.QuestShell);
            g.PushState();
            if (redShellCount)
            {
                g.ColorizeImages = true;
                g.Color = new Color(255, 0, 0);
            }
            Number(g, content, IpadUi.QuestShellCount, shells);
            g.PopState();
        }
    }

    internal static void DrawDaily(DrawingContext g, ManorHud hud, ManorContent content, string face, string title,
        string body, string hint, string progress, int remaining, int xp, int gold)
    {
        Draw(g, hud, content, face, title, body, "", "");
        Label(g, hud, hint, IpadUi.QuestTips with { Y = 90 }, IpadUi.QuestBottomFontSize, Rust);
        Label(g, hud, progress, IpadUi.QuestHelpInfo with { Y = IpadUi.QuestHelpInfo.Y - 30 }, IpadUi.QuestContentFontSize, Green);
        string left = content.Format($"日常任务剩余时间:{remaining / 3600}小时{remaining / 60 % 60}分{remaining % 60}秒");
        Label(g, hud, left, IpadUi.QuestTips with { Y = IpadUi.QuestTips.Y - 14 }, IpadUi.QuestBottomFontSize, Rust);
        if (xp > 0)
        {
            int x = gold > 0 ? 415 : 475;
            Image(g, content, "QuestXp", new(x, 80));
            Number(g, content, new(x + 20, 70), xp);
        }
        if (gold > 0)
        {
            int x = xp > 0 ? 535 : 475;
            Image(g, content, "HudGold", new(x, 80));
            Number(g, content, new(x + 20, 70), gold);
        }
    }

    internal static void Number(DrawingContext g, ManorContent content, IpadUi.Placement point, int value, bool showPlus = false)
    {
        var sheet = content.Picture("HudNumbers");
        int w = IpadUi.FontWidth, h = IpadUi.FontHeight, x = point.X;
        foreach (char digit in (showPlus ? "+" : "") + value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            int n = digit - 32;
            g.DrawImage(sheet, new Rect(x, ManorApp.Height - point.Y - h, w, h),
                new Rect(n % (sheet.Width / w) * w, n / (sheet.Width / w) * h, w, h));
            x += w;
        }
    }

    internal static void MenuLabel(DrawingContext g, ManorHud hud, Rect r, string label, bool selected = false)
    {
        int size = IpadUi.QuestBottomFontSize;
        g.Color = selected ? new Color(111, 62, 33, 232) : new Color(55, 38, 27, 195); g.FillRect(r);
        hud.Text(g, label, r.X + (r.Width - hud.TextWidth(label, size)) / 2, r.Y + (r.Height - hud.LineHeight(size)) / 2, size, Color.White);
    }
}
