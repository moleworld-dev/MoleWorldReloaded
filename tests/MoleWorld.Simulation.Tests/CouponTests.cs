using MoleWorld.Simulation;

internal static class CouponTests
{
    internal static void Run(FarmMap map, DateTimeOffset clock)
    {
        var game = new FarmGame(map, clock);
        Check(ManorCoupons.All.Count == 14 && ManorCoupons.All.Select(c => c.Id).SequenceEqual(Enumerable.Range(100001, 14)) &&
            ManorCoupons.All[^1] is { Id: 100014, PlantId: 0, RelatedType: 2, Chance: 100 } &&
            ManorCoupons.All.Count(g => g.Chance == 80) == 4 && ManorCoupons.All.Count(g => g.Chance == 50) == 9,
            "the complete bundle-backed fourteen-material crop table");
        const int ramRows = 7, soulRow = ramRows, commonGem = 100014;
        Check(ManorCoupons.Offers.Take(ramRows).Select(o => o.RewardId).SequenceEqual(Enumerable.Range(14295, 7)) &&
            ManorCoupons.Offers.Take(ramRows).SelectMany(o => o.Costs).Select(c => c.Id).Distinct().Order().SequenceEqual(Enumerable.Range(100001, 14)),
            "seven Ram offers use all fourteen types of material");
        Check(ManorCoupons.Offers[0].Costs.OrderBy(c => c.Id).SequenceEqual(new CouponCost[] { new(100005, 1), new(100014, 2) }) &&
            ManorCoupons.Offers[1].Costs.OrderBy(c => c.Id).SequenceEqual(new CouponCost[] { new(100003, 1), new(100004, 1), new(100006, 1) }),
            "the color-matched orange and yellow recipe positions and costs");
        Check(!game.AddCoupons(100000, 1) && !game.AddCoupons(100015, 1) && !game.AddCoupons(100014, 0) &&
            !game.AddCoupons(100014, -1) && !game.ExchangeCoupons(-1) && !game.ExchangeCoupons(8), "invalid inputs");
        Check(game.AddCoupons(100014, int.MaxValue) && !game.AddCoupons(100014, 1) &&
            game.CouponCount(100014) == int.MaxValue, "overflow rejected");
        Check(FarmGame.TryLoad(map, game.Save(), clock, out var loaded) && loaded.CouponCount(100014) == int.MaxValue,
            "the complete current wallet survives a reload");

        foreach (int row in Enumerable.Range(0, ramRows))
        {
            var farm = new FarmGame(map, clock);
            farm.ApplyIslandAccountChange(0, 12, 367000);
            int coins = farm.Coins, shells = farm.BonusCurrency, xp = farm.Experience;
            var offer = ManorCoupons.Offers[row];
            Check(offer.Quantity == 1 && offer.Costs.Count >= 2 &&
                FarmGame.IsManorPet(ManorCatalog.Default.FindItem(offer.RewardId)), "each row spawns a single manor pet");
            foreach (var cost in offer.Costs.Skip(1)) Check(farm.AddCoupons(cost.Id, cost.Count), "stock secondary ingredient");
            byte[] before = farm.Save();
            Check(!farm.ExchangeCoupons(row) && farm.Save().SequenceEqual(before), "a short exchange leaves the entire estate unchanged");
            Check(farm.AddCoupons(offer.Costs[0].Id, offer.Costs[0].Count) && farm.ExchangeCoupons(row), "funded exchange");
            Check(farm.ActivePets.Count == 1 && farm.ActivePets[0].Id == offer.RewardId && farm.Coins == coins && farm.BonusCurrency == shells && farm.Experience == xp + 1000 &&
                offer.Costs.All(c => farm.CouponCount(c.Id) == 0), "one operation both spawns the pet and debits only its materials");
            var first = farm.ActivePets[0];
            Check(FarmGame.TryLoad(map, farm.Save(), clock, out var recovered) &&
                recovered.ActivePets.SequenceEqual([first]) && !recovered.ExchangeCoupons(row) && recovered.ActivePets.SequenceEqual([first]) &&
                offer.Costs.All(c => recovered.CouponCount(c.Id) == 0) && recovered.Coins == coins && recovered.BonusCurrency == shells && recovered.Experience == xp + 1000,
                "a cold save retains the same pet and deductions, with no repeat on a short retry");
            foreach (var cost in offer.Costs) Check(recovered.AddCoupons(cost.Id, cost.Count), "restock recipe");
            Check(recovered.ExchangeCoupons(row) && recovered.ActivePets.Count == 2 && recovered.ActivePets[0] == first &&
                recovered.ActivePets[1].Id == offer.RewardId && recovered.ActivePets[1].Key != first.Key &&
                offer.Costs.All(c => recovered.CouponCount(c.Id) == 0) && recovered.Coins == coins && recovered.BonusCurrency == shells && recovered.Experience == xp + 2000,
                "new materials permit a second exchange for a distinct pet without a shell charge");
        }
        var exchange = new FarmGame(map, clock);
        var soulOffer = ManorCoupons.Offers[soulRow];
        Check(ManorCoupons.Offers.Count == 8 && soulOffer is { RewardId: FarmGame.SeaSoulItemId, Quantity: 5 } &&
            soulOffer.Costs.SequenceEqual(new CouponCost[] { new(commonGem, 5) }), "the sea soul recipe follows the seven Ram rows");
        byte[] noMaterials = exchange.Save();
        Check(!exchange.ExchangeCoupons(soulRow) && exchange.Save().SequenceEqual(noMaterials), "zero materials cannot grant souls");
        Check(exchange.AddCoupons(commonGem, 4) && exchange.AddCoupons(100005, 2) &&
            !exchange.ExchangeCoupons(soulRow) && exchange.CouponCount(commonGem) == 4 && exchange.SeaSouls == 0,
            "four common gems and unrelated color gems cannot fund the recipe");
        var initialWallet = (exchange.Coins, exchange.Experience, exchange.BonusCurrency);
        Check(exchange.AddCoupons(commonGem, 1) && exchange.ExchangeCoupons(soulRow) &&
            exchange.SeaSouls == 5 && exchange.CouponCount(commonGem) == 0 && exchange.CouponCount(100005) == 2 &&
            exchange.ActivePets.Count == 0 && (exchange.Coins, exchange.Experience, exchange.BonusCurrency) == initialWallet,
            "five common gems exchange directly for five souls without spawning a Ram or touching the regular wallet");
        Check(FarmGame.TryLoad(map, exchange.Save(), clock, out var voyage) && voyage.SeaSouls == 5 &&
            voyage.CouponCount(commonGem) == 0 && !voyage.ExchangeCoupons(soulRow) && voyage.SeaSouls == 5,
            "reload preserves the wallet change and cannot repeat an unfunded exchange");
        voyage.EnterCaribbean();
        Check(voyage.AdvanceCaribbean(5, clock) && voyage.SeaSouls == 0 && voyage.CaribbeanMiles == 500,
            "the exchanged balance funds one actual minimum Red Maple contribution");
        Console.WriteLine("Ram Home: 14 illustrated materials, seven pet recipes, atomic delivery, shortage and reload verified. Five common gems buy five Sea Souls and fund 500 nautical miles.");
    }

    private static void Check(bool value, string name)
    {
        if (!value) throw new InvalidOperationException(name);
    }
}
