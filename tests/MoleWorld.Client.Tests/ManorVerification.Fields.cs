using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FieldSession { get; init; }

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
        var scales = Render.ScreenScales;
        int paneOffset = 0;
        if (ResizeHudWindow is {} resize)
        {
            MatchScreenArt(Capture("field-seeds-4x3"), "FieldClose", 945, 10, 5);
            Loop.Post(() => resize(1248, 600));
            for (int frame = 0; frame < 90 && scales.Width != 1248; frame++) yield return true;
            Require(scales.Width == 1248 && scales.Height == 600 && ChoosingSeed, "resize the open field picker to 1248 × 600");
            yield return true;
            paneOffset = (int)MathF.Ceiling(scales.InvMapTouchX(scales.Width) - .001f) - Width;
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
            new InputPoint(scales.TransX + (850 + paneOffset) * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY),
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
            Console.WriteLine($"Wide field picker passed at {scales.Width} × {scales.Height}: right-edge close, touch scrolling, seed selection, crop info, and centered confirmation.");
    }
}
