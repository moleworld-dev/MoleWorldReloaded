namespace MoleWorld.Simulation;

public readonly record struct CandyDrop(int Id, long DroppedAt, long EatsAt, bool Eaten)
{
    public int Key { get; init; }
    public IReadOnlyList<Tile> Route { get; init; } = Array.Empty<Tile>();
    public long StartsEatingAt { get; init; }
    public bool Flipped { get; init; }
    public long CalledAt => Math.Max(DroppedAt, StartsEatingAt - FarmGame.CandyWalkMilliseconds(Route.Count));
    public long EffectEndsAt => EatsAt + FarmGame.CandyEffectMilliseconds(Id);
}

public readonly record struct WaitingCandy(int Key, int Id, long DroppedAt, bool Flipped = false);

public readonly record struct CandyForm(int Key, int Id, Tile Site, Tile Position, long StartedAt, long EndsAt)
{
    public bool Flipped { get; init; }
    public bool Mobile => Id is 1301 or 1303;
    public long ReleasedAt => Mobile ? EndsAt : EndsAt + FarmGame.CandySmokeMilliseconds;
}

public sealed partial class FarmGame
{
    public const int CandyEatingMilliseconds = 4292; // One 103-tick action 8 at 24 Hz.
    public const int CandySmokeMilliseconds = 334;   // Eight ticks of yanwu.
    public const int CandyCallMilliseconds = 100;
    // An iPad shared-edge step travels sqrt(30²+15²) pixels. Summing before rounding avoids per-step drift.
    public static readonly double CandyWalkStepMilliseconds = Math.Sqrt(1125) * 1000 / 89.4;
    private int lastCandyKey;
    private long nextCandyTransition = long.MaxValue;
    public long CandyPositionRevision { get; private set; }
    private readonly List<KeyValuePair<Tile, CandyDrop>> candyEffects = [];
    private readonly List<CandyForm> candyForms = [];
    private readonly HashSet<Tile> candyObstacles = [];
    private readonly Dictionary<Tile,WaitingCandy> waitingCandies = [];
    public IReadOnlyDictionary<Tile,WaitingCandy> WaitingCandies => waitingCandies;
    public IEnumerable<KeyValuePair<Tile, CandyDrop>> CandyJourneys => candyDrops.Concat(candyEffects);
    public IReadOnlyList<CandyForm> CandyForms => candyForms;
    public event Action<Tile, int, int>? CandyEaten;

    public static int CandyExpressionAction(int id) => id switch { 1202 => 19, 1204 => 18, 1205 => 16, 1206 => 17, _ => -1 };
    internal static long CandyEffectMilliseconds(int id)
    {
        int ticks = CandyExpressionAction(id) switch { 16 => 45, 17 or 19 => 30, 18 => 16, _ => 0 };
        return ticks == 0 ? CandySmokeMilliseconds : (ticks * Item(id).Field("game_cd") * 1000L + 23) / 24;
    }

    private bool CandyBlocks(Tile tile) => candyObstacles.Contains(tile);

    private void RefreshCandyObstacles()
    {
        candyObstacles.Clear();
        foreach (var site in waitingCandies.Keys) candyObstacles.Add(site);
        foreach (var site in candyDrops.Keys) candyObstacles.Add(site);
        foreach (var (site, effect) in candyEffects)
            if (effect.Id is 1203 or 1208) candyObstacles.Add(site);
        foreach (var form in candyForms)
            if (!form.Mobile && lastTime < form.EndsAt) candyObstacles.Add(form.Site);
    }

    public IReadOnlyList<Tile>? PathToCandy(Tile from, Tile site)
    {
        if (!Map.Contains(from) || !Map.Contains(site) || !waitingCandies.ContainsKey(site) && IsWalkBlocked(site)) return null;
        var search = new WalkSearch(Map, from, t => t == site || IsWalkBlocked(t));
        return search.TryApproach([site], out Tile end, out _) ? Array.AsReadOnly<Tile>([from, ..search.PathTo(end)]) : null;
    }

    // All callers headed for the same candy share this reverse search, including residents on different banks.
    public IReadOnlySet<Tile> CandyReachableFloors(Tile site)
    {
        var reachable = new HashSet<Tile>();
        if (!Map.Contains(site) || !waitingCandies.ContainsKey(site) && IsWalkBlocked(site)) return reachable;
        var queue = new Queue<Tile>();
        queue.Enqueue(site);
        while (queue.TryDequeue(out var current))
            foreach (var direction in FarmMap.Directions)
            {
                var next = FarmMap.Neighbor(current, direction.X, direction.Y);
                if (next != site && !IsWalkBlocked(next) && reachable.Add(next)) queue.Enqueue(next);
            }
        if (reachable.Count > 0) reachable.Add(site);
        return reachable;
    }

    public bool DropCandy(int id, Tile site, DateTimeOffset now) => DropCandy(id, site, now, ResidentSpawnFallback(Map.Spawn));
    public bool DropCandy(int id, Tile site, DateTimeOffset now, Tile from, bool flipped = false)
    {
        Observe(now);
        if (!CanPlaceCandy(id, site) || AvailableResidentCount == 0 ||
            PathToCandy(from, site) is not {} path) return false;
        var waiting = new WaitingCandy(lastCandyKey + 1, id, lastTime, flipped);
        if (!StartCandyJourney(site, waiting, path)) return false;
        CommitCandyPlacement(site, waiting);
        Status = FormatMessage($"放下了{Item(id).Name}，居民正在赶来");
        return true;
    }

    // The original editor consumes a shelf candy before Object.callEattingWorker: runs.
    // An unavailable or unreachable worker leaves a physical candy for the next idle resident.
    public bool PlaceWaitingCandy(int id, Tile site, DateTimeOffset now, bool flipped = false)
    {
        Observe(now);
        if (!CanPlaceCandy(id, site)) return false;
        var waiting = new WaitingCandy(lastCandyKey + 1, id, lastTime, flipped);
        waitingCandies.Add(site, waiting);
        CommitCandyPlacement(site, waiting);
        Status = FormatMessage($"已放下{Item(id).Name}");
        return true;
    }

    public bool AssignWaitingCandy(Tile site, Tile from, DateTimeOffset now)
    {
        Observe(now);
        if (AvailableResidentCount == 0 || !waitingCandies.TryGetValue(site, out var waiting) ||
            PathToCandy(from, site) is not {} path || !StartCandyJourney(site, waiting, path)) return false;
        waitingCandies.Remove(site);
        Revision++;
        Status = FormatMessage($"居民正赶来吃{Item(waiting.Id).Name}");
        return true;
    }

    internal static long CandyWalkMilliseconds(int nodes) => (long)Math.Ceiling(Math.Max(0, nodes-1) * CandyWalkStepMilliseconds);

    public bool CanPlaceCandy(int id, Tile site) => CandyCount(id) > 0 && lastCandyKey < int.MaxValue &&
        Map.Contains(site) && !IsWalkBlocked(site);

    private bool StartCandyJourney(Tile site, WaitingCandy waiting, IReadOnlyList<Tile> path)
    {
        long start = lastTime + CandyCallMilliseconds + CandyWalkMilliseconds(path.Count);
        long finish = start + CandyEatingMilliseconds;
        if (!ValidTime(finish + CandyEffectMilliseconds(waiting.Id) + 21600000 + CandySmokeMilliseconds)) return false;
        candyDrops.Add(site, new(waiting.Id, waiting.DroppedAt, finish, false) {
            Key = waiting.Key, Route = path, StartsEatingAt = start, Flipped = waiting.Flipped });
        nextCandyTransition = Math.Min(nextCandyTransition, finish);
        return true;
    }

    private void CommitCandyPlacement(Tile site, WaitingCandy candy)
    {
        lastCandyKey = candy.Key;
        candyObstacles.Add(site);
        int id = candy.Id;
        if (candies[id] == 1) candies.Remove(id); else candies[id]--;
        RecordQuestAction("req_building", id);
        RecordQuestAction("req_own", id);
        RecordDailyAction("build", id);
        Revision++;
        LayoutRevision++;
    }

    public bool UpdateCandyFormPosition(int key, Tile tile)
    {
        int index = candyForms.FindIndex(f => f.Key == key && f.Mobile && lastTime < f.EndsAt);
        if (index < 0 || IsWalkBlocked(tile) || FarmMap.Distance(candyForms[index].Position, tile) != 1) return false;
        candyForms[index] = candyForms[index] with { Position = tile };
        CandyPositionRevision++;
        return true;
    }

    private static CandyForm MakeCandyForm(int key, int id, Tile site, long start) =>
        new(key, id, site, site, start, start + Item(id).Field("use_cool_down") * 1000L);

    private void UpdateCandyDrops()
    {
        if (lastTime < nextCandyTransition) return;
        List<(Tile Site, int Id, int Xp)>? credited = null;
        foreach (var (site, drop) in candyDrops.Where(p => p.Value.EatsAt <= lastTime)
                     .OrderBy(p => p.Value.EatsAt).ThenBy(p => p.Value.Key).ToArray())
        {
            candyDrops.Remove(site);
            candyEffects.Add(new(site, drop with { Eaten = true }));
            RecordEventAction("feed_candy", drop.Id);
            var item = Item(drop.Id);
            int xp = BoostedAmount(item.RewardExperience, true, drop.EatsAt);
            int previous = Experience;
            Experience = AddReward(previous, xp);
            (credited ??= []).Add((site, drop.Id, Experience - previous));
            Status = FormatMessage($"居民吃了{item.Name}，获得 {Experience - previous} 经验");
            Revision++;
        }
        for (int i = candyEffects.Count - 1; i >= 0; i--)
        {
            var (site, drop) = candyEffects[i];
            if (lastTime < drop.EffectEndsAt) continue;
            candyEffects.RemoveAt(i);
            int form = Item(drop.Id).Field("rest_place");
            if (form is >= 1301 and <= 1304)
                candyForms.Add(MakeCandyForm(drop.Key, form, site, drop.EffectEndsAt) with { Flipped = drop.Flipped });
            Revision++;
        }
        if (candyForms.RemoveAll(f => lastTime >= f.ReleasedAt) != 0) Revision++;
        RefreshCandyObstacles();
        LayoutRevision++;
        nextCandyTransition = long.MaxValue;
        foreach (var drop in candyDrops.Values) nextCandyTransition = Math.Min(nextCandyTransition, drop.EatsAt);
        foreach (var effect in candyEffects) nextCandyTransition = Math.Min(nextCandyTransition, effect.Value.EffectEndsAt);
        foreach (var form in candyForms)
            nextCandyTransition = Math.Min(nextCandyTransition, lastTime < form.EndsAt ? form.EndsAt : form.ReleasedAt);
        if (credited != null)
            foreach (var award in credited) CandyEaten?.Invoke(award.Site, award.Id, award.Xp);
    }
}
