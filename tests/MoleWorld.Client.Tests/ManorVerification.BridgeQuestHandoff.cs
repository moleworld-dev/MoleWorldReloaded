using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool BridgeQuestHandoffSession { get; init; }
    private const string HandoffStoryKey = "manor/home-story.bin";

    private void PrepareHandoffBookmark(int chapter)
    {
        Require(Storage!.UserData.Read("manor/home.bin") == null, "this scenario needs a fresh data directory");
        byte[] story = new byte[12];
        "MWS2"u8.CopyTo(story);
        BitConverter.TryWriteBytes(story.AsSpan(4), chapter);
        BitConverter.TryWriteBytes(story.AsSpan(8), -1);
        Storage.UserData.Write(HandoffStoryKey, story);
    }

    private IEnumerable<bool> VerifyBridgeQuestHandoff(bool resume)
    {
        const string estateKey = "manor/home.bin";
        const int startingBeans = 600, startingXp = 800, bridgePrice = 150, editXp = 150, bridgeXp = 38;
        const int bridgeId = FarmGame.FirstBridgeId;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bridge = scene.Map.BridgeSites.Single(site => site.Id == bridgeId);
        var catalog = ManorCatalog.Default;
        Require(catalog.FindItem(bridgeId) is { Name: "小木桥", CostGold: bridgePrice } &&
            catalog.FindQuest(13) is { TakeLevel: 5, Story: 6, Experience: bridgeXp, Quantity: 1 } quest &&
            quest.Objects.SequenceEqual([bridgeId]), "the original level-five task buys the wooden bridge and grants 38 XP");

        (int Chapter, int Line) Bookmark()
        {
            var data = Storage!.UserData.Read(HandoffStoryKey);
            Require(data is { Length: 12 } && data.AsSpan(0, 4).SequenceEqual("MWS2"u8), "the campaign bookmark exists");
            return (BitConverter.ToInt32(data!, 4), BitConverter.ToInt32(data!, 8));
        }

        void CheckAfterReward()
        {
            Require(Game.IsQuestCompleted(13) && Game.ActiveQuestId == 14 && !Game.CanClaimQuest && Game.QuestProgress == 0 &&
                Game.GetStructureId(bridge.Front) == bridgeId && Game.GetLand(bridge.Front) == LandStage.Building &&
                Game.Coins == startingBeans - bridgePrice && Game.Experience == startingXp + editXp + bridgeXp,
                $"bridge purchase and both rewards occur once: quest {Game.ActiveQuestId}/{Game.QuestProgress}, " +
                $"beans {Game.Coins}, XP {Game.Experience}");
        }

        Vector2 PutiScreen()
        {
            Vector2 ScreenPoint() => (PutiQuestWorld ?? throw new InvalidOperationException("Puti has no quest prompt.")) -
                scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
            for (int i = 0; i < 24 && !InMapView(ScreenPoint()); i++)
            {
                Vector2 from = new(512, 390);
                Vector2 to = from + Vector2.Clamp(from - ScreenPoint(), new(-340, -220), new(340, 220));
                SweepTouch(from, InputTouchState.Pressed);
                SweepTouch(to, InputTouchState.Moved);
                SweepTouch(to, InputTouchState.Released);
            }
            Vector2 position = ScreenPoint();
            Require(InManor && InMapView(position), $"Puti is visible on the manor map at {position}");
            return position;
        }

        if (!resume)
        {
            var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
            var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
            var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
            // The earlier chapters and all medals attainable here have already had their receipts read.
            activeQuest.SetValue(estate, 14);
            experience.SetValue(estate, startingXp + editXp + bridgeXp);
            estate.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
            activeQuest.SetValue(estate, 12);
            experience.SetValue(estate, startingXp);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startingBeans);
            Storage!.UserData.Write(estateKey, estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
            Tap(new(512, 686));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 12 && Game.AwaitingTutorialAcceptance && Game.Level == 4,
                "the actual #12 offer appears below the #13 level requirement");
            Tap(new(893, 703)); yield return true;
            Tap(new(950, 725)); yield return true;
            Tap(new(701, 131)); yield return true;
            Require(InManor && Game.CanClaimQuest && Game.Experience == startingXp, "entering layout completes #12 without taking the reward");
            Tap(new(940, 725)); yield return true;
            Tap(new(963, 108));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.CanClaimQuest && Game.ActiveQuestId == 12, "the #12 reward dialog follows exiting the shop");
            MatchScreenArt(Capture("01-edit-reward"), "QuestXp", 454, 647, 8);
            Tap(new(893, 703));
            for (int i = 0; i < 90 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 13 && Game.Level == 5 && Game.IsQuestCompleted(12) &&
                Game.Experience == startingXp + editXp && !Game.CanClaimQuest && !InCampaign && Bookmark() == (6, -1),
                $"the genuine #12 receipt reaches level five and presents #13, quest {Game.ActiveQuestId} / level {Game.Level}");
            MatchScreenArt(Capture("02-bridge-offer"), "QuestConfirm", 832, 677, 8);
            Tap(new(893, 703)); yield return true;
            Require(!InMainQuestDialog && !InManor && !InCampaign && Game.ActiveQuestId == 13 && Game.Coins == startingBeans,
                "the #13 confirm opens the shop directly before a payment");
            var product = art.Catalog.Icon(bridgeId)!.Value;
            Rect productImage = new(82, 403, 150, 101);
            MatchMapArt(art, Capture("03-wooden-bridge-shop"), product, productImage, null, "focused 小木桥 product");
            for (int back = 0; back < 3 && !InManor; back++) { Tap(new(963, 108)); yield return true; }
            Require(InManor && Game.ActiveQuestId == 13 && Game.QuestProgress == 0 && Game.Coins == startingBeans,
                "backing out of the shop keeps the accepted #13 unpaid");
            Tap(PutiScreen()); yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 13 && !Game.CanClaimQuest, "tapping Puti reopens the unpaid bridge task");
            Tap(new(893, 703)); yield return true;
            MatchMapArt(art, Capture("03a-wooden-bridge-shop-reopened"), product, productImage, null, "refocused 小木桥 product");
            Tap(new(266, 683)); yield return true;
            Require(InManor && EditingObject && PreviewTile == bridge.Front && Game.SelectedConstructionId == bridgeId &&
                Game.Coins == startingBeans && !Game.CanClaimQuest, "the shop already focuses the small wooden bridge at its fixed site");
            var confirm = EditToolRect(0);
            MatchScreenArt(Capture("04-bridge-placement"), "EditConfirm", confirm.X, confirm.Y, 8);
            TapEditTool(0);
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 13 && Game.CanClaimQuest && Game.QuestProgress == 1 &&
                Game.Coins == startingBeans - bridgePrice && Game.Experience == startingXp + editXp && !InCampaign,
                "the green check pays 150 beans and presents the unclaimed #13 reward while the bridge is under construction");
            MatchScreenArt(Capture("05-bridge-reward"), "QuestXp", 454, 647, 8);
            Tap(new(893, 703));
            for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
            CheckAfterReward();
            Require(InCampaign && Bookmark() == (6, 0), "the #13 receipt opens the original chapter six before the next offer");
            VerifyStoryPixels(Capture("06-chapter-six"), "StoryTheme_4", 0, 0, false, 140);
            Tap(new(640, 180));
            if (Bookmark() == (6, 0)) Tap(new(640, 180));
            Require(InCampaign && Bookmark() == (6, 1), "a real dialogue advance leaves chapter six at its second line for restart");
            Console.WriteLine("#12: 800 to 950 XP. #13: direct wooden-bridge shop, 600 to 450 beans, 950 to 988 XP. Chapter six is saved at line two.");
            yield break;
        }

        Require(Bookmark() == (6, 1), "the cold process finds the chapter-six bookmark from the first session");
        Tap(new(512, 686));
        yield return true;
        for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
        CheckAfterReward();
        Require(InCampaign && Bookmark() == (6, 1), "the paid bridge, reward, and second scene line survive a cold restart");
        VerifyStoryPixels(Capture("07-chapter-six-resumed"), "StoryTalkRight", 804, 605, false, 32);
        for (int line = 1; line < 5; line++)
        {
            Tap(new(640, 180));
            if (Bookmark() == (6, line)) Tap(new(640, 180));
            Require(line < 4 ? InCampaign && Bookmark() == (6, line + 1) : !InCampaign && Bookmark() == (7, -1),
                $"chapter six advances through source line {line + 1}");
            yield return true;
        }

        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuest is { Id: 14, Title: "葫芦怪物！", Action: "req_harvest", Quantity: 4 } next &&
            next.Objects.SequenceEqual([3007]) && Game.AwaitingQuestAcceptance,
            "chapter six hands off to Puti's original offer to harvest four gourds");
        MatchScreenArt(Capture("08-puti-next-quest"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703)); yield return true;
        Require(InManor && !Game.AwaitingQuestAcceptance && TutorialGuideCenter == null && TutorialStoreObject == null,
            "confirming the four-gourd task stays in the manor without a shop or tutorial arrow");
        Tap(PutiScreen()); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 14, "tapping Puti reopens the accepted four-gourd task");
        CheckAfterReward();
        MatchScreenArt(Capture("09-puti-quest-14"), "QuestConfirm", 832, 677, 8);
        Console.WriteLine("Cold restart resumed chapter six, played the remaining original lines, accepted quest #14, then reopened it by tapping Puti. Beans 450, XP 988.");
    }
}
