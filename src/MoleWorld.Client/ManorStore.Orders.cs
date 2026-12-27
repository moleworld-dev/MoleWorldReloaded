using MoleWorld.Client.Residents;
using MoleWorld.Simulation;

namespace MoleWorld.Client;

internal enum OrderLock
{
    None, RequiredObject, Owned, Level, Membership, Worker, Beans, Shells, SeedBedLimit,
    NextHouseLevel, HouseLimit, ResidentLimit, WestBank, ActiveBoost, ConfirmPurchase, RestaurantLevel
}

internal sealed partial class ManorStore
{
    private (OrderLock Reason, CatalogItem Item)? merchandisePrompt;

    private static OrderLock MerchandiseLock(FarmGame game, CatalogItem item, DateTimeOffset time)
    {
        if (!item.HasPrice || item.ShopType is not (1 or 2 or 3) && item.Id != FarmGame.WaterTowerId && RetailGroup(item.Id) == null)
            return OrderLock.None;
        int required = item.Field("req_id");
        if (required > 0 && game.OwnedCount(required) == 0) return OrderLock.RequiredObject;
        if (item.Type == 19 && game.AtRecruitmentLimit) return OrderLock.ResidentLimit;
        if (item.Type == 28 && game.GetActiveBoostCard(item.RewardExperience > 0, time) != 0) return OrderLock.ActiveBoost;
        if (game.AtConstructionLimit(item)) return OrderLock.Owned;
        if (game.Level < item.Level) return OrderLock.Level;
        if (game.Level < item.OfflineLevel) return OrderLock.Membership;
        if (game.NeedsBuilder(item)) return OrderLock.Worker;
        if (game.Coins < item.CostGold) return OrderLock.Beans;
        if (game.BonusCurrency < item.CostVipGold) return OrderLock.Shells;
        if (FarmGame.IsSeedBed(item.Id) && game.AtSeedBedLimit) return OrderLock.SeedBedLimit;
        if (!game.ReachedHouseLimit(item)) return OrderLock.None;
        return ManorCatalog.Default.LevelPercent(game.Experience).HasValue ? OrderLock.NextHouseLevel : OrderLock.HouseLimit;
    }

    private string? MerchandiseLockText(OrderLock reason, CatalogItem item, FarmGame game, bool message)
    {
        if (reason == OrderLock.None) return null;
        if (reason == OrderLock.ResidentLimit)
            return assets.Strings("ResidentMessages")[message ? "EXCEED_MAX_WORKERS_MESSAGE" : "EXCEED_MAX_WORKERS"];
        art ??= new(assets);
        string subject = reason == OrderLock.RequiredObject ? ManorCatalog.Default.FindItem(item.Field("req_id"))?.Name ?? item.Name : item.Name;
        int level = reason switch
        {
            OrderLock.NextHouseLevel => game.Level + 1,
            OrderLock.Membership => item.ClubTier,
            _ => item.Level
        };
        return art.LockLabel(reason, subject, level, message, item.Field("limit_count"), item.Id == FarmGame.HighlandStepsId);
    }

    private void ShowMerchandisePrompt(OrderLock reason, CatalogItem item, FarmGame game)
    {
        merchandisePrompt = (reason, item);
        if (reason == OrderLock.ConfirmPurchase)
        {
            purchaseDialog = ResidentMessageBox.ForShellPurchase(item);
            return;
        }
        string body = MerchandiseLockText(reason, item, game, message: true)!;
        purchaseDialog = reason is OrderLock.Beans or OrderLock.Shells or OrderLock.RequiredObject or OrderLock.Worker
            or OrderLock.Membership or OrderLock.SeedBedLimit or OrderLock.NextHouseLevel
            ? ResidentMessageBox.Confirm(body) : ResidentMessageBox.Notice(body);
    }

    private bool ResolvePurchase(bool confirmed, FarmGame game, DateTimeOffset time)
    {
        var prompt = merchandisePrompt;
        merchandisePrompt = null;
        purchaseDialog = null;
        playSound(confirmed || prompt == null ? 37 : 38);
        if (!confirmed || prompt == null) return false;
        var (reason, item) = prompt.Value;
        switch (reason)
        {
            case OrderLock.ConfirmPurchase:
                if (MerchandiseLock(game, item, time) is not OrderLock.None and var locked)
                {
                    ShowMerchandisePrompt(locked, item, game);
                    return false;
                }
                return PurchaseInstantItem(game, item, time);
            case OrderLock.Beans: SetGroup(game, 4); break;
            case OrderLock.Shells or OrderLock.Membership or OrderLock.SeedBedLimit or OrderLock.NextHouseLevel:
                OpenShellStore(game);
                break;
            case OrderLock.RequiredObject: OpenQuestItem(game, item.Field("req_id")); break;
            case OrderLock.Worker: OpenQuestItem(game, 19001); break;
        }
        return false;
    }
}
