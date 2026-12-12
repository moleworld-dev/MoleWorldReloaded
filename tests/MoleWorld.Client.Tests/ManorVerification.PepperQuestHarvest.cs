using WindEngine.Input;
using System.Reflection;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool PepperQuestHarvestSession { get; init; }

    private IEnumerable<bool> VerifyPepperQuestHarvest()
    {
        const string estateKey = "manor/home.bin";
        const int pepper = 3015, gourd = 3007, cropPrice = 3, cropBeans = 11, cropXp = 18;
        const int count = 10, questXp = 310, level13 = 37_750;
        const int gourdPrice = 2, gourdBeans = 8, gourdXp = 4;
        const int initialXp = level13 - count * cropXp - gourdXp - questXp;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Tile bed = scene.InitialObjects.Single(obj => obj.Id == FarmGame.LandId).Site;
        var catalog = ManorCatalog.Default;
        Require(catalog.FindQuest(40) is { TakeLevel: 12, Quantity: count, Story: 16, Experience: questXp, Action: "req_harvest" } harvest &&
            harvest.Objects.SequenceEqual([pepper]) &&
            catalog.FindItem(pepper) is { Name: "辣椒", Type: 3, Level: 12, CostGold: cropPrice, BuildSeconds: 600,
                WiltSeconds: 12_000, RewardGold: cropBeans, RewardExperience: cropXp }, "original pepper and #40 data");

        var objects = scene.InitialObjects.Select(item => item.Site == bed ? item with { Crop = pepper, AgeSeconds = 600 } : item);
        var estate = FarmGame.CreateEstate(scene.Map, testTime, objects, startTutorial: true);
        var active = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
        var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        active.SetValue(estate, 41);
        experience.SetValue(estate, level13);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        active.SetValue(estate, 40);
        experience.SetValue(estate, initialXp);
        Storage!.UserData.Write(estateKey, estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        FarmGame ReadSaved()
        {
            byte[]? bytes = Storage.UserData.Read(estateKey);
            if (bytes != null && FarmGame.TryLoad(scene.Map, bytes, testTime, out var saved)) return saved;
            throw new InvalidDataException("Pepper harvest save is missing or unreadable.");
        }

        void Sow(int id)
        {
            Tap(ToScreen(bed));
            Require(ChoosingSeed, "open the empty field's seed catalogue");
            for (int row = 0; row < 28 && FocusedFieldSeedId != id; row++) Key(KeyCode.Down);
            Require(FocusedFieldSeedId == id, $"focus original seed {id} in the catalogue");
            Key(KeyCode.Return);
            Require(InManor && Game.GetPlantId(bed) == id, $"sow {id} from the real catalogue");
        }

        void Mature()
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            Require(Game.GetPlot(bed, testTime) == CropStage.Mature, "the resident's crop reaches the mature stage");
        }

        void TapFlag()
        {
            Rect flag = CropFlagAt(bed);
            Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        }

        var selection = typeof(ManorApp).GetField("selected", BindingFlags.Instance | BindingFlags.NonPublic)!;
        EnterWithPrimaryTouch();
        for (int frame = 0; frame < 30 && !InMainQuestDialog; frame++) yield return true;
        Require(InMainQuestDialog && Game.Level == 12 && Game.CanAcceptQuest && Game.QuestProgress == 0 &&
            Game.GetPlot(bed, testTime) == CropStage.Mature && !InCampaign,
            $"the ripe pepper is uncredited at the offer: level {Game.Level}, quest {Game.ActiveQuestId}/{Game.QuestProgress}, " +
            $"offer {Game.CanAcceptQuest}, page dialog {InMainQuestDialog}, stage {Game.GetPlot(bed, testTime)}");
        Capture("01-pepper-offer");
        Tap(new(893, 703)); yield return true;
        Require(InManor && !Game.AwaitingQuestAcceptance && Game.QuestProgress == 0,
            "the level-twelve pepper offer returns to the manor with zero credit");
        int startingBeans = Game.Coins;
        var cameraBeforeTap = ManorCameraReference();
        Capture("02-pepper-ready-flag");
        TapFlag();
        Require(Game.QuestProgress == 1 && Game.GetPlot(bed, testTime) == CropStage.Empty &&
            Game.InventoryCount(pepper) == 1 && Game.Coins == startingBeans + cropBeans && Game.Experience == initialXp + cropXp &&
            ManorCameraReference() == cameraBeforeTap && selection.GetValue(this) == null, "the alarm flag harvests the already ripe pepper without selecting its bed");
        yield return true;
        int[] firstHarvest = Capture("03-pepper-harvest-amounts");
        Vector2 foot = ToScreen(bed) + scene.BedFoot(bed) - scene.Center(bed);
        MatchMapAmount(art, firstHarvest, foot - new Vector2(18, 69), "FieldGold", "+11");
        MatchMapAmount(art, firstHarvest, foot - new Vector2(18, 45), "FieldXp", "+18");

        Sow(gourd);
        Mature();
        Tap(ToScreen(bed));
        Require(Game.QuestProgress == 1 && Game.GetPlot(bed, testTime) == CropStage.Empty && Game.InventoryCount(gourd) == 1 &&
            selection.GetValue(this) == null, "harvesting a different crop clears its selection without advancing the pepper task");
        yield return true;

        for (int previous = 1; previous < count; previous++)
        {
            int coins = Game.Coins, xp = Game.Experience;
            Sow(pepper);
            Require(Game.Coins == coins - cropPrice && Game.QuestProgress == previous && !Game.CanClaimQuest,
                "sowing pays three beans and keeps harvest progress unchanged");
            if (previous == 1)
            {
                Tap(ToScreen(bed));
                Require(ReadingCrop && Game.QuestProgress == 1 && Game.Coins == coins - cropPrice,
                    "tapping a growing pepper opens its status instead of counting a harvest");
                Key(KeyCode.Escape); yield return true;
            }
            Mature();
            if ((previous & 1) == 0) TapFlag(); else Tap(ToScreen(bed));
            int harvested = previous + 1;
            Require(Game.GetPlot(bed, testTime) == CropStage.Empty && Game.InventoryCount(pepper) == harvested &&
                Game.QuestProgress == harvested && Game.CanClaimQuest == (harvested == count) &&
                Game.Coins == coins - cropPrice + cropBeans && Game.Experience == xp + cropXp &&
                ManorCameraReference() == cameraBeforeTap && selection.GetValue(this) == null && !InCampaign,
                $"harvest {harvested} immediately credits one pepper, eleven beans and eighteen XP");
            if (harvested is 5 or count)
            {
                FarmGame saved = ReadSaved();
                Require(saved.ActiveQuestId == 40 && saved.QuestProgress == harvested && saved.InventoryCount(pepper) == harvested &&
                    saved.GetPlot(bed, testTime) == CropStage.Empty && saved.Coins == Game.Coins && saved.Experience == Game.Experience,
                    $"harvest {harvested} is persisted before the next update");
                Console.WriteLine($"#{Game.ActiveQuestId} harvest {harvested}/{count}: {Game.Coins} beans, {Game.Experience} XP, ripe flag consumed, save read back.");
            }
            yield return true;
        }

        for (int frame = 0; frame < 30 && !InMainQuestDialog; frame++) yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest && Game.Level == 12 && Game.Experience == level13 - questXp && !InCampaign,
            "the tenth pepper opens the unpaid 310-XP receipt before chapter sixteen");
        MatchScreenArt(Capture("04-pepper-reward"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703));
        for (int frame = 0; frame < 50 && !InCampaign; frame++) yield return true;
        byte[]? story = Storage.UserData.Read(HandoffStoryKey);
        FarmGame claimed = ReadSaved();
        Require(InCampaign && story is { Length: 12 } && BitConverter.ToInt32(story, 4) == 16 && BitConverter.ToInt32(story, 8) == 0 &&
            claimed.IsQuestCompleted(40) && claimed.ActiveQuestId == 41 && claimed.CanAcceptQuest && claimed.Level == 13 &&
            claimed.Experience == level13 && claimed.InventoryCount(pepper) == count &&
            claimed.Coins == startingBeans + count * cropBeans - (count - 1) * cropPrice + gourdBeans - gourdPrice,
            "claiming #40 pays once, unlocks chapter sixteen, and saves the level-thirteen handoff to #41");
        Capture("05-chapter-sixteen-entry");
        Console.WriteLine($"#40 receipt: {questXp} XP entered once, level {claimed.Level}, chapter 16 line 1, next main quest {claimed.ActiveQuestId}.");
    }
}
