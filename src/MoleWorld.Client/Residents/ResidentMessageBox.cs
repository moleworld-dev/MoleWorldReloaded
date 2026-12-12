using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed class ResidentMessageBox
{
    private enum Purpose { Recruit, NeedShells, Limit, NeedWorkers, Confirm }
    private readonly Purpose purpose;
    private readonly CatalogItem? product;
    private string? body;
    private float scale = 1f;
    private bool focusCancel, keyboard;
    private static readonly Rect Yes = new(386, 438, 122, 52), No = new(551, 438, 122, 52), Ok = new(459, 438, 122, 52);
    internal bool OffersShellStore => purpose == Purpose.NeedShells;
    internal int? ManorShopItem { get; private init; }
    internal bool IsNotice => purpose == Purpose.Limit;
    internal Rect ConfirmBounds => Bounds(IsNotice ? Ok : Yes);
    internal Rect CancelBounds => Bounds(No);
    private ResidentMessageBox(Purpose purpose, CatalogItem? product = null) { this.purpose = purpose; this.product = product; }

    internal static ResidentMessageBox ForRecruitment(FarmGame game)
    {
        var resident = ManorCatalog.Default.FindItem(19001)!;
        return new(game.ResidentCount - game.HousedResidentCount >= 110 ? Purpose.Limit :
            game.BonusCurrency < resident.CostVipGold ? Purpose.NeedShells : Purpose.Recruit, resident);
    }

    internal static ResidentMessageBox ForShellPurchase(CatalogItem product, int shells) =>
        new(shells < product.CostVipGold ? Purpose.NeedShells : Purpose.Confirm, product);

    internal static ResidentMessageBox ForStaffShortage() => new(Purpose.NeedWorkers) { ManorShopItem = 19001 };
    internal static ResidentMessageBox ForWarehouse(string message) =>
        new(Purpose.Confirm) { body = message, ManorShopItem = FarmGame.GoodsWarehouseId };
    internal static ResidentMessageBox Notice(string message, float scale = 1f) => new(Purpose.Limit) { body = message, scale = scale };
    internal static ResidentMessageBox Confirm(string message) => new(Purpose.Confirm) { body = message };

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content)
    {
        if (body == null)
        {
            var message = purpose switch
            {
                Purpose.NeedShells => "NO_VIPGOLD_MESSAGE",
                Purpose.Limit => "EXCEED_MAX_WORKERS_MESSAGE",
                Purpose.NeedWorkers => "NOT_ENOUGH_MOLE_MESSAGE",
                _ => "USE_VIPGOLD_BUY"
            };
            body = content.Strings("ResidentMessages")[message].Replace("%d", (product?.CostVipGold ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("%@", product?.Name ?? "");
        }
        g.SetColorizeImages(false);
        DrawPicture("TravelMessage", 309, 240);
        // The iPad init creates only the body label. Its top anchor is (213, height - 45) in the backing sprite.
        hud.Wrap(g, body, Bounds(new(379, 285, 286, 110)), (int)MathF.Round(20 * scale), new Color(255, 255, 204));
        Rect confirm = purpose == Purpose.Limit ? Ok : Yes;
        DrawPicture("TravelConfirm", confirm.X, confirm.Y);
        if (purpose != Purpose.Limit) DrawPicture("TravelCancel", No.X, No.Y);
        if (keyboard)
        {
            var ring = Bounds(focusCancel ? No : confirm);
            g.SetColor(ManorHud.Cream); g.DrawRect(ring.X - 2, ring.Y - 2, ring.Width + 4, ring.Height + 4);
        }

        void DrawPicture(string name, int x, int y)
        {
            var image = content.Picture(name);
            if (scale == 1f) { g.DrawImage(image, x, y); return; }
            var dest = Bounds(new(x, y, image.Width, image.Height));
            g.DrawImage(image, dest.X, dest.Y, dest.Width, dest.Height);
        }
    }

    private Rect Bounds(Rect r)
    {
        if (scale == 1f) return r;
        int x = (int)MathF.Round(512 + (r.X - 512) * scale);
        int y = (int)MathF.Round(384 + (r.Y - 384) * scale);
        return new(x, y, (int)MathF.Round(r.Width * scale), (int)MathF.Round(r.Height * scale));
    }

    internal bool? Tap(Vector2 p)
    {
        keyboard = false;
        if (purpose == Purpose.Limit) return ManorHud.Inside(Bounds(Ok), p) ? false : null;
        if (ManorHud.Inside(Bounds(Yes), p)) return true;
        if (ManorHud.Inside(Bounds(No), p)) return false;
        return null;
    }

    internal bool? Key(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) return false;
        if (key is KeyCode.Left or KeyCode.Right or KeyCode.Tab)
        {
            keyboard = true;
            focusCancel = purpose != Purpose.Limit && (key == KeyCode.Tab ? !focusCancel : key == KeyCode.Right);
        }
        return key is KeyCode.Return or KeyCode.Space ? purpose != Purpose.Limit && !focusCancel : null;
    }
}
