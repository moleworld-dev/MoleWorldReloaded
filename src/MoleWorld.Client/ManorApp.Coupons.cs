using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private readonly record struct CouponIllustration(int Id, string Name, string Description, int SourceId, string? ArchiveVersion = null);
    private Dictionary<string, string>? couponLabels;
    private CouponIllustration[] couponIllustrations = [];
    private bool couponShelf, couponKeyboard;
    private int couponFocus, couponInfo, couponReward;
    private Vector2 couponInfoPoint;
    private ResidentMessageBox? couponDialog;
    internal bool InCouponCenter => page == Page.Coupons;
    private static readonly Rect CouponTable = new(36, 222, 952, 546);
    private readonly ManorListScroll couponList = new(CouponTable);
    private static readonly Color CouponInk = new(72, 44, 20);
    private int CouponRowCount => couponShelf ? ManorCoupons.Offers.Count : (couponIllustrations.Length + 5) / 6;

    private void OpenCouponCenter()
    {
        if (couponLabels == null)
        {
            using var doc = JsonDocument.Parse(content.Data("CouponFrameData"));
            var root = doc.RootElement;
            couponLabels = root.GetProperty("labels").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
            var archived = root.GetProperty("archived").EnumerateArray().Select(row => new CouponIllustration(
                row.GetProperty("id").GetInt32(), row.GetProperty("name").GetString()!,
                row.GetProperty("description").GetString()!, row.GetProperty("source").GetInt32(),
                row.GetProperty("version").GetString()!));
            couponIllustrations = ManorCoupons.All.Select(gem => new CouponIllustration(gem.Id, gem.Name, gem.Description, gem.PlantId))
                .Concat(archived).ToArray();
            couponList.PointerScrolled = () => couponInfo = 0;
        }
        SwitchCouponTab(false);
        couponDialog = null;
        couponReward = 0;
        page = Page.Coupons;
        PlayFarmSound(37);
    }

    private void SwitchCouponTab(bool shelf)
    {
        couponShelf = shelf;
        couponFocus = couponInfo = 0;
        couponList.SetContentLength(CouponRowCount * 200);
        couponList.SetButtons(CouponButtons(), _ => DismissCouponInfo());
        couponList.ScrollTo(0);
        couponKeyboard = false;
    }

    private void CrystalSprite(DrawingContext g, string key, int x, int y, int w = 0, int h = 0)
    {
        Rect src = content.CouponRegions[key];
        if (w == 0) w = src.Width;
        if (h == 0) h = src.Height;
        g.DrawImage(content.Picture("CouponAtlas"), new(x - w/2, y - h/2, w, h), src);
    }

    private void CouponText(DrawingContext g, string text, int x, int y, int size, Color color) =>
        hud.Text(g, text, x - hud.TextWidth(text, size) / 2, y - hud.LineHeight(size) / 2, size, color);

    private void DrawCouponCenter(DrawingContext g)
    {
        DrawScene(g);
        g.SetColorizeImages(false);
        g.SetColor(new Color(239, 170, 66));
        g.FillRect(0, 53, 1024, 160);
        g.FillRect(36, 213, 952, 546);
        g.DrawImage(content.Picture("IpadStoreBack"), 0, 0);
        CrystalSprite(g, "title_exchangeCenter", 512, 60);
        CrystalSprite(g, "button_back_" + (couponShelf ? "selected" : "unselected"), 160, 174);
        CrystalSprite(g, "title_exchangeFunction", 160, 174);
        CrystalSprite(g, "button_back_" + (couponShelf ? "unselected" : "selected"), 420, 174);
        CrystalSprite(g, "title_illustrations", 420, 174);
        if (couponShelf) CouponText(g, "拉姆兑换 · 单机配方", 790, 174, 20, CouponInk);
        var close = content.Picture("IpadButtonClose");
        g.DrawImage(close, 1014 - close.Width, 10);
        CrystalSprite(g, "table_back_top", 515, 209, 956, 12);
        CrystalSprite(g, "table_back_lefttop", 31, 209);
        CrystalSprite(g, "table_back_righttop", 994, 209);
        CrystalSprite(g, "table_back_left", 31, 491, 12, 556);
        CrystalSprite(g, "table_back_right", 994, 491, 12, 556);
        couponList.Draw(g, DrawCouponRows);
        if (couponInfo != 0) DrawCouponInformation(g);
        couponDialog?.Draw(g, hud, content);
    }

    private void DrawCouponRows(DrawingContext g)
    {
        float offset = couponList.Offset;
        for (int row = (int)(offset / 200); row < CouponRowCount; row++)
        {
            int top = CouponTable.Y + row * 200;
            if (top - offset >= Height) break;
            if (couponShelf) DrawCouponOffer(g, row, top + 100);
            else DrawCouponCollection(g, row, top);
        }
    }

    private void DrawCouponCollection(DrawingContext g, int row, int top)
    {
        for (int col = 0; col < 6; col++)
        {
            int index = row * 6 + col;
            if (index >= couponIllustrations.Length) break;
            var gem = couponIllustrations[index];
            int x = 36 + (2 * col + 1) * 952 / 12, y = top + 76;
            CrystalSprite(g, "exchange_element_back", x, y);
            if (gem.ArchiveVersion == null)
                CrystalSprite(g, gem.Id.ToString(CultureInfo.InvariantCulture), x, y - 15);
            else
                DrawCouponRewardIcon(g, gem.SourceId, x, y - 15, 100);
            CrystalSprite(g, "coupon_mask", x, y + 43);
            CouponText(g, gem.Name, x, y + 84, IpadUi.UiFontSize, Color.Black);
            string caption = gem.ArchiveVersion is {} version ? content.Format($"旧版 {version}") : $"X {Game.CouponCount(gem.Id)}";
            CouponText(g, caption, x, y + 106, 16, new(102, 0, 0));
            if (couponKeyboard && couponFocus == index) CouponOutline(g, x, y);
        }
    }

    private void DrawCouponOffer(DrawingContext g, int row, int y)
    {
        var offer = ManorCoupons.Offers[row];
        CrystalSprite(g, "exchange_row_back", 382, y);
        CrystalSprite(g, "exchange_arrow", 754, y);
        CrystalSprite(g, "exchange_element_back", 868, y);
        for (int i = 0; i < offer.Costs.Count; i++)
        {
            var cost = offer.Costs[i];
            int x = 112 + i * 108, count = Game.CouponCount(cost.Id);
            CrystalSprite(g, cost.Id.ToString(CultureInfo.InvariantCulture), x, y - 12, 54, 59);
            CouponText(g, $"{count}/{cost.Count}", x, y + 31, 20, count >= cost.Count ? CouponInk : new(160, 36, 18));
        }
        DrawCouponRewardIcon(g, offer.RewardId, 868, y - 8, 110);
        CouponText(g, ManorCoupons.RewardName(offer.RewardId) + " ×" + offer.Quantity, 868, y + 60, 18, CouponInk);
        if (couponKeyboard && couponFocus == row) CouponOutline(g, 868, y);
    }

    private void DrawCouponRewardIcon(DrawingContext g, int id, int x, int y, int max)
    {
        if (id == 701)
        {
            var coin = content.Picture("HudGold");
            g.DrawImage(coin, x - coin.Width / 2, y - coin.Height / 2);
        }
        else if (id == FarmGame.SeaSoulItemId)
            CouponText(g, "魂", x, y, 32, CouponInk);
        else if ((content.Catalog.Icon(id) ?? content.Catalog.World(id)) is {} icon)
        {
            float ratio = Math.Min(1, max / (float)Math.Max(icon.Source.Width, icon.Source.Height));
            int w = (int)(icon.Source.Width * ratio), h = (int)(icon.Source.Height * ratio);
            icon.Draw(g, content, new(x - w/2, y - h/2, w, h));
        }
    }

    private static void CouponOutline(DrawingContext g, int x, int y)
    {
        g.SetColor(new Color(252, 249, 184));
        g.DrawRect(x - 76, y - 76, 152, 152);
    }

    private void DrawCouponInformation(DrawingContext g)
    {
        var gem = couponIllustrations.First(entry => entry.Id == couponInfo);
        bool right = couponInfoPoint.X < 512, below = couponInfoPoint.Y < 420;
        int x = Math.Clamp((int)couponInfoPoint.X + (right ? 95 : -95), 83, 941);
        int y = Math.Clamp((int)couponInfoPoint.Y + (below ? 95 : -95), 111, 657);
        CrystalSprite(g, "coupon_msgBox", x, y);
        CrystalSprite(g, "coupon_msgArrow" + (right ? "Left" : "Right") + (below ? "Top" : "Bottom"),
            x + (right ? -79 : 79), y + (below ? -83 : 83));
        int source = gem.SourceId > 0 ? gem.SourceId : 2001;
        CrystalSprite(g, "exchange_element_back", x, y - 33, 130, 130);
        DrawCouponRewardIcon(g, source, x, y - 33, 102);
        string title = gem.ArchiveVersion == null ? ManorCatalog.Default.FindItem(source)!.Name : gem.Name;
        CouponText(g, title, x, y + 52, 20, new(102, 0, 0));
        hud.Wrap(g, gem.Description, new(x - 77, y + 65, 154, 50), gem.ArchiveVersion == null ? 16 : 14, new(102, 0, 0));
    }

    private void ShowCouponInfo(int id, Vector2 p)
    {
        couponInfo = id;
        couponInfoPoint = p;
    }

    private void RedeemCoupon(int row)
    {
        var offer = ManorCoupons.Offers[row];
        bool obtained = Game.ExchangeCoupons(row);
        string text = couponLabels![obtained ? "CONFIRM_TO_EXCHANGE" : "NOT_ENOUGH_COUPONS"]
            .Replace("%@", ManorCoupons.RewardName(offer.RewardId)).Replace("%d", offer.Quantity.ToString(CultureInfo.InvariantCulture));
        couponDialog = ResidentMessageBox.Notice(text);
        couponReward = obtained && !ManorCoupons.IsBalanceReward(offer.RewardId) ? offer.RewardId : 0;
        PlayFarmSound(obtained ? 37 : 38);
        if (obtained) SaveProgress();
    }

    private void DismissCouponDialog()
    {
        couponDialog = null;
        if (couponReward == 0) return;
        int id = couponReward;
        couponReward = 0;
        page = Page.Manor;
        if (FarmGame.IsManorPet(ManorCatalog.Default.FindItem(id)))
            CenterManorOn(Game.ActivePets.Last(pet => pet.Id == id).Site);
        else if (Game.SelectConstruction(id)) BeginEdit(true);
    }

    private void CloseCouponCenter() { page = Page.Manor; PlayFarmSound(38); }

    private bool DismissCouponInfo()
    {
        if (couponInfo == 0) return false;
        couponInfo = 0;
        return true;
    }

    private IEnumerable<ManorListButton> CouponButtons()
    {
        if (!couponShelf)
        {
            for (int i = 0; i < couponIllustrations.Length; i++)
            {
                int index = i;
                int column = i % 6;
                int x = CouponTable.X + (column * CouponTable.Width + 5) / 6;
                int right = CouponTable.X + ((column + 1) * CouponTable.Width + 5) / 6;
                var coupon = couponIllustrations[i];
                yield return new(new(x, CouponTable.Y + i / 6 * 200, right - x, 165), "查看兑换券", point =>
                {
                    couponKeyboard = false;
                    if (DismissCouponInfo()) return;
                    couponFocus = index;
                    ShowCouponInfo(coupon.Id, point);
                });
            }
            yield break;
        }

        for (int i = 0; i < ManorCoupons.Offers.Count; i++)
        {
            int row = i;
            int y = CouponTable.Y + i * 200;
            var offer = ManorCoupons.Offers[i];
            yield return new(new(792, y + 23, 153, 155), "兑换" + ManorCoupons.RewardName(offer.RewardId), _ =>
            {
                couponKeyboard = false;
                if (DismissCouponInfo()) return;
                couponFocus = row;
                RedeemCoupon(row);
            });
            for (int column = 0; column < Math.Min(6, offer.Costs.Count); column++)
            {
                int x = 60 + column * 108;
                int id = offer.Costs[column].Id;
                yield return new(new(x, y + 48, Math.Min(108, 707 - x), 105), "查看所需兑换券", point =>
                {
                    couponKeyboard = false;
                    if (DismissCouponInfo()) return;
                    couponFocus = row;
                    ShowCouponInfo(id, point);
                });
            }
        }
    }

    private void KeyCouponCenter(KeyCode key)
    {
        if (couponDialog != null) { if (couponDialog.Key(key).HasValue) DismissCouponDialog(); return; }
        if (couponInfo != 0) { if (key is KeyCode.Return or KeyCode.Space or KeyCode.Escape or KeyCode.Back) couponInfo = 0; return; }
        if (key is KeyCode.Back or KeyCode.Escape) { CloseCouponCenter(); return; }
        if (key == KeyCode.Tab) { SwitchCouponTab(!couponShelf); couponKeyboard = true; return; }
        int cols = couponShelf ? 1 : 6, count = couponShelf ? ManorCoupons.Offers.Count : couponIllustrations.Length;
        if (key is KeyCode.Return or KeyCode.Space)
        {
            if (couponShelf) RedeemCoupon(couponFocus);
            else ShowCouponInfo(couponIllustrations[couponFocus].Id,
                new(36 + (2 * (couponFocus % 6) + 1) * 952 / 12, 298 + couponFocus/6 * 200 - couponList.Offset));
            return;
        }
        int delta = key switch { KeyCode.Left => -1, KeyCode.Right => 1, KeyCode.Up => -cols, KeyCode.Down => cols, _ => 0 };
        if (delta == 0) return;
        couponKeyboard = true;
        couponFocus = Math.Clamp(couponFocus + delta, 0, count - 1);
        int top = couponFocus / cols * 200;
        couponList.Reveal(top, top + 200);
    }
}
