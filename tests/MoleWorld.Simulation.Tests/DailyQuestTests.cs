using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class DailyQuestTests
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(8));
        Tile site = new(5, 3);
        var map = new FarmMap(9, 7, new(3, 3), [site]);
        var game = FarmGame.CreateEstate(map, now, [new(site, FarmGame.LandId, 0, 4, 0)]);
        game.OpenDaily(now);
        Check(game.DailyQueue.Order().SequenceEqual(new[] { 23, 29 }), "playable level-one board");
        Check(game.SignDaily(now) && !game.SignDaily(now) && game.Footprints == 1, "single daily stamp");
        Check(FarmGame.TryLoad(map, game.Save(), now.AddDays(-1), out var rollback) &&
            !rollback.SignDaily(now.AddDays(-1)) && rollback.Footprints == 1, "stamp survives clock rollback");
        foreach (int id in game.DailyQueue.ToArray())
        {
            if (id == 29) game.RecordDailyVisit("silt");
            Check(game.DailyProgress == 0 && game.AcceptDailyQuest(id, now) && !game.AcceptDailyQuest(id, now),
                "actions before acceptance do not count");
            if (id == 29)
            {
                game.RecordDailyVisit("unknown");
                Check(!game.CanClaimDailyQuest, "unknown social destination");
                game.RecordDailyVisit("silt");
                game.RecordDailyVisit("silt");
                Check(game.DailyProgress == 1, "single real visit");
            }
            else
            {
                Check(game.DailyWorkingResidents == 1 && game.AvailableResidentCount == 2 &&
                    !game.IsWorking && game.ActiveQuestId == 1, "daily dispatch has an independent reservation");
                now = now.AddSeconds(299);
                Check(FarmGame.TryLoad(map, game.Save(), now, out var loaded), "restore daily job");
                game = loaded;
                Check(!game.CanClaimDailyQuest && game.DailyWorkRemaining == 1, "work has not returned early");
                game.Update(0, now = now.AddSeconds(1));
                Check(game.DailyWorkingResidents == 0 && game.AvailableResidentCount == 3, "residents returned before payout");
            }
            int xp = game.Experience;
            Check(game.ClaimDailyQuest(id, now) && !game.ClaimDailyQuest(id, now) && game.Experience == xp + 100,
                "each original payout exactly once");
        }
        Check(game.CurrentDailyQuest is null && game.DailyQueue.Count == 2 && game.ActiveQuestId == 1,
            "finished board does not refresh early or claim a main quest");

        // Level two brings potato commissions into the eligible server-replacement rotation.
        for (int i = 0; i < 40; i++)
        {
            now = now.AddDays(1);
            game.OpenDaily(now);
            if (game.DailyQueue.Contains(17)) break;
        }
        Check(game.DailyQueue.Contains(17), "harvest commission rotates in");
        while (game.CurrentDailyQuest is { Id: not 17 } other)
            Check(game.SkipDailyQuest(other.Id, now), "skip without payout");
        Check(game.AcceptDailyQuest(17, now) && game.SelectPlant(FarmGame.PotatoId), "accept potato harvest");
        for (int n = 1; n <= 5; n++)
        {
            Check(game.Click(site, now), "plant potato");
            game.Update(60, now);
            Check(game.DailyProgress == n - 1, "planting alone cannot satisfy a harvest");
            int grow = ManorCatalog.Default.FindItem(FarmGame.PotatoId)!.BuildSeconds;
            game.Update(0, now = now.AddSeconds(grow));
            Check(game.Click(site, now), "harvest mature potato");
            game.Update(60, now);
            Check(game.DailyProgress == n, "real harvest event");
        }
        int coins = game.Coins, shells = game.BonusCurrency;
        Check(game.ClaimDailyQuest(17, now) && game.Coins == coins + 150 && game.BonusCurrency == shells,
            "daily rew_potato pays ordinary gold");

        RunSignCalendar();
        RunDailyWork();
    }

    internal static void RunDailyWork()
    {
        var map = new FarmMap(9, 7, new(3, 3), [new(5, 3)]);
        var noon = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(8));
        FarmGame Offer(DateTimeOffset time)
        {
            var farm = new FarmGame(map, time);
            farm.OpenDaily(time);
            while (farm.CurrentDailyQuest is { Id: not 23 } other)
                Check(farm.SkipDailyQuest(other.Id, time), "Reach the five-minute dispatch.");
            Check(farm.CurrentDailyQuest is { Id: 23, Quantity: 300 }, "The opening board offers the five-minute dispatch.");
            return farm;
        }
        var game = Offer(noon);
        List<int> changes = [];
        game.QuestWorkersChanged += changes.Add;
        int idle = game.AvailableResidentCount, coins = game.Coins, xp = game.Experience;
        Check(game.AcceptDailyQuest(23, noon) && game.AvailableResidentCount == idle - 1, "Dispatch reserves one resident.");
        var quote = game.DailyWork!.Value;
        Check(quote.Shells == 1 && !game.SpeedDailyWork(quote, noon) && !game.CanClaimDailyQuest,
            "The correct price is required before releasing residents.");
        game.ApplyIslandAccountChange(0, 3, 0);
        Check(!game.SpeedDailyWork(quote with { QuestId = 24 }, noon) &&
            !game.SpeedDailyWork(quote with { Day = quote.Day - 1 }, noon) &&
            !game.SpeedDailyWork(quote with { ReadyAtMilliseconds = quote.ReadyAtMilliseconds + 1 }, noon) &&
            game.BonusCurrency == 3, "Stale work confirmations cannot be used for a different dispatch.");
        var pending = game.Save();
        Check(game.SpeedDailyWork(quote, noon) && !game.SpeedDailyWork(quote, noon) && game.BonusCurrency == 2 &&
            game.AvailableResidentCount == idle && game.CanClaimDailyQuest && game.Experience == xp &&
            game.Coins == coins, "Speeding a dispatch returns residents before paying the quest.");
        Check(FarmGame.TryLoad(map, game.Save(), noon.AddSeconds(1), out var done) &&
            done.DailyWork == null && done.DailyWorkingResidents == 0 && done.BonusCurrency == 2 &&
            done.ClaimDailyQuest(23, noon.AddSeconds(1)) && !done.ClaimDailyQuest(23, noon.AddSeconds(1)) &&
            done.Experience == xp + 100, "A paid dispatch remains claimable once after reopening.");
        Check(FarmGame.TryLoad(map, pending, noon.AddSeconds(299), out var natural) &&
            !natural.SpeedDailyWork(quote, noon.AddSeconds(300)) && natural.CanClaimDailyQuest &&
            natural.BonusCurrency == 3 && natural.AvailableResidentCount == idle, "Natural expiry wins a race with confirmation.");
        Check(changes.SequenceEqual([-1, 1]), "A confirmed recall updates the crowd exactly once.");
        var skipped = Offer(noon);
        changes.Clear();
        skipped.QuestWorkersChanged += changes.Add;
        Check(skipped.AcceptDailyQuest(23, noon) && skipped.SkipDailyQuest(23, noon) &&
            changes.SequenceEqual([-1, 1]) && skipped.AvailableResidentCount == idle, "Skipping releases the previous job's workers.");
        var lastFive = noon.AddHours(12).AddMinutes(-5);
        var late = Offer(lastFive);
        Check(late.DailyTimeLeft == 300 && !late.AcceptDailyQuest(23, lastFive) && !late.DailyQuestAccepted &&
            late.AvailableResidentCount == idle, "Do not start a job that ends exactly at midnight.");
        var earlier = Offer(lastFive.AddSeconds(-1));
        changes.Clear();
        earlier.QuestWorkersChanged += changes.Add;
        Check(earlier.AcceptDailyQuest(23, lastFive.AddSeconds(-1)), "One extra second is enough to dispatch.");
        earlier.OpenDaily(noon.AddHours(12));
        Check(changes.SequenceEqual([-1, 1]) && earlier.AvailableResidentCount == idle,
            "A day boundary returns workers even when the old board expires between frames.");
    }

    internal static void RunSignCalendar()
    {
        var map = new FarmMap(9, 7, new(3, 3), [new(5, 3)]);
        var now = new DateTimeOffset(2026, 2, 1, 23, 59, 59, TimeSpan.FromHours(8));
        var calendar = new FarmGame(map, now);
        calendar.ApplyIslandAccountChange(0, 1000, 0);
        Check(calendar.SignDaily(now) && !calendar.SignDaily(now) && calendar.BonusCurrency == 1000 && calendar.Footprints == 1,
            "one real sign-in pays one footprint and preserves an existing shell balance");
        Check(FarmGame.TryLoad(map, calendar.Save(), now, out var resumed) && !resumed.SignDaily(now.AddDays(-1)) &&
            !resumed.SignDaily(now) && resumed.BonusCurrency == 1000, "reopen and clock rollback cannot repeat the payout");
        calendar = resumed;
        now = now.AddSeconds(1);
        Check(calendar.SignDaily(now) && calendar.Footprints == 2 && calendar.BonusCurrency == 1000, "another stamp at midnight UTC+8");
        for (int d = 4; d <= 28; d++)
        {
            now = new DateTimeOffset(2026, 2, d, 12, 0, 0, TimeSpan.FromHours(8));
            Check(calendar.SignDaily(now), "current calendar day");
        }
        Check(!calendar.CanClaimFullMonth && calendar.PatchCost == 200 && calendar.PatchDailySign(now, 3) &&
            !calendar.PatchDailySign(now, 3) && calendar.PatchCost == 400 && calendar.Coins == 100, "paid calendar patch");
        Check(calendar.Footprints == 28 && calendar.ClaimFullMonth(now) && !calendar.ClaimFullMonth(now) &&
            calendar.Footprints == 38 && calendar.BonusCurrency == 1000, "patch and full-month bonus award footprints only");
        byte[] saved = calendar.Save();
        Check(FarmGame.TryLoad(map, saved, now.AddDays(1), out var march) && march.Footprints == 38 &&
            !march.IsDateSigned(1) && march.PatchCost == 200 && march.SignDaily(now.AddDays(1)) &&
            march.Footprints == 39 && march.BonusCurrency == 1000, "new-month reset preserves shells and footprints");
        byte[] shortened = new byte[saved.Length - 3];
        saved.AsSpan(0, shortened.Length - 4).CopyTo(shortened);
        uint checksum = 2166136261;
        foreach (byte b in shortened.AsSpan(0, shortened.Length - 4)) checksum = unchecked((checksum ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(shortened.AsSpan(shortened.Length - 4), checksum);
        Check(!FarmGame.TryLoad(map, shortened, now, out _), "short daily state with a valid outer checksum");
    }

    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidOperationException("Daily manor: " + name);
    }
}
