using MoleWorld.Client.Regions;

internal static class GoldenIslandEditTests
{
    internal static void Run(IslandMap map)
    {
        static void Check(bool ok, string assertion)
        {
            if (!ok) throw new InvalidOperationException(assertion);
            Console.WriteLine("PASS " + assertion);
        }
        const long now = 1_800_076_500;
        using var stream = typeof(GoldenIslandEditTests).Assembly.GetManifestResourceStream("Tests.Island872Cafe.json")!;
        using var reader = new StreamReader(stream);
        string old = reader.ReadToEnd();
        GoldenIslandGame Load(string save) => new(map, save, clock: () => now);
        var game = Load(old);
        var candidates = map.Walkable.Select(IslandTile.Read).ToArray();
        var starter = game.State.Shops.Single();
        var from = new IslandEditTarget(30101, starter.Site);
        Check(starter.Starter && game.State.EditVersion == 1 && game.State.CafeJobs.Single().Due == 1_800_105_300,
            "872 save upgrades the starter shop once without rewriting active cafe commission");
        int availableIdle = game.AvailableStaff;
        starter.Level = 3;
        starter.SaleReady = now + 900;
        game.State.MelonReady = starter.SaleReady;
        var dest = candidates.First(t => t.X < 82 && game.CanMoveEdit(from, t, true));
        Check(!game.CanStoreEdit(from) && game.CanDeleteEdit(from) && game.MoveEdit(from, dest, true), "selling shop moves and mirrors but cannot enter storage");
        var moved = new IslandEditTarget(30101, dest);
        game = Load(game.ExportSave());
        starter = game.State.Shops.Single();
        Check(starter.Starter && starter.Site == dest && starter.Flipped && starter.Level == 3 && starter.SaleReady == now + 900 &&
            starter.Product == 30204 && game.AvailableStaff == availableIdle - 1, "reload preserves the single stall, its product, grade, ongoing sale and worker");
        Check(!game.IsEditTarget(from) && game.Buildings.Single(b => b.Id == 30101).X == dest.X,
            "old site and entrance are cleared, and the moved shop owns the new entrance");
        var home = game.Buildings.Single(b => b.Id == 30002);
        var homeTarget = new IslandEditTarget(home.Id, new(home.X, home.Y));
        var invalid = game.ExportSave();
        Check(!game.MoveEdit(moved, homeTarget.Site, false) && !game.MoveEdit(moved, new(-500, -500), true) &&
              !game.MoveEdit(from, dest, false) && game.ExportSave() == invalid,
            "overlap, an off-map footprint and a stale object key leave every save field unchanged");
        Check(!game.CanDeleteEdit(homeTarget) && !game.CanStoreEdit(homeTarget) && !game.IsEditTarget(new(20003, new(0,0))),
            "Bran's house is movable only; the return plane is scenery");
        var free = candidates.First(t => t.X > 92 && game.CanMoveEdit(homeTarget, t, true));
        Check(game.MoveEdit(homeTarget, free, true) && game.State.HouseLevel == 1 && game.State.HouseReady > 0,
            "moving a permanent facility retains its operating state");
        int before = game.State.Coins;
        var xp = game.State.Experience;
        Check(game.DeleteEdit(moved) && game.AvailableStaff == availableIdle && game.State.Coins == before && game.State.Experience == xp,
            "demolishing the operating shop releases its worker and pays no pending sale");
        game = Load(game.ExportSave());
        Check(game.State.Shops.Count == 0 && game.Buildings.All(o => o.Id != 30101) && game.State.MelonReady == 0,
            "demolished starter is never re-created by legacy migration");

        // An old, pre-editor save already contains placed cacti and sea cargo stock.
        game = Load(old);
        game.State.Cacti.AddRange([new(92,16), new(93,16)]);
        game.State.Souvenirs[33006] = 1;
        game.State.EditVersion = 0;
        game = Load(game.ExportSave());
        var cactus = new IslandEditTarget(32020, game.State.Cacti.First());
        Check(game.CanStoreEdit(cactus) && !game.HasIslandWarehouse && !game.StoreEdit(cactus),
            "a storable item stays on the map until the actual island warehouse is built");
        game.State.Potatoes = 40;
        var warehouse = game.Decor(32021);
        foreach (var t in candidates.Where(t => t.X > 88))
        {
            game.ChooseDecor(warehouse); game.ToPoint(t.Center);
            for (int frame = 0; game.Walking && frame < 250; frame++) game.Step(1);
            if (game.HasIslandWarehouse) break;
        }
        Check(game.HasIslandWarehouse && game.State.Potatoes == 10 && game.State.Decor.Count(d => d.Id == 32021) == 1,
            "warehouse 32021 buys through normal construction at 30 shells");
        game.ChooseDecor(warehouse);
        Check(game.PendingDecor == null && !game.CanDeleteEdit(new(32021, game.State.Decor.Single(d => d.Id == 32021).Site)),
            "the unique warehouse cannot be purchased twice, stored or demolished");
        int popularity = game.State.Popularity;
        xp = game.State.Experience;
        Check(game.StoreEdit(cactus, true) && game.WarehouseStock[32020] == 2 && game.State.Cacti.Count == 0 &&
              game.State.Souvenirs[33006] == 1, "one-key storage collects exactly matching objects and leaves pre-existing sea stock alone");
        game = Load(game.ExportSave());
        Check(!game.PlaceWarehouse(32020, homeTarget.Site, false) && game.WarehouseStock[32020] == 2,
            "an invalid warehouse placement preserves stock across reload");
        Check(game.PlaceWarehouse(32020, cactus.Site, true) && game.EditFlip(cactus) && game.WarehouseStock[32020] == 1 &&
              game.State.Experience == xp && game.State.Popularity == popularity, "occupied cells release, restocking pays no repeated construction reward");
        before = game.State.Coins;
        Check(game.IslandReclaimPrice(32020) == 180 && game.IslandReclaimPrice(32001) == 300 &&
              game.SellIslandGoods(new Dictionary<int,int> { [32020]=2 }) == 0 && game.State.Coins == before &&
              game.SellIslandGoods(new Dictionary<int,int> { [32020]=1 }) == 180 && game.State.Coins == before + 180,
            "recycling validates the entire basket and credits the island coin balance");
        game = Load(game.ExportSave());
        Check(game.WarehouseStock.Count == 0 && game.State.Cacti.SequenceEqual([cactus.Site]) && game.EditFlip(cactus) &&
            game.State.Coins == before + 180 && !game.PlaceWarehouse(32020,cactus.Site,true), "reload cannot replay a redeemed or placed warehouse item");

        game.State.Expansion = 4;
        var sea = map.Economy.Decor.First(d => d.Kind == 36);
        var road = map.Economy.Decor.First(d => d.Kind == 4 && d.Width == 2 && d.Height == 2);
        game.State.IslandGoods[sea.Id] = game.State.IslandGoods[road.Id] = 1;
        game = Load(game.ExportSave());
        var seaSite = game.NearestWaterSite(sea)!.Value;
        Check(!game.CanPlaceWarehouse(sea.Id, cactus.Site, false) && game.PlaceWarehouse(sea.Id, seaSite, false) &&
            !game.CanMoveEdit(new(sea.Id, seaSite), cactus.Site, false), "water decorations require the original aquatic map mask");
        var table = game.Decor(33010);
        var tableSite = game.NearestWaterSite(table)!.Value;
        before = game.State.Coins;
        game.ChooseDecor(table);
        game.ToPoint(cactus.Site.Center);
        Check(game.PendingDecor == table && game.State.Coins == before, "the new floating table cannot be purchased on land");
        game.ToPoint(tableSite.Center);
        game = Load(game.ExportSave());
        Check(game.State.Decor.Contains(new(table.Id, tableSite)) && game.State.Coins == before - table.Coins,
            "buying the floating table charges once and preserves its aquatic site on reload");
        Check(game.PlaceWarehouse(road.Id, cactus.Site, false) && game.IsEditTarget(cactus) &&
            game.IsEditTarget(new(road.Id, cactus.Site)), "a road uses its own map slot underneath the cactus");
        Check(game.DeleteEdit(cactus) && game.IsEditTarget(new(road.Id,cactus.Site)),
            "removing an overlying object preserves the road");

        var cafe = new IslandEditTarget(32031, game.CurrentCafeSite);
        var relocatedCafe = candidates.First(t => t.X < 85 && game.CanMoveEdit(cafe, t, true));
        Check(game.MoveEdit(cafe, relocatedCafe, true) && !game.CanDeleteEdit(new(32031, relocatedCafe)) &&
            !game.CanStoreEdit(new(32031, relocatedCafe)), "cafe can be repositioned without being dismantled or stored");
        game = Load(game.ExportSave());
        Check(game.CurrentCafeSite == relocatedCafe && game.State.CafeJobs.Single().Due == 1_800_105_300,
            "the working cafe retains its contract and moved location after restart");

        game = Load(old);
        from = new(30101, game.State.Shops.Single().Site);
        dest = candidates.First(t => t.X < 82 && game.CanMoveEdit(from, t, true) && game.CanMoveEdit(from, t, false));
        // Original 30101 is 3 x 4. (3,0) is outside its normal footprint but inside its mirrored 4 x 3 footprint.
        var obstruction = new IslandTile(dest.X + 3, dest.Y - (3 + (dest.X & 1)) / 2);
        game.State.Cacti.Add(obstruction);
        game = Load(game.ExportSave());
        Check(game.CanMoveEdit(from, dest, false) && !game.MoveEdit(from, dest, true) && game.State.Cacti.Contains(obstruction) &&
            game.State.Shops.Single().Site == from.Site, "mirror swaps the complete footprint axes before a transaction can commit");
        Check(game.DeleteEdit(new(32020, obstruction)) && game.MoveEdit(from, dest, true),
            "clearing the blocking cell enables the exact same mirrored placement");
        var workshop = game.State.Shops.Single();
        workshop.ConstructionReady = now + 600;
        var firstMove = new IslandEditTarget(workshop.Id, workshop.Site);
        var buildDest = candidates.First(t => t.X > 90 && game.CanMoveEdit(firstMove, t, false));
        Check(game.MoveEdit(firstMove, buildDest, false) && !game.CanStoreEdit(new(workshop.Id,buildDest)),
            "moving a construction site does not dispatch a second crew or permit storage");
        game = Load(game.ExportSave());
        workshop = game.State.Shops.Single();
        Check(workshop.ConstructionReady == now + 600 && workshop.Site == buildDest && !workshop.Flipped,
            "unfinished shop retains its construction deadline and geometry across reload");

        game = Load(old);
        var paving = game.Decor(14236);
        var ornament = game.Decor(14218);
        var pavingFirst = new IslandTile(93, 16);
        var ornamentFirst = new IslandTile(97, 16);
        void BuyAt(IslandDecor item, IslandTile site)
        {
            game.ChooseDecor(item);
            game.ToPoint(site.Center);
            for (int frame = 0; game.Walking && frame < 250; frame++) game.Step(1);
        }

        before = game.State.Coins;
        BuyAt(paving, pavingFirst);
        BuyAt(ornament, pavingFirst);
        BuyAt(ornament, ornamentFirst);
        BuyAt(paving, ornamentFirst);
        var expectedLayers = new PlacedDecor[]
        {
            new(paving.Id, pavingFirst), new(ornament.Id, pavingFirst),
            new(ornament.Id, ornamentFirst), new(paving.Id, ornamentFirst),
        };
        Check(game.State.Decor.SequenceEqual(expectedLayers) &&
            game.State.Coins == before - 2 * (paving.Coins + ornament.Coins),
            "store purchases can place paving and ornaments in either order and charge once per placement");
        game = Load(game.ExportSave());
        before = game.State.Coins;
        BuyAt(game.Decor(14237), new(94, 16));
        BuyAt(game.Decor(14054), ornamentFirst);
        Check(game.State.Decor.SequenceEqual(expectedLayers) && game.State.Coins == before,
            "loaded layers preserve both sites and reject same-layer store purchases without spending");
        var cactusOnPaving = new IslandTile(94, 15);
        BuyAt(game.Decor(32020), cactusOnPaving);
        game = Load(game.ExportSave());
        Check(game.State.Cacti.Contains(cactusOnPaving) && game.State.Decor.SequenceEqual(expectedLayers),
            "the separate cactus planting path also preserves the underlying paving across reload");
    }
}
