using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class IslandAccountTests
{
    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(85, 45, new(35, 22), []);
        var game = new FarmGame(map, now);
        game.SyncIslandWateringExperience(40);
        Check(FarmGame.TryLoad(map, game.Save(), now, out game) && game.GoldenIslandSave == null &&
              game.Experience == 40 && game.IslandWateringExperienceCredited == 40, "persist the watering watermark without island data");
        int coins = game.Coins;
        int shells = game.BonusCurrency;
        long start = game.Revision;
        game.ApplyIslandAccountChange(-17, 4, 10);
        Check(game.Coins == coins - 17 && game.Experience == 50 && game.Level == 2 &&
              game.BonusCurrency == shells + 4 + FarmGame.LevelShellReward(2) && game.Revision == start + 1,
            "signed change and exactly one manor level reward");

        string island = "{\"岛名\":\"春🌱\",\"地图\":\"" + new string('树', 400_000) + "\"}";
        game.SetGoldenIslandSave(island);
        long dirty = game.Revision;
        game.SetGoldenIslandSave(new string(island.AsSpan()));
        game.ApplyIslandAccountChange(0, 0, 0);
        Check(game.Revision == dirty, "equal content and an empty delta do not dirty the farm");
        byte[] save = game.Save();
        Check(save[4] >= 32 && FarmGame.TryLoad(map, save, now, out var reloaded) &&
              reloaded.GoldenIslandSave == island && reloaded.Coins == game.Coins &&
              reloaded.BonusCurrency == game.BonusCurrency && reloaded.Experience == 50,
            "large Unicode map and all three balances share the manor checksum");
        save[^6] ^= 1;
        Check(!FarmGame.TryLoad(map, save, now, out _), "island data participates in the farm checksum");

        var other = new FarmGame(map, now);
        other.SetGoldenIslandSave("{}");
        Check(game.GoldenIslandSave == island, "second manor owns a distinct island");
        game.SetGoldenIslandSave(null);
        Check(game.Revision == dirty + 1 && FarmGame.TryLoad(map, game.Save(), now, out var cleared) &&
              cleared.GoldenIslandSave == null, "clearing one manor's island persists");

        void Refused(int coinDelta, int shellDelta, int xpDelta)
        {
            byte[] before = game.Save();
            long revision = game.Revision;
            try { game.ApplyIslandAccountChange(coinDelta, shellDelta, xpDelta); }
            catch (InvalidOperationException)
            {
                Check(game.Revision == revision && before.AsSpan().SequenceEqual(game.Save()), "failed debit is atomic");
                return;
            }
            throw new InvalidOperationException("Insufficient island payment was accepted.");
        }
        Refused(int.MinValue, 1, 1);
        Refused(1, int.MinValue, 1);
        Refused(1, 1, int.MinValue);
        game.ApplyIslandAccountChange(0, -1, -35);
        Check(FarmGame.TryLoad(map, game.Save(), now, out var lowered) && lowered.Experience == 15 &&
              lowered.IslandWateringExperienceCredited == 40, "cumulative watermark survives a signed XP debit");
        lowered.SyncIslandWateringExperience(40);
        Check(lowered.Experience == 15, "credited watering XP is not reissued after a debit");
        lowered.ApplyIslandAccountChange(int.MaxValue, int.MaxValue, int.MaxValue);
        Check(lowered.Coins == int.MaxValue && lowered.BonusCurrency == int.MaxValue && lowered.Experience == int.MaxValue,
            "positive overflow and level rewards saturate");
        long saturated = lowered.Revision;
        lowered.ApplyIslandAccountChange(1, 1, 1);
        Check(lowered.Revision == saturated, "an already saturated account is unchanged");

        other.SetGoldenIslandSave("");
        Check(FarmGame.TryLoad(map, other.Save(), now, out var empty) && empty.GoldenIslandSave == "", "empty and absent remain distinct");
        other.SetGoldenIslandSave("x");
        byte[] invalid = other.Save();
        invalid[^5] = 0xff;
        Seal(invalid);
        Check(!FarmGame.TryLoad(map, invalid, now, out _), "invalid UTF-8 rejected even with a valid checksum");
        BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(invalid.Length - 9), int.MaxValue);
        Seal(invalid);
        Check(!FarmGame.TryLoad(map, invalid, now, out _), "invalid island length rejected before allocation");
        Console.WriteLine("Island account reload, manor isolation, atomic debit, rewards, Unicode map and corruption checks passed.");
    }

    private static void Seal(byte[] data)
    {
        uint hash = 2166136261;
        foreach (byte b in data.AsSpan(..^4)) hash = unchecked((hash ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(^4), hash);
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}
