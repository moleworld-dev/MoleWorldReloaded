using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? RemodelSession { get; init; }

    private IEnumerable<bool> VerifyHouseRemodel(bool fromDisk)
    {
        Tile house = new(94, 9); // Third-grade red house supplied by the original home map.
        string account = Path.Combine(runRoot, "remodel-balances.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        if (!fromDisk)
        {
            PrepareResidentCampaign();
            typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        void Open()
        {
            Tap(ToScreen(house));
            Tap(new(854, 717));
            Require(InHouseRemodel, "touching the house and its original remodel button opens DecorateRoomLayer");
        }
        void Focus(int design)
        {
            for (int i = 0; i < 26 && FocusedRemodelId != design; i++) Key(KeyCode.Down);
            Require(FocusedRemodelId == design, $"the catalog lists design {design}");
        }
        void RequirePopulation() => Require(Game.GetUpgradeLevel(house) == 2 && Game.ResidentCount == 3 &&
            Game.HousedResidentCount == 3, "remodelling preserves the third house grade and three housed residents");
        void CheckRemodelFeedback(string capture, string currency, string cost)
        {
            Vector2 foot = ToScreen(house) + scene.BedFoot(house) - scene.Center(house);
            int[] frame = Capture(capture);
            MatchMapAmount(art, frame, foot - new Vector2(18, 69), currency, cost);
            MatchMapAmount(art, frame, foot - new Vector2(18, 45), "FieldXp", "+200");
            MatchMapAmount(art, frame, foot - new Vector2(18, 5), "HudMole", "+1", absent: true);
        }
        RequirePopulation();
        if (fromDisk)
        {
            int[] before = File.ReadAllLines(account).Select(int.Parse).ToArray();
            Require(Game.GetStructureId(house) == 5010 && Game.Coins == before[0] && Game.BonusCurrency == before[1] &&
                Game.Experience == before[2], "the shell-exclusive house and every economic field survive process restart");
            Open();
            Focus(5001); Key(KeyCode.Return); yield return true;
            MatchScreenArt(Capture("housing-premium-to-common"), "TravelConfirm", 386, 438, 8);
            Tap(new(612, 464)); yield return true;
            Require(InHouseRemodel && Game.GetStructureId(house) == 5010 && Game.Coins == before[0],
                "declining the warning keeps the premium house");
            Key(KeyCode.Return); yield return true;
            Tap(new(447, 464)); yield return true;
            if (InWiltWarning || InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
            Require(InManor && Game.GetStructureId(house) == 5001 && Game.Coins == before[0] - 500 &&
                Game.BonusCurrency == before[1] && Game.Experience == before[2] + 200,
                $"confirming applies precisely one coin rebuild: manor={InManor}, id={Game.GetStructureId(house)}, " +
                $"coins={before[0]}->{Game.Coins}, shells={before[1]}->{Game.BonusCurrency}, xp={before[2]}->{Game.Experience}");
            RequirePopulation();
            Capture("housing-returned-red-house");
            Console.WriteLine("Windows D3D11 shell-exclusive house restart, premium-to-common cancel/confirm and grade conservation passed.");
            yield break;
        }
        Open();
        Require(Game.HouseRemodelOptions(house).Count == 23 && FocusedRemodelId == 5010, "retail red-house design count and order");
        Tap(new(917, 197)); yield return true;
        MatchScreenArt(Capture("housing-no-shells"), "TravelCancel", 551, 438, 8);
        Tap(new(612, 464));
        Focus(5002); Key(KeyCode.Return); yield return true;
        MatchScreenArt(Capture("housing-level-lock"), "TravelConfirm", 459, 438, 8);
        Tap(new(520, 462));
        Require(InHouseRemodel && Game.GetStructureId(house) == 5001 && Game.BonusCurrency == 0, "locks cannot change the house");
        Key(KeyCode.Escape); yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "closing the selector also closes the original building window");

        // Isolate purchases from progression time. All actual choices and charging below use player input.
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(Game, 2950);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 12);
        // Advancing an active minute makes the achievement evaluator observe the controlled fixture.
        Game.UpdateAchievements(60);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(Game, 499);
        Open(); Focus(5002); Key(KeyCode.Return); yield return true;
        MatchScreenArt(Capture("housing-no-coins"), "TravelConfirm", 386, 438, 8);
        Tap(new(612, 464)); Key(KeyCode.Escape); yield return true;
        Require(InManor && Game.Coins == 499 && Game.GetStructureId(house) == 5001,
            "the insufficient-coin prompt can be dismissed without paying or exchanging");
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(Game, 1600);
        Game.UpdateAchievements(60);
        int xp = Game.Experience, coins = Game.Coins, shells = Game.BonusCurrency;
        Open(); yield return true;
        var list = Capture("housing-remodel-list");
        MatchScreenArt(list, "FieldHeader", 814, 66, 8, new(0, 66, 175, 30));
        var scales = Render.ScreenScales;
        void Touch(int x, int y, InputTouchState state) => Input.Dispatch(InputEvent.Touch(new(41,
            new(scales.TransX + scales.ScaleRatioX * x, scales.TransY + scales.ScaleRatioY * y), default, false, state)));
        Touch(919, 674, InputTouchState.Pressed); Touch(919, 298, InputTouchState.Moved); Touch(919, 298, InputTouchState.Released);
        yield return true;
        Require(InHouseRemodel && Game.BonusCurrency == shells, "touch scrolling cannot buy a house");
        Key(KeyCode.Down); Focus(5002); Key(KeyCode.Return); yield return true;
        Require(InManor && Game.GetStructureId(house) == 5002 && Game.Coins == coins - 500 &&
            Game.Experience == xp + 200 && Game.BonusCurrency == shells,
            $"common rebuild, inManor={InManor}, id={Game.GetStructureId(house)}, coins={coins}->{Game.Coins}, xp={xp}->{Game.Experience}, shells={shells}->{Game.BonusCurrency}");
        RequirePopulation();
        CheckRemodelFeedback("housing-coin-remodel-feedback", "FieldGold", "-500");
        base.OnUpdate(TimeSpan.FromSeconds(3.1)); yield return true;
        Open(); Tap(new(917, 197)); yield return true;
        MatchScreenArt(Capture("housing-shell-confirmation"), "TravelConfirm", 386, 438, 8);
        Tap(new(612, 464)); yield return true;
        Require(InHouseRemodel && Game.GetStructureId(house) == 5002 && Game.BonusCurrency == shells, "shell purchase cancels cleanly");
        Tap(new(917, 197)); Tap(new(447, 464)); yield return true;
        Require(InManor && Game.GetStructureId(house) == 5010 && Game.Coins == coins - 500 &&
            Game.BonusCurrency == shells - 4 && Game.Experience == xp + 400, "premium remodel charges exactly four shells and 200 XP");
        RequirePopulation();
        CheckRemodelFeedback("housing-gold-house", "FieldShell", "-4");
        File.WriteAllLines(account, [Game.Coins.ToString(), Game.BonusCurrency.ToString(), Game.Experience.ToString()]);
        Console.WriteLine("Windows D3D11 housing entry, both locks, original list, scroll, ordinary and shell remodel passed.");
    }
}
