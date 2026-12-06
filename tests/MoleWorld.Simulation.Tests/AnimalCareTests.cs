using System.Buffers.Binary;
using System.Text;
using MoleWorld.Simulation;

internal static class AnimalCareTests
{
    private static readonly FarmMap Map = new(12, 8, new(4, 4), []);
    private static readonly CareAnimal[] Summer = [
        new(1,10001), new(2,10002), new(3,10005), new(4,10006),
        new(5,14159), new(6,14164), new(7,14164)
    ];
    private static readonly SweepRoom[] Rooms = [new(1, 4), new(2, 5)];

    internal static void Run(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now);
        foreach (var invalid in new[] { "silt", "lele", "neighbor0", "neighbor7", "Neighbor1", "" })
            Check(!game.AddNeighborFriend(invalid) && game.BeginFriendAnimalCare(invalid, Summer, now).Count == 0, "ordinary friend identity");
        Check(game.BeginFriendAnimalCare("neighbor1", Summer, now).Count == 0 &&
            game.BeginNpcHouseSweeps("neighbor1", Rooms, now).Count == 0, "stranger cannot care for animals or houses");
        Check(game.AddNeighborFriend("neighbor1") && game.AddNeighborFriend("neighbor6") &&
            !game.AddNeighborFriend("neighbor1"), "add first and sixth neighbor once");
        var selection = game.BeginFriendAnimalCare("neighbor1", [.. Summer, Summer[5], new(55, 14955)], now);
        Check(selection.SequenceEqual(new[] { Summer[5], Summer[6], Summer[4] }), "two distinct cow instances before the cat");
        Check(game.BeginNpcHouseSweeps("neighbor1", Rooms, now).Count == 2, "house flags coexist with soap flags");
        Check(game.CareFriendAnimal("neighbor6", 6, now) == 0 && game.CareFriendAnimal("neighbor1", 1, now) == 0,
            "a different owner or an unoffered target cannot pay");
        Check(game.CareFriendAnimal("neighbor1", 6, now) == 200 && game.CareFriendAnimal("neighbor1", 6, now) == 0 &&
            game.Experience == 200, "touch pays once before the bath finishes");
        var restart = Reload(game, now);
        Check(restart.IsNeighborFriend("neighbor1") && restart.BeginFriendAnimalCare("neighbor1", Summer, now).Count == 0 &&
            restart.CareFriendAnimal("neighbor1", 7, now) == 0, "cold re-entry does not regenerate remaining soap");
        Check(game.CareFriendAnimal("neighbor1", 7, now) == 200 && game.CareFriendAnimal("neighbor1", 5, now) == 100 &&
            game.Experience == 500 && game.SweepNpcHouse("neighbor1", 1, now) == 10, "same session retains the other animals and houses");
        Check(game.BeginNpcHouseSweeps("neighbor1", Rooms, now).Count == 0 &&
            game.BeginNpcHouseSweeps("neighbor6", Rooms, now).Count == 2 && game.SweepNpcHouse("neighbor6", 1, now) == 10 &&
            game.BeginFriendAnimalCare("neighbor6", Summer, now).Count == 3, "sweep and care use independent owner receipts");
        game.EndFriendAnimalCare();
        Check(game.CareFriendAnimal("neighbor6", 6, now) == 0 && game.BeginFriendAnimalCare("neighbor6", [], now).Count == 0 &&
            game.BeginFriendAnimalCare("neighbor6", Summer, now).Count == 3, "leaving and empty estates never reserve a wash");
        var tomorrow = new DateTimeOffset(now.ToOffset(TimeSpan.FromHours(8)).Date.AddDays(1), TimeSpan.FromHours(8));
        Check(game.CareFriendAnimal("neighbor6", 6, tomorrow) == 0 && game.BeginFriendAnimalCare("neighbor1", Summer, tomorrow).Count == 3 &&
            game.CareFriendAnimal("neighbor1", 6, tomorrow) == 200 && game.BeginFriendAnimalCare("neighbor1", Summer, now).Count == 0,
            "local midnight invalidates old live flags; rolling time back cannot reopen the earlier day");

        (int Id, int Xp)[] order = [(14157,200), (14164,200), (14159,100), (14137,200), (14126,100), (10006,75),
            (10005,50), (10004,25), (10002,25), (10003,15), (10001,15)];
        for (int i = 0; i < order.Length; i++)
        {
            var each = new FarmGame(Map, now);
            each.AddNeighborFriend("neighbor1");
            var input = order.Skip(i).Reverse().Select(p => new CareAnimal(p.Id, p.Id)).ToArray();
            var got = each.BeginFriendAnimalCare("neighbor1", input, now);
            Check(got.Select(a => a.ObjectId).SequenceEqual(order.Skip(i).Take(3).Select(p => p.Id)) &&
                each.CareFriendAnimal("neighbor1", order[i].Id, now) == order[i].Xp && each.Experience == order[i].Xp,
                "native candidate order and fixed XP for " + order[i].Id);
        }
        CheckVisitQuests(now);
        CheckRemovedFriend(now);
        CheckSaveCompatibility();
        Console.WriteLine("Animal care passed: 11 species, three live flags, six friend identities, house independence, six visit quests, day rollover and current saves.");
    }

    private static void CheckVisitQuests(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now);
        game.ApplyIslandAccountChange(0, 0, 1_000_000);
        HashSet<int> checkedJobs = [];
        for (int day = 0; day < 1500 && checkedJobs.Count != 6; day++, now = now.AddDays(1))
        {
            game.OpenDaily(now);
            while (game.CurrentDailyQuest is {} quest && (quest.Action != "visit" || checkedJobs.Contains(quest.Id)))
                game.SkipDailyQuest(quest.Id, now);
            if (game.CurrentDailyQuest is not { Action: "visit" } job) continue;
            game.RecordDailyVisit("neighbor1");
            Check(game.DailyProgress == 0 && game.AcceptDailyQuest(job.Id, now), "visit before acceptance is ignored");
            game.RecordDailyVisit("lele");
            game.RecordDailyVisit("neighbor7");
            Check(game.DailyProgress == 0, "unqualified visits ignored");
            string first = job.Goal == 1 ? "silt" : "neighbor1";
            game.RecordDailyVisit(first);
            game = Reload(game, now);
            if (first == "neighbor1")
            {
                game.AddNeighborFriend(first);
                Check(game.RemoveNeighborFriend(first), "remove a previously visited friend");
                game = Reload(game, now);
                game.RecordDailyVisit(first);
                Check(game.AddNeighborFriend(first), "restore a visited friend");
            }
            game.RecordDailyVisit(first);
            Check(game.DailyProgress == 1, "stranger preview, added friend and reload retain the same user ID");
            if (job.Goal > 1)
                for (int i = 2; i <= job.Goal; i++)
                {
                    string owner = i == 2 && job.Goal < 6 ? "silt" : "neighbor" + i;
                    game.RecordDailyVisit(owner);
                    game.RecordDailyVisit(owner);
                    Check(game.DailyProgress == i, "each new friend counts once");
                }
            Check(game.CanClaimDailyQuest && game.ClaimDailyQuest(job.Id, now) && !game.ClaimDailyQuest(job.Id, now),
                "claim visit quest " + job.Id);
            checkedJobs.Add(job.Id);
        }
        Check(checkedJobs.SetEquals([29,30,31,32,33,34]), "all native recommendation visit jobs become playable");
    }

    private static void CheckRemovedFriend(DateTimeOffset now)
    {
        var game = new FarmGame(Map, now);
        game.AddNeighborFriend("neighbor1");
        game.AddNeighborFriend("neighbor2");
        game.BeginFriendAnimalCare("neighbor1", Summer, now);
        game.BeginNpcHouseSweeps("neighbor1", Rooms, now);
        Check(game.RemoveNeighborFriend("neighbor2") && game.CareFriendAnimal("neighbor1", 6, now) == 200 &&
            game.SweepNpcHouse("neighbor1", 1, now) == 10, "deleting a different contact preserves live flags");
        Check(game.RemoveNeighborFriend("neighbor1") && !game.RemoveNeighborFriend("neighbor1") &&
            !game.RemoveNeighborFriend("lele") && !game.IsNeighborFriend("neighbor1"), "delete only actual ordinary contacts");
        Check(game.AddNeighborFriend("neighbor1") && game.CareFriendAnimal("neighbor1", 7, now) == 0 &&
            game.SweepNpcHouse("neighbor1", 2, now) == 0, "immediate re-add cannot revive earlier live flags");
        game.RemoveNeighborFriend("neighbor1");
        game = Reload(game, now);
        Check(!game.IsNeighborFriend("neighbor1") && game.Experience == 210 && game.AddNeighborFriend("neighbor1") &&
            game.BeginFriendAnimalCare("neighbor1", Summer, now).Count == 0 &&
            game.BeginNpcHouseSweeps("neighbor1", Rooms, now).Count == 0, "saved receipts outlive deletion and re-addition");
        Check(game.BeginFriendAnimalCare("neighbor1", Summer, now.AddDays(1)).Count == 3 &&
            game.BeginNpcHouseSweeps("neighbor1", Rooms, now.AddDays(1)).Count == 2, "contact can help on the next day");
    }

    private static void CheckSaveCompatibility()
    {
        var now = DateTimeOffset.FromUnixTimeMilliseconds(1_796_146_176_000);
        const string island = "{\"name\":\"海岛🌱\"}";
        var game = new FarmGame(Map, now);
        game.SetGoldenIslandSave(island);
        game.ApplyIslandAccountChange(0, 0, 1_000_000);
        for (int day = 0; day < 1500; day++, now = now.AddDays(1))
        {
            game.OpenDaily(now);
            while (game.CurrentDailyQuest is {} quest && quest.Id != 29) game.SkipDailyQuest(quest.Id, now);
            if (game.CurrentDailyQuest?.Id == 29) break;
        }
        Check(game.AcceptDailyQuest(29, now), "accept the original visit job");
        game.RecordDailyVisit("neighbor6");
        Check(game.CanClaimDailyQuest, "finish the visit before saving");
        game.AddNeighborFriend("neighbor6");
        game.BeginFriendAnimalCare("neighbor6", Summer, now);
        game.CareFriendAnimal("neighbor6", 6, now);
        game.BeginNpcHouseSweeps("neighbor6", Rooms, now);
        game.SweepNpcHouse("neighbor6", 2, now);
        var bytes = game.Save();
        Check(FarmGame.TryLoad(Map, bytes, now, out var cold) && cold.IsNeighborFriend("neighbor6") &&
            cold.GoldenIslandSave == island && cold.CanClaimDailyQuest && cold.ClaimDailyQuest(29, now) &&
            cold.BeginFriendAnimalCare("neighbor6", Summer, now).Count == 0 &&
            cold.BeginNpcHouseSweeps("neighbor6", Rooms, now).Count == 0, "the current save keeps visits, friendship, a daily quest and its island");
        const int visitBytes = 2 * sizeof(int) + 4 * sizeof(byte);
        const int tutorialAndGiftBytes = sizeof(long) + sizeof(byte) + sizeof(int);
        int block = bytes.Length - sizeof(uint) - Encoding.UTF8.GetByteCount(island) - sizeof(int) -
            tutorialAndGiftBytes - visitBytes;
        foreach (int field in new[] { 0, 4, 5, 6, 10, 11 })
        {
            byte[] malformed = bytes.ToArray();
            malformed[block + field] = 0x80;
            uint hash = 2166136261;
            foreach (byte b in malformed.AsSpan(0, malformed.Length - 4)) hash = unchecked((hash ^ b) * 16777619);
            BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(^4), hash);
            Check(!FarmGame.TryLoad(Map, malformed, now, out _), $"invalid visit record byte {field} declined even with a valid checksum");
        }
    }

    private static FarmGame Reload(FarmGame game, DateTimeOffset now) => FarmGame.TryLoad(Map, game.Save(), now, out var loaded)
        ? loaded : throw new InvalidOperationException("friend visit reload failed");
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }
}
