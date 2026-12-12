using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandShops(bool reload,Action travel)
    {
        var original=new IslandTile(88,22);
        IslandSave Read() => ReadAccountIsland();
        long Now()=>shopTestTime.ToUnixTimeSeconds();
        void Update(double dt)=>base.OnUpdate(TimeSpan.FromSeconds(dt));
        using var content=new ManorContent(Resources);
        var map=JsonSerializer.Deserialize(content.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        if(!reload)
        {
            int gate=IslandStoryLevelXp(18);
            Require(Game.BeginFishing() && Game.CompleteFishing(1,gate-Game.Experience),"Unlock the island flight");
            var seed=new GoldenIslandGame(map,null,Game.Experience,Now);
            seed.State.Coins=7000;seed.State.Staff=2;seed.State.HouseLevel=2;seed.State.Potatoes=10;
            InstallIslandFixture(seed.State);
        }
        travel();
        if(InIslandStory)FinishIslandStory(1);
        yield return true;
        var v=ActiveIslandView!;
        void Shop(IslandTile site)=>Tap(v.ShopScreenPoint(site));
        using var sheetJson=JsonDocument.Parse(content.Data("GoldenShopArt"));
        void Art(int[] screen,string frame,int x,int y)
        {
            var a=sheetJson.RootElement.GetProperty("frames").GetProperty(frame);
            int w=a[2].GetInt32(),h=a[3].GetInt32();
            MatchScreenArt(screen,"GoldenShopAtlas",x-w/2,y-h/2,9,new Rect(a[0].GetInt32(),a[1].GetInt32(),w,h));
        }
        if(reload)
        {
            var saved=Read();var order=saved.Shops.Single(s=>s.Site==original);
            Require(saved.Shops.Count==2 && saved.Shops.Any(s=>s.Site!=original && s.ConstructionReady==0) &&
                order.Level==2 && order.Product==30203 && order.SaleReady>0,"Cold process restores the second building and selected fruit shipment");
            shopTestTime=DateTimeOffset.FromUnixTimeSeconds(order.SaleReady-1);
            Shop(original);Require(v.InNativeShop,"Shop body opens its running sale");Tap(new(776,679));
            shopTestTime=shopTestTime.AddSeconds(1);Update(.1);Tap(new(447,466));
            var near=Read();Require(near.Potatoes==saved.Potatoes && near.Shops.Single(s=>s.Site==original).SaleReady==order.SaleReady,
                "Natural expiry during the open speed quote charges no shells");
            int coins=near.Coins,xp=near.Experience,popularity=near.Popularity;
            var fruit = map.Economy.Products.Single(p => p.Id == 30203);
            var reward = ReadIslandModel(map, Now).SaleYield(fruit, Now());
            yield return true;Capture("island-shop-ready-flag");
            var flag=v.ShopFlagAt(order);Tap(new(flag.X+flag.Width/2,flag.Y+flag.Height/2));yield return true;
            var paid=Read();Require(paid.Shops.Single(s=>s.Site==original).SaleReady==0 && paid.Coins==coins+reward.Gold &&
                paid.Experience>=xp+reward.Xp && paid.Popularity>=popularity+reward.Popularity,
                "Touch the finished map shop, credit the original fruit with the current membership rates, and clear its deadline");
            Capture("island-shop-collected");Shop(original);Require(v.InNativeShop && Read().Coins==paid.Coins,"Second touch reopens idle details without another payout");
            yield return true;Capture("island-shop-restored");yield break;
        }
        var before=Read();Capture("island-shop-entrance");Shop(original);Require(v.InNativeShop && Read().Coins==before.Coins,"Inspecting the closed melon stall spends nothing");
        Require(PlayingFarmSound(30101),"Finished fruit shop starts its original SOUND_070");
        yield return true;Art(Capture("island-shop-idle"),"enterhotel",938,679);
        Tap(new(938,679));Require(v.InShopProducts,"Open this shop's four original fruit rows");yield return true;
        Art(Capture("island-shop-products"),"title_goods",842,41);
        Tap(new(800,366));yield return true;Capture("island-shop-locked");Tap(new(512,466));
        Key(KeyCode.Return);
        var order1=Read().Shops.Single(s=>s.Site==original);
        Require(order1.Product==30204 && order1.SaleReady==Now()+300 && Read().Coins==before.Coins-50,"Buy one watermelon shipment for 50");
        Shop(original);yield return true;Art(Capture("island-shop-selling"),"editdelete1",727,374);
        Tap(new(727,374));yield return true;Capture("island-shop-cancel");Tap(new(447,466));
        Require(Read().Shops.Single(s=>s.Site==original).SaleReady==0 && Read().Coins==before.Coins-50,"Discarding the shipment releases the seller without a refund");
        // A second actual map building must retain a distinct construction timer and product.
        var probe=ReadIslandModel(map,Now);
        var plan=probe.Blueprint(30101);probe.ToggleBlueprint(plan);
        IslandTile? found=null;
        foreach(var tile in map.Walkable.Select(IslandTile.Read).OrderBy(t=>Vector2.DistanceSquared(t.Center,probe.Position)))
        {
            var p=v.IslandTileScreen(tile);
            if(p.X is <250 or >840 || p.Y is <200 or >570)continue;
            probe.ToPoint(tile.Center);while(probe.Walking)probe.Step(1);
            if(probe.PendingBuild==null) {found=tile;break;}
        }
        Require(found!=null,"Find an accessible second shop footprint on the original island");
        OpenIslandLedgerFromStore();Tap(new(325,195));Tap(new(810,258));Tap(v.IslandTileScreen(found!.Value));
        for(int n=0;n<140 && Read().Shops.Count==1;n++) Update(.25);
        var erected=Read().Shops.Single(s=>s.Site!=original);Require(erected.ConstructionReady>Now(),"Construction starts on the chosen footprint");
        shopTestTime=DateTimeOffset.FromUnixTimeSeconds(erected.ConstructionReady);Update(2);
        Require(Read().Shops.Single(s=>s.Site==erected.Site).ConstructionReady==0,"The new stall completes at its stored deadline");
        int upgradeBalance=Read().Coins;
        Shop(original);Tap(new(776,679));
        var upgrading=Read().Shops.Single(s=>s.Site==original);
        Require(upgrading.UpgradeReady==Now()+43200 && Read().Coins==upgradeBalance-100,"Grade one costs 100 and takes 43200 seconds");
        shopTestTime=DateTimeOffset.FromUnixTimeSeconds(upgrading.UpgradeReady);Update(2);
        Shop(original);Tap(new(938,679));Tap(new(800,371));
        var target=Read().Shops.Single(s=>s.Site==original);
        Require(target.Level==2 && target.Product==30203 && target.SaleReady==Now()+900,"Newly unlocked product starts its original 15-minute shipment");
        Shop(original);yield return true;Capture("island-shop-changed-product");
    }
}
