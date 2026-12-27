using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool HousingShortageSession { get; init; }

    private IEnumerable<bool> VerifyHousingShortage()
    {
        const int houseId = 5001;
        Tile house = new(94, 9);
        using var art = new ManorContent(Resources);
        var map = ManorScene.Load(art.Data("Manor_home")).Map;
        var catalog = ManorCatalog.Default;
        var houseCells = map.Footprint(house, catalog.FindItem(houseId)!).ToHashSet();
        var engineering = catalog.FindItem(FarmGame.EngineeringRoomId)!;
        Tile room = map.Plots.First(site => map.Footprint(site, engineering)
            .All(cell => map.Contains(cell) && cell != map.Spawn && !houseCells.Contains(cell)));
        var fixture = FarmGame.CreateEstate(map, CurrentTime, [new(house, houseId, 0, 4, 0), new(room, engineering.Id, 0, 4, 0)]);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 22);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(fixture, 11_350);
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(fixture, 11_350);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(fixture, 0);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(fixture, 5);
        Storage.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));

        PrepareResidentCampaign();
        typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
        EnterWithPrimaryTouch();
        yield return true;
        base.OnActiveChanged(true);
        bool soundDevice = Audio != null;
        void CheckSound(int sound)
        {
            if (soundDevice) Require(PlayingFarmSound(sound), $"housing action plays original sound {sound}");
        }
        int residents = Game.HousedResidentCount;
        Require(InManor && Game.GetBuildingUpgradeOffer(house) is { Price: 500, Lock: BuildingUpgradeLock.Coins } &&
            Game.CanClaimLevelGift(10), $"need a finished house and engineering room, level 10, no beans and five shells. " +
            $"Manor {InManor}, quest page {InMainQuestDialog}, level {Game.Level}, offer {Game.GetBuildingUpgradeOffer(house)}, " +
            $"engineering rooms {Game.OwnedCount(engineering.Id)}, beans {Game.Coins}, shells {Game.BonusCurrency}, room {room}");

        void OpenHouse()
        {
            Tap(ToScreen(house));
            Require(InBuildingInfo, "reopen the original house");
        }

        void Check(int grade, int beans, int shells)
        {
            Require(Game.GetStructureId(house) == houseId && Game.GetUpgradeLevel(house) == grade &&
                Game.Coins == beans && Game.BonusCurrency == shells && Game.HousedResidentCount == residents + grade,
                $"expected house grade {grade}, {beans} beans and {shells} shells, saw grade {Game.GetUpgradeLevel(house)}, {Game.Coins} beans and {Game.BonusCurrency} shells");
        }

        OpenHouse();
        Tap(new(854, 657)); CheckSound(37); yield return true;
        MatchScreenArt(Capture("01-coins-shortage"), "TravelCancel", 551, 438, 8);
        Tap(new(611, 466)); CheckSound(38);
        Require(InBuildingInfo, "cancel the bean shortage and stay in the house panel");
        Check(0, 0, 5);
        Tap(new(854, 657));
        base.OnActiveChanged(false);
        base.OnActiveChanged(true);
        Tap(new(447, 466)); CheckSound(37); yield return true;
        Capture("02-shell-exchange");
        Check(0, 0, 5);
        Tap(new(266, 683)); yield return true;
        Check(0, 0, 5);
        Tap(new(447, 464)); yield return true;
        Check(0, 500, 0);
        Require(InManor, "confirming the bean exchange returns to the manor");
        OpenHouse();
        Tap(new(854, 657)); yield return true;
        Require(InManor, "the bean payment closes the house panel");
        Check(1, 0, 0);

        OpenHouse();
        Tap(new(854, 657)); yield return true;
        MatchScreenArt(Capture("03-shells-shortage"), "TravelCancel", 551, 438, 8);
        Tap(new(611, 466));
        Require(InBuildingInfo, "cancel the shell shortage and stay in the house panel");
        Check(1, 0, 0);
        Tap(new(854, 657)); Tap(new(447, 466)); yield return true;
        Require(InShellStore && !Game.HasClaimedLevelGift(10), "a shell shortage selects the first shell pack");
        Capture("04-shell-store");
        Key(KeyCode.Escape);
        Key(KeyCode.Tab); Key((KeyCode)'A'); Tap(new(275, 458)); yield return true;
        MatchScreenArt(Capture("04-level-gift"), "LevelGiftTake", 374, 542, 8);
        Require(!Game.HasClaimedLevelGift(10), "opening the original gift board does not claim a reward");
        Check(1, 0, 0);
        int xp = Game.Experience;
        int jade = Game.CouponCount(100014);
        Tap(new(428, 564)); Tap(new(428, 564)); yield return true;
        Check(1, 400, 4);
        Require(Game.HasClaimedLevelGift(10) && Game.Experience == xp + 400 && Game.CouponCount(100014) == jade + 20,
            "manual level-10 claim pays 400 beans, four shells, 400 XP and twenty jade once");
        Key(KeyCode.Escape);
        Tap(new(986, 35));
        Require(InManor, "leave the gift board and activity list for the manor");
        OpenHouse();
        Tap(new(854, 657)); Tap(new(447, 466)); Tap(new(447, 466));
        yield return true;
        Check(2, 400, 0);
        Require(Game.GetBuildingUpgradeOffer(house).Lock == BuildingUpgradeLock.Unavailable,
            "the same house paid four shells once and reached its final grade");
        Capture("05-house-funded-and-upgraded");
        Console.WriteLine($"Housing shortage passed: cancel both prompts, exchange five shells for 500 beans, claim the level-10 gift once, and pay both upgrade prices once. Audio device: {soundDevice}.");
    }
}
