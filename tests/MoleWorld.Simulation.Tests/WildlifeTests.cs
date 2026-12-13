using MoleWorld.Simulation;

internal static class WildlifeTests
{
    internal static void Run(DateTimeOffset now)
    {
        var fish = new Tile(10, 10);
        var birds = new Tile(13, 12);
        var map = new FarmMap(30, 30, new(1, 1), []);
        var game = FarmGame.CreateEstate(map, now, []);
        game.ApplyIslandAccountChange(500, 15, 5674250);
        int coins = game.Coins, shells = game.BonusCurrency;
        foreach (int id in new[] { FarmGame.FishId, FarmGame.BirdsId })
            if (game.SelectConstruction(id) || !game.BuyWildlife(id) || game.OwnedCount(id) != 1 || game.BuyWildlife(id))
                throw new Exception($"Wildlife purchase failed for {id}: {game.Status}");
        if (game.Coins != coins - 500 || game.BonusCurrency != shells - 15) throw new Exception("Wildlife charged incorrectly");
        CheckSave(game, false);
        var oldMap = new FarmMap(30, 30, new(1, 1), [],
            initialDecorations: [new(fish, FarmGame.FishId), new(birds, FarmGame.BirdsId)]);
        var legacy = FarmGame.CreateEstate(oldMap, now, []);
        CheckSave(CheckSave(legacy, true), false);

        FarmGame CheckSave(FarmGame source, bool migrated)
        {
            if (!FarmGame.TryLoad(map, source.Save(), now, out var copy) || copy.NeedsSaveAfterLoad != migrated ||
                copy.OwnedCount(FarmGame.FishId) != 1 || copy.OwnedCount(FarmGame.BirdsId) != 1 ||
                copy.GetStructureId(fish) != 0 || copy.GetStructureId(birds) != 0 ||
                copy.IsWalkBlocked(fish) || copy.IsWalkBlocked(birds) || copy.Coins != source.Coins ||
                copy.Experience != source.Experience) throw new Exception("Wildlife save or recovery failed");
            return copy;
        }
    }
}
