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
    private static readonly Rect StoreList = new(550, 258, 439, 460);
    private StoreArt? islandStoreArt;
    private IslandStoreCatalog storeCatalog = null!;
    private int storeGroup = -1, storeChoice, categoryFocus;
    private readonly ManorListScroll islandOffers = new(StoreList, 90);
    private bool keyFocused;
    internal Action? RequestStoreCamera { get; init; }
    private IslandStoreOffer[] stock = [];
    private ResidentMessageBox? storeMessage;
    private Action? storeConfirmed;
    internal bool InIslandStore => storeGroup >= 0;
    internal int SelectedStoreId => stock.ElementAtOrDefault(storeChoice)?.Id ?? 0;
    private bool CategoryPage => storeGroup <= 2;
    private int[] CategoryIds => storeGroup switch { 0 => StoreFront, 1 => StoreBuildings, _ => StoreDecor };
    private ManorListScroll? ActiveOfferList => InIslandStore && !CategoryPage && storeMessage == null ? islandOffers : null;

    private void OpenIslandStore(int group = 0, int focus = 0)
    {
        if (islandStoreArt == null)
        {
            islandStoreArt = new(content);
            storeCatalog = JsonSerializer.Deserialize(content.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
        }
        ledgerOpen = false;
        storeMessage = null;
        storeConfirmed = null;
        storeGroup = group;
        categoryFocus = storeChoice = 0;
        keyFocused = false;
        stock = storeCatalog.Offers.Where(o => group == 3 ? o.Featured : o.Group == group).ToArray();
        islandOffers.SetContentLength((stock.Length + 1) / 2 * 219);
        islandOffers.ScrollTo(0);
        if (focus != 0) FocusOffer(Array.FindIndex(stock, item => item.Id == focus));
    }

    private void FocusOffer(int index)
    {
        if (stock.Length == 0) return;
        storeChoice = Math.Clamp(index, 0, stock.Length - 1);
        int top = storeChoice / 2 * 219;
        islandOffers.Reveal(top, top + 219);
    }

    private void OpenIslandLedger()
    {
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

    private void EnterCategory(int group)
    {
        playUi(32);
        if (group == 17) { OpenIslandLedger(); return; }
        OpenIslandStore(group);
    }

    private static Vector2 CategoryPosition(int index, bool front) => front
        ? new(96 + index * 208, 376) : new(237 + index % 3 * 275, index < 3 ? 356 : 621);

    private string CategoryTitle(int group) => group == 6 ? storeCatalog.Strings["STORE_MENU_NAME_NEWISLAND_6"] : islandStoreArt!.Names[group];

    private static Rect OfferCard(int i) => new(558 + i % 2 * 215, StoreList.Y + 8 + i / 2 * 219, 207, 207);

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
            sheet = content.Picture("IslandStoreOffers");
            var r = storeCatalog.Frames[offer.Id.ToString()];
            src = new(r[0], r[1], r[2], r[3]);
        }
        float scale = Math.Min(1, Math.Min(box.Width / (float)src.Width, box.Height / (float)src.Height));
        int w = (int)MathF.Round(src.Width * scale), h = (int)MathF.Round(src.Height * scale);
        g.DrawImage(sheet, new Rect(box.X + (box.Width-w)/2, box.Y + (box.Height-h)/2, w, h), src);
    }

    private void DrawIslandStore(DrawingContext g, ManorHud hud)
    {
        var art = islandStoreArt!;
        ManorHud.ShadeViewport(g, new Color(239, 170, 66, 255));
        art.Draw(g, "storeBackBoard", 512, 495, 65);
        if (CategoryPage)
        {
            bool front = storeGroup == 0;
            for (int i=0; i<CategoryIds.Length; i++)
            {
                int id = CategoryIds[i];
                var pos = CategoryPosition(i, front); int x=(int)pos.X, y=(int)pos.Y;
                art.Draw(g, "storeInfoBoard", x,y, front ? .8f : 1);
                if (id == 17)
                {
                    art.Draw(g, "storeMenuType_bg4", x-8, y-12, .8f, 1);
                    art.Animation.Draw(g, 0, animation, x, y+60);
                }
                else if (id == 6)
                {
                    var r = storeCatalog.Frames["island6"];
                    g.DrawImage(content.Picture("IslandStoreOffers"), new Rect(x-r[2]/2,y-r[3]/2,r[2],r[3]), new(r[0],r[1],r[2],r[3]));
                }
                else
                {
                    art.Draw(g, "storeMenuType_"+id, x,y);
                    if (id==3) art.Animation.Draw(g,1,animation,x,y+60);
                }
                ShopLabel(g,hud,CategoryTitle(id),x,y+132,Color.White,IpadUi.UiFontSize+4);
                if (keyFocused && categoryFocus == i) art.Draw(g,"arrowdown",x,y-108);
            }
            if (front && storeCatalog.Offers.FirstOrDefault(o=>o.Featured) is {} featured)
            {
                art.Draw(g,"storeRecommendedObjectBoard",512,648);
                DrawOfferImage(g,featured,new(32,551,214,192));
                hud.Wrap(g,featured.Name+"　"+featured.Description,new(292,557,590,91),22,Color.Black);
                art.Draw(g,"buttonStoreBuyNow",512,703);
            }
        }
        else
        {
            art.Draw(g,"storeObjectInfoBoard",266,492);
            art.Draw(g,"storeObjectInfoBoard",768,492,.95f);
            if (stock.Length == 0) ShopLabel(g,hud,"暂无商品",266,457,Color.White);
            else
            {
                var offer = stock[storeChoice];
                ShopLabel(g,hud,offer.Name,266,290,Color.White);
                if (offer.VipOnly > 0) ShopLabel(g, hud, content.Format($"会员等级 {offer.VipOnly}"), 266, 324, Color.White, 19);
                art.Draw(g,"storeInfoBoard",157,453);
                DrawOfferImage(g,offer,new(54,350,207,207));
                hud.Wrap(g,offer.Description,new(285,353,200,200),20,Color.White);
                art.Draw(g,offer.Shells>0 ? "vipgold" : "gold",232,612);
                hud.Text(g,(offer.Shells>0 ? offer.Shells : offer.Coins).ToString(),259,599,22,Color.White);
                art.Draw(g,"buttonStoreBuyNow",266,683);
                islandOffers.Draw(g, DrawIslandOfferRows);
                art.Draw(g,"storeTableMask1",765,238,1.01f);art.Draw(g,"storeTableMask2",512,224,104);
                art.Draw(g,"storeTableMask3",765,744,1.01f);art.Draw(g,"storeTableMask4",768,763,46);
            }
        }
        g.DrawImage(content.Picture("IpadStoreBack"),0,0);
        string title="storeTitle_"+storeGroup;
        art.Draw(g,title,IpadUi.StoreTitle.X,768-IpadUi.StoreTitle.Y-art.Height(title)/2);
        art.Draw(g,"buttonmainmenu1",292,44);
        foreach (var (x, frame) in new[] { (701,"buttonStoreEdit"), (783,"buttonStoreVIP"), (865,"buttonStoreCamera") })
        {
            var box=art.Draw(g,"storeButtonBack",x,131);
            art.Draw(g,frame,x,131+box.Height/5);
        }
        art.Draw(g,"buttonStoreReturn",963,108);
        int xp=game.TotalExperience;
        hud.DrawUserBoard(g,portraits.DisplayNickname,0,game.Level,xp,game.State.Coins,game.State.Potatoes,game.AvailableStaff,game.State.Staff,true);
        portraits.Draw(g,portraits.SelectedId,ManorHud.BoardPortrait,animation);
        storeMessage?.Draw(g,hud,content);
    }

    private void DrawIslandOfferRows(DrawingContext g)
    {
        var art = islandStoreArt!;
        float offset = islandOffers.Offset;
        for (int i = (int)(offset / 219) * 2; i < stock.Length; i++)
        {
            var box = OfferCard(i);
            if (box.Y - offset >= StoreList.Y + StoreList.Height) break;
            int x = box.X + 103, y = box.Y + 103;
            art.Draw(g, "storeMenuBoard", x, y);
            DrawOfferImage(g, stock[i], new(x - 87, y - 87, 175, 175));
            if (i == storeChoice) art.Draw(g, "arrowdown", x, box.Y + 18);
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

    private void BuyOffer(IslandStoreOffer offer, bool confirmed = false)
    {
        string Text(string key) => storeCatalog.Strings[key].Replace("%d", offer.Level.ToString()).Replace("%@",offer.Name);
        var state=game.State;
        bool isLand = offer.Id is >=31001 and <=31004;
        bool isFragment = offer.Id is >=31005 and <=31012;
        if (isLand)
        {
            int step=offer.Id-31000;
            if (step>state.Expansion+1)
            {
                var parent=storeCatalog.Offers.Single(o=>o.Id==offer.Required);
                StorePrompt(storeCatalog.Strings["NO_REQUIRE_MESSAGE"].Replace("%@",parent.Name),()=>OpenIslandStore(10,parent.Id));
                return;
            }
            if (step<=state.Expansion) { StorePrompt(Text("ALREADY_PLACED_MESSAGE")); return; }
        }
        if (isFragment && state.Fragments.Contains(offer.Id))
        {
            StorePrompt("已经拥有这块地图碎片。");
            return;
        }
        if (offer.Id == ShellTreeId && game.GetShellTree(Now()) != null)
        {
            StorePrompt(Text("ALREADY_PLACED_MESSAGE"));
            return;
        }
        if (game.Level<offer.Level) {StorePrompt(Text("REQUIRES_LEVEL_CROP"));return;}
        if (game.ClubLevel < offer.VipOnly) { StorePrompt(content.Format($"需要会员等级 {offer.VipOnly}。")); return; }
        if (state.Coins<offer.Coins)
        {
            StorePrompt(Text("NO_GOLD_CONTENT"),()=>OpenIslandStore(4));return;
        }
        if (state.Potatoes<offer.Shells) { StorePrompt(Text("NO_VIPGOLD_MESSAGE")); return; }
        if (offer.Kind==28 && game.CardActive(offer,Now())) { StorePrompt(Text("ALREADY_BUY_SAME_TYPE_DESCRIPTION"));return; }
        if (offer.Shells>0 && !confirmed && (offer.Kind is 25 or 28 || isFragment))
        {
            StorePrompt(storeCatalog.Strings["USE_VIPGOLD_BUY"].Replace("%d",offer.Shells.ToString()).Replace("%@",offer.Name),
                ()=>BuyOffer(offer,true));
            return;
        }
        if (isLand) { game.Expand(); ClampCamera(); }
        else if (offer.Kind is 25 or 28)
        {
            if (!game.BuyStoreConsumable(offer, Now())) { StorePrompt(game.Status); return; }
        }
        else if (isFragment)
        {
            if (!game.BuyFragment(offer.Id)) { StorePrompt(game.Status); return; }
        }
        else if (offer.Id is >=30101 and <=30105) { game.ToggleBlueprint(game.Blueprint(offer.Id)); if (game.PendingBuild==null) { StorePrompt(game.Status);return; } }
        else
        {
            game.ChooseDecor(game.Decor(offer.Id));
            if(game.PendingDecor==null && !game.Planting){StorePrompt(game.Status);return;}
        }
        playUi(32);
        storeGroup=-1;
    }

    private void AddStoreControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(storeMessage, EndStorePrompt, add)) return;
        Add(new(228, 0, 123, 90), "岛屿菜单", OpenIslandLedger);
        Add(new(665, 80, 72, 110), "布置岛屿", BeginIslandEdit);
        Add(new(747, 80, 74, 110), "兑换", () => OpenIslandStore(4));
        Add(new(828, 80, 75, 110), "拍照", () => RequestStoreCamera?.Invoke());
        Add(new(911, 38, 113, 153), "返回", StoreBack);
        if (CategoryPage)
        {
            for (int i = 0; i < CategoryIds.Length; i++)
            {
                int group = CategoryIds[i];
                var center = CategoryPosition(i, storeGroup == 0);
                int half = storeGroup == 0 ? 96 : 118;
                Add(new((int)center.X - half, (int)center.Y - 118, 2 * half + 1, 237), CategoryTitle(group), () => EnterCategory(group));
            }
            if (storeGroup == 0 && storeCatalog.Offers.FirstOrDefault(o => o.Featured) is {} featured)
                Add(new(401, 661, 222, 83), "购买推荐商品", () => OpenIslandStore(3, featured.Id));
        }
        else if (stock.Length > 0)
            Add(new(178, 652, 175, 63), "购买", () => BuyOffer(stock[storeChoice]));

        void Add(Rect bounds, string label, Action action) => add(bounds, label, () => { keyFocused = false; action(); });
    }

    private void TapIslandStore(Vector2 p)
    {
        if (storeMessage != null || CategoryPage) return;
        keyFocused = false;
        if(ManorHud.Inside(StoreList,p))
        {
            p.Y += islandOffers.Offset;
            for(int i=0;i<stock.Length;i++) if (ManorHud.Inside(OfferCard(i),p)) { storeChoice=i;playUi(32);break; }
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
        else if(stock.Length>0)
        {
            int delta=k switch {KeyCode.Left=>-1,KeyCode.Right=>1,KeyCode.Up=>-2,KeyCode.Down=>2,KeyCode.Next=>4,KeyCode.Prior=>-4,_=>0};
            if(delta!=0) FocusOffer(storeChoice+delta);
            if(enter) BuyOffer(stock[storeChoice]);
        }
        return true;
    }
}
