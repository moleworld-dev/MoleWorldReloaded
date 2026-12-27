using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using System.Text.Json.Serialization;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed record IslandStoreOffer(int Id, string Name, string Description, string Art, int Group, int Level,
    int Coins, int Shells, int Kind, int Duration, int Gold, int Xp, int Required, bool Featured, int VipOnly = 0);
internal sealed record IslandStoreCatalog(IslandStoreOffer[] Offers, Dictionary<string, int[]> Frames, Dictionary<string, string> Strings);
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(IslandStoreCatalog))]
internal sealed partial class IslandStoreJson : JsonSerializerContext;

internal sealed partial class IslandSave
{
    public long XpCardUntil { get; set; }
    public int XpCardPercent { get; set; }
    public long GoldCardUntil { get; set; }
    public int GoldCardPercent { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    internal const int GrillRestaurantLevel = 5;
    private bool NeedsRestaurantUpgrade(int id) => id == 30105 && State.HouseLevel < GrillRestaurantLevel;

    // NewSceneData.getLockType4Object: is consulted both for drawing the card and accepting the order.
    internal OrderLock OfferLock(IslandStoreOffer offer, long now)
    {
        int id = offer.Id;
        if (id is >= 31001 and <= 31004 && id - 31000 > State.Expansion + 1) return OrderLock.RequiredObject;
        if (NeedsRestaurantUpgrade(id)) return OrderLock.RestaurantLevel;
        if (offer.Kind == 28 && CardActive(offer, now)) return OrderLock.ActiveBoost;
        decorTypes.TryGetValue(id, out var decor);
        if (decor != null && AtDecorLimit(decor, includeWarehouse: true) ||
            id is >= 31001 and <= 31004 && id - 31000 <= State.Expansion ||
            id is >= 31005 and <= 31012 && State.Fragments.Contains(id)) return OrderLock.Owned;
        if (Level < offer.Level) return OrderLock.Level;
        if (ClubLevel < offer.VipOnly) return OrderLock.Membership;
        if ((IsShopId(id) || decor?.NeedsWorker == true) && AvailableStaff < 1) return OrderLock.Worker;
        if (State.Coins < offer.Coins) return OrderLock.Beans;
        return State.Potatoes < offer.Shells ? OrderLock.Shells : OrderLock.None;
    }

    internal int CardYield(int value, bool xp, long now)
    {
        int percent = xp ? State.XpCardPercent : State.GoldCardPercent;
        long until = xp ? State.XpCardUntil : State.GoldCardUntil;
        return until > now && percent is 120 or 150 ? (int)Math.Min(int.MaxValue, ((long)value * percent + 99) / 100) : value;
    }

    internal bool CardActive(IslandStoreOffer offer, long now) => (offer.Xp > 0 ? State.XpCardUntil : State.GoldCardUntil) > now;

    internal bool BuyStoreConsumable(IslandStoreOffer offer, long now)
    {
        if (offer.Kind is not (25 or 28) || State.Potatoes < offer.Shells || Level < offer.Level) return false;
        if (offer.Kind == 28)
        {
            if (CardActive(offer, now)) return false;
            if (offer.Xp > 0) { State.XpCardPercent = offer.Xp; State.XpCardUntil = now + offer.Duration; }
            else { State.GoldCardPercent = offer.Gold; State.GoldCardUntil = now + offer.Duration; }
        }
        else if (offer.Gold > int.MaxValue - State.Coins)
        {
            Status = "摩尔豆余额达到上限，无法兑换这份礼包。";
            return false;
        }
        ChangeBalance(coins: offer.Kind == 25 ? offer.Gold : 0, shells: -offer.Shells);
        Status = FormatMessage($"已购买{offer.Name}。");
        return true;
    }
}

internal sealed partial class GoldenIslandView
{
    private static readonly int[] StoreFront = [1, 2, 3, 4, 17], StoreBuildings = [5, 6, 7, 8, 9, 10], StoreDecor = [11, 12, 13, 14, 15, 16];
    private StoreLayout RetailLayout => new(Viewport, controlsViewport);
    private Rect StoreList => RetailLayout.ShelfArea;
    private IslandStoreCatalog storeCatalog = null!;
    private int storeGroup = -1, storeChoice, categoryFocus;
    private ManorListScroll islandOffers = OfferList(StoreLayout.Table);
    private static ManorListScroll OfferList(Rect area) => new(area, shelf: new StoreShelf(90));
    private readonly HashSet<int> newStoreCategories = [];
    private bool keyFocused;
    internal Action? RequestStoreCamera { get; init; }
    internal Action? RequestStoreVip { get; init; }
    internal Action? RequestFreeShells { get; init; }
    internal Func<long> StoreMilliseconds { get; init; } = () => Environment.TickCount64;
    private (int Index, long Time)? lastStoreTap;
    private IslandStoreOffer? recommendedOffer;
    private IslandStoreOffer[] featuredOffers = [];
    internal int RecommendedOfferId => recommendedOffer?.Id ?? 0;
    private IslandStoreOffer[] stock = [];
    private ResidentMessageBox? storeMessage;
    private Action? storeConfirmed;
    internal bool InIslandStore => storeGroup >= 0;
    private int OfferCount => stock.Length + (storeGroup == 4 ? content.Store.Shells.Length : 0);
    internal StoreArt.ShellOffer? SelectedIslandShell => storeGroup == 4 && storeChoice >= stock.Length
        ? content.Store.Shells[storeChoice - stock.Length] : null;
    internal int SelectedStoreId => SelectedIslandShell?.Id ?? stock.ElementAtOrDefault(storeChoice)?.Id ?? 0;
    private bool CategoryPage => storeGroup <= 2;
    private int[] CategoryIds => storeGroup switch { 0 => StoreFront, 1 => StoreBuildings, _ => StoreDecor };
    private ManorListScroll? ActiveOfferList => InIslandStore && !CategoryPage && storeMessage == null ? islandOffers : null;

    internal void UpdateOfferShelf(bool active) =>
        islandOffers.UpdateShelf(active && ActiveOfferList != null);

    private void ResizeIslandOffers()
    {
        if (islandOffers.Viewport == StoreList) return;
        int oldColumns = 2 + (islandOffers.Viewport.Width - StoreLayout.Table.Width) / StoreLayout.ColumnWidth;
        int first = (int)(islandOffers.Offset / StoreLayout.RowHeight) * oldColumns;
        float remainder = islandOffers.Offset % StoreLayout.RowHeight;
        islandOffers = OfferList(StoreList);
        ResetOfferScroll(first / RetailLayout.Columns * StoreLayout.RowHeight + remainder);
        lastStoreTap = null;
    }

    private void ResetOfferScroll(float offset)
    {
        int columns = RetailLayout.Columns;
        islandOffers.SetContentLength((OfferCount + columns - 1) / columns * StoreLayout.RowHeight);
        islandOffers.ScrollTo(offset);
        islandOffers.PointerScrolled = () => lastStoreTap = null;
    }

    private void EnsureIslandStore()
    {
        if (storeCatalog == null)
        {
            storeCatalog = JsonSerializer.Deserialize(content.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
            featuredOffers = storeCatalog.Offers.Where(o => o.Featured).ToArray();
            foreach (var offer in featuredOffers)
            {
                newStoreCategories.Add(3);
                newStoreCategories.Add(offer.Group);
                newStoreCategories.Add(offer.Group <= 10 ? 1 : 2);
            }
        }
    }

    private void OpenIslandStoreItem(int id)
    {
        EnsureIslandStore();
        var offer = storeCatalog.Offers.FirstOrDefault(o => o.Id == id);
        OpenIslandStore(offer?.Group ?? 0, id);
    }

    private void OpenIslandStore(int group = 0, int focus = 0)
    {
        EnsureIslandStore();
        ledgerOpen = false;
        storeMessage = null;
        storeConfirmed = null;
        storeGroup = group;
        lastStoreTap = null;
        categoryFocus = storeChoice = 0;
        keyFocused = false;
        if (group == 0 && featuredOffers.Length != 0) recommendedOffer = featuredOffers[Random.Shared.Next(featuredOffers.Length)];
        stock = group == 3 ? featuredOffers : storeCatalog.Offers.Where(o => o.Group == group).ToArray();
        ResetOfferScroll(0);
        if (focus != 0) FocusOffer(Array.FindIndex(stock, item => item.Id == focus));
    }

    // The shop shortcut overlays its side panel. A shortage callback detaches the panel first.
    private void ShowIslandShellStore()
    {
        playUi(37);
        OpenIslandShellStore();
    }

    internal void OpenIslandShellStore()
    {
        OpenIslandStore(4);
        FocusOffer(stock.Length);
        islandOffers.ScrollTo((storeChoice / RetailLayout.Columns + 2) * StoreLayout.RowHeight - StoreList.Height);
    }

    private void FocusOffer(int index)
    {
        lastStoreTap = null;
        if (OfferCount == 0) return;
        storeChoice = Math.Clamp(index, 0, OfferCount - 1);
        int top = storeChoice / RetailLayout.Columns * StoreLayout.RowHeight;
        islandOffers.Reveal(top, top + StoreLayout.RowHeight);
    }

    private void DismissStoreOrigin()
    {
        DismissConstruction();
        InRestaurant = InApartment = false;
        openShop = null;
        shopProducts = false;
    }

    private void OpenIslandLedger()
    {
        DismissStoreOrigin();
        storeGroup = -1;
        storeMessage = null;
        storeConfirmed = null;
        ledgerPage = LedgerPage.Village;
        ledgerOpen = true;
    }

    private void StoreBack()
    {
        if (storeGroup == 0) storeGroup = -1;
        else OpenIslandStore(storeGroup is >= 5 and <= 10 ? 1 : storeGroup is >= 11 and <= 16 ? 2 : 0);
        playUi(38);
    }

    private void OpenIslandFreeShells()
    {
        // onButtonPowerWallSelected closes the store and opens the free page over the active village.
        if (RequestFreeShells == null) return;
        DismissStoreOrigin();
        storeGroup = -1;
        lastStoreTap = null;
        RequestFreeShells();
    }

    private void EnterCategory(int group)
    {
        playUi(37);
        if (group == 17) { OpenIslandFreeShells(); return; }
        OpenIslandStore(group);
    }

    private string CategoryTitle(int group) => group == 6 ? storeCatalog.Strings["STORE_MENU_NAME_NEWISLAND_6"] : content.Store.Names[group];

    private void DrawOfferImage(DrawingContext g, IslandStoreOffer offer, Rect box)
    {
        Image sheet;
        Rect src;
        if (offer.Art.Length > 0)
        {
            sheet = content.Picture(offer.Art);
            src = new(0, 0, sheet.Width, sheet.Height);
        }
        else
        {
            sheet = content.Retail.Get("IslandStoreOffers");
            var r = storeCatalog.Frames[offer.Id.ToString()];
            src = new(r[0], r[1], r[2], r[3]);
        }
        float scale = Math.Min(1, Math.Min(box.Width / (float)src.Width, box.Height / (float)src.Height));
        int w = (int)MathF.Round(src.Width * scale), h = (int)MathF.Round(src.Height * scale);
        g.DrawImage(sheet, new Rect(box.X + (box.Width-w)/2, box.Y + (box.Height-h)/2, w, h), src);
    }

    private void DrawIslandStore(DrawingContext g, ManorHud hud)
    {
        var art = content.Store;
        ManorHud.ShadeViewport(g, new Color(239, 170, 66, 255));
        art.Draw(g, "storeBackBoard", 512, 495, 65 * Viewport.Width / 1024f);
        if (CategoryPage)
        {
            bool front = storeGroup == 0;
            for (int i=0; i<CategoryIds.Length; i++)
            {
                int id = CategoryIds[i];
                var pos = RetailLayout.Center(i, front); int x=(int)pos.X, y=(int)pos.Y;
                art.Draw(g, "storeInfoBoard", x,y, front ? .8f : 1);
                if (id == 17)
                {
                    art.Draw(g, "storeMenuType_bg4", x-8, y-12, .8f, 1);
                    art.Animation.Draw(g, 0, animation, x, y+60);
                }
                else if (id == 6)
                {
                    var r = storeCatalog.Frames["island6"];
                    g.DrawImage(content.Retail.Get("IslandStoreOffers"), new Rect(x-r[2]/2,y-r[3]/2,r[2],r[3]), new(r[0],r[1],r[2],r[3]));
                }
                else
                {
                    art.Draw(g, "storeMenuType_"+id, x,y);
                    if (id==3) art.Animation.Draw(g,1,animation,x,y+60);
                }
                ShopLabel(g,hud,CategoryTitle(id),x,y+132,Color.White,IpadUi.UiFontSize+4);
                if (newStoreCategories.Contains(id)) art.Draw(g, "storeitemback_new", x + (front ? 94 : 117) - 30, y - 117 + 28);
                if (keyFocused && categoryFocus == i) art.Draw(g,"arrowdown",x,y-108);
            }
            if (front && recommendedOffer is {} featured)
            {
                var area = art.DrawRecommendation(g, hud, featured.Description);
                DrawOfferImage(g, featured, area);
            }
        }
        else
        {
            art.DrawShelfBoard(g, RetailLayout);
            g.PushState();
            g.Translate(RetailLayout.DetailsX, 0);
            var details = art.Draw(g,"storeObjectInfoBoard",266,492);
            if (OfferCount == 0) ShopLabel(g,hud,"暂无商品",266,457,Color.White);
            else if (SelectedIslandShell is { } shell) art.DrawShellDetails(g, hud, details, shell);
            else
            {
                var offer = stock[storeChoice];
                ShopLabel(g,hud,offer.Name,266,290,Color.White);
                if (offer.VipOnly > 0) ShopLabel(g, hud, content.Format($"会员等级 {offer.VipOnly}"), 266, 324, Color.White, 19);
                art.Draw(g,"storeInfoBoard",157,453);
                DrawOfferImage(g,offer,new(54,350,207,207));
                hud.Wrap(g,offer.Description,new(285,353,200,200),20,Color.White);
                art.DrawUnitPrice(g, hud, details, offer.Coins, offer.Shells);
                art.Draw(g,"buttonStoreBuyNow",266,683);
            }
            g.PopState();
            islandOffers.Draw(g, graphics => DrawIslandOfferRows(graphics, hud));
            art.DrawShelfMasks(g, RetailLayout);
        }
        art.DrawToolbar(g, content, RetailLayout, storeGroup);
        int xp=game.TotalExperience;
        g.PushState();
        g.Translate(controlsViewport.X, controlsViewport.Y);
        hud.DrawUserBoard(g,portraits.DisplayNickname,0,game.Level,xp,game.State.Coins,game.State.Potatoes,game.AvailableStaff,game.State.Staff,true);
        portraits.Draw(g,portraits.SelectedId,ManorHud.BoardPortrait,animation);
        g.PopState();
        storeMessage?.Draw(g,hud,content);
    }

    private string OfferLockText(IslandStoreOffer offer, OrderLock reason, bool message)
    {
        string subject = reason == OrderLock.RequiredObject
            ? storeCatalog.Offers.First(o => o.Id == offer.Required).Name : offer.Name;
        int level = reason switch
        {
            OrderLock.RestaurantLevel => GoldenIslandGame.GrillRestaurantLevel,
            OrderLock.Membership => offer.VipOnly,
            _ => offer.Level
        };
        return content.Store.LockLabel(reason, subject, level, message);
    }

    private void DrawIslandOfferRows(DrawingContext g, ManorHud hud)
    {
        var art = content.Store;
        long now = Now();
        float offset = islandOffers.Offset;
        for (int i = (int)(offset / StoreLayout.RowHeight) * RetailLayout.Columns; i < OfferCount; i++)
        {
            var box = RetailLayout.Card(i);
            if (box.Y - offset >= StoreList.Y + StoreList.Height) break;
            int x = box.X + 103, y = box.Y + 103;
            if (i >= stock.Length)
            {
                art.DrawShellCard(g, art.Shells[i - stock.Length], x, y, i == storeChoice);
                continue;
            }
            var offer = stock[i];
            var reason = game.OfferLock(offer, now);
            string? locked = reason == OrderLock.None ? null : OfferLockText(offer, reason, message: false);
            art.DrawCardBoard(g, x, y, i == storeChoice, locked != null);
            DrawOfferImage(g, offer, new(x - 87, y - 87, 175, 175));
            art.DrawCardOverlay(g, hud, content, box, locked, reason, offer.Featured);
        }
    }

    private void StorePrompt(string text, Action? yes = null)
    {
        storeConfirmed = yes;
        storeMessage = yes == null ? ResidentMessageBox.Notice(text) : ResidentMessageBox.Confirm(text);
    }

    private void EndStorePrompt(bool? result)
    {
        if (result is not bool accepted) return;
        var callback = storeConfirmed;
        storeMessage=null; storeConfirmed=null;
        if (accepted) callback?.Invoke();
    }

    private void BuySelectedOffer()
    {
        lastStoreTap = null;
        if (SelectedIslandShell is {} offer)
        {
            if (offer.OpensFreePage) { OpenIslandFreeShells(); return; }
            int credited = game.ClaimFreeShells(offer.Count);
            playUi(37);
            StorePrompt(content.Store.ShellReceipt(credited, game.State.Potatoes));
        }
        else if (storeChoice < stock.Length) BuyOffer(stock[storeChoice]);
    }

    private void BuyOffer(IslandStoreOffer offer, bool confirmed = false)
    {
        lastStoreTap = null;
        var reason = game.OfferLock(offer, Now());
        if (reason != OrderLock.None)
        {
            Action? resolve = reason switch
            {
                OrderLock.RequiredObject => () => OpenIslandStore(10, offer.Required),
                OrderLock.Beans => () => OpenIslandStore(4),
                OrderLock.Membership or OrderLock.Shells => OpenIslandShellStore,
                OrderLock.Worker => () => { DismissStoreOrigin(); storeGroup = -1; OpenApartment(); },
                _ => null
            };
            StorePrompt(OfferLockText(offer, reason, message: true), resolve);
            return;
        }
        bool isLand = offer.Id is >= 31001 and <= 31004;
        bool isFragment = offer.Id is >= 31005 and <= 31012;
        bool animal = game.IsIslandAnimal(offer.Id);
        if (offer.Shells>0 && !confirmed && (offer.Kind is 25 or 28 || isFragment || animal))
        {
            StorePrompt(storeCatalog.Strings["USE_VIPGOLD_BUY"].Replace("%d",offer.Shells.ToString()).Replace("%@",offer.Name),
                ()=>BuyOffer(offer,true));
            return;
        }
        IslandShopYield reward = default;
        if (isLand) { game.Expand(); ClampCamera(); }
        else if (offer.Kind is 25 or 28)
        {
            if (!game.BuyStoreConsumable(offer, Now())) { StorePrompt(game.Status); return; }
            if (offer.Kind == 25) reward = new(offer.Gold, 0, 0);
        }
        else if (isFragment)
        {
            if (!game.BuyFragment(offer.Id)) { StorePrompt(game.Status); return; }
        }
        else if (animal)
        {
            var pet = game.Decor(offer.Id);
            if (!game.BuyAnimal(pet, camera + ViewportCenter)) { StorePrompt(game.Status); return; }
            if (pet.Roaming) reward = new(0, pet.Xp, game.State.HouseUpgradeReady > Now() ? 0 : pet.Popularity);
            UpdateIslandPets(0);
        }
        else if (offer.Id is >=30101 and <=30105) { game.ToggleBlueprint(game.Blueprint(offer.Id)); if (game.PendingBuild==null) { StorePrompt(game.Status);return; } }
        else
        {
            game.ChooseDecor(game.Decor(offer.Id), fromStore: true);
            if(game.PendingDecor==null && !game.Planting){StorePrompt(game.Status);return;}
        }
        playUi(37);
        storeGroup=-1;
        DismissStoreOrigin();
        if (game.PendingPlacementId == offer.Id) BeginIslandPlacement(offer.Id, IslandEditSource.Store);
        else PlayIslandOutput(camera + ViewportCenter, reward, offer.Coins, offer.Shells);
    }

    private void AddStoreControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(storeMessage, EndStorePrompt, add)) return;
        int right = RetailLayout.ToolbarRight, top = RetailLayout.ToolbarTop;
        Add(new(228 + controlsViewport.X, top, 123, 90), "岛屿菜单", OpenIslandLedger);
        Add(new(665 + right, 80 + top, 72, 110), "布置岛屿", BeginIslandEdit);
        Add(new(747 + right, 80 + top, 74, 110), "会员特权", () => { playUi(37); RequestStoreVip?.Invoke(); });
        Add(new(828 + right, 80 + top, 75, 110), "拍照", () => RequestStoreCamera?.Invoke());
        Add(new(911 + right, 38 + top, 113, 153), "返回", StoreBack);
        if (CategoryPage)
        {
            for (int i = 0; i < CategoryIds.Length; i++)
            {
                int group = CategoryIds[i];
                var center = RetailLayout.Center(i, storeGroup == 0);
                int half = storeGroup == 0 ? 96 : 118;
                Add(new((int)center.X - half, (int)center.Y - 118, 2 * half + 1, 237), CategoryTitle(group), () => EnterCategory(group));
            }
            if (storeGroup == 0 && recommendedOffer is {} featured)
                Add(new(401, 661, 222, 83), "查看推荐商品", () => { playUi(37); OpenIslandStore(3, featured.Id); });
        }
        else if (OfferCount > 0)
            Add(RetailLayout.Buy, SelectedIslandShell?.ActionLabel ?? "购买", BuySelectedOffer);

        void Add(Rect bounds, string label, Action action) => add(bounds, label, () => { keyFocused = false; lastStoreTap = null; action(); });
    }

    private void TapIslandStore(Vector2 p)
    {
        if (storeMessage != null || CategoryPage) return;
        keyFocused = false;
        if(ManorHud.Inside(StoreList,p))
        {
            p.Y += islandOffers.Offset;
            for (int i = 0; i < OfferCount; i++)
            {
                if (!ManorHud.Inside(RetailLayout.Card(i), p)) continue;
                long ms = StoreMilliseconds();
                bool buy = storeChoice == i && lastStoreTap is {} last && last.Index == i && ms - last.Time is >= 0 and < 300;
                if (storeChoice != i) playUi(37);
                storeChoice = i;
                if (buy) BuySelectedOffer();
                else lastStoreTap = (i, ms);
                break;
            }
        }
    }

    internal bool IslandStoreKey(KeyCode k)
    {
        if (!InIslandStore) return false;
        if (storeMessage!=null) {EndStorePrompt(storeMessage.Key(k));return true;}
        if (k is KeyCode.Back or KeyCode.Escape) {StoreBack();return true;}
        if (k==(KeyCode)'E') {BeginIslandEdit();return true;}
        if (k==(KeyCode)'L') {OpenIslandLedger();return true;}
        bool enter=k is KeyCode.Return or KeyCode.Space;
        if (CategoryPage)
        {
            int delta=k switch { KeyCode.Left=>-1, KeyCode.Right=>1, KeyCode.Up=>-3, KeyCode.Down=>3, _=>0 };
            categoryFocus=Math.Clamp(categoryFocus+delta,0,CategoryIds.Length-1);
            if(delta!=0) keyFocused=true;
            if (enter) EnterCategory(CategoryIds[categoryFocus]);
        }
        else if(OfferCount>0)
        {
            int cols = RetailLayout.Columns;
            int delta=k switch {KeyCode.Left=>-1,KeyCode.Right=>1,KeyCode.Up=>-cols,KeyCode.Down=>cols,KeyCode.Next=>2*cols,KeyCode.Prior=>-2*cols,_=>0};
            if(delta!=0) FocusOffer(storeChoice+delta);
            if(enter) BuySelectedOffer();
        }
        return true;
    }
}
