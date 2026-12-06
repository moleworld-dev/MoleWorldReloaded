using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal int HouseSmokeParticles(Tile site) => houseSmoke?.ParticleCount(site) ?? 0;

    private void ShowBuildingUpgradeFeedback(Tile site, BuildingUpgradeOffer offer)
    {
        houseSmoke?.Discard(site);
        var origin = PropertyRewardOrigin(site);
        farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight), -offer.Price,
            offer.UsesShells ? "FieldShell" : "FieldGold", animationTime));
        if (ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is { Type: 5, Id: not 60004 })
            farmAmounts.Add((origin + new Vector2(0, 2 * IpadUi.FontHeight), 1, "HudMole", animationTime));
    }
}
