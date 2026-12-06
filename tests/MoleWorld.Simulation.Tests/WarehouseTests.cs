using MoleWorld.Simulation;

internal static class WarehouseTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile[] homes = [new(9,12),new(19,12),new(29,12),new(39,12)];
        var map = new FarmMap(48,24,new(2,16),homes);
        var archive = FarmGame.CreateEstate(map, now,
            [new(homes[0], 5001, 0, 4, 0), new(homes[1], 5001, 0, 6, 0),
             new(homes[2], FarmGame.HouseWarehouseId, 0, 4, 0), new(homes[3], FarmGame.GoodsWarehouseId, 0, 4, 0)]);
        Check(archive.StoreStructure(homes[0], now) && archive.StoreStructure(homes[1], now) &&
            archive.StoredHouseCount == 2, "store the two authored housing grades");
        Check(FarmGame.TryLoad(map, archive.Save(), now, out var restored), "reload both housing grades");
        Check(restored.Level == 1 && restored.HouseCount == 2 && restored.StoredHouseResidents == 4 &&
            restored.ResidentCount == 4 && restored.AvailableResidentCount == 4, "recover both pre-cap houses and residents");
        Check(restored.WarehouseContents(FarmGame.GoodsWarehouseId).Length == 0 &&
            restored.WarehouseContents(FarmGame.HouseWarehouseId).Select(r => (r.Grade,r.Count)).SequenceEqual([(0,1),(2,1)]),
            "same model, different housing grades occupy separate rows");
        Check(restored.PlaceStored(5001,2,homes[1],true,now) && restored.StoredHouseCount == 1 && restored.HouseCount == 2 &&
            restored.HousedResidentCount == 4 && !restored.PlaceStored(5001,2,homes[0],false,now), "return exactly one over-cap house");
        Check(restored.StoreStructure(homes[1],now) && restored.BeginFishing() && restored.CompleteFishing(1,50) &&
            restored.Level == 2 && !restored.SelectConstruction(5001), "stored houses count toward the level-two purchase limit");
        Check(FarmGame.TryLoad(map,restored.Save(),now,out var current) && current.StoredHouseCount == 2 &&
            current.PlaceStored(5001,0,homes[0],false,now) && current.GetUpgradeLevel(homes[0]) == 0 &&
            current.ResidentCount == 4 && !current.SelectConstruction(5001), "preserve count, grade and purchase cap after reload");

        var purchase = LivestockTests.FundedProfile(map,now,xp:50);
        Check(purchase.SelectConstruction(5001), "select level-two housing");
        foreach (var site in homes.Take(2))
        {
            Check(purchase.PlaceConstruction(site,now), "schedule housing construction");
            purchase.Update(120,now);
        }
        Check(purchase.HouseCount == 2 && purchase.GetLand(homes[1]) == LandStage.Building &&
            !purchase.PlaceConstruction(homes[2],now) && purchase.Status == FarmGame.HouseLimitMessage,
            "count reserved construction sites even with the previous purchase still selected");

        Tile[] sites = [new(7,12),new(17,12),new(27,12),new(37,12),new(47,12),new(57,12),new(67,12),new(77,12),new(87,12)];
        var goodsMap = new FarmMap(95,25,new(2,16),sites);
        int[] ids = [5001,16059,14152,9003,7001,1001,1001,1001,1001];
        var stock = FarmGame.CreateEstate(goodsMap,now,sites.Select((s,i) => new InitialEstateObject(s,ids[i],0,i==0?6:4,7200)));
        foreach (int i in new[]{0,3,4}) Check(stock.StoreStructure(sites[i],now),"store in correct depot");
        foreach (Tile field in sites.Skip(5).Take(3)) Check(stock.SowField(field,3001,now),"reserve a grower");
        Check(stock.AvailableResidentCount == 0 && stock.HousedResidentCount == 3 &&
            stock.WarehouseContents(14152).Select(s=>s.Id).SequenceEqual([7001,9003]), "stored starter house sustains residents");
        Check(!stock.PlaceStored(9003,0,sites[3],false,now) && stock.StoredCount(9003) == 1 &&
            stock.PlaceStored(7001,0,sites[4],false,now) && stock.PlaceStored(5001,2,sites[0],false,now),
            "ordinary construction-time goods require an idle resident, while furniture and returned houses do not");
        now=now.AddSeconds(10);stock.Update(0,now);
        Check(stock.PlaceStored(9003,0,sites[3],false,now) && stock.ResidentCount == 3,"restore furniture once a grower is free");
    }

    private static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
