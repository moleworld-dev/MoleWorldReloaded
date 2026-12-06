using MoleWorld.Client;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? VisitQuestSession { get; init; }

    private IEnumerable<bool> VerifyVisitQuests(string session)
    {
        const int landingXp = 100_500; // Arrival and the four island VIP medals at level 41.
        int level42 = IslandStoryLevelXp(42);
        var catalog = ManorCatalog.Default;
        Require(catalog.FindQuest(11) is { Action: "friend_ranking", Experience: 173 } &&
            catalog.FindQuest(353) is { Action: "silt_visit", TakeLevel: 43, Experience: 50 } &&
            catalog.FindQuest(308) is { Action: "island_visit", TakeLevel: 41, Story: 116, Experience: 50 },
            "the original three objectives use their own actions and rewards");
        using var art = new ManorContent(Resources);
        var journal = StoryJournal.Load(art.Data("StoryJournal"));
        Require(journal.Chapters.Single(c => c.Series == "farm" && c.Id == 116) is { Level: 42, Steps.Length: 5 },
            "chapter 116 has a separate 42-level trigger and five lines");

        if (!reload)
        {
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects, startTutorial: true);
            int quest = session switch { "main-quest-ranking" => 11, "main-quest-silt" => 353, "main-quest-375" => 375, _ => 308 };
            int xp = quest switch { 11 => IslandStoryLevelXp(4), 353 => IslandStoryLevelXp(43), 375 => IslandStoryLevelXp(53), _ => level42 - landingXp - 51 };
            if (quest == 353)
                Require(fixture.VisitNpcManor(), "Silt's earlier invitation history predates this quest");
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, quest);
            SetFixtureBalance(fixture, experience: xp);
            fixture.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
            SetFixtureBalance(fixture, experience: xp);
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        }
        EnterWithPrimaryTouch();
        for (int i = 0; i < 30 && !InMainQuestDialog && !InCampaign; i++) yield return true;

        void ConfirmQuest() => Tap(new(893, 703));
        void OpenFriends() => Tap(new(81, 710));
        void TapBack() => Tap(new(68, 718));
        void OpenFeatured() => Tap(new(585, 512));
        void Touch(int x, int y)
        {
            var scales = Render.ScreenScales;
            var point = new InputPoint(scales.TransX + x * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY);
            Input.Dispatch(InputEvent.Touch(new(31, point, point, false, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(31, point, point, true, InputTouchState.Released)));
        }
        (int Chapter, int Line) Bookmark()
        {
            var data = Storage!.UserData.Read(HandoffStoryKey);
            Require(data is { Length: 12 } && data.AsSpan(0, 4).SequenceEqual("MWS2"u8), "read the saved campaign bookmark");
            return (BitConverter.ToInt32(data!, 4), BitConverter.ToInt32(data!, 8));
        }

        if (session is "main-quest-ranking" or "main-quest-silt" or "main-quest-island")
        {
            Require(InMainQuestDialog && Game.CanAcceptQuest && !Game.CanClaimQuest, "the fresh main quest waits for acceptance");
            ConfirmQuest();
            Require(InManor && !Game.AwaitingQuestAcceptance, "accept through the normal main quest dialog");
        }

        switch (session)
        {
            case "main-quest-375":
                Require(InMainQuestDialog && Game.ActiveQuest is { Id: 375, Story: 138, Quantity: 28800 } &&
                    Bookmark() == (138, -1), "chapter 138 waits for the two-resident dispatch");
                int available = Game.AvailableResidentCount;
                Tap(new(892, 618));
                Require(Game.IsWorking && Game.AvailableResidentCount == available - 2, "dispatch two residents");
                testTime = testTime.AddHours(8);
                for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
                Require(InMainQuestDialog && Game.CanClaimQuest && !Game.IsWorking, "dispatch returns with a manual receipt");
                int xpBefore = Game.Experience, shellsBefore = Game.BonusCurrency;
                ConfirmQuest();
                for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
                var shellReceipt = ReadIslandEstate();
                Require(shellReceipt.ActiveQuestId == 376 && shellReceipt.BonusCurrency == shellsBefore + 2 &&
                    shellReceipt.Experience == xpBefore && InCampaign && Bookmark() == (138, 0),
                    "the saved quest awards two shells and opens the final chapter");
                for (int i = 0; i < 5 && InCampaign; i++) { Key(KeyCode.Space); yield return true; }
                Require(Bookmark() == (139, -1) && !InCampaign && !Game.CanClaimQuest,
                    "both lines finish and the following quest stays unclaimed");
                Console.WriteLine("#375: dispatched two residents for 8h, claimed 2 shells / 0 XP, read both lines of chapter 138 and reached #376.");
                break;

            case "main-quest-ranking":
                OpenFriends();
                for (int i = 0; i < 6; i++) Key(KeyCode.Right);
                Key(KeyCode.Return);
                yield return true;
                TapBack(); TapBack();
                Require(InManor && Game.HasVisitedNpcManor && !Game.CanClaimQuest,
                    "visiting Silt directly through the roster does not complete the featured ranking quest");
                OpenFriends(); OpenFeatured();
                yield return true;
                Capture("01-featured-ranking");
                Require(!Game.CanClaimQuest, "viewing the featured list defers credit until returning home");
                TapBack(); TapBack();
                Require(InManor && ReadIslandEstate().CanClaimQuest, "returning from the featured list immediately saves quest 11");
                for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
                int before = Game.Experience;
                ConfirmQuest();
                Require(Game.IsQuestCompleted(11) && Game.Experience == before + 173, "quest 11 pays 173 XP on manual claim");
                Console.WriteLine("Quest 11: direct Silt visit did not count; featured ranking and return saved credit and paid 173 XP on claim.");
                break;

            case "main-quest-silt":
                OpenFriends(); Tap(new(201, 515)); Tap(new(196, 466));
                yield return true;
                TapBack(); TapBack(); TapBack();
                Require(InManor && !Game.CanClaimQuest, "an ordinary neighbor's manor does not credit quest 353");
                OpenFriends(); OpenFeatured(); TapBack(); TapBack();
                Require(InManor && Game.HasVisitedNpcManor && !Game.CanClaimQuest && !ReadIslandEstate().CanClaimQuest,
                    "the featured list and historic invitation visit give no quest 353 credit");
                foreach (bool frame in EnterSiltEstate(winter: true)) yield return frame;
                Capture("02-silt-winter-estate");
                Require(!Game.CanClaimQuest, "the Silt visit settles when leaving the estate");
                ExitSiltEstate();
                Require(Game.ActiveQuestId == 353 && Game.CanClaimQuest &&
                    ReadIslandEstate() is { ActiveQuestId: 353, CanClaimQuest: true, HasVisitedNpcManor: true },
                    "leaving Silt's winter manor records a fresh visit and saves the unclaimed reward");
                Console.WriteLine("Quest 353: ordinary manor and ranking gave no credit; leaving Silt saved the unclaimed visit.");
                break;

            case "main-quest-silt-reload":
                Require(InMainQuestDialog && Game.ActiveQuestId == 353 && Game.CanClaimQuest,
                    "quest 353's unclaimed reward is presented after a cold restart");
                int siltXp = Game.Experience;
                Capture("03-silt-reward-on-reload");
                ConfirmQuest();
                Require(ReadIslandEstate() is { ActiveQuestId: 354, QuestProgress: 0 } paid && paid.Experience == siltXp + 50,
                    "manual claim pays 50 XP exactly once and saves quest 354");
                Key(KeyCode.Tab); Key(KeyCode.Tab);
                Tap(new(320, 220));
                yield return true;
                MatchScreenArt(Capture("09-silt-history-review"), "QuestConfirm", 832, 677, 8);
                ConfirmQuest();
                Tap(new(980, 38));
                Require(InManor && Game.Experience == siltXp + 50 && Game.ActiveQuestId == 354,
                    "opening, reviewing and closing the paid history entry cannot claim it again");
                Console.WriteLine("Quest 353 cold restart: manual claim saved quest 354 and exactly 50 XP.");
                break;

            case "main-quest-island":
                Require(Game.Level == 41 && !Game.CanClaimQuest, "quest 308 is accepted at level 41");
                OpenTravelFromService(); Tap(new(96, 433));
                yield return true;
                MatchScreenArt(Capture("04-travel-confirm"), "TravelCancel", 551, 438, 8);
                Tap(new(610, 463));
                Require(!Game.CanClaimQuest && ReadIslandEstate().GoldenIslandSave == null, "cancelling the map flight gives no credit");
                Tap(new(96, 433)); Tap(new(447, 464));
                yield return true;
                Require(InIslandStory && Game.Level == 41 && ReadIslandEstate() is
                    { ActiveQuestId: 308, CanClaimQuest: true, GoldenIslandSave: not null } landed &&
                    landed.Experience == level42 - 51, "the map flight saves an actual landing and leaves the quest unclaimed");
                Capture("05-golden-island-arrival");
                Key(KeyCode.Escape);
                Require(InManor && Game.ActiveQuestId == 308 && Game.CanClaimQuest && Bookmark() == (116, -1),
                    "leaving the island does not claim quest 308 or start the mainland chapter");
                Console.WriteLine("Quest 308: travel map cancellation gave no credit; confirmed landing saved the unclaimed reward at level 41.");
                break;

            case "main-quest-island-reload":
                Require(InMainQuestDialog && Game.ActiveQuestId == 308 && Game.CanClaimQuest && Game.Level == 41,
                    "the level-41 estate can claim its saved arrival after restarting");
                Capture("06-island-reward-on-reload");
                ConfirmQuest();
                for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
                Require(!InCampaign && Bookmark() == (116, -1) && ReadIslandEstate() is
                    { ActiveQuestId: 309, Level: 41 } islandPaid && islandPaid.Experience == level42 - 1,
                    "claiming the 50 XP one point below level 42 leaves chapter 116 queued");
                ConfirmQuest();
                Require(InManor && Game.ActiveQuestId == 309, "the level-41 player can accept the next task");
                Tile bed = Game.Map.Plots.Single(t => Game.GetPlantId(t) == FarmGame.SpinachId);
                Rect flag = CropFlagAt(bed);
                Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
                for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
                Require(InCampaign && Game.Level == 42 && Bookmark() == (116, 0) && ReadIslandEstate().Experience == level42,
                    "one point from harvesting the starter spinach opens chapter 116 at level 42");
                Key(KeyCode.Space);
                Require(Bookmark() == (116, 0), "keyboard activation reveals the dialogue without advancing it twice");
                yield return true;
                Capture("07-chapter-116-first-line");
                Touch(512, 660);
                Require(Bookmark() == (116, 1), "touch activation advances and saves exactly one line");
                Console.WriteLine("Chapter 116 stayed queued one XP below level 42, opened on a real spinach harvest, and saved line two.");
                break;

            case "main-quest-chapter-reload":
                Require(InCampaign && Game.ActiveQuestId == 309 && Game.Experience == level42 && Bookmark() == (116, 1),
                    "a cold restart restores chapter 116 line two and the paid quest");
                Key(KeyCode.Space);
                yield return true;
                Capture("08-chapter-116-reloaded");
                for (int i = 1; i < 4; i++) Key(KeyCode.Right);
                Key(KeyCode.Space);
                Touch(946, 711); // The construction sign sits directly below the dialogue surface.
                Require(InManor && !InCampaign && Bookmark() == (117, -1) && Game.Experience == level42,
                    "finishing the five-line chapter advances the bookmark without repaying quest 308");
                Console.WriteLine("Chapter 116 cold restart: resumed line two, finished all five lines, and saved chapter 117 without another award.");
                break;
        }
    }
}
