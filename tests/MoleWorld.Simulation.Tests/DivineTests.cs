using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class DivineTests
{
    private sealed class Roll(int value) : Random
    {
        public override int Next(int maxValue) => value;
    }

    internal static void Run(FarmMap map, DateTimeOffset now)
    {
        int[] missWeights = [0, 25, 35, 40, 30];
        for (int round = 1; round <= FarmGame.DivineMaxRounds; round++)
        {
            int misses = 0;
            for (int roll = 0; roll < 100; roll++)
            {
                var sample = ReachRound(map, now, round, new Roll(roll));
                if (sample.DivineBlocked) misses++;
                else if (sample.DivineRewardId > 1000)
                    Check(ManorCatalog.Default.FindItem(sample.DivineRewardId) is { IsStructure: true }, "decoration is available in the single-player catalog");
            }
            Check(misses == missWeights[round - 1], $"round {round} miss weights");
        }

        var game = ReachRound(map, now, 4, new Roll(40));
        Check(game.DivineBlocked && game.DivineRetryCost == 3 && !game.ContinueDivine() &&
            !game.ClaimDivine() && game.DivineRewards.Count == 3, "miss blocks unguarded advance and claim");
        var before = game.DivineRewards.ToArray();
        int shells = game.BonusCurrency;
        Check(game.RetryDivine(new Roll(94)) && !game.DivineBlocked && game.DivineRound == 4 &&
            game.DivineRewards.Take(3).SequenceEqual(before) && game.BonusCurrency == shells - 3, "retry charges once and keeps the same round");
        Check(game.ContinueDivine(new Roll(50)) && game.DivineBlocked && game.DivineRetryCost == 4 &&
            game.ChooseDivineConsolation(new Roll(3)) && game.DivineConsolation is { Id: 705, Count: 1 } &&
            !game.ChooseDivineConsolation() && !game.RetryDivine(), "choosing one earlier prize prevents a second roll or choice");
        Check(FarmGame.TryLoad(map, game.Save(), now, out var reloaded) && reloaded.DivineBlocked &&
            reloaded.DivineConsolation == game.DivineConsolation, "the exact consolation survives reload");
        Check(reloaded.ClaimDivine() && reloaded.RewardTickets == 1 && reloaded.StoredStructures.Count == 0 &&
            !reloaded.ClaimDivine(), "consolation pays only the selected prize once");

        var fixtures = ReachRound(map, now, 4, new Roll(0));
        Check(fixtures.ClaimDivine() && fixtures.PendingDivineItem == 17021 && fixtures.StoredCount(17021) == 0 &&
            fixtures.StoredCount(14806) == 0 && !fixtures.CanBeginDivine(now) && !fixtures.AbandonDivinePlacement() &&
            fixtures.BeginDivinePlacement() && !fixtures.PlaceConstruction(new(-1, 0), now),
            "four distinct pending gifts, newest first, cannot reroll or abandon before preview");
        Check(FarmGame.TryLoad(map, fixtures.Save(), now, out var restored) && restored.PendingDivineItem == 17021 &&
            !restored.PlacingDivinePrize && restored.BeginDivinePlacement(), "restore the exact preview after restart");
        var foodTile = new Tile(4, 4);
        Check(restored.PlaceConstruction(foodTile, now) && restored.GetStructureId(foodTile) == 17021 &&
            restored.PendingDivineItem == 18109 && restored.StoredCount(17021) == 0, "food is placed directly");
        Check(FarmGame.TryLoad(map, restored.Save(), now, out var withFood) && withFood.GetStructureId(foodTile) == 17021,
            "a placed gift survives reloading in the middle of a payout");
        foreach (int expected in new[] { 18109, 14502, 14806 })
            Check(withFood.PendingDivineItem == expected && withFood.BeginDivinePlacement() && withFood.AbandonDivinePlacement() &&
                !withFood.AbandonDivinePlacement() && withFood.StoredCount(expected) == 0, "discard only the current prize");
        Check(withFood.PendingDivineItem == 0 && !withFood.BeginDivinePlacement() && withFood.CanBeginDivine(now),
            "only the settled queue unlocks another draw");
        var mixed = ReachRound(map, now, 1, new Roll(55));
        int beans = mixed.Coins;
        Check(mixed.ContinueDivine(new Roll(15)) && mixed.ClaimDivine() && mixed.PendingDivineItem == 14804 &&
            mixed.Coins == beans, "currency behind a physical gift waits for that gift");
        Check(FarmGame.TryLoad(map, mixed.Save(), now, out var savedMixed) && savedMixed.BeginDivinePlacement() &&
            savedMixed.AbandonDivinePlacement() && savedMixed.Coins == beans + 300 && !savedMixed.ClaimDivine() &&
            !savedMixed.BeginDivinePlacement(), "following balances paid once even when declining the decoration");

        var emptyPurse = new FarmGame(map, now);
        Check(emptyPurse.BeginDivine(now, new Roll(0)) && emptyPurse.ContinueDivine(new Roll(40)) &&
            emptyPurse.DivineBlocked && !emptyPurse.RetryDivine() && emptyPurse.BonusCurrency == 0 &&
            emptyPurse.ChooseDivineConsolation() && emptyPurse.ClaimDivine(),
            "insufficient shells leave the free consolation available");
        var coupon = ReachRound(map, now, 1, new Roll(45));
        Check(coupon.ClaimDivine() && coupon.CouponCount(FarmGame.DivineCoupon(709)) == 5, "legacy event voucher becomes spendable jade at the original quantity");
        Check(FarmGame.TryLoad(map, LegacyActiveSave(map, now), now, out var legacy) && legacy.NeedsSaveAfterLoad &&
            legacy.DivineRound == 1 && legacy.DivineRewards.SequenceEqual([new DivinePrize(701, 1000)]) &&
            legacy.ClaimDivine() && legacy.Coins == 1300, "active v44 prize retains its previous amount");
        Console.WriteLine("Fortune house simulation passed: five weighted pools, retry, consolation, reverse payout, reload, cancellation, local jade and active v44 migration.");
    }

    private static FarmGame ReachRound(FarmMap map, DateTimeOffset now, int round, Random result)
    {
        var game = LivestockTests.FundedProfile(map, now, 3, xp: 400_000);
        Check(game.BeginDivine(now, round == 1 ? result : new Roll(0)), "free entry");
        for (int stage = 2; stage <= round; stage++)
            Check(game.ContinueDivine(stage == round ? result : new Roll(0)), $"advance to round {stage}");
        return game;
    }

    private static byte[] LegacyActiveSave(FarmMap map, DateTimeOffset now)
    {
        var game = new FarmGame(map, now);
        Check(game.BeginDivine(now, new Roll(55)), "legacy test source draws 300 coins");
        byte[] bytes = game.Save();
        using var sequence = new MemoryStream();
        using var marker = new BinaryWriter(sequence);
        marker.Write(0); // Tickets
        marker.Write(1); // Round
        marker.Write(701);
        marker.Write(now.ToUnixTimeMilliseconds());
        marker.Write((sbyte)-1);
        marker.Write((byte)1);
        marker.Write(701);
        marker.Write(300);
        int offset = bytes.AsSpan().IndexOf(sequence.ToArray());
        Check(offset >= 0, "find the deliberately distinctive pending-game fixture");
        byte[] previous = [..bytes.AsSpan(0, offset + 20), ..bytes.AsSpan(offset + 21, 5), ..bytes.AsSpan(offset + 30)];
        previous[4] = 44;
        uint hash = 2166136261;
        foreach (byte value in previous.AsSpan(..^4)) hash = unchecked((hash ^ value) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(previous.AsSpan(^4), hash);
        return previous;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
