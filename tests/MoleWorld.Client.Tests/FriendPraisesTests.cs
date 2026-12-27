using System.Buffers.Binary;
using MoleWorld.Client.Social;
using WindEngine.App.Storage;

internal static class FriendPraisesTests
{
    internal static void Run()
    {
        var lastMinute = new DateTimeOffset(2026, 11, 26, 15, 59, 59, TimeSpan.Zero);
        var newDay = lastMinute.AddSeconds(1);
        var profile = new FriendProfile();
        var ledger = profile.Praises;
        Require(ledger.Give(VisitDestination.Summer, lastMinute) &&
            !ledger.Give(VisitDestination.Winter, lastMinute) && ledger.Give(VisitDestination.Lele, lastMinute),
            "the two local friends can reciprocate independently and Silt shares one record");
        var loaded = new FriendProfile();
        loaded.Restore(profile.Save());
        var restored = loaded.Praises;
        Require(restored.Received == 2 && !restored.Give(VisitDestination.Summer, lastMinute.AddDays(-1)),
            "restart and moving the clock back preserve settled likes");
        Require(restored.Give(VisitDestination.Winter, newDay) && !restored.Give(VisitDestination.Summer, newDay)
            && restored.Count(VisitDestination.Summer) == 2 && restored.Received == 3,
            "Beijing midnight unlocks the next daily praise");
        byte[] damaged = loaded.Save();
        Array.Fill(damaged, (byte)255, 16, 4);
        var cleanProfile = new FriendProfile();
        cleanProfile.Restore(damaged);
        var clean = cleanProfile.Praises;
        Require(clean.Received == 0 && clean.CanPraise(VisitDestination.Lele, newDay),
            "an invalid second resident never restores a partial record");

        // Version 1077 stored the two counts and days, without a visitor list or the season visited.
        byte[] legacy = new byte[20];
        "MWL1"u8.CopyTo(legacy);
        int oldDay = DateOnly.FromDateTime(lastMinute.ToOffset(TimeSpan.FromHours(8)).Date).DayNumber;
        for (int i = 0; i < 2; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(legacy.AsSpan(4 + i * 8), 1);
            BinaryPrimitives.WriteInt32LittleEndian(legacy.AsSpan(8 + i * 8), oldDay);
        }
        var migrated = new FriendProfile();
        migrated.Restore(legacy);
        Require(migrated.Praises.Received == 2 && migrated.Visitors.Recent.Count == 0 && !migrated.Visitors.HasUnread,
            "MWL1 upgrade preserves praise totals and the absence of recorded visitor times");
        var visitors = migrated.Visitors;
        visitors.Record(VisitDestination.Summer, lastMinute);
        visitors.Record(VisitDestination.Lele, newDay, FriendVisitors.Praised);
        visitors.Record(VisitDestination.Winter, newDay.AddMinutes(10), FriendVisitors.Praised);
        visitors.Record(VisitDestination.Summer, newDay.AddMinutes(12));
        visitors.Record(VisitDestination.Winter, lastMinute);
        Require(visitors.HasUnread && visitors.Recent.Count == 2 &&
            visitors.Recent[0] == new FriendVisit(VisitDestination.Summer, newDay.AddMinutes(12), FriendVisitors.Praised) &&
            visitors.Recent[1].Destination == VisitDestination.Lele,
            "most recent visit is first, shares actions across Silt's seasons and ignores older arrivals");
        var reopened = new FriendProfile();
        reopened.Restore(migrated.Save());
        Require(reopened.Visitors.HasUnread && reopened.Visitors.Recent.SequenceEqual(visitors.Recent) &&
            reopened.Visitors.MarkRead() && !reopened.Visitors.MarkRead(), "the unread badge can be cleared once after restart");
        var readBack = new FriendProfile();
        readBack.Restore(reopened.Save());
        Require(!readBack.Visitors.HasUnread && readBack.Visitors.Recent.Count == 2, "reading retains the directory");
        readBack.Visitors.Record(VisitDestination.Winter, newDay.AddDays(1));
        Require(readBack.Visitors.HasUnread && readBack.Visitors.Recent[0].Flags == 0,
            "the next day's water-only visitor has no earlier praise badge");
        byte[] invalidVisit = migrated.Save();
        invalidVisit[^10] = 2; // Both records would now refer to Silt.
        cleanProfile.Restore(invalidVisit);
        Require(cleanProfile.Praises.Received == 0 && cleanProfile.Visitors.Recent.Count == 0,
            "a duplicate visitor does not partially restore the file");
        var oldVisitors = visitors.Save();
        byte[] secondFormat = new byte[legacy.Length + oldVisitors.Length];
        legacy.CopyTo(secondFormat, 0);
        "MWL2"u8.CopyTo(secondFormat);
        oldVisitors.CopyTo(secondFormat.AsSpan(legacy.Length));
        var neighbors = new FriendProfile();
        neighbors.Restore(secondFormat);
        Require(neighbors.Praises.Received == 2 && neighbors.Visitors.Recent.SequenceEqual(visitors.Recent),
            "MWL2 keeps both old NPCs and the unread visit list");
        foreach (var destination in Enum.GetValues<VisitDestination>().Where(d => LocalNeighbors.Get(d) != null))
            Require(neighbors.Praises.Give(destination, lastMinute) && !neighbors.Praises.Give(destination, lastMinute) &&
                neighbors.Praises.Count(destination) == 1, "each regular neighbor owns one independent counter and day");
        var ordinary = new FriendProfile();
        ordinary.Restore(neighbors.Save());
        Require(ordinary.Praises.Received == 2 && ordinary.Visitors.Recent.SequenceEqual(visitors.Recent) &&
            !ordinary.Praises.Give(VisitDestination.Neighbor6, lastMinute) &&
            ordinary.Praises.Give(VisitDestination.Neighbor6, newDay) &&
            ordinary.Praises.Count(VisitDestination.Neighbor1) == 1 && ordinary.Praises.Count(VisitDestination.Neighbor6) == 2,
            "cold reload preserves all six neighbors, their next-day limits and the player's own incoming likes");
        var data = new KeyValueUserData(new MemoryRegistry());
        const string path = "manor/praises.bin";
        data.Write(path, secondFormat);
        var save = data.OpenSave<FriendProfile>(path, FriendProfile.Decode);
        save.Write(neighbors.Save());
        Require(save.Read(out var source)?.Save().SequenceEqual(neighbors.Save()) == true &&
            source == SaveSource.Primary, "MWL3 writes retain both the ledger and visitors.");
        data.Write(path, invalidVisit);
        var recovered = save.Read(out source);
        Require(source == SaveSource.Backup && recovered != null && recovered.Praises.Received == 2 &&
            recovered.Visitors.Recent.SequenceEqual(visitors.Recent), "A bad visitor row restores the complete MWL2 backup.");
        save.Write(recovered!.Save());
        Require(data.Enumerate("manor").Any(p => p.StartsWith(path + ".corrupt-", StringComparison.Ordinal)) &&
            data.Read(path + ".bak")!.SequenceEqual(secondFormat), "Repair preserves both the rejected bytes and last valid backup.");
        Console.WriteLine("PASS friend profile, MWL1/MWL2 migration, six ordinary neighbors' daily likes, NPC return visits and MWL3 cold reload.");
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}
