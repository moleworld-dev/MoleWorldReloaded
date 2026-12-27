using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool GourdQuestHandoffSession { get; init; }

    private IEnumerable<bool> VerifyGourdQuestHandoff(bool resume)
    {
        const int gourd = 3007, log = 7001;
        const int startingXp = 988, startingBeans = 450;
        const int cropPrice = 2, harvestBeans = 8, harvestXp = 4, gourdReward = 390;
        const int logPrice = 10, placementXp = 10, logReward = 540;
        const string estateKey = "manor/home.bin";
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(item => item.Id == FarmGame.LandId).Site;
        var catalog = ManorCatalog.Default;
        Require(catalog.FindItem(gourd) is { Name: "葫芦", CostGold: cropPrice, RewardGold: harvestBeans, RewardExperience: harvestXp } &&
            catalog.FindItem(log) is { Name: "小木头", CostGold: logPrice, RewardExperience: placementXp } &&
            catalog.FindQuest(14) is { Experience: gourdReward, Action: "req_harvest", Quantity: 4 } harvest && harvest.Objects.SequenceEqual([gourd]) &&
            catalog.FindQuest(15) is { Experience: logReward, Action: "req_own", Quantity: 3, Story: 7 } own && own.Objects.SequenceEqual([log]),
            "the original quests specify four gourd harvests and three logs");

        if (!resume)
        {
            // Match the end of the previous handoff, with its existing field cleared for sowing.
            var objects = scene.InitialObjects.Select(item => item.Site == bed ? item with { Crop = 0 } : item);
            var estate = FarmGame.CreateEstate(scene.Map, testTime, objects, startTutorial: true);
            var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
            var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
            activeQuest.SetValue(estate, 16);
            experience.SetValue(estate, startingXp + 4 * harvestXp + gourdReward + 3 * placementXp + logReward);
            estate.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
            activeQuest.SetValue(estate, 14);
            experience.SetValue(estate, startingXp);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startingBeans);
            Storage!.UserData.Write(estateKey, estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        }
        else testTime = testTime.AddMinutes(10);

        Tap(new(512, 686)); yield return true;
        if (!resume)
        {
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 14 && Game.AwaitingQuestAcceptance,
                "the real #14 acceptance appears before sowing");
            Tap(new(893, 703)); yield return true;
        }
        int first = resume ? 2 : 0, last = resume ? 4 : 2;
        Require(InManor && Game.ActiveQuestId == 14 && !Game.AwaitingQuestAcceptance && Game.QuestProgress == first &&
            Game.InventoryCount(gourd) == first && Game.GetPlot(bed, testTime) == CropStage.Empty &&
            Game.Coins == startingBeans + first * (harvestBeans - cropPrice) && Game.Experience == startingXp + first * harvestXp,
            $"the field, wallet, inventory, and accepted #14 restore with {first} harvests");
        for (int count = first; count < last; count++)
        {
            int beans = Game.Coins, xp = Game.Experience;
            Tap(ToScreen(bed)); yield return true;
            Require(ChoosingSeed, "tapping the empty field opens the seed picker");
            if (count == 0) Capture("01-gourd-seed");
            Tap(new(802, 720)); yield return true;
            Require(InManor && Game.GetPlantId(bed) == gourd && Game.Coins == beans - cropPrice && Game.QuestProgress == count,
                $"the fourth row sows one gourd seed for two beans, plant {Game.GetPlantId(bed)} and progress {Game.QuestProgress}");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
            Require(Game.GetPlot(bed, testTime) == CropStage.Mature, "the resident-grown gourd is ready for the real harvest interaction");
            if (count == 0)
            {
                for (int frame = 0; frame < 31; frame++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
                yield return true;
                Capture("02-ripe-gourd");
            }
            Tap(ToScreen(bed)); yield return true;
            Require(Game.GetPlot(bed, testTime) == CropStage.Empty && Game.InventoryCount(gourd) == count + 1 &&
                Game.Coins == beans - cropPrice + harvestBeans && Game.Experience == xp + harvestXp &&
                Game.QuestProgress == count + 1 && Game.CanClaimQuest == (count == 3), "one harvest adds one gourd, eight beans and four XP");
            if (count == 0)
            {
                Vector2 foot = ToScreen(bed) + scene.BedFoot(bed) - scene.Center(bed);
                void CheckHarvestAmounts(int[] frame)
                {
                    MatchMapAmount(art, frame, foot - new Vector2(18, 69), "FieldGold", "+8");
                    MatchMapAmount(art, frame, foot - new Vector2(18, 45), "FieldXp", "+4");
                }
                CheckHarvestAmounts(Capture("02a-gourd-harvest-amounts"));
                base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
                CheckHarvestAmounts(ReadFrame());
            }
        }
        if (!resume)
        {
            Console.WriteLine("#14 saved after 2 of 4 gourd harvests at 462 beans and 996 XP.");
            yield break;
        }

        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 14 && Game.CanClaimQuest, "the fourth harvest presents the original #14 receipt");
        MatchScreenArt(Capture("03-gourd-reward"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703));
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        int beforeLogs = startingXp + 4 * harvestXp + gourdReward;
        int wallet = startingBeans + 4 * (harvestBeans - cropPrice);
        Require(InMainQuestDialog && Game.ActiveQuestId == 15 && Game.AwaitingQuestAcceptance && !InCampaign &&
            Game.Experience == beforeLogs && Game.Coins == wallet && Game.QuestProgress == 0 && Game.OwnedCount(log) == 0,
            "claiming 390 XP hands off to #15 with three log placements needed");
        Tap(new(893, 703)); yield return true;
        var product = art.Catalog.Icon(log)!.Value;
        int w = product.Source.Width, h = product.Source.Height;
        MatchMapArt(art, Capture("04-log-shop"), product, new(54 + (207 - w) / 2, 350 + (207 - h) / 2, w, h), null, "focused 小木头 product");
        Tap(new(266, 683));
        for (int count = 0; count < 3; count++)
        {
            yield return true;
            Require(EditingObject && Game.SelectedConstructionId == log && Game.Coins == wallet - count * logPrice,
                "buy opens an unpaid small-log placement preview");
            var tile = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height)
                        let point = new Tile(x, y)
                        where InMapView(ToScreen(point)) && Game.CanPreviewPlacement(null, point, log, false, false)
                        orderby Vector2.DistanceSquared(ToScreen(point), new(512, 450))
                        select point).First();
            if (PreviewTile is {} from && from != tile) DragBuilding(from, tile);
            Require(PreviewTile == tile, "the placement preview is on a legal map cell");
            if (count == 0) { yield return true; Capture("05-log-placement"); }
            int placed = count + 1;
            TapEditTool(0);
            bool PlacementSaved(FarmGame game) => game.GetStructureId(tile) == log &&
                !game.IsFlipped(tile) && game.OwnedCount(log) == placed && game.ActiveQuestId == 15 && game.QuestProgress == placed &&
                game.CanClaimQuest == (placed == 3) && game.Coins == wallet - placed * logPrice &&
                game.Experience == beforeLogs + placed * placementXp;
            Require(PlacementSaved(Game) && PreviewTile is {} next && next != tile && InMapView(ToScreen(next)) &&
                Game.CanPreviewPlacement(null, next, log, false, false),
                $"green check immediately places log {placed} and applies its cost and construction XP in place: " +
                $"tile {tile}/{Game.GetStructureId(tile)}, owned {Game.OwnedCount(log)}, progress {Game.QuestProgress}, " +
                $"beans {Game.Coins}, XP {Game.Experience}, status {Game.Status}");
            byte[]? placementSave = Storage!.UserData.Read(estateKey);
            Require(placementSave != null && FarmGame.TryLoad(scene.Map, placementSave, testTime, out var savedPlacement) &&
                PlacementSaved(savedPlacement), $"green check writes placement {placed}, progress and wallet before the next update");
            Console.WriteLine($"Green check {placed}: tile {tile}, progress {Game.QuestProgress}/3, {Game.Coins} beans, {Game.Experience} XP, saved before UPDATE.");
            yield return true;
            if (count == 0)
            {
                // Porter draws the next log above GoldSprite. Move its unpaid preview
                // aside so the entire price and the XP can be compared to source art.
                var aside = PickVisibleTile(t => Game.CanPreviewPlacement(null, t, log, false, false), new(310, 398));
                DragBuilding(PreviewTile!.Value, aside);
                Require(PreviewTile == aside && PlacementSaved(Game), "Moving the next draft leaves the first log paid");
                yield return true;
                Vector2 foot = ToScreen(tile) + scene.BedFoot(tile) - scene.Center(tile);
                int[] amounts = Capture("05a-log-placement-amounts");
                MatchMapAmount(art, amounts, foot - new Vector2(18, 39), "FieldGold", "-10");
                MatchMapAmount(art, amounts, foot - new Vector2(18, 15), "FieldXp", "+10");
            }
        }
        Require(!InMainQuestDialog && EditingObject, "The quest waits while another log is being previewed");
        TapEditTool(2);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest && Game.ActiveQuestId == 15 && !InCampaign &&
            Game.OwnedCount(log) == 3 && Game.Coins == wallet - 3 * logPrice,
            "Canceling the fourth preview opens the original #15 reward without paying for another log");
        MatchScreenArt(Capture("06-log-reward"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703));
        for (int i = 0; i < 90 && !InCampaign; i++) yield return true;
        byte[]? story = Storage!.UserData.Read(HandoffStoryKey);
        Require(InCampaign && story is { Length: 12 } && BitConverter.ToInt32(story, 4) == 7 && BitConverter.ToInt32(story, 8) == 0 &&
            Game.ActiveQuestId == 16 && Game.IsQuestCompleted(15) && Game.OwnedCount(log) == 3 &&
            Game.Coins == wallet - 3 * logPrice && Game.Experience == beforeLogs + 3 * placementXp + logReward,
            "claiming 540 XP opens the original chapter seven and persists its entry bookmark");
        VerifyStoryPixels(Capture("07-chapter-seven"), "StoryFace_kula", 62, 507, false, 231);
        byte[]? save = Storage.UserData.Read(estateKey);
        Require(save != null && FarmGame.TryLoad(scene.Map, save, testTime, out var saved) && saved.OwnedCount(log) == 3 &&
            saved.IsQuestCompleted(15) && saved.Coins == Game.Coins && saved.Experience == Game.Experience,
            "the chapter-seven handoff saved all three placements and both rewards to disk");
        for (int line = 0; line < 4; line++)
        {
            string track = line < 3 ? "STORY_002" : "STORY_001";
            story = Storage.UserData.Read(HandoffStoryKey);
            Require(InCampaign && story is { Length: 12 } && BitConverter.ToInt32(story, 4) == 7 && BitConverter.ToInt32(story, 8) == line &&
                Game.ActiveQuestId == 16 && Game.OwnedCount(log) == 3 && Game.Coins == wallet - 3 * logPrice &&
                Game.Experience == beforeLogs + 3 * placementXp + logReward, $"chapter seven line {line + 1} does not repeat any award");
            Console.WriteLine($"Chapter 7 line {line + 1}: PlayingStoryAsset={PlayingStoryAsset ?? "<none>"}, {Game.Coins} beans, {Game.Experience} XP.");
            Require(PlayingStoryAsset == track, $"chapter seven line {line + 1} plays {track}, observed {PlayingStoryAsset ?? "<none>"}");
            if (line == 3)
            {
                VerifyStoryPixels(Capture("08-chapter-seven-line-four"), "StoryTheme_5", 0, 0, false, 140);
                break;
            }
            Tap(new(640, 180));
            if (BitConverter.ToInt32(Storage.UserData.Read(HandoffStoryKey)!, 8) == line) Tap(new(640, 180));
            yield return true;
        }
    }
}
