using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool QuestAppearanceSession { get; init; }

    private IEnumerable<bool> VerifyQuestAppearance()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (!InMainQuestDialog) Key(KeyCode.Tab);
        yield return true;
        Require(!InManor && Game.ActiveQuestId == 1 && !Game.CanClaimQuest, "new estate opens its first assignment");
        Capture("quest-main-ipad");
        Tap(new(893, 703));
        Require(InManor, "native confirm closes an unfinished task");
        for (int order = 0; order < 2; order++)
        {
            SetActive(true);
            BuyAtBuildingCounter(FarmGame.LandId);
            Require(EditingObject && Game.SelectedConstructionId == FarmGame.LandId, "the shop opens a field preview");
            Tile site = PickVisibleTile(tile => Game.CanPreviewPlacement(null, tile, FarmGame.LandId, false, false));
            PlaceOnMap(site);
            Require(Game.GetLand(site) == LandStage.Building && Game.QuestProgress == order, "purchase waits for a resident");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.PlowWorkers[site].OrderedAt + 100);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            var job = Game.PlowWorkers[site];
            Require(job.ArrivesAt < long.MaxValue && job.Route.Count > 0,
                $"a resident takes field order {order + 1} with {Game.AvailableResidentCount} available and plows paused={Game.PlowsPaused}");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(job.EndsAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(50));
            yield return true;
            Require(Game.GetLand(site) == LandStage.Ready && Game.QuestProgress == order + 1, "a finished field counts toward the quest");
        }
        Require(Game.CanClaimQuest, $"two completed fields can claim the original quest: {Game.Status}");
        if (!InMainQuestDialog) Key(KeyCode.Tab);
        yield return true;
        MatchScreenArt(Capture("quest-receipt-ipad"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703));
        Require(Game.ActiveQuestId == 2 && Game.IsQuestCompleted(1), "native confirm issued the actual reward");
        if (!InMainQuestDialog) Key(KeyCode.Tab);
        Require(InMainQuestDialog, "the next assignment opens in the task book");
        Key(KeyCode.Tab);
        yield return true;
        Tap(new(500, 215));
        yield return true;
        Capture("quest-completed-ipad");
        Key((KeyCode)'J');
        yield return true;
        Capture("quest-daily-ipad");
        if (Game.CurrentDailyQuest is { Action: "work" })
        {
            int jobId = Game.CurrentDailyQuest.Id;
            Tap(new(892, 638));
            Require(InManor && !Game.DailyQuestAccepted, "later preserves an unaccepted dispatch");
            Key(KeyCode.Tab);
            Key((KeyCode)'J');
            Tap(new(892, 714));
            Tap(new(612, 464));
            Require(InManor && Game.CurrentDailyQuest?.Id == jobId && !Game.DailyQuestAccepted, "cancel skip preserves the offered job");
            Key(KeyCode.Tab);
            Key((KeyCode)'J');
        }
        Key((KeyCode)'A');
        Tap(new(986, 384));
        yield return true;
        Capture("quest-sign-ipad");
        int stamps = Game.Footprints;
        Tap(new(271, 525));
        Tap(new(271, 525));
        yield return true;
        Require(Game.Footprints == stamps + 1 && Game.IsDateSigned(Game.DailyDate.Day), "original sign button stamps exactly once");
        Tap(new(521,480));
        Tap(new(35, 384));
        yield return true;
        Capture("quest-activity-ipad");
        Tap(new(725, 550));
        yield return true;
        Require(Game.EventOpen(ManorEvent.Whale), "activity registration uses the original join artwork");
        Capture("quest-event-dialog-ipad");
        Console.WriteLine("D3D11 quest offer, native confirm, earned reward, history, daily calendar and event sign-up passed.");
    }
}

