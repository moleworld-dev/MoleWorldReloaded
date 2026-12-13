using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Scenery;
using WindEngine.UI.Layout;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal sealed partial class ManorStore(ManorContent assets, ManorScenery scenery, Action<int> playSound, Func<DateTimeOffset> now)
{
    internal enum Exit { Manor, Menu, Edit, Tasks, LevelGifts }
    internal Exit Destination { get; private set; }
    internal bool PhotoRequested { get; set; }
    internal void ResumeAfterEdit() => Destination = Exit.Manor;
    internal int OrderQuantity { get; private set; } = 1;
    private static readonly Rect Minus = new(78, 585, 55, 51), Plus = new(398, 585, 55, 51);

    private void SelectProduct(int index)
    {
        if (focused != index) OrderQuantity = 1;
        focused = index;
        feedback = "";
    }

    private bool AdjustQuantity(FarmGame game, int change)
    {
        if (items.Length == 0 || group is Inventory or Seeds) return false;
        int maximum = game.ShopOrderCapacity(items[focused]);
        if (maximum < 2) return false;
        OrderQuantity = Math.Clamp(OrderQuantity + change, 1, maximum);
        playSound(37);
        return false;
    }

    internal bool ChoseBuilding { get; private set; }
    internal CatalogItem? ExchangedBundle { get; private set; }
    internal (int Coins, int Shells, int Experience)? InstantPurchase { get; private set; }
    internal StoredStack? ChoseStored { get; private set; }

    private const int Seeds = 18, Inventory = 19, BoardSize = 235, RowHeight = 219;
    private static readonly int[] Front = [1, 2, 3, 4, 17], Buildings = [5, 6, 7, 8, 9, 10], Decorations = [11, 12, 13, 14, 15, 16];
    private static readonly Rect Table = new(550, 258, 439, 460), Buy = new(178, 652, 175, 63);
    private StoreArt? art;
    internal void RefreshLanguage()
    {
        art = null;
        shelf.AccessibleName = assets.Text("商品货架");
    }
    private ASpriteSheet? resident;
    private ResidentMessageBox? purchaseDialog;
    private CatalogItem? boostPurchase;
    private CatalogItem? instantOrder;
    private TimedArcadeUi? lockArt;
    private double animationTime;
    private readonly Dictionary<int, (int Frame, double Started)> ladybugShelfAnimations = [];
    private int storeFrame, ladybugDetailIndex = -1;
    private double ladybugDetailStarted;
    private bool nightProducts;
    private int group, focused, menuFocus, featured;
    private bool keyboardMenu;
    private static readonly HashSet<int> NewCategories = ManorCatalog.Default.Items
        .Where(i => (i.Field("store_able") & 4) != 0 && i.ShopType is 1 or 2 && i.ShopSubType is >= 1 and <= 6)
        .SelectMany(i => (i.Field("store_able") & 2) != 0
            ? new[] { i.ShopType, 3, i.ShopSubType + 6 * i.ShopType - 2 }
            : new[] { i.ShopType, i.ShopSubType + 6 * i.ShopType - 2 }).ToHashSet();
    private string feedback = "";
    private CatalogItem[] items = [], recommendations = [];
    private StoredStack[] stock = [];
    private bool Menu => group is 0 or 1 or 2;
    private int[] Groups => group == 0 ? Front : group == 1 ? Buildings : Decorations;
    private int Scroll => (int)Math.Round(shelf.ScrollY);
    private int MaxScroll => Math.Max(0, (int)(shelf.ContentSize.Height - shelf.ViewportSize.Height));

    internal void Open(FarmGame game, int initialGroup = 0)
    {
        ResetPointer();
        art ??= new(assets);
        Destination = Exit.Manor;
        ChoseBuilding = PhotoRequested = false;
        ChoseStored = null;
        ExchangedBundle = null;
        InstantPurchase = null;
        purchaseDialog = null;
        merchandisePrompt = null;
        boostPurchase = null;
        instantOrder = null;
        recommendations = Merchandise(game, 3);
        SetGroup(game, initialGroup);
    }

    internal void OpenItem(FarmGame game, int objectId)
    {
        if (objectId == FarmGame.WaterTowerId) { Open(game, 3); return; }
        if (RetailGroup(objectId) is not int group) { Open(game); return; }
        Open(game, group);
        Focus(Array.FindIndex(items, entry => entry.Id == objectId));
    }

    internal static int? RetailGroup(int id)
    {
        if (FarmGame.IsResidentToy(id) || id == FarmGame.IceCreamCartId) return 14;
        return ManorCatalog.Default.FindItem(id) is { ShopType: 1 or 2, ShopSubType: >= 1 and <= 6 } item
            ? (item.ShopType == 1 ? 4 : 10) + item.ShopSubType : null;
    }

    internal bool OpenQuestItem(FarmGame game, int objectId)
    {
        if (RetailGroup(objectId) is not int group) return false;
        Open(game, group);
        int index = Array.FindIndex(items, entry => entry.Id == objectId);
        if (index >= 0)
        {
            focused = index;
            storeRoot.InputRouter.SetFocus(choices[index], false);
            // gotoIndexFromStart: scrolls to the cell before the target in the bottom-up table.
            int row = index / Columns;
            shelf.SetScrollOffset(0, (row + 2) * RowHeight - Table.Height);
        }
        return true;
    }

    // GameData.parseObjectData: builds the two six-element category arrays in table order.
    internal static CatalogItem[] Merchandise(FarmGame game, int group)
    {
        var all = ManorCatalog.Default.Items;
        if (group is >= 5 and <= 16)
        {
            var shelf = all.Where(i => i.ShopType == (group < 11 ? 1 : 2) && i.ShopSubType == (group < 11 ? group - 4 : group - 10));
            // The offline event has no shop category in property.dat. Keep the original shelf slots.
            if (group == 9) return [.. shelf, ManorCatalog.Default.FindItem(FarmGame.WaterTowerId)!];
            // Seasonal toys with a price and no retail shelf are stocked in offline decorations.
            if (group == 14) return [.. shelf, ManorCatalog.Default.FindItem(FarmGame.WaterBallId)!, ManorCatalog.Default.FindItem(FarmGame.SnowballId)!,
                ManorCatalog.Default.FindItem(FarmGame.IceCreamCartId)!, .. all.Where(i => FarmGame.IsResidentCopter(i.Id)).OrderBy(i => i.Id)];
            return shelf.ToArray();
        }
        return group switch
        {
            3 => [ManorCatalog.Default.FindItem(FarmGame.WaterTowerId)!, .. all.Where(i => (i.Field("store_able") & 2) != 0)],
            4 => all.Where(i => i.Id is >= 25001 and <= 25005).OrderBy(i => i.Id).ToArray(),
            Seeds => all.Where(i => i.IsPlant && i.HasPrice).OrderBy(i => i.Level).ThenBy(i => i.Id).ToArray(),
            Inventory => all.Where(i => game.InventoryCount(i.Id) + game.OwnedCount(i.Id) > 0 || game.GiftInventory.ContainsKey(i.Id))
                .OrderBy(i => i.Level).ThenBy(i => i.Id).ToArray(),
            _ => []
        };
    }

    private void SetGroup(FarmGame game, int value)
    {
        group = value;
        if (group == 0 && recommendations.Length != 0) featured = Random.Shared.Next(recommendations.Length);
        OrderQuantity = 1;
        focused = menuFocus = 0;
        ladybugDetailIndex = -1;
        ladybugShelfAnimations.Clear();
        previousGuide = default;
        keyboardMenu = false;
        feedback = "";
        items = Merchandise(game, group);
        stock = group == Inventory ? game.GetStoredStacks() : [];
        if (stock.Length != 0) items = stock.Select(s => ManorCatalog.Default.FindItem(s.Id)!).Concat(items).ToArray();
        BuildControls(game);
    }

    private Vector2 Center(int i, bool front)
    {
        int x = front ? 96 + i * 208 : 237 + i % 3 * 275;
        float halfWidth = Math.Min(front ? 94 : BoardSize / 2, safeViewport.Width / 2f);
        float centerX = safeViewport.X + x * (safeViewport.Width / (float)ManorApp.Width);
        centerX = Math.Clamp(centerX, safeViewport.X + halfWidth, safeViewport.X + safeViewport.Width - halfWidth);
        return new(centerX, front ? 376 : i < 3 ? 356 : 621);
    }
    private Rect Card(int i) => new(ShelfArea.X + 8 + i % Columns * 215, Table.Y + 8 + i / Columns * RowHeight - Scroll, 207, 207);
    private static void CenterText(DrawingContext g, ManorHud hud, string s, int x, int y, int size, Color color) =>
        hud.Text(g, s, x - hud.TextWidth(s, size) / 2, y - hud.LineHeight(size) / 2, size, color);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, double elapsed, DateTimeOffset now,
        int? tutorialObject = null)
    {
        art ??= new(content);
        animationTime = elapsed;
        storeFrame++;
        frameTime = now;
        nightProducts = game.NightEffectsEnabled && FarmGame.ManorNightStage(now) >= 0;
        var guide = ResolveGuide(tutorialObject);
        // CCLayerColor initWithColor: 0xff42aaef, packed RGBA on ARM.
        g.SetColor(new Color(239, 170, 66)); g.FillRect(viewport);
        art.Draw(g, "storeBackBoard", 512, 495, 65 * viewport.Width / 1024f);
        if (Menu)
        {
            DrawCategories(g, hud, content, elapsed, guide.HasValue);
            if (feedback.Length > 0) CenterText(g, hud, feedback, 512, 180, 19, ManorHud.Ink);
        }
        else DrawDetails(g, hud, content, game, now, guide);
        DrawHeader(g, content.Picture("IpadStoreBack"));
        int title = group is >= 0 and <= 16 ? group : group == Seeds ? 6 : 0;
        string titleFrame = "storeTitle_" + title;
        art.Draw(g, titleFrame, IpadUi.StoreTitle.X, 768 - IpadUi.StoreTitle.Y - art.Height(titleFrame) / 2);
        int top = ToolbarTop;
        art.Draw(g, "buttonmainmenu1", 292 + safeViewport.X, 44 + top);
        int right = ToolbarRight;
        foreach (var (x, name) in new[] { (701, "buttonStoreEdit"), (783, "buttonStoreVIP"), (865, "buttonStoreCamera") })
        {
            var button = art.Draw(g, "storeButtonBack", x + right, 131 + top);
            art.Draw(g, name, x + right, 131 + top + button.Height / 5);
        }
        art.Draw(g, "buttonStoreReturn", 963 + right, 108 + top);
        if (guide is {} overlay && overlay.Kind != GuideKind.Cell) DrawGuide(g, content, overlay);
    }

    internal void DrawConfirmation(DrawingContext g, ManorHud hud, ManorContent content)
    {
        if (purchaseDialog == null) return;
        purchaseDialog.Draw(g, hud, content);
        if (storeRoot.InputRouter.FocusedNode is StoreButton { IsFocusVisible: true } button)
        {
            Rect bounds = button.GetAbsoluteBounds().ToRect();
            g.SetColor(ManorHud.Cream);
            g.DrawRect(bounds.X + viewport.X - 2, bounds.Y + viewport.Y - 2, bounds.Width + 4, bounds.Height + 4);
        }
    }

    private void DrawHeader(DrawingContext g, Image image)
    {
        if (viewport.Width == ManorApp.Width) { g.DrawImage(image, 0, 0); return; }
        // Preserve both ends of the beam and the centre plaque. Only the connecting wood widens.
        int right = viewport.X + viewport.Width;
        Strip(0, 256, viewport.X, viewport.X + 256);
        Strip(256, 360, viewport.X + 256, 360);
        Strip(360, 664, 360, 664);
        Strip(664, 768, 664, right - 256);
        Strip(768, 1024, right - 256, right);
        void Strip(int from, int to, int left, int end) =>
            g.DrawImage(image, new Rect(left, 0, end - left, image.Height), new Rect(from, 0, to - from, image.Height));
    }

    private void DrawCategories(DrawingContext g, ManorHud hud, ManorContent content, double elapsed, bool guiding)
    {
        bool front = group == 0;
        for (int i = 0; i < Groups.Length; i++)
        {
            int category = Groups[i];
            var p = Center(i, front); int x = (int)p.X, y = (int)p.Y;
            bool tintFocus = guiding && keyboardMenu && i == menuFocus;
            if (tintFocus)
            {
                g.PushState();
                g.SetColorizeImages(true);
                g.SetColor(new Color(255, 153, 0));
            }
            art!.Draw(g, "storeInfoBoard", x, y, front ? .8f : 1);
            if (tintFocus) g.PopState();
            if (category == 17)
            {
                art.Draw(g, "storeMenuType_bg4", x - 8, y - 12, .8f, 1);
                art.Animation.Draw(g, 0, elapsed, x, y + 60);
            }
            else
            {
                art.Draw(g, "storeMenuType_" + category, x, y);
                if (category == 3) art.Animation.Draw(g, 1, elapsed, x, y + 60);
            }
            CenterText(g, hud, art.Names[category], x, y + 132, IpadUi.UiFontSize + 4, Color.White);
            if (NewCategories.Contains(category)) art.Draw(g, "storeitemback_new", x + (front ? 94 : 117) - 30, y - 117 + 28);
            if (keyboardMenu && i == menuFocus && !guiding) art.Draw(g, "arrowdown", x, y - 108);
        }
        if (!front || recommendations.Length == 0) return;
        var item = recommendations[featured];
        art!.Draw(g, "storeRecommendedObjectBoard", 512, 648);
        DrawProduct(g, content, item, new(32, 551, 214, 192));
        hud.Wrap(g, item.Name + "　" + ProductDescription(item), new(292, 557, 590, 91), 22, Color.Black);
        art.Draw(g, "buttonStoreBuyNow", 512, 703);
    }

    private void DrawDetails(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, StoreGuide? guide)
    {
        art!.Draw(g, "storeObjectInfoBoard", 768 + ShelfX + ShelfGrowth / 2, 492,
            .95f + (float)ShelfGrowth / art.Width("storeObjectInfoBoard"));
        g.PushState();
        g.Translate(DetailsX, 0);
        art!.Draw(g, "storeObjectInfoBoard", 266, 492);
        if (group is 6 or Seeds) hud.Text(g, group == Seeds ? "农场园艺" : "选择种子", 480, 134, 22, ManorHud.Ink);
        hud.Text(g, group == Inventory ? "庄园仓库" : "查看仓库", 352, 134, 22, ManorHud.Ink);
        if (items.Length == 0)
        {
            CenterText(g, hud, group == Inventory ? "仓库里还没有物品。" : "暂无商品", 266, 457, 22, Color.White);
            g.PopState();
            return;
        }
        var sel = items[focused];
        CenterText(g, hud, sel.Name, 266, 290, 22, Color.White);
        art.Draw(g, "storeInfoBoard", 157, 453);
        if (ladybugDetailIndex != focused)
        {
            ladybugDetailIndex = focused;
            ladybugDetailStarted = animationTime;
        }
        DrawProduct(g, content, sel, new(54, 350, 207, 207), focused < stock.Length ? stock[focused].Grade : 0);
        string description = feedback.Length > 0 ? feedback : ProductDescription(sel);
        if (group == Inventory && feedback.Length == 0)
            description = focused < stock.Length ? assets.Format($"库存 {stock[focused].Count}　{sel.Name}") +
                (sel.Type == 5 ? assets.Format($"　{stock[focused].Grade + 1}级") : "") :
                assets.Format($"已收获 {game.InventoryCount(sel.Id)}　庄园中 {game.OwnedCount(sel.Id)}　") + description;
        hud.Wrap(g, description, new(285, 353, 200, 200), 20, Color.White);
        int price = sel.CostVipGold > 0 ? sel.CostVipGold : sel.CostGold;
        if (group is not (Inventory or Seeds) && game.ShopOrderCapacity(sel) > 1)
        {
            hud.Button(g, Minus, "−", literal: true);
            hud.Button(g, Plus, "+", primary: true, literal: true);
            hud.Text(g, assets.Format($"×{OrderQuantity}"), 147, 598, 22, Color.White);
            art.Draw(g, sel.CostVipGold > 0 ? "vipgold" : "gold", 230, 612);
            hud.Text(g, ((long)price * OrderQuantity).ToString(), 255, 598, 22, Color.White);
        }
        else if (group != Inventory)
        {
            art.Draw(g, sel.CostVipGold > 0 ? "vipgold" : "gold", 232, 612);
            hud.Text(g, price.ToString(), 259, 599, 22, Color.White);
        }
        if (group != Inventory || focused < stock.Length || game.GiftInventory.ContainsKey(sel.Id))
            art.Draw(g, "buttonStoreBuyNow", 266, 683);
        if (group == Seeds || group == Inventory)
            CenterText(g, hud, group == Seeds ? "选择品种" : "取出并摆放", 266, 719, 16, Color.White);
        g.PopState();
        g.PushState();
        g.Translate(viewport.X, viewport.Y);
        shelf.DrawTree(g);
        g.PopState();
        if (guide is { Kind: GuideKind.Cell } cell) DrawGuide(g, content, cell);
        int shift = ShelfX + ShelfGrowth / 2;
        art.Draw(g, "storeTableMask1", 765 + shift, 238, 1.01f + (float)ShelfGrowth / art.Width("storeTableMask1"));
        art.Draw(g, "storeTableMask2", 512, 224, 104 * viewport.Width / 1024f);
        art.Draw(g, "storeTableMask3", 765 + shift, 744, 1.01f + (float)ShelfGrowth / art.Width("storeTableMask3"));
        art.Draw(g, "storeTableMask4", 768 + shift, 763, 46 + (float)ShelfGrowth / art.Width("storeTableMask4"));
    }

    private void DrawCard(DrawingContext g, ManorHud hud, FarmGame game, DateTimeOffset time, int i, Rect card)
    {
        int worldY = card.Y + viewport.Y;
        if (worldY >= Table.Y + Table.Height || worldY + card.Height <= Table.Y) return;
        var item = items[i]; int x = card.X + 103, y = card.Y + 103;
        var reason = group == Inventory || item.Type == 28 ? OrderLock.None : MerchandiseLock(game, item);
        string? locked = group == Inventory ? null : item.Type == 28 ? BoostLock(game, item, time) :
            MerchandiseShelfLockText(reason, item, game);
        if (locked != null || i == focused)
        {
            g.PushState();
            g.SetColorizeImages(true);
            // updateUnlockInfo and clearSelectedItem pass little-endian ccColor3B 0x00FEFFFF.
            g.SetColor(i == focused ? new Color(255, 153, 0) : new Color(255, 255, 254));
            art!.Draw(g, "storeMenuBoard", x, y);
            g.PopState();
        }
        else art!.Draw(g, "storeMenuBoard", x, y);
        DrawProduct(g, assets, item, new(x - 87, y - 87, 175, 175), i < stock.Length ? stock[i].Grade : 0, shelfIndex: i);
        if (locked != null) DrawShelfLock(g, hud, assets, locked, x, y, reason == OrderLock.Level);
        if ((item.Field("store_able") & 4) != 0)
        {
            const string newItem = "storeitemback_new";
            // updateTipsItems anchors the 61x56 ribbon to the retail cell's top-right corner.
            art.Draw(g, newItem, card.X + card.Width - (art.Width(newItem) + 1) / 2, card.Y + art.Height(newItem) / 2);
        }
    }

    private void DrawShelfLock(DrawingContext g, ManorHud hud, ManorContent content, string label, int x, int y, bool level)
    {
        const int maskSize = 202;
        const int fontSize = IpadUi.UiFontSize - 2;
        var mask = new Rect(x - maskSize / 2, y - maskSize / 2, maskSize, maskSize);
        lockArt ??= new(content);
        g.PushState();
        // The board's RGB tint applies to the parent sprite only. The lock mask keeps its own alpha and tint.
        g.SetColorizeImages(false);
        lockArt.DrawLock(g, mask);
        int margin = level ? 0 : 10;
        var labelBounds = new Rect(mask.X + margin, y + (3 * fontSize) / 2, mask.Width - 2 * margin, mask.Height / 2 - 30);
        hud.Wrap(g, label, labelBounds, fontSize, new Color(153, 51, 0), alignment: UiHorizontalAlignment.Center);
        g.PopState();
    }

    private static string ProductDescription(CatalogItem item) => item.Id == FarmGame.WaterTowerId
        ? "参与「水落石出」！拜访摩乐乐和丝尔特，点水滴帮忙浇水，他们也会为你的水塔浇水。水塔有效期为5天。"
        : item.Description;

    private void DrawProduct(DrawingContext g, ManorContent content, CatalogItem item, Rect area, int grade = 0, int? shelfIndex = null)
    {
        if (ManorScenery.IsLadybug(item.Id) && content.Catalog.World(item.Id) is { } ladybug)
        {
            DrawLadybugProduct(g, content, item.Id, ladybug, area, shelfIndex);
            return;
        }
        if (group != Inventory && item.Field("rest_place") is 3 or 4)
        {
            var box = area;
            bool shelfCell = shelfIndex.HasValue;
            if (shelfCell)
            {
                int width = art!.Width("storeMenuBoard"), height = art.Height("storeMenuBoard");
                box = new(area.X + area.Width / 2 - width / 2, area.Y + area.Height / 2 - height / 2, width, height);
            }
            if (scenery.TryDrawStoreProduct(g, item, box, animationTime, shelfCell, nightProducts)) return;
        }
        if ((item.Type == 10 || item.Id == 14164 || FarmGame.IsManorPet(item)) &&
            content.PetArt.DrawPreview(g, item.Id, area, animationTime)) return;
        if (item.Id == 19001)
        {
            // WrapperManager.getSpriteWithObjectId: / MoleAnimation.getOffsetByAnim:direction: use clip 3.
            resident ??= content.Actor("mole");
            resident.Draw(g, 3, animationTime, area.X + area.Width / 2, area.Y + area.Height / 2 + 31);
            return;
        }
        var region = grade > 0 ? content.Catalog.Structure(item.Id,grade) : content.Catalog.Icon(item.Id) ?? content.Catalog.World(item.Id);
        if (region is not {} product) return;
        float ratio = Math.Max(product.Source.Width / (float)area.Width, product.Source.Height / (float)area.Height);
        float scale = ratio > .90f / .85f ? 1 / ratio : 1;
        int w = (int)MathF.Round(product.Source.Width * scale), h = (int)MathF.Round(product.Source.Height * scale);
        product.Draw(g, content, new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
    }

    private void DrawLadybugProduct(DrawingContext g, ManorContent content, int id, ArtRegion body, Rect area, int? shelfIndex)
    {
        int x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
        DrawCentered(body);
        // refreshRecommendedObject uses only the base sprite on the main menu.
        if (Menu) return;

        double started = ladybugDetailStarted;
        if (shelfIndex is int i)
        {
            // Re-entering the viewport creates a fresh sprite in the original scroll table.
            started = ladybugShelfAnimations.TryGetValue(i, out var playback) && playback.Frame == storeFrame - 1
                ? playback.Started : animationTime;
            ladybugShelfAnimations[i] = (storeFrame, started);
        }

        // Both retail and warehouse cells run [2, 3, 2] four times at 24 fps,
        // then restore the original child frame for the two-second delay.
        double phase = (animationTime - started) % 2.5;
        int frame = 1;
        if (phase < .5) frame = ManorScenery.LadybugFlapFrame(phase);
        if (content.Catalog.Variant(id, frame) is { } wing) DrawCentered(wing);

        void DrawCentered(ArtRegion sprite)
        {
            int width = sprite.Source.Width, height = sprite.Source.Height;
            sprite.Draw(g, content, new(x - width / 2, y - height / 2, width, height));
        }
    }

    private bool Back(FarmGame game)
    {
        if (group == 0) return true;
        SetGroup(game, group switch { >= 5 and <= 10 => 1, >= 11 and <= 16 => 2, Seeds => 6, _ => 0 });
        return false;
    }

    private bool OpenCategory(FarmGame game, int category)
    {
        if (category == 17) { Destination = Exit.Tasks; return true; }
        SetGroup(game, category);
        return false;
    }

    internal bool Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (purchaseDialog != null)
            return key is KeyCode.Escape or KeyCode.Back && ResolvePurchase(false, game, now);
        if (key is KeyCode.Escape or (KeyCode)'B') return true;
        if (key == KeyCode.Back) return Back(game);
        return false;
    }

    private void Focus(int index)
    {
        SelectProduct(index);
        storeRoot.InputRouter.SetFocus(choices[index], false);
        int y = index / Columns * RowHeight;
        shelf.SetScrollOffset(0, Math.Clamp(Scroll, Math.Max(0, y + RowHeight - Table.Height), Math.Min(MaxScroll, y)));
    }


    private static string? BoostLock(FarmGame game, CatalogItem item, DateTimeOffset now)
    {
        if (game.GetActiveBoostCard(item.RewardExperience > 0, now) != 0) return "同类型已购";
        return game.BonusCurrency < item.CostVipGold ? "超级贝壳不足" : null;
    }

    private void ShowBoostPurchase(FarmGame game, CatalogItem item, DateTimeOffset now)
    {
        boostPurchase = item;
        purchaseDialog = game.GetActiveBoostCard(item.RewardExperience > 0, now) != 0
            ? ResidentMessageBox.Notice("同类型的卡片只能购买一个哦！")
            : ResidentMessageBox.ForShellPurchase(item, game.BonusCurrency);
    }

    private bool ResolvePurchase(bool? confirm, FarmGame game, DateTimeOffset now)
    {
        if (confirm == null) return false;
        if (merchandisePrompt != null) return AnswerMerchandisePrompt(confirm.Value, game);
        bool notice = purchaseDialog!.IsNotice;
        bool shells = purchaseDialog.OffersShellStore;
        var item = boostPurchase;
        var pet = instantOrder;
        purchaseDialog = null;
        boostPurchase = null;
        instantOrder = null;
        if (notice || !confirm.Value) return false;
        if (shells) { Destination = Exit.LevelGifts; return true; }
        if (pet != null) return PurchaseInstantItem(game, pet);
        if (item != null)
        {
            if (game.BuyBoostCard(item.Id, now)) return true;
            ShowBoostPurchase(game, item, now);
        }
        else { game.RecruitResident(); feedback = game.Status; }
        return false;
    }

    private bool Choose(FarmGame game, DateTimeOffset now)
    {
        if (items.Length == 0) return false;
        var item = items[focused];
        if (focused < stock.Length)
        {
            if (game.NeedsWorkerToRetrieve(item)) { feedback = "没有空闲摩尔"; return false; }
            ChoseStored = stock[focused];
            return true;
        }
        if (group == Inventory && !game.GiftInventory.ContainsKey(item.Id)) return false;
        playSound(37);
        if (group != Inventory && MerchandiseLock(game, item) is not OrderLock.None and var reason)
        {
            ShowMerchandisePrompt(reason, item, game);
            return false;
        }
        if (item.Type == 28) { ShowBoostPurchase(game, item, now); return false; }
        if (item.Id == 19001) { purchaseDialog = ResidentMessageBox.ForRecruitment(game); return false; }
        if (FarmGame.IsManorPet(item) || FarmGame.IsWildlife(item.Id))
        {
            if (item.CostVipGold <= 0 || game.GiftInventory.ContainsKey(item.Id)) return PurchaseInstantItem(game, item);
            instantOrder = item;
            var order = OrderQuantity == 1 ? item : item with
            {
                Name = assets.Format($"{item.Name} ×{OrderQuantity}"),
                CostVipGold = item.CostVipGold * OrderQuantity
            };
            purchaseDialog = ResidentMessageBox.ForShellPurchase(order, game.BonusCurrency);
            return false;
        }
        if (item.Id == FarmGame.MiningPickId) { game.BuyMiningPick(); feedback = game.Status; return false; }
        if (item.Id == FarmGame.ExpandSouthId)
        {
            feedback = game.ExpandSouth() ? game.Status : game.SouthExpanded ? "南部已经扩充。" : assets.Format($"需要 {item.CostVipGold} 超级贝壳。");
            return false;
        }
        if (item.Id == FarmGame.ClearSnowfieldId)
        {
            feedback = game.ClearSnowfield() ? game.Status : game.SnowfieldOpen ? "雪原道路已经开通。" : "需要高地台阶、21 级和 10000 摩尔豆。";
            return false;
        }
        if (item.ShopType == 3 && item.Type == 25)
        {
            ShowMerchandisePrompt(OrderLock.ConfirmExchange, item, game);
            return false;
        }
        bool ok = item.IsPlant ? game.SelectPlant(item.Id) : game.SelectConstruction(item.Id);
        ChoseBuilding = ok && !item.IsPlant;
        if (ChoseBuilding && OrderQuantity > 1)
            OrderQuantity = Math.Min(OrderQuantity, Math.Max(1, game.ShopOrderCapacity(item)));
        if (!ok) feedback = item.FirstOrderQuest > game.ActiveQuestId ? assets.Format($"主线任务 {item.FirstOrderQuest} 开放订购") :
            item.OfflineLevel > game.Level ? assets.Format($"需要等级 {item.OfflineLevel}") :
            game.ReachedHouseLimit(item) ? FarmGame.HouseLimitMessage : "目前还不能选择这件商品。";
        return ok;
    }

    private bool PurchaseInstantItem(FarmGame game, CatalogItem item)
    {
        bool gift = game.GiftInventory.ContainsKey(item.Id);
        bool purchased = FarmGame.IsWildlife(item.Id) ? game.BuyWildlife(item.Id) : game.BuyPet(item.Id, OrderQuantity);
        if (!purchased) { feedback = game.Status; return false; }
        InstantPurchase = (gift ? 0 : item.CostGold * OrderQuantity, gift ? 0 : item.CostVipGold * OrderQuantity,
            (int)Math.Min(int.MaxValue, (long)item.RewardExperience * OrderQuantity));
        return true;
    }
}
