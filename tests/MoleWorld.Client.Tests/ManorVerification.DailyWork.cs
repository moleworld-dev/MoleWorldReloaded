using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using System.Text.Json;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    internal bool DailyWorkSession { get; init; }

    private IEnumerable<bool> VerifyDailyWork()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        void Open()
        {
            if (!InMainQuestDialog) Key(KeyCode.Tab);
            Key((KeyCode)'J');
        }
        Game.OpenDaily(CurrentTime);
        while (Game.CurrentDailyQuest is { Action: not "work" } other)
            Require(Game.SkipDailyQuest(other.Id, CurrentTime), "Find a dispatch on the first board.");
        var job = Game.CurrentDailyQuest!;
        Require(job is { Action: "work", Quantity: 300 }, "Five-minute dispatch available.");
        Game.ApplyIslandAccountChange(0, -Game.BonusCurrency, 0);
        int available = Game.AvailableResidentCount;
        Open(); yield return true;
        Capture("daily-work-offer");
        Tap(new(871, 558));
        Require(InManor && Game.DailyQuestAccepted && Game.AvailableResidentCount == available - 1,
            "Dispatch one resident.");
        Open(); yield return true;
        MatchScreenArt(Capture("daily-work-running"), "FieldQuick", 827, 511, 9);
        Tap(new(893, 563)); yield return true;
        Capture("daily-work-shortage");
        Tap(new(447, 464));
        Require(InShellStore && Game.DailyWorkRemaining == 300, "Shell shortage goes to the first pack.");
        Key(KeyCode.Escape);
        Require(InManor, "Return to the farm from the shell store.");
        Game.ApplyIslandAccountChange(0, 2, 0);
        Open(); Tap(new(893, 563)); yield return true;
        Capture("daily-work-confirm");
        Tap(new(612, 464));
        Require(InManor && Game.BonusCurrency == 2 && Game.DailyWorkingResidents == 1, "Cancel keeps the assignment.");
        int xp = Game.Experience;
        Open(); Tap(new(893, 563)); Tap(new(447, 464));
        Require(InManor && Game.BonusCurrency == 1 && Game.CanClaimDailyQuest &&
            Game.AvailableResidentCount == available && Game.Experience == xp, "Dispatch finishes without an early payout.");
        Open(); yield return true;
        Capture("daily-work-reward");
        Tap(new(893, 703));
        Require(InManor && Game.Experience == xp + job.Experience && !Game.CanClaimDailyQuest, "Claim the dispatch once.");
    }

    private IEnumerable<bool> VerifyIslandDailyWork(Action travel)
    {
        using var content = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        shopTestTime = new(2026, 11, 26, 1, 0, 0, TimeSpan.Zero);
        long Now() => shopTestTime.ToUnixTimeSeconds();
        Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(30) - Game.Experience), "Reach level 30.");
        var seed = new GoldenIslandGame(map, null, Game.Experience, Now);
        foreach (var medal in seed.Achievements) seed.State.MedalDates[medal.Id] = Now();
        seed.State.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
        seed.State.Staff = 1;
        seed.State.Potatoes = 0;
        seed.OpenDaily(Now());
        seed.State.DailyQueue = [15, 6, 12];
        InstallIslandFixture(seed.State);
        travel();
        if (InIslandStory) FinishIslandStory(1);
        yield return true;
        var island = ActiveIslandView!;
        void Open() => Key((KeyCode)'J');
        Open(); yield return true;
        Tap(new(871, 558));
        var running = ReadAccountIsland();
        Require(!island.InIslandDaily && running.DailyWorkReady == Now()+43_200 &&
            ReadIslandModel(map, Now).DailyWork(Now())?.Shells == 2, "A full twelve-hour shift starts at two shells.");
        Open(); yield return true;
        MatchScreenArt(Capture("daily-island-work-running"), "FieldQuick", 827, 511, 9);
        Tap(new(893, 563)); Tap(new(447, 464));
        Require(island.SelectedIslandShell?.Id == 1 && !island.InIslandDaily, "An island shortage opens the first shell pack.");
        Key(KeyCode.Escape); Key(KeyCode.Escape);
        Game.ApplyIslandAccountChange(0, 2, 0);
        Open(); Tap(new(893, 563)); yield return true;
        Capture("daily-island-work-confirm");
        shopTestTime = shopTestTime.AddSeconds(1);
        Tap(new(447, 464));
        var paid = ReadAccountIsland();
        Require(paid.DailyProgress == 1 && paid.DailyClaims == 0 && paid.Potatoes == 1 &&
            ReadIslandModel(map, Now).AvailableStaff == 1 && paid.Experience == running.Experience,
            "Confirming a second later uses the lower quote and frees the worker without collecting.");
        Open(); yield return true;
        Capture("daily-island-work-returned");
        Tap(new(893, 703));
        Require(ReadAccountIsland().DailyClaims == 1 && !island.InIslandDaily, "Claim and close once.");
        Open(); Tap(new(893, 643)); Open(); Tap(new(893, 643));
        Require(island.SelectedStoreId == 32016, "Reopen the accepted petals task to find its exact product.");
        Key(KeyCode.Escape); Key(KeyCode.Escape); Key(KeyCode.Escape);
        Open(); Tap(new(893, 713)); Tap(new(612, 464));
        Require(ReadAccountIsland().DailyCursor == 1 && !island.InIslandDaily, "Cancel skip and retain progress.");
        Open(); Tap(new(893, 713)); Tap(new(447, 464));
        Require(ReadAccountIsland().DailyCursor == 2 && ReadAccountIsland().DailyClaims == 1, "Skip without a reward.");
        shopTestTime = new(2026, 11, 26, 14, 0, 0, TimeSpan.Zero);
        Open(); Tap(new(871, 558)); yield return true;
        Capture("daily-island-work-too-late");
        Require(!ReadAccountIsland().DailyAccepted && ReadIslandModel(map, Now).AvailableStaff == 1,
            "Reject dispatch exactly two hours before day change.");
        Tap(new(520, 464));
    }
}
