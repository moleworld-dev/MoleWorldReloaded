using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2=System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private void PositionIslandDraft(GoldenIslandView view, IslandTile destination)
    {
        var start = view.IslandEditSite ?? throw new InvalidDataException("Expected a placement preview.");
        if (start != destination)
        {
            var from = view.IslandTileScreen(start);
            var to = view.IslandTileScreen(destination);
            InputPoint Pixel(Vector2 p) => new(Viewport.Transform.LogicalToPixels(p.X, p.Y));
            foreach (var point in new[] { from, (from + to) / 2, to })
                Input.Dispatch(InputEvent.Mouse(new(Pixel(point), InputButtonState.Pressed, InputButtonState.Released, 0)));
            Input.Dispatch(InputEvent.Mouse(new(Pixel(to), InputButtonState.Released, InputButtonState.Released, 0)));
        }
        Require(view.InIslandEdit && view.IslandEditSite == destination,
            $"Drag the preview from {start} to {destination}, got {view.IslandEditSite}.");
    }

    private void ConfirmIslandDraft(GoldenIslandView view, IslandTile destination)
    {
        PositionIslandDraft(view, destination);
        var button = view.IslandEditTool(0);
        Tap(new(button.X + button.Width / 2, button.Y + button.Height / 2));
    }

    private IEnumerable<bool> VerifyIslandEditing(bool reload,Action travel)
    {
        const int id=32002, pavingId=14984, ornamentId=14218;
        using var data=new ManorContent(Resources);
        var map=JsonSerializer.Deserialize(data.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        long Now()=>CurrentTime.ToUnixTimeSeconds();
        IslandSave Read() => ReadAccountIsland();
        GoldenIslandGame Snapshot()=>ReadIslandModel(map,Now);
        var initial=new IslandTile(82,22);
        var second=new IslandTile(91,16);
        var warehouse=new IslandTile(74,21);
        var layeredSite=new IslandTile(93,16);
        if(!reload)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1,IslandStoryLevelXp(24)-Game.Experience),"Eligible island profile.");
            var seed=new GoldenIslandGame(map,null,Game.Experience,Now);
            seed.State.HasCollected=true;
            seed.State.Potatoes=Math.Max(seed.State.Potatoes,10);
            seed.State.Story=new(){LastQuestChapter=2,ReadLevelChapter=true};
            seed.State.Decor.Add(new(32021,warehouse));
            seed.State.Decor.Add(new(id,initial));seed.State.Decor.Add(new(id,second));
            seed.State.Shops.Single().SaleReady=Now()+300;
            InstallIslandFixture(seed.State);
        }
        travel();yield return true;
        var v=ActiveIslandView!;
        void Begin()
        {
            Tap(new(945,718));Require(v.InIslandStore,"Island shop opened from the map.");
            Tap(new(701,131));Require(v.InIslandEdit && !v.InIslandStore,"Retail shop hammer opens island edit.");
        }
        void Tool(int i)
        {
            var box=v.IslandEditTool(i);Tap(new(box.X+box.Width/2,box.Y+box.Height/2));
        }
        void MapMode(){Tap(new(946,718));Require(v.InIslandStore,"Back sign returns to original shop.");Tap(new(964,100));}
        void Warehouse(bool sale)
        {
            Tap(v.IslandObjectScreen(32021,warehouse));Require(v.InIslandWarehouse,"Island warehouse opens its building card.");
            Tap(new(854,sale?657:579));Require(v.InIslandWarehouse,"Warehouse right-panel action.");
        }
        void Drag(Vector2 a,Vector2 b)
        {
            InputPoint Pixel(Vector2 p)=>new(Viewport.Transform.LogicalToPixels(p.X, p.Y));
            foreach(var point in new[]{a,(a+b)/2,b})
                Input.Dispatch(InputEvent.Mouse(new(Pixel(point),InputButtonState.Pressed,InputButtonState.Released,0)));
            Input.Dispatch(InputEvent.Mouse(new(Pixel(b),InputButtonState.Released,InputButtonState.Released,0)));
        }
        IslandTile Destination(IslandEditTarget target,bool flip,GoldenIslandGame snapshot,int dx=4)
        {
            return map.Walkable.Select(IslandTile.Read).Where(s=>s!=target.Site &&
                Vector2.Distance(target.Site.Center,s.Center)>132 && InMapView(v.IslandTileScreen(s)) &&
                !snapshot.State.Decor.Any(d=>Vector2.Distance(d.Site.Center,s.Center)<85))
                .OrderBy(s=>Vector2.DistanceSquared(target.Site.Center+new Vector2(dx*30,70),s.Center))
                .First(s=>snapshot.CanMoveEdit(target,s,flip));
        }
        var before=Read();
        if(!reload)
        {
            Begin();yield return true;
            var editor=Capture("island-edit-signs");MatchScreenArt(editor,"EditOn",15,664,8);MatchScreenArt(editor,"EditBack",877,664,8);
            Tap(v.IslandObjectScreen(id,initial));Require(v.IslandEditSite==initial,"Select existing asymmetric decor.");
            var target=new IslandEditTarget(id,initial);var dest=Destination(target,true,Snapshot());
            Tool(1);yield return true;
            var controls=Capture("island-edit-tools");var left=v.IslandEditTool(0);MatchScreenArt(controls,"EditConfirm",left.X,left.Y,8);
            var bulk=v.IslandEditTool(4);MatchScreenArt(controls,"IslandStoreAll",bulk.X,bulk.Y,8);
            var a=v.IslandTileScreen(initial);
            Drag(a,a+warehouse.Center-initial.Center);Tool(0);
            Require(v.IslandEditSite==warehouse && Read().Decor.Contains(new(id,initial)),"Overlapping warehouse cannot commit or overwrite decor.");
            Key(KeyCode.Escape);Require(v.IslandEditSite==null && Read().Decor.Contains(new(id,initial)),"Cancel retained original orientation and tile.");
            Tap(v.IslandObjectScreen(id,initial));Tool(1);
            Drag(a,a+dest.Center-initial.Center);Require(v.IslandEditSite==dest,"Drag preserves the grab offset and chooses the target tile.");
            Tool(0);yield return true;
            var moved=Read();Capture("island-edit-moved");
            Require(moved.Decor.Contains(new(id,dest,true)) && moved.Decor.Count==before.Decor.Count &&
                moved.Coins==before.Coins && moved.Potatoes==before.Potatoes && moved.Experience==before.Experience && moved.Popularity==before.Popularity,
                "Moving and flipping kept each piece and all balances.");
            var shop=moved.Shops.Single();var shopPoint=v.IslandObjectScreen(shop.Id,shop.Site);
            Tap(shopPoint);Require(v.IslandEditSite==shop.Site,"Select trading shop.");
            var next=Destination(new(shop.Id,shop.Site),true,Snapshot(),-5);
            Tool(1);Drag(shopPoint,shopPoint+next.Center-shop.Site.Center);
            Tool(0);yield return true;
            var changed=Read().Shops.Single();Capture("island-edit-trading-shop");
            Require(changed.Site==next && changed.Flipped && changed.SaleReady==shop.SaleReady && changed.Product==shop.Product,"Trading shop moved and mirrored with the same goods/deadline.");
            Tap(v.IslandObjectScreen(id,dest));Tool(4);yield return true;Capture("island-edit-bulk-confirm");
            Tap(new(599,466));Require(Read().IslandGoods.GetValueOrDefault(id)==0,"Cancelled batch store is atomic.");
            Tool(4);Tap(new(444,466));yield return true;
            Require(Read().Decor.All(d=>d.Id!=id) && Read().IslandGoods.GetValueOrDefault(id)==2,"Bulk stores exactly the two matching fences.");
            MapMode();Warehouse(false);yield return true;
            var w=Capture("island-edit-stock");MatchScreenArt(w,"EditStock",841-data.Picture("EditStock").Width/2,41-data.Picture("EditStock").Height/2,8);
            Tap(new(839,187));Key(KeyCode.Escape);Require(v.InIslandWarehouse && Read().IslandGoods[id]==2,"Abandoned first withdrawal leaves both pieces.");
            Key(KeyCode.Escape);
            Console.WriteLine("D3D11 Island edit: retail hammer, tool art, invalid drag/cancel, mirrored decor and working shop, bulk storage and cancelled withdrawal passed.");

            IEnumerable<bool> BuyAtShelf(int product, Vector2 shelf)
            {
                var starting=Read();
                var offer=Snapshot().Decor(product);
                Tap(new(945,718));Tap(new(304,376));Tap(shelf);
                for(int i=0;i<20 && v.SelectedStoreId!=product;i++)Key(KeyCode.Right);
                Require(v.InIslandStore && v.SelectedStoreId==product,$"Select shelf product {product}.");
                if (product==pavingId)
                {
                    yield return true;
                    MatchScreenArt(Capture("island-store-restored-paving"),offer.Art,
                        54+(207-offer.PixelsWide)/2,350+(207-offer.PixelsHigh)/2,8);
                }
                Tap(new(266,683));
                var chosen=Read();
                Require(!v.InIslandStore && chosen.Coins==starting.Coins && chosen.Potatoes==starting.Potatoes,
                    "Selecting a product never charges before placing it.");
                var point=v.IslandTileScreen(layeredSite);
                Require(InMapView(point),"The shared placement tile is within the map.");
                ConfirmIslandDraft(v, layeredSite);
                var placed=new PlacedDecor(product,layeredSite);
                var finished=Read();
                Require(finished.Decor.Contains(placed) && finished.Coins==starting.Coins-offer.Coins &&
                    finished.Potatoes==starting.Potatoes-offer.Shells,
                    $"Shelf product {product} was placed on the selected tile and charged once.");
                Require(v.InIslandEdit && v.IslandEditSite != layeredSite, "Prepare another affordable item at a neighboring tile.");
                yield return true;
                Capture($"island-continue-{product}");
                if (product == ornamentId)
                {
                    var next = v.IslandEditSite!.Value;
                    Require(next == new IslandTile(layeredSite.X + 1, layeredSite.Y - 1),
                        "The first available edge is chosen before the other seven positions.");
                    Tap(v.IslandTileScreen(next));
                    finished = Read();
                    Require(v.InIslandEdit && finished.Decor.Contains(new(product, next)) &&
                        finished.Coins == starting.Coins - 2 * offer.Coins, "A tap on the next footprint buys exactly one more.");
                }
                Key(KeyCode.Escape);
                Require(v.ShowingMap && Read().Coins == finished.Coins && Read().Decor.SequenceEqual(finished.Decor),
                    "Cancel the next preview without another payment or placement.");
            }
            foreach (var frame in BuyAtShelf(pavingId,new(237,356))) yield return frame;
            foreach (var frame in BuyAtShelf(ornamentId,new(787,356))) yield return frame;
            // Restore the arrival camera for the existing warehouse checks in the next process.
            var arrival=IslandTile.Read(map.Spawn);
            Tap(v.IslandTileScreen(arrival));
            for(int i=0;i<60 && Read().Position!=arrival;i++)base.OnUpdate(TimeSpan.FromSeconds(.25));
            Require(Read().Position==arrival,"Return to the arrival tile before restarting.");
            yield return true;
            Console.WriteLine("D3D11 Island shop: bought paving and a separate ornament on the same selected tile.");
        }
        else
        {
            Require(before.Decor.Contains(new(pavingId,layeredSite)) && before.Decor.Contains(new(ornamentId,layeredSite)),
                "A fresh process retains both purchased layers on the same tile.");
            Require(before.IslandGoods.GetValueOrDefault(id)==2 && before.Shops.Single().Flipped && before.Shops.Single().SaleReady>Now(),"Reload persisted both stock and running shop.");
            Warehouse(false);yield return true;Tap(new(840,190));Require(v.IslandEditSite.HasValue,"Choose one from the original goods list.");
            var snap=Snapshot();
            var dest=map.Walkable.Select(IslandTile.Read).Where(s=>InMapView(v.IslandTileScreen(s)) &&
                Vector2.Distance(s.Center,v.IslandEditSite!.Value.Center)>160).OrderBy(s=>Vector2.DistanceSquared(s.Center,initial.Center))
                .First(s=>snap.CanPlaceWarehouse(id,s,true));
            Tool(1);PositionIslandDraft(v,dest);
            Tool(0);yield return true;
            var placed=Read();
            Require(placed.Decor.Count(d=>d.Id==id)==1 && placed.Decor.Contains(new(id,dest,true)) && placed.IslandGoods[id]==1 &&
                placed.Coins==before.Coins && placed.Experience==before.Experience && placed.Popularity==before.Popularity,"Exactly one stock item returned to ground free of payouts.");
            Require(v.InIslandEdit && v.IslandEditSite != null, "The second stored item is ready without reopening stock.");
            Key(KeyCode.Escape);
            Require(v.InIslandWarehouse && Read().IslandGoods[id] == 1, "Canceling returns the unpaid preview to stock.");
            Key(KeyCode.Escape);
            Warehouse(true);yield return true;Capture("island-edit-reclaim");
            Tap(new(389,480));Tap(new(535,478));yield return true;
            var sold=Read();
            Require(!sold.IslandGoods.ContainsKey(id) && sold.Decor.Count(d=>d.Id==id)==1 && sold.Coins==before.Coins+600 &&
                sold.Potatoes==before.Potatoes && sold.Experience==before.Experience,"Reclaim final fence for 30 percent of the 2000-coin price.");
            Begin();var last=sold.Shops.Single();Tap(v.IslandObjectScreen(last.Id,last.Site));Tool(2);
            Tap(new(599,466));Require(Read().Shops.Count==1,"Cancel demolition preserves the active sale.");
            if(!v.IslandEditSite.HasValue)Tap(v.IslandObjectScreen(last.Id,last.Site));
            Tool(2);Tap(new(444,466));Require(Read().Shops.Count==0 && Read().Coins==sold.Coins,"Explicit shop demolition gives no refund.");
            MapMode();OpenIslandLedgerFromStore();Tap(new(512,197));yield return true;Capture("island-edit-last-shop");
            Tap(new(164,346));Require(v.InIslandStore,"From an empty island operations list, open construction.");
            Console.WriteLine("D3D11 Island edit reload: trading shop persisted, one warehouse item replaced, one sold for 600 island coins.");
        }
    }
}
