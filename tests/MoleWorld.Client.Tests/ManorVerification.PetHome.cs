using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? PetHomeSession { get; init; }

    private IEnumerable<bool> VerifyPetHome(bool reload)
    {
        const int pet = 14508;
        const int house = FarmGame.PetHomeId;
        var sitesFile = Path.Combine(runRoot, "pet-site.txt");
        if (!reload) SupplyWarehouseFunds();
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tile site;
        if (!reload)
        {
            int balance = Game.BonusCurrency;
            int initialLevel = Game.Level, initialXp = Game.Experience;
            int medalShells = 0;
            int PromotionShells() => Enumerable.Range(initialLevel + 1, Game.Level - initialLevel).Sum(FarmGame.LevelShellReward);
            Game.MedalAwarded += id => medalShells += ManorAchievements.All.Single(m => m.Id == id).Shells;
            Key((KeyCode)'B'); SelectStoreItem(pet); Tap(new(266,683));
            Require(Game.ActivePets.Count == 0 && Game.Experience == initialXp && Game.BonusCurrency == balance,
                "Opening the shell confirmation does not buy a pet");
            yield return true;
            MatchScreenArt(Capture("pet-home-confirm"), "TravelConfirm", 386, 438, 8);
            Tap(new(447, 464));
            Require(InManor && !EditingObject && Game.ActivePets is [{ Id: pet }] && Game.Experience >= initialXp + 1000 &&
                Game.BonusCurrency == balance - 75 + medalShells + PromotionShells(), "original shelf charges 75 shells and awards 1000 purchase XP");
            var turtle = Game.ActivePets.Single();
            Require(!Game.StorePet(pet) && !Game.CanSelectConstruction(pet), "pet is an actor and requires a physical pet house to store");
            int xp = Game.Experience;
            Require(Game.ClaimPetGift(turtle.Key, CurrentTime) == 515 && Game.Experience == xp + 515 &&
                Game.ClaimPetGift(turtle.Key, CurrentTime) == 0, "500 base turtle gift XP includes the 3% member bonus and settles once");
            Key((KeyCode)'B'); SelectStoreItem(house); Tap(new(266,683));
            Require(Game.SelectedConstructionId == house && InManor, "buy the pet house from its original shelf for map placement");
            byte[] save = Game.Save();
            var possible = from x in Enumerable.Range(1, Game.Map.Width - 2) from y in Enumerable.Range(1, Game.Map.Height - 2)
                           let tile = new Tile(x, y) let p = ToScreen(tile)
                           where !Game.Map.IsPlot(tile) && p.X > 260 && p.X < 700 && p.Y > 330 && p.Y < 570
                           orderby Vector2.DistanceSquared(p, new(600,470)) select tile;
            site = possible.First(t => FarmGame.TryLoad(Game.Map, save, CurrentTime, out var copy) && copy.PlaceConstruction(t, CurrentTime));
            PlaceOnMap(site);
            for (int i = 0; i < 120 && Game.GetLand(site) != LandStage.Ready; i++) base.OnUpdate(TimeSpan.FromSeconds(.2));
            Require(Game.GetStructureId(site) == house && Game.GetLand(site) == LandStage.Ready && Game.BonusCurrency == balance - 225 + medalShells + PromotionShells(),
                $"purchase at {site}: actual id={Game.GetStructureId(site)}, stage={Game.GetLand(site)}, shells={Game.BonusCurrency}, original={balance}, medals={medalShells}, draft={EditingObject}/{PreviewTile}, status={Game.Status}");
            if (EditingObject) Key(KeyCode.Escape);
            File.WriteAllText(sitesFile, $"{site.X} {site.Y}");
        }
        else
        {
            var xy = File.ReadAllText(sitesFile).Split(' ').Select(int.Parse).ToArray();
            site = new(xy[0],xy[1]);
            Require(Game.ActivePets.Count == 0 && Game.PetHomeStock() is [{Id: pet, Stored: 1, Total: 1}], "cold process restores a single stored turtle");
        }
        for (int i = 0; i < 40 && DisplayedManorLevel.HasValue; i++)
        {
            Key(KeyCode.Return);
            yield return true;
        }
        var foot = ToScreen(site);
        Tap(foot);
        Require(InBuildingInfo && InformationBuildingSite == site, $"map tap {foot} opens pet-house BuildingView, manor={InManor} level={DisplayedManorLevel}, selected={InformationBuildingSite}, house={Game.GetStructureId(site)}");
        yield return true;
        if (!reload) Capture("pet-house-entrance");
        Tap(new(854,657));
        Require(InPetHome, "warehouse button opens original animal recycler");
        yield return true;
        if (!reload)
        {
            Capture("pet-home-active");
            Tap(new(920,284)); Tap(new(920,284));
            Require(Game.ActivePets.Count == 0 && Game.PetHomeStock() is [{Id: pet, Stored: 1, Total: 1}], "store one, reject second store");
            yield return true; Capture("pet-home-stored");
        }
        else
        {
            Tap(new(985,284)); Tap(new(985,284));
            var turtle = Game.ActivePets.Single();
            Require(Game.PetHomeStock() is [{Id: pet, Stored: 0, Total: 1}] && !Game.PetGiftReady(turtle.Key, CurrentTime),
                "release one, reject duplicate release and reset gift timer");
            Require(!Game.PetGiftReady(turtle.Key, CurrentTime.AddDays(1).AddMilliseconds(-1)) &&
                Game.PetGiftReady(turtle.Key, CurrentTime.AddDays(1)), "24h original turtle gift boundary");
            yield return true; Capture("pet-home-released");
        }
        Tap(new(975,43));
        Require(InManor && !InBuildingInfo && !InPetHome, "close returns directly to the live map");
        yield return true;
        Console.WriteLine($"D3D11 pet home {(reload ? "reload and release" : "shop and store")}: {site}, {Game.BonusCurrency} shells, {Game.ActivePets.Count} visible turtle(s).");
    }

}
