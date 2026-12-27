namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private readonly Dictionary<int, (long Time, bool New)> medals = [];
    private readonly Dictionary<(int Type, int Item), int> medalCounters = [];
    // ObjectManager.addBouquet adds one key per kind. Only removeAllObjects
    // clears it, so removing a single bouquet does not undo this visit's display.
    private readonly HashSet<int> displayedBouquets = [];
    private double activeSeconds;
    private int lastActiveDay = -1, activeDaysInRow;
    private long medalCheckRevision = -1;
    private byte unlockedCrossings;
    public event Action<int>? MedalAwarded;
    public double AchievementPlaySeconds => activeSeconds;

    // UserInfoData starts with bit 0. Bridges classify the native column before the importer's +36 offset.
    public int ManorExpansionCount => System.Numerics.BitOperations.PopCount((uint)(1 | unlockedCrossings |
        (SnowfieldOpen ? 0x10 : 0) | (SouthExpanded ? 0x100 : 0)));

    private void RecordCrossing(Tile site, int id)
    {
        unlockedCrossings |= (byte)FarmMap.CrossingRegionFlag(Map.FrontOf(site), id);
    }

    public void RestoreDisplayedBouquets()
    {
        displayedBouquets.Clear();
        foreach (Tile site in land)
        {
            int id = GetStructureId(site);
            if (IsBouquet(id)) displayedBouquets.Add(id);
        }
    }

    public bool AchievementUnlocked(int id) => medals.ContainsKey(id);
    public bool AchievementIsNew(int id) => medals.TryGetValue(id, out var medal) && medal.New;
    public DateTimeOffset? AchievementUnlockedAt(int id) => medals.TryGetValue(id, out var medal)
        ? DateTimeOffset.FromUnixTimeMilliseconds(medal.Time) : null;

    public void ReadAchievement(int id)
    {
        if (!medals.TryGetValue(id, out var medal) || !medal.New) return;
        medals[id] = (medal.Time, false);
        Revision++;
    }

    private void CountAchievement(int type, int item)
    {
        var key = (type, item);
        if (!ManorAchievements.CounterLimits.TryGetValue(key, out int limit)) return;
        int next = medalCounters.GetValueOrDefault(key) + 1;
        // 115_0 lists speedup medals 4–6 before 48–50. On the tenth action
        // the first medal unlocks immediately and checkReqConditionOk raises
        // the matching second counter to 11 in the same pass (0x1F6168).
        if (type == 128 && item is >= 1 and <= 3 && (next == 10 || next < 10 && AchievementUnlocked(3 + item)))
            next = 11;
        medalCounters[key] = Math.Min(limit, next);
    }

    // Only foreground play advances these clocks. Loading also advances crop timers, but earns no play time.
    public void UpdateAchievements(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds < 0) throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        int today = LocalDayNumber(lastTime);
        if (today > lastActiveDay)
        {
            activeDaysInRow = today == lastActiveDay + 1 ? Math.Min(30, activeDaysInRow + 1) : 1;
            lastActiveDay = today;
            Revision++;
        }
        int minute = (int)(activeSeconds / 60);
        activeSeconds = Math.Min(360000, activeSeconds + elapsedSeconds);
        if (minute != (int)(activeSeconds / 60)) Revision++;
        if (medalCheckRevision == Revision) return;

        var placed = land.GroupBy(GetStructureId).ToDictionary(g => g.Key, g => g.Count());
        foreach (var form in candyForms)
            if (form.Id is 1301 or 1302 && lastTime < form.EndsAt)
                placed[form.Id] = placed.GetValueOrDefault(form.Id) + 1;
        // Currency and XP rewards can in turn satisfy a medal earlier in the table.
        int before;
        do
        {
            before = medals.Count;
            foreach (var medal in ManorAchievements.All)
            {
                if (medals.ContainsKey(medal.Id)) continue;
                bool qualifies = medal.Type switch
                {
                    1 => Level >= medal.Threshold,
                    2 => Coins >= medal.Threshold,
                    4 => ManorExpansionCount >= medal.Threshold,
                    8 => ActiveQuestId > medal.Threshold,
                    16 => activeSeconds >= medal.Threshold * 3600,
                    32 => activeDaysInRow >= medal.Threshold,
                    64 => medal.Requirements.All(r => placed.GetValueOrDefault(r.Item) >= r.Count),
                    128 or 512 or 1024 => medal.Requirements.All(r => medalCounters.GetValueOrDefault((medal.Type, r.Item)) >= r.Count),
                    256 => displayedBouquets.Count >= medal.Threshold,
                    2048 => Level / 5 >= medal.Threshold,
                    _ => throw new InvalidDataException($"Unknown manor achievement type {medal.Type}.")
                };
                if (!qualifies) continue;
                medals.Add(medal.Id, (lastTime, true));
                Experience = AddReward(Experience, medal.Experience);
                Coins = AddReward(Coins, medal.Gold);
                BonusCurrency = AddReward(BonusCurrency, medal.Shells);
                Revision++;
                MedalAwarded?.Invoke(medal.Id);
            }
        } while (before != medals.Count);
        medalCheckRevision = Revision;
    }

    private void WriteAchievements(BinaryWriter writer)
    {
        writer.Write(activeSeconds);
        writer.Write(lastActiveDay);
        writer.Write(activeDaysInRow);
        writer.Write(unlockedCrossings);
        writer.Write(medals.Count);
        foreach (var (id, medal) in medals.OrderBy(p => p.Key))
        {
            writer.Write(id);
            writer.Write(medal.Time);
            writer.Write(medal.New);
        }
        writer.Write(medalCounters.Count);
        foreach (var (key, count) in medalCounters.OrderBy(p => p.Key))
        {
            writer.Write(key.Type);
            writer.Write(key.Item);
            writer.Write(count);
        }
    }

    private bool ReadAchievements(BinaryReader reader, long timestamp)
    {
        long Remaining() => reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (Remaining() < 25) return false;
        activeSeconds = reader.ReadDouble();
        lastActiveDay = reader.ReadInt32();
        activeDaysInRow = reader.ReadInt32();
        unlockedCrossings = reader.ReadByte();
        int count = reader.ReadInt32();
        if ((unlockedCrossings & ~14) != 0 || !double.IsFinite(activeSeconds) || activeSeconds is < 0 or > 360000 ||
            lastActiveDay < -1 || lastActiveDay > LocalDayNumber(timestamp) || activeDaysInRow is < 0 or > 30 ||
            (lastActiveDay == -1) != (activeDaysInRow == 0) || count < 0 || count > ManorAchievements.All.Count ||
            Remaining() < count * 13 + 4) return false;
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            long time = reader.ReadInt64();
            byte unread = reader.ReadByte();
            if (!ValidTime(time) || time > timestamp || unread > 1 ||
                !ManorAchievements.All.Any(a => a.Id == id) || !medals.TryAdd(id, (time, unread == 1))) return false;
        }
        count = reader.ReadInt32();
        if (count < 0 || count > ManorAchievements.CounterLimits.Count || Remaining() < count * 12) return false;
        for (int i = 0; i < count; i++)
        {
            var key = (reader.ReadInt32(), reader.ReadInt32());
            int value = reader.ReadInt32();
            if (!ManorAchievements.CounterLimits.TryGetValue(key, out int max) || value <= 0 || value > max ||
                !medalCounters.TryAdd(key, value)) return false;
        }
        return true;
    }
}
