namespace MoleWorld.Simulation;

public readonly record struct WorkRecallQuote(int QuestId, long StartedAt, int Shells)
{
    public int RemainingSeconds { get; init; }

    // Quest, TimeQuest and VipQuest use fractional seconds. Exactly twelve hours starts a second block.
    internal static int Price(int residents, long remainingMs) =>
        remainingMs > 0 ? (int)(remainingMs / 43_200_000 + 1) * residents : 0;
}

public sealed partial class FarmGame
{
    // The signed change in available residents when a main assignment starts or ends.
    public event Action<int>? MainQuestWorkersChanged;

    // ActorManager.changeAvailableMolerForTask is shared by Quest, DailyQuest, TimeQuest and VipQuest.
    public event Action<int>? QuestWorkersChanged;

    private void NotifyMainQuestWorkers(int delta)
    {
        MainQuestWorkersChanged?.Invoke(delta);
        QuestWorkersChanged?.Invoke(delta);
    }

    public int MainQuestWorkingResidents => IsWorking && ActiveQuest is { Action: "req_work", Objects.Count: 1 } job
        ? job.Objects[0] : 0;

    public WorkRecallQuote? QuoteWorkRecall(DateTimeOffset now)
    {
        if (workStarted is not long start || ActiveQuest is not { Action: "req_work", Objects.Count: 1 } job)
            return null;
        long elapsed = Math.Max(lastTime, now.ToUnixTimeMilliseconds()) - start;
        long remaining = job.Quantity * 1000L - elapsed;
        if (remaining <= 0) return null;
        int shells = WorkRecallQuote.Price(job.Objects[0], remaining);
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
        NotifyMainQuestWorkers(returning);
    }
}
