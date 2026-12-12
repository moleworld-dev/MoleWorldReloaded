using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool RanchAnimalsSession { get; init; }
    internal bool RanchDuckSession { get; init; }

    private IEnumerable<bool> VerifyRanchDuck()
    {
        const int duck = 10003, table = 9003, dairyCow = 14164;
        var tableSite = new Tile(94, 9);
        var cowSite = new Tile(86, 15);
        testTime = new(2026, 1, 1, 2, 0, 0, TimeSpan.Zero);
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var estate = FarmGame.CreateEstate(scene.Map,CurrentTime,[new(tableSite,table,0,4,0),new(cowSite,dairyCow,0,4,0)]);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(estate,109850);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate,60);
        Storage!.UserData.Write("manor/home.bin",estate.Save());
        Storage.UserData.Write("manor/home-level.bin",BitConverter.GetBytes(estate.Level));
        EnterWithPrimaryTouch();
        yield return true;
        Require(InManor && Game.Level is >= 16 and < 19 && Game.ActiveQuestId == 60 && Game.QuestProgress == 0,
            $"Start with the active duck quest before the ranch unlocks (manor={InManor}, task={Game.ActiveQuestId}, level={Game.Level}, XP={Game.Experience}, progress={Game.QuestProgress})");
        base.OnActiveChanged(true);
        var cameraBeforeTap = ManorCameraReference();
        Tap(ToScreen(tableSite));
        Require(InManor && ManorCameraReference() == cameraBeforeTap && PlayingFarmSound(32) == (Audio != null),
            "The finished yellow long table keeps the manor view open and plays the default construction touch");
        yield return true;
        Capture("finished-yellow-long-table");

        Tap(new(946, 711));
        SelectStoreItem(duck);
        yield return true;
        Capture("duck-shop");
        Tap(new(266, 683));
        Require(InManor && Game.SelectedConstructionId == duck, "Buy the original duck through its shop card");
        int coins = Game.Coins, beforePurchase = Game.Experience, workers = Game.AvailableResidentCount;
        var site = (from x in Enumerable.Range(0, Game.Map.Width)
                    from y in Enumerable.Range(0, Game.Map.Height)
                    let tile = new Tile(x, y)
                    let point = ToScreen(tile)
                    where InMapView(point) &&
                          Game.CanPreviewPlacement(null,tile,duck,false,false)
                    orderby Vector2.DistanceSquared(point,new Vector2(730,430))
                    select tile).First();
        PlaceOnMap(site);
        Require(Game.GetStructureId(site) == duck && Game.GetLand(site) == LandStage.Ready && Game.OwnedCount(duck) == 1 &&
            Game.QuestProgress == 1 && Game.CanClaimQuest && Game.Coins == coins - 100 && Game.Experience == beforePurchase + 16 &&
            ManorCameraReference() == cameraBeforeTap && Game.AvailableResidentCount == workers,
            "The green check immediately places one duck, credits quest 60, deducts 100 beans and pays 16 XP without a worker");
        yield return true;
        if (!InManor) Key(KeyCode.Escape);
        Require(InManor, "Close the quest completion prompt to touch the duck in the manor");
        int experience = Game.Experience;
        Tap(ToScreen(site));
        Require(InManor && ManorCameraReference() == cameraBeforeTap && PlayingFarmSound(duck) == (Audio != null) &&
            Game.GetProduction(site,CurrentTime) == null && Game.Experience == experience && Game.Coins == coins - 100,
            "Touching the placed duck plays its original voice and leaves the camera and rewards unchanged");
        yield return true;
        Capture("duck-placed-touch");

        Tap(ToScreen(cowSite));
        Require(InManor && ManorCameraReference() == cameraBeforeTap && PlayingFarmSound(10005) == (Audio != null) &&
            Game.GetProduction(cowSite,CurrentTime) is { RemainingSeconds: > 0 } && Game.Experience == experience,
            "A cooling dairy cow plays its own sound with no payout or camera movement");
        testTime = CurrentTime.AddDays(1);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        var output = Game.GetProduction(cowSite,CurrentTime);
        Require(output is { RemainingSeconds: 0, Experience: > 0, Coins: 0 }, "The dairy cow earns an independent daily gift");
        Tap(ToScreen(cowSite));
        Require(InManor && ManorCameraReference() == cameraBeforeTap && PlayingFarmSound(99) == (Audio != null) &&
            Game.Experience == experience + output!.Experience && Game.GetProduction(cowSite,CurrentTime) is { RemainingSeconds: 86400 },
            "Touching a ready dairy cow immediately pays its gift and restarts its own timer");
        Tap(ToScreen(cowSite));
        Require(InManor && Game.Experience == experience + output!.Experience,
            "A second tap during cooldown cannot pay the gift again");
        yield return true;
        Capture("dairy-cow-body-collection");
        Console.WriteLine($"Duck 10003 passed: native shop, green check, one quest 60 credit, 100 beans, fixed duck touch. Yellow table touch and dairy cow cooldown, body collection and repeat tap passed (audio device={Audio != null}).");
    }

    private IEnumerable<bool> VerifyRanchAnimals()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor, "enter the domestic manor");
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 75);
        Tap(new(946, 711));
        SelectStoreItem(10001);
        yield return true;
        var hen = Capture("hen-shop");
        int differences = 0;
        for (int i = 0; i < 8 && differences < 30; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.13));
            yield return true;
            var current = new int[hen.Length];
            Render.GraphicsDriver.GetImageData(FrameImage, current);
            for (int y = 425; y < 480; y++)
            for (int x = 126; x < 187; x++)
                if (hen[y * FrameImage.Width + x] != current[y * FrameImage.Width + x]) differences++;
        }
        Require(differences >= 30, "real hen ASprite changes pixels inside the shop product preview");
        Capture("hen-shop-motion");
        Key(KeyCode.Escape);
        Tap(new(946, 711)); SelectStoreItem(14157);
        yield return true;
        Capture("gray-dog-shop");
        int startLevel = Game.Level, startXp = Game.Experience;
        var unearned = ManorAchievements.All.Where(m => Game.AchievementUnlockedAt(m.Id) == null).ToArray();
        Tap(new(266, 683));
        yield return true;
        Require(Game.BonusCurrency == 75 && Game.ActivePets.All(p => p.Id != 14157),
            "the gray dog's shell purchase waits for confirmation");
        Tap(new(447,464));
        yield return true;
        var dog = Game.ActivePets.Single(p => p.Id == 14157);
        int levelShells = Enumerable.Range(startLevel+1, Game.Level-startLevel).Sum(FarmGame.LevelShellReward);
        var earned = unearned.Where(m => Game.AchievementUnlockedAt(m.Id).HasValue).ToArray();
        Require(Game.BonusCurrency == levelShells + earned.Sum(m => m.Shells) &&
            Game.Experience == startXp + 1000 + earned.Sum(m => m.Experience) && Game.GetStructureId(dog.Site) != dog.Id,
            $"75-shell dog enters as a roaming actor: shells {Game.BonusCurrency} (level bonuses {levelShells}), XP {startXp} to {Game.Experience}, structure {Game.GetStructureId(dog.Site)}");
        if (!InManor) Key(KeyCode.Escape);
        yield return true;
        var first = PetScreenPosition(dog.Key)!.Value;
        for (int i = 0; i < 12; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.20));
            yield return true;
        }
        var at = PetScreenPosition(dog.Key)!.Value;
        float travelled = Vector2.Distance(first, at);
        Require(travelled > 18 && Game.PetGiftReady(dog.Key, CurrentTime), "roaming ASprite walks away from its spawn with original XP prompt");
        using var art = new ManorContent(Resources);
        var manor = ManorScene.Load(art.Data("Manor_home"));
        var petTile = manor.Pick(at + manor.Center(Game.Map.Spawn) - ToScreen(Game.Map.Spawn));
        PanManorTo(new(petTile.X, 14), new(520, 400));
        yield return true;
        at = PetScreenPosition(dog.Key)!.Value;
        Capture("gray-dog-manor");
        int xp = Game.Experience, xpAtGift = -1, claims = 0;
        Game.ActionCompleted += (action,id) =>
        {
            if (action == FarmAction.Collect && id == dog.Id) { xpAtGift = Game.Experience; claims++; }
        };
        Tap(at - new Vector2(0, 32));
        Require(xpAtGift == xp + 515 && claims == 1 && !Game.PetGiftReady(dog.Key, CurrentTime) && PlayingFarmSound(99),
            $"touching the animal grants 515 XP at the first membership tier and plays UI_020 (before {xp}, gift {xpAtGift}, claims {claims}, total {Game.Experience})");
        yield return true;
        Capture("gray-dog-gift");
        at = PetScreenPosition(dog.Key)!.Value;
        Tap(at - new Vector2(0, 32));
        Require(claims == 1 && PlayingFarmSound(93), "second touch greets the dog without duplicating the reward");
        Require(FarmGame.TryLoad(Game.Map, Game.Save(), CurrentTime, out var copy) && copy.ActivePets.Single().Key == dog.Key &&
            !copy.PetGiftReady(dog.Key, CurrentTime), "animal and gift cooldown survive save/load");
        Console.WriteLine($"D3D11 original hen preview changed {differences} pixels; 75-shell gray dog gave 1000 purchase XP, moved {travelled:F1}px from its start, granted 515 gift XP once, then greeted with sound 93.");
    }
}
