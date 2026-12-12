using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? UpgradeSession { get; init; }
    private IEnumerable<bool> VerifyBuildingUpgrade(bool reload)
    {
        Tile home = new(94, 9);
        var receipt = Path.Combine(runRoot, "upgrade-balances.txt");
        using var art = new ManorContent(Resources);
        var manor = ManorScene.Load(art.Data("Manor_home"));
        if (!reload)
        {
            var farm = FarmGame.CreateEstate(manor.Map, CurrentTime, [new(home, 5001, 0, 4, 0)]);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(farm, 22);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 400000) && farm.BeginCutFruit() &&
                farm.CompleteCutFruit(1, 0, 5000), "fund an isolated grade-one house through game rewards");
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        void MatchHouse(int[] pixels, int grade)
        {
            var frame = art.Catalog.Structure(5001, grade)!.Value;
            Vector2 foot = ToScreen(home) + manor.BedFoot(home) - manor.Center(home);
            int x = (int)MathF.Round(foot.X - frame.Source.Width * .5f);
            int y = (int)MathF.Round(foot.Y - frame.Source.Height);
            MatchScreenArt(pixels, frame.Id, x, y, 8, frame.Source);
        }
        if (reload)
        {
            string balances = $"{Game.Coins} {Game.BonusCurrency} {Game.HousedResidentCount}";
            Require(Game.GetUpgradeLevel(home) == 2 && Game.OwnedCount(FarmGame.EngineeringRoomId) == 1 &&
                balances == File.ReadAllText(receipt), "both upgrade payments and residents survive a player restart");
            for (int i = 0; i < 13; i++) { base.OnUpdate(TimeSpan.FromSeconds(.22)); yield return true; }
            Require(HouseSmokeParticles(home) is > 0 and <= 3 && IdleResidentActors.Length == Game.AvailableResidentCount,
                "the upgraded chimney and residents return after reload");
            MatchHouse(Capture("house-upgraded-map-reload"), 2);
            var point = ToScreen(home);
            File.WriteAllText(Path.Combine(runRoot, "house-screen.txt"), $"{(int)point.X},{(int)point.Y}");
            Tap(point); yield return true; Capture("house-upgraded-reload");
            Key(KeyCode.Escape);
            var destination = (from x in Enumerable.Range(home.X - 8, 17)
                               from y in Enumerable.Range(home.Y - 5, 11)
                               let tile = new Tile(x, y)
                               where tile != home && Game.CanPreviewPlacement(home, tile, 5001, false, false)
                               select tile).First();
            Require(Game.MoveStructure(home, destination, CurrentTime), "move the upgraded house in the isolated estate");
            yield return true;
            Require(HouseSmokeParticles(home) == 0, "moving the house discards its old smoke particles on layout refresh");
            Require(Game.MoveStructure(destination, home, CurrentTime), "move it back without changing its grade");
            yield return true;
            Require(HouseSmokeParticles(home) == 0, "moving back starts a fresh chimney emitter");
            Console.WriteLine("D3D11 house upgrade cold reload: grade-three art, chimney, residents and both payments restored. Moving clears chimney particles.");
            yield break;
        }
        Tap(ToScreen(home));
        Require(InBuildingInfo, "clicking the house opens its original info");
        Tap(new(854, 657));
        yield return true; Capture("engineering-room-required");
        Tap(new(433, 466)); yield return true; Capture("engineering-room-in-shop");
        Tap(new(266, 683));
        Require(InManor && Game.SelectedConstructionId == FarmGame.EngineeringRoomId, "the original prompt selects the engineering room on its shelf");
        Tile site = FindVisibleBuildSite();
        PlaceOnMap(site);
        Require(Game.GetLand(site) == LandStage.Building && Game.GetBuildingUpgradeOffer(home).Lock == BuildingUpgradeLock.EngineeringRoom,
            "engineering room must be completed");
        FinishBoughtWorksite(site);
        yield return true;
        int coins = Game.Coins, shells = Game.BonusCurrency, residents = Game.HousedResidentCount;
        int[] initialActors = IdleResidentActors.Select(actor => actor.Id).ToArray();
        Require(HouseSmokeParticles(home) == 0, "an unupgraded home starts without chimney smoke");
        Tap(ToScreen(home)); Tap(new(854, 657));
        Require(InManor && Game.GetUpgradeLevel(home) == 1 && Game.Coins == coins - 500 && Game.BonusCurrency == shells &&
            Game.HousedResidentCount == residents + 1, "first upgrade spends 500 beans and houses one resident");
        var added = IdleResidentActors.Single(actor => !initialActors.Contains(actor.Id));
        Require(IdleResidentActors.Length == initialActors.Length + 1 && added.BornAt is {} born &&
            LastResidenceBirth is {} birth && birth.House == home && birth.BornTile == born && !Game.IsWalkBlocked(born),
            "one visible resident is created immediately in the walkable birth area");
        yield return true; MatchHouse(Capture("house-upgraded-beans"), 1);
        for (int i = 0; i < 13; i++) { base.OnUpdate(TimeSpan.FromSeconds(.22)); yield return true; }
        Require(HouseSmokeParticles(home) is > 0 and <= 3, "the upgraded chimney continuously emits the retail smoke");
        Capture("house-upgraded-smoke");
        base.OnUpdate(TimeSpan.FromSeconds(3.1));
        Tap(ToScreen(home)); Tap(new(854, 657));
        yield return true; Capture("shell-upgrade-confirmation");
        Tap(new(611, 466));
        Require(InBuildingInfo && Game.GetUpgradeLevel(home) == 1 && Game.BonusCurrency == shells, "cancel preserves house and shells");
        Tap(new(854, 657)); Key(KeyCode.Return);
        Require(InManor && Game.GetUpgradeLevel(home) == 2 && Game.Coins == coins - 500 && Game.BonusCurrency == shells - 4 &&
            Game.HousedResidentCount == residents + 2 && Game.GetBuildingUpgradeOffer(home).Price == 0,
            "second upgrade spends four shells once and caps the house at grade three");
        Require(IdleResidentActors.Length == initialActors.Length + 2, "the shell upgrade also creates one visible resident");
        yield return true; MatchHouse(Capture("house-upgraded-shells"), 2);
        File.WriteAllText(receipt, $"{Game.Coins} {Game.BonusCurrency} {Game.HousedResidentCount}");
        Console.WriteLine("D3D11 house upgrade: 500 beans and four shells, two visible residents, chimney smoke, and persisted receipts passed.");
    }

    private Tile FindVisibleBuildSite() =>
        PickVisibleTile(tile => Game.CanPreviewPlacement(null, tile, Game.SelectedConstructionId, false, false),
            new Vector2(512, 450));
}
