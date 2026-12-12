using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private const int ShellTreeId = GoldenIslandGame.ShellTreeId;
    private static readonly Rect ShellTreeClose = new(945,10,69,69), ShellTreeGain = new(775,675,143,49);
    private static readonly Color TreeCream = new(255,255,204);
    private ResidentMessageBox? shellTreeNotice;
    private bool treeExpiryNotice, treeGainWasVisible;
    private int treeReward;
    private double treeRewardStart;

    internal bool InShellTreeWindow { get; private set; }
    internal bool InShellTreeNotice => shellTreeNotice != null;
    internal Rect? ShellTreeFlagBounds => game.GetShellTree(Now()) is {} tree ? TreeFlag(tree) : null;

    private IslandEditImage TreeImage(IslandTile site) =>
        DecorImage(ShellTreeId,site,game.EditFlip(new(ShellTreeId,site)));

    private string TreeText(string key) => content.Strings("ShellTreeText")[key];

    private Rect? TreeFlag(IslandShellTreeStatus tree)
    {
        if (!tree.Ready && !tree.Expired) return null;
        var e = TreeImage(tree.Site);
        var body = e.Bounds(tree.Site,e.Flipped);
        int x = (int)Math.Round(body.X + body.Width * .5f - camera.X);
        double bob = 3 * (1 - Math.Abs(animation % .8 / .4 - 1));
        int bottom = (int)Math.Round(body.Y - 15 - camera.Y - bob);
        return tree.Expired ? new(x-23,bottom-46,46,46) : new(x-39,bottom-82,79,82);
    }

    private bool TapShellTreeFlag(Vector2 click, long now)
    {
        if (game.GetShellTree(now) is not {} tree || TreeFlag(tree) is not {} flag || !ManorHud.Inside(flag,click)) return false;
        game.Cancel();
        if (tree.Expired) OpenTreeExpiry();
        else CollectTree(now);
        return true;
    }

    private bool TapShellTreeBody(Vector2 world, long now, float otherDepth)
    {
        if (game.GetShellTree(now) is not {} tree) return false;
        var e = TreeImage(tree.Site);
        if (e.Depth < otherDepth || !ManorHud.Inside(e.Bounds(tree.Site,e.Flipped),world)) return false;
        game.Cancel();
        follow = false;
        if (tree.Expired) OpenTreeExpiry();
        else
        {
            playUi(ShellTreeId);
            InShellTreeWindow = true;
            treeGainWasVisible = tree.Ready;
        }
        return true;
    }

    private void OpenTreeExpiry()
    {
        InShellTreeWindow = false;
        treeExpiryNotice = true;
        shellTreeNotice = ResidentMessageBox.Notice(TreeText("SUPER_SHELL_TREE_EXPIRE"));
    }

    private void CollectTree(long now)
    {
        InShellTreeWindow = false;
        int amount = game.HarvestShellTree(now);
        if (amount > 0)
        {
            treeReward = amount;
            treeRewardStart = animation;
        }
        else if (game.GetShellTree(now) is { Expired: true }) OpenTreeExpiry();
        else
        {
            treeExpiryNotice = false;
            shellTreeNotice = ResidentMessageBox.Notice(TreeText("GROWTH_VALUE_NOT_ENOUGH"));
        }
    }

    private void EndTreeNotice(bool acknowledge)
    {
        if (acknowledge && treeExpiryNotice) game.RemoveExpiredShellTree(Now());
        treeExpiryNotice = false;
        shellTreeNotice = null;
    }

    private bool TreeCollectible => game.GetShellTree(Now()) is { Ready: true, Expired: false };

    private void AddShellTreeControls(Action<Rect, string, Action> add)
    {
        if (shellTreeNotice != null)
        {
            Rect bounds = shellTreeNotice.ConfirmBounds;
            if (treeExpiryNotice)
                bounds = new((int)Math.Round(512 + (bounds.X - 512) * 1.2), (int)Math.Round(384 + (bounds.Y - 384) * 1.2),
                    (int)Math.Round(bounds.Width * 1.2), (int)Math.Round(bounds.Height * 1.2));
            add(bounds, "确定", () => EndTreeNotice(true));
            return;
        }
        add = AddSidePanelControls(add, 683, "关闭贝壳树", () => InShellTreeWindow = false);
        add(ShellTreeClose, "关闭贝壳树", () => { playUi(38); InShellTreeWindow = false; });
        if (TreeCollectible) add(ShellTreeGain, "收取贝壳", () => { playUi(37); CollectTree(Now()); });
    }

    internal bool ShellTreeKey(KeyCode key)
    {
        if (shellTreeNotice != null)
        {
            if (key is KeyCode.Escape or KeyCode.Back) EndTreeNotice(false);
            else if (key is KeyCode.Return or KeyCode.Space) EndTreeNotice(true);
            return true;
        }
        if (!InShellTreeWindow) return false;
        if (key is KeyCode.Escape or KeyCode.Back) { playUi(38); InShellTreeWindow = false; }
        else if (key is KeyCode.Return or KeyCode.Space && treeGainWasVisible) { playUi(37); CollectTree(Now()); }
        return true;
    }

    private void DrawShellTreeFlag(DrawingContext g, long now)
    {
        if (game.Planting || game.PendingDecor != null || game.PendingBuild != null ||
            game.GetShellTree(now) is not {} tree || TreeFlag(tree) is not {} r) return;
        g.DrawImage(content.Picture(tree.Expired ? "WaterTower_npcalarm" : "ProductionFlag"),r.X,r.Y);
        if (!tree.Expired) g.DrawImage(content.Picture("HudShell"),r.X+20,r.Y+21);
    }

    private void DrawShellTreeWindow(DrawingContext g, ManorHud hud)
    {
        if (game.GetShellTree(Now()) is not {} tree) { InShellTreeWindow = false; return; }
        treeGainWasVisible = tree.Ready && !tree.Expired;
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("WaterTower_cropstoreback"),683,0);
        void Picture(string key, int x, int y, float scale = 1)
        {
            var image = content.Picture(key);
            int w = (int)Math.Round(image.Width*scale), h = (int)Math.Round(image.Height*scale);
            g.DrawImage(image,x-w/2,y-h/2,w,h);
        }
        Picture("WaterTower_cropinfoback",854,242);
        ShopLabel(g,hud,game.Decor(ShellTreeId).Name,854,103,TreeCream);
        Picture("GoldenIslandDecor32015",854,261,.9f);
        RestaurantSprite(g,"word_frame2",854,443);
        hud.Wrap(g,TreeText("SUPER_SHELL_TREE_HINT"),new(755,401,199,84),15,TreeCream);
        if (!tree.Expired)
        {
            if (!tree.Ready)
            {
                string growth = TreeText("GROWTH_VALUE").Replace("%d/%d",$"{tree.Growth}/{tree.TargetGrowth}");
                ShopLabel(g,hud,growth,888,520,new Color(102,0,0));
                Picture("ShellTreeGrowth",743,530);
                var back = content.Picture("WaterTower_progressbarback");
                g.DrawImage(back,777,540-back.Height/2);
                var fill = content.Picture("WaterTower_progressbar");
                int w = fill.Width*tree.Growth/tree.TargetGrowth;
                if (w > 0) g.DrawImage(fill,new Rect(777,540-fill.Height/2,w,fill.Height),new Rect(0,0,w,fill.Height));
            }
            if (tree.CountingDown && !tree.Ready) Clock("MATURE_COUNT_DOWN",tree.HarvestRemainingSeconds,574);
            if (tree.LifetimeRemainingSeconds >= 0) Clock("TIME_LEFT",tree.LifetimeRemainingSeconds,638);
            if (treeGainWasVisible) Picture("ShellTreeHarvest",847,699);
        }
        g.DrawImage(content.Picture("WaterTower_buttonclose1"),ShellTreeClose.X,ShellTreeClose.Y);
        g.PopState();

        void Clock(string key, long seconds, int y)
        {
            var back = content.Picture("WaterTower_croptimeback");
            int w = (int)Math.Round(back.Width*1.2);
            g.DrawImage(back,854-w/2,y-back.Height/2,w,back.Height);
            string label = TreeText(key).Replace("%d小时",content.Format($"{seconds/3600}小时"))
                .Replace("%d分",content.Format($"{seconds/60%60}分")).Replace("%d秒",content.Format($"{seconds%60}秒"));
            ShopLabel(g,hud,label,854,y,TreeCream,20);
        }
    }

    private void DrawShellTreeNotice(DrawingContext g, ManorHud hud)
    {
        if (treeExpiryNotice)
        {
            var scale = Transform2D.Identity;
            scale.M00 = scale.M11 = 1.2f;
            scale.M02 = 512*(1-scale.M00); scale.M12 = 384*(1-scale.M11);
            g.PushTransform(scale);
        }
        shellTreeNotice!.Draw(g,hud,content);
        if (treeExpiryNotice) g.PopTransform();
    }

    private void DrawShellTreeOutput(DrawingContext g)
    {
        if (treeReward == 0) return;
        double elapsed = animation-treeRewardStart;
        if (elapsed >= 3) { treeReward=0; return; }
        int x = width/2, bottom = height/2 - 60 - (int)Math.Round(30*elapsed);
        int alpha = (int)Math.Round(255*(1-elapsed/3));
        var shell = content.Picture("HudShell");
        var digits = content.Picture("HudNumbers");
        int w = IpadUi.FontWidth, h = IpadUi.FontHeight, columns = digits.Width/w;
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255,255,255,alpha));
        g.DrawImage(shell,x-shell.Width/2,bottom-shell.Height);
        g.SetColor(new Color(255,240,0,alpha));
        int left = x+20, top = bottom-(shell.Height+h)/2;
        foreach (char digit in "+"+treeReward.ToString(CultureInfo.InvariantCulture))
        {
            int index = digit-32;
            g.DrawImage(digits,new Rect(left,top,w,h),new Rect(index%columns*w,index/columns*h,w,h));
            left += w;
        }
        g.PopState();
    }
}
