namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandGame
{
    internal int CafeWorkers => State.CafeJobs.Where(j => j.Due > 0 && j.RemainingGifts == null).Sum(j => Cafe(j.Id).Target);

    private void InitializeCafe()
    {
        State.CafeCompleted = (State.CafeCompleted ?? []).Where(id => Voyages.Cafe.Any(c => c.Id == id)).Distinct().ToList();
        State.CafeJobs = (State.CafeJobs ?? []).Where(j => j != null && Voyages.Cafe.Any(c => c.Id == j.Id) &&
            !State.CafeCompleted.Contains(j.Id)).DistinctBy(j => j.Id).ToList();
        foreach (var job in State.CafeJobs)
        {
            var c = Cafe(job.Id);
            if (State.CafeVersion == 0 && c.Kind == "own")
                job.Progress = Math.Max(job.Progress, Owned(c.Target));
            job.Progress = Math.Clamp(job.Progress, 0, c.Count);
        }
        State.CafeVersion = 1;
    }

    // The retail unrewarded list (0x2212F0) was ordered XP, gold, popularity, object.
    // No cafeQuestHV.dat row awards popularity or shells.
    private static int[] CafeGiftIds(CafeContract c)
    {
        List<int> ids = [];
        if (c.Xp > 0) ids.Add(702);
        if (c.Gold > 0) ids.Add(701);
        if (c.Fragment != 0) ids.Add(c.Fragment);
        return ids.ToArray();
    }

    internal int CafeRewardCount(int id, int rewardId)
    {
        var c = Voyages.Cafe.FirstOrDefault(c => c.Id == id);
        if (c == null) return 0;
        return rewardId switch { 702 => c.Xp, 701 => c.Gold, > 0 when rewardId == c.Fragment => 1, _ => 0 };
    }

    internal int CafePhase(int id)
    {
        if (State.CafeCompleted.Contains(id) || !Voyages.Cafe.Any(c => c.Id == id)) return 0;
        var job = State.CafeJobs.FirstOrDefault(j => j.Id == id);
        if (job == null) return State.Expansion >= 3 ? 1 : 0;
        return job.RemainingGifts == null ? 2 : 3;
    }

    internal IReadOnlyList<int> CafeRemainingGifts(int id) =>
        State.CafeJobs.FirstOrDefault(j => j.Id == id)?.RemainingGifts ?? Array.Empty<int>();

    internal bool AcceptCafe(int id, long now)
    {
        AdvanceTimers(now);
        if (State.Expansion < 3) { Status = "第三次扩地后，可以在咖啡馆接受新委托。"; return false; }
        if (CafePhase(id) != 1) return false;
        if (State.CafeJobs.Count >= 3) { Status = "已有三份咖啡馆委托，请先领完一份。"; return false; }
        var c = Cafe(id);
        if (c.Kind == "work" && AvailableStaff < c.Target) { Status = "参与委托的空闲岛民不足。"; return false; }
        // All seven req_own targets are repeatable. The original checks pre-owned items only for limit_count=1.
        State.CafeJobs.Add(new() { Id = id, Due = c.Kind == "work" ? now + c.Count : 0 });
        Status = "已接受咖啡馆委托。";
        return true;
    }

    private void RefreshCafe(long now)
    {
        foreach (var job in State.CafeJobs)
        {
            if (job.RemainingGifts != null) continue;
            var c = Cafe(job.Id);
            if (c.Kind == "work" ? job.Due > 0 && now >= job.Due : job.Progress >= c.Count)
                job.RemainingGifts = CafeGiftIds(c);
        }
    }

    private void CreditCafe(string kind, int objectId)
    {
        foreach (var job in State.CafeJobs)
        {
            if (job.RemainingGifts != null) continue;
            var c = Cafe(job.Id);
            if (c.Kind != kind || c.Target != objectId) continue;
            job.Progress++;
            if (job.Progress >= c.Count) job.RemainingGifts = CafeGiftIds(c);
        }
    }

    internal bool ClaimCafeGift(int id, int rewardId, long now)
    {
        RefreshCafe(now);
        var job = State.CafeJobs.FirstOrDefault(j => j.Id == id);
        if (job?.RemainingGifts is not {} remaining || !remaining.Contains(rewardId)) return false;
        int amount = CafeRewardCount(id, rewardId);
        if (amount <= 0) return false;
        switch (rewardId)
        {
            case 701: ChangeBalance(coins: amount); break;
            case 702: ChangeBalance(experience: amount); break;
            case 31010 or 31012: AddFragment(rewardId); break;
            default: return false;
        }
        job.RemainingGifts = remaining.Where(gift => gift != rewardId).ToArray();
        if (job.RemainingGifts.Length == 0)
        {
            State.CafeJobs.Remove(job);
            State.CafeCompleted.Add(id);
        }
        Status = rewardId switch { 701 => FormatMessage($"领取了 {amount} 摩尔豆。"), 702 => FormatMessage($"领取了 {amount} 经验。"), _ => "火山地图碎片已入册。" };
        return true;
    }
}
