using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string VipTutorialKey = "manor/vip-tutorial.bin";
    private const int LastVipTutorialPage = 3;
    private static readonly (VipTool Tool, string Image, string Label, int X, int Y)[] VipTools =
    [
        (VipTool.HarvestFlowers, "HomeVipHarvestFlowers", "收获全部鲜花", 316, 369),
        (VipTool.HarvestFruit, "HomeVipHarvestFruit", "收获全部水果", 446, 369),
        (VipTool.GainAllOutput, "HomeVipGainAllOutput", "收取全部产出", 576, 369),
        (VipTool.AccelerateCrops, "HomeVipAccelerateCrops", "加速作物", 706, 369),
        (VipTool.AccelerateBuildings, "HomeVipAccelerateBuildings", "加速建筑", 316, 499),
        (VipTool.AccelerateFlowers, "HomeVipAccelerateFlowers", "加速鲜花", 446, 499)
    ];
    private ResidentMessageBox? vipDialog;
    private VipToolQuote? pendingVipTool;
    private int vipTutorialPage;
    private int? vipFocus;
    private bool vipTutorialSeen, vipDetails;

    internal bool InVip => page == Page.Vip;
    internal int VipTutorialPage => vipTutorialPage;
    internal bool InVipDetails => InVip && vipDetails;
    internal bool InVipDialog => InVip && vipDialog != null;
    internal bool VipResidentsVisible => crowd.ShowResidentActors;
    private int VipControlsVariant => HashCode.Combine(vipTutorialPage, vipDetails, VipResidentsVisible);

    private void OpenVip()
    {
        vipTutorialSeen |= Storage?.UserData.Read(VipTutorialKey) is [1];
        vipTutorialPage = Game.VipTier == 0 && !vipTutorialSeen ? 1 : 0;
        if (vipTutorialPage != 0)
        {
            vipTutorialSeen = true;
            Storage?.UserData.Write(VipTutorialKey, [1]);
        }
        vipFocus = null;
        vipDetails = false;
        vipDialog = null;
        pendingVipTool = null;
        page = Page.Vip;
        PlayFarmSound(37);
    }

    private void DrawVip(DrawingContext g)
    {
        g.ColorizeImages = false;
        if (vipTutorialPage != 0)
        {
            g.Color = new Color(0, 0, 0);
            g.FillRect(0, 0, Width, Height);
            g.DrawImage(content.Picture($"HomeVipTutorial{vipTutorialPage}"), 0, 0);
            var close = VipClose(true);
            g.DrawImage(content.Picture("IpadButtonClose"), close.X, close.Y);
            for (int i = 1; i <= LastVipTutorialPage; i++)
            {
                g.Color = i == vipTutorialPage ? ManorHud.Cream : new Color(152, 152, 152);
                g.FillRect(VipDot(i) - 3, 711, 6, 8);
                g.FillRect(VipDot(i) - 4, 712, 8, 6);
            }
            if (vipTutorialPage == LastVipTutorialPage)
                CouponText(g, "单机版每升 5 级解锁一档 VIP，点击右侧进入会员功能。", 512, 744, 22, ManorHud.Cream);
            return;
        }

        if (vipDetails) { DrawVipDetails(g); return; }
        DrawScene(g, showFarmAmounts: true);
        DrawManorHud(g);
        g.ColorizeImages = false;
        DrawVipImage(g, "HomeVipBoard", 512, 384);
        DrawVipImage(g, "HomeVipTitle", 512, 256);
        for (int i = 0; i < VipTools.Length + 2; i++)
        {
            var (image, bounds) = VipButton(i);
            g.DrawImage(content.Picture(image), bounds.X, bounds.Y);
            if (vipFocus == i)
            {
                g.Color = ManorHud.Cream;
                g.DrawRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }
        var panelClose = VipClose(false);
        g.DrawImage(content.Picture("IpadButtonClose"), panelClose.X, panelClose.Y);
        vipDialog?.Draw(g, hud, content);
    }

    private void DrawVipImage(DrawingContext g, string name, int x, int y)
    {
        var image = content.Picture(name);
        g.DrawImage(image, x - image.Width / 2, y - image.Height / 2);
    }

    private (string Image, Rect Bounds) VipButton(int index)
    {
        if (index < VipTools.Length)
        {
            var (_, name, _, x, y) = VipTools[index];
            return (name, new(x - 39, y - 39, 78, 78));
        }
        if (index == VipTools.Length)
            return (VipResidentsVisible ? "HomeVipHideResidents" : "HomeVipShowResidents", new(537, 460, 78, 78));
        return ("HomeVipDetails", new(652, 233, 80, 47));
    }

    private static int VipDot(int page) => 512 + (page - 2) * 18;
    private static Rect VipClose(bool tutorial) => tutorial ? new(945, 10, 69, 69) : new(743, 201, 69, 69);

    private void BuildVipControls()
    {
        if (vipDetails) { BuildVipDetailControls(); return; }
        if (vipTutorialPage != 0)
        {
            Add(new(0, 0, Width / 2, Height), "上一页", () => StepVipTutorial(-1));
            Add(new(Width / 2, 0, Width / 2, Height), vipTutorialPage == LastVipTutorialPage ? "进入会员功能" : "下一页",
                () => StepVipTutorial(1));
            for (int i = 1; i <= LastVipTutorialPage; i++)
            {
                int target = i;
                Add(new(VipDot(i) - 9, 696, 18, 38), content.Format($"教程第 {i} 页"), () => vipTutorialPage = target);
            }
        }
        else
        {
            for (int i = 0; i < VipTools.Length + 2; i++)
            {
                int index = i;
                string label = index < VipTools.Length ? VipTools[index].Label :
                    index == VipTools.Length ? (VipResidentsVisible ? "隐藏居民" : "显示居民") : "会员详情";
                Add(VipButton(index).Bounds, label, () =>
                {
                    vipFocus = null;
                    ActivateVipButton(index);
                });
            }
        }
        Add(VipClose(vipTutorialPage != 0), "关闭会员页", BackVip);

        void Add(Rect bounds, string label, Action action) =>
            AddDialogButton(dialogButtons, bounds, label, action, focusable: false);
    }

    private void ReleaseVipGesture(Vector2 point)
    {
        if (!drag)
        {
            if (vipTutorialPage == 0 && !vipDetails) vipFocus = null;
            return;
        }
        Vector2 delta = point - pressPoint;
        if (vipTutorialPage != 0 && Math.Abs(delta.X) >= 48 && Math.Abs(delta.X) > Math.Abs(delta.Y))
            StepVipTutorial(delta.X < 0 ? 1 : -1);
    }

    private void KeyVip(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) { BackVip(); return; }
        if (vipTutorialPage != 0)
        {
            if (key == KeyCode.Left) StepVipTutorial(-1);
            if (key is KeyCode.Right or KeyCode.Return or KeyCode.Space) StepVipTutorial(1);
            return;
        }
        if (vipDetails)
        {
            if (key is KeyCode.Left or KeyCode.Right)
                vipCards.SetScrollOffset(vipCards.ScrollX + (key == KeyCode.Left ? -VipCardWidth : VipCardWidth), 0);
            return;
        }
        int count = VipTools.Length + 2;
        if (key is KeyCode.Tab or KeyCode.Right or KeyCode.Down) vipFocus = ((vipFocus ?? -1) + 1) % count;
        if (key is KeyCode.Left or KeyCode.Up) vipFocus = ((vipFocus ?? 0) - 1 + count) % count;
        if (key is KeyCode.Return or KeyCode.Space) ActivateVipButton(vipFocus ?? 0);
    }

    private void StepVipTutorial(int direction)
    {
        vipTutorialPage = Math.Max(1, vipTutorialPage + direction);
        if (vipTutorialPage > LastVipTutorialPage) vipTutorialPage = 0;
    }

    private void BackVip()
    {
        PlayFarmSound(38);
        if (vipDetails)
        {
            vipDetails = false;
            page = vipReturnPage;
            return;
        }
        vipTutorialPage = 0;
        page = Page.Manor;
        hud.Wake();
    }

    private void ActivateVipButton(int index)
    {
        if (index < VipTools.Length && Game.IsVipToolBusy(VipTools[index].Tool)) return;
        PlayFarmSound(37);
        if (index == VipTools.Length + 1) { ShowVipDetails(Page.Vip); return; }
        if (index == VipTools.Length)
        {
            if (Game.VipTier < 3) RequireVipTier(3);
            else crowd.ShowResidentActors = !crowd.ShowResidentActors;
            return;
        }

        var quote = Game.GetVipToolQuote(VipTools[index].Tool, CurrentTime);
        if (Game.VipTier < quote.RequiredTier) { RequireVipTier(quote.RequiredTier); return; }
        if (quote.Targets == 0) { ShowNoVipTargets(quote.Tool); return; }
        if (quote.Shells == 0) { UseVipTool(quote); return; }
        if (Game.BonusCurrency < quote.Shells)
        {
            vipDialog = ResidentMessageBox.Confirm(FieldString("NO_VIPGOLD_CONTENT"));
            return;
        }
        pendingVipTool = quote;
        string key = quote.Tool switch
        {
            VipTool.AccelerateCrops => "ONE_KEY_PLANT_CROPS_MESSAGE",
            VipTool.AccelerateFlowers => "ONE_KEY_PLANT_FLOWERS_MESSAGE",
            _ => "ONE_KEY_ACCELERATE_BUILDING_MESSAGE"
        };
        vipDialog = ResidentMessageBox.Confirm(FieldString(key).Replace("%d", quote.Shells.ToString()));
    }

    private void ShowNoVipTargets(VipTool tool) =>
        vipDialog = ResidentMessageBox.Notice(FieldString(tool switch
        {
            VipTool.HarvestFlowers => "NO_MATURE_FLOWERS_MESSAGE",
            VipTool.HarvestFruit => "NO_MATURE_FRUIT_MESSAGE",
            VipTool.GainAllOutput => "NO_OUTPUT_MESSAGE",
            VipTool.AccelerateCrops => "NO_IMMATURE_CROPS_MESSAGE",
            VipTool.AccelerateFlowers => "NO_IMMATURE_FLOWERS_MESSAGE",
            _ => "NO_UNFINISHED_BUILDINGS_MESSAGE"
        }));

    private void RequireVipTier(int tier) =>
        vipDialog = ResidentMessageBox.Confirm(FieldString("NEED_VIP_LEVEL_TIPS").Replace("%d", tier.ToString()));

    private void AnswerVip(bool? answer)
    {
        if (answer is not bool confirmed) return;
        bool notice = vipDialog?.IsNotice == true;
        PlayFarmSound(confirmed || notice ? 37 : 38);
        var quote = pendingVipTool;
        pendingVipTool = null;
        vipDialog = null;
        if (!confirmed || notice) return;
        if (quote is { } approved) UseVipTool(approved);
        else OpenShellStore();
    }

    private void UseVipTool(VipToolQuote quote)
    {
        var result = Game.UseVipTool(quote, CurrentTime);
        if (result == VipToolResult.Applied)
        {
            PlayFarmSound(100);
            if (quote.Shells > 0)
                farmAmounts.Add((camera + new Vector2(Width / 2, Height / 2 - scene.TileHeight * 2),
                    -quote.Shells, "FieldShell", animationTime));
            SaveProgress();
        }
        else if (result == VipToolResult.Locked) RequireVipTier(quote.RequiredTier);
        else if (result == VipToolResult.NoTargets) ShowNoVipTargets(quote.Tool);
        else if (result == VipToolResult.InsufficientFunds)
            vipDialog = ResidentMessageBox.Confirm(FieldString("NO_VIPGOLD_CONTENT"));
        else if (result == VipToolResult.QuoteChanged)
            vipDialog = ResidentMessageBox.Notice("庄园状态已变化，请重新打开此功能。");
    }
}
