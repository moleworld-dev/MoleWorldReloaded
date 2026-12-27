using System.Buffers.Binary;
using System.Reflection;
using MoleWorld.Simulation;

internal static class SeabedTests
{
    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(64, 48, new(0, 3), []);
        var game = LivestockTests.FundedProfile(map, now, xp: 152_350);
        Check(game.AddCoupons(100014, 9) && FarmGame.TryLoad(map, game.Save(), now, out game) &&
            game.Level == 17 && game.CouponCount(100014) == 9 && game.SeabedPearls == 0 && game.PendingSeabedItem == 0,
            "the current save keeps an existing coupon wallet and starts with an empty sea");
        game.OpenSeabed(now);
        SetBalance(game, nameof(game.Coins), 300);
        SetBalance(game, nameof(game.BonusCurrency), 0);
        Check(Enumerable.Range(0,5).Select(i => game.SeabedShellAt(i, now).Type).SequenceEqual([1,2,3,1,2]), "five initial offline types");
        Check(game.DigSeabed(-1, now).Status == SeabedDigStatus.Invalid && !game.RefreshSeabed(now), "invalid slot and unfunded refresh");
        byte[] before = game.Save();
        Check(game.DigSeabed(0, now).Status == SeabedDigStatus.NeedCoins &&
            game.DigSeabed(1, now).Status == SeabedDigStatus.NeedCoupons && before.SequenceEqual(game.Save()), "unfunded digs are atomic");
        SetBalance(game, nameof(game.Coins), 250_000);
        SetBalance(game, nameof(game.BonusCurrency), 3);
        Check(game.AddCoupons(100014, 6) && game.AddCoupons(100006, 1) && game.AddCoupons(100005, 1), "fund original crystal recipes");
        Check(game.DigSeabed(0, now) == new SeabedDigResult(SeabedDigStatus.Success, 1) && game.Coins == 249_000, "1000 beans yield one");
        Check(game.DigSeabed(1, now) == new SeabedDigResult(SeabedDigStatus.Success, 3) && game.CouponCount(100014) == 10 &&
            game.CouponCount(100006) == 0, "five white + green yield three");
        Check(game.DigSeabed(2, now) == new SeabedDigResult(SeabedDigStatus.Success, 5) && game.SeabedPearls == 9 &&
            game.CouponCount(100005) == 0 && game.CouponCount(100014) == 0, "ten white + orange yield five");
        Check(game.SeabedShellAt(0, now).RemainingSeconds == 300 && game.SeabedShellAt(0, now.AddSeconds(299)).RemainingSeconds == 1,
            "timer shows 300 and 1");
        var reloaded = Reload(map, game, now.AddSeconds(299));
        Check(reloaded.DigSeabed(0, now.AddSeconds(299)).Status == SeabedDigStatus.CoolingDown &&
            reloaded.SeabedShellAt(0, now.AddSeconds(300)).RemainingSeconds == 0 && reloaded.SeabedShellAt(0, now).RemainingSeconds == 1,
            "offline boundary and backward clock");
        Check(reloaded.RefreshSeabed(now.AddSeconds(299)) && reloaded.BonusCurrency == 0 &&
            Enumerable.Range(0,5).All(i => reloaded.SeabedShellAt(i, now).RemainingSeconds == 0) &&
            !reloaded.RefreshSeabed(now), "three shells refresh all five once");
        Check(!game.ExchangeSeabed(0) && !game.ExchangeSeabed(6), "nine pearls cannot reserve ten");

        var paid = new FarmGame(map, now);
        SetBalance(paid, nameof(paid.Coins), 200_000);
        paid.OpenSeabed(now);
        Tile royalSite = new(20,20);
        int king = 0;
        for (int i = 0; i <= 10; i++)
        {
            var time = now.AddSeconds(300 * i);
            var reward = paid.DigSeabed(0, time);
            Check(reward.Status == SeabedDigStatus.Success, "coin-only route remains playable");
            if (reward.ItemId == 0) continue;
            king = reward.ItemId;
            Check(paid.Coins == 200_000 - i * 1000 && reward.Pearls == 0 && paid.SeabedPearls == i, "royal item is free");
            paid = Reload(map, paid, time);
            Check(paid.PendingSeabedItem == king && paid.DigSeabed(1, time).Status == SeabedDigStatus.PendingReward &&
                !paid.RefreshSeabed(time), "pending item survives closing and blocks duplicate rolls");
            Check(paid.BeginSeabedPlacement() && !paid.PlaceConstruction(new(-1,0), time), "illegal royal placement refused");
            Check(paid.SelectConstruction(FarmGame.LandId) && paid.PendingSeabedItem == king, "leaving the editor preserves an unconfirmed royal prize");
            var discard = Reload(map, paid, time);
            Check(!discard.AbandonRoyalShellPrize() && discard.BeginSeabedPlacement() && discard.AbandonRoyalShellPrize() &&
                !discard.AbandonRoyalShellPrize() && !discard.BeginSeabedPlacement() &&
                Reload(map, discard, time).PendingSeabedItem == 0 && discard.SeabedPearls == i, "one confirmed discard, no pearl change");
            paid = Reload(map, paid, time);
            Check(paid.BeginSeabedPlacement() && paid.CanPreviewPlacement(null, royalSite, king, false, false) &&
                paid.PlaceConstruction(royalSite, time), "resumed real reward goes onto estate");
            paid = Reload(map, paid, time);
            Check(paid.GetStructureId(royalSite) == king && paid.PendingSeabedItem == 0 && !paid.BeginSeabedPlacement(),
                "persisted real object and no duplicate claim");
            break;
        }
        Check(king != 0, "ten paid encounters at most before a king is generated");
        var resolve = typeof(FarmGame).GetMethod("RoyalPrizeForRoll", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<int,int>>();
        var expected = new[] { (31167,5), (31169,5), (31171,20), (31175,20), (31177,18), (31178,12), (31180,20) };
        Check(Enumerable.Range(1,100).Select(resolve).SequenceEqual(expected.SelectMany(p => Enumerable.Repeat(p.Item1,p.Item2))),
            "all 100 original royal outcomes, including boundaries");

        var offers = new SeabedOffer[] { new(31178,10), new(31172,10), new(31168,50), new(31170,50), new(31174,80), new(31173,100) };
        Check(FarmGame.SeabedOffers.SequenceEqual(offers), "exact six rows in client order");
        foreach (var (offer, row) in offers.Select((offer, row) => (offer, row)))
        {
            var farm = new FarmGame(map, now);
            farm.OpenSeabed(now);
            SetBalance(farm, nameof(farm.SeabedPearls), offer.Cost);
            Check(farm.ExchangeSeabed(row) && farm.BeginSeabedPlacement() && !farm.PlaceConstruction(new(-1,0), now) &&
                farm.SeabedPearls == offer.Cost && !farm.ExchangeSeabed(row), "reserved but unpaid, invalid site denied");
            farm.CancelSeabedPlacement();
            Check(farm.PendingSeabedItem == 0 && farm.ExchangeSeabed(row) && farm.BeginSeabedPlacement(), "cancel returns full pearls");
            farm = Reload(map, farm, now);
            Check(farm.PendingSeabedItem == 0 && farm.SeabedPearls == offer.Cost && farm.ExchangeSeabed(row) &&
                farm.BeginSeabedPlacement() && farm.PlaceConstruction(royalSite, now, true), "quit mid-preview releases reservation; map confirmation completes purchase");
            farm = Reload(map, farm, now);
            Check(farm.GetStructureId(royalSite) == offer.ItemId && farm.IsFlipped(royalSite) && farm.SeabedPearls == 0 &&
                farm.Coins == 300 && !farm.ExchangeSeabed(row) && !farm.BeginSeabedPlacement(), "each decoration persists at its paid position");
        }
        byte[] active = game.Save();
        // Locate the five slots by their exact saved values, independent of later save extensions.
        using var slots = new MemoryStream();
        using var rows = new BinaryWriter(slots);
        for (int i = 0; i < 5; i++)
        {
            var shell = game.SeabedShellAt(i, now);
            rows.Write((byte)shell.Type);
            rows.Write(shell.ReadyAt);
        }
        int first = active.AsSpan().IndexOf(slots.ToArray());
        Check(first >= 0 && first == active.AsSpan().LastIndexOf(slots.ToArray()), "unique stored shell board");
        byte[] broken = active[..(first + 25)]; Seal(broken);
        Check(!FarmGame.TryLoad(map, broken, now, out _), "valid checksum cannot hide a truncated board");
        active[first] = 9; Seal(active);
        Check(!FarmGame.TryLoad(map, active, now, out _), "illegal stored shell type refused");
        Console.WriteLine("PASS Seabed. Five slots, all three debit paths, 299/300 seconds and refresh, 100 royal rolls, six map-confirmed exchanges, cancelled and restored rewards, and damaged save rejection.");
    }

    private static FarmGame Reload(FarmMap map, FarmGame game, DateTimeOffset now)
    {
        Check(FarmGame.TryLoad(map, game.Save(), now, out var loaded), "load current estate");
        return loaded;
    }
    private static void SetBalance(FarmGame game, string property, int value) => typeof(FarmGame).GetProperty(property)!.SetValue(game, value);
    private static void Seal(byte[] data)
    {
        uint hash = 2166136261;
        foreach (byte b in data.AsSpan(0, data.Length - 4)) hash = unchecked((hash ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 4), hash);
    }
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
