using MoleWorld.Client.Residents;
using MoleWorld.Simulation;

namespace MoleWorld.Client;

internal sealed partial class ManorStore
{
    private enum OrderLock { None, RequiredObject, Owned, Level, Worker, Beans, Shells, NextHouseLevel, HouseLimit, ConfirmExchange }
    private (OrderLock Reason, CatalogItem Item)? merchandisePrompt;

    private static OrderLock MerchandiseLock(FarmGame game, CatalogItem item)
    {
        if (item.ShopType == 3 && item.Type == 25)
            return game.BonusCurrency < item.CostVipGold ? OrderLock.Shells : OrderLock.None;
        if (!item.HasPrice || !item.IsStructure && item.Field("limit_count") <= 0 ||
            item.ShopType is not (1 or 2) && item.Id != FarmGame.WaterTowerId && RetailGroup(item.Id) == null)
            return OrderLock.None;
        int required = item.Field("req_id");
        if (required > 0 && game.OwnedCount(required) == 0) return OrderLock.RequiredObject;
        if (game.AtConstructionLimit(item)) return OrderLock.Owned;
        if (game.Level < item.OfflineLevel) return OrderLock.Level;
        if (item.Field("need_worker") > game.AvailableResidentCount) return OrderLock.Worker;
        if (game.Coins < item.CostGold) return OrderLock.Beans;
        if (game.BonusCurrency < item.CostVipGold) return OrderLock.Shells;
        if (!game.ReachedHouseLimit(item)) return OrderLock.None;
        return ManorCatalog.Default.LevelPercent(game.Experience).HasValue ? OrderLock.NextHouseLevel : OrderLock.HouseLimit;
    }

    private string? MerchandiseLockText(OrderLock reason, CatalogItem item, FarmGame game, bool message)
    {
        if (reason == OrderLock.None) return null;
        art ??= new(assets);
        string key = reason switch
        {
            OrderLock.RequiredObject => message ? "NO_REQUIRE_MESSAGE" : "NO_REQUIRE_ID",
            OrderLock.Owned when !message => item.Field("limit_count") > 1 ? "EXCEED_MAX_ROOMS" : "ALREADY_PLACED",
            OrderLock.Owned => item.Id == FarmGame.HighlandStepsId ? "ALREADY_PLACED_MESSAGE_STEP" : "ALREADY_PLACED_MESSAGE",
            OrderLock.Level => message ? "REQUIRES_LEVEL_CROP" : "REQUIRES_LEVEL",
            OrderLock.Worker => message ? "NO_IDLE_FARMER_MESSAGE" : "NO_IDLE_FARMER",
            OrderLock.Beans => message ? "NO_GOLD_CONTENT" : "NO_GOLD_TITLE",
            OrderLock.Shells => message ? "NO_VIPGOLD_MESSAGE" : "NO_VIPGOLD_TITLE",
            OrderLock.NextHouseLevel => message ? "REQUIRES_LEVEL_NEXT" : "NEED_NEXT_LEVEL",
            OrderLock.HouseLimit => message ? "EXCEED_MAX_ROOMS_MESSAGE" : "EXCEED_MAX_ROOMS",
            _ => throw new ArgumentOutOfRangeException(nameof(reason))
        };
        string subject = reason == OrderLock.RequiredObject ? ManorCatalog.Default.FindItem(item.Field("req_id"))?.Name ?? item.Name : item.Name;
        int level = reason == OrderLock.NextHouseLevel ? game.Level + 1 : item.OfflineLevel;
        return art.LockText[key].Replace("%@", subject).Replace("%d", level.ToString());
    }

    private string? MerchandiseShelfLockText(OrderLock reason, CatalogItem item, FarmGame game)
    {
        if (reason != OrderLock.Level) return MerchandiseLockText(reason, item, game, message: false);
        var (label, required) = game.Level < item.Level
            ? ("REQUIRES_LEVEL", item.Level)
            : ("REQUIRES_VIP_LEVEL", item.ClubTier);
        return art!.LockText[label].Replace("%d", required.ToString());
    }

    private void ShowMerchandisePrompt(OrderLock reason, CatalogItem item, FarmGame game)
    {
        merchandisePrompt = (reason, item);
        if (reason == OrderLock.ConfirmExchange)
        {
            purchaseDialog = ResidentMessageBox.ForShellPurchase(item, game.BonusCurrency);
            return;
        }
        string body = MerchandiseLockText(reason, item, game, message: true)!;
        purchaseDialog = reason is OrderLock.Beans or OrderLock.Shells or OrderLock.RequiredObject or OrderLock.Worker
            ? ResidentMessageBox.Confirm(body) : ResidentMessageBox.Notice(body);
    }

    private bool AnswerMerchandisePrompt(bool confirmed, FarmGame game)
    {
        var (reason, item) = merchandisePrompt!.Value;
        merchandisePrompt = null;
        purchaseDialog = null;
        playSound(confirmed ? 37 : 38);
        if (!confirmed) return false;
        switch (reason)
        {
            case OrderLock.ConfirmExchange:
                if (!game.ExchangeShells(item.Id)) { ShowMerchandisePrompt(OrderLock.Shells, item, game); return false; }
                ExchangedBundle = item;
                return true;
            case OrderLock.Beans: SetGroup(game, 4); break;
            case OrderLock.Shells: Destination = Exit.LevelGifts; return true;
            case OrderLock.RequiredObject: OpenQuestItem(game, item.Field("req_id")); break;
            case OrderLock.Worker: OpenQuestItem(game, 19001); break;
        }
        return false;
    }
}
