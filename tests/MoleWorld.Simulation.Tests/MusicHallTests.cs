using MoleWorld.Simulation;

internal static class MusicHallTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile hall = new(22, 20);
        var map = new FarmMap(60, 40, new(15, 17), [hall]);
        var game = FarmGame.CreateEstate(map, now, [new(hall, FarmGame.MusicHallId, 0, 0, 0)]);
        Check(FarmGame.MusicRecords.Select(r => (r.Id, r.Coins, r.Shells)).SequenceEqual([
            (1, 0, 10), (2, 10000, 0), (3, 10000, 0), (4, 10000, 0)]), "four original records and prices");
        Check(!game.ChooseRecord(2, true) && game.CurrentRecord == 0, "level and currency gate");
        game.BeginFishing(); game.CompleteFishing(0, 500000);
        typeof(FarmGame).GetProperty(nameof(game.Coins))!.SetValue(game, 20000);
        typeof(FarmGame).GetProperty(nameof(game.BonusCurrency))!.SetValue(game, 10);
        Check(!game.ChooseRecord(2, false) && !game.OwnsRecord(2) && game.Coins == 20000, "confirmation required");
        Check(game.ChooseRecord(2, true) && game.ChooseRecord(1, true) && game.ChooseRecord(2, false) &&
            game.Coins == 10000 && game.BonusCurrency == 0 && game.CurrentRecord == 2, "single payment per owned record");
        byte[] bytes = game.Save();
        Check(FarmGame.TryLoad(map, bytes, now, out game) && game.CurrentRecord == 2 &&
            game.OwnsRecord(1) && game.OwnsRecord(2), "reload selection and purchases");
        game.ResetRecord();
        Check(game.CurrentRecord == 0 && game.OwnsRecord(1) && game.ChooseRecord(1, false) && game.BonusCurrency == 0,
            "default and owned music may be restored without paying again");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Music hall: " + label);
    }
}
