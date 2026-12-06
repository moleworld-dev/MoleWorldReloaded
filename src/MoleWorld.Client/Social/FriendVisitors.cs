using System.Buffers.Binary;

namespace MoleWorld.Client.Social;

internal readonly record struct FriendVisit(VisitDestination Destination, DateTimeOffset At, int Flags);

internal sealed class FriendVisitors
{
    internal const int Praised = 4;
    private const int RecordBytes = 10;
    private readonly List<FriendVisit> recent = new(2);
    internal IReadOnlyList<FriendVisit> Recent => recent;
    internal bool HasUnread { get; private set; }
    internal bool Dirty { get; private set; }

    private static bool IsLele(VisitDestination destination) => destination == VisitDestination.Lele;
    private static long Day(DateTimeOffset time) => (time.UtcTicks + 8 * TimeSpan.TicksPerHour) / TimeSpan.TicksPerDay;

    internal void Record(VisitDestination destination, DateTimeOffset now, int flags = 0)
    {
        if (destination is not (VisitDestination.Summer or VisitDestination.Winter or VisitDestination.Lele))
            throw new ArgumentOutOfRangeException(nameof(destination));
        if ((flags & ~Praised) != 0) throw new ArgumentOutOfRangeException(nameof(flags));
        int old = recent.FindIndex(r => IsLele(r.Destination) == IsLele(destination));
        if (old >= 0)
        {
            var previous = recent[old];
            if (now < previous.At) return;
            if (Day(now) == Day(previous.At)) flags |= previous.Flags;
            if (new FriendVisit(destination, now, flags) == previous) return;
            recent.RemoveAt(old);
        }
        int index = recent.FindIndex(r => r.At <= now);
        recent.Insert(index < 0 ? recent.Count : index, new(destination, now, flags));
        HasUnread = Dirty = true;
    }

    internal bool MarkRead()
    {
        if (!HasUnread) return false;
        HasUnread = false;
        Dirty = true;
        return true;
    }

    internal void MarkSaved() => Dirty = false;

    internal byte[] Save()
    {
        var data = new byte[1 + RecordBytes * recent.Count];
        data[0] = HasUnread ? (byte)1 : (byte)0;
        for (int i = 0; i < recent.Count; i++)
        {
            var visit = recent[i];
            var row = data.AsSpan(1 + i * RecordBytes, RecordBytes);
            row[0] = visit.Destination switch { VisitDestination.Lele => 1, VisitDestination.Summer => 2, _ => 3 };
            row[1] = (byte)visit.Flags;
            BinaryPrimitives.WriteInt64LittleEndian(row[2..], visit.At.ToUnixTimeMilliseconds());
        }
        return data;
    }

    internal static FriendVisitors? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length is not (1 or 11 or 21) || data[0] > 1 || (data.Length == 1 && data[0] == 1)) return null;
        var visitors = new FriendVisitors { HasUnread = data[0] == 1 };
        for (int offset = 1; offset < data.Length; offset += RecordBytes)
        {
            var row = data.Slice(offset, RecordBytes);
            VisitDestination destination = row[0] switch { 1 => VisitDestination.Lele, 2 => VisitDestination.Summer,
                3 => VisitDestination.Winter, _ => VisitDestination.None };
            if (destination == VisitDestination.None || (row[1] & ~Praised) != 0) return null;
            long milliseconds = BinaryPrimitives.ReadInt64LittleEndian(row[2..]);
            if (milliseconds < DateTimeOffset.MinValue.ToUnixTimeMilliseconds() ||
                milliseconds > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()) return null;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
            if (visitors.recent.Count > 0 && (IsLele(visitors.recent[0].Destination) == IsLele(destination) ||
                at > visitors.recent[0].At)) return null;
            visitors.recent.Add(new(destination, at, row[1]));
        }
        return visitors;
    }
}
