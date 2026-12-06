namespace MoleWorld.Simulation;

public readonly record struct WorkRecallQuote(int QuestId, long StartedAt, int Shells)
{
    public int RemainingSeconds { get; init; }
}

public sealed partial class FarmGame
{
    // The signed change in available residents when a main assignment starts or ends.
    public event Action<int>? MainQuestWorkersChanged;
    public int MainQuestWorkingResidents => IsWorking && ActiveQuest is { Action: "req_work", Objects.Count: 1 } job
        ? job.Objects[0] : 0;

    public WorkRecallQuote? QuoteWorkRecall(DateTimeOffset now)
    {
        if (workStarted is not long start || ActiveQuest is not { Action: "req_work", Objects.Count: 1 } job)
            return null;
        long elapsed = Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - start;
        long remaining = job.Quantity * 1000L - elapsed;
        if (remaining <= 0) return null;
        // Quest.shellsNeeded uses floor(remaining seconds / 43,200) + 1 per resident.
        int shells = (int)(remaining / 43_200_000 + 1) * job.Objects[0];
        return new WorkRecallQuote(job.Id, start, shells) { RemainingSeconds = (int)(remaining / 1000) };
    }

    public bool RecallWorkers(WorkRecallQuote quote, DateTimeOffset now)
    {
        // Someone can finish naturally while the confirmation is open.
        Observe(now);
        if (QuoteWorkRecall(now) is not {} current || current.QuestId != quote.QuestId ||
            current.StartedAt != quote.StartedAt || current.Shells > quote.Shells || BonusCurrency < current.Shells)
            return false;
        BonusCurrency -= current.Shells;
        FinishDispatchedWork();
        return true;
    }

    private void ReturnMainQuestWorkers()
    {
        if (workStarted is long start && ActiveQuest is { Action: "req_work" } job && lastTime - start >= job.Quantity * 1000L)
            FinishDispatchedWork();
    }

    private void FinishDispatchedWork()
    {
        int returning = MainQuestWorkingResidents;
        workStarted = null;
        QuestProgress = 1;
        Status = "派遣的居民已归来";
        Revision++;
        MainQuestWorkersChanged?.Invoke(returning);
    }
}
