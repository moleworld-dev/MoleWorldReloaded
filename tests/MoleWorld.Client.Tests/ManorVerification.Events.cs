using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? EventSession { get; init; }
    private IEnumerable<bool> VerifyEvents(bool resumed)
    {
        const ManorEvent whale = ManorEvent.Whale;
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
        Require(Game.CaribbeanReached == 1, "the activity board opens the first Caribbean port");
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
}
