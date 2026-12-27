namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // VillageMenuLayer.canBuyMultiple: (0x6430c) runs after the previous placement was paid for.
    public bool CanBuyAnother(int id)
    {
        if (!CanSelectConstruction(id) || IsCrossing(id) ||
            id is MermaidId or WaterTowerId or MiningPickId or 17110 or >= 14953 and <= 14955) return false;
        var item = Item(id);
        if (!Eligible(item) || Coins < item.CostGold || item.CostVipGold > 0) return false;
        if (IsSeedBed(id)) return !AtSeedBedLimit && AvailableResidentCount >= 2;
        if (id is >= 17101 and <= 17104) return true;
        return item.BuildSeconds <= 1 && item.Field("need_farmer_to_build") == 0 && item.Field("limit_count") == 0;
    }

    // Local grants are independent of daily stamps, achievements and VIP eligibility.
    // Return the actual credit so a nearly full wallet never reports a larger reward.
    public int ClaimFreeShells(int count)
    {
        if (count <= 0) return 0;
        int before = BonusCurrency;
        BonusCurrency = AddReward(before, count);
        if (BonusCurrency != before) Revision++;
        return BonusCurrency - before;
    }

    public bool ExchangeShells(int bundleId)
    {
        if (ManorCatalog.Default.FindItem(bundleId) is not { ShopType: 3, Type: 25, CostVipGold: > 0, RewardGold: > 0 } bundle)
            return false;
        if (!Pay(bundle)) return false;
        Coins = AddReward(Coins, bundle.RewardGold);
        Status = FormatMessage($"获得 {bundle.RewardGold} 摩尔豆");
        Revision++;
        return true;
    }
}
