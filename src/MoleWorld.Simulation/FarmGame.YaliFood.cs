namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    // In the original, actor assignments are rebuilt from the food objects when the map loads.
    private readonly HashSet<Tile> residentFoodWorkers = [];

    public const int SnowballId = 17110, WaterBallId = 14953;
    public static bool IsResidentBall(int id) => id is SnowballId or WaterBallId;
    public static bool IsResidentCopter(int id) => id is >= 17101 and <= 17104;
    public static bool IsResidentToy(int id) => IsResidentBall(id) || IsResidentCopter(id);
    public const int WatermelonPeelId = 14971, CoolingShowerId = 14972, IceCreamCartId = 14977;
    public const int DandelionId = 14502, BlowingBubblesId = 14505;
    public static bool IsBlowingDecoration(int id) => id is DandelionId or BlowingBubblesId;
    public static bool IsResidentDecoration(int id) =>
        id is WatermelonPeelId or CoolingShowerId or IceCreamCartId || IsBlowingDecoration(id);
    public static bool UsesResidentFlag(int id) => IsResidentCopter(id) || IsResidentDecoration(id);

    public bool IsCopterWaiting(Tile site) =>
        IsResidentCopter(GetStructureId(site)) && land.Contains(site) && !residentFoodWorkers.Contains(site);

    // Actor.initConsumePosData selects a footprint vertex. Object.calcPoints
    // numbers them front, left, back and right, starting at the map's base tile.
    public Tile? ResidentObjectCorner(Tile site)
    {
        int id = GetStructureId(site);
        if (!IsResidentDecoration(id) && !IsResidentToy(id)) return null;
        var item = Item(id);
        bool flipped = IsFlipped(site);
        int right = flipped ? item.SizeX : item.SizeY;
        int left = flipped ? item.SizeY : item.SizeX;
        if (IsBlowingDecoration(id)) right = 0;
        else if (id == IceCreamCartId)
        {
            if (flipped) right = 0;
            else left = 0;
        }
        Tile corner = Map.FrontOf(site);
        for (int i = 0; i < right; i++) corner = FarmMap.Neighbor(corner, 1, -1);
        for (int i = 0; i < left; i++) corner = FarmMap.Neighbor(corner, -1, -1);
        return corner;
    }

    public Stack<Tile>? PathToResidentFood(Tile from, Tile site)
    {
        if (!land.Contains(site) || ManorCatalog.Default.FindItem(GetStructureId(site)) is not {} food ||
            !(food.IsResidentFood || IsResidentToy(food.Id) || IsResidentDecoration(food.Id)) ||
            !Map.Contains(from) || IsWalkBlocked(from)) return null;
        var search = new WalkSearch(Map, from, IsWalkBlocked);
        if (ResidentObjectCorner(site) is {} corner)
        {
            if (search.CanReach(corner)) return search.PathTo(corner);
            return search.TryApproach([corner], out Tile near, out _) ? search.PathTo(near) : null;
        }
        return search.TryApproach(Map.Footprint(site, food, IsFlipped(site)), out Tile edge, out _)
            ? search.PathTo(edge) : null;
    }

    public bool TryAssignResidentFoodWorker(Tile site, int expectedId)
    {
        if (AvailableResidentCount == 0 || GetStructureId(site) != expectedId || !land.Contains(site) ||
            !(IsResidentBall(expectedId) || ManorCatalog.Default.FindItem(expectedId) is { IsResidentFood: true }) ||
            !residentFoodWorkers.Add(site)) return false;
        Revision++;
        return true;
    }

    public bool TryThrowResidentBall(Tile site, int id) => IsResidentBall(id) && ConsumeResidentToy(site, id);

    public bool TryFinishCopterFlight(Tile site, int id) =>
        IsResidentCopter(id) && residentFoodWorkers.Contains(site) && ConsumeResidentToy(site, id);

    private bool ConsumeResidentToy(Tile site, int id)
    {
        if (!land.Contains(site) || GetStructureId(site) != id) return false;
        ReleaseSite(site, Item(id));
        Revision++;
        return true;
    }

    public bool TryCallResidentToDecoration(Tile site, DateTimeOffset now)
    {
        Observe(now);
        int item = GetStructureId(site);
        if (!land.Contains(site) || !UsesResidentFlag(item) || AvailableResidentCount == 0 ||
            !IsResidentCopter(item) && !IsProductionReady(site, now) || !residentFoodWorkers.Add(site)) return false;
        // OutputHanlder.onGifFlagTouched starts the cooldown when the call is accepted.
        if (IsResidentDecoration(item)) ranchCollection[site] = lastTime;
        Revision++;
        return true;
    }

    public void ReleaseResidentFoodWorker(Tile site)
    {
        if (residentFoodWorkers.Remove(site)) Revision++;
    }

    public bool TryEatResidentFood(Tile site, int expectedId, out int experience)
    {
        experience = 0;
        if (!residentFoodWorkers.Contains(site) || !land.Contains(site) || GetStructureId(site) != expectedId ||
            ManorCatalog.Default.FindItem(expectedId) is not { IsResidentFood: true } food) return false;
        residentFoodWorkers.Remove(site);
        ReleaseSite(site, food);
        experience = BoostedExperience(food.RewardExperience);
        Experience = AddReward(Experience, experience);
        Revision++;
        return true;
    }
}
