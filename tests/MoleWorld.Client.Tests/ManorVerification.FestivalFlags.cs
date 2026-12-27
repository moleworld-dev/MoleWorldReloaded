using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool FestivalFlagSession { get; init; }

    private IEnumerable<bool> VerifyFestivalFlagHandoff()
    {
        const int yellow = 14038, pink = 14039, chair = 14021;
        const int startingBeans = 199, startingXp = 25850, flagPrice = 100, flagXp = 52, reward38 = 325;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var catalog = ManorCatalog.Default;
        Require(catalog.FindQuest(38) is { TakeLevel: 12, Action: "req_own", Quantity: 2, Experience: reward38 } flags &&
            flags.Objects.SequenceEqual([yellow, pink, 14040]) &&
            catalog.FindItem(yellow) is { Name: "黄色小旗", CostGold: flagPrice, BuildSeconds: 0 } &&
            catalog.FindItem(pink) is { Name: "粉色小旗", CostGold: flagPrice, BuildSeconds: 0 } &&
            catalog.FindQuest(39) is { Action: "req_own", Quantity: 1 } seating && seating.Objects.SequenceEqual([chair, 14022, 14023]) &&
            catalog.FindItem(chair) is { Name: "黄色木椅", CostGold: 100, BuildSeconds: 300 } seat && seat.Field("need_farmer_to_build") == 1,
            "the original task asks for two festival flags and its successor requires one constructed wooden chair");

        Require(Storage!.UserData.Read("manor/home.bin") == null, "the flags scenario needs a fresh data directory");
        var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
        activeQuest.SetValue(estate, 39);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(estate, startingXp);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        activeQuest.SetValue(estate, 38);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(estate, startingXp);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startingBeans);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(estate, 5);
        Storage.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        void CheckProduct(int[] frame, int id)
        {
            if (id is yellow or pink)
            {
                CheckStoreFlagAnimation(art, frame, id);
                return;
            }
            var icon = art.Catalog.Icon(id)!.Value;
            float ratio = Math.Max(icon.Source.Width, icon.Source.Height) / 207f;
            float scale = ratio > .90f / .85f ? 1 / ratio : 1;
            int w = (int)MathF.Round(icon.Source.Width * scale), h = (int)MathF.Round(icon.Source.Height * scale);
            MatchMapArt(art, frame, icon, new(54 + (207 - w) / 2, 350 + (207 - h) / 2, w, h), null,
                $"focused {catalog.FindItem(id)!.Name} product");
        }

        Tile MovePreview(int id, Vector2 target)
        {
            var item = catalog.FindItem(id)!;
            var site = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height)
                        let cell = new Tile(x, y)
                        where InMapView(ToScreen(cell)) && Game.CanPreviewPlacement(null, cell, id, false, false)
                        orderby Vector2.DistanceSquared(ToScreen(cell), target)
                        select cell).First();
            if (PreviewTile is {} origin && origin != site) DragBuilding(origin, site);
            Require(PreviewTile == site, $"the draft for {item.Name} is on a legal site");
            return site;
        }

        void CheckFlag(int[] frame, int id, Tile site)
        {
            var original = art.Catalog.World(id)!.Value;
            Vector2 foot = ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
            // The shelf uses the static icon. The placed flags use actions 13 and 14 from obj_scene.
            int x = (int)MathF.Round(foot.X - original.Source.Width * .5f) + (id == yellow ? 6 : 7);
            int y = (int)MathF.Round(foot.Y - original.Source.Height) + 50;
            MatchActorFrame(art, frame, new(x, y), "Scenery_obj_scene_data", "Scenery_obj_scene", [id == yellow ? 13 : 14]);
        }

        Tap(new(512, 686));
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 38 && Game.AwaitingQuestAcceptance && Game.Level == 12,
            "Puti automatically offers the original level-twelve festival task");
        MatchScreenArt(Capture("01-festival-flag-offer"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703)); yield return true;
        Require(!InManor && Game.QuestProgress == 0, "confirming #38 opens a focused shelf without task credit");
        CheckProduct(Capture("02-yellow-flag-shelf"), yellow);
        Tap(new(266, 683)); yield return true;
        Require(EditingObject && Game.SelectedConstructionId == yellow && Game.Coins == startingBeans, "the first buy opens an unpaid yellow flag preview");
        Tile first = MovePreview(yellow, new(596, 465));
        var camera = ManorCameraReference();
        TapEditTool(0);
        Require(InManor && Game.GetLand(first) == LandStage.Ready && Game.OwnedCount(yellow) == 1 &&
            Game.QuestProgress == 1 && !Game.CanClaimQuest && Game.Coins == 99 && Game.Experience == startingXp + flagXp &&
            ManorCameraReference() == camera && !Game.ResidenceWorkers.ContainsKey(first),
            "the green check immediately places the yellow flag without moving the camera, leaving 99 beans and one of two flags");
        for (int frame = 0; frame < 31; frame++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        CheckFlag(Capture("02a-yellow-flag-placed"), yellow, first);

        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.QuestProgress == 1, "opening the ongoing quest preserves its one paid flag");
        Tap(new(893, 703)); yield return true;
        int group = 12;
        var products = ManorStore.Merchandise(Game, group);
        int yellowIndex = Array.FindIndex(products, item => item.Id == yellow), pinkIndex = Array.FindIndex(products, item => item.Id == pink);
        Require(yellowIndex >= 0 && pinkIndex > yellowIndex, "both source flags are selectable on the same decoration shelf");
        for (int next = yellowIndex; next < pinkIndex; next++) Key(KeyCode.Right);
        yield return true;
        CheckProduct(ReadFrame(), pink);
        Tap(new(266, 683)); yield return true;
        Require(!InManor && !EditingObject && Game.Coins == 99 && Game.BonusCurrency == 5 && Game.QuestProgress == 1 && Game.OwnedCount(pink) == 0,
            "99 beans show the pre-placement insufficiency prompt without spending or adding task progress");
        int[] shortage = Capture("03-flag-shortage");
        MatchScreenArt(shortage, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(shortage, "TravelCancel", 551, 438, 8);
        Tap(new(611, 464)); yield return true;
        Require(!InManor && !EditingObject && Game.Coins == 99 && Game.BonusCurrency == 5 && Game.QuestProgress == 1,
            "declining the exchange leaves the same unpaid shelf");
        CheckProduct(ReadFrame(), pink);
        Tap(new(266, 683)); Tap(new(447, 464)); yield return true;
        Require(!InManor && !EditingObject && Game.Coins == 99 && Game.BonusCurrency == 5 && Game.QuestProgress == 1,
            "following the prompt opens the exchange without itself redeeming shells");
        Capture("04-flag-bean-exchange");
        Tap(new(266, 683)); yield return true;
        Require(Game.Coins == 99 && Game.BonusCurrency == 5 && Game.QuestProgress == 1, "pressing buy on the bean pack only shows the shell confirmation");
        int[] confirmExchange = Capture("04a-flag-bean-exchange-confirm");
        MatchScreenArt(confirmExchange, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(confirmExchange, "TravelCancel", 551, 438, 8);
        Tap(new(612, 464)); yield return true;
        Require(!InManor && Game.Coins == 99 && Game.BonusCurrency == 5 && Game.QuestProgress == 1,
            "cancelling the bean pack keeps both balances and the current flag count");
        Tap(new(266, 683)); Tap(new(447, 464)); yield return true;
        Require(InManor && Game.Coins == 599 && Game.BonusCurrency == 0 && Game.QuestProgress == 1,
            "confirming the exchange pays 500 beans for five shells, returns to the manor, and keeps flag progress unchanged");
        Capture("04b-exchange-map-receipt");
        Tap(new(946, 711));
        SelectStoreItem(pink);
        Tap(new(266, 683)); yield return true;
        Require(EditingObject && Game.SelectedConstructionId == pink && Game.Coins == 599, "buying the funded pink flag opens a fresh preview");
        Tile second = MovePreview(pink, new(650, 490));
        camera = ManorCameraReference();
        TapEditTool(0);
        Require(Game.GetLand(second) == LandStage.Ready && Game.OwnedCount(yellow) == 1 && Game.OwnedCount(pink) == 1 &&
            Game.QuestProgress == 2 && Game.CanClaimQuest && Game.Coins == 499 && Game.Experience == startingXp + 2 * flagXp &&
            ManorCameraReference() == camera && !Game.ResidenceWorkers.ContainsKey(second),
            "the pink flag counts alongside yellow immediately without moving the camera");
        Require(EditingObject && Game.SelectedConstructionId == pink, "another affordable flag is offered before the receipt");
        TapEditTool(2);
        Require(!EditingObject && Game.Coins == 499, "cancel the next flag without another payment");
        yield return true;
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog, "the two placed flags open their unclaimed quest receipt");
        MatchScreenArt(Capture("05-festival-flag-reward"), "QuestXp", 454, 647, 8);
        Key(KeyCode.Escape); yield return true;
        for (int frame = 0; frame < 31; frame++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        int[] placed = Capture("06-both-flags-placed");
        CheckFlag(placed, yellow, first);
        CheckFlag(placed, pink, second);
        Key(KeyCode.Tab); yield return true;
        Tap(new(893, 703));
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        int afterFlags = startingXp + 2 * flagXp + reward38;
        Require(InMainQuestDialog && Game.IsQuestCompleted(38) && Game.ActiveQuestId == 39 && Game.AwaitingQuestAcceptance &&
            Game.Experience == afterFlags, "the manual reward grants 325 XP once and opens the original chair offer");
        Tap(new(893, 703)); yield return true;
        CheckProduct(Capture("07-chair-shelf"), chair);
        Tap(new(266, 683)); yield return true;
        Require(EditingObject && Game.SelectedConstructionId == chair && Game.Coins == 499, "#39 focuses an unpaid chair preview");
        Tile chairSite = MovePreview(chair, new(690, 485));
        int workers = Game.AvailableResidentCount;
        TapEditTool(0); yield return true;
        Require(Game.GetLand(chairSite) == LandStage.Building && Game.OwnedCount(chair) == 0 && Game.QuestProgress == 0 && !Game.CanClaimQuest &&
            Game.Coins == 399 && Game.Experience == afterFlags && Game.ResidenceWorkers.ContainsKey(chairSite) &&
            Game.GetConstructionQuote(chairSite, testTime) is { DurationSeconds: 300 }, "the chair costs 100 beans and requires one builder for 300 seconds before it can count");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.ResidenceWorkers[chairSite].OrderedAt + 100);
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        Require(Game.ResidenceWorkers[chairSite].Route.Count > 0 && Game.AvailableResidentCount == workers - 1 &&
            Game.QuestProgress == 0 && ResidenceResidents.Any(actor => actor.Site == chairSite),
            "a real resident takes the chair order while the task remains incomplete");
        Capture("08-chair-construction");
        Console.WriteLine("#38: yellow leaves 99 beans, pink shortage cancellation preserves its shelf, then five shells exchange for 500 beans. " +
            "One yellow + one pink count 2/2. Manual +325 XP. #39: yellow chair costs 100, requires construction, progress 0/1.");
    }
}
