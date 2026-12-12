using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private static readonly Rect DecorConstructionClose = new(945, 10, 69, 69);
    private static readonly Rect DecorConstructionSpeed = new(710, 625, 134, 109);
    private PlacedDecor? inspectedDecor;
    private ResidentMessageBox? decorSpeedPrompt;
    internal bool InDecorConstruction => inspectedDecor != null;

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
        game.Cancel();
        follow = false;
        LoadShopArt();
        inspectedDecor = target;
        return true;
    }

    private void CloseDecorConstruction()
    {
        playUi(38);
        inspectedDecor = null;
        decorSpeedPrompt = null;
    }

    internal bool DecorConstructionKey(KeyCode key)
    {
        if (!InDecorConstruction) return false;
        if (decorSpeedPrompt != null) AnswerDecorSpeed(decorSpeedPrompt.Key(key));
        else if (key is KeyCode.Back or KeyCode.Escape) CloseDecorConstruction();
        else if (key is KeyCode.Return or KeyCode.Space) SelectDecorSpeed();
        return true;
    }

    private void SelectDecorSpeed()
    {
        if (inspectedDecor is not {} item) return;
        int cost = game.DecorConstructionSpeedCost(item, Now());
        if (cost > 0)
            decorSpeedPrompt = game.State.Potatoes < cost ? ResidentMessageBox.Notice("超级贝壳不足。") :
                ResidentMessageBox.Confirm(content.Format($"使用 {cost} 个超级贝壳立即建成{game.Decor(item.Id).Name}？"));
    }

    private void AnswerDecorSpeed(bool? answer)
    {
        if (answer == null) return;
        decorSpeedPrompt = null;
        if (answer == true && inspectedDecor is {} item && game.SpeedDecorConstruction(item, Now()))
            CloseDecorConstruction();
    }

    private void AddDecorConstructionControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(decorSpeedPrompt, AnswerDecorSpeed, add)) return;
        add = AddSidePanelControls(add, ShopLeft, "返回岛上", CloseDecorConstruction);
        add(DecorConstructionClose, "关闭施工详情", CloseDecorConstruction);
        if (inspectedDecor is {} item && game.DecorConstructionSpeedCost(item, Now()) > 0)
            add(DecorConstructionSpeed, "加速施工", SelectDecorSpeed);
    }

    private void DrawDecorConstruction(DrawingContext g, ManorHud hud)
    {
        var worksite = inspectedDecor!;
        var decor = game.Decor(worksite.Id);
        var preview = content.Picture(decor.Art);
        float scale = Math.Min(1f, Math.Min(265f / preview.Width, 238.5f / preview.Height));
        int w = (int)MathF.Round(preview.Width * scale), h = (int)MathF.Round(preview.Height * scale);
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), ShopLeft, 0);
        g.DrawImage(content.Picture("FieldInfo"), 721, 50);
        ShopLabel(g, hud, decor.Name, 854, 66, ShopCream, 20);
        g.DrawImage(preview, new Rect(854-w/2, 234-h/2, w, h), new Rect(0, 0, preview.Width, preview.Height));
        int duration = Math.Max(1, worksite.ConstructionDuration > 0 ? worksite.ConstructionDuration : decor.BuildSeconds);
        int left = (int)Math.Clamp(worksite.ConstructionReady - Now(), 0, duration);
        int percent = (int)((duration - left) * 100L / duration);
        ManorApp.DrawInfoProgress(g, hud, content, percent, left, shopText["TIME_LEFT"]);
        int cost = game.DecorConstructionSpeedCost(worksite, Now());
        if (cost > 0)
        {
            ShopSprite(g, "buttonusemoney1", 776, 679);
            ShopLabel(g, hud, cost.ToString(), 776, 696, ShopBrown, 19);
        }
        g.DrawImage(content.Picture("FieldClose"), DecorConstructionClose.X, DecorConstructionClose.Y);
        g.PopState();
        if (decorSpeedPrompt != null)
        {
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            decorSpeedPrompt.Draw(g, hud, content);
        }
    }
}
