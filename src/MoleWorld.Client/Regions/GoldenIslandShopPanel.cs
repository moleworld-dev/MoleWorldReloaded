using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    internal void CancelShopSale(IslandShop shop,long now)
    {
        if (shop.SaleReady<=now) return;
        shop.SaleReady=0;
        if (shop.Starter) State.MelonReady=0;
        Status="已撤下商品，岛民已回到公寓。";
    }

    internal void FinishShopUpgrade(IslandShop shop,long now,int price)
    {
        if (shop.UpgradeReady<=now || State.Potatoes<price) return;
        ChangeBalance(shells: -price);
        shop.UpgradeReady=now;
        AdvanceTimers(now);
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
    private enum ShopPrompt { None, Notice, Premium, Speed, Remove }
    private ShopPrompt shopPrompt;
    private string shopMessage="";
    private IslandProduct? shopChoice;
    private long shopPromptDeadline;
    private readonly Dictionary<string,Rect> shopFrames=[];
    private readonly Dictionary<string,string> shopText=[];
    private const int ShopLeft=683, ShopRowsTop=100, ShopRowHeight=179;
    private ManorListScroll? ActiveGoodsList => openShop != null && shopProducts && shopPrompt == ShopPrompt.None ? islandGoods : null;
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
            if(shop.SaleReady<=0 || shop.SaleReady>now)continue;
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
        if(shop.SaleReady>0 && shop.SaleReady<=now) { playUi(32); game.Trade(shop,now); return; }
        LoadShopArt();
        openShop=shop;
        shopGoods=game.Map.Economy.Products.Where(p=>p.Shop==shop.Id).OrderBy(p=>p.Level).ToArray();
        shopProducts=shopKeyboard=false;
        shopFocus=0;
        islandGoods.SetContentLength(shopGoods.Length * ShopRowHeight);
        islandGoods.ScrollTo(0);
        shopPrompt=ShopPrompt.None;
    }

    private void BackShop()
    {
        if(shopPrompt!=ShopPrompt.None) shopPrompt=ShopPrompt.None;
        else { openShop=null; shopProducts=false; }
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

    private long ShopDeadline(IslandShop shop) => Math.Max(shop.SaleReady,Math.Max(shop.ConstructionReady,shop.UpgradeReady));
    private int ShopSpeedPrice(IslandShop shop) => (int)Math.Max(1,(ShopDeadline(shop)-Now()+3599)/3600);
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
            long deadline=ShopDeadline(shop);bool busy=deadline>0;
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
                int constructionSeconds = shop.ConstructionDuration > 0 ? shop.ConstructionDuration : plan.Seconds;
                int duration=selling?p.Seconds:shop.ConstructionReady>0?constructionSeconds:game.ShopUpgrade(shop)?.Seconds??1;
                var bar=content.Picture("FieldProgress");
                g.DrawImage(content.Picture("FieldBar"),727,412);
                int fill=(int)Math.Clamp((duration-left)*bar.Width/Math.Max(1,duration),0,bar.Width);
                if(fill>0)g.DrawImage(bar,new Rect(727,412,fill,bar.Height),new Rect(0,0,fill,bar.Height));
                ShopPicture(g,"FieldTimer",854,462);
                ShopLabel(g,hud,content.Format($"剩余{left/3600}小时{left/60%60}分{left%60}秒"),854,462,Color.White,19);
                if(shop.ConstructionReady==0)
                {
                    ShopSprite(g,"buttonusemoney1",776,679);ShopSprite(g,"buttonshop1",938,679);
                    ShopLabel(g,hud,ShopSpeedPrice(shop).ToString(),776,696,ShopBrown,19);
                    if(selling)ShopSprite(g,"editdelete1",727,374);
                }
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
        if(shopPrompt==ShopPrompt.None)return;
        ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
        g.DrawImage(content.Picture("TravelMessage"),309,240);
        hud.Wrap(g,shopMessage,new(375,292,279,106),20,ShopCream);
        if(shopPrompt==ShopPrompt.Notice) ShopPicture(g,"TravelConfirm",512,466);
        else { ShopPicture(g,"TravelConfirm",447,466);ShopPicture(g,"TravelCancel",612,466); }
    }

    private void NoticeShop(string value)
    {
        shopPrompt=ShopPrompt.Notice;shopMessage=value;
    }

    private void SelectShopGood(int index)
    {
        var shop=openShop!;var p=shopGoods[index];
        if(p.Level>shop.Level) { NoticeShop(shopText["REQUIRES_SHOP_LEVEL"].Replace("%d",p.Level.ToString()));return; }
        if(game.AvailableStaff<1) { NoticeShop(shopText["NO_IDLE_FARMER"]);return; }
        if(game.State.Coins<p.Coins) { NoticeShop(shopText["NO_GOLD_TITLE"]);return; }
        if(game.State.Potatoes<p.Shells) { NoticeShop(shopText["NO_VIPGOLD_TITLE"]);return; }
        shopChoice=p;
        if(p.Shells==0) { BuyShopGood();return; }
        shopPrompt=ShopPrompt.Premium;
        shopMessage=shopText["SALE_ITEM_USING_VIPGOLD"].Replace("%d",p.Shells.ToString()).Replace("%@",p.Name);
    }

    private void BuyShopGood()
    {
        var shop=openShop!;
        if(ShopDeadline(shop)!=0 || shopChoice==null) { openShop=null;return; }
        game.SelectProduct(shop,shopChoice.Id);
        game.Trade(shop,Now());
        if(shop.SaleReady>0) { openShop=null;shopProducts=false; }
        else NoticeShop(game.Status);
    }

    private void AcceptShop()
    {
        var shop=openShop!;var action=shopPrompt;shopPrompt=ShopPrompt.None;
        switch(action)
        {
            case ShopPrompt.Premium: BuyShopGood();return;
            case ShopPrompt.Speed:
                if(ShopDeadline(shop)!=shopPromptDeadline || shopPromptDeadline<=Now()) { openShop=null;return; }
                if(game.State.Potatoes<ShopSpeedPrice(shop)){NoticeShop(shopText["NO_VIPGOLD_TITLE"]);return;}
                if(shop.UpgradeReady>0)game.FinishShopUpgrade(shop,Now(),ShopSpeedPrice(shop));
                else game.SpeedSale(shop,Now());
                break;
            case ShopPrompt.Remove: if(shop.SaleReady==shopPromptDeadline)game.CancelShopSale(shop,Now());break;
            default:return;
        }
        openShop=null;
    }

    private void AddShopControls(Action<Rect, string, Action> add)
    {
        var shop = openShop!;
        if (shopPrompt == ShopPrompt.Notice)
        {
            add(new(450, 433, 124, 67), "确定", AcceptShop);
            return;
        }
        if (shopPrompt != ShopPrompt.None)
        {
            add(new(386, 433, 125, 67), "确定", AcceptShop);
            add(new(550, 433, 125, 67), "取消", () => shopPrompt = ShopPrompt.None);
            return;
        }
        add = AddSidePanelControls(add, ShopLeft, "返回", BackShop);
        add(new(945, 10, 69, 69), "关闭店铺", BackShop);
        if (shopProducts) return;
        if (shop.SaleReady > 0) add(new(697, 339, 64, 70), "取消售卖", () =>
        {
            shopPromptDeadline=shop.SaleReady;
            shopPrompt=ShopPrompt.Remove;
            shopMessage=shopText["REMOVE_BUILDING_CONTENT"].Replace("%@",game.Product(shop).Name);
        });
        if (shop.ConstructionReady > 0) return;
        add(new(872, 625, 134, 109), "商品与店铺", () => OpenShopProducts(shop));
        add(new(710, 625, 134, 109), "升级或加速", () => UpgradeIslandShop(shop));
    }

    private void OpenShopProducts(IslandShop shop)
    {
        if (shop.ConstructionReady > 0) return;
        if(ShopDeadline(shop)>0) { openShop=null;ledgerOpen=true;ledgerPage=LedgerPage.Village;return; }
        shopProducts=true;shopFocus=0;islandGoods.ScrollTo(0);playUi(37);
    }

    private void UpgradeIslandShop(IslandShop shop)
    {
        if(ShopDeadline(shop)>0)
        {
            shopPromptDeadline=ShopDeadline(shop);
            shopPrompt=ShopPrompt.Speed;
            shopMessage=shopText[shop.UpgradeReady>0?"USE_VIPGOLD_UPGRADE_CONTENT":"USE_VIPGOLD_CONTENT"]
                .Replace("%d",ShopSpeedPrice(shop).ToString()).Replace("%@",game.Product(shop).Name);
            return;
        }
        var next=game.ShopUpgrade(shop);
        if(next==null)return;
        if(game.State.HouseLevel<=shop.Level) {NoticeShop(shopText["UPGRADE_SHOP_PROMPT"]);return;}
        if(game.State.Coins<next.Coins) {NoticeShop(shopText["NO_GOLD_TITLE"]);return;}
        game.UpgradeShop(shop,Now());openShop=null;
    }

    private void TapIslandShop(Vector2 point)
    {
        if (ActiveGoodsList is not {} list || !ManorHud.Inside(list.InputBounds, point)) return;
        int index = (int)(point.Y - ShopRowsTop + islandGoods.Offset) / ShopRowHeight;
        if (index >= 0 && index < shopGoods.Length) SelectShopGood(index);
    }

    internal bool ShopKey(KeyCode key)
    {
        if(openShop==null)return false;
        if(key is KeyCode.Back or KeyCode.Escape) { BackShop();return true; }
        if(shopPrompt!=ShopPrompt.None)
        {
            if(key is KeyCode.Return or KeyCode.Space)AcceptShop();
            return true;
        }
        if(shopProducts)
        {
            if(key is KeyCode.Up or KeyCode.Down)
            {
                shopKeyboard=true;shopFocus=Math.Clamp(shopFocus+(key==KeyCode.Down?1:-1),0,shopGoods.Length-1);
                islandGoods.Reveal(shopFocus * ShopRowHeight, (shopFocus + 1) * ShopRowHeight);
            }
            if(key is KeyCode.Return or KeyCode.Space)SelectShopGood(shopFocus);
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
            if (p.Level>shop.Level)
            {
                ShopPicture(g,"FieldLocked",801,cy);
                hud.Wrap(g,shopText["REQUIRES_SHOP_LEVEL"].Replace("%d",p.Level.ToString()),new(739,cy-29,129,72),19,new Color(153,51,0));
            }
            if(shopKeyboard && i==shopFocus)
            {
                g.SetColor(new Color(255,230,117));g.DrawRect(709,y+1,300,ShopRowHeight-3);
            }
        }
    }
}
