using MoleWorld.Simulation;

internal static class SouthExpansionTests
{
    internal static void Run(DateTimeOffset now)
    {
        var spawn = new Tile(20, 20);
        var south = new Tile(20, 30);
        var map = new FarmMap(45, 36, spawn, [], siteAnchors: new Dictionary<Tile, Tile>(),
            southExpansion: SouthExpansion.Original);
        var game = LivestockTests.FundedProfile(map, now, shells: 50);
        Check(game.VisibleHeightLimit == 795 && game.OwnedCount(20001) == 0 && game.IsWalkBlocked(south) &&
            !game.IsWalkBlocked(new(20, 24)) && game.IsWalkBlocked(new(21, 25)), "initial camera and walk boundary");
        Check(!game.PlaceConstruction(new(20, 26), now) && game.PlaceConstruction(new(21, 26), now),
            "front exactly on the 795px edge is accepted, one half row farther is not");
        game.Update(100, now); game.Update(0, now.AddSeconds(1));
        Check(game.GetStructureId(new(21, 26)) == FarmGame.LandId && !game.MoveStructure(new(21, 26), south, now),
            "existing beds cannot be moved into the locked field");
        Check(game.SelectConstruction(4001) && !game.PlaceConstruction(south, now), "road placement obeys the same boundary");
        Check(game.ExpandSouth() && !game.ExpandSouth() && game.BonusCurrency == 0 && game.Coins == 19990 &&
            game.OwnedCount(20001) == 1 && game.VisibleHeightLimit == null && !game.SnowfieldOpen, "one 50-shell purchase");
        Check(!game.IsWalkBlocked(south) && !game.IsWalkBlocked(new(20, 34)) && game.IsWalkBlocked(new(21, 35)),
            "original 300 extra walkable pixels");
        Check(game.MoveStructure(new(21, 26), south, now) && game.GetStructureId(south) == FarmGame.LandId,
            "move a cornfield into new territory");
        var snapshot = game.Save();
        Check(FarmGame.TryLoad(map, snapshot, now, out var restored) && restored.SouthExpanded && restored.BonusCurrency == 0 &&
            restored.GetStructureId(south) == FarmGame.LandId && !restored.ExpandSouth(), "current save preserves ownership and cost");
        var poor = LivestockTests.FundedProfile(map, now, shells: 49);
        Check(!poor.ExpandSouth() && poor.BonusCurrency == 49 && !poor.SouthExpanded,
            "insufficient funds preserve the locked boundary");
        var plain = new FarmMap(45, 36, spawn, []);
        var other = LivestockTests.FundedProfile(plain, now);
        Check(!other.ExpandSouth() && !other.IsWalkBlocked(south) && other.BonusCurrency == 100,
            "guest and alternate estates retain their full maps");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
