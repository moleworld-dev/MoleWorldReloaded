using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? IslandAccountSession { get; init; }

    private IEnumerable<bool> VerifyIslandAccount(bool restart)
    {
        const string oldIslandKey = "manor/golden-island.json";
        const long arrival = 1800076500;
        const int openingBeans = 63580, openingShells = 40, openingXp = 269499;
        const int finalBeans = openingBeans + 1080 - 2000 + 1000;
        const int finalShells = openingShells - 24 + 1;
        const int finalXp = openingXp + 2160 + 500;
        testTime = DateTimeOffset.FromUnixTimeSeconds(arrival + (restart ? 60 : 0));
        using var content = new ManorContent(Resources);
        byte[] oldIsland = """{"Coins":780,"Potatoes":7,"Experience":123,"HouseLevel":3}"""u8.ToArray();
        if (!restart)
        {
            using var source = typeof(ManorVerification).Assembly.GetManifestResourceStream("Tests.Island872Cafe.json")!;
            var island = JsonSerializer.Deserialize(source, IslandJson.Default.IslandSave)!;
            island.SharedAccount = true;
            island.HasCollected = true;
            island.HouseReady = arrival - 60;
            island.Popularity = 160000;
            island.Story = new IslandStoryProgress { LastQuestChapter = 2 };
            var scene = ManorScene.Load(content.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            SetFixtureBalance(fixture, openingBeans, openingXp, openingShells);
            fixture.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
            SetFixtureBalance(fixture, openingBeans, openingXp, openingShells);
            fixture.SetGoldenIslandSave(JsonSerializer.Serialize(island, IslandJson.Default.IslandSave));
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(18));
            Storage.UserData.Write(oldIslandKey, oldIsland);
        }

        static IslandSave ReadIsland(string? data) =>
            JsonSerializer.Deserialize(data ?? throw new InvalidDataException("No embedded island save."), IslandJson.Default.IslandSave)!;
        void Wallet(int beans, int shells, int xp, string action) =>
            Require(Game.Coins == beans && Game.BonusCurrency == shells && Game.Experience == xp,
                $"{action}: expected {beans} beans/{shells} shells/{xp} XP, got {Game.Coins}/{Game.BonusCurrency}/{Game.Experience}");
        void LegacyPreserved() => Require(Storage.UserData.Read(oldIslandKey)?.AsSpan().SequenceEqual(oldIsland) == true,
            "the stale standalone island JSON remains byte-identical");
        void SwitchSlot(int y)
        {
            Key((KeyCode)'T'); Tap(new(815,44)); Tap(new(512,y));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.Level == 18, "enter the saved home estate from the title");
        LegacyPreserved();
        if (restart)
        {
            Wallet(finalBeans, finalShells, finalXp, "cold home after both transactions");
            var recovered = ReadIsland(Game.GoldenIslandSave);
            Require(recovered.HouseLevel == 2 && recovered.HouseUpgradeReady == 0 &&
                recovered.HouseReady == arrival + 43200 && recovered.MedalDates[2] == arrival,
                "relaunch keeps the upgrade, collection cooldown and original island medal date");
            CheckIslandWalletHud(Capture("home-wallet-after-restart"), content, finalBeans, finalShells);
            SwitchSlot(376); yield return true;
            Require(InManor && Game.Level == 1 && string.IsNullOrEmpty(Game.GoldenIslandSave),
                "the new estate has no island progress even with a stale standalone island JSON in the profile");
            Wallet(300, 0, 0, "untouched second estate");
            CheckIslandWalletHud(Capture("separate-estate-wallet"), content, 300, 0);
            SwitchSlot(225); yield return true;
            Wallet(finalBeans, finalShells, finalXp, "switch back to the original estate");
            Require(ReadIsland(Game.GoldenIslandSave).MedalDates[2] == arrival, "the original estate still owns the upgraded house");
            LegacyPreserved();
            Console.WriteLine($"Cold process: {finalBeans} beans, {finalShells} shells, {finalXp} XP. Grade 2, twelve-hour cooldown and medal #2 persisted. The second estate had 300/0/0, switching back restored the first wallet.");
            yield break;
        }

        Wallet(openingBeans, openingShells, openingXp, "enter the home with its persisted wallet");
        CheckIslandWalletHud(Capture("home-wallet-before-flight"), content, openingBeans, openingShells);
        Key((KeyCode)'T'); Tap(new(96,433)); Tap(new(447,464)); yield return true;
        var view = ActiveIslandView ?? throw new InvalidDataException("The seaplane did not arrive on the owner's island.");
        Require(!InIslandStory && ReadIsland(view.ExportSave()).HouseLevel == 1, "arrival restores the house from the owning estate");
        Wallet(openingBeans, openingShells, openingXp, "the island arrival keeps the persisted wallet");
        CheckIslandWalletHud(Capture("island-wallet-on-arrival"), content, openingBeans, openingShells);
        var flag = view.HouseFlagBounds();
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2)); yield return true;
        Wallet(openingBeans + 1080, openingShells, openingXp + 2160, "collect one house payout at tier three");
        Require(ReadIsland(view.ExportSave()).HouseReady == arrival + 43200, "receiving the payout starts the original cooldown");
        Tap(view.HouseScreenPoint()); yield return true;
        Require(view.InRestaurant, "the same house opens its upgrade panel");
        Tap(new(847,699)); Tap(new(447,464)); yield return true;
        Wallet(openingBeans + 1080 - 2000, openingShells, openingXp + 2160, "pay the house upgrade price from the common wallet");
        Require(ReadIsland(view.ExportSave()).HouseUpgradeReady == arrival + 86400, "grade two is under construction");
        Tap(new(776,699)); yield return true;
        MatchScreenArt(Capture("island-shell-price"), "TravelConfirm", 386, 438, 8);
        Tap(new(447,464)); yield return true;
        var house = ReadIsland(view.ExportSave());
        Require(house.HouseLevel == 2 && house.HouseUpgradeReady == 0 && house.MedalDates[2] == arrival,
            "24 shells finish the upgrade and award the island's grade-two medal");
        Wallet(finalBeans, finalShells, finalXp, "medal #2 pays 1000 beans, one shell and 500 XP");
        Tap(new(979,44)); Key(KeyCode.Escape); yield return true;
        Require(InManor, "return to the manor after the medal payout");
        Wallet(finalBeans, finalShells, finalXp, "main manor shows the same account on returning");
        CheckIslandWalletHud(Capture("home-wallet-on-return"), content, finalBeans, finalShells);
        LegacyPreserved();
        Console.WriteLine($"Estate opened with {openingBeans}/{openingShells}/{openingXp}. House paid 1080 beans and 2160 XP. Upgrade cost 2000 beans and 24 shells; island medal paid 1000 beans/1 shell/500 XP. Returned with {finalBeans}/{finalShells}/{finalXp}.");
    }

    private void CheckIslandWalletHud(int[] screen, ManorContent content, int beans, int shells)
    {
        using var hud = new ManorHud(Fonts, content);
        using var target = Render.GraphicsDriver.CreateRenderTarget(228, 150);
        hud.DrawUserBoard(Render.CreateGraphics(target), "", 0, Game.Level, Game.Experience, beans, shells, 1, 1, false);
        var reference = new int[target.Width * target.Height];
        Render.GraphicsDriver.GetImageData(target, reference);
        // Only compare the ink area of the two balances, which is shared by both HUDs.
        foreach (var region in new[] { new Rect(67,113,48,18), new Rect(154,113,40,18) })
        {
            int matching = 0, ink = 0;
            for (int y = region.Y; y < region.Y + region.Height; y++)
                for (int x = region.X; x < region.X + region.Width; x++)
                {
                    int expected = reference[y * target.Width + x];
                    if ((expected & 255) > 160 || ((expected >> 8) & 255) > 64) continue;
                    ink++;
                    if (screen[y * Width + x] == expected) matching++;
                }
            Require(ink >= 5 && matching >= ink * .95, $"screen shows {beans} beans and {shells} shells ({matching}/{ink} glyph pixels)");
        }
    }
}
