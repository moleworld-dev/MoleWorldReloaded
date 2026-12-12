using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool DecorationOutputSession { get; init; }

    private IEnumerable<bool> VerifyDecorationOutput()
    {
        const int rackId = 14127, catId = 14126, rackBeans = 16, catXp = 280;
        const string saveKey = "manor/home.bin";
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var catalog = ManorCatalog.Default;
        Require(catalog.FindItem(rackId) is { Level: 19, CostGold: 1200, BuildSeconds: 1200 } rackItem &&
            rackItem.Field("need_farmer_to_build") == 1 && rackItem.Field("update_out_gold") == 15 &&
            catalog.FindItem(catId) is { Level: 20, CostGold: 5000, BuildSeconds: 0 } catItem &&
            catItem.Fields.GetValueOrDefault("music") == "SOUND_012" && catItem.Field("update_out_exp") == 250,
            "original rack unlock, price and twenty-minute construction, and the instant cat's source sound and output");
        Require(catalog.FindQuest(82) is { Story: 38, Experience: 600, Action: "req_own" } rackQuest &&
            rackQuest.Objects.SequenceEqual([rackId]) && catalog.FindQuest(88) is { Story: 41, Experience: 720, Action: "req_own" } catQuest &&
            catQuest.Objects.SequenceEqual([catId]), "the original task receipts, items and story links");

        const string storyKey = "manor/home-story.bin";
        void StartFromChapter(int chapter)
        {
            var mark = new byte[12];
            "MWS2"u8.CopyTo(mark);
            BitConverter.TryWriteBytes(mark.AsSpan(4), chapter);
            BitConverter.TryWriteBytes(mark.AsSpan(8), -1);
            Storage!.UserData.Write(storyKey, mark);
            typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
        }
        (int Chapter, int Line) Bookmark()
        {
            byte[] mark = Storage!.UserData.Read(storyKey)!;
            return (BitConverter.ToInt32(mark, 4), BitConverter.ToInt32(mark, 8));
        }
        var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
        StartFromChapter(38);

        testTime = testTime.AddHours(-3);
        var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        activeQuest.SetValue(estate, 82);
        SetFixtureBalance(estate, experience: 362000);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        SetFixtureBalance(estate, coins: 7000, experience: 362000);
        Storage!.UserData.Write(saveKey, estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        EnterWithPrimaryTouch(); yield return true;
        base.OnActiveChanged(true);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.Level == 20 && Game.ActiveQuestId == 82 && Game.AwaitingQuestAcceptance,
            "isolated level 20 manor opens the rack task offer");

        Tile BuyAt(int id, Vector2 goal)
        {
            Require(InMainQuestDialog && Game.AwaitingQuestAcceptance, "the normal task is pending before the store");
            Tap(new(893, 703));
            Require(!InManor && !Game.AwaitingQuestAcceptance, "accepting the task opens its real store shelf");
            Tap(new(266, 683));
            Require(EditingObject && Game.SelectedConstructionId == id, $"the original shop starts a preview for {id}");
            var sites = from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height)
                        let site = new Tile(x, y)
                        let cropped = ToScreen(site)
                        where cropped.X is > 280 and < 800 && cropped.Y is > 360 and < 600 &&
                              Game.CanPreviewPlacement(null, site, id, false, false)
                        orderby Vector2.DistanceSquared(cropped, goal)
                        select site;
            Tile tile = sites.First();
            PlaceOnMap(tile);
            return tile;
        }

        IEnumerable<bool> ClaimAndAdvance(int task, int chapter, int lines, int reward, int next, string screenshot)
        {
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            if (!InMainQuestDialog) { Key(KeyCode.Tab); yield return true; }
            Require(InMainQuestDialog && Game.ActiveQuestId == task && Game.CanClaimQuest, $"task {task} offers its manual reward");
            int xpBefore = Game.Experience;
            int coinsBefore = Game.Coins;
            Tap(new(893, 703));
            for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
            Require(InCampaign && Bookmark() == (chapter, 0) && Game.IsQuestCompleted(task) &&
                Game.Experience == xpBefore + reward && Game.Coins == coinsBefore, $"manual receipt {task} pays {reward} XP and opens chapter {chapter}");
            Capture(screenshot);
            for (int line = 0; line < lines; line++)
            {
                Tap(new(640, 180));
                if (Bookmark() == (chapter, line)) Tap(new(640, 180));
                Require(line + 1 < lines ? InCampaign && Bookmark() == (chapter, line + 1) : !InCampaign && Bookmark() == (chapter + 1, -1),
                    $"chapter {chapter} advances from source line {line + 1}");
                yield return true;
            }
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == next && Game.AwaitingQuestAcceptance && Game.Experience == xpBefore + reward,
                $"chapter {chapter} hands off to task {next} without a repeated payout");
        }

        int beans = Game.Coins;
        Tile rack = BuyAt(rackId, new(730, 435)); yield return true;
        Require(Game.Coins == beans - 1200 && Game.GetLand(rack) == LandStage.Building &&
            Game.GetConstructionQuote(rack, CurrentTime) is { DurationSeconds: 1200 } &&
            Game.GetProduction(rack, CurrentTime) == null, "the 1200-bean rack needs a resident for 1200 seconds and has no worksite output");
        Capture("01-rack-worksite");
        FinishBoughtWorksite(rack); yield return true;
        Require(Game.GetProduction(rack, CurrentTime) is { RemainingSeconds: 0, IntervalSeconds: 86400, Coins: rackBeans, Experience: 0 },
            "the completed rack offers its first production immediately");
        foreach (bool frame in ClaimAndAdvance(82, 38, 5, 600, 83, "02-chapter-38-after-rack")) yield return frame;

        // Keep the actual rack and its clock. Skip the unrelated #83–87 tasks in this fixture.
        // Level 21 is the original chapter 41 gate and shares level 20's yield rate.
        Key(KeyCode.Escape);
        activeQuest.SetValue(Game, 88);
        Game.ApplyIslandAccountChange(0, 0, 465350 - Game.Experience);
        StartFromChapter(41);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 88 && Game.Level == 21 && Game.AwaitingQuestAcceptance &&
            Game.GetStructureId(rack) == rackId, "the second fixture preserves the rack and opens the white cat task");

        beans = Game.Coins;
        var cameraBeforePurchase = ManorCameraReference();
        Tile cat = BuyAt(catId, new(455, 500));
        Require(Game.Coins == beans - 5000 && Game.GetLand(cat) == LandStage.Ready &&
            ManorCameraReference() == cameraBeforePurchase &&
            Game.CanClaimQuest && Game.GetProduction(cat, CurrentTime) is { RemainingSeconds: 0, IntervalSeconds: 86400, Coins: 0, Experience: catXp },
            "the cat's green check pays and places it immediately without panning or a resident, and its first production is ready");
        yield return true;
        base.OnUpdate(TimeSpan.FromSeconds(3.1)); yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }

        Vector2 Foot(Tile site) => ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
        Vector2 FlagPoint(Rect flag) => new(flag.X + flag.Width / 2f, flag.Y + flag.Height / 2f);
        var sourceFlag = art.Picture("HudExperience");
        void CheckFlag(int[] frame, Tile site)
        {
            Rect flag = ProductionFlagAt(site);
            Require(flag.Width == sourceFlag.Width && flag.Height == sourceFlag.Height, "fixed output uses one original XP icon at source size");
            MatchScreenArt(frame, "HudExperience", flag.X, flag.Y, 8);
        }
        void CheckAmounts(int[] frame)
        {
            MatchMapAmount(art, frame, Foot(rack) - new Vector2(18, 69), "FieldGold", "+16");
            MatchMapAmount(art, frame, Foot(cat) - new Vector2(18, 15), "FieldXp", "+280");
        }

        int[] ready = Capture("03-both-ready-output-icons");
        CheckFlag(ready, rack);
        CheckFlag(ready, cat);
        var camera = ManorCameraReference();
        beans = Game.Coins;
        int xp = Game.Experience;
        Tap(ToScreen(rack)); Tap(ToScreen(cat));
        bool hasAudio = Audio != null;
        if (hasAudio) Require(PlayingFarmSound("FarmObjectTouch_SOUND_012") && PlayingFarmSound(99),
            "the white cat body plays original SOUND_012 as well as the common output effect");
        Require(InManor && Game.Coins == beans + rackBeans && Game.Experience == xp + catXp &&
            ManorCameraReference() == camera && !Game.IsProductionReady(rack, CurrentTime) &&
            !Game.IsProductionReady(cat, CurrentTime),
            "body taps immediately collect both fixed outputs with the camera still");
        yield return true;
        CheckAmounts(Capture("04-body-paid-coins-and-xp"));

        DateTimeOffset nextDue = CurrentTime.AddDays(1);
        testTime = nextDue.AddMilliseconds(-1);
        base.OnUpdate(TimeSpan.FromSeconds(3.1)); yield return true;
        Tap(ToScreen(rack)); Tap(ToScreen(cat));
        Require(InManor && Game.Coins == beans + rackBeans && Game.Experience == xp + catXp &&
            ManorCameraReference() == camera && Game.GetProduction(rack, CurrentTime)?.RemainingMilliseconds == 1 &&
            Game.GetProduction(cat, CurrentTime)?.RemainingMilliseconds == 1,
            "body taps during the last cooldown millisecond leave funds and camera position unchanged");
        testTime = nextDue;
        base.OnUpdate(TimeSpan.FromMilliseconds(16)); yield return true;
        int[] mature = Capture("05-both-icons-at-deadline");
        CheckFlag(mature, rack);
        CheckFlag(mature, cat);
        Vector2 rackFlag = FlagPoint(ProductionFlagAt(rack)), catFlag = FlagPoint(ProductionFlagAt(cat));
        Tap(rackFlag); Tap(catFlag);
        Require(InManor && Game.Coins == beans + 2 * rackBeans && Game.Experience == xp + 2 * catXp &&
            ManorCameraReference() == camera && !Game.IsProductionReady(rack, CurrentTime) &&
            !Game.IsProductionReady(cat, CurrentTime), "the shared ready icon collects the second cycle once for each object without moving");
        yield return true;
        CheckAmounts(Capture("06-flags-paid-coins-and-xp"));
        Tap(ToScreen(rack)); Tap(ToScreen(cat));
        Require(Game.Coins == beans + 2 * rackBeans && Game.Experience == xp + 2 * catXp,
            "another tap after the flag payout cannot pay twice");

        foreach (bool frame in ClaimAndAdvance(88, 41, 7, 720, 89, "07-chapter-41-after-cat")) yield return frame;
        Capture("08-next-task-89");
        Require(FarmGame.TryLoad(scene.Map, Storage.UserData.Read(saveKey)!, CurrentTime, out var restored) &&
            restored.GetStructureId(rack) == rackId && restored.GetStructureId(cat) == catId &&
            restored.GetProduction(rack, CurrentTime) is { RemainingSeconds: 86400, Coins: rackBeans } &&
            restored.GetProduction(cat, CurrentTime) is { RemainingSeconds: 86400, Experience: catXp } &&
            restored.ActiveQuestId == 89 && restored.IsQuestCompleted(88) && restored.Coins == Game.Coins && restored.Experience == Game.Experience,
            "the actual disk save preserves both placements, payouts and reset clocks through the story handoff");
        Console.WriteLine($"Rack 14127: level 19, 1200 beans, 1200s construction; +{rackBeans} beans per cycle. " +
            $"Cat 14126: level 20, +{catXp} XP per cycle. Bodies and native shared flags pay immediately, cooling taps stay put, both reset clocks cold-read.");
        Console.WriteLine(hasAudio ? "Cat SOUND_012 and common output sound 99 observed." : "The test host has no audio device.");
        Console.WriteLine("#82 paid 600 XP, chapter 38 (five lines) opened #83. #88 paid 720 XP, chapter 41 (seven lines) opened #89.");
    }
}
