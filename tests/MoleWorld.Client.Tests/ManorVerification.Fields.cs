using WindEngine.Input;
using WindEngine.UI.Collections;
using WindEngine.UI.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Reflection;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FieldSession { get; init; }
    internal int ShortcutBed { get; init; }

    private IEnumerable<bool> VerifyFieldShortcuts()
    {
        PrepareResidentCampaign();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(ManorApp).GetMethod("LoadCampaign", flags)!.Invoke(this, null);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var objects = scene.InitialObjects.Select(o => o.Id == FarmGame.LandId
            ? o with { Id = ShortcutBed, Crop = 0, AgeSeconds = 0 } : o).ToArray();
        Tile site = objects.Single(o => o.Id == ShortcutBed).Site;
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, objects);
        SetFixtureBalance(farm, experience: 10_000_000);
        farm.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) farm.ReadAchievement(medal.Id);
        SetFixtureBalance(farm, coins: 0, shells: 0);
        Storage.UserData.Write("manor/home.bin", farm.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        object? Read(string field) => typeof(ManorApp).GetField(field, flags)!.GetValue(this);
        void ReturnToMap()
        {
            for (int i = 0; i < 3 && !InManor; i++) Key(KeyCode.Escape);
            Require(InManor && Read("selected") == null, "leaving a field panel or redirected offer clears object selection");
        }
        string prefix = ShortcutBed == 2001 ? "flowers" : "fruit";
        int regular = ShortcutBed == 2001 ? 3102 : 1101, premium = ShortcutBed == 2001 ? 3101 : 1104;
        Tap(ToScreen(site));
        Require(ChoosingSeed && FocusedFieldSeedId == regular, "open the first available bean-priced seed");
        Key(KeyCode.Return);
        yield return true;
        Capture(prefix + "-missing-beans");
        Tap(new(603, 462));
        Require(ChoosingSeed && Game.GetPlantId(site) == 0, "declining the exchange does not dismiss the picker");
        Key(KeyCode.Return);
        Tap(new(441, 462));
        yield return true;
        Require(Read("page")!.ToString() == "Shop" && Read("store") is ManorStore shelf &&
            (int)typeof(ManorStore).GetField("group", flags)!.GetValue(shelf)! == 4, "open the bean exchange shelf directly");
        Capture(prefix + "-bean-exchange");
        ReturnToMap();

        Tap(ToScreen(site));
        ChooseHouseSeed(premium);
        yield return true;
        var list = (ManorListScroll)Read("fieldList")!;
        float offset = list.Offset;
        Capture(prefix + "-missing-shells");
        Tap(new(441, 462));
        yield return true;
        Require(InShellStore && Game.GetPlantId(site) == 0, "shell-priced seeds select the first shell pack");
        ReturnToMap();
        Tap(ToScreen(site));
        Require(ChoosingSeed && offset > 0 && list.Offset == offset, "the same seed list resumes at its previous scroll offset");
        SetFixtureBalance(Game, coins: 10_000);
        for (int i = 0; i < 6 && FocusedFieldSeedId != regular; i++) Key(KeyCode.Up);
        Key(KeyCode.Return);
        Require(InManor && Game.GetPlantId(site) == regular && Game.Coins == 10_000 - ManorCatalog.Default.FindItem(regular)!.CostGold,
            "the planted seed charges once");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[site].GrowsAt + 1530);
        yield return true;
        Tap(ToScreen(site));
        Tap(new(774, 674));
        yield return true;
        Capture(prefix + "-quick-missing-shells");
        Tap(new(441, 462));
        Require(InShellStore && Game.GetPlantId(site) == regular && !Game.IsFinishingCrop(site, CurrentTime),
            "shortage during acceleration offers shells and leaves the worker alone");
        ReturnToMap();

        SetFixtureBalance(Game, shells: 20);
        int cost = Game.GetCropProgress(site, CurrentTime).Shells, idle = Game.AvailableResidentCount;
        Tap(ToScreen(site));
        Tap(new(774, 674));
        yield return true;
        Capture(prefix + "-quick-confirm");
        Tap(new(441, 462));
        Tap(ToScreen(site));
        Require(InManor && cost > 0 && Game.IsFinishingCrop(site, CurrentTime) && Game.BonusCurrency == 20 - cost &&
            Game.AvailableResidentCount == idle, "one payment, no repeat interaction or early release");
        testTime = testTime.AddMilliseconds(499);
        yield return true;
        Require(Game.GetPlot(site, CurrentTime) == CropStage.Watered && Game.AvailableResidentCount == idle,
            "paid crop still has its old frame and worker at 499 ms");
        testTime = testTime.AddMilliseconds(1);
        yield return true;
        Require(Game.GetPlot(site, CurrentTime) == CropStage.Mature && Game.AvailableResidentCount == idle + 1 &&
            Game.BonusCurrency == 20 - cost, "matures and releases one worker at 500 ms");
        Capture(prefix + "-quick-ripe");
        Tap(ToScreen(site));
        Require(Game.GetPlantId(site) == 0, "one tap collects the newly ripened crop");
        Console.WriteLine($"{prefix} seed shortcuts, scroll memory and {cost}-shell acceleration at 499/500 ms passed.");
    }

    private void VerifySeedRowPool()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var picker = (ManorListScroll)typeof(ManorApp).GetField("fieldList", hidden)!.GetValue(this)!;
        var pool = (UiVirtualListNode)typeof(ManorListScroll).GetField("scroll", hidden)!.GetValue(picker)!;
        Require(pool.Count == 25 && pool.Children.Count is > 0 and <= 7, "25 seed choices use at most seven row nodes.");
        Console.WriteLine($"Virtual seed picker: {pool.Count} items, {pool.Children.Count} live buttons.");

        var list = ManorListScroll.Rows(picker.Viewport);
        int result = -1, calls = 0;
        void Bind(int count) => list.SetRows(count, 179, i => i.ToString(), i => { result = i; calls++; });
        Bind(25);
        list.Pointer(UiPointerPhase.Down, new(810, 148), 9);
        Bind(26);
        list.Pointer(UiPointerPhase.Up, new(810, 148), 9);
        Require(calls == 0, "Refreshing a shelf must cancel its outstanding pointer.");
        list.ScrollToEnd();
        list.Pointer(UiPointerPhase.Down, new(810, 745), null);
        list.Pointer(UiPointerPhase.Up, new(810, 745), null);
        Require(result == 25 && calls == 1, "The last recycled row activates its current index once.");
        Bind(0);
        Require(list.Offset == 0, "An empty inventory resets its offset.");
    }

    private IEnumerable<bool> VerifyFields()
    {
        PrepareResidentCampaign();
        typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 14);
        Storage.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tile bed = Game.Map.Plots.Single(t => Game.GetPlantId(t) == FarmGame.SpinachId);
        Rect flag = CropFlagAt(bed);
        int count = Game.Spinach;
        var ready = Capture("field-ready");
        MatchScreenArt(ready, "ProductionFlag", flag.X, flag.Y + 49, 5, new(0, 49, flag.Width, flag.Height - 49));
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        Require(Game.Spinach == count + 1 && InManor && Game.GetPlantId(bed) == 0, "one tap on the real crop flag harvests exactly once");
        Tap(ToScreen(bed));
        yield return true;
        Require(ChoosingSeed, "an empty field opens its own native picker");
        VerifySeedRowPool();
        int paneOffset = 0;
        if (ResizeHudWindow is {} resize)
        {
            MatchScreenArt(Capture("field-seeds-4x3"), "FieldClose", 945, 10, 5);
            Loop.Post(() => resize(1248, 600));
            for (int frame = 0; frame < 90 && Viewport.PixelWidth != 1248; frame++) yield return true;
            Require(Viewport.PixelWidth == 1248 && Viewport.PixelHeight == 600 && ChoosingSeed, "resize the open field picker to 1248 × 600");
            yield return true;
            paneOffset = Viewport.EnclosingLogicalBounds.X + Viewport.EnclosingLogicalBounds.Width - Width;
            Require(paneOffset > 225, "the first seed row lies in the window's additional right space");
            Tap(new(802, 194));
            Require(InManor && Game.GetPlantId(bed) == 0, "the old row position is map space and dismisses without planting");
            Tap(ToScreen(bed));
            yield return true;
        }

        void TapPane(int x, int y) => Tap(new(x + paneOffset, y));
        int[] CapturePane(string name)
        {
            var saved = Capture(name, presented: paneOffset != 0);
            if (paneOffset == 0) return saved;
            int stride = PresentedFrameImage.Width;
            var originalPane = new int[Width * Height];
            for (int y = 0; y < Height; y++)
                saved.AsSpan(y * stride + stride - Width, Width).CopyTo(originalPane.AsSpan(y * Width, Width));
            return originalPane;
        }

        var seeds = CapturePane("field-seeds");
        MatchScreenArt(seeds, "FieldCrops", 772, 11, 5);
        MatchScreenArt(seeds, "FieldClose", 945, 10, 5);
        if (paneOffset != 0)
        {
            TapPane(980, 40);
            Require(InManor && Game.GetPlantId(bed) == 0, "the actual right-edge close button closes the picker");
            Tap(ToScreen(bed));
            yield return true;
        }
        void ScrollTouch(int y, InputTouchState state) => Input.Dispatch(InputEvent.Touch(new(9,
            new InputPoint(Viewport.Transform.LogicalToPixels((850 + paneOffset), y)),
            default, false, state)));
        ScrollTouch(657, InputTouchState.Pressed); ScrollTouch(243, InputTouchState.Moved); ScrollTouch(243, InputTouchState.Released);
        yield return true;
        var scrolled = CapturePane("field-seeds-scroll");
        Require(ChoosingSeed && Changed(seeds, scrolled, new(708, 106, 300, 550)) > 5000 && Game.GetPlantId(bed) == 0,
            "a touch scroll changes the visible crop rows without planting");
        TapPane(802, 557);
        yield return true;
        Require(ChoosingSeed && Game.GetPlantId(bed) == 0, "locked seeds do not spend currency");
        Tap(new(514, 462));
        Tap(new(473, 385));
        Require(InManor && Game.GetPlantId(bed) == 0, "tapping outside the selector dismisses without planting");
        Tap(ToScreen(bed));
        yield return true;
        var reopened = CapturePane("field-seeds-reopened");
        Require(Changed(scrolled, reopened, new(708, 106, 300, 550)) == 0,
            "reopening the ordinary crop selector resumes the same rows");
        ScrollTouch(520, InputTouchState.Pressed); ScrollTouch(341, InputTouchState.Moved); ScrollTouch(341, InputTouchState.Released);
        int beans = Game.Coins;
        TapPane(802, 670);
        yield return true;
        Require(ChoosingSeed && FocusedFieldSeedId == 3002 && Game.GetPlantId(bed) == 0 && Game.Coins == beans,
            "the persimmon card requires its object before it can charge or plant");
        Capture("field-seed-required-object", presented: paneOffset != 0);
        Tap(new(607, 462));
        Require(ChoosingSeed, "declining the offer stays in the selector");
        TapPane(802, 670);
        Tap(new(445, 462));
        yield return true;
        Require(!ChoosingSeed && !InManor, "confirming the prerequisite opens its store shelf");
        Capture("field-seed-required-shelf", presented: paneOffset != 0);
        Key(KeyCode.Escape);
        Require(InManor, "leaving the prerequisite shelf returns to the field");
        Tap(ToScreen(bed));
        ScrollTouch(120, InputTouchState.Pressed); ScrollTouch(740, InputTouchState.Moved); ScrollTouch(740, InputTouchState.Released);
        TapPane(802, 194);
        Require(InManor && Game.GetPlantId(bed) == FarmGame.SpinachId && Game.GetPlot(bed, CurrentTime) == CropStage.Planted,
            "choosing an unlocked seed on its row sows immediately");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].GrowsAt);
        base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Watered, "the resident waters without a second tap");
        testTime = testTime.AddSeconds(5);
        yield return true;
        Capture("field-watering", presented: paneOffset != 0);
        Tap(ToScreen(bed));
        yield return true;
        Require(ReadingCrop, "growing crops open information");
        var info = CapturePane("field-growing");
        MatchScreenArt(info, "FieldQuick", 710, 627, 6);
        MatchScreenArt(info, "FieldClose", 945, 10, 5);
        TapPane(726, 354);
        yield return true;
        Capture("field-remove-confirm", presented: paneOffset != 0);
        if (paneOffset != 0)
        {
            TapPane(980, 40);
            Require(ReadingCrop && Game.GetPlantId(bed) == FarmGame.SpinachId,
                "the centered confirmation blocks the shifted side panel controls");
        }
        Tap(new(600, 464));
        Require(ReadingCrop && Game.GetPlantId(bed) == FarmGame.SpinachId, "cancelled removal preserves the crop");
        TapPane(727, 354);
        Tap(new(441, 461));
        Require(InManor && Game.GetPlantId(bed) == 0 && Game.Spinach == count + 1, "confirmed removal clears without paying harvest");
        Tap(ToScreen(bed));
        Key(KeyCode.Return);
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt);
        yield return true;
        Tap(ToScreen(bed));
        Require(InManor && Game.GetPlantId(bed) == 0 && Game.Spinach == count + 2, "tap directly on mature soil works as well as the flag");
        Tap(ToScreen(bed));
        Key(KeyCode.Return);
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt).AddSeconds(300);
        yield return true;
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Withered, "a withered crop was retained until cleared");
        Tap(ToScreen(bed));
        Require(InManor && Game.GetPlantId(bed) == 0 && Game.Spinach == count + 2, "withered plants clear directly without reward");
        Console.WriteLine("D3D11 field inputs passed: flag, single-field chooser, automatic resident watering, info, remove/cancel, mature and withered.");
        if (paneOffset != 0)
            Console.WriteLine($"Wide field picker passed at {Viewport.PixelWidth} × {Viewport.PixelHeight}: right-edge close, touch scrolling, seed selection, crop info, and centered confirmation.");
    }
}
