namespace MoleWorld.Simulation;

// Id identifies a placed house in the visited estate, including houses with the same property number.
public readonly record struct SweepRoom(int Id, int BuildingState);

public sealed partial class FarmGame
{
    private readonly int[] npcSweepDays = [-1, -1];
    private readonly Dictionary<int, int> visitSweepExperience = [];
    private int visitSweepFriend = -1, visitSweepDay = -1;
    private int neighborSweepDay = -1;
    private byte sweptNeighbors;

    private static int NpcFriendIndex(string friend) => friend switch { "lele" => 0, "silt" => 1, _ => -1 };

    private int SweepFriendIndex(string friend) => IsNeighborFriend(friend) ? 2 + NeighborBit(friend) : NpcFriendIndex(friend);

    public IReadOnlyList<SweepRoom> BeginNpcHouseSweeps(string friend, IReadOnlyList<SweepRoom> rooms, DateTimeOffset now)
    {
        EndNpcHouseSweeps();
        int visitor = SweepFriendIndex(friend);
        int day = LocalDayNumber(Math.Max(lastTime, now.ToUnixTimeMilliseconds()));
        if (visitor < 0 || (visitor < 2 ? npcSweepDays[visitor] >= day :
            neighborSweepDay == day && (sweptNeighbors & NeighborBit(friend)) != 0)) return [];

        var eligible = rooms.Where(room => room.BuildingState is >= 4 and <= 6)
            .DistinctBy(room => room.Id).OrderBy(room => room.Id).ToArray();
        int count = Math.Min(3, eligible.Length);
        var selected = new SweepRoom[count];
        var random = new Random(unchecked(day * 397 + visitor));
        for (int i = 0; i < count; i++)
        {
            int next = random.Next(i, eligible.Length);
            selected[i] = eligible[next];
            eligible[next] = eligible[i];
            visitSweepExperience.Add(selected[i].Id, (selected[i].BuildingState - 3) * 10);
        }
        visitSweepFriend = visitor;
        visitSweepDay = day;
        return selected;
    }

    public int SweepNpcHouse(string friend, int roomId, DateTimeOffset now, Random? random = null)
    {
        int visitor = SweepFriendIndex(friend);
        if (visitor < 0 || visitSweepFriend != visitor ||
            visitSweepDay != LocalDayNumber(Math.Max(lastTime, now.ToUnixTimeMilliseconds())) ||
            !visitSweepExperience.Remove(roomId, out int gained)) return 0;
        Observe(now);
        if (visitor < 2) npcSweepDays[visitor] = visitSweepDay;
        else
        {
            if (neighborSweepDay != visitSweepDay) sweptNeighbors = 0;
            neighborSweepDay = visitSweepDay;
            sweptNeighbors |= NeighborBit(friend);
        }
        Experience = AddReward(Experience, gained);
        TryEarnMugwort(random);
        Revision++;
        return gained;
    }

    public void EndNpcHouseSweeps()
    {
        visitSweepExperience.Clear();
        visitSweepFriend = visitSweepDay = -1;
    }

    private void WriteHouseSweeps(BinaryWriter writer)
    {
        foreach (int day in npcSweepDays) writer.Write(day);
    }

    private bool ReadHouseSweeps(BinaryReader reader, long timestamp)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < 2 * sizeof(int) + sizeof(uint)) return false;
        int lastDay = LocalDayNumber(timestamp);
        for (int i = 0; i < npcSweepDays.Length; i++)
        {
            int day = reader.ReadInt32();
            if (day < -1 || day > lastDay) return false;
            npcSweepDays[i] = day;
        }
        return true;
    }
}
