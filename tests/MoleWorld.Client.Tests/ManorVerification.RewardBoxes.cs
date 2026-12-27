using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine.Input;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool RewardBoxSession { get; init; }

    private IEnumerable<bool> VerifyRewardBoxes()
    {
        const int lele = 14905, kula = 14906;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        var gifts = (IDictionary<int, int>)fixture.GiftInventory;
        gifts[lele] = gifts[kula] = 1;
        Storage.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        Tap(new(512, 686));
        yield return true;
        if (InCampaign || InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.InventoryCount(lele) == 1 && Game.InventoryCount(kula) == 1,
            "delivered historic gifts load without a sale");
        Tile Place(int id, float center)
        {
            var site = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height)
                        let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, id, false, false)
                        orderby Vector2.DistanceSquared(ToScreen(tile), new(center, 442))
                        select tile).First();
            Require(Game.SelectConstruction(id) && Game.PlaceConstruction(site, CurrentTime) &&
                Game.GetProduction(site, CurrentTime) is { RemainingSeconds: 21600 }, "stock placement starts the box clock");
            return site;
        }
        var left = Place(lele, 374);
        var right = Place(kula, 650);
        var earned = new List<(Tile Tile, int Coupon)>();
        Game.CouponHarvested += (tile, coupon) => earned.Add((tile, coupon));
        Vector2 Body(Tile site) => ToScreen(site) + scene.BedFoot(site) - scene.Center(site) - new Vector2(0, 28);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Capture("boxes-cooling");
        Tap(Body(left));
        Require(PlacedInteractionPlayback(left) != null && earned.Count == 0, "box opens without a crystal during cooldown");
        for (int i = 0; i < 50; ++i) base.OnUpdate(TimeSpan.FromSeconds(.1));
        testTime = testTime.AddHours(6);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        var frame = Capture("boxes-ready");
        var flag = ProductionFlagAt(left);
        MatchScreenArt(frame, "HudExperience", flag.X, flag.Y, 8);
        var other = ProductionFlagAt(right);
        MatchScreenArt(frame, "HudExperience", other.X, other.Y, 8);
        int coins = Game.Coins, xp = Game.Experience;
        Tap(new(flag.X + flag.Width * .5f, flag.Y + flag.Height * .5f));
        Require(PlacedInteractionPlayback(left) != null && earned.Count == 1 && earned[0].Tile == left &&
            earned[0].Coupon is 100005 or 100006 or 100011, "ready flag runs the Lele box touch handler");
        if (Audio != null) Require(PlayingFarmSound("FarmObjectTouch_SOUND_115"), "flag triggers the source box sound");
        Tap(Body(right));
        Require(PlacedInteractionPlayback(right) != null && earned.Count == 2 && earned[1].Tile == right &&
            earned[1].Coupon is 100002 or 100009 or 100013, "body runs Kula's distinct roll");
        Tap(Body(right));
        base.OnUpdate(TimeSpan.FromSeconds(.25));
        yield return true;
        Capture("boxes-touched");
        Require(earned.Count == 2 && Game.Coins == coins && Game.Experience == xp && !EditingObject &&
            !Game.IsProductionReady(left, CurrentTime) && !Game.IsProductionReady(right, CurrentTime),
            "two drops with no duplicates or ordinary payouts");
        var save = Storage.UserData.Read("manor/home.bin")!;
        Require(FarmGame.TryLoad(scene.Map, save, testTime.AddHours(5), out var saved) &&
            saved.GetProduction(left, testTime.AddHours(5)) is { RemainingSeconds: 3600 } &&
            earned.All(drop => saved.CouponCount(drop.Coupon) == 1), "both touch routes saved their crystals and cooldown");
    }
}
