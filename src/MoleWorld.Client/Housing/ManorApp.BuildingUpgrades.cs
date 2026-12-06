using MoleWorld.Client.Residents;
using MoleWorld.Simulation;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private ResidentMessageBox? upgradeDialog;
    private Tile upgradeSite;
    private int upgradeBuilding;
    private BuildingUpgradeOffer upgradeOffer;

    private void OpenBuildingUpgrade(Tile site)
    {
        var offer = Game.GetBuildingUpgradeOffer(site);
        if (upgradeDialog != null || offer.Lock == BuildingUpgradeLock.Unavailable) return;
        PlayFarmSound(37);
        upgradeSite = Game.ResolveSite(site);
        upgradeBuilding = Game.GetStructureId(upgradeSite);
        upgradeOffer = offer;
        if (offer.Lock == BuildingUpgradeLock.None && !offer.UsesShells)
        {
            ApplyBuildingUpgrade();
            return;
        }
        string key = offer.Lock switch
        {
            BuildingUpgradeLock.EngineeringRoom => "NO_UPGRADE_ROOM",
            BuildingUpgradeLock.Coins => "NO_GOLD_CONTENT",
            BuildingUpgradeLock.Shells => "NO_VIPGOLD_CONTENT",
            _ => "USE_VIPGOLD_UPGRADE"
        };
        upgradeDialog = ResidentMessageBox.Confirm(RemodelMessage(key).Replace("%d", offer.Price.ToString()));
    }

    private void AnswerBuildingUpgrade(bool? answer)
    {
        if (!answer.HasValue) return;
        upgradeDialog = null;
        PlayFarmSound(answer.Value ? 37 : 38);
        if (!answer.Value || Game.GetStructureId(upgradeSite) != upgradeBuilding ||
            Game.GetBuildingUpgradeOffer(upgradeSite) != upgradeOffer) return;
        if (upgradeOffer.Lock == BuildingUpgradeLock.None) { ApplyBuildingUpgrade(); return; }
        if (editing) ToggleEdit();
        if (upgradeOffer.Lock == BuildingUpgradeLock.EngineeringRoom)
        {
            if (store.OpenQuestItem(Game, FarmGame.EngineeringRoomId)) page = Page.Shop;
        }
        else if (upgradeOffer.Lock == BuildingUpgradeLock.Coins) OpenBeanExchange();
        else OpenLevelGifts();
    }

    private void ApplyBuildingUpgrade()
    {
        if (!Game.UpgradeStructure(upgradeSite, CurrentTime)) return;
        ShowBuildingUpgradeFeedback(upgradeSite, upgradeOffer);
        if (editing) editHint = Game.Status;
        else page = Page.Manor;
        SaveProgress();
    }
}
