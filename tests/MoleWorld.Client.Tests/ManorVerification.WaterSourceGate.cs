using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool WaterSourceGateSession { get; init; }

    private IEnumerable<bool> VerifyResidentHello(ManorScene scene, ManorContent art, Dictionary<int, Vector2> beforeWalk)
    {
        Vector2 ScreenFoot(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        var nearby = IdleResidentActors
            .Where(r => Vector2.Distance(beforeWalk[r.Id], r.Position) > 4 &&
                !Game.IsWalkBlocked(scene.Pick(r.Position - new Vector2(0, 24))))
            .OrderBy(r => Vector2.DistanceSquared(ScreenFoot(r.Position), new(510, 400))).First();
        if (!InMapView(ScreenFoot(nearby.Position)))
            PanManorTo(scene.Pick(nearby.Position), new(510, 400));
        Vector2 foot = ScreenFoot(nearby.Position);
        Require(InMapView(foot), "the walking resident is visible");
        Vector2 hit = foot - new Vector2(0, 24);
        Tap(hit);
        int[] sounds = [5, 6, 7, 8, 191, 192, 194, 208];
        if (Audio != null)
        {
            int heard = Array.Find(sounds, PlayingFarmSound);
            Require(heard != 0, "touching the resident plays an original greeting sample");
            Console.WriteLine($"Resident greeting sound.plist ID {heard} is playing.");
        }
        yield return true;
        for (int i = 1; i <= 10; i++)
        {
            base.OnUpdate(TimeSpan.FromMilliseconds(250));
            yield return true;
            if (i <= 8)
                Require(InManor && IdleResidentActors.Single(r => r.Id == nearby.Id).Position == nearby.Position,
                    "the greeting pauses the current route");
            if (i == 3) MatchActorFrame(art, Capture("00-resident-greeting"), foot, "Actor_mole_data", "Actor_mole", [3, 21]);
            if (i == 5) Tap(hit);
        }
        var resumed = IdleResidentActors.Single(r => r.Id == nearby.Id);
        Require(Vector2.Dot(resumed.Position - nearby.Position, nearby.Position - beforeWalk[nearby.Id]) > 0,
            "a second tap does not restart the greeting and the resident continues along the same route");
        Console.WriteLine($"Resident {nearby.Id} paused on touch, ignored a repeat tap and continued the previous walk.");
    }

    private IEnumerable<bool> VerifyWaterSourceGate()
    {
        const int workSeconds = 79200, reward = 318, beforeXp = 7131, levelNineXp = 7450;
        const string estateKey = "manor/home.bin";
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(item => item.Id == FarmGame.LandId).Site;
        var objects = scene.InitialObjects.Select(item => item.Site == bed ? item with { Crop = 0 } : item);
        var bridgeStart = testTime.AddMinutes(-30);
        var estate = FarmGame.CreateEstate(scene.Map, bridgeStart, objects, startTutorial: true);
        var activeQuest = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
        var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        activeQuest.SetValue(estate, 23);
        SetFixtureBalance(estate, coins: 2000, experience: levelNineXp, shells: 75);
        Require(estate.PlaceFirstBridge(bridgeStart), "place the bridge completed earlier in the main story");
        estate.Update(0, testTime);
        Require(estate.ResidentBornAreaKey == 5, "the completed wooden bridge opens the second birth area");
        for (int i = 0; i < 12; i++) Require(estate.RecruitResident(), "recruit residents before the saved dispatch");
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        activeQuest.SetValue(estate, 22);
        experience.SetValue(estate, beforeXp);
        int population = estate.AvailableResidentCount, shells = estate.BonusCurrency;
        Require(estate.Level == 8 && estate.ActiveQuest is { Action: "req_work", Quantity: workSeconds, Experience: reward, Story: 10 } job &&
            job.Objects.SequenceEqual([1]) && estate.AcceptQuest(testTime), "fixture starts with the original one-resident 22-hour dispatch");
        Storage!.UserData.Write(estateKey, estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        (int Chapter, int Line) Bookmark()
        {
            byte[]? data = Storage.UserData.Read(HandoffStoryKey);
            Require(data is { Length: 12 } && data.AsSpan(0, 4).SequenceEqual("MWS2"u8), "saved campaign bookmark");
            return (BitConverter.ToInt32(data!, 4), BitConverter.ToInt32(data!, 8));
        }

        var due = testTime.AddSeconds(workSeconds);
        testTime = due.AddMilliseconds(-1);
        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.ActiveQuestId == 22 && Game.IsWorking && !Game.CanClaimQuest &&
            Game.WorkRemaining(testTime) == 1 && Game.AvailableResidentCount == population - 1,
            "offline until the last millisecond leaves the 22-hour resident away");
        var residents = IdleResidentActors;
        Require(residents.Length == population - 1 && residents.Select(r => r.Id).Distinct().Count() == residents.Length,
            "only available residents appear on load and each has its own actor");
        foreach (var resident in residents)
        {
            Require(resident.BornAt is {} tile && !Game.IsWalkBlocked(tile) &&
                resident.Position == scene.Center(tile) + new Vector2(0, scene.TileHeight * .5f),
                $"resident {resident.Id} is on the front corner of a legal birth tile");
            float originalX = resident.Position.X - 36 * scene.TileWidth / 2;
            float originalY = scene.PixelHeight - resident.Position.Y;
            Require(originalX >= 950 - scene.TileWidth / 2 && originalX <= 2850 + scene.TileWidth / 2 &&
                originalY >= 350 - scene.TileHeight && originalY <= 950 + scene.TileHeight / 2,
                $"resident {resident.Id} falls inside the original bridge-expanded area after tile alignment");
        }
        Require(residents.Any(r => r.Position.X > 1900 + 36 * scene.TileWidth / 2 + scene.TileWidth / 2) &&
            residents.Any(r => r.Position.X < 1900 + 36 * scene.TileWidth / 2 - scene.TileWidth / 2),
            "residents appear in both the original and the bridge extension of the authored rectangle");
        Console.WriteLine($"Expanded manor opened with {residents.Length}/{population} citizens present, foot X {residents.Min(r => r.Position.X)}–{residents.Max(r => r.Position.X)}, one resident away on #22.");
        frameClockPaused = true;
        for (int i = 0; i < 9; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.25));
            yield return true;
        }
        var routes = ResidentWanderRoutes.ToArray();
        Require(routes.Length >= 2 && routes.Select(r => r.Edge).Distinct().Count() >= 2, "residents choose independent routes");
        int atEdge = 0;
        foreach (var route in routes)
        {
            Tile previous = route.From;
            foreach (Tile tile in route.Path)
            {
                var delta = scene.Center(tile) - scene.Center(previous);
                Require(!Game.IsWalkBlocked(tile) && Math.Abs(delta.X) == 30 && Math.Abs(delta.Y) == 15,
                    "every pending step leads to an adjacent walkable diamond");
                previous = tile;
            }
            var end = scene.Center(previous);
            float x = end.X - 1080, y = scene.PixelHeight - end.Y;
            // 5.5.0 curWalkableArea after the first bridge is (750,350,2250,700). Allow for tile snapping.
            bool onStrip = route.Edge switch
            {
                0 => x is >= 720 and <= 840, 1 => x is >= 2910 and <= 3030,
                2 => y is >= 1005 and <= 1065, 3 => y is >= 335 and <= 395, _ => false
            };
            if (onStrip) atEdge++;
        }
        Require(atEdge >= 2, "reachable walks aim at native edge strips inside the expanded map");
        var beforeWalk = IdleResidentActors.ToDictionary(r => r.Id, r => r.Position);
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        int atSpeed = IdleResidentActors.Count(r => Math.Abs(Vector2.Distance(r.Position, beforeWalk[r.Id]) - 4.47f) < .01f);
        Require(atSpeed >= 2, "ordinary residents travel at the original 44.7 pixels per second");
        Capture("00-residents-in-expanded-manor");
        foreach (bool frame in VerifyResidentHello(scene, art, beforeWalk)) yield return frame;
        frameClockPaused = false;
        Console.WriteLine($"{routes.Length} active routes had legal steps; {atEdge} ended on native edge strips and {atSpeed} residents moved 4.47 pixels in 100 ms.");
        testTime = due;
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 22 && !Game.IsWorking && Game.CanClaimQuest &&
            Game.AvailableResidentCount == population && Game.Experience == beforeXp && Game.BonusCurrency == shells,
            "natural return opens the unclaimed #22 receipt without paying XP or shells");
        Require(IdleResidentActors.Length == population && residents.All(r => IdleResidentActors.Any(a => a.Id == r.Id)),
            "the dispatched resident returns without replacing the existing residents");
        MatchScreenArt(Capture("01-water-source-natural-receipt"), "QuestXp", 454, 647, 8);

        Key(KeyCode.Escape); yield return true;
        Require(InManor && Game.CanClaimQuest, "closing the receipt stays in the manor without reopening it or claiming");
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest, "the closed receipt remains manually reopenable");
        Key(KeyCode.Escape); yield return true;
        Require(InManor, "closing the manually reopened receipt returns to the manor");
        Key(KeyCode.Escape); yield return true;
        Tap(new(512, 686)); yield return true;
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 22 && Game.CanClaimQuest && Game.Experience == beforeXp,
            "re-entering the home manor in the same process restores the pending #22 receipt automatically");
        MatchScreenArt(Capture("02-water-source-reentered-receipt"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703)); yield return true;
        Require(InManor && Game.IsQuestCompleted(22) && Game.ActiveQuestId == 23 && Game.AwaitingQuestAcceptance &&
            !Game.CanAcceptQuest && Game.Level == 8 && Game.Experience == beforeXp + reward && PutiQuestWorld == null && Bookmark() == (10, -1),
            "claiming below level nine awards 318 XP, keeps chapter ten pending and suppresses Puti's offer");

        Key(KeyCode.Escape); yield return true;
        Tap(new(512, 686)); yield return true;
        Require(InManor && !InCampaign && !Game.CanAcceptQuest && PutiQuestWorld == null && Bookmark() == (10, -1),
            "re-entering below level nine leaves the chapter and offer pending");
        var hit = PutiScreenPosition ?? throw new InvalidOperationException("Puti should remain on the map without a quest.");
        var camera = scene.Center(bed) - ToScreen(bed);
        var putiTile = scene.Pick(hit + camera);
        PanManorTo(new(putiTile.X, 14), new(505, 400));
        Tap(PutiScreenPosition!.Value); yield return true;
        Require(!InManor && !InMainQuestDialog && !Game.CanAcceptQuest, "Puti opens his help dialogue instead of accepting the locked task.");
        var help = Capture("03-puti-between-levels");
        var puti = art.Picture("StoryFace_puti");
        MatchScreenArt(help, "StoryFace_puti", 120 - puti.Width / 2, 628 - puti.Height / 2, 8);
        MatchScreenArt(help, "QuestConfirm", 832, 677, 8);
        Tap(new(515,215)); yield return true;
        Require(!InManor, "Tapping the scenery behind Puti does not dismiss his help.");
        Tap(new(893,703)); yield return true;
        Require(InManor && (Audio == null || PlayingFarmSound(37)) && Game.Experience == beforeXp + reward &&
            Game.ActiveQuestId == 23 && !Game.CanAcceptQuest && Bookmark() == (10,-1),
            "Closing help plays the original sound and preserves the pending task and story bookmark.");
        Key(KeyCode.Tab); yield return true;
        Capture("03-engineer-locked-at-level-eight");
        Tap(new(893, 703)); yield return true;
        Require(InManor && Game.AwaitingQuestAcceptance && !Game.CanAcceptQuest, "the manual quest window cannot bypass level nine");

        PanManorTo(bed, new(505,400));
        Tap(ToScreen(bed)); yield return true;
        Require(ChoosingSeed && FocusedFieldSeedId == FarmGame.SpinachId, "the first seed is the original spinach");
        Tap(new(802, 194)); yield return true;
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt);
        base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true;
        Tap(ToScreen(bed));
        for (int i = 0; i < 90 && !InCampaign; i++) yield return true;
        Require(InCampaign && Game.Experience == levelNineXp && Game.Level == 9 && Game.AwaitingQuestAcceptance && Bookmark() == (10, 0),
            "one actual spinach harvest crosses level nine and opens chapter ten ahead of the #23 offer");
        VerifyStoryPixels(Capture("04-chapter-ten-unlocked"), "StoryTheme_3", 0, 0, false, 140);
        for (int line = 0; line < 7; line++)
        {
            Tap(new(640, 180));
            if (Bookmark() == (10, line)) Tap(new(640, 180));
            Require(line < 6 ? InCampaign && Bookmark() == (10, line + 1) : !InCampaign && Bookmark() == (11, -1),
                $"chapter ten advances through line {line + 1}");
            yield return true;
        }
        for (int i = 0; i < 90 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuest is { Id: 23, TakeLevel: 9, Title: "建筑工程师出场！" } &&
            Game.CanAcceptQuest && Game.Experience == levelNineXp && Game.BonusCurrency == shells + FarmGame.LevelShellReward(9),
            "only after chapter ten does Puti open #23 without paying #22 a second time");
        MatchScreenArt(Capture("05-engineer-after-chapter-ten"), "QuestConfirm", 832, 677, 8);
        Console.WriteLine("#22 returned naturally at 79,200s. Closing leaves it manually reopenable; returning through title reopens it automatically. " +
            "Claimed 318 XP once and remained level 8 at 7449 XP. One spinach XP reached level 9, then chapter 10 played before #23.");
    }
}
