using MoleWorld.Simulation;

internal static class OfflineManorDecorationTests
{
    internal static void Run(DateTimeOffset now)
    {
        (int Id, string Name, int Type, int Coins, int Size)[] items =
        [
            (16074, "愚者", 14, 120, 1),
            (16075, "魔术师", 14, 120, 1),
            (16081, "战车", 14, 120, 1),
            (16084, "命运之轮", 14, 120, 1),
            (16085, "正义", 14, 120, 1),
            (16086, "倒吊人", 14, 120, 1),
            (16087, "死神", 14, 120, 1),
            (16088, "节制", 14, 120, 1),
            (16089, "恶魔", 14, 120, 1),
            (16090, "塔", 14, 120, 1),
            (16095, "世界", 14, 120, 1),
            (16096, "雅典娜摩尔", 14, 180, 1),
            (16097, "圣杯喷泉", 14, 180, 1),
            (50001, "星图石坪", 4, 240, 2)
        ];
        Require(ManorCatalog.Default.Items.Where(item => item.IsOfflineDecoration).Select(item => item.Id).Order()
            .SequenceEqual(items.Select(item => item.Id)), "exactly the fourteen intended rows are overlaid");
        var warehouse = new Tile(6, 7);
        var map = new FarmMap(100, 34, new(1, 1), [],
            initialDecorations: [new(warehouse, FarmGame.GoodsWarehouseId)], firstRoadColumn: 3);
        var farm = FarmGame.CreateEstate(map, now, []);
        int totalPrice = items.Sum(item => item.Coins);
        farm.ApplyIslandAccountChange(totalPrice - farm.Coins, 0, 0);

        Tile Site(int index) => new(12 + 5 * index, 11);
        Tile Destination(int index) => Site(index) with { Y = 22 };
        for (int index = 0; index < items.Length; index++)
        {
            var expected = items[index];
            var item = ManorCatalog.Default.FindItem(expected.Id)!;
            bool ground = expected.Type == 4;
            Require(item is { ShopType: 2, Level: 1, CostVipGold: 0, RewardExperience: 0,
                RewardGold: 0, BuildSeconds: 0, IsStructure: true, IsLeleGift: false } && item.ShopSubType == (ground ? 1 : 4) &&
                item.Name == expected.Name && item.Type == expected.Type && item.CostGold == expected.Coins &&
                item.SizeX == expected.Size && item.SizeY == expected.Size && item.Description.StartsWith("单机原创｜"),
                $"authored shelf data preserves the name and type of {expected.Id}");
            int balance = farm.Coins;
            var site = Site(index);
            Require(farm.SelectConstruction(item.Id), $"select {item.Id} from the normal shop at level one");
            if (ground)
            {
                var partial = new Tile(3, 10);
                Require(!farm.CanPreviewPlacement(null, partial, item.Id, false, false) &&
                    !farm.PlaceConstruction(partial, now) && farm.Coins == balance,
                    "the star-map paving rejects a footprint outside the normal road columns without charging");
            }
            Require(farm.CanPreviewPlacement(null, site, item.Id, false, false) && farm.PlaceConstruction(site, now) &&
                farm.GetStructureId(site) == item.Id && farm.GetLand(site) == LandStage.Ready &&
                farm.Coins == balance - expected.Coins && farm.Experience == 0 && farm.BonusCurrency == 0 &&
                !farm.IsProductionReady(site, now) && farm.AvailableResidentCount == 3 && farm.CanStoreStructure(site),
                $"{item.Id} spends the exact price and completes without workers or payouts");
            Require(map.Footprint(site, item).Length == expected.Size * expected.Size &&
                map.Footprint(site, item).All(cell => farm.IsWalkBlocked(cell) != ground && farm.ResolveSite(cell) == site),
                $"every tile under {item.Id} resolves to its owner and applies the ground or solid-object walking rule");
            Require(!farm.PlaceConstruction(site, now) && farm.Coins == balance - expected.Coins,
                $"a repeated purchase at the occupied site for {item.Id} cannot charge again");
        }

        Require(farm.Coins == 0 && !farm.PlaceConstruction(new(90, 22), now), "zero funds prevent another purchase");
        farm = Load(farm);
        var pavingSite = Site(items.Length - 1);
        var paving = ManorCatalog.Default.FindItem(items[^1].Id)!;
        var overlap = map.Footprint(pavingSite, paving).First(cell => cell != pavingSite);
        var tarotSite = Site(0);
        Require(!farm.Click(overlap, now) && !farm.IsWalkBlocked(overlap) && farm.EditStructure(tarotSite, overlap, false, now),
            "a plain ground tap is inert and a solid decoration can stand on a non-anchor paving tile");
        farm = Load(farm);
        Require(farm.GetStructureId(pavingSite) == paving.Id && farm.GetStructureId(overlap) == items[0].Id &&
            farm.ResolveSite(overlap) == overlap && farm.IsWalkBlocked(overlap) &&
            farm.EditStructure(overlap, tarotSite, false, now) && farm.ResolveSite(overlap) == pavingSite && !farm.IsWalkBlocked(overlap),
            "the two layers survive restart and moving the decoration uncovers the walkable stone");
        for (int index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var original = Site(index);
            var destination = Destination(index);
            Require(farm.GetStructureId(original) == item.Id && farm.EditStructure(original, destination, true, now) &&
                farm.GetStructureId(original) == 0 && !farm.IsWalkBlocked(original) && farm.IsFlipped(destination) &&
                farm.StoreStructure(destination, now) && !farm.IsWalkBlocked(destination),
                $"{item.Id} survives save and can move, mirror and enter the ordinary warehouse");
        }

        farm = Load(farm);
        Require(farm.WarehouseContents(FarmGame.GoodsWarehouseId).Select(row => row.Id).SequenceEqual(items.Select(item => item.Id)),
            "the normal warehouse reads back the full cold inventory");
        for (int index = 0; index < items.Length; index++)
        {
            int id = items[index].Id;
            Require(!farm.PlaceStored(id, 0, warehouse, true, now) && farm.StoredCount(id) == 1 &&
                farm.PlaceStored(id, 0, Destination(index), true, now) && farm.StoredCount(id) == 0,
                $"{id} can be retrieved once without spending or losing stock on collision");
        }
        farm = Load(farm);
        Require(items.Select((item, index) => farm.GetStructureId(Destination(index)) == item.Id && farm.IsFlipped(Destination(index)))
            .All(restored => restored) && farm.Coins == 0 && farm.Experience == 0 && farm.BonusCurrency == 0 &&
            map.Footprint(Destination(items.Length - 1), paving, true).All(cell => !farm.IsWalkBlocked(cell)),
            "retrieved decorations retain their sites and facing across another cold load");
        Console.WriteLine("PASS 14 offline manor decorations, exact shop prices, footprints, warehouse and cold saves.");

        FarmGame Load(FarmGame saved)
        {
            Require(FarmGame.TryLoad(map, saved.Save(), now, out var loaded), "restore the saved manor");
            return loaded;
        }
    }

    private static void Require(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }
}
