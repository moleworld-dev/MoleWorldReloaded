using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // CustomerServiceLayer.showServiceLayer uses two columns at 250 and 780 and native Cocos Y 450/250.
    private static readonly (string Image, Rect Bounds)[] ServiceCards =
    [
        ("HomeHotQuestions", new(93, 254, 315, 129)), ("HomeOnlineQuestions", new(623, 248, 314, 140)),
        ("HomeForum", new(95, 451, 310, 135)), ("HomeFeedback", new(623, 454, 314, 128))
    ];
    private static readonly Rect ServiceClose = new(955, 0, 69, 69);
    private enum HelpAction { Travel, Edit, Games, Sound, Tasks, Residents, Locate, Work, Friends, Journal, Profile, Store }
    private static readonly (string Label, HelpAction Action)[][] LocalHelp =
    [
        [("怎么去其他庄园？", HelpAction.Travel), ("如何布置庄园？", HelpAction.Edit), ("有哪些小游戏？", HelpAction.Games), ("开启／关闭声音", HelpAction.Sound)],
        [("今天做什么？", HelpAction.Tasks), ("查看庄园居民", HelpAction.Residents), ("回到庄园中央", HelpAction.Locate), ("操作当前地图焦点", HelpAction.Work)],
        [("去特色庄园看看", HelpAction.Friends), ("庄园故事手记", HelpAction.Journal), ("查看个人头像", HelpAction.Profile), ("进入庄园商店", HelpAction.Store)],
        [("查看任务进度", HelpAction.Tasks), ("阅读故事手记", HelpAction.Journal), ("查看庄园居民", HelpAction.Residents), ("前往特色庄园", HelpAction.Friends)]
    ];
    private static readonly string[] HelpHeadings = ["常见问题", "庄园指南", "庄园交流", "我的记录"];
    private int menuFocus, helpSection;
    private bool menuKeyboard;
    private void OpenMenu() { menuFocus = 0; helpSection = -1; menuKeyboard = false; page = Page.Menu; }

    private void DrawMenu(DrawingContext g)
    {
        g.SetColor(new Color(240, 181, 89)); g.FillRect(0, 0, Width, Height);
        g.DrawImage(content.Picture("IpadStoreBack"), 0, 0);
        g.DrawImage(content.Picture("HomeServiceTitle"), 446, 20);
        g.DrawImage(content.Picture("IpadButtonClose"), ServiceClose.X, ServiceClose.Y);
        string summary = helpSection < 0 ? "单机庄园服务" : HelpHeadings[helpSection];
        hud.Text(g, summary, (Width - hud.TextWidth(summary, IpadUi.UiFontSize)) / 2, 134, IpadUi.UiFontSize, ManorHud.Ink);
        for (int i = 0; i < ServiceCards.Length; i++)
        {
            var card = ServiceCards[i];
            if (helpSection < 0) g.DrawImage(content.Picture(card.Image), card.Bounds.X, card.Bounds.Y);
            else
            {
                Rect r = HelpBounds(i);
                var label = LocalHelp[helpSection][i].Label;
                g.DrawImage(content.Picture("HudMessagePaper"), r.X, r.Y);
                hud.Text(g, label, r.X + (r.Width - hud.TextWidth(label, IpadUi.UiFontSize)) / 2,
                    r.Y + (r.Height - hud.LineHeight(IpadUi.UiFontSize)) / 2, IpadUi.UiFontSize, ManorHud.Ink);
            }
            if (menuKeyboard && i == menuFocus)
            {
                var rect = helpSection < 0 ? card.Bounds : HelpBounds(i);
                g.SetColor(ManorHud.Ink); g.FillRect(rect.X + rect.Width / 2 - 13, rect.Y + rect.Height + 4, 26, 3);
            }
        }
    }

    private static Rect HelpBounds(int i) => new((i % 2 == 0 ? 250 : 780) - 120, (i < 2 ? 318 : 518) - 31, 240, 62);

    private void SelectMenu(int i)
    {
        if (helpSection < 0) { helpSection = i; menuFocus = 0; return; }
        switch (LocalHelp[helpSection][i].Action)
        {
            case HelpAction.Travel: OpenTravel(); break;
            case HelpAction.Edit: page = Page.Manor; ToggleEdit(); break;
            case HelpAction.Games: menuGame = 0; page = Page.Games; break;
            case HelpAction.Sound: ToggleAllAudio(); page = Page.Manor; break;
            case HelpAction.Tasks: OpenTasks(); break;
            case HelpAction.Residents: OpenResidents(); break;
            case HelpAction.Locate: page = Page.Manor; ReturnToManorCenter(); break;
            case HelpAction.Work: page = Page.Manor; UseMapFocus(); break;
            case HelpAction.Friends: OpenVisits(); break;
            case HelpAction.Journal: ToggleJournal(); break;
            case HelpAction.Profile: OpenProfile(); break;
            case HelpAction.Store: OpenStore(); break;
        }
    }

    private void CloseService()
    {
        if (helpSection < 0) page = Page.Manor;
        else { menuFocus = helpSection; helpSection = -1; }
    }

    private void BuildServiceControls()
    {
        AddDialogButton(dialogButtons, ServiceClose, "关闭", CloseService, focusable: false);
        for (int i = 0; i < ServiceCards.Length; i++)
        {
            int index = i;
            var bounds = helpSection < 0 ? ServiceCards[i].Bounds : HelpBounds(i);
            string label = helpSection < 0 ? HelpHeadings[i] : LocalHelp[helpSection][i].Label;
            AddDialogButton(dialogButtons, bounds, label, () => { menuKeyboard = false; SelectMenu(index); }, focusable: false);
        }
    }

    private void MenuKey(KeyCode k)
    {
        if (k is KeyCode.Escape or KeyCode.Back or KeyCode.F1) { CloseService(); return; }
        if (k is KeyCode.Space or KeyCode.Return) { SelectMenu(menuFocus); return; }
        int delta = k switch { KeyCode.Left => -1, KeyCode.Right => 1, KeyCode.Up => -2, KeyCode.Down => 2, _ => 0 };
        if (delta != 0) { menuKeyboard = true; menuFocus = Math.Clamp(menuFocus + delta, 0, 3); }
    }
}
