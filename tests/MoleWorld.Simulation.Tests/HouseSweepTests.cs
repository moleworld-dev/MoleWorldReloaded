using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class HouseSweepTests
{
    private static readonly FarmMap Map = new(12, 8, new(4, 4), []);
    private static readonly SweepRoom[] Rooms = [new(21, 4), new(22, 5), new(23, 6)];

    internal static void Run(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now);
        SweepRoom[] candidates = [.. Rooms, new(22, 5), new(20, 3), new(24, 7)];
        var markers = game.BeginNpcHouseSweeps("silt", candidates, now);
        Check(markers.OrderBy(room => room.Id).SequenceEqual(Rooms), "finish states 4/5/6, unique room instances only");
        Check(game.SweepNpcHouse("lele", 21, now) == 0 && game.SweepNpcHouse("silt", 20, now) == 0 &&
            game.Experience == 0, "another owner or an unoffered house cannot pay");
        Check(game.SweepNpcHouse("silt", 22, now) == 20 && game.Experience == 20 &&
            game.SweepNpcHouse("silt", 22, now) == 0, "reward on first touch, same flag pays once");
        var cold = Reload(game, now);
        Check(cold.Experience == 20 && cold.BeginNpcHouseSweeps("silt", Rooms, now).Count == 0 &&
            cold.SweepNpcHouse("silt", 21, now) == 0, "visit bit prevents regenerating even unclaimed rooms after closing");
        int coins = game.Coins, gems = game.CouponCount(100025);
        Check(game.SweepNpcHouse("silt", 21, now) == 10 && game.SweepNpcHouse("silt", 23, now) == 30 &&
            game.Experience == 60 && game.Coins == coins && game.CouponCount(100025) == gems, "other live flags pay at original grade with no coupon");
        Check(game.CanWaterNpcTower("silt", now) && game.BeginNpcHouseSweeps("silt", [new(30, 4)], now).Count == 0,
            "distinct from water tower; changing the season cannot reset the owner bit");
        Check(game.BeginNpcHouseSweeps("lele", [new(22, 4)], now).Count == 1 &&
            game.SweepNpcHouse("lele", 22, now) == 10, "same room ID on a different estate is independent");
        var midnight = new DateTimeOffset(now.ToOffset(TimeSpan.FromHours(8)).Date.AddDays(1), TimeSpan.FromHours(8));
        Check(game.BeginNpcHouseSweeps("silt", Rooms, midnight.AddMilliseconds(-1)).Count == 0 &&
            game.BeginNpcHouseSweeps("silt", Rooms, midnight).Count == 3, "China midnight renews the group");
        Check(game.SweepNpcHouse("silt", 23, midnight) == 30 &&
            game.BeginNpcHouseSweeps("silt", Rooms, now).Count == 0, "clock rollback cannot reopen yesterday");

        var fresh = new FarmGame(Map, now);
        var many = Enumerable.Range(1, 15).Select(id => new SweepRoom(id, 4)).ToArray();
        var manyMarkers = fresh.BeginNpcHouseSweeps("silt", many, now);
        Check(manyMarkers.Distinct().Count() == 3 && manyMarkers.All(many.Contains), "three different selected houses out of fifteen");
        fresh.EndNpcHouseSweeps();
        Check(fresh.SweepNpcHouse("silt", manyMarkers[0].Id, now) == 0 &&
            Reload(fresh, now).BeginNpcHouseSweeps("silt", many.Reverse().ToArray(), now).SequenceEqual(manyMarkers),
            "an untouched visit regenerates the same houses after a restart or enumeration reorder");
        fresh.BeginNpcHouseSweeps("silt", Rooms, now);
        Check(fresh.SweepNpcHouse("silt", 22, midnight) == 0 && fresh.BeginNpcHouseSweeps("silt", Rooms, midnight).Count == 3,
            "previous-day flags expire without reserving the new day");
        Check(fresh.BeginNpcHouseSweeps("unknown", Rooms, midnight).Count == 0 &&
            fresh.SweepNpcHouse("silt", 22, midnight) == 0, "leaving the estate invalidates its active flags");
        Check(fresh.BeginNpcHouseSweeps("lele", [], midnight).Count == 0, "estates without eligible houses have no flags");

        // These estates have identical XP and time; only the two NPC day records differ.
        byte[] SweepOne(string owner)
        {
            var estate = new FarmGame(Map, now);
            estate.BeginNpcHouseSweeps(owner, Rooms, now);
            estate.SweepNpcHouse(owner, 21, now);
            return estate.Save();
        }
        var invalid = SweepOne("lele");
        var other = SweepOne("silt");
        int stamp = invalid.AsSpan(..^4).CommonPrefixLength(other.AsSpan(..^4));
        Check(stamp < invalid.Length - 2 * sizeof(int) - sizeof(uint), "per-NPC visit day found before the checksum");
        BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(stamp), int.MaxValue);
        uint hash = 2166136261;
        foreach (byte b in invalid.AsSpan(0, invalid.Length - 4)) hash = unchecked((hash ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(invalid.AsSpan(invalid.Length - 4), hash);
        Check(!FarmGame.TryLoad(Map, invalid, now, out _), "future per-friend stamp rejected despite valid checksum");
        Console.WriteLine("House sweep passed. Covered three distinct completed homes, all three XP grades and immediate payment, remaining flags in one visit, no same-day re-entry or restart payout, NPC/season identities, day boundary and rollback, no 4.7 coupon, cold reload.");
    }

    private static FarmGame Reload(FarmGame game, DateTimeOffset now) => FarmGame.TryLoad(Map, game.Save(), now, out var restored)
        ? restored : throw new InvalidOperationException("house sweep cold load");

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
