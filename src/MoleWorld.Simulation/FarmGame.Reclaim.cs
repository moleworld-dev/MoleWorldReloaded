namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // JunkShopLayer.resetGoodsDic removes objects with no purchase price. Residential buildings
    // belong to HouseRecycler, a separate inventory. The normal manor always pays out in coins.
    public bool HasReclaimableGoods => storedStructures.Exists(row => ReclaimUnitPrice(row.Id) > 0);

    public IReadOnlyDictionary<int, int> ReclaimableGoods() => WarehouseContents(GoodsWarehouseId)
        .Where(row => ReclaimUnitPrice(row.Id) > 0)
        .GroupBy(row => row.Id).ToDictionary(rows => rows.Key, rows => rows.Sum(row => row.Count));

    public static int ReclaimUnitPrice(int id)
    {
        if (ManorCatalog.Default.FindItem(id) is not {} item || item.Type == 5) return 0;
        if (item.CostGold > 0) return Math.Max(1, (int)(item.CostGold * .3f));
        return item.CostVipGold > 0 ? (int)Math.Min(int.MaxValue,(long)item.CostVipGold * 30) : 0;
    }

    public int SellStoredGoods(IReadOnlyDictionary<int, int> basket)
    {
        if (OwnedCount(GoodsWarehouseId) == 0 || basket.Count == 0) return 0;
        var available = ReclaimableGoods();
        long price = 0;
        foreach (var (id, quantity) in basket)
        {
            if (quantity < 1 || quantity > available.GetValueOrDefault(id)) return 0;
            price += (long)quantity * ReclaimUnitPrice(id);
        }
        if (price <= 0 || price > int.MaxValue - Coins) return 0;
        foreach (var (id, quantity) in basket)
        {
            int remaining = quantity;
            for (int index = 0; index < storedStructures.Count && remaining > 0;)
            {
                if (storedStructures[index].Id == id)
                {
                    storedStructures.RemoveAt(index);
                    remaining--;
                }
                else index++;
            }
        }
        Coins += (int)price;
        Revision++;
        return (int)price;
    }
}
