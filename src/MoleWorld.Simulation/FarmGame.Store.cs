namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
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
