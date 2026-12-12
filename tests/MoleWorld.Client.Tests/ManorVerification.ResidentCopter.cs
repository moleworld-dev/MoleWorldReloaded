using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyResidentCopter()
    {
        const int representative = 17104, shelfGroup = 14, launchAction = 13, price = 10;
        var colors = Enumerable.Range(17101, 4).ToArray();
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var seed = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(seed, coins: 2000, experience: 1749, shells: 20);
        Require(seed.Level == 5 && colors.All(id => !seed.CanSelectConstruction(id)), "all four colors are locked at manor level five");
        SetFixtureBalance(seed, experience: 1750);
        var shelf = ManorStore.Merchandise(seed, shelfGroup).Where(item => colors.Contains(item.Id)).ToArray();
        Require(seed.Level == 6 && shelf.Select(item => item.Id).Order().SequenceEqual(colors) &&
            shelf.All(item => item is { CostGold: price, CostVipGold: 0, OfflineLevel: 6, HasPrice: true } &&
                ManorStore.RetailGroup(item.Id) == shelfGroup && seed.CanSelectConstruction(item.Id)),
            "the decoration shelf sells every color once for ten beans at manor level six");
        Require(colors.Select(id => art.Catalog.Icon(id)).Distinct().Count() == 4 &&
            colors.All(id => art.Catalog.Icon(id) == art.Catalog.World(id) &&
                new[] { "fly1", "fly2", "fly3" }.All(stage => art.Catalog.Stage(id, stage) != null)),
            "all four colors carry their own shop sprite and flight frames");

        SetFixtureBalance(seed, experience: 4_974_250);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 152);
        Require(seed.DispatchResidents(CurrentTime) && seed.AvailableResidentCount == 1, "leave one available manor resident");
        PrepareResidentCampaign();
        seed.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) seed.ReadAchievement(medal.Id);
        Storage.UserData.Write("manor/home.bin", seed.Save());
        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "open the isolated manor");
        frameClockPaused = true;

        int coins = Game.Coins, shells = Game.BonusCurrency, experience = Game.Experience;
        Tap(new(946, 711)); yield return true;
        SelectStoreItem(representative); yield return true;
        Capture("01-copter-shop");
        Tap(new(266, 683)); yield return true;
        Require(InManor && EditingObject && Game.SelectedConstructionId == representative, "buy the representative color through the decoration shelf");
        Tile site = (from x in Enumerable.Range(0, scene.Map.Width) from y in Enumerable.Range(0, scene.Map.Height)
                     let tile = new Tile(x, y)
                     let screen = ToScreen(tile)
                     where InMapView(screen) && Game.CanPreviewPlacement(null, tile, representative, false, false)
                     orderby Vector2.DistanceSquared(screen, new Vector2(510, 410))
                     select tile).First();
        PlaceOnMap(site); yield return true;
        Require(Game.GetStructureId(site) == representative && Game.Coins == coins - price && Game.BonusCurrency == shells &&
            Game.Experience == experience + 14, "purchase charges ten beans and awards the original placement XP with membership bonus");
        var paidBalances = (Game.Coins, Game.BonusCurrency, Game.Experience);
        var backCorner = scene.BedFoot(site) + new Vector2(0, -30);
        Require(Game.ResidentObjectCorner(site) is { } corner && scene.ActorFoot(corner) == backCorner,
            "the resident approaches the original back corner");
        PanManorTo(site, new(510, 390)); yield return true;
        // Let the floating purchase cost and XP clear the flag before the pixel comparison.
        for (int frame = 0; frame < 32; frame++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
        }
        Require(Game.IsCopterWaiting(site) && Game.AvailableResidentCount == 1 && !YaliFoodResidents.Any(worker => worker.Site == site),
            "the toy waits on the map until its flag is tapped");
        var ready = ProductionFlagAt(site);
        MatchScreenArt(Capture("02-copter-ready"), "Scenery_resident_dispatch", ready.X, ready.Y, 5);
        Tap(new(ready.X + ready.Width / 2, ready.Y + ready.Height / 2)); yield return true;
        Require(!Game.IsCopterWaiting(site) && Game.AvailableResidentCount == 0, "the flag dispatches one resident");

        int actionFrame = -1, takeoffFrame = -1;
        float highestLift = 0;
        bool inFlightCapture = false;
        for (int frame = 0; frame < 800; frame++)
        {
            testTime = testTime.AddMilliseconds(125);
            base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
            if (actionFrame < 0 && YaliFoodResidents.FirstOrDefault(worker => worker.Site == site) is { Action: launchAction } actor)
            {
                Require(actor.Position == backCorner && Game.AvailableResidentCount == 0 && Game.GetStructureId(site) == representative,
                    "the dispatched resident reaches the back corner and starts action 13 with the toy still in place");
                actionFrame = frame;
                Capture("02-copter-launch-action");
            }
            if (ResidentCopterLift(site) is float lift && lift > 0)
            {
                if (takeoffFrame < 0)
                {
                    Require(actionFrame >= 0 && (frame - actionFrame) * .125 is >= 1 and <= 1.25,
                        "the toy starts rising one second into the launch action");
                    takeoffFrame = frame;
                }
                Require(lift >= highestLift && Game.GetStructureId(site) == representative, "the toy rises and remains placed through its flight");
                highestLift = lift;
                if (!inFlightCapture && highestLift >= 120)
                {
                    var image = Capture("03-copter-in-flight");
                    Vector2 offset = ToScreen(site) - scene.Center(site);
                    MatchActorFrame(art, image, backCorner + offset, "Actor_mole_data", "Actor_mole", [launchAction]);
                    int motionFrame = ((frame - actionFrame - 8) * 3) % 4;
                    string stage = motionFrame switch { 0 => "fly1", 2 => "fly3", _ => "fly2" };
                    var rotor = art.Catalog.Stage(representative, stage)!.Value;
                    var foot = scene.BedFoot(site) + offset;
                    MatchScreenArt(image, rotor.Id, (int)MathF.Round(foot.X - rotor.Source.Width * .5f),
                        (int)MathF.Round(foot.Y - highestLift - rotor.Source.Height), 5, rotor.Source);
                    inFlightCapture = true;
                }
            }
            if (Game.GetStructureId(site) == 0 && Game.AvailableResidentCount == 1 && ResidentCopterLift(site) == null) break;
        }
        Require(takeoffFrame >= 0 && highestLift is >= 165 and <= 180 && ResidentCopterLift(site) == null &&
            Game.GetStructureId(site) == 0 && !Game.IsWalkBlocked(site) && Game.AvailableResidentCount == 1 &&
            !YaliFoodResidents.Any(worker => worker.Site == site) && paidBalances == (Game.Coins, Game.BonusCurrency, Game.Experience),
            "the finished flight consumes the toy, frees its tile and returns the resident without a second reward");
        byte[]? bytes = Storage.UserData.Read("manor/home.bin");
        Require(bytes != null && FarmGame.TryLoad(scene.Map, bytes, CurrentTime, out var restored) &&
            restored.GetStructureId(site) == 0 && restored.OwnedCount(representative) == 0 && restored.AvailableResidentCount == 1 &&
            paidBalances == (restored.Coins, restored.BonusCurrency, restored.Experience),
            "reloading the actual save preserves consumption and the original purchase payout");
        Capture("04-copter-consumed");
        Console.WriteLine($"Four colors at level 6 for {price} beans. {representative} waited for its flag, used action {launchAction}, rose {highestLift:F0}px and stayed consumed after reload.");
    }
}
