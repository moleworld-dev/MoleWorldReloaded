using MoleWorld.Simulation;

internal static class FreeShellTests
{
    internal static void Run(DateTimeOffset now)
    {
        static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }

        var map = new FarmMap(9, 7, new(3, 3), [new(5, 3)]);
        var game = new FarmGame(map, now);
        int initial = game.BonusCurrency, gold = game.Coins, experience = game.Experience;
        int footprints = game.Footprints, vip = game.VipTier;
        long before = game.Revision;
        Check(game.ClaimFreeShells(-1) == 0 && game.ClaimFreeShells(0) == 0 && game.Revision == before &&
            game.BonusCurrency == initial, "An invalid grant cannot spend currency or dirty the save.");
        for (int i = 0; i < 100; i++)
            Check(game.ClaimFreeShells(1000) == 1000, "An offline grant has no daily quota or cooldown.");
        Check(game.BonusCurrency == initial + 100_000 && game.Coins == gold && game.Experience == experience &&
            game.Footprints == footprints && game.VipTier == vip && game.Revision == before + 100, "Only the shell balance changes.");
        Check(game.SignDaily(now) && !game.SignDaily(now) && game.Footprints == footprints + 1 &&
            game.BonusCurrency == initial + 100_000, "Free grants leave the daily stamp independent.");
        Check(FarmGame.TryLoad(map, game.Save(), now, out var loaded) && loaded.BonusCurrency == game.BonusCurrency &&
            loaded.ClaimFreeShells(3500) == 3500 && loaded.BonusCurrency == initial + 103_500, "Reload retains the wallet and can claim again.");
        var pack = ManorCatalog.Default.FindItem(25001)!;
        Check(loaded.ExchangeShells(pack.Id) && loaded.Coins == gold + pack.RewardGold &&
            loaded.BonusCurrency == initial + 103_500 - pack.CostVipGold, "Ordinary bean exchanges still cost shells.");
        loaded.ApplyIslandAccountChange(0, int.MaxValue - loaded.BonusCurrency - 4, 0);
        Check(loaded.ClaimFreeShells(20) == 4 && loaded.BonusCurrency == int.MaxValue, "The receipt reports a partial credit at the numeric limit.");
        before = loaded.Revision;
        Check(loaded.ClaimFreeShells(1000) == 0 && loaded.Revision == before && loaded.BonusCurrency == int.MaxValue,
            "A full balance cannot wrap or create a false receipt.");
        Check(FarmGame.TryLoad(map, loaded.Save(), now.AddDays(1), out var full) && full.BonusCurrency == int.MaxValue &&
            full.ExchangeShells(pack.Id) && full.ClaimFreeShells(3500) == pack.CostVipGold && full.BonusCurrency == int.MaxValue,
            "Spending creates room even after saving the maximum balance.");
        Console.WriteLine("Offline shell grants passed across repeated use, stamp independence, spending, limits and reload.");
    }
}
