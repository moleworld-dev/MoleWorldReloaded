using MoleWorld.Client;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? ShopQuestHandoffSession { get; init; }

    private IEnumerable<bool> VerifyShopQuestHandoff(bool stall)
    {
        const int stallId = 6007, dogId = 14137;
        const string saveKey = "manor/home.bin";
        int quest = stall ? 101 : 108, chapter = stall ? 48 : 52, id = stall ? stallId : dogId;
        int price = stall ? 3_000 : 10_000, questXp = stall ? 960 : 1_200, level = stall ? 23 : 24;
        int xp = IslandStoryLevelXp(level), coins = 40_000;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var catalog = ManorCatalog.Default;
        Require(catalog.FindQuest(quest) is { Action: "req_own", Quantity: 1 } objective &&
            objective.Objects.SequenceEqual([id]) && objective.Story == chapter && objective.Experience == questXp &&
            catalog.FindItem(id) is {} item && item.CostGold == price && item.Level == level,
            "catalogue product and original main quest");
        var game = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(game, quest);
        SetFixtureBalance(game, coins: coins, experience: xp);
        if (stall) CheckStallOwnership(testTime, xp);
        else
        {
            CheckPetRecycler(testTime, xp);
            Require(game.BuyPet(dogId), "prepare a dog already owned while the quest is offered");
            SetFixtureBalance(game, coins: coins, experience: xp);
        }
        game.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) game.ReadAchievement(medal.Id);
        SetFixtureBalance(game, coins: coins, experience: xp);
        Storage!.UserData.Write(saveKey, game.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(level));

        Tap(new(512, 686));
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == quest && Game.CanAcceptQuest, "the level-gated ownership offer opens");
        Capture("01-quest-offer");
        Tap(new(893, 703));
        yield return true;
        Require(!Game.AwaitingQuestAcceptance && Game.QuestProgress == 0 && !InManor && !InCampaign && !EditingObject,
            "the ownership offer opens the real shop and existing repeatable dogs get no acceptance credit");
        Capture("02-focused-shop");
        if (!stall)
        {
            Require(FarmGame.TryLoad(scene.Map, Storage.UserData.Read(saveKey)!, testTime, out var cold) &&
                cold.NeedsSaveAfterLoad && cold.ActiveQuestId == quest && cold.CanClaimQuest &&
                cold.OwnedCount(dogId) == 1 && cold.Coins == coins && cold.Experience == xp,
                "rebuilding the accepted map's active dog emits the native action without reissuing a purchase");
        }
        Tap(new(266, 683));
        int purchaseXp;
        if (stall)
        {
            yield return true;
            Require(EditingObject && Game.SelectedConstructionId == stallId && Game.Coins == coins,
                "buy opens an unpaid stall placement preview");
            var site = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height)
                        let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, stallId, false, false)
                        orderby Vector2.DistanceSquared(ToScreen(tile), new(500, 450))
                        select tile).First();
            if (PreviewTile is {} initial && initial != site) DragBuilding(initial, site);
            Require(PreviewTile == site, "locate a clear stall footprint");
            TapEditTool(0);
            Require(Game.GetLand(site) == LandStage.Building && Game.Coins == coins - price && Game.Experience == xp &&
                Game.QuestProgress == 0 && Game.GetConstructionQuote(site, testTime) is { DurationSeconds: 86400 },
                "confirming the stall pays 3,000 beans and assigns a 24-hour job");
            testTime = testTime.AddMilliseconds(100);
            for (int i = 0; i < 15 && Game.ResidenceWorkers[site].Route.Count == 0; i++) yield return true;
            Require(Game.ResidenceWorkers[site].Route.Count > 0, "a resident accepts the stall construction");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.ResidenceWorkers[site].ArrivesAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            Capture("03-stall-building");
            var finishes = DateTimeOffset.FromUnixTimeMilliseconds(Game.ResidenceWorkers[site].EndsAt);
            testTime = finishes.AddMilliseconds(-1);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            Require(!Game.CanClaimQuest, "the unfinished stall cannot complete the ownership quest");
            testTime = finishes;
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            purchaseXp = 336;
            Require(Game.GetLand(site) == LandStage.Ready && Game.OwnedCount(stallId) == 1,
                "the completed stall is a unique map building");
        }
        else
        {
            purchaseXp = 1_000;
            Require(InManor && !EditingObject && Game.OwnedCount(dogId) == 2 &&
                Game.PetGiftReady(Game.ActivePets.Last().Key, testTime), "the shop closes and the dog enters immediately with its first gift flag");
        }
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest && Game.QuestProgress == 1 &&
            Game.Coins == coins - price && Game.Experience == xp + purchaseXp,
            "the paid purchase or natural completion offers one quest receipt");
        Require(FarmGame.TryLoad(scene.Map, Storage.UserData.Read(saveKey)!, testTime, out var written) &&
                written.Coins == coins - price && written.Experience == xp + purchaseXp && written.CanClaimQuest,
            "the real client saves the purchase or completion before manual quest settlement");
        Capture("04-quest-reward");
        Tap(new(893, 703));
        for (int i = 0; i < 90 && !InCampaign; i++) yield return true;
        byte[]? story = Storage.UserData.Read(HandoffStoryKey);
        Require(InCampaign && story is { Length: 12 } && BitConverter.ToInt32(story, 4) == chapter &&
            BitConverter.ToInt32(story, 8) == 0 && Game.ActiveQuestId == quest + 1 && Game.IsQuestCompleted(quest) &&
            Game.Experience == xp + purchaseXp + questXp && Game.Coins == coins - price &&
            FarmGame.TryLoad(scene.Map, Storage.UserData.Read(saveKey)!, testTime, out written) && written.ActiveQuestId == quest + 1,
            "manual receipt credits exact XP once and opens the linked original story chapter");
        Capture("05-story");
        Console.WriteLine($"PASS #{quest} real shop, ownership and economy, durable separate reward, chapter {chapter} and next task #{quest + 1}.");
    }

    private static void CheckStallOwnership(DateTimeOffset now, int xp)
    {
        Tile site = new(39, 17);
        var map = new FarmMap(85, 36, new(35, 20), [site]);
        var xpField = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        var quest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
        foreach (int state in new[] { 2, 4 })
        {
            var existing = FarmGame.CreateEstate(map, now, [new(site, 6007, 0, state, 300)], startTutorial: true);
            xpField.SetValue(existing, xp);
            quest.SetValue(existing, 101);
            Require(existing.QuestProgress == 0 && existing.AcceptQuest(now) && existing.CanClaimQuest == (state == 4),
                "only a finished unique stall is credited upon accepting the task");
        }
    }

    private static void CheckPetRecycler(DateTimeOffset now, int xp)
    {
        Tile site = new(39, 17);
        var map = new FarmMap(85, 36, new(35, 20), [site]);
        var game = FarmGame.CreateEstate(map, now, [new(site, FarmGame.PetHomeId, 0, 4, 0)], startTutorial: true);
        SetFixtureBalance(game, coins: 30_000, experience: xp);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(game, 108);
        Require(game.BuyPet(14137) && game.StorePet(14137) && game.AcceptQuest(now) && !game.CanClaimQuest &&
            FarmGame.TryLoad(map, game.Save(), now, out var cold) && !cold.CanClaimQuest,
            "an old dog in the recycler is not an active animal at acceptance or map load");
        int before = game.Experience, coins = game.Coins;
        Require(game.ReleasePet(14137, now) && game.CanClaimQuest && game.Experience == before && game.Coins == coins &&
            !game.PetGiftReady(game.ActivePets.Single().Key, now), "release recreates the pet and reports the ownership action with a fresh cooldown and no purchase fee");
    }
}
