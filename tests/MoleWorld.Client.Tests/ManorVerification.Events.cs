using WindEngine.Input;
using MoleWorld.Simulation;
using MoleWorld.Client;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? EventSession { get; init; }
    private IEnumerable<bool> VerifyEvents(bool resumed)
    {
        const ManorEvent whale = ManorEvent.Whale;
        if (EventSession == "events-recall")
        {
            foreach (var frame in VerifyEventRecall()) yield return frame;
            yield break;
        }
        Key(KeyCode.Tab);
        yield return true;
        Key((KeyCode)'A');
        yield return true;
        if (!resumed)
        {
            Capture("seasonal-whale");
            Tap(new(725, 550));
            yield return true;
            Require(Game.EventOpen(whale) && !Game.EventAccepted(whale), "original event is enrolled");
            Tap(new(892, 618));
            yield return true;
            Require(Game.EventAccepted(whale) && Game.AvailableResidentCount == 1 && Game.EventWorkRemaining(whale) == 600,
                "two residents left for ten minutes");
            Capture("seasonal-dispatch");
            Key(KeyCode.Escape);
            yield return true;
            yield break;
        }
        Require(!Game.EventOpen(whale) && Game.EventAccepted(whale) && Game.AvailableResidentCount == 3 &&
            Game.EventProgress(whale) == 1, "November dispatch survived a December restart");
        int before = Game.Experience;
        Key(KeyCode.Return);
        yield return true;
        Require(Game.EventOpen(whale) && Game.Experience == before, "re-enrollment does not issue the reward");
        Key(KeyCode.Return);
        yield return true;
        Require(Game.CurrentEventQuest(whale)?.Id == 2 && Game.Experience == before + 600, "claim the original reward through the UI");
        Capture("seasonal-claim");
        Key((KeyCode)'A');
        Tap(new(279, 264));
        yield return true;
        Require(!Game.EventAccepted(ManorEvent.Club), "club progress is independent");
        Capture("club-commissions");
        Tap(new(279, 329));
        yield return true;
        Require(Game.CaribbeanStarted && Game.CaribbeanReached == 0, "the activity board opens the Caribbean voyage");
        Tap(new(889, 101));
        yield return true;
        Require(!InManor, "closing the chart returns to the activity board");
        Tap(new(987, 33));
        yield return true;
        if (InWiltWarning)
        {
            Key(KeyCode.Escape);
            yield return true;
        }
        Require(InManor, "closing the board returns to the manor");
        Console.WriteLine("D3D11 seasonal quest registration, dispatch, monthly renewal and reward survived a process restart.");
    }

    private IEnumerable<bool> VerifyEventRecall()
    {
        const ManorEvent whale = ManorEvent.Whale;
        void OpenWhale()
        {
            Key(KeyCode.Tab); Key((KeyCode)'A'); Tap(new(725, 550));
        }
        // Draw the village first so the crowd has been populated before dispatch.
        yield return true;
        Game.ApplyIslandAccountChange(0, -Game.BonusCurrency, 0);
        OpenWhale();
        var original = IdleResidentActors.OrderBy(r => r.Id).ToArray();
        Tap(new(892, 618));
        yield return true;
        Require(Game.EventWorkRemaining(whale) == 600 && Game.AvailableResidentCount == 1, "the two residents leave");
        Require(original.Length == 3 && IdleResidentActors is [var remaining] && remaining.Id == original[2].Id,
            "Dispatch removes the first two created residents.");
        MatchScreenArt(Capture("whale-recall"), "FieldQuick", 824, 536, 9);
        Tap(new(890, 588));
        yield return true;
        MatchScreenArt(Capture("whale-shortage"), "TravelConfirm", 386, 438, 9);
        Tap(new(447, 464));
        Require(InShellStore && Game.EventWorkRemaining(whale) == 600, "empty wallet opens shell shop without recall");
        Key(KeyCode.Escape);
        Require(InManor, "back to the village");
        Game.ApplyIslandAccountChange(0, 2, 0);
        OpenWhale();
        Key((KeyCode)'D');
        yield return true;
        MatchScreenArt(Capture("whale-confirm"), "TravelCancel", 551, 438, 9);
        Tap(new(612, 464));
        Require(InManor && Game.EventWorkRemaining(whale) == 600 && Game.BonusCurrency == 2, "decline closes the job");

        var board = ManorHud.UserBoardBounds;
        Tap(new(board.X + 252, board.Y + 114));
        for (int step = 0; step < 4; ++step) Tap(new(978, 384));
        Require(ActivityLeaf == "Bulletin", "shared event assignment in the activity center");
        Tap(new(725, 550)); Tap(new(890, 588));
        yield return true;
        Capture("whale-activity-recall");
        int xp = Game.Experience;
        Tap(new(447, 464));
        Require(InActivityCenter && Game.BonusCurrency == 0 && Game.AvailableResidentCount == 3 &&
            Game.EventProgress(whale) == 1 && Game.Experience == xp, "recalled residents return before collecting XP");
        Require(IdleResidentActors.Count(r => r.Id > original[2].Id && r.BornAt is not null) == 2,
            "Both returning workers come from the residence spawn points.");
        var pending = Storage.UserData.Read("manor/home.bin")!;
        Require(FarmGame.TryLoad(Game.Map, pending, CurrentTime, out var saved) && saved.EventProgress(whale) == 1 &&
            saved.BonusCurrency == 0 && saved.Experience == xp, "cost and pending receipt saved together");
        yield return true;
        MatchScreenArt(Capture("whale-ready"), "QuestConfirm", 832, 677, 9);
        Tap(new(893, 703));
        Require(Game.CurrentEventQuest(whale)?.Id == 2 && Game.Experience == xp + 600, "collect once from the completed page");
        Tap(new(893, 703));
        Require(Game.Experience == xp + 600 && !Game.EventAccepted(whale), "double tap cannot claim twice");
    }
}
