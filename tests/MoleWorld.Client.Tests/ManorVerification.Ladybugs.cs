using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool LadybugSession { get; init; }

    private IEnumerable<bool> VerifyLadybugs()
    {
        const int ladybug = 14215, spottedLadybug = 14501, shelfGroup = 8, beanCost = 15000;
        const int placementXp = 2360, outputXp = 11, interval = 60, level35Xp = 5674250;
        const string saveKey = "manor/home.bin";
        testTime = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(fixture, coins: 30000, experience: level35Xp - 1, shells: 80);
        Require(fixture.Level == 34 && !fixture.CanSelectConstruction(ladybug) && fixture.CanSelectConstruction(spottedLadybug),
            "at level 34 the ordinary ladybug is level-locked and the spotted one can be bought with shells");
        SetFixtureBalance(fixture, experience: level35Xp);
        Require(fixture.Level == 35 && fixture.CanSelectConstruction(ladybug), "the ordinary ladybug unlocks at level 35");
        var shelf = ManorStore.Merchandise(fixture, shelfGroup).Where(item => item.Id is ladybug or spottedLadybug).ToArray();
        Require(shelf.Length == 2 && shelf.Any(item => item is
                    { Id: ladybug, Name: "瓢虫", Level: 35, CostGold: beanCost, CostVipGold: 0, RewardExperience: 2000 }) &&
                shelf.Any(item => item is
                    { Id: spottedLadybug, Name: "七星瓢虫", Level: 1, CostGold: 0, CostVipGold: 80, RewardExperience: 800 }) &&
                shelf.All(item => ManorStore.RetailGroup(item.Id) == shelfGroup &&
                    item is { Type: 14, BuildSeconds: 0, SizeX: 2, SizeY: 2 } &&
                    item.Field("use_cool_down") == interval && item.Field("update_out_exp") == 10),
            "both ladybugs appear once on the decoration shelf with their original prices, footprint and one-minute XP output");
        foreach (var (id, wingHeight) in new[] { (ladybug, 36), (spottedLadybug, 34) })
        {
            Require(art.Catalog.World(id) is { Source: { Width: 90, Height: 84 } } &&
                art.Catalog.Icon(id) == art.Catalog.World(id) &&
                art.Catalog.Variant(id, 1) is { Source: { Width: 32, Height: 28 } } &&
                art.Catalog.Variant(id, 2) is { Source: { Width: 40 } flap } && flap.Height == wingHeight &&
                art.Catalog.Variant(id, 3) is { Source: { Width: 40 } spread } && spread.Height == wingHeight,
                $"{id} has the original body, perched bug and two wing frames");
        }

        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        SetFixtureBalance(fixture, coins: 30000, experience: level35Xp, shells: 80);
        Storage!.UserData.Write(saveKey, fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.Level == 35, "open an isolated daylight estate at level 35");
        frameClockPaused = true;

        var before = (Game.Coins, Game.BonusCurrency, Game.Experience);
        Tap(new(946, 711)); yield return true;
        SelectStoreItem(ladybug); yield return true;
        void MatchShopWing(int number, string screenshot)
        {
            var wing = art.Catalog.Variant(ladybug, number)!.Value;
            MatchScreenArt(Capture(screenshot), wing.Id, 157 - wing.Source.Width / 2,
                453 - wing.Source.Height / 2, 5, wing.Source);
        }
        base.OnUpdate(TimeSpan.FromSeconds(.05)); yield return true;
        MatchShopWing(3, "01-ladybug-shop-wings");
        base.OnUpdate(TimeSpan.FromSeconds(.55)); yield return true;
        MatchShopWing(1, "01-ladybug-shop-rest");
        Tap(new(266, 683)); yield return true;
        Require(InManor && EditingObject && Game.SelectedConstructionId == ladybug &&
            (Game.Coins, Game.BonusCurrency, Game.Experience) == before, "the shop opens a placement preview before charging");
        Tile site = (from x in Enumerable.Range(0, scene.Map.Width) from y in Enumerable.Range(0, scene.Map.Height)
                     let tile = new Tile(x, y)
                     let screen = ToScreen(tile)
                     where screen.X is > 280 and < 780 && screen.Y is > 330 and < 600 &&
                           Game.CanPreviewPlacement(null, tile, ladybug, false, false)
                     orderby Vector2.DistanceSquared(screen, new Vector2(510, 480))
                     select tile).First();
        PlaceOnMap(site); yield return true;
        Require(Game.GetStructureId(site) == ladybug && Game.GetLand(site) == LandStage.Ready &&
            Game.Coins == before.Coins - beanCost && Game.BonusCurrency == before.BonusCurrency &&
            Game.Experience == before.Experience + placementXp && Game.IsProductionReady(site, CurrentTime),
            "placing the ordinary ladybug charges 15000 beans, awards membership-adjusted placement XP and makes its first output ready");

        var foot = ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
        var perch = new Vector2(MathF.Round(foot.X - 45) + 45, MathF.Round(foot.Y - 84) + 42);
        var stand = art.Catalog.Variant(ladybug, 1)!.Value;
        void MatchPerch(int[] frame) => MatchScreenArt(frame, stand.Id,
            (int)MathF.Round(perch.X - stand.Source.Width / 2f), (int)MathF.Round(perch.Y - stand.Source.Height / 2f), 6, stand.Source);
        void ClaimFlag(string screenshot)
        {
            Rect flag = ProductionFlagAt(site);
            MatchScreenArt(Capture(screenshot), "HudExperience", flag.X, flag.Y, 8);
            var balance = (Game.Coins, Game.BonusCurrency, Game.Experience);
            Tap(new(flag.X + flag.Width / 2f, flag.Y + flag.Height / 2f));
            Require((Game.Coins, Game.BonusCurrency, Game.Experience) == (balance.Coins, balance.BonusCurrency, balance.Experience + outputXp) &&
                Game.GetProduction(site, CurrentTime) is { RemainingSeconds: interval, Experience: outputXp, Coins: 0 } &&
                LadybugFlightAt(site) == null, "the flag pays the XP once, restarts the one-minute cooldown and leaves the bug perched");
        }

        base.OnUpdate(TimeSpan.FromSeconds(3.1)); yield return true;
        MatchPerch(Capture("02-ladybug-perched"));
        ClaimFlag("03-ladybug-first-flag"); yield return true;
        var outputPaid = (Game.Coins, Game.BonusCurrency, Game.Experience);
        var camera = ManorCameraReference();
        Tap(perch); yield return true;
        var flight = LadybugFlightAt(site);
        Require(flight.HasValue && flight.Value.Ends - flight.Value.Start is > 7 and < 7.1,
            "clicking the perched ladybug starts its original seven-second flight during cooldown");
        base.OnUpdate(TimeSpan.FromSeconds(.6)); yield return true;
        Capture("04-ladybug-in-flight");
        Tap(perch); yield return true;
        Require(LadybugFlightAt(site) == flight && ManorCameraReference() == camera &&
            outputPaid == (Game.Coins, Game.BonusCurrency, Game.Experience),
            "clicking the body again in flight preserves the first deadline, camera and balances");
        double duration = flight!.Value.Ends - flight.Value.Start;
        // During descent the sprite faces the other way. Sample at exactly 48 pixels above its perch.
        double descending = duration - 1 - 48d / 20;
        base.OnUpdate(TimeSpan.FromSeconds(descending - .6)); yield return true;
        int descendingFrame = (int)(descending * 24) % 3 == 1 ? 3 : 2;
        var wing = art.Catalog.Variant(ladybug, descendingFrame)!.Value;
        MatchScreenArt(Capture("04-ladybug-descending"), wing.Id, (int)perch.X - wing.Source.Width / 2,
            (int)perch.Y - 48 - wing.Source.Height / 2, 6, wing.Source, mirrored: true);
        base.OnUpdate(TimeSpan.FromSeconds(duration - descending - .05)); yield return true;
        Require(LadybugFlightAt(site) == flight, "the ladybug is still finishing its flight just before the deadline");
        base.OnUpdate(TimeSpan.FromSeconds(.55)); yield return true;
        Require(LadybugFlightAt(site) == null && Game.GetStructureId(site) == ladybug &&
            Game.GetProduction(site, CurrentTime)?.RemainingSeconds == interval, "the flight ends naturally on the same perch without changing the output timer");
        MatchPerch(Capture("05-ladybug-back-on-perch"));

        testTime = testTime.AddSeconds(interval).AddMilliseconds(-1);
        base.OnUpdate(TimeSpan.Zero); yield return true;
        Require(!Game.IsProductionReady(site, CurrentTime) && Game.GetProduction(site, CurrentTime)?.RemainingMilliseconds == 1,
            "the second XP flag is still cooling down one millisecond before its deadline");
        testTime = testTime.AddMilliseconds(1);
        base.OnUpdate(TimeSpan.Zero); yield return true;
        Require(Game.IsProductionReady(site, CurrentTime), "the second flag is available exactly one minute after collection");
        ClaimFlag("06-ladybug-second-flag"); yield return true;

        var finalBalance = (Game.Coins, Game.BonusCurrency, Game.Experience);
        Key(KeyCode.Escape); yield return true;
        Require(!InManor, "return to the title screen after collecting the second flag");
        Require(Storage.UserData.Read(saveKey) is { } bytes && FarmGame.TryLoad(scene.Map, bytes, CurrentTime, out var restored) &&
            restored.GetStructureId(site) == ladybug && restored.GetProduction(site, CurrentTime) is { RemainingSeconds: interval } &&
            finalBalance == (restored.Coins, restored.BonusCurrency, restored.Experience), "the actual save preserves the ladybug, payout and cooldown");
        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.GetStructureId(site) == ladybug && LadybugFlightAt(site) == null &&
            Game.GetProduction(site, CurrentTime) is { RemainingSeconds: interval } &&
            finalBalance == (Game.Coins, Game.BonusCurrency, Game.Experience), "re-enter with the same ladybug at rest and its second reward banked");
        base.OnUpdate(TimeSpan.FromSeconds(.6)); yield return true;
        MatchPerch(Capture("07-ladybug-reentered"));
        Console.WriteLine($"Ladybugs: original shop rows 14215 and 14501, {duration:F3}s flight at {site}, two flag claims of {outputXp} XP and a one-minute cooldown restored from disk.");
    }
}
