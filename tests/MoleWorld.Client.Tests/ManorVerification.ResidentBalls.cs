using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyResidentBalls()
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var seed = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(seed, coins: 2000, experience: 4_974_250, shells: 20);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 152);
        Require(seed.DispatchResidents(CurrentTime) && seed.AvailableResidentCount == 1, "send two residents to work for a day");
        PrepareResidentCampaign();
        seed.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) seed.ReadAchievement(medal.Id);
        Storage.UserData.Write("manor/home.bin", seed.Save());
        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "open the empty isolated manor");
        frameClockPaused = true;
        int population = Game.AvailableResidentCount;
        var shelf = ManorStore.Merchandise(Game, 14);
        Require(shelf.Count(i => FarmGame.IsResidentBall(i.Id)) == 2, "both original toys are sold in decorations");
        foreach (var (id, far) in new[] { (FarmGame.WaterBallId, false), (FarmGame.WaterBallId, true), (FarmGame.SnowballId, false) })
        {
            var item = shelf.Single(i => i.Id == id);
            var actors = IdleResidentActors;
            var candidates = from x in Enumerable.Range(0, scene.Map.Width) from y in Enumerable.Range(0, scene.Map.Height)
                let tile = new Tile(x, y)
                where (!far || x is >= 70 and <= 113 && y is >= 11 and <= 29) &&
                    Game.CanPreviewPlacement(null, tile, id, false, false)
                let distance = actors.Min(a => Vector2.Distance(a.Position, scene.BedFoot(tile)))
                where distance > 45
                orderby far ? -distance : distance
                select tile;
            Tile site = candidates.First();
            int xp = Game.Experience, shells = Game.BonusCurrency, beans = Game.Coins;
            Require(Game.SelectConstruction(id) && Game.PlaceConstruction(site, CurrentTime), $"buy and place {id} at {site}");
            Require(Game.BonusCurrency == shells - item.CostVipGold && Game.Coins == beans - item.CostGold &&
                Game.Level >= 30 && Game.Experience == xp + (int)(item.RewardExperience * 1.18f),
                $"charge the table price and award placement XP including the level 30+ member bonus: XP {xp} to {Game.Experience}");
            xp = Game.Experience;
            PanManorTo(site, new(525, 410)); yield return true;
            string prefix = $"{id}-{(far ? "called" : "near")}";
            bool impact = false, called = false, thrown = false;
            int action = -1, pickupFrame = -1;
            for (int i = 0; i < 800; i++)
            {
                base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
                called |= YaliFoodResidents.Any(r => r.Site == site);
                var working = YaliFoodResidents.FirstOrDefault(r => r.Site == site);
                var wandering = ResidentRestActivity.FirstOrDefault(r => r.Site == site);
                if (!thrown && (working.Action ?? wandering.Action) is int pose)
                {
                    action = pose;
                    pickupFrame = i;
                    Require(Game.GetStructureId(site) == 0 && !Game.IsWalkBlocked(site) &&
                        Game.AvailableResidentCount == population - (called ? 1 : 0), "pickup frees the tile and accounts for the called worker");
                    var bytes = Storage.UserData.Read("manor/home.bin");
                    Require(bytes != null && FarmGame.TryLoad(scene.Map, bytes, CurrentTime, out var disk) &&
                        disk.GetStructureId(site) == 0 && disk.Experience == xp && disk.AvailableResidentCount == population,
                        "reading the actual save after pickup cannot replay the toy or its XP");
                    var world = working.Action.HasValue ? working.Position : wandering.Position;
                    var screen = world - scene.Center(site) + ToScreen(site);
                    MatchActorFrame(art, Capture(prefix + "-throw"), screen, "Actor_mole_data", "Actor_mole", [pose]);
                    thrown = true;
                }
                if (!BallWipeVisible) continue;
                Require(pickupFrame >= 0 && (i - pickupFrame) * .125 is >= 1.4 and < 1.55, "projectile hits at 1.4 seconds");
                impact = true;
                var before = Capture(prefix + "-impact");
                Vector2 cameraBefore = ManorCameraReference();
                for (int y = 130; y < Height - 60; y += 45) VipTouch(new(5, y), new(Width - 5, y));
                Tap(new(85, 75)); yield return true;
                var after = Capture(prefix + "-wiped");
                int changed = before.Where((pixel, index) => pixel != after[index]).Count();
                Require(InManor && BallWipeVisible && cameraBefore == ManorCameraReference() && changed > 1000,
                    $"drag erases the overlay while the map and HUD ignore taps ({changed} changed pixels)");
                break;
            }
            for (int i = 0; i < 70 && BallWipeVisible; i++)
            {
                base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
            }
            Require(thrown && impact && !BallWipeVisible && Game.AvailableResidentCount == population && Game.Experience == xp &&
                (id == FarmGame.SnowballId ? action == 20 : called == far && action == (called ? 22 : 19)),
                $"{prefix}: called={called}, throw={action}, impact={impact}, recovered={Game.AvailableResidentCount}/{population}");
            Console.WriteLine($"{prefix}: {(called ? "called worker" : "idle resident")}, action {action}, original price and XP, saved consumption, wipe and fade verified.");
        }
        Tap(new(946, 711)); yield return true;
        Require(!InManor, "the build sign accepts a tap again after the snow fades");
        SelectStoreItem(FarmGame.SnowballId); yield return true;
        Capture("snowball-store");
        Tap(new(266, 683)); yield return true;
        Require(InManor && EditingObject && Game.SelectedConstructionId == FarmGame.SnowballId, "buy the displayed toy from its shelf");
        int beforePayment = Game.BonusCurrency;
        if (PreviewTile is {} preview && !Game.CanPreviewPlacement(null, preview, FarmGame.SnowballId, false, false))
        {
            var free = (from x in Enumerable.Range(0, scene.Map.Width) from y in Enumerable.Range(0, scene.Map.Height)
                let t = new Tile(x, y) where InMapView(ToScreen(t)) && Game.CanPreviewPlacement(null,t,FarmGame.SnowballId,false,false)
                orderby Vector2.DistanceSquared(ToScreen(t), new(512,400)) select t).First();
            DragBuilding(preview, free);
        }
        Tile placed = PreviewTile!.Value;
        TapEditTool(0); yield return true;
        Require(Game.GetStructureId(placed) == FarmGame.SnowballId && Game.BonusCurrency == beforePayment - 2,
            "confirm map placement from the shop and pay exactly two shells");
        Console.WriteLine("The restored build sign, decoration card, purchase button and map confirmation placed a second snowball for 2 shells.");
    }
}
