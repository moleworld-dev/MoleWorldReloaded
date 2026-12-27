using MoleWorld.Simulation;

namespace MoleWorld.Client.Regions;

internal sealed record IslandDailyQuest(int Id, string Kind, int[] Targets, int Count, int Level, int Xp, int Gold,
    string Title, string Offer, string Tip, string Complete)
{
    internal int Goal => Kind == "work" ? 1 : Count;
}

internal sealed partial class IslandSave
{
    public int DailyDay { get; set; }
    public int[] DailyQueue { get; set; } = [];
    public int DailyCursor { get; set; }
    public int DailyClaims { get; set; }
    public int DailyProgress { get; set; }
    public bool DailyAccepted { get; set; }
    public long DailyWorkReady { get; set; }
}

internal sealed partial class GoldenIslandGame
{
    private IslandDailyQuest[] DailyCatalogue => Map.Economy.Daily ?? [];
    internal IslandDailyQuest? CurrentDaily => (uint)State.DailyCursor < (uint)State.DailyQueue.Length
        ? DailyCatalogue.FirstOrDefault(j => j.Id == State.DailyQueue[State.DailyCursor]) : null;
    internal int DailyStaff => State.DailyAccepted && State.DailyWorkReady > 0 && State.DailyProgress == 0 &&
        CurrentDaily is { Kind: "work" } job ? job.Targets[0] : 0;

    // Number of civil days since 0001-01-01 in the UTC+8 event calendar.
    private static int LocalDay(long seconds) => (int)((Math.Clamp(seconds, -62_135_596_800L, 253_402_271_999L)
        + 62_135_596_800L + 28_800L) / 86_400L);

    private void ValidateDaily()
    {
        var s = State;
        s.DailyQueue ??= [];
        if (s.DailyQueue.Length > 3 || s.DailyQueue.Distinct().Count() != s.DailyQueue.Length ||
            s.DailyQueue.Any(id => !DailyCatalogue.Any(j => j.Id == id)) || s.DailyCursor < 0 || s.DailyCursor > s.DailyQueue.Length)
        {
            s.DailyQueue = [];
            s.DailyCursor = 0;
        }
        s.DailyClaims &= (1 << s.DailyCursor) - 1;
        if (!s.DailyAccepted || CurrentDaily == null) ResetDailyOffer();
        else
        {
            s.DailyProgress = Math.Clamp(s.DailyProgress, 0, CurrentDaily.Goal);
            if (CurrentDaily.Kind != "work") s.DailyWorkReady = 0;
            else if (s.DailyWorkReady <= 0) ResetDailyOffer();
        }
    }

    private void ResetDailyOffer()
    {
        State.DailyAccepted = false;
        State.DailyProgress = 0;
        State.DailyWorkReady = 0;
    }

    internal void OpenDaily(long now)
    {
        int day = LocalDay(now);
        RefreshDaily(now);
        if (State.DailyDay >= day) return;
        State.DailyDay = day;
        State.DailyClaims = State.DailyCursor = 0;
        var jobs = DailyCatalogue.Where(j => Level >= j.Level && j.Kind switch
        {
            "harvest" => Map.Economy.Products.Any(p => j.Targets.Contains(p.Id) &&
                State.Shops.Any(s => s.Id == p.Shop && s.ConstructionReady == 0 && s.Level >= p.Level)),
            "own" or "building" => j.Targets.Any(id => decorTypes.TryGetValue(id, out var d) && d.Store && d.Level <= Level),
            "work" => j.Targets[0] <= House.Workers,
            _ => false
        });
        // Retail receives the ordered list from the server. Keep one of each available activity for this local date.
        State.DailyQueue = jobs.GroupBy(j => j.Kind is "own" or "building" ? "decor" : j.Kind).Select(group =>
        {
            var choices = group.OrderBy(j => j.Id).ToArray();
            return choices[day % choices.Length].Id;
        }).ToArray();
    }

    private void RefreshDaily(long now)
    {
        if (State.DailyDay == 0) return;
        if (LocalDay(now) > State.DailyDay)
        {
            State.DailyCursor = State.DailyQueue.Length;
            ResetDailyOffer();
            return;
        }
        if (State.DailyAccepted && State.DailyWorkReady > 0 && now >= State.DailyWorkReady)
            State.DailyProgress = 1;
    }

    private IslandDailyQuest? OfferOn(int day, int id, long now)
    {
        OpenDaily(now);
        return LocalDay(now) == day && State.DailyDay == day && CurrentDaily is {} j && j.Id == id ? j : null;
    }

    internal bool AcceptDaily(int day, int id, long now)
    {
        AdvanceTimers(now);
        if (OfferOn(day, id, now) is not {} j || State.DailyAccepted) return false;
        if (j.Kind == "work" && j.Count >= DailyWorkQuote.SecondsLeft(now)) return false;
        if (j.Kind == "work" && AvailableStaff < j.Targets[0])
        {
            Status = FormatMessage($"需要 {j.Targets[0]} 位空闲岛民。");
            return false;
        }
        State.DailyAccepted = true;
        if (j.Kind == "work") State.DailyWorkReady = now + j.Count;
        // DailyQuest.accept counts unfinished objects for req_building. Only limited targets
        // receive credit for a pre-existing finished instance. The warehouse is not on the map.
        else if (j.Kind is "building" or "own")
            State.DailyProgress = Math.Min(j.Goal, State.Decor.Count(d => j.Targets.Contains(d.Id) &&
                (d.ConstructionReady > 0 ? j.Kind == "building" : Decor(d.Id).Limit == 1)));
        return true;
    }

    internal DailyWorkQuote? DailyWork(long now)
    {
        if (visitorEstate != null || State.DailyDay != LocalDay(now) || DailyStaff == 0 ||
            CurrentDaily is not { Kind: "work" } job || State.DailyWorkReady <= now) return null;
        int remaining = (int)Math.Min(job.Count, State.DailyWorkReady - now);
        return new(State.DailyDay, job.Id, State.DailyWorkReady * 1000L, DailyWorkQuote.Price(job.Targets[0], remaining));
    }

    internal bool SpeedDailyWork(DailyWorkQuote quote, long now)
    {
        AdvanceTimers(now);
        if (DailyWork(now) is not { } current || !quote.Covers(current) || State.Potatoes < current.Shells) return false;
        ChangeBalance(shells: -current.Shells);
        State.DailyWorkReady = now;
        State.DailyProgress = 1;
        return true;
    }

    internal bool SkipDaily(int day, int id, long now)
    {
        if (OfferOn(day, id, now) == null) return false;
        State.DailyCursor++;
        ResetDailyOffer();
        return true;
    }

    internal bool ClaimDaily(int day, int id, long now)
    {
        if (OfferOn(day, id, now) is not {} job || !State.DailyAccepted || State.DailyProgress < job.Goal) return false;
        ChangeBalance(coins: job.Gold, experience: job.Xp);
        State.DailyClaims |= 1 << State.DailyCursor;
        State.DailyCursor++;
        ResetDailyOffer();
        Status = FormatMessage($"完成「{job.Title}」，经验 +{job.Xp}，摩尔豆 +{job.Gold}。");
        return true;
    }

    private void RecordDaily(string action, int id, long now)
    {
        RefreshDaily(now);
        if (LocalDay(now) != State.DailyDay || !State.DailyAccepted || CurrentDaily is not {} j || !j.Targets.Contains(id)) return;
        if (j.Kind == action)
            State.DailyProgress = Math.Min(j.Goal, State.DailyProgress + 1);
    }
}
