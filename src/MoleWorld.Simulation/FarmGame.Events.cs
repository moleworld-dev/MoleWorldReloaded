using System.Text.Json;

namespace MoleWorld.Simulation;

public enum ManorEvent { Whale, Club }
public sealed record EventQuest(int Id, int Level, string Action, int Entity, int Amount, int Experience, int Shells)
{
    public int Required => Action is "work" or "game" ? 1 : Amount;
}

public readonly record struct EventWorkQuote(ManorEvent Series, int QuestId, long ReadyAtMilliseconds, int Shells)
{
    public bool Covers(EventWorkQuote current) => Series == current.Series && QuestId == current.QuestId &&
        ReadyAtMilliseconds == current.ReadyAtMilliseconds && current.Shells > 0 && current.Shells <= Shells;
}

public sealed partial class FarmGame
{
    public const int WhiteWhaleId = 31198;
    private sealed class EventState
    {
        public int Quest = 1, Progress;
        public bool Accepted;
        public long WorkEnd;
    }

    private static readonly EventQuest[][] eventQuests = LoadEventQuests();
    private readonly EventState[] events = [new(), new()];
    private int whaleMonth;
    private int CalendarMonth => DailyDate.Year * 100 + DailyDate.Month;
    private static EventQuest[][] LoadEventQuests()
    {
        using var source = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.ManorEvents.json")!;
        using var json = JsonDocument.Parse(source);
        return new[] { "whale", "club" }.Select(key => json.RootElement.GetProperty(key).EnumerateArray()
            .Select(row => new EventQuest(row.GetProperty("id").GetInt32(), row.GetProperty("level").GetInt32(),
                row.GetProperty("action").GetString()!, row.GetProperty("entity").GetInt32(), row.GetProperty("amount").GetInt32(),
                row.GetProperty("xp").GetInt32(), row.GetProperty("shells").GetInt32())).ToArray()).ToArray();
    }

    public EventQuest? CurrentEventQuest(ManorEvent series)
    {
        int index = events[(int)series].Quest - 1;
        var chain = eventQuests[(int)series];
        return index < chain.Length ? chain[index] : null;
    }
    public bool EventOpen(ManorEvent series) => series == ManorEvent.Whale ? whaleMonth == CalendarMonth : VipTier >= 2;
    public bool EventAccepted(ManorEvent series) => events[(int)series].Accepted;
    public int EventProgress(ManorEvent series) => events[(int)series].Progress;
    public int EventWorkRemaining(ManorEvent series)
    {
        long end = events[(int)series].WorkEnd;
        return end == 0 ? 0 : (int)Math.Max(0, (end - lastTime + 999) / 1000);
    }
    private int EventWorkers => Working(ManorEvent.Whale) + Working(ManorEvent.Club);
    private int Working(ManorEvent s) => events[(int)s].WorkEnd != 0 ? CurrentEventQuest(s)!.Entity : 0;

    public bool EnrollWhaleEvent(DateTimeOffset now)
    {
        Observe(now);
        if (whaleMonth == CalendarMonth || CurrentEventQuest(ManorEvent.Whale) == null) return false;
        whaleMonth = CalendarMonth;
        Revision++;
        return true;
    }

    public bool StartEventQuest(ManorEvent series, DateTimeOffset now)
    {
        Observe(now);
        var state = events[(int)series];
        if (!EventOpen(series) || state.Accepted || CurrentEventQuest(series) is not {} task || Level < task.Level) return false;
        if (task.Action == "work")
        {
            long end = lastTime + task.Amount * 1000L;
            if (AvailableResidentCount < task.Entity || end == 0 || !ValidTime(end)) return false;
            state.WorkEnd = end;
        }
        if (task.Action == "own" && task.Entity != 1201)
            state.Progress = Math.Min(task.Required, OwnedCount(task.Entity));
        state.Accepted = true;
        Revision++;
        if (state.WorkEnd != 0) QuestWorkersChanged?.Invoke(-task.Entity);
        return true;
    }

    // TimeQuest.shellsNeeded (0x1DA958) and VipQuest.shellsNeeded (0x389268).
    public EventWorkQuote? QuoteEventWorkRecall(ManorEvent series, DateTimeOffset now)
    {
        if ((uint)series >= events.Length || !EventOpen(series) ||
            events[(int)series] is not { Accepted: true, WorkEnd: not 0 } state ||
            CurrentEventQuest(series) is not { Action: "work" } task) return null;
        long remaining = state.WorkEnd - Math.Max(lastTime, now.ToUnixTimeMilliseconds());
        return remaining > 0 ? new(series, task.Id, state.WorkEnd, WorkRecallQuote.Price(task.Entity, remaining)) : null;
    }

    public bool RecallEventWorkers(EventWorkQuote quote, DateTimeOffset now)
    {
        Observe(now);
        if (QuoteEventWorkRecall(quote.Series, now) is not {} work || !quote.Covers(work) || BonusCurrency < work.Shells)
            return false;
        BonusCurrency -= work.Shells;
        FinishEventWork(work.Series);
        return true;
    }

    private void ReturnEventWorkers()
    {
        for (int i = 0; i < events.Length; i++)
            if (events[i].WorkEnd != 0 && lastTime >= events[i].WorkEnd)
                FinishEventWork((ManorEvent)i);
    }

    private void FinishEventWork(ManorEvent series)
    {
        var state = events[(int)series];
        int returning = Working(series);
        state.WorkEnd = 0;
        state.Progress = 1;
        Revision++;
        QuestWorkersChanged?.Invoke(returning);
    }


    private void RecordEventAction(string action, int entity, int stage = 0)
    {
        for (int i = 0; i < events.Length; i++)
        {
            var series = (ManorEvent)i;
            var state = events[i];
            if (!state.Accepted || !EventOpen(series) || CurrentEventQuest(series) is not {} task || state.Progress >= task.Required ||
                task.Entity != entity) continue;
            string match = task.Action == "own" && task.Entity == 1201 ? "feed_candy" : "req_" + task.Action;
            if (match == action && (task.Action != "game" || task.Amount == stage)) state.Progress++;
        }
    }

    public bool ClaimEventQuest(ManorEvent series, DateTimeOffset now)
    {
        Observe(now);
        var state = events[(int)series];
        if (!EventOpen(series) || !state.Accepted || CurrentEventQuest(series) is not {} task || state.Progress < task.Required) return false;
        Experience = AddReward(Experience, task.Experience);
        BonusCurrency = AddReward(BonusCurrency, task.Shells);
        state.Quest++;
        state.Accepted = false;
        state.Progress = 0;
        if (series == ManorEvent.Whale && CurrentEventQuest(series) == null)
            gifts[WhiteWhaleId] = AddReward(gifts.GetValueOrDefault(WhiteWhaleId), 1);
        Revision++;
        return true;
    }

    private void WriteEvents(BinaryWriter writer)
    {
        bool used = whaleMonth > 0 || events.Any(e => e.Accepted || e.Quest != 1);
        writer.Write(used);
        if (!used) return;
        writer.Write(whaleMonth);
        foreach (var state in events)
        {
            writer.Write((byte)state.Quest);
            writer.Write(state.Accepted);
            writer.Write(state.Progress);
            writer.Write(state.WorkEnd);
        }
    }

    private bool ReadEvents(BinaryReader reader, long savedAt)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position - sizeof(uint);
        if (remaining < 1) return false;
        int used = reader.ReadByte();
        if (used == 0) return true;
        if (used != 1 || remaining < 33) return false;
        whaleMonth = reader.ReadInt32();
        DateOnly when = DateOnly.FromDayNumber(LocalDayNumber(savedAt));
        if (whaleMonth != 0 && (whaleMonth < 101 || whaleMonth % 100 is < 1 or > 12 || whaleMonth > when.Year * 100 + when.Month)) return false;
        for (int i = 0; i < events.Length; i++)
        {
            var state = events[i];
            state.Quest = reader.ReadByte();
            int accepted = reader.ReadByte();
            state.Progress = reader.ReadInt32();
            state.WorkEnd = reader.ReadInt64();
            if (state.Quest < 1 || state.Quest > eventQuests[i].Length + 1 || accepted > 1) return false;
            state.Accepted = accepted == 1;
            var task = CurrentEventQuest((ManorEvent)i);
            if (state.Accepted && (task == null || i == 0 && whaleMonth == 0) ||
                i == 0 && whaleMonth == 0 && state.Quest != 1 ||
                state.Progress < 0 || state.Progress > (state.Accepted ? task!.Required : 0)) return false;
            if (state.WorkEnd != 0 && (!state.Accepted || task!.Action != "work" || state.Progress != 0 ||
                !ValidTime(state.WorkEnd) || state.WorkEnd <= savedAt || state.WorkEnd > savedAt + task.Amount * 1000L)) return false;
            if (state.Accepted && task!.Action == "work" && state.WorkEnd == 0 && state.Progress != 1) return false;
        }
        return true;
    }
}
