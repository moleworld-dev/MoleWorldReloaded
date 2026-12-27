using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Scenery;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal sealed partial class ManorStore(ManorContent assets, ManorScenery scenery, Action<int> playSound, Func<DateTimeOffset> now)
{
    internal enum Exit { Manor, Menu, Edit, FreeShells, Vip }
    internal Exit Destination { get; private set; }
    internal bool PhotoRequested { get; set; }
    internal void Resume() => Destination = Exit.Manor;

    private void SelectProduct(int index)
    {
        focused = index;
        if (group == 4 && buyButton != null)
            buyButton.AccessibleName = assets.Text(SelectedShell?.ActionLabel ?? "购买");
        feedback = "";
    }

    internal bool ChoseBuilding { get; private set; }
    internal bool InInventory => group == Inventory;
    internal CatalogItem? ExchangedBundle { get; private set; }
    internal (int Coins, int Shells, int Experience, int Residents)? InstantPurchase { get; private set; }
    internal StoredStack? ChoseStored { get; private set; }

    internal const int Inventory = 19;
    private const int Seeds = 18, BoardSize = StoreLayout.BoardSize, RowHeight = StoreLayout.RowHeight;
    private static readonly int[] Front = [1, 2, 3, 4, 17], Buildings = [5, 6, 7, 8, 9, 10], Decorations = [11, 12, 13, 14, 15, 16];
    private static readonly Rect Table = StoreLayout.Table;
    internal StoreArt Art => assets.Store;
    internal void RefreshLanguage()
    {
        assets.ReleaseStore();
        shelf.AccessibleName = assets.Text("商品货架");
    }
    private ASpriteSheet? resident;
    private ResidentMessageBox? purchaseDialog;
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
    private int ProductCount => items.Length + (group == 4 ? Art.Shells.Length : 0);
    internal StoreArt.ShellOffer? SelectedShell => group == 4 && focused >= items.Length
        ? Art.Shells[focused - items.Length] : null;
    internal bool CanShowHints => !Menu || feedback.Length == 0;
    internal bool CanPage => purchaseDialog == null && !Menu && MaxScroll > 0;
    internal bool ShowingPurchaseNotice => purchaseDialog?.IsNotice == true;
    private StoredStack[] stock = [];
    private bool Menu => group is 0 or 1 or 2;
    private int[] Groups => group == 0 ? Front : group == 1 ? Buildings : Decorations;
    private int Scroll => (int)Math.Round(shelf.ScrollY);
    private int MaxScroll => Math.Max(0, (int)(shelf.ContentSize.Height - shelf.ViewportSize.Height));

    internal void Open(FarmGame game, int initialGroup = 0)
    {
        ResetPointer();
        Destination = Exit.Manor;
        ChoseBuilding = PhotoRequested = false;
        ChoseStored = null;
        ExchangedBundle = null;
        InstantPurchase = null;
        purchaseDialog = null;
        merchandisePrompt = null;
        recommendations = Merchandise(game, 3);
        SetGroup(game, initialGroup);
    }

    internal void OpenInventory(FarmGame game) => Open(game, Inventory);

    internal void OpenShellStore(FarmGame game)
    {
        Open(game, 4);
        RevealIndex(items.Length);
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
        RevealProduct(objectId);
        return true;
    }

    private void RevealProduct(int objectId) => RevealIndex(Array.FindIndex(items, entry => entry.Id == objectId));

    private void RevealIndex(int index)
    {
        if (index >= 0 && index < ProductCount)
        {
            SelectProduct(index);
            storeRoot.InputRouter.SetFocus(choices[index], false);
            // gotoIndexFromStart: scrolls to the cell before the target in the bottom-up table.
            int row = index / Columns;
            shelf.SetScrollOffset(0, (row + 2) * RowHeight - Table.Height);
        }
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
            Inventory => all.Where(i => game.InventoryCount(i.Id) > 0 || i.IsStructure && game.OwnedCount(i.Id) > 0 || game.GiftInventory.ContainsKey(i.Id))
                .OrderBy(i => i.Level).ThenBy(i => i.Id).ToArray(),
            _ => []
        };
    }

    private void SetGroup(FarmGame game, int value)
    {
        group = value;
        if (group == 0 && recommendations.Length != 0) featured = Random.Shared.Next(recommendations.Length);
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

    private Vector2 Center(int i, bool front) => Layout.Center(i, front);
    private Rect Card(int i)
    {
        var card = Layout.Card(i);
        card.Y -= Scroll;
        return card;
    }
    private static void CenterText(DrawingContext g, ManorHud hud, string s, int x, int y, int size, Color color) =>
        hud.Text(g, s, x - hud.TextWidth(s, size) / 2, y - hud.LineHeight(size) / 2, size, color);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, double elapsed, DateTimeOffset now,
        int? tutorialObject = null)
    {
        animationTime = elapsed;
        storeFrame++;
        frameTime = now;
        nightProducts = game.NightEffectsEnabled && FarmGame.ManorNightStage(now) >= 0;
        var guide = ResolveGuide(tutorialObject);
        // CCLayerColor initWithColor: 0xff42aaef, packed RGBA on ARM.
        g.Color = new Color(239, 170, 66); g.FillRect(viewport);
        Art.Draw(g, "storeBackBoard", 512, 495, 65 * viewport.Width / 1024f);
        if (Menu)
        {
            DrawCategories(g, hud, content, elapsed, guide.HasValue);
            if (feedback.Length > 0) CenterText(g, hud, feedback, 512, 180, 19, ManorHud.Ink);
        }
        else DrawDetails(g, hud, content, game, now, guide);
        int title = group is >= 0 and <= 16 ? group : group == Seeds ? 6 : 0;
        Art.DrawToolbar(g, content, Layout, title);
        if (guide is {} overlay && overlay.Kind != GuideKind.Cell) DrawGuide(g, content, overlay);
    }

    internal void DrawConfirmation(DrawingContext g, ManorHud hud, ManorContent content)
    {
        if (purchaseDialog == null) return;
        purchaseDialog.Draw(g, hud, content);
        if (storeRoot.InputRouter.FocusedNode is StoreButton { IsFocusVisible: true } button)
        {
            Rect bounds = button.GetAbsoluteBounds().ToRect();
            g.Color = ManorHud.Cream;
            g.DrawRect(bounds.X + viewport.X - 2, bounds.Y + viewport.Y - 2, bounds.Width + 4, bounds.Height + 4);
        }
    }

    internal static void DrawHeader(DrawingContext g, Image image, Rect viewport)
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
                g.ColorizeImages = true;
                g.Color = new Color(255, 153, 0);
            }
            Art.Draw(g, "storeInfoBoard", x, y, front ? .8f : 1);
            if (tintFocus) g.PopState();
            if (category == 17)
            {
                Art.Draw(g, "storeMenuType_bg4", x - 8, y - 12, .8f, 1);
                Art.Animation.Draw(g, 0, elapsed, x, y + 60);
            }
            else
            {
                Art.Draw(g, "storeMenuType_" + category, x, y);
                if (category == 3) Art.Animation.Draw(g, 1, elapsed, x, y + 60);
            }
            CenterText(g, hud, Art.Names[category], x, y + 132, IpadUi.UiFontSize + 4, Color.White);
            if (NewCategories.Contains(category)) Art.Draw(g, "storeitemback_new", x + (front ? 94 : 117) - 30, y - 117 + 28);
            if (keyboardMenu && i == menuFocus && !guiding) Art.Draw(g, "arrowdown", x, y - 108);
        }
        if (!front || recommendations.Length == 0) return;
        var item = recommendations[featured];
        var area = Art.DrawRecommendation(g, hud, ProductDescription(item));
        DrawProduct(g, content, item, area);
    }

    private void DrawDetails(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, StoreGuide? guide)
    {
        Art.DrawShelfBoard(g, Layout);
        g.PushState();
        g.Translate(DetailsX, 0);
        var details = Art.Draw(g, "storeObjectInfoBoard", 266, 492);
        if (group is 6 or Seeds) hud.Text(g, group == Seeds ? "农场园艺" : "选择种子", 480, 134, 22, ManorHud.Ink);
        hud.Text(g, group == Inventory ? "庄园仓库" : "查看仓库", 352, 134, 22, ManorHud.Ink);
        if (ProductCount == 0)
        {
            CenterText(g, hud, group == Inventory ? "仓库里还没有物品。" : "暂无商品", 266, 457, 22, Color.White);
            g.PopState();
            return;
        }
        if (SelectedShell is { } offer) Art.DrawShellDetails(g, hud, details, offer);
        else DrawMerchandiseDetails(g, hud, content, game, details);
        g.PopState();
        g.PushState();
        g.Translate(viewport.X, viewport.Y);
        shelf.DrawTree(g);
        g.PopState();
        if (guide is { Kind: GuideKind.Cell } cell) DrawGuide(g, content, cell);
        Art.DrawShelfMasks(g, Layout);
    }

    private void DrawMerchandiseDetails(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, Rect details)
    {
        var sel = items[focused];
        CenterText(g, hud, sel.Name, 266, 290, 22, Color.White);
        Art.Draw(g, "storeInfoBoard", 157, 453);
        if (ladybugDetailIndex != focused)
        {
            ladybugDetailIndex = focused;
            ladybugDetailStarted = animationTime;
        }
        DrawProduct(g, content, sel, new(54, 350, 207, 207), focused < stock.Length ? stock[focused].Grade : 0);
        string description = feedback.Length > 0 ? feedback : ProductDescription(sel);
        int giftCount = group == Inventory ? game.GiftInventory.GetValueOrDefault(sel.Id) : 0;
        if (group == Inventory && feedback.Length == 0)
        {
            int count = focused < stock.Length ? stock[focused].Count : giftCount;
            description = count > 0 ? assets.Format($"库存 {count}　{sel.Name}") :
                assets.Format($"已收获 {game.InventoryCount(sel.Id)}　庄园中 {game.OwnedCount(sel.Id)}　") + description;
            if (focused < stock.Length && sel.Type == 5) description += assets.Format($"　{stock[focused].Grade + 1}级");
        }
        hud.Wrap(g, description, new(285, 353, 200, 200), 20, Color.White);
        if (group != Inventory) Art.DrawUnitPrice(g, hud, details, sel.CostGold, sel.CostVipGold);
        if (group is not (Seeds or Inventory)) Art.Draw(g, "buttonStoreBuyNow", 266, 683);
        else if (group == Seeds || focused < stock.Length || giftCount > 0)
            hud.Button(g, StoreLayout.BuyInPanel, group == Seeds ? "选择品种" : "取出并摆放", primary: true);
    }

    private void DrawCard(DrawingContext g, ManorHud hud, FarmGame game, DateTimeOffset time, int i, Rect card)
    {
        int worldY = card.Y + viewport.Y;
        if (worldY >= Table.Y + Table.Height || worldY + card.Height <= Table.Y) return;
        int x = card.X + 103, y = card.Y + 103;
        if (i >= items.Length)
        {
            Art.DrawShellCard(g, Art.Shells[i - items.Length], x, y, i == focused);
            return;
        }
        var item = items[i];
        var reason = group == Inventory ? OrderLock.None : MerchandiseLock(game, item, time);
        string? locked = MerchandiseLockText(reason, item, game, message: false);
        Art.DrawCardBoard(g, x, y, i == focused, locked != null);
        DrawProduct(g, assets, item, new(x - 87, y - 87, 175, 175), i < stock.Length ? stock[i].Grade : 0, shelfIndex: i);
        Art.DrawCardOverlay(g, hud, assets, card, locked, reason, (item.Field("store_able") & 4) != 0);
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
                int width = Art.Width("storeMenuBoard"), height = Art.Height("storeMenuBoard");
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
        playSound(38);
        if (group == 0) return true;
        int child = group;
        SetGroup(game, group switch { >= 5 and <= 10 => 1, >= 11 and <= 16 => 2, Seeds => 6, _ => 0 });
        if (Menu && storeRoot.InputRouter.FocusVisible && Array.IndexOf(Groups, child) is >= 0 and var index)
        {
            menuFocus = index;
            keyboardMenu = true;
            storeRoot.InputRouter.SetFocus(choices[index], false);
        }
        return false;
    }

    private bool OpenCategory(FarmGame game, int category)
    {
        playSound(37);
        if (category == 17) { Destination = Exit.FreeShells; return true; }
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


    private bool Choose(FarmGame game, DateTimeOffset now)
    {
        lastCardTap = null;
        if (SelectedShell is {} offer)
        {
            playSound(37);
            if (offer.OpensFreePage) { Destination = Exit.FreeShells; return true; }
            int credited = game.ClaimFreeShells(offer.Count);
            purchaseDialog = ResidentMessageBox.Notice(Art.ShellReceipt(credited, game.BonusCurrency));
            return false;
        }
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
        if (group != Inventory && MerchandiseLock(game, item, now) is not OrderLock.None and var reason)
        {
            ShowMerchandisePrompt(reason, item, game);
            return false;
        }
        // onBuyItem: checks the west crossing only on purchase, after the normal shelf locks.
        if (item.Id == FarmGame.MermaidId && !game.WestBankOpen)
        {
            ShowMerchandisePrompt(OrderLock.WestBank, item, game);
            return false;
        }
        // NewStyleStoreMainLayer.onBuyItem: confirms shell-priced immediate purchases
        // before closing the store. Placed items still wait for the map's green check.
        if (FarmGame.IsManorPet(item) || FarmGame.IsWildlife(item.Id) || item.Type is 19 or 20 or 25 or 28 ||
            item.Id == FarmGame.MiningPickId)
        {
            if (item.CostVipGold <= 0 || game.GiftInventory.ContainsKey(item.Id)) return PurchaseInstantItem(game, item, now);
            ShowMerchandisePrompt(OrderLock.ConfirmPurchase, item, game);
            return false;
        }
        bool ok = item.IsPlant ? game.SelectPlant(item.Id) : game.SelectConstruction(item.Id);
        ChoseBuilding = ok && !item.IsPlant;
        if (!ok) feedback = item.FirstOrderQuest > game.ActiveQuestId ? assets.Format($"主线任务 {item.FirstOrderQuest} 开放订购") :
            item.OfflineLevel > game.Level ? assets.Format($"需要等级 {item.OfflineLevel}") :
            game.ReachedHouseLimit(item) ? FarmGame.HouseLimitMessage : "目前还不能选择这件商品。";
        return ok;
    }

    private bool PurchaseInstantItem(FarmGame game, CatalogItem item, DateTimeOffset time)
    {
        if (item.Type == 25)
        {
            if (!game.ExchangeShells(item.Id)) return false;
            ExchangedBundle = item;
            return true;
        }
        int coins = game.Coins, shells = game.BonusCurrency, experience = game.Experience, residents = game.ResidentCount;
        bool purchased = item.Id switch
        {
            19001 => game.RecruitResident(),
            FarmGame.MiningPickId => game.BuyMiningPick(),
            FarmGame.ExpandSouthId => game.ExpandSouth(),
            FarmGame.ClearSnowfieldId => game.ClearSnowfield(),
            FarmGame.FishId or FarmGame.BirdsId => game.BuyWildlife(item.Id),
            _ when item.Type == 28 => game.BuyBoostCard(item.Id, time),
            _ => game.BuyPet(item.Id)
        };
        if (!purchased) { feedback = game.Status; return false; }
        InstantPurchase = (coins - game.Coins, shells - game.BonusCurrency, game.Experience - experience, game.ResidentCount - residents);
        return true;
    }
}
