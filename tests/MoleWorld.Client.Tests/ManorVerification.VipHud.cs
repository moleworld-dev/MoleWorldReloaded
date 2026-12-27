using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool VipHudSession { get; init; }

    private IEnumerable<bool> VerifyVipHud()
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var initialBed = scene.InitialObjects.Single(item => item.Id == 1001);
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, [initialBed with { Id = 2001, Crop = 0 }]);
        Tile bed = initialBed.Site;
        SetFixtureBalance(fixture, coins: 10_000, experience: 3_500_000);
        int flower = FarmGame.BouquetRecipes[0].Materials[0].Id;
        Require(fixture.SelectPlant(flower) && fixture.Click(bed, CurrentTime), "seed an actual flower on the fixture");
        fixture.Update(120, CurrentTime);
        testTime = CurrentTime.AddSeconds(ManorCatalog.Default.FindItem(flower)!.BuildSeconds);
        Require(fixture.GetPlot(bed, CurrentTime) == CropStage.Mature, "the VIP fixture starts with a harvestable flower");
        SetFixtureBalance(fixture, experience: 0);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 33);
        Storage!.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        SetFixtureBalance(Game, experience: 0);
        Require(InManor && Game.VipTier == 0, "start with a non-VIP home manor");
        var club = new Vector2(256, 50);
        var exchange = new Vector2(370, 50);
        var close = new Vector2(778, 236);
        int originalCoins = Game.Coins, originalShells = Game.BonusCurrency;

        Tap(club);
        Require(InVip && VipTutorialPage == 1, "HUD VIP button opens native tutorial page one");
        yield return true;
        Capture("vip-tutorial-1");
        Tap(new(740, 400));
        Require(VipTutorialPage == 2, "mouse right half also advances");
        VipTouch(new(280, 400));
        Require(VipTutorialPage == 1, "touch left half returns");
        VipTouch(new(740, 400), new(280, 400));
        Require(VipTutorialPage == 2, "touch swipe opens tutorial page two");
        yield return true;
        Capture("vip-tutorial-2");
        Tap(new(530, 714));
        Require(VipTutorialPage == 3, "mouse can advance using the page indicator");
        yield return true;
        Capture("vip-tutorial-3");
        VipTouch(new(740, 390));
        Require(InVip && VipTutorialPage == 0, "final tutorial tap enters local VIP functions");
        yield return true;
        Capture("vip-functions");

        Vector2[] tools = [new(316, 369), new(446, 369), new(576, 369), new(706, 369),
            new(316, 499), new(446, 499), new(576, 499)];
        for (int i = 0; i < tools.Length; i++)
        {
            if (i % 2 == 0) Tap(tools[i]);
            else VipTouch(tools[i]);
            Require(InVipDialog, $"all seven visible VIP actions respond for a locked tier: index {i}");
            if (i == 0)
            {
                yield return true;
                Capture("vip-locked");
            }
            VipTouch(new(612, 464));
            Require(InVip && !InVipDialog && !InVipDetails, "cancel returns to original VIP panel");
        }
        Tap(tools[0]);
        Tap(new(446, 464));
        yield return true;
        Require(InShellStore, "the VIP tier prompt selects the first shell pack");
        Capture("vip-tier-shell-page");
        for (int i = 0; i < 3 && !InManor; i++) Key(KeyCode.Escape);
        Require(InManor, "return from the VIP offer to the map");
        Tap(club);
        Tap(new(692, 256));
        Require(InVipDetails, "the original VIP wing button is clickable");
        yield return true;
        MatchScreenArt(Capture("vip-details"), "StoreVipTitle", 389, 10, 8);
        VipTouch(new(979, 44));
        Require(InVip && !InVipDetails, "VIP information close returns to the panel");
        Tap(close);
        Require(InManor && Game.Coins == originalCoins && Game.BonusCurrency == originalShells,
            "back reaches the map without changing wallet");

        VipTouch(exchange);
        Require(InCouponCenter, "the distinct exchange HUD icon still opens the crystal exchange");
        Tap(new(975, 42));
        Require(InManor, "crystal exchange closes back to map");
        VipTouch(club);
        Require(InVip && VipTutorialPage == 0, "tutorial is shown once per profile");
        SetFixtureBalance(Game, experience: 3_500_000);
        Require(Game.VipTier >= 3, "visibility fixture unlocks the native tier-three button");
        VipTouch(new(692, 256)); yield return true;
        var start = Capture("vip-unlocked");
        VipTouch(new(880, 456), new(156, 456)); yield return true;
        Require(!start.SequenceEqual(ReadFrame()), "touch drags the unlocked VIP cards");
        Key(KeyCode.Right); Key(KeyCode.Right); yield return true;
        Capture("vip-last-tier");
        Key(KeyCode.Escape);
        Require(InVip && !InVipDetails, "the last VIP card closes back to the still-active tools");
        Tap(tools[6]);
        Require(!VipResidentsVisible && !InVipDialog, "unlocked resident visibility uses the actual draw setting");
        VipTouch(tools[6]);
        Require(VipResidentsVisible, "touch restores resident visibility");
        int flowerCount = Game.InventoryCount(flower);
        int shellsBeforeHarvest = Game.BonusCurrency;
        var harvestQuote = Game.GetVipToolQuote(VipTool.HarvestFlowers, CurrentTime);
        Tap(tools[0]);
        testTime = testTime.AddMilliseconds(41);
        yield return true;
        VipTouch(tools[0]);
        Require(Game.IsVipToolBusy(VipTool.HarvestFlowers) && !InVipDialog && Game.InventoryCount(flower) == flowerCount,
            "the first 1/24 second ignores another request to harvest the same flower");
        testTime = testTime.AddMilliseconds(1);
        yield return true;
        Require(InVip && !InVipDialog && Game.InventoryCount(flower) == flowerCount + 1 &&
                harvestQuote is { Targets: 1, Coins: 0, Shells: 0 } &&
                Game.BonusCurrency >= shellsBeforeHarvest && Game.GetPlantId(bed) == 0,
            $"unlocked flower harvest is free on the first tick with the toolbox still interactive (dialog {InVipDialog}, targets {harvestQuote.Targets}," +
            $" catalog id {flower}, stock {flowerCount}->{Game.InventoryCount(flower)}, shells {shellsBeforeHarvest}->{Game.BonusCurrency}," +
            $" bed {Game.GetPlantId(bed)}, stage {Game.GetPlot(bed, CurrentTime)}, status {Game.Status})");
        testTime = testTime.AddMilliseconds(42);
        yield return true;
        VipTouch(tools[0]);
        Require(InVipDialog && Game.InventoryCount(flower) == flowerCount + 1,
            "a second harvest after the final tick shows the no-target notice without paying twice");
        yield return true;
        Capture("vip-no-flowers");
        Tap(new(520, 464));
        Require(InVip && !InVipDialog, "the no-target notice returns to the panel");
        VipTouch(close);
        yield return true;
        Require(InManor, "closing the tools resumes the manor map");
        VipTouch(new(410, 430), new(800, 430));
        yield return true;
        var puti = PutiQuestWorld ?? throw new InvalidOperationException("map quest actor missing after VIP exit");
        Vector2 camera = scene.Center(scene.Map.Spawn) - ToScreen(scene.Map.Spawn);
        Tap(puti - camera);
        Require(InMainQuestDialog, $"the map quest actor opens its normal page after VIP dismissal at {puti - camera}");
        yield return true;
        Capture("vip-returned-map-interaction");
        Console.WriteLine("VIP HUD passed: all seven locked controls, shell shortcut, resident visibility, queued flower harvest, duplicate protection, no-target notice and return to map.");
    }

    private void VipTouch(Vector2 start, Vector2? end = null)
    {
        InputPoint Pixel(Vector2 logical) => new(Viewport.Transform.LogicalToPixels(logical.X, logical.Y));
        const int id = 91;
        var began = Pixel(start);
        Input.Dispatch(InputEvent.Touch(new(id, began, began, false, InputTouchState.Pressed)));
        if (end is Vector2 destination)
            Input.Dispatch(InputEvent.Touch(new(id, Pixel(destination), began, true, InputTouchState.Moved)));
        Input.Dispatch(InputEvent.Touch(new(id, Pixel(end ?? start), began, true, InputTouchState.Released)));
    }
}
