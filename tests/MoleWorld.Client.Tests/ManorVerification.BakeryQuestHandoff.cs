using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool BakeryQuestHandoffSession { get; init; }

    private IEnumerable<bool> VerifyBakeryQuestHandoff(bool resume)
    {
        const int tomato = 3006, seedPrice = 8, cropBeans = 10, cropXp = 5, harvests = 4;
        const int startingBeans = 444, startingXp = 1964, receipt16 = 135, receipt17 = 2250, duration = 120;
        const int workingBeans = startingBeans + (cropBeans - seedPrice) * harvests;
        const int workingXp = startingXp + cropXp * harvests + receipt16;
        const string estateKey = "manor/home.bin";
        string checkpoint = Path.Combine(runRoot, "bakery-dispatch-checkpoint.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(item => item.Id == FarmGame.LandId).Site;
        var catalog = ManorCatalog.Default;
        Vector2 populationAnchor = new(512, 422);
        Require(catalog.FindItem(tomato) is { Name: "西红柿", CostGold: seedPrice, BuildSeconds: 300, RewardGold: cropBeans, RewardExperience: cropXp } &&
            catalog.FindQuest(16) is { Action: "req_harvest", Quantity: harvests, Experience: receipt16 } harvest && harvest.Objects.SequenceEqual([tomato]) &&
            catalog.FindQuest(17) is { TakeLevel: 6, Action: "req_work", Quantity: duration, Experience: receipt17, Story: 8 } bakery &&
            bakery.Objects.SequenceEqual([1]), "original tomato task and one-resident, two-minute bakery job");

        (int Chapter, int Line) Bookmark()
        {
            byte[]? journal = Storage!.UserData.Read(HandoffStoryKey);
            Require(journal is { Length: 12 } && journal.AsSpan(0, 4).SequenceEqual("MWS2"u8), "saved campaign bookmark");
            return (BitConverter.ToInt32(journal!, 4), BitConverter.ToInt32(journal!, 8));
        }

        if (!resume)
        {
            // Match the previous Windows route's post-#15 wallet and XP. Chapter seven has been read.
            var objects = scene.InitialObjects.Select(item => item.Site == bed ? item with { Crop = 0 } : item);
            var estate = FarmGame.CreateEstate(scene.Map, testTime, objects, startTutorial: true);
            var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
            var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
            activeQuest.SetValue(estate, 18);
            experience.SetValue(estate, workingXp + receipt17);
            estate.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
            activeQuest.SetValue(estate, 16);
            experience.SetValue(estate, startingXp);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startingBeans);
            Storage!.UserData.Write(estateKey, estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

            Tap(new(512, 686));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 16 && Game.AwaitingQuestAcceptance && Game.Level == 6,
                "the #16 starting save uses the previous route's earned 1,964 XP, which already reaches level six");
            Tap(new(893, 703)); yield return true;
            for (int count = 0; count < harvests; count++)
            {
                int beans = Game.Coins, xp = Game.Experience;
                Tap(ToScreen(bed)); yield return true;
                Require(ChoosingSeed, "the empty field opens the original seed list");
                for (int row = 0; row < 30 && FocusedFieldSeedId != tomato; row++) Key(KeyCode.Down);
                Require(FocusedFieldSeedId == tomato, "the seed list focuses the original tomato");
                if (count == 0) { yield return true; Capture("01-tomato-seed"); }
                Key(KeyCode.Return); yield return true;
                Require(InManor && Game.GetPlantId(bed) == tomato && Game.QuestProgress == count && Game.Coins == beans - seedPrice,
                    "sowing charges eight beans without advancing the harvest goal");
                var work = Game.FieldWorkers[bed];
                Require(work.EndsAt - work.GrowsAt == 300_000, "the sowing timer uses the original five-minute growth");
                testTime = DateTimeOffset.FromUnixTimeMilliseconds(work.EndsAt);
                base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
                Require(Game.GetPlot(bed, testTime) == CropStage.Mature, "tomato matured in the base farming update");
                if (count == 0) Capture("02-ripe-tomato");
                Tap(ToScreen(bed)); yield return true;
                Require(Game.ActiveQuestId == 16 && Game.QuestProgress == count + 1 && Game.InventoryCount(tomato) == count + 1 &&
                    Game.GetPlot(bed, testTime) == CropStage.Empty && Game.Coins == beans - seedPrice + cropBeans &&
                    Game.Experience == xp + cropXp && Game.CanClaimQuest == (count == harvests - 1),
                    "each actual tomato harvest pays ten beans, grants five XP and adds exactly one quest count");
            }
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.CanClaimQuest, "the fourth tomato opens the completion dialog");
            MatchScreenArt(Capture("03-tomato-reward"), "QuestXp", 454, 647, 8);
            Tap(new(893, 703));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 17 && Game.AwaitingQuestAcceptance && Game.Level == 6 &&
                Game.Coins == workingBeans && Game.Experience == workingXp && !Game.IsWorking && Bookmark() == (8, -1),
                "claiming #16 grants 135 XP and opens Puti's available bakery dispatch");
            int workforce = Game.AvailableResidentCount, shells = Game.BonusCurrency;
            MatchScreenArt(Capture("04-bakery-dispatch"), "QuestDispatch", 811, 592, 8);
            int[] beforeActors = IdleResidentActors.Select(actor => actor.Id).Order().ToArray();
            Require(beforeActors.Length == workforce, "all available residents have an idle manor actor before dispatch");
            Tap(new(892, 618)); yield return true;
            var quote = Game.QuoteWorkRecall(testTime);
            Require(InManor && Game.ActiveQuestId == 17 && !Game.AwaitingQuestAcceptance && Game.IsWorking &&
                Game.WorkRemaining(testTime) == duration && Game.AvailableResidentCount == workforce - 1 &&
                Game.Coins == workingBeans && Game.Experience == workingXp && Game.BonusCurrency == shells && quote.HasValue,
                "one resident is dispatched for 120 seconds without paying or advancing the quest");
            Require(IdleResidentActors.Select(actor => actor.Id).Order().SequenceEqual(beforeActors.Skip(1)),
                "the first idle actor disappears immediately without walking away or removing the other actors");
            Console.WriteLine($"Dispatch removed actor {beforeActors[0]}; idle workforce {workforce}->{workforce - 1}.");
            MatchMapAmount(art, Capture("04a-bakery-dispatched-minus-one"), populationAnchor, "HudMole", "-1");
            base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
            MatchMapAmount(art, ReadFrame(), populationAnchor, "HudMole", "-1");
            File.WriteAllLines(checkpoint, [quote!.Value.StartedAt.ToString(), workforce.ToString(), shells.ToString()]);
            Console.WriteLine($"#16 harvested four tomatoes and granted 135 XP. #17 dispatched one resident for {duration}s at {workingBeans} beans and {workingXp} XP.");
            yield break;
        }

        string[] dispatch = File.ReadAllLines(checkpoint);
        var started = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(dispatch[0]));
        int available = int.Parse(dispatch[1]), originalShells = int.Parse(dispatch[2]);
        testTime = started.AddSeconds(duration / 2);
        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.ActiveQuestId == 17 && Game.IsWorking && !Game.CanClaimQuest && Game.WorkRemaining(testTime) == 60 &&
            Game.AvailableResidentCount == available - 1 && Game.Experience == workingXp && Game.Coins == workingBeans &&
            Game.BonusCurrency == originalShells, "cold read retains one dispatched resident and sixty seconds left");
        int[] coldActors = IdleResidentActors.Select(actor => actor.Id).Order().ToArray();
        Require(coldActors.Length == available - 1, "the cold manor still displays one fewer idle actor");
        MatchMapAmount(art, Capture("04b-bakery-cold-map"), populationAnchor, "HudMole", "-1", absent: true);
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.QuoteWorkRecall(testTime) is { RemainingSeconds: 60 }, "opening the real quest page shows the one-minute countdown");
        int[] half = Capture("05-bakery-cold-one-minute");
        MatchScreenArt(half, "FieldQuick", 824, 536, 8);
        testTime = started.AddMilliseconds(duration * 1000 - 1);
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        Require(InMainQuestDialog && Game.IsWorking && !Game.CanClaimQuest && Game.WorkRemaining(testTime) == 1 &&
            Game.QuoteWorkRecall(testTime) is { RemainingSeconds: 0 } && Game.AvailableResidentCount == available - 1 &&
            Game.Experience == workingXp && Changed(half, Capture("06-bakery-final-millisecond"), new(350, 643, 300, 35)) > 50,
            "one millisecond before deadline the original display has rounded down to zero and the resident remains away");

        testTime = started.AddSeconds(duration);
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 17 && !Game.IsWorking && Game.AvailableResidentCount == available &&
            Game.CanClaimQuest && Game.QuoteWorkRecall(testTime) == null && Game.Experience == workingXp &&
            Game.Coins == workingBeans && Game.BonusCurrency == originalShells && Bookmark() == (8, -1),
            "the exact deadline naturally returns the resident and opens the unclaimed 2250 XP dialogue");
        MatchScreenArt(Capture("07-bakery-natural-return"), "QuestXp", 454, 647, 8);
        var returnedActors = IdleResidentActors.OrderBy(actor => actor.Id).ToArray();
        Require(returnedActors.Length == available && returnedActors.Take(coldActors.Length).Select(actor => actor.Id).SequenceEqual(coldActors) &&
            returnedActors[^1].Id > coldActors[^1] && returnedActors[^1].BornAt.HasValue,
            "natural return creates one new idle actor at a manor birth tile");
        Console.WriteLine($"At 120s actor {returnedActors[^1].Id} was born at {returnedActors[^1].BornAt}; idle workforce {available - 1}->{available}.");
        Key(KeyCode.Escape); yield return true;
        Require(InManor && Game.CanClaimQuest && Game.Experience == workingXp, "closing the receipt to inspect the map leaves its award unclaimed");
        MatchMapAmount(art, Capture("07a-bakery-return-map"), populationAnchor, "HudMole", "+1", absent: true);
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest, "the unpaid bakery receipt can still be opened from the manor");
        Tap(new(893, 703));
        for (int i = 0; i < 90 && !InCampaign; i++) yield return true;
        Require(InCampaign && Bookmark() == (8, 0) && Game.ActiveQuestId == 18 && Game.IsQuestCompleted(17) &&
            Game.Experience == workingXp + receipt17 && Game.Coins == workingBeans, "claiming 2250 XP opens the original chapter eight exactly once");
        VerifyStoryPixels(Capture("08-chapter-eight"), "StoryFace_kula", 62, 507, false, 231);
        for (int line = 0; line < 4; line++)
        {
            Tap(new(640, 180));
            if (Bookmark() == (8, line)) Tap(new(640, 180));
            Require(line < 3 ? InCampaign && Bookmark() == (8, line + 1) : !InCampaign && Bookmark() == (9, -1),
                $"chapter eight advances through source line {line + 1}");
            yield return true;
        }
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuest is { Id: 18, Title: "库拉的第二个谜语！", Action: "req_harvest", Quantity: 4 } next &&
            next.Objects.SequenceEqual([3008]) && Game.AwaitingQuestAcceptance && !InCampaign &&
            Game.Experience == workingXp + receipt17 && Game.Coins == workingBeans,
            "chapter eight hands off to Puti's original second riddle without duplicating the award");
        MatchScreenArt(Capture("09-second-riddle-offer"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703)); yield return true;
        byte[]? finalSave = Storage!.UserData.Read(estateKey);
        Require(InManor && Game.ActiveQuestId == 18 && !Game.AwaitingQuestAcceptance && !Game.CanClaimQuest && Game.QuestProgress == 0 &&
            finalSave != null && FarmGame.TryLoad(scene.Map, finalSave, testTime, out var restored) &&
            restored.ActiveQuestId == 18 && restored.IsQuestCompleted(17) && !restored.IsWorking &&
            restored.Experience == workingXp + receipt17 && restored.Coins == workingBeans && restored.AvailableResidentCount == available,
            "the #18 acceptance stays in the manor and disk preserves #17's natural return and single reward");
        Console.WriteLine($"#17 cold restored 60s, remained away at 119999ms and returned at 120000ms. Click awarded {receipt17} XP. Chapter 8, then #18, at {Game.Coins} beans and {Game.Experience} XP.");
    }
}
