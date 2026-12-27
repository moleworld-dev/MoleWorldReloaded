using System.Numerics;
using System.Text.Json;

namespace MoleWorld.Simulation;

public sealed record DailyManorQuest(int Id, int Category, int Level, string Action, int[] Objects,
    int Quantity, int Experience, int Gold)
{
    public int Goal => Action is "work" or "game" ? 1 : Quantity;
}

public readonly record struct DailyWorkQuote(int Day, int QuestId, long ReadyAtMilliseconds, int Shells)
{
    // DailyQuest.shellsNeeded adds one block even at exactly 12 hours.
    public static int Price(int residents, int remainingSeconds) =>
        remainingSeconds > 0 ? (remainingSeconds / 43_200 + 1) * residents : 0;

    // The standalone daily lists use the same UTC+8 deadline in both villages.
    public static int SecondsLeft(long unixSeconds) =>
        86_400 - (int)((unixSeconds + 62_135_596_800L + 28_800L) % 86_400L);

    public bool Covers(DailyWorkQuote current) => current.Day == Day && current.QuestId == QuestId &&
        current.ReadyAtMilliseconds == ReadyAtMilliseconds && current.Shells > 0 && current.Shells <= Shells;
}

public sealed partial class FarmGame
{
    private static readonly IReadOnlyDictionary<int, DailyManorQuest> dailyRules = LoadDailyRules();
    private const int MaxDailyQuests = 3;
    private const byte DailySiltVisit = 64;
    private readonly List<int> dailyQueue = [];
    private int dailyDay = -1, dailyCursor, dailyCompletedMask;
    private byte dailyVisitedNeighbors;
    private int dailyProgress;
    private bool dailyAccepted;
    private const long NoDailyWork = long.MinValue;
    private long dailyWorkStart = NoDailyWork;
    private int signMonth, signedDates, patchedThisMonth;
    private bool monthRewardClaimed;

    public DateOnly DailyDate => DateOnly.FromDayNumber(dailyDay >= 0 ? dailyDay : LocalDayNumber(lastTime));
    public IReadOnlyList<int> DailyQueue => dailyQueue.AsReadOnly();
    public int DailyIndex => dailyCursor;
    public DailyManorQuest? CurrentDailyQuest => dailyCursor < dailyQueue.Count ? dailyRules[dailyQueue[dailyCursor]] : null;
    public bool DailyQuestAccepted => dailyAccepted;
    public int DailyProgress => dailyProgress;
    public int DailyWorkingResidents => dailyWorkStart != NoDailyWork && CurrentDailyQuest is { Action: "work" } job ? job.Objects[0] : 0;
    public int DailyWorkRemaining => dailyWorkStart != NoDailyWork && CurrentDailyQuest is { Action: "work" } job
        ? (int)Math.Max(0, (dailyWorkStart + job.Quantity * 1000L - lastTime + 999) / 1000) : 0;
    public int DailyTimeLeft => DailyWorkQuote.SecondsLeft(DateTimeOffset.FromUnixTimeMilliseconds(lastTime).ToUnixTimeSeconds());
    public DailyWorkQuote? DailyWork => DailyWorkRemaining is > 0 and var seconds && CurrentDailyQuest is { } job
        ? new(dailyDay, job.Id, dailyWorkStart + job.Quantity * 1000L, DailyWorkQuote.Price(job.Objects[0], seconds)) : null;
    public bool CanClaimDailyQuest => dailyAccepted && CurrentDailyQuest is { } job && dailyProgress >= job.Goal;
    public int Footprints { get; private set; }
    public int PatchCost => patchedThisMonth switch { 0 => 200, 1 => 400, 2 => 800, _ => 0 };
    // DailySignLayer.updatePatchSignMenu compares the raw account tier with 3 and 4.
    public int MonthlyPatchLimit => (Level / 5) switch { 3 => 6, 4 => 9, _ => 3 };
    public int PatchShellCost => patchedThisMonth >= 3 && patchedThisMonth < MonthlyPatchLimit ? 2 * (patchedThisMonth - 2) : 0;
    public bool IsDateSigned(int day) => day is >= 1 and <= 31 && (signedDates & 1 << (day - 1)) != 0;
    public bool CanClaimFullMonth => !monthRewardClaimed && dailyDay >= 0 &&
        BitOperations.PopCount((uint)signedDates) == DateTime.DaysInMonth(DailyDate.Year, DailyDate.Month);
    public bool IsDailyRewardClaimed(int index) => index >= 0 && index < dailyCursor && (dailyCompletedMask & 1 << index) != 0;

    private static IReadOnlyDictionary<int, DailyManorQuest> LoadDailyRules()
    {
        using var input = typeof(FarmGame).Assembly.GetManifestResourceStream("MoleWorld.DailyManorQuests.json")
            ?? throw new InvalidDataException("Missing daily manor quest rules.");
        using var data = JsonDocument.Parse(input);
        return data.RootElement.EnumerateArray().Select(row =>
            new DailyManorQuest(row.GetProperty("id").GetInt32(), row.GetProperty("category").GetInt32(),
                row.GetProperty("level").GetInt32(), row.GetProperty("action").GetString()!,
                row.GetProperty("objects").EnumerateArray().Select(obj => obj.GetInt32()).ToArray(),
                row.GetProperty("quantity").GetInt32(), row.GetProperty("xp").GetInt32(), row.GetProperty("gold").GetInt32()))
            .ToDictionary(job => job.Id);
    }

    private static int LocalDayNumber(long timestamp) => (int)Math.Clamp(ManorDay(timestamp) +
        DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber, 0, DateOnly.MaxValue.DayNumber);

    private void RefreshDaily(long timestamp)
    {
        int today = LocalDayNumber(timestamp);
        if (today > dailyDay)
        {
            RollLahmDay();
            dailyDay = today;
            exchangedStampRows = 0;
            ResetDailyAction();
            dailyQueue.Clear();
            dailyCursor = 0;
            dailyCompletedMask = 0;
            int month = DailyDate.Year * 100 + DailyDate.Month;
            if (signMonth != month)
            {
                signMonth = month;
                signedDates = 0;
                patchedThisMonth = 0;
                monthRewardClaimed = false;
            }
            Revision++;
        }
        else if (dailyWorkStart != NoDailyWork && DailyWorkRemaining == 0)
            FinishDailyWork();
    }

    public void OpenDaily(DateTimeOffset now)
    {
        Observe(now);
        RefreshDaily(lastTime);
        if (dailyQueue.Count > 0) return;
        // The retail client receives an ordered list from its server. Pick a stable set
        // of currently playable categories and keep it fixed even if the player levels up.
        var groups = dailyRules.Values.Where(CanOfferDaily).GroupBy(job => job.Category)
            .OrderBy(group => DailyOrder(group.Key)).ThenBy(group => group.Key).Take(MaxDailyQuests);
        foreach (var group in groups)
            dailyQueue.Add(group.OrderBy(job => DailyOrder(job.Id + 101)).ThenBy(job => job.Id).First().Id);
        Revision++;
    }

    private uint DailyOrder(int id)
    {
        uint value = unchecked((uint)dailyDay * 0x9e3779b9u + (uint)id * 0x85ebca6bu);
        value ^= value >> 16;
        value = unchecked(value * 0x7feb352du);
        value ^= value >> 15;
        return value;
    }

    private bool CanOfferDaily(DailyManorQuest job)
    {
        if (job.Level > Level) return false;
        return job.Action switch
        {
            "build" => job.Objects.Any(id => CanSelectConstruction(id) && Item(id).CostVipGold * (long)job.Quantity <= BonusCurrency),
            "harvest" => job.Objects.Any(CanSelectPlant),
            "work" => job.Objects[0] <= ResidentCount,
            "game" => job.Objects[0] is 1 or 2 or 4,
            "visit" => job.Quantity is >= 1 and <= 6,
            _ => false
        };
    }

    public bool AcceptDailyQuest(int id, DateTimeOffset now)
    {
        OpenDaily(now);
        if (CurrentDailyQuest is not {} job || job.Id != id || dailyAccepted) return false;
        if (job.Action == "work")
        {
            if (job.Quantity >= DailyTimeLeft || job.Objects[0] > AvailableResidentCount) return false;
            dailyWorkStart = lastTime;
        }
        dailyAccepted = true;
        Revision++;
        if (job.Action == "work") QuestWorkersChanged?.Invoke(-job.Objects[0]);
        return true;
    }

    public bool SpeedDailyWork(DailyWorkQuote quote, DateTimeOffset now)
    {
        OpenDaily(now);
        if (DailyWork is not { } current || !quote.Covers(current) || BonusCurrency < current.Shells) return false;
        BonusCurrency -= current.Shells;
        FinishDailyWork();
        return true;
    }

    private void FinishDailyWork()
    {
        int returning = DailyWorkingResidents;
        dailyWorkStart = NoDailyWork;
        dailyProgress = 1;
        Revision++;
        QuestWorkersChanged?.Invoke(returning);
    }

    private void RecordDailyAction(string action, int item, int gameLevel = 0)
    {
        RefreshDaily(lastTime);
        if (!dailyAccepted || CurrentDailyQuest is not {} job || job.Action != action || dailyProgress >= job.Goal ||
            !job.Objects.Contains(item) || action == "game" && job.Quantity != 0 && gameLevel != job.Quantity) return;
        dailyProgress++;
        Revision++;
    }

    public void RecordDailyVisit(string owner)
    {
        RefreshDaily(lastTime);
        if (!dailyAccepted || CurrentDailyQuest is not { Action: "visit" } job || dailyProgress >= job.Goal) return;
        // visitFriendsVillage: compares user IDs for both recommendations and friends.
        // Silt's two seasonal maps are the same visitor destination.
        byte bit = owner == "silt" ? DailySiltVisit : NeighborBit(owner);
        if (bit == 0 || (dailyVisitedNeighbors & bit) != 0) return;
        dailyVisitedNeighbors |= bit;
        dailyProgress++;
        Revision++;
    }

    private bool ValidDailyVisitedNeighbors()
    {
        if (dailyVisitedNeighbors > 127) return false;
        if (!dailyAccepted || CurrentDailyQuest is not { Action: "visit" }) return dailyVisitedNeighbors == 0;
        return BitOperations.PopCount((uint)dailyVisitedNeighbors) == dailyProgress;
    }

    public bool ClaimDailyQuest(int id, DateTimeOffset now)
    {
        OpenDaily(now);
        if (!CanClaimDailyQuest || CurrentDailyQuest is not {} job || job.Id != id) return false;
        Experience = AddReward(Experience, job.Experience);
        Coins = AddReward(Coins, job.Gold);
        dailyCompletedMask |= 1 << dailyCursor;
        AdvanceDaily();
        return true;
    }

    public bool SkipDailyQuest(int id, DateTimeOffset now)
    {
        OpenDaily(now);
        if (CurrentDailyQuest?.Id != id) return false;
        AdvanceDaily();
        return true;
    }

    private void AdvanceDaily()
    {
        ResetDailyAction();
        dailyCursor++;
        Revision++;
    }

    private void ResetDailyAction()
    {
        int returning = DailyWorkingResidents;
        dailyVisitedNeighbors = 0;
        dailyAccepted = false;
        dailyProgress = 0;
        dailyWorkStart = NoDailyWork;
        if (returning > 0) QuestWorkersChanged?.Invoke(returning);
    }

    public bool SignDaily(DateTimeOffset now) => SignDate(now, 0);

    public bool PatchDailySign(DateTimeOffset now, int day) => day > 0 && SignDate(now, day);

    private bool SignDate(DateTimeOffset now, int patch)
    {
        OpenDaily(now);
        int day = patch == 0 ? DailyDate.Day : patch;
        if (day < 1 || day > DailyDate.Day || IsDateSigned(day)) return false;
        if (patch != 0)
        {
            int coins = PatchCost, shells = PatchShellCost;
            if (day >= DailyDate.Day || patchedThisMonth >= MonthlyPatchLimit || Coins < coins || BonusCurrency < shells)
                return false;
            Coins -= coins;
            BonusCurrency -= shells;
            patchedThisMonth++;
        }
        // DailySignLayer.saveFoodPrintsNum credits one footprint for both normal and patched days.
        signedDates |= 1 << (day - 1);
        Footprints = AddReward(Footprints, 1);
        Revision++;
        return true;
    }

    public bool ClaimFullMonth(DateTimeOffset now)
    {
        OpenDaily(now);
        if (!CanClaimFullMonth) return false;
        monthRewardClaimed = true;
        Footprints = AddReward(Footprints, 10);
        Revision++;
        return true;
    }

    private void WriteDailyState(BinaryWriter writer)
    {
        writer.Write(dailyDay);
        writer.Write((byte)dailyQueue.Count);
        foreach (int id in dailyQueue) writer.Write((byte)id);
        writer.Write((byte)dailyCursor);
        writer.Write((byte)dailyCompletedMask);
        writer.Write(dailyAccepted);
        writer.Write(dailyProgress);
        writer.Write(dailyWorkStart);
        writer.Write(signMonth);
        writer.Write(signedDates);
        writer.Write((byte)patchedThisMonth);
        writer.Write(monthRewardClaimed);
        writer.Write(Footprints);
    }

    private bool ReadDailyState(BinaryReader reader)
    {
        long Remaining() => reader.BaseStream.Length - sizeof(uint) - reader.BaseStream.Position;
        if (Remaining() < sizeof(int) + 1) return false;
        dailyDay = reader.ReadInt32();
        int count = reader.ReadByte();
        const int tailBytes = 3 + sizeof(int) + sizeof(long) + 2 * sizeof(int) + 2 + sizeof(int);
        if (dailyDay is < -1 || dailyDay > DateOnly.MaxValue.DayNumber || count > MaxDailyQuests ||
            Remaining() < count + tailBytes) return false;
        dailyQueue.Clear();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadByte();
            if (!dailyRules.ContainsKey(id) || dailyQueue.Contains(id)) return false;
            dailyQueue.Add(id);
        }
        dailyCursor = reader.ReadByte();
        dailyCompletedMask = reader.ReadByte();
        byte accepted = reader.ReadByte();
        dailyAccepted = accepted == 1;
        dailyProgress = reader.ReadInt32();
        dailyWorkStart = reader.ReadInt64();
        signMonth = reader.ReadInt32();
        signedDates = reader.ReadInt32();
        patchedThisMonth = reader.ReadByte();
        byte monthly = reader.ReadByte();
        monthRewardClaimed = monthly == 1;
        Footprints = reader.ReadInt32();
        // Early v10 snapshots used -1 for empty. The accepted-work case disambiguates a pre-epoch timestamp.
        if (dailyWorkStart == -1 && (!dailyAccepted || CurrentDailyQuest?.Action != "work" || dailyProgress != 0))
            dailyWorkStart = NoDailyWork;
        if (dailyCursor > count || dailyCompletedMask >= (1 << dailyCursor) || accepted > 1 || monthly > 1 ||
            Footprints < 0 || signedDates < 0 || patchedThisMonth > 9 || dailyProgress < 0) return false;
        if (dailyDay == -1) return count == 0 && !dailyAccepted && dailyProgress == 0 && dailyWorkStart == NoDailyWork &&
            signMonth == 0 && signedDates == 0 && patchedThisMonth == 0 && !monthRewardClaimed && Footprints == 0;
        if (dailyDay > LocalDayNumber(lastTime) || signMonth != DailyDate.Year * 100 + DailyDate.Month ||
            ((uint)signedDates >> DailyDate.Day) != 0 || BitOperations.PopCount((uint)signedDates) < patchedThisMonth ||
            monthRewardClaimed && BitOperations.PopCount((uint)signedDates) != DateTime.DaysInMonth(DailyDate.Year, DailyDate.Month))
            return false;
        if (!dailyAccepted) return dailyProgress == 0 && dailyWorkStart == NoDailyWork;
        if (CurrentDailyQuest is not {} job || dailyProgress > job.Goal) return false;
        if (job.Action == "work" && dailyProgress == 0) return ValidTime(dailyWorkStart) &&
            LocalDayNumber(dailyWorkStart) == dailyDay && dailyWorkStart <= lastTime;
        return dailyWorkStart == NoDailyWork;
    }
}
