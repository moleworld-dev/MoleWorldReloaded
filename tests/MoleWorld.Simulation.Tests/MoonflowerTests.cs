using MoleWorld.Simulation;

internal static class MoonflowerTests
{
    private static readonly Tile Near = new(11, 9), Far = new(3, 14), House = new(10, 9);
    private static readonly FarmMap Map = new(34, 25, new(17, 20), [Near, Far, House]);
    private static readonly CatalogItem Moonflower = ManorCatalog.Default.FindItem(3112)!;
    private const int FlowerCrystal = 100014;

    internal static void Run()
    {
        var dawn = new DateTimeOffset(new DateTime(2026, 1, 15, 7, 0, 0, DateTimeKind.Local));
        var dusk = new DateTimeOffset(new DateTime(2026, 1, 15, 19, 0, 0, DateTimeKind.Local));
        CheckBoundary(dawn, 3113, 3112, 1298);
        CheckBoundary(dusk, 3112, 3113, 2596);
        CheckBatch(dusk);
        var atCap = Mature(dusk);
        Check(!atCap.NightEffectsEnabled && atCap.DisplayPlantId(Moonflower, dusk) == 3112 &&
            atCap.GetFlowerFrame(Far, dusk) == (3112, 4), "night option off keeps daytime flower at 19:00");
        atCap.ApplyIslandAccountChange(0, 0, int.MaxValue - atCap.Experience - 4);
        int awarded = -1;
        atCap.FlowerHarvested += (_, id, xp) => { Check(id == 3112, "day flower with night option off"); awarded = xp; };
        Check(atCap.FinishField(Far, dusk) && awarded == 4 && atCap.Experience == int.MaxValue &&
            atCap.InventoryCount(3112) == 1, "flower event reports actual credit at XP limit");
        var withered = FarmGame.CreateEstate(Map, dusk, [new(Far, 2001, 3112, 4, 86400+604800)]);
        withered.FlowerHarvested += (_,_,_) => throw new InvalidOperationException("a withered flower paid out");
        Check(withered.GetPlot(Far, dusk) == CropStage.Withered && withered.FinishField(Far, dusk) &&
            withered.InventoryCount(3112) == 0 && withered.Experience == 0, "clearing wilted flowers grants nothing");
    }

    private static FarmGame Mature(DateTimeOffset now)
    {
        var game = FarmGame.CreateEstate(Map, now, [new(Far, 2001, 3112, 4, 86400)]);
        game.ApplyIslandAccountChange(0, 10, 10_000_000);
        return game;
    }

    private static void CheckBoundary(DateTimeOffset transition, int previous, int actual, int expectedXp)
    {
        var previousInstant = transition.AddMilliseconds(-1);
        var game = Mature(previousInstant);
        game.NightEffectsEnabled = true;
        Check(game.GetFlowerFrame(Far,previousInstant) == (previous,4) && game.GetPlantId(Far) == 3112,
            "mature flower before local day/night boundary");
        Check(FarmGame.TryLoad(Map, game.Save(), transition.ToUniversalTime(), out game), "reload a mature flower across the boundary");
        // Night effects are a device preference. The host applies them again after opening a save.
        game.NightEffectsEnabled = true;
        var sameInstant = transition.ToOffset(TimeSpan.FromHours(3));
        Check(game.DisplayPlantId(Moonflower,sameInstant) == actual && game.GetFlowerFrame(Far,sameInstant) == (actual,4),
            "different input offset gives the same device-local flower");
        int count = 0, coins = game.Coins, before = game.Experience;
        game.FlowerHarvested += (tile, id, xp) =>
        {
            Check(tile == Far && id == actual && xp == expectedXp && game.InventoryCount(id) == 1 &&
                game.Experience == before + xp && game.CouponCount(FlowerCrystal) == 0, "flower and XP precede coupons");
            count++;
        };
        Check(game.FinishField(Far,sameInstant) && !game.FinishField(Far,sameInstant) && count == 1 &&
            game.Coins == coins && game.CouponCount(FlowerCrystal) == 1, "collect only once, flower plus general crystal");
        Check(FarmGame.TryLoad(Map,game.Save(),sameInstant,out game) && game.InventoryCount(actual) == 1 &&
            game.Experience == before+expectedXp && !game.FinishField(Far,sameInstant), "no reward replay after loading");
    }

    private static void CheckBatch(DateTimeOffset night)
    {
        var game = FarmGame.CreateEstate(Map, night, [new(House,FarmGame.FlowerHouseId,0,4,0),
            new(Near,2001,3112,4,86400), new(Far,2001,3112,4,86400)]);
        game.NightEffectsEnabled = true;
        game.ApplyIslandAccountChange(0, 10, 10_000_000);
        Check(game.BuyBoostCard(20201, night), "XP boost at collection time");
        int before = game.Experience, coins = game.Coins;
        var rewards = new Dictionary<Tile,int>();
        game.FlowerHarvested += (site,id,xp) => { Check(id == 3113, "night material on both beds"); rewards.Add(site,xp); };
        Check(game.HarvestAll(FarmGame.FlowerHouseId, night) == 2 && game.HarvestAll(FarmGame.FlowerHouseId,night) == 0 &&
            rewards[Near] == 3893 && rewards[Far] == 3115 && game.Experience == before + 3893 + 3115 &&
            game.Coins == coins && game.InventoryCount(3113) == 2 && game.CouponCount(FlowerCrystal) == 2,
            "batch rounds each flower separately: area, night, XP card, float32 membership");
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Moonflower: " + detail);
    }
}
