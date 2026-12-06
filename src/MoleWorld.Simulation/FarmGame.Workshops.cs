namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private readonly List<int> washRoomRecords = [];
    public IReadOnlyList<int> WashRoomRecords => washRoomRecords.AsReadOnly();
    public int TotalWashRoom { get; private set; }
    public bool WashRoomPending { get; private set; }
    public bool BeginWashRoom()
    {
        if (WashRoomPending) return false;
        WashRoomPending = true;
        Revision++;
        return true;
    }

    public bool CompleteWashRoom(int people, int rewardXp, int rewardCoins, int clearedStage)
    {
        if (!WashRoomPending || !RecordWashRoomRound(people, rewardXp, rewardCoins, clearedStage)) return false;
        WashRoomPending = false;
        return true;
    }

    public bool RecordWashRoomRound(int people, int rewardXp, int rewardCoins, int clearedStage)
    {
        if (people < 0 || rewardXp < 0 || rewardCoins < 0 || clearedStage is < 0 or > 1 ||
            clearedStage == 1 && people == 0) return false;
        TotalWashRoom = AddReward(TotalWashRoom, people);
        Experience = AddReward(Experience, rewardXp);
        Coins = AddReward(Coins, rewardCoins);
        if (people > 0 && !washRoomRecords.Contains(people))
        {
            washRoomRecords.Add(people);
            washRoomRecords.Sort((a, b) => b.CompareTo(a));
            if (washRoomRecords.Count > 3) washRoomRecords.RemoveAt(3);
        }
        RecordClearedStage(8, clearedStage);
        Revision++;
        return true;
    }

    private void WriteWashRoom(BinaryWriter writer)
    {
        writer.Write(TotalWashRoom);
        writer.Write(WashRoomPending);
        writer.Write((byte)washRoomRecords.Count);
        foreach (int score in washRoomRecords) writer.Write(score);
    }

    private bool ReadWashRoom(BinaryReader reader)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 10) return false;
        TotalWashRoom = reader.ReadInt32();
        int pending = reader.ReadByte(), count = reader.ReadByte();
        if (TotalWashRoom < 0 || pending > 1 || count > 3 ||
            reader.BaseStream.Length - reader.BaseStream.Position < count * 4L + 4) return false;
        WashRoomPending = pending == 1;
        for (int i = 0; i < count; i++)
        {
            int score = reader.ReadInt32();
            if (score <= 0 || score > TotalWashRoom || i > 0 && score >= washRoomRecords[^1]) return false;
            washRoomRecords.Add(score);
        }
        return true;
    }

    public int TotalPlow { get; private set; }
    public bool PlowPending { get; private set; }
    public bool BeginPlow()
    {
        if (Level < 9 || PlowPending) return false;
        PlowPending = true;
        Revision++;
        return true;
    }

    public bool CompletePlow(int hitCount, int rewardXp, int rewardCoins, int clearedStage) =>
        CompletePlow(hitCount, rewardXp, rewardCoins, clearedStage, true);

    public bool CompletePlow(int hitCount, int rewardXp, int rewardCoins, int clearedStage, bool completedRound)
    {
        if (!PlowPending || hitCount < 0 || rewardXp < 0 || rewardCoins < 0 ||
            clearedStage is < 0 or > 4 || clearedStage > 0 && Level < 6 + 3 * clearedStage) return false;
        PlowPending = false;
        TotalPlow = AddReward(TotalPlow, hitCount);
        Experience = AddReward(Experience, rewardXp);
        Coins = AddReward(Coins, rewardCoins);
        RecordClearedStage(4, clearedStage);
        if (completedRound) CountAchievement(1024, 4);
        Revision++;
        return true;
    }

    private void WriteWorkshopState(BinaryWriter writer)
    {
        writer.Write(TotalPlow);
        writer.Write(PlowPending);
        WriteDivineState(writer);
    }

    private bool ReadWorkshopState(BinaryReader reader, long timestamp, bool previousSave)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 5 + sizeof(uint)) return false;
        TotalPlow = reader.ReadInt32();
        byte pending = reader.ReadByte();
        if (TotalPlow < 0 || pending > 1) return false;
        PlowPending = pending == 1;
        return ReadDivineState(reader, timestamp, previousSave);
    }
}
