namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private byte neighborFriends;

    private static byte NeighborBit(string owner) => owner switch
    {
        "neighbor1" => 1, "neighbor2" => 2, "neighbor3" => 4,
        "neighbor4" => 8, "neighbor5" => 16, "neighbor6" => 32, _ => 0
    };

    public bool IsNeighborFriend(string key) => (neighborFriends & NeighborBit(key)) != 0;

    public bool AddNeighborFriend(string key)
    {
        byte bit = NeighborBit(key);
        if (bit == 0 || (neighborFriends & bit) != 0) return false;
        neighborFriends |= bit;
        Revision++;
        return true;
    }

    public bool RemoveNeighborFriend(string key)
    {
        byte bit = NeighborBit(key);
        if ((neighborFriends & bit) == 0) return false;
        if (animalVisitFriend == bit) EndFriendAnimalCare();
        if (visitSweepFriend == SweepFriendIndex(key)) EndNpcHouseSweeps();
        neighborFriends &= (byte)~bit;
        Revision++;
        return true;
    }

    private void WriteFriendVisits(BinaryWriter writer)
    {
        writer.Write(neighborFriends);
        writer.Write(lastAnimalCareDay);
        writer.Write(caredFriendMask);
        writer.Write(dailyVisitedNeighbors);
        writer.Write(neighborSweepDay);
        writer.Write(sweptNeighbors);
    }

    private bool ReadFriendVisits(BinaryReader reader, long timestamp)
    {
        // A v33 estate always has an island length and the checksum after the neighbor records.
        const int neighborBytes = 2 * sizeof(int) + 4 * sizeof(byte);
        if (reader.BaseStream.Length - reader.BaseStream.Position < neighborBytes + sizeof(int) + sizeof(uint)) return false;
        neighborFriends = reader.ReadByte();
        lastAnimalCareDay = reader.ReadInt32();
        caredFriendMask = reader.ReadByte();
        dailyVisitedNeighbors = reader.ReadByte();
        neighborSweepDay = reader.ReadInt32();
        sweptNeighbors = reader.ReadByte();
        int lastDay = LocalDayNumber(timestamp);
        return neighborFriends <= 63 && ValidVisit(lastAnimalCareDay, caredFriendMask) &&
            ValidVisit(neighborSweepDay, sweptNeighbors) && ValidDailyVisitedNeighbors();

        bool ValidVisit(int day, byte mask) => day >= -1 && day <= lastDay &&
            mask <= 63 && (day == -1) == (mask == 0);
    }
}
