using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Reflection;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyCommunalFurniture()
    {
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        PrepareResidentCampaign();
        var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(estate, experience: 964250, shells: 300);
        bool FitsWithDoors(FarmGame game, int id, Tile site)
        {
            if (!game.CanPreviewPlacement(null, site, id, false, true)) return false;
            if (scene.Map.Footprint(site, ManorCatalog.Default.FindItem(id)!).Contains(scene.Map.Spawn)) return false;
            foreach (int side in new[] { -1, 1 })
            {
                Tile door = site;
                for (int i = 0; i < (id == FarmGame.VacationSpringId ? 7 : 2); i++)
                    door = FarmMap.Neighbor(door, side, -1);
                if (id == FarmGame.ReadingMatId) door = FarmMap.Neighbor(door, side, 1);
                if (game.IsWalkBlocked(door)) return false;
            }
            return true;
        }
        Tile OpenSite(FarmGame estate, int id, Tile near) =>
            (from y in Enumerable.Range(10, 23) from x in Enumerable.Range(70, 43)
             let t = new Tile(x, y)
             where FitsWithDoors(estate, id, t)
             orderby Vector2.DistanceSquared(scene.Center(t), scene.Center(near))
             select t).First();
        Tile spring = OpenSite(estate, FarmGame.VacationSpringId, new(84, 19));
        Require(estate.SelectConstruction(FarmGame.VacationSpringId) && estate.PlaceConstruction(spring, CurrentTime), "buy and place the spring");
        Tile mat = OpenSite(estate, FarmGame.ReadingMatId, new(97, 19));
        Require(estate.SelectConstruction(FarmGame.ReadingMatId) && estate.PlaceConstruction(mat, CurrentTime), "buy and place the reading mat");
        for (int i = 0; i < 8; i++) Require(estate.RecruitResident(), "populate the communal furniture fixture");
        Require(estate.FlipStructure(spring, CurrentTime), "mirror the spring for the first entrance");
        foreach (var (site, seats) in new[] { (spring, 3), (mat, 2) })
        {
            for (int slot = 0; slot < seats; slot++)
                Require(estate.PathToResidentFurniture(scene.Map.Spawn, site, slot) != null, $"path to {site} seat {slot}");
            Require(estate.PathToResidentFurniture(scene.Map.Spawn, site, seats) == null, "capacity is enforced");
        }
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        Storage!.UserData.Write("manor/home.bin", estate.Save());
        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.IsFlipped(spring), "enter the saved manor with a mirrored spring");
        int population = Game.AvailableResidentCount;
        frameClockPaused = true;
        void CenterHorizontally(Tile site) => PanManorTo(new(site.X, 15), new(510, 395));
        CenterHorizontally(spring); yield return true;
        Vector2 Screen(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        var poses = new Dictionary<Tile, HashSet<Vector2>> { [spring] = [], [mat] = [] };
        bool changing = false, bathing = false, reading = false, leftSpring = false, leftMat = false;
        bool fullSpring = false, fullMat = false;
        int? trackedBather = null, trackedReader = null;
        for (int i = 0; i < 2800; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.25)); yield return true;
            var activity = ResidentRestActivity.ToArray();
            Require(activity.Count(r => r.Site == spring) <= 3 && activity.Count(r => r.Site == mat) <= 2,
                "each communal seat can only be booked once");
            foreach (var r in activity.Where(r => r.Action is 9 or 15)) poses[r.Site].Add(r.Position - scene.BedFoot(r.Site));
            bool bathersSeated = activity.Count(r => r.Site == spring && r.Action == 9) == 3;
            bool readersSeated = activity.Count(r => r.Site == mat && r.Action == 15) == 2;
            if (bathersSeated && !fullSpring)
            {
                CenterHorizontally(spring); yield return true;
                Capture("04-three-bathers");
                fullSpring = true;
            }
            if (readersSeated && !fullMat)
            {
                CenterHorizontally(mat); yield return true;
                Capture("05-two-readers");
                fullMat = true;
            }
            if (!changing && SpringCurtainFrame(spring) is >= 2 and <= 14)
            {
                CenterHorizontally(spring); yield return true;
                CheckCurtain(content, Capture("01-spring-curtain"), Screen(scene.BedFoot(spring)), SpringCurtainFrame(spring), mirrored: true);
                changing = true;
            }
            if (!bathing && activity.FirstOrDefault(r => r.Action == 9) is { Action: 9 } bather)
            {
                CenterHorizontally(spring); yield return true;
                MatchActorFrame(content, Capture("02-bathing"), Screen(bather.Position), "Actor_mole_data", "Actor_mole", [9]);
                trackedBather = IdleResidentActors.First(r => r.Position == bather.Position).Id;
                bathing = true;
            }
            if (!reading && activity.FirstOrDefault(r => r.Action == 15) is { Action: 15 } reader)
            {
                CenterHorizontally(mat); yield return true;
                MatchActorFrame(content, Capture("03-reading"), Screen(reader.Position), "Actor_mole_data", "Actor_mole", [15]);
                trackedReader = IdleResidentActors.First(r => r.Position == reader.Position).Id;
                reading = true;
            }
            if (trackedBather.HasValue)
                leftSpring |= ResidentWanderRoutes.Any(r => r.Id == trackedBather);
            if (trackedReader.HasValue)
                leftMat |= ResidentWanderRoutes.Any(r => r.Id == trackedReader);
            if (leftSpring && leftMat && fullSpring && readersSeated && changing && bathing && reading) break;
        }
        Require(changing && bathing && reading && fullSpring && fullMat && leftSpring && leftMat &&
            ResidentRestActivity.Count(r => r.Site == mat && r.Action == 15) == 2,
            $"curtain {changing}, bathing {bathing}, reading {reading}, full {fullSpring}/{fullMat}, natural exits {leftSpring}/{leftMat}");
        Require(poses[spring].SetEquals([new(-30,-90),new(30,-90),new(0,-135)]) &&
            poses[mat].SetEquals([new(-30,-75),new(21,-75)]), "actors use the five native poses");
        Require(Game.AvailableResidentCount == population && Game.FlipStructure(mat, CurrentTime) && Game.FlipStructure(spring, CurrentTime),
            "turn the occupied mat and switch the spring door to the other side");
        yield return true;
        Require(!ResidentRestActivity.Any(r => r.Site == mat && r.Action == 15), "turning the mat releases both readers");
        CenterHorizontally(spring); yield return true;
        for (int i = 0; i < 900 && SpringCurtainFrame(spring) < 2; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.25)); yield return true;
        }
        int nextFrame = SpringCurtainFrame(spring);
        Require(nextFrame >= 2, "a new visitor walks to the opposite entrance after the spring is turned");
        CheckCurtain(content, Capture("06-opposite-door"), Screen(scene.BedFoot(spring)), nextFrame, mirrored: false);
        Console.WriteLine($"Two readers and three bathers occupied five distinct original positions. " +
            $"Both routines ended naturally. Turning the mat released its readers and turning the spring moved the entrance. Available residents: {population}.");
    }

    private void CheckCurtain(ManorContent content, int[] screen, Vector2 foot, int frame, bool mirrored)
    {
        var body = content.Catalog.World(FarmGame.VacationSpringId)!.Value;
        int left = (int)MathF.Round(foot.X - body.Source.Width / 2f) + (mirrored ? 60 : 266) - 50;
        int top = (int)MathF.Round(foot.Y) - 170;
        var image = content.Picture("Scenery_spring_curtain");
        var pixels = new int[image.Width * image.Height];
        Render.GraphicsDriver.GetImageData(image, pixels);
        int seen = 0, matched = 0;
        for (int y = 0; y < 100; y += 2)
        for (int x = 0; x < 100; x += 2)
        {
            int expected = pixels[(frame / 4 * 100 + y) * image.Width + frame % 4 * 100 + (mirrored ? 99 - x : x)];
            if ((uint)expected >> 24 != 255) continue;
            seen++;
            if (screen[(top + y) * Width + left + x] == expected) matched++;
        }
        Require(seen > 200 && matched > seen * .8, $"curtain frame {frame + 1} (mirrored {mirrored}): {matched}/{seen} original pixels");
        Console.WriteLine($"Curtain frame {frame + 1} (mirrored {mirrored}): {matched}/{seen} original opaque samples.");
    }

    private IEnumerable<bool> VerifyResidentRest()
    {
        var seat = new Tile(86,15);
        var lounge = new Tile(84,12);
        var center = new Tile(94,9);
        var dove = new Tile(91,16);
        const int bearId = 18116, doveId = 22008;
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var ordinary = FarmGame.CreateEstate(scene.Map, CurrentTime,
            [new(lounge,6005,0,0,0),new(center,6007,0,0,0),new(seat,5001,0,0,0)]);
        foreach (Tile site in new[]{seat, lounge, center})
            Require(ordinary.PathToResidentFurniture(scene.Map.Spawn,site) == null,
                "clinic, convenience store and residence do not supply a rest place");
        testTime = testTime.AddHours(-3);
        DateTimeOffset placedAt = CurrentTime.AddHours(-12);
        var fixture = FarmGame.CreateEstate(scene.Map, placedAt,
            [new(seat,7001,0,0,0),new(lounge,14207,0,0,0),new(center,FarmGame.GoodsWarehouseId,0,0,0)]);
        var doveProduct = ManorCatalog.Default.FindItem(doveId);
        Require(doveProduct is { ShopType: 1, ShopSubType: 4, CostGold: 4000, Level: 24 }, "the dove has a normal shop source");
        // Begin after acquisition. Place the dove through the ordinary purchase path and
        // retrieve a previously acquired Treasure Bay bear from the warehouse.
        var levelProgress = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        levelProgress.SetValue(fixture, 964250);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(fixture, 6000);
        Require(fixture.SelectConstruction(doveId) && fixture.PlaceConstruction(dove, placedAt), "place a shop dove in the fixture");
        Require(fixture.GetStructureId(dove) == doveId, "the fixture dove is laid out on its selected tile");
        var stock = (List<StoredStructure>)typeof(FarmGame).GetField("storedStructures", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fixture)!;
        stock.Add(new(bearId, 0, false, null));
        Tile bear = new Tile[] { new(93, 17), new(94, 18), new(89, 19), new(88, 17), new(92, 21) }
            .First(site => fixture.CanPreviewPlacement(null, site, bearId, false, true));
        Require(fixture.PlaceStored(bearId, 0, bear, false, placedAt), "place the previously acquired treasure-pool bear in the fixture");
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        levelProgress.SetValue(fixture, 964250);
        Require(fixture.PathToResidentFurniture(scene.Map.Spawn,seat) != null &&
            fixture.PathToResidentFurniture(scene.Map.Spawn,lounge) != null, "both ready pieces of furniture have a walkable approach");
        Storage!.UserData.Write("manor/home.bin",fixture.Save());
        EnterWithPrimaryTouch();
        yield return true;
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        int population = Game.AvailableResidentCount;
        var cameraBeforeTap = ManorCameraReference();
        Tap(ToScreen(seat));
        base.OnUpdate(TimeSpan.FromSeconds(.09));
        Require(InManor && cameraBeforeTap == ManorCameraReference() && TumblerRotation(seat) == 0,
            "touching the small log leaves it still and keeps the camera fixed");

        Require(Game.GetStructureId(bear) == bearId && TumblerRotation(bear) == 0, "the treasure-pool bear starts upright");
        Vector2 bearFoot = ToScreen(bear) + scene.BedFoot(bear) - scene.Center(bear);
        yield return true;
        int[] uprightBear = Capture("01a-treasure-bear-upright");
        Tap(bearFoot - new Vector2(0, content.Catalog.World(bearId)!.Value.Source.Height * .72f));
        base.OnUpdate(TimeSpan.FromSeconds(.125));
        Require(Math.Abs(TumblerRotation(bear) + 18) < .01f, $"the bear reaches -18° at 125ms: {TumblerRotation(bear):F2}°");
        yield return true;
        int[] swingingBear = Capture("01-treasure-bear-swing");
        base.OnUpdate(TimeSpan.FromSeconds(1.2));
        Tap(ToScreen(bear));
        base.OnUpdate(TimeSpan.FromSeconds(.09));
        float beforeRepeat = TumblerRotation(bear);
        Require(beforeRepeat < 0, "the second touch is during the first negative swing");
        Tap(ToScreen(bear));
        Require(Math.Abs(TumblerRotation(bear) - beforeRepeat) < .01f, "a repeat continues from the current angle");
        base.OnUpdate(TimeSpan.FromSeconds((18 + beforeRepeat) / 144d));
        Require(Math.Abs(TumblerRotation(bear) + 18) < .01f, "the repeat targets the same negative side");
        base.OnUpdate(TimeSpan.FromSeconds(1.2));
        Require(TumblerRotation(bear) == 0 && ManorCameraReference() == cameraBeforeTap, "the bear settles upright with the camera fixed");
        Tap(ToScreen(bear));
        base.OnUpdate(TimeSpan.FromSeconds(.09));
        Require(TumblerRotation(bear) != 0 && Game.StoreStructure(bear, CurrentTime), "store the bear during a swing");
        yield return true;
        Require(Game.GetStructureId(bear) == 0 && TumblerRotation(bear) == 0, "storage removes both the object and its swing");
        int[] ground = Capture("01b-treasure-bear-stored");
        MatchTumblerShadow(content, bearFoot, uprightBear, swingingBear, ground);

        const int output = 67; // 60 base beans with the offline level-24 tier bonus.
        Require(Game.GetProduction(dove, CurrentTime) is { RemainingSeconds: 0, Coins: output, Experience: 0 },
            "the ordinary shop dove has a ready output in this fixture");
        int beforeOutput = Game.Coins, xp = Game.Experience;
        Vector2 foot = ToScreen(dove) + scene.BedFoot(dove) - scene.Center(dove);
        var doveArt = content.Catalog.World(doveId)!.Value;
        Vector2 doveMotion = new(MathF.Round(foot.X - doveArt.Source.Width * .5f) + 14,
            MathF.Round(foot.Y - doveArt.Source.Height) + 52);
        Tap(ToScreen(dove));
        var firstPlayback = PlacedInteractionPlayback(dove);
        Require(firstPlayback.HasValue && Math.Abs(firstPlayback.Value.Ends - firstPlayback.Value.Started - 2) < .001 &&
            Game.Coins == beforeOutput + output && Game.Experience == xp && ManorCameraReference() == cameraBeforeTap &&
            Game.GetProduction(dove, CurrentTime) is { RemainingSeconds: 43200 },
            "first touch plays the native two-second clip and collects ready output once without moving the camera");
        base.OnUpdate(TimeSpan.FromSeconds(.34)); yield return true;
        int[] activeDove = Capture("02-peace-dove-touch");
        MatchActorFrame(content, activeDove, doveMotion, "Scenery_obj_share_scene_data", "Scenery_obj_share_scene", [1]);
        Tap(ToScreen(dove));
        Require(PlacedInteractionPlayback(dove) == firstPlayback && Game.Coins == beforeOutput + output,
            "repeated touch while busy preserves the playing instance and pays no duplicate reward");
        base.OnUpdate(TimeSpan.FromSeconds(1.68)); yield return true;
        int[] idleDove = Capture("03-peace-dove-idle");
        MatchActorFrame(content, idleDove, doveMotion, "Scenery_obj_share_scene_data", "Scenery_obj_share_scene", [0]);
        Require(InManor && Game.Coins == beforeOutput + output && Game.Experience == xp && ManorCameraReference() == cameraBeforeTap,
            "the dove returns to its original idle animation without changing the wallet or shifting the view");
        int coins = Game.Coins;
        bool approached = false, sat = false, lay = false, rose = false;
        for (int i = 0; i < 800 && !(sat && lay && rose); i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.22));
            yield return true;
            var activity = ResidentRestActivity.ToArray();
            Require(activity.Select(r => r.Site).Distinct().Count() == activity.Length, "each piece is reserved by at most one resident");
            if (!approached && activity.Any(r => r.Action == null))
            {
                Capture("rest-approach");
                approached = true;
            }
            if (!sat && activity.Any(r => r.Site == seat && r.Action == 1))
            {
                Capture("rest-chair");
                sat = true;
            }
            if (!lay && activity.Any(r => r.Site == lounge && r.Action == 10))
            {
                Capture("rest-lounger");
                lay = true;
            }
            else if (lay && !activity.Any(r => r.Site == lounge && r.Action == 10)) rose = true;
        }
        Require(approached && sat && lay && rose, "the residents walked to the chair, sat, lay down, and returned to wandering");
        for (int i = 0; i < 600 && !ResidentRestActivity.Any(r => r.Site == seat && r.Action == 1); i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.22));
            yield return true;
        }
        Require(ResidentRestActivity.Any(r => r.Site == seat && r.Action == 1), "select occupied furniture");
        Key((KeyCode)'E'); Tap(ToScreen(seat));
        yield return true;
        Require(EditingObject && !ResidentRestActivity.Any(r => r.Site == seat), "the resident leaves the active edit preview");
        TapEditTool(3); Tap(new(433,468));
        yield return true;
        Require(Game.GetStructureId(seat)==0 && Game.StoredCount(7001)==1, "the actual edit toolbar stores the vacated rest log");
        Require(Game.Coins==coins && Game.Experience==xp && Game.AvailableResidentCount==population,
            "rest and furniture storage preserve the wallet, experience and workforce");
        Capture("rest-stored");
        Console.WriteLine("Rest log stays still and supports sitting. Treasure bear reaches -18° at 125ms, repeats from the same side and settles. " +
            $"Peace dove: native 2s touch clip, busy touch keeps its timestamps, idle resumes, body pays {output} beans once. " +
            "Original 1/10 rest poses, exclusive bookings, timed return and occupied rest log storage passed.");
    }

    private void MatchTumblerShadow(ManorContent art, Vector2 foot, int[] upright, int[] swinging, int[] ground)
    {
        var shadow = art.Picture("Scenery_tumbler_shadow");
        var pixels = new int[shadow.Width * shadow.Height];
        Render.GraphicsDriver.GetImageData(shadow, pixels);
        int left = (int)MathF.Round(foot.X - shadow.Width * .5f);
        int top = (int)MathF.Round(foot.Y - shadow.Height * .75f);
        Require(left >= 0 && top >= 0 && left + shadow.Width <= Width && top + shadow.Height <= Height,
            "the shadow is within the captured world viewport");
        int tested = 0, matches = 0;
        // At and below the foot, the right half is clear of the body at 0° and -18°.
        for (int y = (int)(shadow.Height * .75f); y < shadow.Height; y++)
        for (int x = shadow.Width / 2; x < shadow.Width; x++)
        {
            int source = pixels[y * shadow.Width + x];
            int alpha = (int)((uint)source >> 24);
            if (alpha < 16) continue;
            Require((source & 0xffffff) == 0 && alpha < 255, "the source is translucent black");
            int i = (top + y) * Width + left + x;
            bool matchesBoth = upright[i] != ground[i] && swinging[i] != ground[i];
            for (int shift = 0; shift < 24; shift += 8)
            {
                int expected = (((ground[i] >> shift) & 255) * (255 - alpha) + 127) / 255;
                matchesBoth &= Math.Abs(expected - ((upright[i] >> shift) & 255)) <= 5 &&
                    Math.Abs(expected - ((swinging[i] >> shift) & 255)) <= 5;
            }
            tested++;
            if (matchesBoth) matches++;
        }
        Require(tested >= 20 && matches >= tested * .8,
            $"the same original shadow blends at the foot upright and swinging, then disappears on storage: {matches}/{tested} pixels");
    }
}
