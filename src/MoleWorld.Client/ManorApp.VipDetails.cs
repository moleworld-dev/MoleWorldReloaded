using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.UI.Containers;
using WindEngine.UI.Layout;
using WindEngine.UI.Scrolling;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // VIPLayer.showWithTarget:selector: caps the display at four, independently of income bonuses.
    private const int LastVipCard = 4, VipCardWidth = 500;
    private readonly UiScrollViewNode vipCards = new()
    {
        BounceEnabled = false, InertiaEnabled = false, WheelScrollAmount = 125
    };
    private Page vipReturnPage;
    private Rect VipDetailClose => new(ScreenControlsViewport.X + ScreenControlsViewport.Width - 79,
        ScreenControlsViewport.Y + 10, 69, 69);
    private Rect VipShopButton => new(729, 118, 145, 61);

    private void ShowVipDetails(Page origin)
    {
        vipReturnPage = origin;
        vipDetails = true;
        vipTutorialPage = 0;
        vipCards.SetScrollOffset(0, 0);
        page = Page.Vip;
    }

    private void BuildVipDetailControls()
    {
        var safe = ScreenControlsViewport;
        vipCards.Layout = DialogLayout(new(safe.X, 242, safe.Width, 389));
        vipCards.ClearChildren();
        vipCards.AddChild(new UiPanelNode
        {
            Layout = UiLayoutSpec.Absolute(0, 0, (LastVipCard + 1) * VipCardWidth + 20, 389)
        });
        dialogButtons.AddChild(vipCards);
        AddDialogButton(dialogButtons, VipDetailClose, "关闭会员页", BackVip, focusable: false);
        AddDialogButton(dialogButtons, VipShopButton, "贝壳商店", () =>
        {
            PlayFarmSound(37);
            vipDetails = false;
            if (vipReturnPage == Page.Island)
            {
                page = Page.Island;
                island!.OpenIslandShellStore();
            }
            else OpenShellStore();
        }, focusable: false);
    }

    private void DrawVipDetails(DrawingContext g)
    {
        Rect view = ScreenViewport;
        g.ColorizeImages = false;
        g.Color = new Color(239, 170, 66);
        g.FillRect(view);
        ManorStore.DrawHeader(g, content.Picture("IpadStoreBack"), view);
        var strip = content.Picture("IpadStoreBottomStrip");
        g.DrawImage(strip, view.X, 201, view.Width, strip.Height);
        DrawVipImage(g, "StoreVipTitle", 512, 55);
        var wing = content.Retail.Get("StoreVipWing");
        g.DrawImage(wing, 200, 118, 76, 58);
        g.DrawImage(wing, 754, 120);
        g.DrawImageMirror(wing, new Rect(917, 142, 48, 37), new(0, 0, wing.Width, wing.Height), true);
        g.DrawImage(content.Picture("IpadButtonClose"), VipDetailClose.X, VipDetailClose.Y);

        var shop = VipShopButton;
        g.DrawImage(content.Retail.Get("StoreVipRecharge"), shop.X, shop.Y);
        CouponText(g, "免费领取", shop.X + 65, 190, 16, ManorHud.Ink);
        int tier = Math.Min(LastVipCard, Game.VipTier);
        DrawVipImage(g, "WaterTower_progressbarback", 512, 148);
        int progress = tier == LastVipCard ? 100 : 100 * Game.Level / CatalogItem.ClubLevelRequirement(tier + 1);
        var bar = content.Picture("WaterTower_progressbar");
        int length = bar.Width * progress / 100;
        if (length > 0) g.DrawImage(bar, new Rect(512 - bar.Width / 2, 148 - bar.Height / 2, length, bar.Height),
            new(0, 0, length, bar.Height));
        CouponText(g, $"VIP {tier}", 342, 148, 25, ManorHud.Ink);
        CouponText(g, content.Format($"您当前的 VIP 等级为 {tier}"), 512, 190, 22, ManorHud.Ink);
        if (tier < LastVipCard)
        {
            CouponText(g, $"VIP {tier + 1}", 680, 148, 25, ManorHud.Ink);
            DrawVipImage(g, "StoreVipBottom", 512, 708);
            int level = CatalogItem.ClubLevelRequirement(tier + 1);
            CouponText(g, content.Format($"庄园达到 {level} 级可升至 VIP {tier + 1}"), 531, 708, 21, ManorHud.Ink);
        }
        // VIPItems uses 500-pixel cells at offset 100. The artwork is centered 160 pixels into each cell.
        int first = ScreenControlsViewport.X + 260 - (int)MathF.Round(vipCards.ScrollX);
        for (int i = 0; i <= LastVipCard; i++)
        {
            int x = first + VipCardWidth * i;
            if (x + 232 < view.X || x - 232 >= view.X + view.Width) continue;
            DrawVipCard(g, i, x);
            if (i > tier) DrawVipImage(g, "StoreVipCover", x - 1, 429);
        }
    }

    private void DrawVipCard(DrawingContext g, int tier, int x)
    {
        DrawVipImage(g, "StoreVipCard", x, 438);
        CouponText(g, tier == 0 ? "冲级大礼包" : $"VIP {tier}", x, 283, 28, ManorHud.Ink);
        int level = tier == 0 ? FarmGame.LevelGifts[0].Level : CatalogItem.ClubLevelRequirement(tier);
        CouponText(g, content.Format($"庄园 {level} 级解锁"), x, 327, 21, ManorHud.Brown);
        if (tier == 0)
        {
            var gift = FarmGame.LevelGifts[0];
            DrawVipImage(g, "QuestXp", x - 120, 411);
            DrawVipImage(g, "HudGold", x + 48, 411);
            DrawVipImage(g, "QuestShell", x - 120, 492);
            content.DrawCoupon(g, gift.CouponId, new(x + 24, 466, 48, 52));
            CouponText(g, $"×{gift.Experience}", x - 49, 411, 23, ManorHud.Ink);
            CouponText(g, $"×{gift.Coins}", x + 119, 411, 23, ManorHud.Ink);
            CouponText(g, $"×{gift.Shells}", x - 49, 492, 23, ManorHud.Ink);
            CouponText(g, $"×{gift.Coupons}", x + 119, 492, 23, ManorHud.Ink);
            CouponText(g, Game.HasClaimedLevelGift(level) ? "已领取" : "每个礼包仅限领取一次。", x, 561, 20, ManorHud.Ink);
            return;
        }

        int y = 384;
        if (tier == 1) Feature("CameraFramesButton", "相框");
        foreach (var tool in VipTools)
            if (FarmGame.VipToolTier(tool.Tool) == tier) Feature(tool.Image, tool.Label);
        if (tier == 3) Feature("HomeVipHideResidents", "隐藏居民");
        foreach (var item in VipOffers[tier])
        {
            if (y > 571) break;
            if (content.Catalog.Icon(item.Id) is not { } icon) continue;
            float scale = 50f / Math.Max(icon.Source.Width, icon.Source.Height);
            int w = (int)(icon.Source.Width * scale), h = (int)(icon.Source.Height * scale);
            icon.Draw(g, content, new(x - 143 - w / 2, y - h / 2, w, h));
            Label(item.Name);
        }

        void Feature(string image, string name)
        {
            g.DrawImage(content.Picture(image), x - 168, y - 25, 50, 50);
            Label(name);
        }
        void Label(string text)
        {
            hud.Text(g, text, x - 92, y - hud.LineHeight(21) / 2, 21, ManorHud.Ink);
            y += 62;
        }
    }

    // Retail vip_content was downloaded. Show real local tools and representative items at each tier.
    private static readonly ILookup<int, CatalogItem> VipOffers = ManorCatalog.Default.Items
        .Where(item => item.ClubTier > 0 && item.ShopType is 1 or 2 && item.HasPrice &&
            item.Level <= CatalogItem.ClubLevelRequirement(item.ClubTier))
        .ToLookup(item => item.ClubTier);
}
