using MoleWorld.Client.Regions;

internal static class GoldenIslandOnlineTests
{
    internal static void Run(IslandMap map)
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        long now = 1_800_000_000;
        GoldenIslandGame New(string? save = null, string? guest = null) =>
            new(map, save, 15_000_000, () => now, visitorEstate: guest);
        var low = new GoldenIslandGame(map, null, clock: () => now);
        low.AdvanceOnlineTime(86400);
        Check(low.ClubLevel == 3 && !low.CanUseOnlineRewards && !low.OnlineRewardReady &&
            !low.ClaimOnlineReward(701), "VIP 3 cannot start the island timer");

        foreach (int fps in new[] { 30, 60, 75, 120, 144, 165 })
        {
            var clocked = New();
            for (int frame = 1; frame < 300 * fps; frame++) clocked.AdvanceOnlineTime(1d / fps);
            Check(!clocked.OnlineRewardReady && clocked.OnlineSecondsLeft == 1, $"last frame at {fps} Hz");
            clocked.AdvanceOnlineTime(1d / fps);
            Check(clocked.OnlineRewardReady && clocked.OnlineSecondsLeft == 0, $"exact boundary at {fps} Hz");
        }

        var game = New();
        Check(game.CanUseOnlineRewards && !game.ExportSave().Contains("OnlineReward"), "No receipt on entry");
        game.AdvanceOnlineTime(-3);
        game.AdvanceOnlineTime(double.NaN);
        game.AdvanceOnlineTime(double.PositiveInfinity);
        game.AdvanceOnlineTime(299.25);
        now += 5 * 86400;
        game.AdvanceTimers(now);
        Check(game.OnlineSecondsLeft == 1 && !game.ClaimOnlineReward(702), "Wall time and early clicks do not mature a gift");
        Check(New(game.ExportSave()).OnlineSecondsLeft == 300, "Leaving the island clears only unearned time");
        game.AdvanceOnlineTime(.75);
        Check(game.OnlineRewardReady && game.OnlineLevel == 1 && game.OnlineCards().SequenceEqual([701,702]), "First board");
        var guest = New(game.ExportSave(), "other");
        guest.AdvanceOnlineTime(3600);
        Check(!guest.CanUseOnlineRewards && !guest.ClaimOnlineReward(701), "A visitor cannot take a host's reward");
        int coins = game.State.Coins, xp = game.State.Experience;
        Check(game.ClaimOnlineReward(702) && !game.ClaimOnlineReward(702) && !game.ClaimOnlineReward(704) &&
            game.State.Experience == xp + 100 && game.State.Coins == coins, "One click pays one gift");
        game.AdvanceOnlineTime(7200);
        game = New(game.ExportSave());
        Check(game.OnlineCards().SequenceEqual([701]) && game.OnlineCount(702) == 0 &&
            game.OnlineSecondsLeft == 0 && !game.ClaimOnlineReward(702), "A partially claimed receipt survives restart");
        Check(game.ClaimOnlineReward(701) && game.State.Coins == coins + 200 && game.OnlineLevel == 2 &&
            game.OnlineSecondsLeft == 600 && !game.OnlineRewardReady && !game.ClaimOnlineReward(701), "No backlog");
        for (int level = 2; level <= 10; level++)
        {
            game.AdvanceOnlineTime(86400);
            Check(game.OnlineRewardReady && game.OnlineLevel == level, $"Earn tier {level}");
            foreach (var id in game.OnlineCards())
            {
                int Balance() => id switch
                {
                    701 => game.State.Coins, 702 => game.State.Experience, 703 => game.State.Popularity,
                    704 => game.State.Potatoes, _ => throw new InvalidOperationException("Unsupported gift")
                };
                int expected = Balance() + game.OnlineCount(id);
                Check(game.ClaimOnlineReward(id) && !game.ClaimOnlineReward(id) && Balance() == expected, $"Tier {level} gift {id}");
            }
        }
        Check(game.OnlineLevel == 1 && game.OnlineSecondsLeft == 300 && !game.OnlineRewardReady, "Tier ten wraps to one");
        game.State.OnlineReward = new(1, [702, 702, 704, -8]);
        game = New(game.ExportSave());
        Check(game.OnlineCards().SequenceEqual([702]) && game.ClaimOnlineReward(702) && !game.OnlineRewardReady, "Invalid or duplicate gifts are discarded");
        game.State.OnlineReward = new(0, [701]);
        Check(!New(game.ExportSave()).OnlineRewardReady, "Invalid receipt level");
        Console.WriteLine("Golden Island online rewards verified across 10 tiers, partial saves, clock changes and visits.");
    }
}
