using MoleWorld.Simulation;

internal static class RewardBoxTests
{
    internal static void Run(DateTimeOffset start)
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("RewardBox: " + detail);
        }

        const int lele = 14905, kula = 14906;
        Tile a = new(32, 15), b = new(43, 15), warehouse = new(58, 15), moved = new(36, 21);
        var map = new FarmMap(96, 36, new(21, 12), [a, b, warehouse]);
        var game = FarmGame.CreateEstate(map, start, [new(warehouse, FarmGame.GoodsWarehouseId, 0, 4, 0)]);
        FarmGame LoadAt(DateTimeOffset time)
        {
            Check(FarmGame.TryLoad(map, game.Save(), time, out var saved), "cold load");
            return saved;
        }
        foreach (int id in new[] { lele, kula })
        {
            CatalogItem box = ManorCatalog.Default.FindItem(id)!;
            Check(box.IsStructure && !box.HasPrice && !box.IsLeleGift && !game.CanSelectConstruction(id) &&
                !FarmGame.IsSpacialProducer(box) && FarmGame.IsTimedProducer(box), "no normal shop, daily gift or bulk collection");
            Check(FarmGame.RewardBoxCoupon(id, 0) == 0 && FarmGame.RewardBoxCoupon(id, 101) == 0, "inclusive percentile");
            var drops = Enumerable.Range(1, 100).Select(i => FarmGame.RewardBoxCoupon(id, i));
            (int Jade, int Weight)[] table = id == lele ? [(100005, 40), (100006, 40), (100011, 20)]
                : [(100002, 45), (100009, 30), (100013, 25)];
            Check(drops.SequenceEqual(table.SelectMany(row => Enumerable.Repeat(row.Jade, row.Weight))), "270_1 distribution");
            // Seed a delivered gift without exposing an expired sale in the shop.
            ((IDictionary<int, int>)game.GiftInventory).Add(id, 1);
        }
        game = LoadAt(start);
        int xp = game.Experience, coins = game.Coins, shells = game.BonusCurrency;
        Check(game.SelectConstruction(lele) && game.SelectConstruction(kula) && game.InventoryCount(lele) == 1 &&
            game.PlaceConstruction(b, start) && game.SelectConstruction(lele) && game.PlaceConstruction(a, start) &&
            !game.CanBuyAnother(lele) && !game.PlaceConstruction(moved, start), "cancel, place gifts and reject paid duplicate");
        Check(game.GetProduction(a, start) is { IntervalSeconds: 21600, RemainingSeconds: 21600, Experience: 0, Coins: 0 },
            "stock starts a six-hour cooldown");
        var due = start.AddHours(6);
        game = LoadAt(due.AddMilliseconds(-1));
        Check(game.GetProduction(a, due.AddMilliseconds(-1)) is { RemainingSeconds: 1 } &&
            !game.TryCollectProduction(a, due.AddMilliseconds(-1)), "no early coupon");
        Check(game.MoveStructure(a, moved, due) && game.FlipStructure(moved, due) && game.IsProductionReady(moved, due) &&
            !game.IsProductionReady(a, due) && game.GetVipToolQuote(VipTool.GainAllOutput, due).Targets == 0,
            "moving and flipping preserve each clock and do not enable VIP bulk collection");
        var received = new List<(Tile Site, int Id)>();
        game.CouponHarvested += (site, coupon) => received.Add((site, coupon));
        game.ProductionCollected += (_, _) => throw new InvalidOperationException("ordinary output handler used");
        Check(game.TryCollectProduction(moved, due) && !game.TryCollectProduction(moved, due) &&
            game.TryCollectProduction(b, due) && received.Count == 2 &&
            received[0].Site == moved && received[0].Id is 100005 or 100006 or 100011 &&
            received[1].Site == b && received[1].Id is 100002 or 100009 or 100013 &&
            game.Coins == coins && game.Experience == xp && game.BonusCurrency == shells,
            "two independent jewel drops without bean or XP payouts");
        var later = due.AddHours(24);
        game = LoadAt(later);
        Check(received.All(e => game.CouponCount(e.Id) == 1) && game.IsProductionReady(moved, later) &&
            game.TryCollectProduction(b, later) && !game.TryCollectProduction(b, later) &&
            ManorCoupons.All.Sum(c => game.CouponCount(c.Id)) == 3, "no accumulated offline payouts");
        Check(game.StoreStructure(moved, later) && game.StoredStructures.Single().LastCollection == null,
            "warehouse drops the timer");
        game = LoadAt(later.AddHours(12));
        Check(game.PlaceStored(lele, 0, moved, true, later.AddHours(12)) &&
            game.GetProduction(moved, later.AddHours(12)) is { RemainingSeconds: 21600 } &&
            game.IsProductionReady(b, later.AddHours(12)), "withdrawal restarts only that box");
        foreach (int jade in new[] { 100005, 100006, 100011 })
            Check(game.AddCoupons(jade, int.MaxValue - game.CouponCount(jade)), "fill wallet");
        Check(!game.TryCollectProduction(moved, later.AddHours(18)) && game.IsProductionReady(moved, later.AddHours(18)),
            "full wallet does not consume the reward");
        Console.WriteLine("Reward boxes passed both 100-roll tables, gift placement, cold loads, timers and collection.");
    }
}
