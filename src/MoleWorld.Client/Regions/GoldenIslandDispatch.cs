namespace MoleWorld.Client.Regions;

internal sealed partial class IslandSave
{
    // Null marks a pre-quest-binding save. A legacy assignment unrelated to the active quest can still return.
    public int? DispatchQuest { get; set; }
    public int ReturnedDispatchQuest { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    internal int BranQuestId => !State.HasCollected ? 1 : !State.CactusQuestDone ? 2 : State.NextQuest;

    private void RefreshDispatchedWorkers(long now)
    {
        if (State.ReturnedDispatchQuest != 0 && State.ReturnedDispatchQuest != CurrentQuest?.Id)
            State.ReturnedDispatchQuest = 0;
        if (State.DispatchReady <= 0) return;
        var quest = CurrentQuest;
        State.DispatchQuest ??= quest is { Kind: "work" } && Math.Max(1, State.DispatchStaff) >= quest.Targets[0] &&
            (State.DispatchSeconds == 0 ? 21600 : State.DispatchSeconds) == quest.Count ? quest.Id : 0;
        if (now < State.DispatchReady) return;
        if (State.DispatchQuest > 0 && quest?.Id == State.DispatchQuest)
            State.ReturnedDispatchQuest = quest.Id;
        State.DispatchReady = 0;
        State.DispatchStaff = 0;
        State.DispatchSeconds = 0;
        State.DispatchQuest = null;
    }

    internal bool StartBranWork(int id, long now)
    {
        AdvanceTimers(now);
        if (CurrentQuest is not { Kind: "work" } job || job.Id != id || State.DispatchReady != 0 ||
            State.ReturnedDispatchQuest != 0 || AvailableStaff < job.Targets[0]) return false;
        State.DispatchStaff = job.Targets[0];
        State.DispatchSeconds = job.Count;
        State.DispatchQuest = job.Id;
        State.DispatchReady = now + job.Count;
        return true;
    }

    internal int BranWorkShells(long now)
    {
        if (CurrentQuest is not { Kind: "work" } job || State.DispatchQuest != job.Id || State.DispatchReady <= now) return 0;
        long remaining = Math.Min(job.Count, State.DispatchReady - now);
        return (int)(remaining / 43200 + 1) * job.Targets[0];
    }

    internal bool HurryBranWork(int id, long deadline, long now)
    {
        AdvanceTimers(now);
        if (State.DispatchQuest != id || State.DispatchReady != deadline) return false;
        int price = BranWorkShells(now);
        if (price <= 0 || State.Potatoes < price) return false;
        ChangeBalance(shells: -price);
        State.DispatchReady = now;
        RefreshDispatchedWorkers(now);
        return true;
    }

    internal bool ClaimBranWork(int id)
    {
        if (id <= 0 || State.ReturnedDispatchQuest != id || CurrentQuest?.Id != id) return false;
        State.ReturnedDispatchQuest = 0;
        AwardQuest(id);
        return true;
    }

    internal void Dispatch(long now)
    {
        AdvanceTimers(now);
        if (CurrentQuest is { Kind: "work" } job && !ClaimBranWork(job.Id)) StartBranWork(job.Id, now);
    }
}
