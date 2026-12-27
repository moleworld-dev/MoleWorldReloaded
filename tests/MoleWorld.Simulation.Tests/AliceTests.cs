using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class AliceTests
{
    private const int Appendix = 54;
    private static readonly FarmMap Map = new(64, 48, new(0, 3), []);
    private static void Check(bool pass, string reason)
    {
        if (!pass) throw new InvalidOperationException("Alice: " + reason);
    }

    internal static byte[] WithChecksum(byte[] bytes)
    {
        uint checksum = 2166136261;
        foreach (byte b in bytes.AsSpan(..^4)) checksum = unchecked((checksum ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(^4), checksum);
        return bytes;
    }

    private static FarmGame Reload(byte[] bytes, DateTimeOffset now)
    {
        Check(FarmGame.TryLoad(Map, bytes, now, out var game), "read complete estate");
        return game;
    }

    // Simulate a response containing an existing six-face inventory. All play after
    // loading it goes through the same entry points used by the client.
    private static FarmGame Stocked(DateTimeOffset now, int fragments = 0)
    {
        // Keep the treasure's 300 XP clear of a level-up that awards extra shells.
        var game = LivestockTests.FundedProfile(Map, now, xp: 109_850);
        game.OpenAlice(now, new Random(12));
        var bytes = game.Save();
        var trailer = bytes.AsSpan(^(Appendix + 4)..^4);
        for (int i = 0; i < 6; i++) BinaryPrimitives.WriteInt32LittleEndian(trailer[(4 * i)..], 30);
        BinaryPrimitives.WriteInt32LittleEndian(trailer[48..], fragments);
        return Reload(WithChecksum(bytes), now);
    }

    public static void Run(DateTimeOffset now)
    {
        var old = LivestockTests.FundedProfile(Map, now, xp: 109_850);
        old.SetGoldenIslandSave("""{"Coins":10}""");
        var previous = old.Save();
        previous[4] = 45;
        var game = Reload(WithChecksum(previous), now);
        Check(game.NeedsSaveAfterLoad && !game.AliceStarted && game.GoldenIslandSave == old.GoldenIslandSave,
            "v45 carries island save without requiring Alice");
        game.OpenAlice(now);
        int TotalDice() => Enumerable.Range(1, 6).Sum(game.AliceDice);
        Check(TotalDice() == 0 && !game.MoveAlice(0, now) && !game.MoveAlice(6, now) &&
            !game.RecycleAliceDice(1) && !game.ExchangeAliceFragments(0), "unfunded commands");
        Check(game.BeginDivine(now) && game.ClaimDivine() && !game.ClaimDivine() && TotalDice() == 1,
            "one die on receipt, none on duplicate");
        Check(game.ClaimLeleGift(now) && !game.ClaimLeleGift(now) && TotalDice() == 2, "daily package gives one die");
        game = Reload(game.Save(), now);
        Check(TotalDice() == 2 && game.GoldenIslandSave == old.GoldenIslandSave, "dice survive alongside an island");
        Check(AliceBoard.Route.Count == 51 && AliceBoard.Route[0] == new AliceCell(52, 66) &&
            AliceBoard.Route[^1] == new AliceCell(65, 55), "original endpoints");
        game = Stocked(now);
        var spots = Enumerable.Range(0, 4).Select(game.AliceChest).ToArray();
        Check(spots.Distinct().Count() == 4 && spots.All(x => x is > 0 and < 50), "different chest cells");
        Check(game.MoveAlice(2, now), "advance by the selected die");
        game = Reload(game.Save(), now.AddMinutes(40).AddMilliseconds(-1));
        Check(!game.AliceCaught && game.AliceQueen == 1 && game.AlicePosition == 2, "one millisecond before capture");
        game = Reload(game.Save(), now.AddMinutes(40));
        Check(game.AliceCaught && game.AliceQueen == 2 && game.AlicePosition == 0 &&
            !game.MoveAlice(1, now) && game.ConfirmAliceNotice() && !game.ConfirmAliceNotice(), "queen captures once");
        game.Update(0, now.AddMinutes(60));
        Check(game.AliceQueen == 3, "queen continues past the capture");
        game.Update(0, now.AddDays(60));
        Check(game.AlicePatrolDeadline == 0 && game.AliceQueen == 0, "queen stops when idle after long absence");

        game = Stocked(now);
        foreach (int i in Enumerable.Range(1, 9))
        {
            Check(game.MoveAlice(6, now), $"move {i}");
            if (game.AliceTreasure != null) Check(game.ClaimAliceTreasure(), "collect a chest");
            if (i != 5) continue;
            long end = game.AliceRestDeadline;
            Check(game.AlicePosition == 30 && game.AliceRestLeft(now) == 28800 &&
                !game.MoveAlice(6, now) && !game.SpeedAliceRest(end, now), "fifth move starts eight hours of rest");
            int petals = game.CouponCount(100001);
            game.AddCoupons(100001, 8);
            for (int n = 0; n < 4; n++)
            {
                long deadline = game.AliceRestDeadline;
                Check(game.SpeedAliceRest(deadline, now) && !game.SpeedAliceRest(deadline, now) &&
                    game.AliceRestLeft(now) == (3 - n) * 7200, "two petals remove two hours once");
            }
            Check(game.CouponCount(100001) == petals && game.AliceMoves == 0, "four reductions resume movement");
        }
        Check(game.AliceWon && game.AliceFragments == 1 && game.AlicePosition == 0 && game.ConfirmAliceNotice(),
            "passing the finish earns one fragment");
        for (int i = 0; i < AliceBoard.Treasure.Count; i++)
        {
            var bytes = Stocked(now).Save();
            bytes[^(Appendix + 4 - 31)] = 1; // First chest has been opened.
            bytes[^5] = (byte)i;
            var source = Reload(WithChecksum(bytes), now);
            var pending = Reload(source.Save(), now);
            Check(pending.AliceChest(0) == 0 && pending.AliceTreasure == AliceBoard.Treasure[i] &&
                pending.ClaimAliceTreasure() && !pending.ClaimAliceTreasure(), $"persist treasure {i}");
            foreach (var prize in AliceBoard.Treasure[i])
                Check(Balance(pending, prize.Id) - Balance(source, prize.Id) == prize.Count, $"treasure {i} item {prize.Id}");
        }
        for (int face = 1; face <= 6; face++)
        {
            var offer = AliceBoard.Recycle[face - 1];
            game = Stocked(now);
            int before = Balance(game, offer.Id);
            Check(game.RecycleAliceDice(face) && game.AliceDice(face) == 30 - offer.Cost &&
                Balance(game, offer.Id) == before + offer.Count, $"recycle face {face}");
        }
        game = Stocked(now, 4);
        Check(game.ExchangeAliceFragments(0) && game.AliceHasHeart && !game.ExchangeAliceFragments(0) &&
            game.AliceFragments == 2 && Reload(game.Save(), now).AliceHasHeart, "unique heart");
        for (int index = 1; index < AliceBoard.Rewards.Count; index++)
        {
            var offer = AliceBoard.Rewards[index];
            game = Stocked(now, offer.Cost);
            int shells = game.BonusCurrency;
            Check(game.ExchangeAliceFragments(index) && !game.PlaceConstruction(new(-1, 0), now) &&
                game.AliceFragments == offer.Cost, "invalid site is free");
            game.CancelAlicePlacement();
            Check(game.ExchangeAliceFragments(index), "reopen after cancellation");
            game = Reload(game.Save(), now);
            Tile site = new(16, 20);
            Check(game.AlicePendingItem == 0 && game.AliceFragments == offer.Cost && game.ExchangeAliceFragments(index) &&
                game.CanPreviewPlacement(null, site, offer.Id, false, false) && game.PlaceConstruction(site, now) &&
                game.AliceFragments == 0 && game.BonusCurrency == shells &&
                Reload(game.Save(), now).GetStructureId(site) == offer.Id, $"exchange item {offer.Id} only on placement");
        }
        var damaged = Stocked(now).Save();
        damaged[^(Appendix + 4 - 28)] = 51;
        Check(!FarmGame.TryLoad(Map, WithChecksum(damaged), now, out _), "reject positions outside the board");
        Console.WriteLine("Alice passed: 51 cells, chase, rest, 30 chests, 8 exchanges, 6 dice, receipts and v45 migration.");
    }

    private static int Balance(FarmGame game, int id) => id switch
    {
        701 => game.Coins, 702 => game.Experience, 704 => game.BonusCurrency, 705 => game.RewardTickets,
        >= 719 and <= 724 => game.AliceDice(id - 718),
        _ => game.CouponCount(id)
    };
}
