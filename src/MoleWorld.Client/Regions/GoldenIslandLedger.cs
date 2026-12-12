using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private enum LedgerPage { Village, Build, Stores, Decor, Dispatch, Cargo }
    private sealed record LedgerCommand(Rect Box,string Label,Action Action,bool Selected=false);
    private bool ledgerOpen;
    private LedgerPage ledgerPage;
    private int shopIndex,decorPage;
    private Rect LedgerButton => new(controlsViewport.X + controlsViewport.Width - 144, controlsViewport.Y + controlsViewport.Height - 104, 129, 104);
    private IslandShop SelectedShop => game.State.Shops[Math.Clamp(shopIndex,0,game.State.Shops.Count-1)];
    private IslandDecor[] ListedDecor => game.Map.Economy.Decor
        .Where(d=>d.Store || game.Stock(d.Id)>0)
        .OrderByDescending(d=>game.CurrentQuest?.Targets.Contains(d.Id)==true)
        .ThenByDescending(d=>game.Stock(d.Id)>0).ThenBy(d=>d.Id).ToArray();

    private object LedgerControlState => (PointerSurface.Ledger, ledgerPage, shopIndex, decorPage, cargoPage, game.State.Expansion,
        game.State.ShipReady, game.State.Shops.Count, ledgerPage == LedgerPage.Decor ? ListedDecor.Length : 0,
        ledgerPage == LedgerPage.Cargo ? Cargo.Count() : 0);

    private void AddLedgerControls(Action<Rect, string, Action> add)
    {
        foreach (var command in LedgerButtons())
            add(command.Box, command.Label, () => LedgerButtons().Find(current => current.Box == command.Box)?.Action());
    }
    internal bool ClosePanel()
    {
        if (openShop != null) { BackShop(); return true; }
        if (dailyOpen) { dailyOpen=false; return true; }
        if (!ledgerOpen) return false;
        ledgerOpen=false;
        return true;
    }

    private List<LedgerCommand> LedgerButtons()
    {
        var buttons=new List<LedgerCommand>();
        void Add(int x,int y,int w,int h,string label,Action action,bool selected=false) =>
            buttons.Add(new(new(x,y,w,h),label,action,selected));
        Add(805,109,112,43,"返回岛上",()=>ledgerOpen=false);
        string[] tabs=["公寓与土地","建造商铺","店铺经营","岛上摆件","派遣工作"];
        for (int i=0;i<tabs.Length;i++)
        {
            var tab=(LedgerPage)i;
            Add(108+164*i,174,148,45,tabs[i],()=>ledgerPage=tab,ledgerPage==tab);
        }
        long now=Now();
        switch (ledgerPage)
        {
            case LedgerPage.Village:
                Add(107,299,190,45,"加入雇用队列",()=>game.Hire(now));
                int cost=game.HireSpeedCost(now);
                Add(309,299,190,45,cost==0 ? "加速雇用" : content.Format($"加速　{cost} 贝壳"),()=>game.SpeedHire(now));
                Add(512,299,181,45,"布兰的任务",OpenBranQuest);
                Add(705,299,190,45,content.Format($"换贝壳　{game.Map.Rules.HouseGold}摩尔豆"),game.ExchangeShell);
                Add(107,404,195,45,"升级布兰的家",()=>game.UpgradeHouse(now));
                Add(705,404,190,45,"每日委托",OpenIslandDaily);
                Add(107,503,195,45,"扩充土地",()=>OpenIslandStore(10,game.NextExpansion?.Id ?? 31004));
                if (game.State.ShipReady) Add(312,503,183,45,"历史船货仓库",()=>ledgerPage=LedgerPage.Cargo);
                Add(705,503,190,45,"前往咖啡馆",LocateIslandCafe);
                if (game.State.Expansion==4)
                    Add(512,503,181,45,"前往西岸码头",LocateShip);
                break;
            case LedgerPage.Build:
                for (int i=0;i<game.Map.Economy.Buildings.Length;i++)
                {
                    var plan=game.Map.Economy.Buildings[i];
                    Add(730,239+i*61,165,42,"选择位置",()=>
                    {
                        game.ToggleBlueprint(plan);
                        if (game.PendingBuild!=null) ledgerOpen=false;
                    });
                }
                break;
            case LedgerPage.Stores:
                int count=game.State.Shops.Count;
                if(count==0) { Add(108,324,184,47,"建造商铺",()=>OpenIslandStore(5));break; }
                Add(108,246,90,40,"上一家",()=>shopIndex=(shopIndex+count-1)%count);
                Add(755,246,140,40,"下一家",()=>shopIndex=(shopIndex+1)%count);
                var shop=SelectedShop;
                var products=game.Map.Economy.Products.Where(p=>p.Shop==shop.Id).OrderBy(p=>p.Level).ToArray();
                for (int i=0;i<products.Length;i++)
                {
                    var product=products[i];
                    Add(108+i*199,324,184,47,content.Format($"{product.Name}　{product.Level}级"),()=>game.SelectProduct(shop,product.Id),
                        shop.Product==product.Id);
                }
                Add(108,464,190,47,shop.SaleReady==0 ? "进货开卖" : "收取收益",()=>game.Trade(shop,now),true);
                Add(310,464,190,47,"加速销售",()=>game.SpeedSale(shop,now));
                Add(512,464,190,47,"升级店面",()=>game.UpgradeShop(shop,now));
                break;
            case LedgerPage.Decor:
                var listed=ListedDecor;
                int pages=(listed.Length+3)/4;
                Add(109,226,88,37,"上一页",()=>decorPage=(decorPage+pages-1)%pages);
                Add(748,226,146,37,"下一页",()=>decorPage=(decorPage+1)%pages);
                for (int i=0;i<4 && decorPage*4+i<listed.Length;i++)
                {
                    var item=listed[decorPage*4+i];
                    Add(737,275+i*68,156,43,"选择位置",()=>
                    {
                        game.ChooseDecor(item);
                        if (game.PendingDecor==null && !game.Planting) return;
                        ledgerOpen=false;
                        if (item.Kind==36 && game.NearestWaterSite(item) is {} site)
                        {
                            follow=false;
                            CenterOn(site.Center);
                        }
                    });
                }
                break;
            case LedgerPage.Dispatch:
                Add(108,297,184,47,"和布兰交谈",OpenBranQuest);
                break;
            case LedgerPage.Cargo:
                buttons.AddRange(VoyageButtons(now));
                break;
        }
        return buttons;
    }

    private void DrawLedger(DrawingContext g,ManorHud hud)
    {
        ManorHud.ShadeViewport(g, new Color(35, 30, 22, 135));
        ManorHud.Panel(g,new(82,90,860,577),ManorHud.Brown,ManorHud.Cream);
        hud.Text(g,"黄金岛岛务",108,105,29,ManorHud.Ink);
        hud.Text(g,content.Format($"{game.Level} 级　摩尔豆 {game.State.Coins}　贝壳 {game.State.Potatoes}"),323,116,19,ManorHud.Ink);
        long now=Now();
        string Time(long date) => date <= now ? "完成" : date-now>=3600 ? content.Format($"{(date-now+3599)/3600} 小时") : content.Format($"{(date-now+59)/60} 分钟");
        if (ledgerPage==LedgerPage.Village)
        {
            var s=game.State;
            string queue=s.Hiring==0 ? "队列空闲" : content.Format($"{s.Hiring}/5 正在雇用，下位 {Time(s.HireReady)}");
            hud.Text(g,content.Format($"摩尔公寓　岛民 {s.Staff}/{game.House.Workers}　空闲 {game.AvailableStaff}　{queue}"),108,247,18,ManorHud.Ink);
            string home=s.HouseUpgradeReady>0 ? content.Format($"升级剩余 {Time(s.HouseUpgradeReady)}") :
                game.NextHouse is {} h ? content.Format($"升至 {h.Level} 级需 {game.HousePopularityRequired} 总人气、{h.Coins} 摩尔豆") : "已到最高等级";
            hud.Text(g,content.Format($"布兰的家 {s.HouseLevel} 级　人气 {s.Popularity}　{home}"),108,357,17,ManorHud.Ink);
            string land=game.NextExpansion is {} e ? content.Format($"下一块需要 {e.Level} 级、{e.Coins} 摩尔豆") : "全部开放";
            hud.Text(g,content.Format($"黄金岛土地　已扩充 {s.Expansion}/4　{land}"),108,457,18,ManorHud.Ink);
            if (s.DispatchReady!=0) hud.Text(g,content.Format($"岛民派遣　{Time(s.DispatchReady)}"),529,405,17,ManorHud.Ink);
        }
        else if (ledgerPage==LedgerPage.Build)
        {
            for (int i=0;i<game.Map.Economy.Buildings.Length;i++)
            {
                var b=game.Map.Economy.Buildings[i];
                int y=235+i*61;
                g.DrawImage(content.Picture(b.Art),111,y,49,49);
                hud.Text(g,b.Name,176,y+8,20,ManorHud.Ink);
                hud.Text(g,content.Format($"{b.Level} 级　{b.Coins} 摩尔豆　{game.NewConstructionSeconds(b.Seconds)/60} 分钟　1 位岛民"),303,y+11,17,ManorHud.Ink);
            }
        }
        else if (ledgerPage==LedgerPage.Stores && game.State.Shops.Count==0)
            hud.Text(g,"岛上还没有商铺。",108,256,21,ManorHud.Ink);
        else if (ledgerPage==LedgerPage.Stores)
        {
            var shop=SelectedShop;
            var plan=game.Blueprint(shop.Id);
            var product=game.Product(shop);
            hud.Text(g,content.Format($"{shopIndex+1}/{game.State.Shops.Count}　{plan.Name}　{shop.Level} 级"),239,250,21,ManorHud.Ink);
            string price=product.Shells>0 ? content.Format($"{product.Shells} 贝壳") : content.Format($"{product.Coins} 摩尔豆");
            long collectAt = shop.SaleReady > 0 ? Math.Max(now, shop.SaleReady) : now + product.Seconds;
            var income = game.SaleYield(product, collectAt);
            hud.Text(g,content.Format($"{product.Name}进价 {price}　销售 {product.Seconds/60} 分钟"),108,392,18,ManorHud.Ink);
            hud.Text(g,content.Format($"预计收取 {income.Gold} 摩尔豆、{income.Xp} 经验、{income.Popularity} 人气"),108,420,18,ManorHud.Ink);
            string work=shop.ConstructionReady>0 ? "施工 "+Time(shop.ConstructionReady) :
                shop.UpgradeReady>0 ? "升级 "+Time(shop.UpgradeReady) : shop.SaleReady>0 ? "销售 "+Time(shop.SaleReady) : "等待开业";
            var upgrade=game.ShopUpgrade(shop);
            hud.Text(g,work+(upgrade==null ? "" : content.Format($"　下一级需要布兰的家 {shop.Level+1} 级、{upgrade.Coins} 摩尔豆。")),
                108,528,16,ManorHud.Ink);
        }
        else if (ledgerPage==LedgerPage.Decor)
        {
            var listed=ListedDecor;
            hud.Text(g,content.Format($"摆件目录　{decorPage+1}/{(listed.Length+3)/4}"),326,228,18,ManorHud.Ink);
            for (int i=0;i<4 && decorPage*4+i<listed.Length;i++)
            {
                var item=listed[decorPage*4+i];
                int y=269+i*68;
                Image picture=content.Picture(item.Art);
                float scale=51f/Math.Max(picture.Width,picture.Height);
                g.DrawImage(picture,114+(51-(int)(picture.Width*scale))/2,y,(int)(picture.Width*scale),(int)(picture.Height*scale));
                hud.Text(g,item.Name,183,y+8,18,ManorHud.Ink);
                string price=game.Stock(item.Id)>0 ? content.Format($"船货 ×{game.Stock(item.Id)}") :
                    item.Shells>0 ? content.Format($"{item.Shells} 贝壳") : content.Format($"{item.Coins} 摩尔豆");
                hud.Text(g,content.Format($"{item.Level} 级　{price}　{(item.Kind==36 ? "海上" : item.Kind==4 ? "地面" : "摆件")}"),423,y+8,17,ManorHud.Ink);
            }
        }
        else if (ledgerPage==LedgerPage.Dispatch)
        {
            string details=game.State.DispatchReady==0 ? content.Format($"空闲岛民 {game.AvailableStaff} 位") :
                content.Format($"已派遣 {game.State.DispatchStaff} 位岛民　剩余 {Time(game.State.DispatchReady)}");
            hud.Text(g,details,109,244,20,ManorHud.Ink);

        }
        else DrawVoyagePage(g,hud,now);
        foreach (var b in LedgerButtons()) hud.Button(g,b.Box,b.Label,b.Selected);
        hud.Text(g,game.Task,108,579,17,ManorHud.Ink);
        hud.Text(g,game.Status,108,616,16,ManorHud.Ink);
    }
}
