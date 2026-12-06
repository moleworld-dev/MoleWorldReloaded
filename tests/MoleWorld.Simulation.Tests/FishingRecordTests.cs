using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class FishingRecordTests
{
    internal static void Run(DateTimeOffset at)
    {
        Tile lake = new(62, 27);
        var map = new FarmMap(95, 45, new(22, 18), [lake]);
        var game = FarmGame.CreateEstate(map, at, [new(lake, 6008, 0, 0, 0)]);
        Check(game.BeginFishing() && game.CompleteFishing(0, 13000) && game.Level >= 3,
            "unlock the real pond reward flag");
        int[] oneGold = [0, 0, 1, 0];
        Check(game.BeginFishing() && game.CompleteArcadeRound(5, lake, false, 7, 212, 0, 0, true, at, oneGold),
            "settle an awarded pond");
        Check(game.SpecialFishHistory.SequenceEqual(oneGold), "only the caught species advances");
        Check(!game.CompleteArcadeRound(5, lake, false, 7, 212, 0, 0, true, at, oneGold), "ignore a repeated settlement");
        Check(game.BeginFishing() && game.CompleteArcadeRound(5, lake, true, 7, 212, 0, 0, true, at, oneGold) &&
            game.SpecialFishHistory.SequenceEqual(oneGold), "practice adds no trophy progress");
        byte[] save = game.Save();
        Check(FarmGame.TryLoad(map, save, at, out var restored) && restored.SpecialFishHistory.SequenceEqual(oneGold),
            "restore all four counters");
        byte[] truncated = save[..^8];
        Seal(truncated);
        Check(!FarmGame.TryLoad(map, truncated, at, out _), "reject truncated current snapshot with a valid checksum");
    }

    private static void Seal(byte[] data)
    {
        uint hash = 2166136261;
        foreach (byte b in data.AsSpan(0, data.Length - 4)) hash = unchecked((hash ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 4), hash);
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException("Fishing records: " + message);
    }
}
