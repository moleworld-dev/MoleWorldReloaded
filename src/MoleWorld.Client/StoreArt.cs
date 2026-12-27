using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.UI.Layout;
using System.Text;
using System.Text.Json;
using MoleWorld.Client.Animation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal readonly record struct StoreLayout(Rect View, Rect Safe)
{
    internal const int ColumnWidth = 215, RowHeight = 219, BoardSize = 235;
    internal static readonly Rect Table = new(550, 258, 439, 460);
    internal int ToolbarRight => Safe.X + Safe.Width - ManorApp.Width;
    internal int ToolbarTop => Safe.Y - View.Y;
    internal int Columns => 2 + Math.Max(0, Safe.Width - ManorApp.Width) / ColumnWidth;
    internal int ShelfGrowth => (Columns - 2) * ColumnWidth;
    private int SpareWidth => Safe.Width - ManorApp.Width - ShelfGrowth;
    internal int DetailsX => Safe.X + SpareWidth / 4;
    private int ShelfX => DetailsX + SpareWidth / 2;
    internal int ShelfShift => ShelfX + ShelfGrowth / 2;
    internal Rect ShelfArea => new(Table.X + ShelfX, Table.Y, Table.Width + ShelfGrowth, Table.Height);
    internal static readonly Rect BuyInPanel = new(178, 652, 175, 63);
    internal Rect Buy => new(BuyInPanel.X + DetailsX, BuyInPanel.Y, BuyInPanel.Width, BuyInPanel.Height);
    internal Rect Card(int index) => new(ShelfArea.X + 8 + index % Columns * ColumnWidth,
        Table.Y + 8 + index / Columns * RowHeight, 207, 207);

    internal Vector2 Center(int index, bool front)
    {
        int x = front ? 96 + index * 208 : 237 + index % 3 * 275;
        float halfWidth = Math.Min(front ? 94 : BoardSize / 2, Safe.Width / 2f);
        float centerX = Safe.X + x * (Safe.Width / (float)ManorApp.Width);
        centerX = Math.Clamp(centerX, Safe.X + halfWidth, Safe.X + Safe.Width - halfWidth);
        return new(centerX, front ? 376 : index < 3 ? 356 : 621);
    }
}

internal sealed class StoreArt
{
    // ShopItemData lives outside the property catalogue. Its IDs overlap normal objects.
    internal sealed record ShellOffer(int Id, int Count, string Name, Rect Frame)
    {
        // loadResourceItems (0x3b9748) appends the free entry after the seven priced bundles.
        internal bool OpensFreePage => Id == 8;
        internal string ActionLabel => OpensFreePage ? "去领取" : "免费领取";
    }

    internal readonly ShellOffer[] Shells;
    internal readonly ShellOffer[] FreeChoices;
    private readonly string shellInfo, freeShellInfo;

    private readonly ManorContent content;
    private readonly Dictionary<string, Rect> frames;
    private readonly Image sheet;
    internal readonly string[] Names;
    private readonly Dictionary<string, string> lockText;
    internal readonly ASpriteSheet Animation;
    private TimedArcadeUi? lockArt;

    internal StoreArt(ManorContent content)
    {
        this.content = content;
        using var doc = JsonDocument.Parse(content.Data("StoreFrameData"));
        var root = doc.RootElement;
        var labels = root.GetProperty("labels");
        shellInfo = labels.GetProperty("shell_info").GetString()!;
        freeShellInfo = labels.GetProperty("shell_free_info").GetString()!;
        var packs = root.GetProperty("shells").EnumerateArray().Select(item =>
        {
            int id = item.GetProperty("id").GetInt32();
            var frame = item.GetProperty("frame");
            return new ShellOffer(id, item.GetProperty("count").GetInt32(), labels.GetProperty($"shell_{id}_name").GetString()!,
                new(frame[0].GetInt32(), frame[1].GetInt32(), frame[2].GetInt32(), frame[3].GetInt32()));
        });
        // Keep the former offline 1,000-shell bonus as an optional choice on the free page.
        Shells = [.. packs, new ShellOffer(8, 1000, content.Text("免费贝壳"), default)];
        FreeChoices = Shells.OrderBy(offer => offer.Count).ToArray();

        Names = root.GetProperty("names").EnumerateArray().Select(value => value.GetString()!).ToArray();
        lockText = root.GetProperty("locks").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        frames = root.GetProperty("frames").EnumerateObject().ToDictionary(p => p.Name, p =>
            new Rect(p.Value[0].GetInt32(), p.Value[1].GetInt32(), p.Value[2].GetInt32(), p.Value[3].GetInt32()));
        sheet = content.Picture("StoreAtlas");
        using var metadata = new MemoryStream(Encoding.UTF8.GetBytes(root.GetProperty("animation").GetRawText()));
        Animation = ASpriteSheet.Load(metadata, sheet);
    }

    internal Rect Draw(DrawingContext g, string name, int centerX, int centerY, float sx = 1, float sy = 1)
    {
        var r = frames[name];
        int w = (int)MathF.Round(sx * r.Width), h = (int)MathF.Round(sy * r.Height);
        var dest = new Rect(centerX - w / 2, centerY - h / 2, w, h);
        g.DrawImage(sheet, dest, r);
        return dest;
    }

    internal int Height(string frame) => frames[frame].Height;
    internal int Width(string frame) => frames[frame].Width;

    internal void DrawShellIcon(DrawingContext g, ShellOffer offer, int x, int y)
    {
        if (offer.OpensFreePage)
        {
            var free = content.Picture("StoreFreeShell");
            g.DrawImage(free, x - free.Width / 2, y - free.Height / 2);
            return;
        }
        var frame = offer.Frame;
        g.DrawImage(content.Picture("StoreShellAtlas"),
            new Rect(x - frame.Width / 2, y - frame.Height / 2, frame.Width, frame.Height), frame);
    }

    internal void DrawShellCard(DrawingContext g, ShellOffer offer, int x, int y, bool selected)
    {
        DrawCardBoard(g, x, y, selected, false);
        DrawShellIcon(g, offer, x, y);
    }

    internal void DrawShellDetails(DrawingContext g, ManorHud hud, Rect details, ShellOffer offer)
    {
        Center(offer.Name, 290, 22);
        Draw(g, "storeInfoBoard", 157, 453);
        DrawShellIcon(g, offer, 157, 453);
        hud.Wrap(g, offer.OpensFreePage ? freeShellInfo : shellInfo, new(285, 353, 200, 200), 20, Color.White);
        if (!offer.OpensFreePage) DrawShellAmount(g, hud, offer.Count, 266, details.Y + 3 * details.Height / 4);
        hud.Button(g, StoreLayout.BuyInPanel, offer.ActionLabel, primary: true);

        void Center(string text, int y, int font)
        {
            while (font > 14 && hud.TextWidth(text, font) > details.Width - 32) font--;
            hud.Text(g, text, details.X + (details.Width - hud.TextWidth(text, font)) / 2,
                y - hud.LineHeight(font) / 2, font, Color.White);
        }
    }

    internal void DrawShellAmount(DrawingContext g, ManorHud hud, int count, int x, int y)
    {
        string amount = "+" + count;
        int icon = Width("vipgold"), size = IpadUi.UiFontSize;
        int left = x - (icon + 6 + hud.TextWidth(amount, size)) / 2;
        Draw(g, "vipgold", left + icon / 2, y);
        hud.LiteralText(g, amount, left + icon + 6, y - hud.LineHeight(size) / 2, size, Color.White);
    }

    internal string ShellReceipt(int credited, int balance, bool singleLine = false)
    {
        if (credited == 0) return content.Text("超级贝壳已满，使用后可以继续领取。");
        return singleLine ? content.Format($"已领取 {credited} 个超级贝壳，现有 {balance} 个。")
            : content.Format($"已领取 {credited} 个超级贝壳。\n当前余额 {balance} 个。");
    }


    internal Rect DrawRecommendation(DrawingContext g, ManorHud hud, string description)
    {
        // NewStyleStoreMenuView uses the same recommendation board in both villages.
        var board = Draw(g, "storeRecommendedObjectBoard", 512, 648);
        const int font = IpadUi.UiFontSize;
        int labelX = board.X + (int)MathF.Round(.56f * board.Width) - 15 * font;
        int labelY = board.Y + (int)MathF.Round(.44f * board.Height - 2.3f * font);
        var buy = Draw(g, "buttonStoreBuyNow", 512, 703);
        hud.Wrap(g, description, new(labelX, labelY, 30 * font, buy.Y - labelY), font, Color.Black, 28);
        int cx = (int)MathF.Round(.12f * board.Width);
        int w = (int)MathF.Round(2 * cx * .85f), h = (int)MathF.Round(board.Height * .85f);
        return new(board.X + cx - w / 2, board.Y + (board.Height - h) / 2, w, h);
    }

    internal void DrawToolbar(DrawingContext g, ManorContent content, StoreLayout layout, int title)
    {
        ManorStore.DrawHeader(g, content.Picture("IpadStoreBack"), layout.View);
        string titleFrame = "storeTitle_" + title;
        Draw(g, titleFrame, IpadUi.StoreTitle.X, 768 - IpadUi.StoreTitle.Y - Height(titleFrame) / 2);
        int top = layout.ToolbarTop, right = layout.ToolbarRight;
        Draw(g, "buttonmainmenu1", 292 + layout.Safe.X, 44 + top);
        Button(701, "buttonStoreEdit");
        Button(783, "buttonStoreVIP");
        Button(865, "buttonStoreCamera");
        Draw(g, "buttonStoreReturn", 963 + right, 108 + top);

        void Button(int x, string name)
        {
            var button = Draw(g, "storeButtonBack", x + right, 131 + top);
            Draw(g, name, x + right, 131 + top + button.Height / 5);
        }
    }

    internal void DrawShelfBoard(DrawingContext g, StoreLayout layout) =>
        Draw(g, "storeObjectInfoBoard", 768 + layout.ShelfShift, 492,
            .95f + (float)layout.ShelfGrowth / Width("storeObjectInfoBoard"));

    internal void DrawShelfMasks(DrawingContext g, StoreLayout layout)
    {
        int shift = layout.ShelfShift, growth = layout.ShelfGrowth;
        Draw(g, "storeTableMask1", 765 + shift, 238, 1.01f + (float)growth / Width("storeTableMask1"));
        Draw(g, "storeTableMask2", 512, 224, 104 * layout.View.Width / 1024f);
        Draw(g, "storeTableMask3", 765 + shift, 744, 1.01f + (float)growth / Width("storeTableMask3"));
        Draw(g, "storeTableMask4", 768 + shift, 763, 46 + (float)growth / Width("storeTableMask4"));
    }

    internal void DrawUnitPrice(DrawingContext g, ManorHud hud, Rect details, int coins, int shells)
    {
        if (coins <= 0 && shells <= 0) return;
        // NewStyleStoreItemsView.updateObjectInfo starts the unit price at the panel midpoint.
        int price = coins > 0 ? coins : shells;
        string icon = coins > 0 ? "gold" : "vipgold";
        int x = details.X + details.Width / 2, y = details.Y + 3 * details.Height / 4;
        Draw(g, icon, x - 6 - Width(icon) / 2, y);
        hud.Text(g, " " + price, x, y - hud.LineHeight(IpadUi.UiFontSize) / 2, IpadUi.UiFontSize, Color.White);
    }

    internal string LockLabel(OrderLock reason, string subject, int level, bool message, int limit = 1, bool steps = false)
    {
        string key = reason switch
        {
            OrderLock.RequiredObject => message ? "NO_REQUIRE_MESSAGE" : "NO_REQUIRE_ID",
            OrderLock.Owned when !message => limit > 1 ? "EXCEED_MAX_ROOMS" : "ALREADY_PLACED",
            OrderLock.Owned => steps ? "ALREADY_PLACED_MESSAGE_STEP" : "ALREADY_PLACED_MESSAGE",
            OrderLock.Level => message ? "REQUIRES_LEVEL_CROP" : "REQUIRES_LEVEL",
            OrderLock.Membership => message ? "REQUIRES_VIP_LEVEL_SHOP" : "REQUIRES_VIP_LEVEL",
            OrderLock.RestaurantLevel => "NEED_RESTAURANT_LEVEL",
            OrderLock.SeedBedLimit => message ? "NEED_ANOTHER_FARMER_MESSAGE" : "NEED_ANOTHER_FARMER",
            OrderLock.WestBank => "MERMAID_UNLOCKED_MESSAGE",
            OrderLock.ActiveBoost => message ? "ALREADY_BUY_SAME_TYPE_DESCRIPTION" : "ALREADY_BUY_SAME_TYPE",
            OrderLock.Worker => message ? "NO_IDLE_FARMER_MESSAGE" : "NO_IDLE_FARMER",
            OrderLock.Beans => message ? "NO_GOLD_CONTENT" : "NO_GOLD_TITLE",
            OrderLock.Shells => message ? "NO_VIPGOLD_MESSAGE" : "NO_VIPGOLD_TITLE",
            OrderLock.NextHouseLevel => message ? "REQUIRES_LEVEL_NEXT" : "NEED_NEXT_LEVEL",
            OrderLock.HouseLimit => message ? "EXCEED_MAX_ROOMS_MESSAGE" : "EXCEED_MAX_ROOMS",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
        return lockText[key].Replace("%@", subject).Replace("%d", level.ToString());
    }

    internal void DrawCardBoard(DrawingContext g, int x, int y, bool selected, bool locked)
    {
        if (!selected && !locked) { Draw(g, "storeMenuBoard", x, y); return; }
        g.PushState();
        g.ColorizeImages = true;
        // updateUnlockInfo and clearSelectedItem pass little-endian ccColor3B 0x00FEFFFF.
        g.Color = selected ? new Color(255, 153, 0) : new Color(255, 255, 254);
        Draw(g, "storeMenuBoard", x, y);
        g.PopState();
    }

    internal void DrawCardOverlay(DrawingContext g, ManorHud hud, ManorContent content, Rect card, string? label,
        OrderLock reason, bool newItem)
    {
        if (label != null)
        {
            const int maskSize = 202, fontSize = IpadUi.UiFontSize - 2;
            int x = card.X + 103, y = card.Y + 103;
            var mask = new Rect(x - maskSize / 2, y - maskSize / 2, maskSize, maskSize);
            lockArt ??= new(content);
            g.PushState();
            g.ColorizeImages = false;
            lockArt.DrawLock(g, mask);
            int margin = reason is OrderLock.Level or OrderLock.Membership ? 0 : 10;
            var labelBounds = new Rect(mask.X + margin, y + (3 * fontSize) / 2, mask.Width - 2 * margin, mask.Height / 2 - 30);
            hud.Wrap(g, label, labelBounds, fontSize, new Color(153, 51, 0), alignment: UiHorizontalAlignment.Center);
            g.PopState();
        }
        if (!newItem) return;
        const string ribbon = "storeitemback_new";
        Draw(g, ribbon, card.X + card.Width - (Width(ribbon) + 1) / 2, card.Y + Height(ribbon) / 2);
    }
}
