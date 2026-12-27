using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private static readonly Rect DecorConstructionClose = new(945, 10, 69, 69);
    private static readonly Rect DecorConstructionSpeed = new(710, 627, 132, 104);
    private static readonly Rect DecorConstructionStore = new(872, 627, 132, 104);
    private static readonly Rect DecorConstructionDelete = new(696, 323, 62, 62);
    private IslandConstruction? inspectedConstruction;
    private ResidentMessageBox? constructionPrompt;
    private Action? constructionConfirm;
    internal bool InDecorConstruction => inspectedConstruction != null;

    private bool TapDecorConstruction(Vector2 world, long now, float otherDepth)
    {
        PlacedDecor? target = null;
        foreach (var decor in game.State.Decor)
        {
            if (decor.ConstructionReady <= now) continue;
            var image = DecorImage(decor.Id, decor.Site, decor.Flipped, decor.ConstructionReady);
            if (image.Depth < otherDepth || !ManorHud.Inside(DecorWorksiteBounds(image, decor.Site, decor.Flipped), world)) continue;
            target = decor;
            otherDepth = image.Depth;
        }
        if (target == null) return false;
        OpenIslandConstruction(new(target.Id, target.Site), now);
        return true;
    }

    private void OpenIslandConstruction(IslandEditTarget target, long now)
    {
        if (game.InspectConstruction(target, now) is not { } site) return;
        game.Cancel();
        follow = false;
        LoadShopArt();
        inspectedConstruction = site;
    }

    private void DismissConstruction()
    {
        inspectedConstruction = null;
        constructionPrompt = null;
        constructionConfirm = null;
    }

    private void CloseDecorConstruction()
    {
        playUi(38);
        DismissConstruction();
    }

    internal bool DecorConstructionKey(KeyCode key)
    {
        if (!InDecorConstruction) return false;
        if (constructionPrompt != null) AnswerConstructionPrompt(constructionPrompt.Key(key));
        else if (key is KeyCode.Back or KeyCode.Escape) CloseDecorConstruction();
        else if (key == KeyCode.Delete) AskRemoveConstruction();
        else if (key is KeyCode.Return or KeyCode.Space) SelectDecorSpeed();
        return true;
    }

    private void SelectDecorSpeed()
    {
        if (inspectedConstruction is not { } site) return;
        int cost = site.Shells(Now());
        if (cost <= 0) return;
        playUi(37);
        bool shortage = game.State.Potatoes < cost;
        constructionPrompt = ResidentMessageBox.Confirm(shortage ? shopText["NO_VIPGOLD_CONTENT"] :
            shopText["USE_VIPGOLD_CONTENT"].Replace("%d", cost.ToString()));
        constructionConfirm = () =>
        {
            long now = Now();
            if (game.InspectConstruction(site.Target, now) != site) return;
            if (shortage) OpenIslandShellStore();
            else if (game.SpeedConstruction(site, now))
                PlayIslandOutput(site.Target.Site.Center, default, 0, site.Shells(now));
        };
    }

    private void AskRemoveConstruction()
    {
        if (inspectedConstruction is not { Removable: true } site) return;
        playUi(37);
        constructionPrompt = ResidentMessageBox.Confirm(shopText["REMOVE_BUILDING_CONTENT"].Replace("%@", site.Name));
        constructionConfirm = () =>
        {
            if (game.InspectConstruction(site.Target, Now()) == site) game.DeleteEdit(site.Target);
        };
    }

    private void AnswerConstructionPrompt(bool? answer)
    {
        if (answer is not bool accept) return;
        var action = constructionConfirm;
        constructionPrompt = null;
        constructionConfirm = null;
        playUi(accept ? 37 : 38);
        if (!accept) return;
        DismissConstruction();
        action?.Invoke();
    }

    private void AddDecorConstructionControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(constructionPrompt, AnswerConstructionPrompt, add)) return;
        add = AddSidePanelControls(add, ShopLeft, "返回岛上", CloseDecorConstruction);
        add(DecorConstructionClose, "关闭施工详情", CloseDecorConstruction);
        if (inspectedConstruction is not { } site) return;
        if (site.Removable) add(DecorConstructionDelete, "拆除", AskRemoveConstruction);
        if (site.SecondsPerShell > 0)
        {
            add(DecorConstructionSpeed, "加速施工", SelectDecorSpeed);
            add(DecorConstructionStore, "贝壳商店", ShowIslandShellStore);
        }
    }

    private void DrawDecorConstruction(DrawingContext g, ManorHud hud)
    {
        if (inspectedConstruction is not { } worksite) return;
        var preview = content.Picture(worksite.Art);
        float scale = Math.Min(1f, Math.Min(265f / preview.Width, 238.5f / preview.Height));
        int w = (int)MathF.Round(preview.Width * scale), h = (int)MathF.Round(preview.Height * scale);
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), ShopLeft, 0);
        g.DrawImage(content.Picture("FieldInfo"), 721, 50);
        ShopLabel(g, hud, worksite.Name, 854, 66, ShopCream, 20);
        g.DrawImage(preview, new Rect(854-w/2, 234-h/2, w, h), new Rect(0, 0, preview.Width, preview.Height));
        if (worksite.Removable) ShopPicture(g, "FieldDelete", 727, 354);
        int duration = worksite.Duration;
        int left = worksite.Remaining(Now());
        int percent = (int)((duration - left) * 100L / duration);
        ManorApp.DrawInfoProgress(g, hud, content, percent, left, shopText["TIME_LEFT"]);
        int cost = worksite.Shells(Now());
        if (cost > 0)
        {
            ShopPicture(g, "FieldNote", 854, 543);
            hud.Wrap(g, content.Strings("FieldStrings")["VIPGOLD_QUICK_WORK"], new(730, 498, 249, 90),
                IpadUi.UiFontSize, new Color(239, 154, 74));
            g.DrawImage(content.Picture("FieldQuick"), DecorConstructionSpeed.X, DecorConstructionSpeed.Y);
            ShopLabel(g, hud, cost.ToString(), 755, 696, new Color(255, 0, 0), IpadUi.UiFontSize);
            g.DrawImage(content.Picture("IslandApartmentShop"), DecorConstructionStore.X, DecorConstructionStore.Y);
        }
        g.DrawImage(content.Picture("FieldClose"), DecorConstructionClose.X, DecorConstructionClose.Y);
        g.PopState();
        if (constructionPrompt != null)
        {
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            constructionPrompt.Draw(g, hud, content);
        }
    }
}
