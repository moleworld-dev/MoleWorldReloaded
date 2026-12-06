using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private Tile? inspectedLumberMill;
    private readonly HashSet<Tile> affectedLumberSites = [];

    private void ResetLumberMillPresentation()
    {
        mapPromptClocks.Clear();
        inspectedLumberMill = null;
        affectedLumberSites.Clear();
    }

    private bool TryUseLumberMill(Tile site)
    {
        if (Game.GetStructureId(site) != FarmGame.LumberMillId || Game.GetLand(site) != LandStage.Ready) return false;
        if (Game.IsProductionReady(site, CurrentTime)) CollectFacilityOutput(site);
        else
        {
            PlayFarmSound(FarmGame.LumberMillId);
            inspectedLumberMill = site;
            affectedLumberSites.Clear();
            if (Game.GetProduction(site, CurrentTime) is {} output)
                foreach (var contributor in output.Contributors) affectedLumberSites.Add(contributor.Site);
            TryOpenBuildingInfo(site);
        }
        return true;
    }

    private void OnProductionCollected(Tile site, ProductionStatus output)
    {
        mapPromptClocks.Remove((site, MapPromptKind.Output));
        int coins = output.Coins, experience = output.Experience;
        foreach (var contributor in output.Contributors)
        {
            AddProductionAmounts(contributor.Site, contributor.Coins, contributor.Experience);
            coins -= contributor.Coins;
            experience -= contributor.Experience;
        }
        AddProductionAmounts(site, coins, experience);
    }

    private bool IsLumberContributorHighlighted(Tile site) => page == Page.BuildingInfo &&
        buildingInfoSite.HasValue && buildingInfoSite == inspectedLumberMill && affectedLumberSites.Contains(site);

    private void AddProductionAmounts(Tile site, int coins, int experience)
    {
        Vector2 origin = PropertyRewardOrigin(site);
        if (coins > 0) farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight), coins, "FieldGold", animationTime));
        if (experience > 0) farmAmounts.Add((origin, experience, "FieldXp", animationTime));
    }
}
