using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    internal void CancelShopSale(IslandShop shop,long now)
    {
        AdvanceTimers(now);
        if (visitorEstate != null || !State.Shops.Contains(shop) || shop.SaleReady<=now || shop.SaleFinished) return;
        shop.SaleReady=0;
        if (shop.Starter) State.MelonReady=0;
        Status="已撤下商品，岛民已回到公寓。";
    }

    internal bool FinishShopUpgrade(IslandShop shop,long now)
    {
        AdvanceTimers(now);
        int price = shop.SpeedCost(now);
        if (visitorEstate != null || !State.Shops.Contains(shop) || shop.UpgradeReady<=now ||
            price <= 0 || State.Potatoes<price) return false;
        ChangeBalance(shells: -price);
        shop.UpgradeReady=now;
        AdvanceTimers(now);
        return true;
    }
}

internal sealed partial class GoldenIslandView
{
    private IslandShop? openShop;
    private IslandProduct[] shopGoods = [];
    private bool shopProducts;
    private int shopFocus;
    private readonly ManorListScroll islandGoods = new(new(697, ShopRowsTop, 327, ManorApp.Height - ShopRowsTop));
    private bool shopKeyboard;
    private ResidentMessageBox? shopPrompt;
    private Action? shopConfirm;
    private readonly Dictionary<string,Rect> shopFrames=[];
    private readonly Dictionary<string,string> shopText=[];
    private const int ShopLeft=683, ShopRowsTop=100, ShopRowHeight=179;
    private ManorListScroll? ActiveGoodsList => openShop != null && shopProducts && shopPrompt == null ? islandGoods : null;
    private static readonly Color ShopBrown=new(102,0,0), ShopCream=new(255,255,204);
    internal bool InNativeShop => openShop!=null;
    internal Vector2 ShopScreenPoint(IslandTile site)
    {
        var obj=game.Buildings.First(o => o.X==site.X && o.Y==site.Y);
        return new Vector2(obj.Left+obj.Width*.5f,obj.Top+obj.Height*.6f)-camera;
    }
    internal Vector2 IslandTileScreen(IslandTile site) => site.Center-camera;
    internal bool InShopProducts => openShop!=null && shopProducts;

    internal Rect ShopFlagAt(IslandShop shop)
    {
        var obj=game.Buildings.First(o=>o.X==shop.Site.X && o.Y==shop.Site.Y);
        var image=content.Picture("ProductionFlag");
        float dx=shop.Id switch {30103=>-.2f,30102 or 30105=>-.1f,30104=>.1f,_=>0};
        double bounce=1-Math.Abs(animation%2.4/1.2-1);
        int x=(int)Math.Round(obj.Left+obj.Width*(.5f+(shop.Flipped?-dx:dx))-camera.X);
        int y=(int)Math.Round(obj.Top+obj.Height*.2f-camera.Y-35*bounce);
        return new(x-image.Width/2,y-image.Height,image.Width,image.Height);
    }

    private void DrawShopFlags(DrawingContext g,long now)
    {
        foreach(var shop in game.State.Shops)
        {
            if (!shop.CanCollect(now)) continue;
            LoadShopArt();
            var flag=ShopFlagAt(shop);
            g.DrawImage(content.Picture("ProductionFlag"),flag.X,flag.Y);
            var icon=shopFrames[shop.Product.ToString()];
            float scale=Math.Min((float)flag.Width/icon.Width,.5f*flag.Height/icon.Height);
            int w=(int)Math.Round(icon.Width*scale),h=(int)Math.Round(icon.Height*scale);
            g.DrawImage(content.Picture("GoldenShopAtlas"),new Rect(flag.X+(flag.Width-w)/2,flag.Y+flag.Height/10,w,h),icon);
        }
    }

    private void LoadShopArt()
    {
        if(shopFrames.Count!=0) return;
        using var source=JsonDocument.Parse(content.Data("GoldenShopArt"));
        foreach(var frame in source.RootElement.GetProperty("frames").EnumerateObject())
        {
            var a=frame.Value;
            shopFrames.Add(frame.Name,new(a[0].GetInt32(),a[1].GetInt32(),a[2].GetInt32(),a[3].GetInt32()));
        }
        foreach(var entry in source.RootElement.GetProperty("strings").EnumerateObject())
            shopText.Add(entry.Name,entry.Value.GetString()!);
    }

    private void OpenMapShop(IslandShop shop)
    {
        long now=Now();
        game.AdvanceTimers(now);
        playUi(shop.ConstructionReady == 0 ? 30101 : 32);
        if (shop.ConstructionReady > 0)
        {
            OpenIslandConstruction(new(shop.Id, shop.Site), now);
            return;
        }
        if (shop.CanCollect(now)) { CollectSale(shop, now); return; }
        LoadShopArt();
        openShop=shop;
        shopGoods=game.Map.Economy.Products.Where(p=>p.Shop==shop.Id).OrderBy(p=>p.Level).ToArray();
        shopProducts=shopKeyboard=false;
        shopFocus=0;
        islandGoods.SetContentLength(shopGoods.Length * ShopRowHeight);
        islandGoods.ScrollTo(0);
        shopPrompt = null;
        shopConfirm = null;
    }

    private void BackShop()
    {
        if(shopPrompt != null) AnswerShop(false);
        else DismissShop();
    }

    private void DismissShop()
    {
        openShop = null;
        shopProducts = false;
        shopPrompt = null;
        shopConfirm = null;
    }

    private void CollectSale(IslandShop shop, long now)
    {
        playUi(32);
        if (game.Trade(shop, now) is { } reward) PlayIslandOutput(shop.Site.Center, reward);
    }

    private void ShopSprite(DrawingContext g,string frame,int x,int y,int? maxSize=null)
    {
        Rect src=shopFrames[frame];
        float scale=maxSize.HasValue ? Math.Min(1,(float)maxSize.Value/Math.Max(src.Width,src.Height)) : 1;
        int w=(int)Math.Round(src.Width*scale),h=(int)Math.Round(src.Height*scale);
        g.DrawImage(content.Picture("GoldenShopAtlas"),new Rect(x-w/2,y-h/2,w,h),src);
    }

    private void ShopPicture(DrawingContext g,string key,int x,int y)
    {
        var pic=content.Picture(key);
        g.DrawImage(pic,x-pic.Width/2,y-pic.Height/2);
    }

    private static void ShopLabel(DrawingContext g,ManorHud hud,string value,int x,int y,Color color,int size=22,bool center=true) =>
        hud.Text(g,value,x-(center?hud.TextWidth(value,size)/2:0),y-hud.LineHeight(size)/2,size,color);

    private string ShopDuration(int seconds)
    {
        int unit=seconds>=3600?3600:seconds>=60?60:1;
        int value=seconds/unit;
        string key=unit==3600?"HOUR":unit==60?"MINUTE":"SECOND";
        return shopText[value>1?key+"S":key].Replace(unit==1?"%d":"%.*f",value.ToString());
    }
    private void DrawIslandShop(DrawingContext g,ManorHud hud)
    {
        IslandShop shop=openShop!;
        var plan=game.Blueprint(shop.Id);
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"),ShopLeft,0);
        if(shopProducts)
        {
            islandGoods.Draw(g, graphics => DrawIslandGoods(graphics, hud, shop));
            g.DrawImage(content.Picture("FieldHeader"),697,0);
            ShopSprite(g,"title_goods",842,41);
        }
        else
        {
            ShopSprite(g,"frame1",854,251);ShopSprite(g,"tiile",854,88);
            long deadline=shop.JobReady;bool busy=deadline>0;
            bool selling=shop.SaleReady>0;
            var p=game.Product(shop);
            ShopLabel(g,hud,selling?p.Name:plan.Name,854,88,ShopCream);
            if(selling) ShopSprite(g,p.Id.ToString(),854,268);
            else
            {
                motion.DrawShop(g,shop,854-plan.PixelsWide/2,251-plan.PixelsHigh/2,Vector2.Zero,animation,Now());
            }
            ShopSprite(g,"lv"+Math.Clamp(shop.Level,1,4),749,166);
            g.DrawImage(content.Picture("FieldNote"),722,486);
            string hint=shopText[selling?"INFOLABEL_SALE_SHOP":busy?"INFOLABEL_UPGRAD_SHOP":"INFOLABEL_IDEL_SHOP"];
            hud.Wrap(g,hint,new(733,496,243,78),20,ShopCream);
            if(busy)
            {
                long left=Math.Max(0,deadline-Now());
                int duration=selling?p.Seconds:game.ShopUpgrade(shop)?.Seconds??1;
                var bar=content.Picture("FieldProgress");
                g.DrawImage(content.Picture("FieldBar"),727,412);
                int fill=(int)Math.Clamp((duration-left)*bar.Width/Math.Max(1,duration),0,bar.Width);
                if(fill>0)g.DrawImage(bar,new Rect(727,412,fill,bar.Height),new Rect(0,0,fill,bar.Height));
                ShopPicture(g,"FieldTimer",854,462);
                ShopLabel(g,hud,content.Format($"剩余{left/3600}小时{left/60%60}分{left%60}秒"),854,462,Color.White,19);
                ShopSprite(g,"buttonusemoney1",776,679);ShopSprite(g,"buttonshop1",938,679);
                ShopLabel(g,hud,shop.SpeedCost(Now()).ToString(),776,696,ShopBrown,19);
                if(selling)ShopSprite(g,"editdelete1",727,374);
            }
            else
            {
                if(game.ShopUpgrade(shop) is {} offer)
                {
                    ShopSprite(g,"upgrade",776,679);
                    ShopLabel(g,hud,offer.Coins.ToString(),803,679,ShopBrown,18);
                }
                ShopSprite(g,"enterhotel",938,679);
            }
        }
        g.DrawImage(content.Picture("FieldClose"),945,10);
        g.PopState();
        if (shopPrompt != null)
        {
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            shopPrompt.Draw(g, hud, content);
        }
    }

    private void AskShop(string text, Action? onConfirm = null, bool notice = false)
    {
        shopPrompt = notice || onConfirm == null ? ResidentMessageBox.Notice(text) : ResidentMessageBox.Confirm(text);
        shopConfirm = onConfirm;
    }

    private void AnswerShop(bool? answer)
    {
        if (answer is not bool accepted || shopPrompt == null) return;
        var action = shopConfirm;
        bool notice = shopPrompt.IsNotice;
        shopPrompt = null;
        shopConfirm = null;
        if (accepted || notice) action?.Invoke();
    }

    // NewSceneData.getLockType4ShopItem:shop: checks level, staff and balances in that order.
    private OrderLock GoodLock(IslandShop shop, IslandProduct product)
    {
        if (product.Level > shop.Level) return OrderLock.Level;
        if (game.AvailableStaff < 1) return OrderLock.Worker;
        if (game.State.Coins < product.Coins) return OrderLock.Beans;
        return game.State.Potatoes < product.Shells ? OrderLock.Shells : OrderLock.None;
    }

    private string GoodLockText(OrderLock reason, IslandProduct product, bool message) => reason switch
    {
        OrderLock.Level => shopText[message ? "REQUIRES_LEVEL_SHOP" : "REQUIRES_SHOP_LEVEL"]
            .Replace("%d", product.Level.ToString()),
        OrderLock.Worker => shopText[message ? "NO_IDLE_FARMER_MESSAGE" : "NO_IDLE_FARMER"],
        OrderLock.Beans => shopText[message ? "NO_GOLD_CONTENT" : "NO_GOLD_TITLE"],
        OrderLock.Shells => shopText[message ? "NO_VIPGOLD_MESSAGE" : "NO_VIPGOLD_TITLE"].Replace("%@", product.Name),
        _ => ""
    };

    private void ResolveShopLock(OrderLock reason)
    {
        BackShop();
        if (reason == OrderLock.Beans) OpenIslandStore(4);
        else if (reason == OrderLock.Worker) OpenApartment();
        else OpenIslandShellStore();
    }

    private void SelectShopGood(IslandProduct product, bool confirmed = false)
    {
        if (openShop is not { } shop || shop.JobReady != 0 || product.Shop != shop.Id) { DismissShop(); return; }
        var reason = GoodLock(shop, product);
        if (reason != OrderLock.None)
        {
            AskShop(GoodLockText(reason, product, true), () => ResolveShopLock(reason));
            return;
        }
        if (product.Shells > 0 && !confirmed)
        {
            AskShop(shopText["SALE_ITEM_USING_VIPGOLD"].Replace("%d", product.Shells.ToString()).Replace("%@", product.Name),
                () => SelectShopGood(product, confirmed: true));
            return;
        }
        game.SelectProduct(shop,product.Id);
        game.Trade(shop,Now());
        if (shop.SaleReady == 0) { AskShop(game.Status); return; }
        PlayIslandOutput(shop.Site.Center, default, product.Coins, product.Shells);
        playUi(36);
        playUi(60);
        BackShop();
    }

    private void AddShopControls(Action<Rect, string, Action> add)
    {
        var shop = openShop!;
        if (AddPromptControls(shopPrompt, AnswerShop, add)) return;
        add = AddSidePanelControls(add, ShopLeft, "返回", BackShop);
        add(new(945, 10, 69, 69), "关闭店铺", BackShop);
        if (shopProducts) return;
        if (shop.SaleReady > 0) add(new(697, 339, 64, 70), "取消售卖", () =>
        {
            playUi(37);
            long deadline = shop.SaleReady;
            AskShop(shopText["REMOVE_BUILDING_CONTENT"].Replace("%@",game.Product(shop).Name), () =>
            {
                if (shop.SaleReady == deadline) game.CancelShopSale(shop,Now());
                BackShop();
            });
        });
        add(new(872, 625, 134, 109), "商品与店铺", () => OpenShopProducts(shop));
        if (shop.JobReady > 0 || game.ShopUpgrade(shop) != null)
            add(new(710, 625, 134, 109), "升级或加速", () => UpgradeIslandShop(shop));
    }

    private void OpenShopProducts(IslandShop shop)
    {
        if(shop.JobReady>0) { ShowIslandShellStore(); return; }
        shopProducts=true;shopFocus=0;islandGoods.ScrollTo(0);playUi(37);
    }

    private void UpgradeIslandShop(IslandShop shop)
    {
        playUi(37);
        long deadline = shop.JobReady;
        if (deadline > 0)
        {
            if (deadline <= Now()) { BackShop(); return; }
            int price = shop.SpeedCost(Now());
            if (game.State.Potatoes < price)
            {
                AskShop(shopText["NO_VIPGOLD_CONTENT"], () => ResolveShopLock(OrderLock.Shells));
                return;
            }
            string message = shopText[shop.UpgradeReady > 0 ? "USE_VIPGOLD_UPGRADE_CONTENT" : "USE_VIPGOLD_CONTENT"]
                .Replace("%d",price.ToString()).Replace("%@",game.Product(shop).Name);
            AskShop(message, () =>
            {
                long now = Now();
                if (shop.JobReady != deadline || deadline <= now) { BackShop(); return; }
                int cost = shop.SpeedCost(now);
                if (game.State.Potatoes < cost) { UpgradeIslandShop(shop); return; }
                bool paid = shop.UpgradeReady > 0 ? game.FinishShopUpgrade(shop, now) : game.SpeedSale(shop, now);
                if (paid) PlayIslandOutput(shop.Site.Center, default, shells: cost);
                BackShop();
            });
            return;
        }
        var next=game.ShopUpgrade(shop);
        if(next==null)return;
        if (game.State.HouseLevel <= shop.Level) { AskShop(shopText["UPGRADE_SHOP_PROMPT"], BackShop, notice: true); return; }
        if (game.State.Coins < next.Coins) { AskShop(shopText["NO_GOLD_CONTENT"], () => ResolveShopLock(OrderLock.Beans)); return; }
        game.UpgradeShop(shop,Now());
        if (shop.UpgradeReady > 0) PlayIslandOutput(shop.Site.Center, default, next.Coins);
        DismissShop();
    }

    private void TapIslandShop(Vector2 point)
    {
        if (ActiveGoodsList is not {} list || !ManorHud.Inside(list.InputBounds, point)) return;
        int index = (int)(point.Y - ShopRowsTop + islandGoods.Offset) / ShopRowHeight;
        if (index >= 0 && index < shopGoods.Length) SelectShopGood(shopGoods[index]);
    }

    internal bool ShopKey(KeyCode key)
    {
        if(openShop==null)return false;
        if(key is KeyCode.Back or KeyCode.Escape) { BackShop();return true; }
        if(shopPrompt != null)
        {
            AnswerShop(shopPrompt.Key(key));
            return true;
        }
        if(shopProducts)
        {
            if(key is KeyCode.Up or KeyCode.Down)
            {
                shopKeyboard=true;shopFocus=Math.Clamp(shopFocus+(key==KeyCode.Down?1:-1),0,shopGoods.Length-1);
                islandGoods.Reveal(shopFocus * ShopRowHeight, (shopFocus + 1) * ShopRowHeight);
            }
            if(key is KeyCode.Return or KeyCode.Space)SelectShopGood(shopGoods[shopFocus]);
        }
        else if (key is KeyCode.Return or KeyCode.Space) OpenShopProducts(openShop);
        return true;
    }

    private void DrawIslandGoods(DrawingContext g, ManorHud hud, IslandShop shop)
    {
        float offset = islandGoods.Offset;
        for(int i=(int)(offset / ShopRowHeight);i<shopGoods.Length;i++)
        {
            int y=ShopRowsTop+i*ShopRowHeight;
            if(y-offset>=height) break;
            var p=shopGoods[i];int cy=y+89;
            ShopPicture(g,"FieldItem",801,cy); ShopPicture(g,"FieldStats",944,cy);
            ShopSprite(g,p.Id.ToString(),801,cy,117);
            ShopLabel(g,hud,p.Name,801,cy-55,ShopBrown,20);
            ShopPicture(g,p.Shells>0?"HudShell":"HudGold",918,cy-49);
            ShopLabel(g,hud,(p.Shells>0?p.Shells:p.Coins).ToString(),961,cy-49,ShopCream,19);
            ShopPicture(g,"HudGold",918,cy-18);ShopLabel(g,hud,p.Gold.ToString(),961,cy-18,ShopCream,18);
            ShopSprite(g,"star",918,cy+13);ShopLabel(g,hud,p.Popularity.ToString(),961,cy+13,ShopCream,18);
            ShopPicture(g,"HudExperience",918,cy+48);ShopLabel(g,hud,p.Xp.ToString(),961,cy+48,ShopCream,18);
            ShopLabel(g,hud,ShopDuration(p.Seconds),801,cy+56,ShopBrown,17);
            var reason = GoodLock(shop, p);
            if (reason != OrderLock.None)
            {
                ShopPicture(g,"FieldLocked",801,cy);
                hud.Wrap(g,GoodLockText(reason, p, false),new(739,cy-29,129,72),19,new Color(153,51,0));
            }
            if(shopKeyboard && i==shopFocus)
            {
                g.Color = new Color(255,230,117);g.DrawRect(709,y+1,300,ShopRowHeight-2);
            }
        }
    }
}
