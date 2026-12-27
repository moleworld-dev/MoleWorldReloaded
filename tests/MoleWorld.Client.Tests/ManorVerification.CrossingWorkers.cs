using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool CrossingWorkerSession { get; init; }
    internal bool HighlandStepsSession { get; init; }

    private IEnumerable<bool> VerifyHighlandSteps()
    {
        const int stairs = FarmGame.HighlandStepsId;
        var lowland = new Tile(133, 11);
        var highland = new Tile(141, 9);
        var site = FarmGame.HighlandStepSites[0];
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 95);
        estate.ApplyIslandAccountChange(100_000, 0, 598_850);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(estate, 598_850);
        Storage!.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        EnterWithPrimaryTouch();
        yield return true;
        Require(InManor && Game.Level == 22 && Game.ActiveQuestId == 95, "enter the level 22 quest in the original manor");
        Vector2 View() => scene.Center(Game.Map.Spawn) - ManorCameraReference();
        void Sweep(Vector2 displacement)
        {
            Vector2 point = new(512, 400);
            for (int i = 0; i < 15; i++)
            {
                SweepTouch(point, InputTouchState.Pressed);
                SweepTouch(point - displacement, InputTouchState.Moved);
                SweepTouch(point - displacement, InputTouchState.Released);
            }
        }
        void Limits(float left, float right)
        {
            Sweep(new(-340, -160));
            Require(Vector2.Distance(View(), new(left, 0)) < .05f, $"left/top camera limit ({left},0), actual {View()}");
            Sweep(new(340, 160));
            Require(Vector2.Distance(View(), new(right, 27)) < .05f, $"right/bottom camera limit ({right},27), actual {View()}");
        }

        IEnumerable<bool> WideLimits(string shot, int leftBoundary, int rightBoundary)
        {
            if (ResizeHudWindow is not {} resize) yield break;
            int oldWidth = Viewport.PixelWidth, oldHeight = Viewport.PixelHeight;
            Loop.Post(() => resize(1100, 600));
            for (int i = 0; i < 90 && Viewport.Transform.OffsetX == 0; i++) yield return true;
            yield return true;
            int left = Viewport.EnclosingLogicalBounds.X;
            int right = Viewport.EnclosingLogicalBounds.X + Viewport.EnclosingLogicalBounds.Width;
            Require(left < 0 && right > Width && PresentedFrameImage.Width == right - left,
                "the crossing uses the full widescreen viewport");
            Limits(leftBoundary - left, rightBoundary - right);
            yield return true;
            Capture(shot, presented: true);
            Loop.Post(() => resize(oldWidth, oldHeight));
            for (int i = 0; i < 90 && Viewport.PixelWidth != oldWidth; i++) yield return true;
            Limits(leftBoundary, rightBoundary - Width);
        }

        Require(View() == new Vector2(2518,0), "the original map reset precedes ordinary bounding");
        var initial = Capture("00-first-view");
        MatchScreenArt(initial, "Manor_terrain_3072_0", 963, 6, 6, new(409, 6, 59, 113));
        Require(!IsMapFocusVisible(new(997, 65)), "drawing the tree beyond x=3480 does not widen the active map");
        Limits(1620, 2456);
        yield return true;
        Capture("01-locked-east");
        foreach (bool frame in WideLimits("01-locked-east-widescreen", 1620, 3480)) yield return frame;
        const int firstBridge = FarmGame.FirstBridgeId;
        var bridge = scene.Map.BridgeSites.Single(b => b.Id == firstBridge).Front;
        int bridgeBeans = Game.Coins;
        BuyAtBuildingCounter(firstBridge);
        yield return true;
        Require(PreviewTile == bridge && InMapView(ToScreen(bridge)) && View().X == 2456 && Game.Coins == bridgeBeans,
            "the shop's bounded automatic framing exposes the original bridge site without paying");
        Capture("02-first-bridge-preview");
        TapEditTool(0);
        yield return true;
        Require(InManor && Game.GetLand(bridge) == LandStage.Building && Game.Coins == bridgeBeans - 150,
            "the bridge green check places the worksite at the edge of the closed area");
        Limits(1620, 2456);
        foreach (bool frame in WideLimits("02-bridge-worksite-widescreen", 1620, 3480)) yield return frame;
        testTime = CurrentTime.AddSeconds(1800);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(Game.GetLand(bridge) == LandStage.Ready && Game.ResidentBornAreaKey == 5,
            $"the first bridge opens the east only (bridge {Game.GetLand(bridge)}, area {Game.ResidentBornAreaKey})");
        Limits(1620, 3236);
        yield return true;
        Capture("03-right-bridge-east-open");
        foreach (bool frame in WideLimits("03-east-open-widescreen", 1620, 4260)) yield return frame;

        Require(ToScreen(site).X is > 0 and < Width, "the stairs remain visible at the eastern camera limit");
        Require(Game.PetRoute(lowland, highland).LastOrDefault() != highland, "the unfinished stairs block the lowland-to-highland route");
        int xp = Game.Experience, beans = Game.Coins, workers = Game.AvailableResidentCount, area = Game.ResidentBornAreaKey;
        BuyAtBuildingCounter(stairs);
        yield return true;
        Require(Game.SelectedConstructionId == stairs && PreviewTile.HasValue && Game.Coins == beans,
            "Buying opens the highland placement preview without payment");
        PlaceOnMap(site);
        Require(Game.GetConstructionQuote(site, CurrentTime) is { DurationSeconds: 7200, Shells: 2 } &&
            Game.Coins == beans - 8000 && Game.Experience == xp && Game.AvailableResidentCount == workers && !Game.CanClaimQuest &&
            Game.IsWalkBlocked(site) && Game.ResidentBornAreaKey == area, "Stairs pay and begin immediately without a worker, quest credit, or highland access");
        testTime = CurrentTime.AddSeconds(1);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Tap(ToScreen(site));
        Require(InConstructionInfo, "Tapping the underway stairs opens construction details");
        yield return true;
        Capture("highland-under-construction");
        Key(KeyCode.Escape);
        Limits(1620, 3236);
        testTime = CurrentTime.AddSeconds(7199);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(Game.GetLand(site) == LandStage.Ready && Game.Experience == xp + 336 && Game.CanClaimQuest &&
            Game.ResidentBornAreaKey == (area | 8) && !Game.IsWalkBlocked(site), "Only completion grants XP, passage and #95 ownership credit");
        if (!InManor) Key(KeyCode.Escape);
        Require(InManor, "Close the quest receipt before testing the stairs");
        Vector2 camera = ManorCameraReference();
        Tap(ToScreen(site));
        Require(InManor && !InConstructionInfo && ManorCameraReference() == camera,
            "tapping finished stairs keeps the map and camera in place");
        yield return true;
        Capture("highland-finished-stairs-tap");
        Require(Game.PetRoute(lowland, highland).LastOrDefault() == highland, "the completed stairs connect both routes for residents");
        PanManorTo(highland, new(505, 405));
        yield return true;
        Capture("highland-reached");
        Limits(1620, 4136);
        foreach (bool frame in WideLimits("04-highland-open-widescreen", 1620, 5160)) yield return frame;
        var left = Game.SuggestedCrossing(15002)!.Value.Site;
        PanManorTo(left, new(512,400));
        BuyAtBuildingCounter(15002);
        yield return true;
        PlaceOnMap(left);
        Require(Game.GetLand(left) == LandStage.Building && Game.ResidentBornAreaKey == 13, "left bridge work does not unlock the west");
        Limits(1620, 4136);
        testTime = CurrentTime.AddDays(5);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(Game.GetLand(left) == LandStage.Ready && Game.ResidentBornAreaKey == 15, "the completed left bridge opens the west independently");
        Limits(0, 4136);
        yield return true;
        Capture("04-left-bridge-west-open");
        Console.WriteLine("Camera bounds passed: reset (2518,0); locked [1620,2456]; valid first bridge preview and commit; right bridge [1620,3236]; steps [1620,4136]; independent left bridge [0,4136]. Construction never unlocks the viewport early.");
    }

    private void PanManorTo(Tile tile, Vector2 desired)
    {
        void Mouse(Vector2 p, InputButtonState button)
        {
            InputPoint pixel = new(Viewport.Transform.LogicalToPixels(p.X, p.Y));
            Input.Dispatch(InputEvent.Mouse(new(pixel, button, InputButtonState.Released, 0)));
        }
        for (int i = 0; i < 24; i++)
        {
            Vector2 delta = Vector2.Clamp(ToScreen(tile) - desired, new(-360, -180), new(360, 180));
            if (delta.LengthSquared() < 1) break;
            Vector2 start = new(520, 550);
            var before = ToScreen(tile);
            Mouse(start, InputButtonState.Pressed);
            Mouse(start - delta, InputButtonState.Pressed);
            Mouse(start - delta, InputButtonState.Released);
            if (ToScreen(tile) == before) break;
        }
        Require(IsMapFocusVisible(ToScreen(tile)), $"dragged the map to {tile}, screen {ToScreen(tile)}");
    }

    private IEnumerable<bool> VerifyCrossingWorkers()
    {
        const int id = FarmGame.FirstBridgeId;
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var item = ManorCatalog.Default.FindItem(id)!;
        var bridge = scene.Map.BridgeSites.Single(b => b.Id == id);
        var site = bridge.Front;
        var water = bridge.WaterCells!;
        var farBank = new Tile(116, 12);
        Require(site == new Tile(110, 13) && water.Count == 5 && item.Level == 5 && item.CostGold == 150 &&
            item.BuildSeconds == 1800 && item.RewardExperience == 150 && item.Field("need_farmer_to_build") == 0 &&
            item.Field("accelerate_seconds_per_super_potato") == 21600, "original small wooden bridge and five river cells");

        var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects);
        Require(estate.BeginFishing() && estate.CompleteFishing(1, 950) && estate.Level == 5, "prepared level five");
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 13);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        // Pre-earned campaign medals have their own large XP/bean payouts. Keep their receipts,
        // then set the isolated estate's starting balance to just inside membership tier one.
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(estate, 950);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, 600);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(estate, 3);
        Storage.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.Level == 5 && Game.ActiveQuestId == 13 && Game.QuestProgress == 0 &&
            water.All(Game.IsWalkBlocked), $"expected the unbuilt river, level five and #13: home={InManor}, level={Game.Level}, " +
            $"quest={Game.ActiveQuestId}/{Game.QuestProgress}, closed water={water.Count(Game.IsWalkBlocked)}");
        Tile nearBank = new(104, 13);
        Require(Game.PetRoute(nearBank, farBank).LastOrDefault() != farBank, "the far bank is unreachable with no bridge");

        Vector2 footOffset = scene.BedFoot(site) - scene.Center(site);
        Vector2 Foot() => ToScreen(site) + footOffset;
        int beans = Game.Coins, shells = Game.BonusCurrency, xp = Game.Experience, available = Game.AvailableResidentCount;
        void NoBridgeWorker()
        {
            Require(Game.AvailableResidentCount == available && !Game.ResidenceWorkers.ContainsKey(site) &&
                !ResidenceResidents.Any(w => w.Site == site), "bridge construction took no resident");
        }
        void AdvanceTo(long millis)
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(millis);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
        }
        Tap(new(946, 711));
        SelectStoreItem(id);
        yield return true;
        Capture("01-wooden-bridge-shop");
        Tap(new(266, 683)); yield return true;
        var worldFoot = scene.BedFoot(site);
        var centeredCamera = Vector2.Clamp(worldFoot - new Vector2(512, 384), new(1620, 0), new(2456, 27));
        Require(PreviewTile == site && Game.SelectedConstructionId == id && Game.Coins == beans &&
            Vector2.Distance(Foot(), worldFoot - centeredCamera) < 1, $"fixed bridge {PreviewTile}: foot {Foot()}, expected {worldFoot - centeredCamera}");
        var confirm = EditToolRect(0);
        MatchScreenArt(Capture("02-fixed-site"), "EditConfirm", confirm.X, confirm.Y, 8);
        TapEditTool(2); yield return true;
        Require(!EditingObject && Game.Coins == beans && Game.GetLand(site) == LandStage.Unopened,
            "cancelling the placement returns the unobstructed river and keeps the beans");
        var bareFoot = Foot();
        int[] bare = ReadFrame();
        BuyAtBuildingCounter(id); yield return true;
        TapEditTool(0); yield return true;
        long ordered = testTime.ToUnixTimeMilliseconds();
        Require(Game.GetConstructionQuote(site, testTime) is { StartedAtMs: var start, DurationSeconds: 1800,
            RemainingSeconds: 1800, ProgressPercent: 0, Shells: 1 } && start == ordered && Game.Coins == beans - 150 &&
            Game.QuestProgress == 1 && Game.CanClaimQuest && Game.Experience == xp && water.All(Game.IsWalkBlocked),
            "the green check starts the original half-hour countdown and credits the purchase action exactly once");
        var finished = content.Catalog.World(id)!.Value;
        var work = content.Catalog.Worksite(item, 4)!.Value;
        Require(finished.Source.Width == 150 && finished.Source.Height == 101 && work.Source.Width == 150 &&
            work.Source.Height == 101 && !work.Equals(finished), "two separate original 150x101 bridge images");
        AdvanceTo(ordered + 999); yield return true;
        NoBridgeWorker();
        Require(Game.GetCrossingAppearance(site, testTime) == CrossingAppearance.Preview && Vector2.Distance(bareFoot, Foot()) < 1,
            "the same bare river underlies the paid, translucent bridge for the first 999 ms");
        // Original bridge origin is 60 pixels from its left edge. The common alpha probe takes a centered origin.
        MatchWaitingPreview(content, finished, Foot() + new Vector2(15, 0), bare, Capture("03-paid-999ms"));
        AdvanceTo(ordered + 1000); yield return true;
        NoBridgeWorker();
        Rect box = new((int)MathF.Round(Foot().X) - 60, (int)MathF.Round(Foot().Y) - 101, 150, 101);
        Require(Game.GetCrossingAppearance(site, testTime) == CrossingAppearance.Worksite && water.All(Game.IsWalkBlocked),
            "the one-second bridge update switches art while the river is still blocked");
        MatchMapArt(content, Capture("04-bridge-at-one-second"), work, box, null, "wooden bridge worksite");

        Require(InMainQuestDialog && Game.CanClaimQuest, "Ordering the bridge opens the quest receipt");
        Key(KeyCode.Escape);
        Require(InManor && Game.CanClaimQuest, "Return to the worksite without collecting the quest reward");
        for (int i = 0; i < 40; i++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        AdvanceTo(ordered + 60000);
        Tap(ToScreen(site)); yield return true;
        Require(InConstructionInfo && Game.GetConstructionQuote(site,testTime) is { RemainingSeconds: 1740, Shells: 1 },
            "the bridge's own progress page shows a working clock and costs one shell");
        MatchScreenArt(Capture("05-progress"), "FieldQuick", 710, 627, 8);
        Tap(new(776, 679)); yield return true;
        Require(InConstructionPrompt && Game.BonusCurrency == shells, "reading the shell quote is free");
        MatchScreenArt(Capture("06-quick-confirm"), "TravelConfirm", 386, 438, 8);
        Tap(new(447, 464));
        long quick = testTime.ToUnixTimeMilliseconds();
        AdvanceTo(quick + 499); yield return true;
        NoBridgeWorker();
        Require(Game.GetLand(site) == LandStage.Building && Game.BonusCurrency == shells - 1 && Game.Experience == xp &&
            water.All(Game.IsWalkBlocked) && Game.GetConstructionQuote(site, testTime) == null,
            "paid bridge still blocks all five water cells at +499 ms");
        MatchMapArt(content, Capture("07-paid-499ms"), work, box, null, "paid bridge awaiting completion");
        AdvanceTo(quick + 500); yield return true;
        NoBridgeWorker();
        Require(Game.GetCrossingAppearance(site, testTime) == CrossingAppearance.Finished && Game.OwnedCount(id) == 1 &&
            bridge.Cells.All(t => !Game.IsWalkBlocked(t)) && Game.QuestProgress == 1 && Game.CanClaimQuest &&
            Game.Experience == xp + 154 && Game.Coins == beans - 150 && Game.BonusCurrency == shells - 1,
            $"the deck opened at +500 ms, XP {xp}->{Game.Experience}, beans {beans}->{Game.Coins}, shells {shells}->{Game.BonusCurrency}");
        MatchMapArt(content, Capture("08-open-bridge"), finished, box, null, "finished wooden bridge");
        Tile[] route = Game.PetRoute(nearBank, farBank).ToArray();
        Require(route.LastOrDefault() == farBank && route.Any(water.Contains),
            "resident-style pathfinding crosses water on the completed bridge");
        PanManorTo(farBank, new(545, 410)); yield return true;
        Capture("09-panned-to-far-bank");
        var saved = Storage.UserData.Read("manor/home.bin")!;
        Require(FarmGame.TryLoad(scene.Map, saved, testTime, out var restored) && restored.PetRoute(nearBank, farBank).LastOrDefault() == farBank &&
            restored.OwnedCount(id) == 1 && restored.Experience == Game.Experience && restored.BonusCurrency == Game.BonusCurrency &&
            restored.Coins == Game.Coins && restored.QuestProgress == 1 && bridge.Cells.All(t => !restored.IsWalkBlocked(t)),
            "the normal estate save retains bridge connectivity, paid fee and single completion reward");
        Console.WriteLine($"Shop 15001 at {site}: beans {beans}->{Game.Coins}, shells {shells}->{Game.BonusCurrency}, XP {xp}->{Game.Experience}, " +
            $"available workers {available}->{Game.AvailableResidentCount}. The resident route reaches {farBank} after completion, " +
            $"and the {saved.Length}-byte save retains that route and the ready task receipt.");
    }

}
