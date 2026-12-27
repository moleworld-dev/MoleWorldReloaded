using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private static readonly Tile StockStarterHouse = new(94,9), StockHousingDepot = new(84,12), StockGoodsDepot = new(86,15);

    private void CreateHouseStockFixture()
    {
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var farm = FarmGame.CreateEstate(scene.Map,CurrentTime,[
            new(StockStarterHouse,5001,0,6,7200),new(StockHousingDepot,16059,0,4,7200),new(StockGoodsDepot,14152,0,4,7200)]);
        Require(farm.BeginFishing() && farm.CompleteFishing(1,50) && farm.SelectConstruction(5001),"prepare level-two resident fixture");
        Tile extra = (from x in Enumerable.Range(70,20) from y in Enumerable.Range(13,8) let t=new Tile(x,y)
                      where farm.CanPreviewPlacement(null,t,5001,false,false)
                      orderby Math.Abs(x-80)+Math.Abs(y-17) select t).First();
        Require(farm.PlaceConstruction(extra,CurrentTime),"place second home");
        farm.Update(0, CurrentTime.AddMilliseconds(100));
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(farm.ResidenceWorkers[extra].EndsAt);
        farm.Update(0,CurrentTime);
        Require(farm.StoreStructure(extra,CurrentTime) && farm.HouseCount == 2 && farm.ResidentCount == 4 &&
            !farm.SelectConstruction(5001),"completed grade-one home in stock; both houses occupy the two permitted slots");
        Storage!.UserData.Write("manor/home.bin",farm.Save());
    }

    private IEnumerable<bool> VerifyHouseStock()
    {
        if (EditingSession == "house-stock") CreateHouseStockFixture();
        else testTime = testTime.AddSeconds(121);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(Game.HouseCount == 2 && Game.ResidentCount == 4 && Game.AvailableResidentCount == 4,"resident ledger after process startup");
        if (EditingSession == "house-stock-returned")
        {
            Require(Game.GetStructureId(StockStarterHouse)==5001 && Game.GetUpgradeLevel(StockStarterHouse)==2 &&
                Game.GetStoredStacks().Any(r=>r is { Id:5001,Grade:0,Count:1 }) && Game.StoredHouseCount==1 &&
                Game.StoredHouseResidents==1,"third process restores one grade-three house on land and one grade-one house in storage");
            Capture("warehouse-house-returned");
            Console.WriteLine("Third D3D11 process confirmed both house grades and all four residents.");
            yield break;
        }
        if (EditingSession == "house-stock")
        {
            Key((KeyCode)'E'); Tap(ToScreen(StockStarterHouse)); TapEditTool(3); Tap(new(590,468));
            Require(EditingObject && Game.StoredHouseCount == 1,"cancel preserves starter home");
            TapEditTool(3); Tap(new(433,468)); Tap(new(950,722));
            Require(Game.StoredHouseCount == 2 && Game.StoredHouseResidents == 4 &&
                Game.GetStructureId(StockStarterHouse) == 0 && Game.ResidentCount == 4,"store the level-three starter without losing residents");
        }
        OpenPhysicalWarehouse(StockGoodsDepot);
        Require(Game.WarehouseContents(14152).All(r=>ManorCatalog.Default.FindItem(r.Id)!.Type!=5),"ordinary storage excludes both house rows");
        yield return true; Capture("warehouse-goods");
        Key(KeyCode.Escape);
        OpenPhysicalWarehouse(StockHousingDepot);
        Require(Game.WarehouseContents(16059).Select(r=>(r.Grade,r.Count)).SequenceEqual([(0,1),(2,1)]),"both grade-specific rows persisted");
        yield return true;
        int[] pixels = Capture("warehouse-house-grades");
        using (var title=Resources.Get<Image>(new("mole","EditHouseStock")).Load())
            MatchScreenArt(pixels,"EditHouseStock",841-title.Value.Width/2,41-title.Value.Height/2,8);
        CheckHouseRowSprite(pixels,0,0);
        CheckHouseRowSprite(pixels,1,2);
        if (EditingSession == "house-stock") { Console.WriteLine("First D3D11 process stored the original home and verified both warehouses."); yield break; }
        Tap(new(800,365));
        Require(EditingObject && PlayingFarmSound(36),"second house row enters placement with the original sound");
        Key(KeyCode.Escape);
        Require(InPhysicalStock && !EditingObject && Game.StoredHouseCount == 2 && Game.StoredHouseResidents == 4,
            "canceling a house preview reopens house storage without removing its grade or residents");
        Tap(new(800,365));
        int coins=Game.Coins,xp=Game.Experience;
        PlaceOnMap(StockStarterHouse);
        Require(Game.GetUpgradeLevel(StockStarterHouse)==2 && Game.StoredCount(5001)==1 &&
            Game.ResidentCount==4 && Game.Coins==coins && Game.Experience==xp,"return the selected grade exactly once without construction cost");
        yield return true;
        Console.WriteLine("Second D3D11 process returned the grade-three house; the grade-one home stays in storage.");
    }

    private void OpenPhysicalWarehouse(Tile site)
    {
        Tap(ToScreen(site));
        Require(InBuildingInfo && InformationBuildingSite == site && !InPhysicalStock,
            "touching the warehouse first opens its building information");
        Tap(new(854,Game.GetStructureId(site)==FarmGame.GoodsWarehouseId ? 579 : 657));
        Require(InPhysicalStock,"enter the selected physical warehouse");
    }

    private void CheckHouseRowSprite(int[] pixels,int row,int grade)
    {
        using var art = new ManorContent(Resources);
        var entry = art.Catalog.Structure(5001,grade)!.Value;
        var image = art.Picture(entry.Id);
        var source = new int[image.Width*image.Height];
        Render.GraphicsDriver.GetImageData(image,source);
        Rect src=entry.Source;
        int h=(int)MathF.Round(136f*src.Height/src.Width), left=803-68, top=198+179*row-h/2;
        int sampled=0,matches=0;
        for (int y=3;y<h-3;y+=3)
        for (int x=3;x<133;x+=3)
        {
            int sx=src.X+(int)((x+.5)*src.Width/136), sy=src.Y+(int)((y+.5)*src.Height/h);
            int expected=source[sy*image.Width+sx];
            if ((uint)expected>>24!=255) continue;
            int actual=pixels[(top+y)*Width+left+x];
            sampled++;
            if (Enumerable.Range(0,3).All(c=>Math.Abs(((actual>>(8*c))&255)-((expected>>(8*c))&255))<32)) matches++;
        }
        Require(sampled>400 && matches*100>=sampled*75,$"warehouse grade {grade+1} artwork: {matches}/{sampled} opaque samples");
    }
}
