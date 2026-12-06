using System.Buffers.Binary;

namespace MoleWorld.Client.Social;

internal sealed class FriendPraises
{
    // Summer and winter belong to the same resident. Records belong to the player profile.
    private readonly record struct Resident(int Count, int LastDay);
    private readonly Resident[] residents = new Resident[8];
    internal bool Dirty { get; private set; }
    // Only the two offline NPCs return a like to the player's profile.
    internal long Received => (long)residents[0].Count + residents[1].Count;

    private static int FriendIndex(VisitDestination destination) => destination switch
    {
        VisitDestination.Lele => 0,
        VisitDestination.Summer or VisitDestination.Winter => 1,
        >= VisitDestination.Neighbor1 and <= VisitDestination.Neighbor6 => 2 + (destination - VisitDestination.Neighbor1),
        _ => -1
    };

    private static int Day(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).Date).DayNumber;
    internal int Count(VisitDestination destination)
    {
        int i = FriendIndex(destination);
        return i < 0 ? 0 : residents[i].Count;
    }
    internal bool CanPraise(VisitDestination destination, DateTimeOffset now)
    {
        int i = FriendIndex(destination);
        if (i < 0) return false;
        var friend = residents[i];
        return friend.Count == 0 || (Day(now) > friend.LastDay && friend.Count < int.MaxValue);
    }

    internal bool Give(VisitDestination destination, DateTimeOffset now)
    {
        if (!CanPraise(destination, now)) return false;
        ref var friend = ref residents[FriendIndex(destination)];
        friend = new(friend.Count + 1, Day(now));
        Dirty = true;
        return true;
    }

    internal const int LegacyBytes = 16;
    internal const int RecordBytes = 8 * 8;
    internal void Write(Span<byte> bytes)
    {
        for (int i = 0; i < residents.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes[(i * 8)..], residents[i].Count);
            BinaryPrimitives.WriteInt32LittleEndian(bytes[(i * 8 + 4)..], residents[i].LastDay);
        }
    }

    internal void MarkSaved() => Dirty = false;

    internal bool Restore(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is not (LegacyBytes or RecordBytes)) return false;
        static bool Valid(Resident r) => r.Count >= 0 && r.LastDay >= 0 && r.LastDay <= DateOnly.MaxValue.DayNumber &&
            (r.Count > 0 ? r.Count <= r.LastDay + 1 : r.LastDay == 0);
        var restored = new Resident[residents.Length];
        for (int i = 0; i < bytes.Length / 8; i++)
        {
            var record = bytes[(i * 8)..];
            restored[i] = new(BinaryPrimitives.ReadInt32LittleEndian(record), BinaryPrimitives.ReadInt32LittleEndian(record[4..]));
            if (!Valid(restored[i])) return false;
        }
        restored.CopyTo(residents, 0);
        Dirty = false;
        return true;
    }
}
