using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool CleanupDispatchSession { get; init; }

    private IEnumerable<bool> VerifyCleanupDispatch()
    {
        testTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(8));
        const int duration = 57_600, startingXp = 37_750, startingBeans = 300;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 43);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(fixture, startingXp + 600);
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 42);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(fixture, startingXp);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(fixture, startingBeans);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(fixture, 0);
        Storage.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));

        EnterWithPrimaryTouch();
        yield return true;
        if (InManor) { Key(KeyCode.Tab); yield return true; }
        Require(InMainQuestDialog && Game.AwaitingQuestAcceptance &&
            Game.ActiveQuest is { Id: 42, Quantity: duration, Experience: 400 } work &&
            work.Objects.SequenceEqual([1]) && Game.Level == 13 && Game.BonusCurrency == 0,
            $"the original 16-hour assignment opens with one worker required and no shells. " +
            $"Dialog {InMainQuestDialog}, manor {InManor}, story {InCampaign}, acceptance {Game.AwaitingQuestAcceptance}, " +
            $"quest {Game.ActiveQuestId}, level {Game.Level}, shells {Game.BonusCurrency}");
        int total = Game.AvailableResidentCount;
        Tap(new(892, 618));
        yield return true;
        var dispatch = Game.QuoteWorkRecall(testTime) ?? throw new InvalidOperationException("The real dispatch did not start.");
        Require(InManor && dispatch is { QuestId: 42, Shells: 2, RemainingSeconds: duration } &&
            Game.AvailableResidentCount == total - 1 && !Game.CanClaimQuest, "assign one resident for the original duration");

        void CheckHud(int[] frame)
        {
            var shell = art.Picture("HudShell");
            var anchor = IpadUi.UserinfoVipImage;
            MatchScreenArt(frame, "HudShell", IpadUi.Userinfo.X + anchor.X - shell.Width / 2,
                Height - IpadUi.Userinfo.Y + 148 - anchor.Y - shell.Height / 2, 8);
        }

        void OpenRosterWork()
        {
            Tap(new(96, 169));
            Tap(new(275, 263));
        }

        Key(KeyCode.Tab);
        Tap(new(890, 588)); yield return true;
        var questPrompt = Capture("01-main-quest-shortage");
        CheckHud(questPrompt);
        MatchScreenArt(questPrompt, "TravelCancel", 551, 438, 8);
        Tap(new(612, 464)); yield return true;
        Require(InManor && Game.QuoteWorkRecall(testTime) == dispatch && Game.BonusCurrency == 0 &&
            Game.Coins == startingBeans && Game.Experience == startingXp && !Game.CanClaimQuest,
            "cancelling the main-quest shortage returns to the manor without changing the assignment or wallet");

        OpenRosterWork();
        Tap(new(890, 588)); yield return true;
        var rosterPrompt = Capture("02-roster-shortage");
        CheckHud(rosterPrompt);
        MatchScreenArt(rosterPrompt, "TravelConfirm", 386, 438, 8);
        Tap(new(447, 464)); yield return true;
        Require(InShellStore && !Game.HasClaimedLevelGift(5), "recall without shells opens the shell store");
        Capture("03-recall-shell-store");
        Key(KeyCode.Escape);
        Key(KeyCode.Tab); Key((KeyCode)'A'); Tap(new(275, 458)); yield return true;
        MatchScreenArt(Capture("03-level-gift"), "LevelGiftTake", 209, 542, 8);
        Require(!Game.HasClaimedLevelGift(5) && Game.QuoteWorkRecall(testTime) == dispatch &&
            Game.BonusCurrency == 0 && Game.Coins == startingBeans && Game.AvailableResidentCount == total - 1,
            "the gift board can still be opened without claiming a gift or accelerating");

        int jade = Game.CouponCount(100014);
        Tap(new(263, 564)); Tap(new(263, 564)); yield return true;
        Require(Game.HasClaimedLevelGift(5) && Game.BonusCurrency == 2 && Game.Coins == startingBeans + 200 &&
            Game.Experience == startingXp + 200 && Game.CouponCount(100014) == jade + 10 &&
            Game.QuoteWorkRecall(testTime) == dispatch, "the manually claimed level-five gift pays once while work continues");
        Capture("04-level-gift-claimed");
        Key(KeyCode.Escape); Tap(new(986, 35));
        Require(InManor, "close the gift board and activity list to return to the manor");
        OpenRosterWork(); yield return true;
        MatchScreenArt(Capture("05-original-dispatch-resumed"), "FieldQuick", 824, 536, 8);
        Require(Game.QuoteWorkRecall(testTime) == dispatch && Game.AvailableResidentCount == total - 1 && !Game.CanClaimQuest,
            "the original assignment and worker remain active after taking the gift");
        Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(InManor, "leave the resident ledger without accelerating work");
        var deadline = DateTimeOffset.FromUnixTimeMilliseconds(dispatch.StartedAt).AddSeconds(duration);
        testTime = deadline.AddSeconds(-1);
        yield return true;
        Require(Game.WorkRemaining(testTime) == 1 && Game.IsWorking && !Game.CanClaimQuest,
            "one second before the original deadline the resident remains away");
        Key(KeyCode.Tab);
        Tap(new(890, 588)); yield return true;
        testTime = deadline;
        yield return true;
        Require(!Game.IsWorking && Game.ActiveQuestId == 42 && Game.AvailableResidentCount == total &&
            Game.CanClaimQuest && Game.BonusCurrency == 2 && Game.Coins == startingBeans + 200 &&
            Game.Experience == startingXp + 200, "natural return restores the worker without payment or an automatic quest reward");

        var expiredOffer = Capture("05b-worker-returned-during-confirmation");
        MatchScreenArt(expiredOffer, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(expiredOffer, "TravelCancel", 551, 438, 8);
        Tap(new(447, 464)); yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest && Game.BonusCurrency == 2 &&
            Game.Experience == startingXp + 200, "dismissing the expired price reveals the receipt without spending or claiming");
        MatchScreenArt(Capture("06-natural-return-receipt"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703));
        for (int frame = 0; frame < 30 && !InMainQuestDialog; frame++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuest is { Id: 43, Action: "req_own" } next &&
            next.Objects.SequenceEqual([5004]) && Game.IsQuestCompleted(42) && Game.AwaitingQuestAcceptance &&
            Game.Experience == startingXp + 600 && Game.BonusCurrency == 2 && Game.Coins == startingBeans + 200,
            "manual receipt pays 400 XP once and hands off to the original #43 house request");
        Capture("07-quest-43-handoff");

        Tile house = scene.InitialObjects.Single(item => item.Id == 5001).Site;
        Tap(new(893, 703)); yield return true;
        Require(!InManor && !InMainQuestDialog && !Game.AwaitingQuestAcceptance && !Game.CanClaimQuest &&
            Game.GetStructureId(house) == 5001, "accepting #43 opens the target shelf and leaves the original house in place");
        Key(KeyCode.Escape);
        Require(InManor, "return from the store without purchasing another house");
        Tap(ToScreen(house)); Tap(new(854, 717)); yield return true;
        Require(InHouseRemodel, "open the original house's remodel selector");
        for (int i = 0; i < 26 && FocusedRemodelId != 5004; i++) Key(KeyCode.Down);
        Require(FocusedRemodelId == 5004 && Game.GetHouseRemodelOffer(house, 5004) is { Price: 500, Lock: HouseRemodelLock.None },
            "focus the original pink roof house design, priced at 500 beans");
        Capture("08-pink-roof-remodel");
        Key(KeyCode.Return);
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 43 && Game.CanClaimQuest &&
            Game.GetStructureId(house) == 5004 && Game.HousedResidentCount == 3 &&
            Game.Coins == 0 && Game.BonusCurrency == 2 && Game.Experience == startingXp + 800,
            "the real remodel replaces the same home's design, preserves workers, pays 500 beans once, and earns the unclaimed #43 receipt");
        MatchScreenArt(Capture("09-quest-43-receipt"), "QuestConfirm", 832, 677, 8);

        (int Chapter, int Line) Bookmark()
        {
            var bytes = Storage.UserData.Read("manor/home-story.bin")!;
            return (BitConverter.ToInt32(bytes, 4), BitConverter.ToInt32(bytes, 8));
        }

        Tap(new(893, 703));
        for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
        Require(InCampaign && !InMainQuestDialog && Bookmark() == (17, 0) &&
            Game.IsQuestCompleted(43) && Game.Experience == startingXp + 1040,
            "collecting the #43 receipt pays 240 XP and opens chapter 17 before offering #44");
        var chapter = StoryJournal.Load(art.Data("StoryJournal")).Chapters.Single(c => c.Series == "farm" && c.Id == 17);
        Require(chapter.Steps.Length == 4, "chapter 17 has four original lines");
        for (int line = 0; line < chapter.Steps.Length; line++)
        {
            Require(InCampaign && !InMainQuestDialog && Bookmark() == (17, line), $"chapter 17 opens at original line {line + 1}");
            var step = chapter.Steps[line];
            var reading = System.Diagnostics.Stopwatch.StartNew();
            while (reading.Elapsed.TotalSeconds < step.Text.Length / 10d + 0.12) yield return true;
            var frame = Capture($"10-chapter-17-line-{line + 1}");
            // The original iPad text starts at (255, 618), with brown or purple ink according to the speaker.
            int ink = step.Cast[0] == step.Speaker ? 0x042779 : 0x663366;
            int inkPixels = 0;
            for (int y = 618; y < 684; y++)
                for (int x = 255; x < 805; x++)
                    if ((frame[y * Width + x] & 0xffffff) == ink) inkPixels++;
            Require(inkPixels > 40, $"line {line + 1} rendered its speaker's ink inside the original text box");
            Tap(new(640, 180));
            yield return true;
        }
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(Bookmark() == (18, -1) && InMainQuestDialog && !InCampaign && Game.AwaitingQuestAcceptance &&
            Game.ActiveQuest is { Id: 44, Action: "req_harvest", Quantity: 14 } harvest &&
            harvest.Objects.SequenceEqual([3008]) && Game.Coins == 0 && Game.BonusCurrency == 2 &&
            Game.Experience == startingXp + 1040, "only after chapter 17's four lines does #44 offer fourteen pumpkin harvests");
        Capture("11-quest-44-handoff");
        Console.WriteLine("#42–44 passed: both shortage overlays retained the HUD, one manual gift, one worker returned at 16 hours, 400 quest XP, then the original pink roof remodel, 240 quest XP, four lines of chapter 17 and the #44 offer.");
    }
}
