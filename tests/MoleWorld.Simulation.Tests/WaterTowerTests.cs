using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class WaterTowerTests
{
    private const int Tower = FarmGame.WaterTowerId;
    private static readonly Tile First = new(16,12), Second = new(24,12), PrizeSite = new(28,18);
    private static readonly Tile Warehouse = new(8,12);
    private static readonly FarmMap Map = new(40,30,new(4,4),[Warehouse]);

    internal static void Run(DateTimeOffset now)
    {
        Check(ManorCatalog.Default.FindItem(Tower) is { Level: 1, CostGold: 2000, BuildSeconds: 0, RewardExperience: 500 },
            "retail artwork property and purchase terms");
        var poor = NewGame(now,1999);
        if (poor.SelectConstruction(Tower) && poor.PlaceConstruction(First,now)) poor.Update(200,now);
        Check(poor.Coins == 1999 && poor.Experience == 0 && !poor.GetWaterTower(now).Owned && poor.GetStructureId(First) == 0,
            "an unaffordable purchase cannot consume money or install an activity");
        var game = NewGame(now);
        Check(game.Level == 1 && !game.GetWaterTower(now).Owned && game.WaterNpcTower("lele",now) &&
            !game.GetWaterTower(now).Owned && !game.WaterNpcTower("unknown",now), "a visitor can help before buying their own tower");
        Buy(game,now);
        Check(!game.WaterNpcTower("lele",now) && game.GetWaterTower(now).Water == 0, "buying cannot repeat an earlier visit");
        int xp = game.Experience;
        Check(game.WaterNpcTower("silt",now) && game.Experience == xp + 2000 && game.GetWaterTower(now) is { Water:5, CountingDown:false },
            "one friend awards 2000 XP and returns five water");
        game = Reload(game,now);
        Check(!game.WaterNpcTower("silt",now) && !game.WaterNpcTower("lele",now.AddDays(-3)), "cold load and clock rollback keep visitor stamps");
        var midnight = now.ToOffset(TimeSpan.FromHours(8)).Date.AddDays(1);
        var nextDay = new DateTimeOffset(midnight,TimeSpan.FromHours(8));
        Check(!game.CanWaterNpcTower("silt",nextDay.AddMilliseconds(-1)) && game.WaterNpcTower("silt",nextDay) &&
            game.GetWaterTower(nextDay) is { Water:10, CountingDown:true, Ready:false, HarvestSeconds:3600 }, "China midnight reopens the same contact");
        Check(game.WaterNpcTower("lele",nextDay) && game.GetWaterTower(nextDay).Water == 10, "topping up never exceeds 10 or restarts the clock");
        Check(game.CanStoreStructure(First) && game.StoreStructure(First,nextDay) && game.StoredCount(Tower) == 1 &&
            !game.CanSelectConstruction(Tower) && game.GetWaterTower(nextDay) is { Owned:true, Site:null, Water:10 }, "warehouse shares singleton and countdown");
        game = Reload(game,nextDay);
        Check(game.PlaceStored(Tower,0,Second,true,nextDay) && game.MoveStructure(Second,First,nextDay) &&
            game.GetWaterTower(nextDay).Site == First && game.GetWaterTower(nextDay).Water == 10, "warehouse and moving keep tower identity");
        var ready = nextDay.AddHours(1);
        Check(!game.OpenWaterTowerRewards(ready.AddMilliseconds(-1)) && game.OpenWaterTowerRewards(ready), "one-hour boundary");
        var offered = game.GetWaterTower(ready).Rewards.ToArray();
        Check(game.StoreStructure(First,ready) && game.GetWaterTower(ready).Rewards.SequenceEqual(offered) &&
            !game.ClaimWaterTowerRewards(ready), "a stored tower keeps its drawn prize");
        var expired = now.AddDays(5);
        Check(!game.GetWaterTower(expired.AddMilliseconds(-1)).Expired && game.GetWaterTower(expired).Expired, "exact five-day expiry");
        game = Reload(game,expired);
        Check(game.PlaceStored(Tower,0,First,false,expired), "restore a stored tower after expiry with its prize");
        Check(game.OpenWaterTowerRewards(expired) && offered.SequenceEqual(game.GetWaterTower(expired).Rewards) &&
            !game.CanDiscardStructure(First) && !game.AcknowledgeExpiredWaterTower(expired), "past expiry an opened prize survives and blocks destructive actions");
        Check(game.DiscardWaterTowerRewards(expired) && !game.DiscardWaterTowerRewards(expired) &&
            !game.ClaimWaterTowerRewards(expired) && game.GetWaterTower(expired) is { Water:0, HarvestCount:1 },
            "explicit discard consumes one round and cannot duplicate or award it");
        Check(game.AcknowledgeExpiredWaterTower(expired) && !game.AcknowledgeExpiredWaterTower(expired) &&
            game.GetStructureId(First) == Tower && !game.CanSelectConstruction(Tower), "expiry confirmation leaves one static tower");
        game = Reload(game,expired);
        Check(game.GetWaterTower(expired).ExpirationAcknowledged && game.DiscardStructure(First,expired) && game.CanSelectConstruction(Tower),
            "remove acknowledged ornament to start a new five-day activity");
        Buy(game,expired);
        Check(game.GetWaterTower(expired) is { Water:0, HarvestCount:0, RemainingSeconds:432000, ExpirationAcknowledged:false }, "fresh five-day tower");

        int[] percentiles = [0,14,15,29,30,49,50,69,70,99];
        foreach (int percentile in percentiles) TestPrize(now,percentile);
        Console.WriteLine("Water tower passed. Tested price/XP and insufficient funds, map/warehouse singleton, stored pending prize, both visitor identities, day and 1h/5d boundaries, consecutive daily rounds, ten prize-range endpoints, atomic and discarded rewards, decoration placement/cancel, expiry/repurchase and cold load.");
    }

    private static FarmGame NewGame(DateTimeOffset now, int wallet = 20000)
    {
        var game = FarmGame.CreateEstate(Map,now,[new(Warehouse,FarmGame.GoodsWarehouseId,0,4,0)]);
        byte[] bytes = game.Save();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(17),wallet); // Isolated level-one starting wallet.
        uint sum = 2166136261;
        foreach (byte b in bytes.AsSpan(0,bytes.Length - 4)) sum = unchecked((sum ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4),sum);
        Check(FarmGame.TryLoad(Map,bytes,now,out game), "wallet fixture loads");
        return game;
    }

    private static FarmGame Reload(FarmGame game, DateTimeOffset now) => FarmGame.TryLoad(Map,game.Save(),now,out var restored)
        ? restored : throw new InvalidOperationException("water tower cold load");

    private static void Buy(FarmGame game, DateTimeOffset now)
    {
        int coins = game.Coins, xp = game.Experience, level = game.Level;
        ReadOnlySpan<float> membership = [1f, 1.03f, 1.05f, 1.08f, 1.12f, 1.15f, 1.18f];
        int reward = (int)(500 * membership[game.VipTier]);
        Check(game.SelectConstruction(Tower) && game.PlaceConstruction(First,now), "choose the real catalog item and place");
        game.Update(200,now);
        Check(game.GetStructureId(First) == Tower && game.GetWaterTower(now).Site == First &&
            game.Coins == coins - 2000 + (level < 4 && game.Level == 4 ? 200 : 0) && game.Experience == xp + reward &&
            !game.CanSelectConstruction(Tower), $"purchase terms: id={game.GetStructureId(First)}, coins {coins}->{game.Coins}, xp {xp}->{game.Experience}, level {level}->{game.Level}");
    }

    private static void TestPrize(DateTimeOffset basis, int wanted)
    {
        long t = basis.ToUnixTimeMilliseconds();
        while (new Random(unchecked((int)(t ^ (t >> 32) ^ 0x9E3779B9L))).Next(100) != wanted) t++;
        var purchase = DateTimeOffset.FromUnixTimeMilliseconds(t);
        var ready = purchase.AddHours(1);
        var game = NewGame(purchase); Buy(game,purchase);
        Check(game.WaterNpcTower("lele",purchase) && game.WaterNpcTower("silt",purchase) && game.OpenWaterTowerRewards(ready), "fill and open");
        CouponCost[] expected = wanted switch {
            <15 => [new(100013,15),new(100011,15),new(704,10)],
            <30 => [new(100003,10),new(100002,10),new(704,10)],
            <50 => [new(14968,1)], <70 => [new(14969,1)], _ => [new(14971,1)] };
        game = Reload(game,ready);
        Check(game.OpenWaterTowerRewards(ready) && expected.SequenceEqual(game.GetWaterTower(ready).Rewards), $"original prize percentile {wanted}");
        int shells = game.BonusCurrency;
        if (wanted == 0)
        {
            var overflow = Reload(game,ready);
            overflow.AddCoupons(100011,int.MaxValue);
            Check(!overflow.ClaimWaterTowerRewards(ready) && overflow.CouponCount(100013) == 0 &&
                overflow.BonusCurrency == shells && overflow.GetWaterTower(ready).Rewards.SequenceEqual(expected),
                "insufficient wallet capacity retains the complete unpaid prize");
        }
        if (expected.Length == 1)
        {
            int id = expected[0].Id;
            var declined = Reload(game, ready);
            Check(declined.ClaimWaterTowerRewards(ready) && declined.WaterTowerDraftId == id &&
                !declined.PlaceConstruction(First, ready) && declined.WaterTowerDraftId == id,
                "invalid location keeps one tower draft");
            var closed = Reload(declined, ready);
            Check(closed.WaterTowerDraftId == 0 && closed.InventoryCount(id) == 0 &&
                closed.GetWaterTower(ready).HarvestCount == 1 && !closed.ClaimWaterTowerRewards(ready),
                "a settled map prize cannot be redrawn after leaving mid-placement");
            declined.CancelWaterTowerPlacement();
            Check(declined.InventoryCount(id) == 0 && !declined.CanSelectConstruction(id) &&
                !declined.OpenWaterTowerRewards(ready), "cancel returns to the manor with no item in storage");
            // One legacy copy already existed before this round.
            ((IDictionary<int, int>)game.GiftInventory)[id] = 1;
            game = Reload(game, ready);
        }
        Check(game.ClaimWaterTowerRewards(ready) && !game.ClaimWaterTowerRewards(ready) &&
            game.GetWaterTower(ready) is { HarvestCount:1, Water:0, CountingDown:false }, "one atomic claim");
        if (expected.Length == 3)
        {
            game = Reload(game,ready);
            Check(game.CouponCount(expected[0].Id) == expected[0].Count && game.CouponCount(expected[1].Id) == expected[1].Count &&
                game.BonusCurrency == shells + 10 && !game.ClaimWaterTowerRewards(ready), "two gem accounts and shell wallet survive reload exactly once");
        }
        else
        {
            int id = expected[0].Id;
            int coins = game.Coins;
            Check(game.WaterTowerDraftId == id && game.InventoryCount(id) == 1 &&
                game.PlaceConstruction(PrizeSite,ready) && game.WaterTowerDraftId == 0, "direct map placement");
            game = Reload(game,ready);
            Check(game.GetStructureId(PrizeSite) == id && game.InventoryCount(id) == 1 && game.Coins == coins &&
                game.BonusCurrency == shells && game.CanSelectConstruction(id), "settled placement preserves the legacy copy and both wallets");
        }
        if (wanted == 0)
        {
            var tomorrow = purchase.AddDays(1);
            Check(game.WaterNpcTower("silt",tomorrow) && game.WaterNpcTower("lele",tomorrow) &&
                game.OpenWaterTowerRewards(tomorrow.AddHours(1)), "the tower produces again on the following day");
            game = Reload(game,tomorrow.AddHours(1));
            Check(game.DiscardWaterTowerRewards(tomorrow.AddHours(1)) &&
                game.GetWaterTower(tomorrow.AddHours(1)) is { HarvestCount:2, CountingDown:false, Water:0 },
                "second round finishes independently after reload");
        }
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
