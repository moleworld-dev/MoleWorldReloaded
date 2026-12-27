namespace MoleWorld.Client.Regions;

internal sealed partial class IslandSave
{
    // Older saves applied all non-work quests immediately, with no explicit acceptance.
    public int? AcceptedBranQuest { get; set; }
    public int PendingBranReward { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    internal int BranQuestId => !State.HasCollected ? 1 : !State.CactusQuestDone ? 2 : State.NextQuest;
    internal int ReadyBranQuest => State.ReturnedDispatchQuest != 0 ? State.ReturnedDispatchQuest : State.PendingBranReward;
    internal bool BranAccepted => State.AcceptedBranQuest == BranQuestId;
    internal int BranRemaining => BranQuestId == 2 ? Math.Max(0, rules.CactusQuestCount - State.TaskProgress) :
        CurrentQuest is { Kind: "own" or "building" or "harvest" } q ? Math.Max(0, q.Count - State.TaskProgress) : 0;

    private void InitializeBranQuests()
    {
        if (State.AcceptedBranQuest == null)
        {
            bool working = State.DispatchReady > 0 || State.ReturnedDispatchQuest == BranQuestId;
            State.AcceptedBranQuest = FirstOwnerVisit || CurrentQuest is { Kind: "work" } && !working ? 0 : BranQuestId;
            if (BranQuestId == 2) State.TaskProgress = Math.Min(State.Cacti.Count, rules.CactusQuestCount);
            if (BranQuestId == 8) State.TaskProgress = Math.Max(State.TaskProgress, State.TaskMelons);
            if (BranQuestId == 2 && BranRemaining == 0) MarkBranReady(2);
        }
        if (State.PendingBranReward != BranQuestId) State.PendingBranReward = 0;
    }

    internal bool AcceptBranQuest(int id, long now)
    {
        if (visitorEstate != null || id != BranQuestId || BranAccepted || ReadyBranQuest != 0) return false;
        if (CurrentQuest is { Kind: "work" }) return StartBranWork(id, now);
        if (id > 2 && CurrentQuest == null) return false;
        State.AcceptedBranQuest = id;
        State.TaskProgress = 0;
        if (id == 8) State.TaskMelons = 0;
        if (id is 3 or 4 && State.Staff >= Map.Economy.House[^1].Workers) MarkBranReady(id);
        CheckOwnedQuests();
        return true;
    }

    private void CheckOwnedQuests()
    {
        if (!BranAccepted || ReadyBranQuest != 0) return;
        // NewSceneQuest.accept only backfills expansion flags and unique map objects.
        // Repeatable objects must be bought or completed while this quest is active.
        if (CurrentQuest is { Kind: "own" } q && q.Targets.Where(CanCountExisting).Sum(Owned) >= q.Count)
            MarkBranReady(q.Id);
        if (BranQuestId == 79 && State.Expansion >= 4 && State.ShipReady) MarkBranReady(79);

        bool CanCountExisting(int id) => id is >= 31001 and <= 31004 ||
            decorTypes.TryGetValue(id, out var decor) && (decor.Limit == 1 || decor.Kind is 16 or 20);
    }

    private void Credit(string kind, int id)
    {
        if (!BranAccepted || ReadyBranQuest != 0) return;
        if (BranQuestId == 2 && kind == "building" && id == 32020)
        {
            if (++State.TaskProgress >= rules.CactusQuestCount) MarkBranReady(2);
            return;
        }
        if (CurrentQuest is not { } q || q.Kind != kind || !q.Targets.Contains(id)) return;
        State.TaskProgress++;
        if (q.Id == 8) State.TaskMelons = State.TaskProgress;
        if (State.TaskProgress >= q.Count) MarkBranReady(q.Id);
    }

    // NewSceneQuest.finish leaves the quest at state 2. Only postFinish grants its reward
    // and makes the next chapter or quest available, even after an offline return.
    private void MarkBranReady(int id)
    {
        if (BranAccepted && BranQuestId == id && ReadyBranQuest == 0) State.PendingBranReward = id;
    }

    internal bool ClaimBranQuest(int id)
    {
        if (visitorEstate != null || id <= 0 || ReadyBranQuest != id || BranQuestId != id) return false;
        var quest = CurrentQuest;
        if (id > 2 && quest == null) return false;
        State.ReturnedDispatchQuest = State.PendingBranReward = State.TaskProgress = 0;
        State.AcceptedBranQuest = 0;
        if (id == 1)
        {
            State.HasCollected = true;
            ChangeBalance(experience: rules.FirstQuestXp);
            Status = FormatMessage($" 任务经验 +{rules.FirstQuestXp}。");
        }
        else
        {
            int shells = id == 2 ? rules.CactusQuestPotato : quest!.Potatoes;
            int xp = id == 2 ? rules.CactusQuestXp : quest!.Xp;
            int popularity = State.HouseUpgradeReady > clock() ? 0 : id == 2 ? rules.CactusQuestValue : quest!.Popularity;
            if (id == 2) State.CactusQuestDone = true;
            else State.NextQuest++;
            bool fragment = shells is >= 31005 and <= 31012;
            ChangeBalance(shells: fragment ? 0 : shells, experience: xp);
            State.Popularity = AddSaturated(State.Popularity, popularity);
            if (fragment) AddFragment(shells);
            Status = id == 2 ? FormatMessage($"完成布兰的任务，获得 {xp} 经验、{popularity} 人气、{shells} 超级贝壳。") :
                FormatMessage($"完成「{quest!.Title}」，经验 +{xp}。");
        }
        return true;
    }
}
