namespace MoleWorld.Simulation;

public enum BuildingUpgradeLock { None, Unavailable, EngineeringRoom, Coins, Shells }
public readonly record struct BuildingUpgradeOffer(int Grade, int Price, bool UsesShells, BuildingUpgradeLock Lock);
public enum HouseRemodelLock { None, Level, Coins, Shells, Unavailable }
public readonly record struct HouseRemodelOffer(int Price, bool UsesShells, int RequiredLevel, HouseRemodelLock Lock, bool LeavesPremiumDesign);

public sealed partial class FarmGame
{
    public const int EngineeringRoomId = 13001;
    public event Action<Tile, HouseRemodelOffer, int>? HouseRemodeled;

    public BuildingUpgradeOffer GetBuildingUpgradeOffer(Tile site)
    {
        site = ResolveSite(site);
        int grade = GetUpgradeLevel(site);
        if (GetLand(site) != LandStage.Ready || grade is < 0 or > 1)
            return new(grade, 0, false, BuildingUpgradeLock.Unavailable);
        CatalogItem item = Item(GetStructureId(site));
        bool shells = grade == 1;
        int price = item.Field(shells ? "update_cost2" : "update_cost1");
        if (price <= 0) return new(grade, 0, shells, BuildingUpgradeLock.Unavailable);
        // BuildingView.onButtonUpgradeSelected queries the finished-object count (type 1).
        var reason = OwnedCount(EngineeringRoomId) == 0 ? BuildingUpgradeLock.EngineeringRoom :
            shells && BonusCurrency < price ? BuildingUpgradeLock.Shells :
            !shells && Coins < price ? BuildingUpgradeLock.Coins : BuildingUpgradeLock.None;
        return new(grade, price, shells, reason);
    }

    public IReadOnlyList<CatalogItem> HouseRemodelOptions(Tile site)
    {
        site = ResolveSite(site);
        int current = GetStructureId(site);
        if (GetLand(site) != LandStage.Ready || ManorCatalog.Default.FindItem(current)?.Type != 5) return [];
        // parseObjectData builds roomsIds from type 5. The native selector excludes two IDs and its current design.
        return ManorCatalog.Default.Items.Where(i => i.Type == 5 && i.Id != current && i.Id is not (5009 or 60004))
            .OrderBy(i => i.Level).ThenBy(i => i.Id).ToArray();
    }

    public HouseRemodelOffer GetHouseRemodelOffer(Tile site, int designId)
    {
        site = ResolveSite(site);
        int current = GetStructureId(site);
        if (GetLand(site) != LandStage.Ready || designId == current || designId is 5009 or 60004 ||
            ManorCatalog.Default.FindItem(current) is not { Type: 5 } house ||
            ManorCatalog.Default.FindItem(designId) is not { Type: 5 } design)
            return new(0, false, 0, HouseRemodelLock.Unavailable, false);
        bool shells = IsPremiumDesign(design);
        int price = design.Field("affect_type");
        var reason = !shells && Level < design.Level ? HouseRemodelLock.Level :
            shells && BonusCurrency < price ? HouseRemodelLock.Shells :
            !shells && Coins < price ? HouseRemodelLock.Coins : HouseRemodelLock.None;
        return new(price, shells, shells ? 0 : design.Level, reason, !shells && IsPremiumDesign(house));
    }

    private static bool IsPremiumDesign(CatalogItem design) => design.ShopType == 0 || design.Field("affect_type") <= 498;

    public bool RemodelHouse(Tile site, int designId, DateTimeOffset now)
    {
        Observe(now);
        site = ResolveSite(site);
        var offer = GetHouseRemodelOffer(site, designId);
        if (offer.Lock != HouseRemodelLock.None) return false;
        var old = Item(GetStructureId(site));
        bool flipped = IsFlipped(site);
        foreach (Tile cell in Map.Footprint(site, old, flipped))
            if (occupied.TryGetValue(cell, out Tile owner) && owner == site) occupied.Remove(cell);
        structureKinds[site] = designId;
        Occupy(site, designId);
        if (offer.UsesShells) BonusCurrency -= offer.Price;
        else Coins -= offer.Price;
        int experience = BoostedExperience(200);
        Experience = AddReward(Experience, experience);
        RecordQuestAction("req_building", designId);
        RecordQuestAction("req_own", designId);
        RecordDailyAction("build", designId);
        Status = FormatMessage($"房屋已改建为{Item(designId).Name}");
        Revision++;
        HouseRemodeled?.Invoke(site, offer, experience);
        return true;
    }
}
