using WindEngine;
using WindEngine.Graphics.Drawing;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // The village sign, store category 17 and shop item 8 all lead to ShowFreeShellsLayer.
    // Use one local grant per activation in place of the provider buttons.
    private Page freeShellOrigin;
    private string? shellReceipt;
    private int lastShellCard;
    private double shellClaimedAt;
    internal bool InFreeShells => page == Page.FreeShells;

    private void OpenFreeShells()
    {
        freeShellOrigin = page == Page.Island ? Page.Island : Page.Manor;
        shellReceipt = null;
        page = Page.FreeShells;
    }

    private void CloseFreeShells()
    {
        PlayFarmSound(38);
        page = freeShellOrigin;
    }

    private void CollectFreeShells(int index)
    {
        if (!InFreeShells) return;
        int credited = Game.ClaimFreeShells(store.Art.FreeChoices[index].Count);
        lastShellCard = index;
        shellClaimedAt = animationTime;
        shellReceipt = store.Art.ShellReceipt(credited, Game.BonusCurrency, singleLine: true);
        PlayFarmSound(37);
        if (credited != 0) SaveProgress();
    }

    private Rect FreeShellBack => new(ScreenControlsViewport.X + ScreenControlsViewport.Width - 117,
        ScreenControlsViewport.Y + 20, 103, 165);

    private Rect FreeShellCard(int index)
    {
        var safe = ScreenControlsViewport;
        int width = Math.Min(1200, safe.Width - 32);
        int x = safe.X + (safe.Width - width) / 2 + width * (2 * (index % 4) + 1) / 8;
        int y = safe.Y + safe.Height / 2 + (index < 4 ? -48 : 210);
        return new(x - 104, y - 104, 208, 246);
    }

    private void BuildFreeShellControls()
    {
        var choices = store.Art.FreeChoices;
        var buttons = new ArtControl[choices.Length];
        for (int i = 0; i < choices.Length; ++i)
        {
            int index = i;
            buttons[i] = AddDialogButton(dialogButtons, FreeShellCard(i),
                content.Format($"领取 {choices[i].Count} 个超级贝壳"), () => CollectFreeShells(index), drawFocus: true);
        }
        for (int i = 0; i < buttons.Length; ++i)
        {
            var nav = buttons[i].Navigation;
            nav.TabIndex = i;
            nav.Left = buttons[Math.Max(0, i - 1)];
            nav.Right = buttons[Math.Min(buttons.Length - 1, i + 1)];
            nav.Up = buttons[i < 4 ? i : i - 4];
            nav.Down = buttons[i < 4 ? i + 4 : i];
        }
        dialogButtons.Navigation.DefaultFocus = buttons[0];
        AddDialogButton(dialogButtons, FreeShellBack, "返回", CloseFreeShells, focusable: false);
        BindDialogBack(CloseFreeShells);
    }

    private void DrawFreeShells(DrawingContext g)
    {
        var art = store.Art;
        Rect view = ScreenViewport, safe = ScreenControlsViewport;
        g.ColorizeImages = false;
        ManorHud.ShadeViewport(g, new Color(239, 170, 66));
        int middle = safe.Y + safe.Height / 2;
        int top = middle - 184;
        var strip = content.Picture("IpadStoreBottomStrip");
        g.DrawImage(strip, view.X, top, view.Width, view.Y + view.Height - top);
        g.PushState();
        g.Translate(0, safe.Y);
        ManorStore.DrawHeader(g, content.Picture("IpadStoreBack"), view);
        if (content.Culture == ManorLanguage.Simplified)
            g.DrawImage(content.Retail.Get("StoreFreeTitle"), 378, 22);
        else
        {
            string title = content.Text("免费贝壳");
            int size = 42;
            while (size > 20 && hud.TextWidth(title, size) > 284) size--;
            int x = (Width - hud.TextWidth(title, size)) / 2, y = 54 - hud.LineHeight(size) / 2;
            hud.LiteralText(g, title, x + 2, y + 3, size, ManorHud.Ink);
            hud.LiteralText(g, title, x, y, size, ManorHud.Cream);
        }
        int left = safe.X + 16;
        g.DrawImage(content.Picture("HudMessagePaper"), left, 12);
        g.DrawImage(content.Picture("InviteShell"), left + 14, 24, 58, 36);
        var balance = Game.BonusCurrency.ToString();
        hud.LiteralText(g, balance, left + 84, 42 - hud.LineHeight(23) / 2, 23, ManorHud.Ink);
        g.PopState();
        var back = FreeShellBack;
        art.Draw(g, "buttonStoreReturn", back.X + back.Width / 2, back.Y + back.Height / 2);
        bool received = shellReceipt != null && animationTime - shellClaimedAt < 2.5;
        string hint = received ? shellReceipt! : content.Text("点击贝壳即可免费领取，次数不限。");
        int font = 24;
        while (font > 12 && hud.TextWidth(hint, font) > safe.Width - 300) font--;
        hud.LiteralText(g, hint, (Width - hud.TextWidth(hint, font)) / 2, top - 44 - hud.LineHeight(font) / 2, font, ManorHud.Ink);

        for (int i = 0; i < art.FreeChoices.Length; ++i)
        {
            var offer = art.FreeChoices[i];
            var card = FreeShellCard(i);
            int x = card.X + card.Width / 2, y = card.Y + 104;
            bool active = received && i == lastShellCard;
            int lift = active ? (int)(10 * Math.Sin(Math.Min(1, (animationTime - shellClaimedAt) * 3) * Math.PI)) : 0;
            art.DrawCardBoard(g, x, y, active, false);
            art.DrawShellIcon(g, offer, x, y - lift);
            art.DrawShellAmount(g, hud, offer.Count, x, y + 123);
        }
    }
}
