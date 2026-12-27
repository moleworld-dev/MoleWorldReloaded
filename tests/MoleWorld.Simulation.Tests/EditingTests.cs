using MoleWorld.Simulation;

internal static class EditingTests
{
    internal static void Run(DateTimeOffset now)
    {
        WarehouseTests.Run(now);
        var road = new Tile(30, 20);
        var house = new Tile(15, 16);
        var firstLand = new Tile(23, 20);
        var finalLand = new Tile(47, 20);
        var log = new Tile(54, 15);
        var archiveProp = new Tile(72, 34);
        var map = new FarmMap(85, 45, new(19, 23), [firstLand], [],
            new Dictionary<Tile, Tile> { [firstLand] = firstLand }, initialDecorations: [new(archiveProp, 14005)],
            mermaidSite: new(2, 22));
        var game = LivestockTests.FundedProfile(map, now, shells: 600);
        var overlap = new FarmMap(12, 8, new(0, 3), [new(6, 3)], initialDecorations: [new(new(6, 3), 14005)]);
        var layout = FarmGame.CreateEstate(overlap, now, [new(new(6, 3), FarmGame.LandId, 0, 4, 0)]);
        Check(layout.OwnedCount(FarmGame.LandId) == 1 && layout.StoredCount(14005) == 1 &&
            FarmGame.TryLoad(overlap, layout.Save(), now, out var preserved) && preserved.StoredCount(14005) == 1,
            "an authored construction retains its footprint while a conflicting starting prop goes to storage once");
        void Place(int id, Tile site, bool flip = false)
        {
            Check(game.SelectConstruction(id) && game.PlaceConstruction(site, now, flip), $"select and place {id}");
            game.Update(120, now);
            Check(game.GetStructureId(site) == id, $"committed purchase {id}");
        }
        void Reload()
        {
            Check(FarmGame.TryLoad(map, game.Save(), now, out var restored), "restore edited manor");
            game = restored;
        }
        void Wait(int seconds) { now = now.AddSeconds(seconds); game.Update(0, now); }

        Check(game.OwnedCount(14005) == 1, "a new estate includes its authored decoration exactly once");
        Reload(); Check(game.OwnedCount(14005) == 1, "the authored ornament does not respawn on reload");
        Place(7001, log, true);
        Check(game.ShowsStorageTool(log) && !game.CanStoreStructure(log),
            "a finished storable object has the original storage button before buying a warehouse");
        Check(FarmGame.TryLoad(map,game.Save(),now,out var removal),"independent deletion fixture");
        int beforeDelete = removal.Coins;
        Check(removal.CanDiscardStructure(log) && removal.DiscardStructure(log,now) && !removal.DiscardStructure(log,now) &&
            removal.Coins == beforeDelete && removal.StoredCount(7001) == 0 &&
            FarmGame.TryLoad(map,removal.Save(),now,out var deleted) && deleted.GetStructureId(log)==0,
            "confirmed deletion of a destroyable object persists and gives no inventory or refund");
        Tile flippedCell = FarmMap.Neighbor(log, 1, -1), oldCell = FarmMap.Neighbor(log, -1, -1);
        Check(game.IsFlipped(log) && game.IsWalkBlocked(flippedCell) && !game.IsWalkBlocked(oldCell), "mirrored 2x1 footprint at placement");
        Check(!game.CanStoreStructure(log), "ordinary warehouse is required");
        Place(14152, new(44, 32));
        Place(16059, new(34, 32));
        Check(!game.CanStoreStructure(new(44, 32)), "unique warehouse cannot be stored");
        int coins = game.Coins, xp = game.Experience;
        Check(game.FlipStructure(log, now) && !game.IsFlipped(log) && game.IsWalkBlocked(oldCell) &&
            !game.IsWalkBlocked(flippedCell), "mirroring reallocates the two diagonal cells");
        Place(14002, flippedCell);
        Check(!game.FlipStructure(log, now) && !game.IsFlipped(log) && game.GetStructureId(flippedCell) == 14002,
            "blocked flip preserves both items");
        xp = game.Experience; coins = game.Coins;
        Check(game.StoreStructure(log, now) && !game.StoreStructure(log, now) && game.StoredCount(7001) == 1 &&
            !game.IsWalkBlocked(oldCell), "storing releases the footprint once");
        Reload();
        var redeployed = new Tile(24, 32);
        Check(!game.PlaceStored(7001, 0, new(34, 32), false, now) && game.StoredCount(7001) == 1,
            "failed placement leaves warehouse stock intact");
        Check(game.PlaceStored(7001, 0, redeployed, true, now) && !game.PlaceStored(7001, 0, log, false, now) &&
            game.Coins == coins && game.Experience == xp && game.IsFlipped(redeployed), "redeployment consumes one stock and never adds construction XP");
        Place(FarmGame.EngineeringRoomId, new(68, 10)); Wait(86400);
        Place(5001, house);
        var newHouse = new Tile(66, 20);
        Check(!game.CanStoreStructure(house) && game.MoveStructure(house, newHouse, now), "move a building site without storing it");
        now = now.AddMilliseconds(100);
        game.Update(0, now);
        Wait(119); Reload();
        Check(game.GetLand(newHouse) == LandStage.Building, "construction time follows a move");
        Wait(1);
        Check(game.UpgradeStructure(newHouse, now) && game.UpgradeStructure(newHouse, now), "upgrade original house twice");
        int residents = game.ResidentCount;
        Check(game.StoreStructure(newHouse, now) && game.ResidentCount == residents && game.HousedResidentCount == 3,
            "housing and levels survive in the house warehouse");
        Reload();
        Check(game.PlaceStored(5001, 2, house, true, now) && game.GetUpgradeLevel(house) == 2 && game.ResidentCount == residents,
            "restoring a house neither spawns nor loses residents");
        Place(1001, firstLand); Wait(1);
        game.Click(firstLand, now); game.Update(120, now);
        Check(game.MoveStructure(firstLand, finalLand, now) && game.GetPlantId(finalLand) == 3001 &&
            game.IsVacatedSlot(firstLand) && !game.IsWalkBlocked(firstLand), "crop and timer move with a starting slot");
        Wait(10); Reload();
        Check(game.GetPlot(finalLand, now) == CropStage.Mature && game.GetPlot(firstLand, now) == CropStage.Empty,
            "crop matures only at the new location");
        Place(4002, road);
        Check(!game.IsWalkBlocked(road), "road is walkable");
        var roadCell = FarmMap.Neighbor(road, 1, -1);
        Check(!game.Click(roadCell, now) && !game.IsWalkBlocked(roadCell), "clicking inside road leaves its route open for residents");
        Place(14002, roadCell);
        Check(game.IsWalkBlocked(roadCell) && !game.IsWalkBlocked(road), "a flower bed on a road blocks only the flower bed");
        Check(game.StoreStructure(roadCell, now) && !game.IsWalkBlocked(roadCell), "storing the flower exposes the original road");
        Check(game.StoreStructure(archiveProp, now), "original decor supports warehouse");
        Reload(); Check(game.OwnedCount(14005) == 0 && game.StoredCount(14005) == 1, "stored original decor does not respawn");
        Check(game.SelectConstruction(FarmGame.MermaidId) && !game.PlaceConstruction(new(2, 22), now) &&
            !game.PlaceConstruction(new(3, 22), now, true), "mermaid requires the exact native sea tile and mirrored orientation");
        Place(FarmGame.MermaidId, new(2, 22), true);
        Check(!game.CanStoreStructure(new(2, 22)) && !game.CanMoveStructure(new(2, 22)), "unique mermaid remains at its sea site");
        Workshops(map, now);
    }

    private static void Workshops(FarmMap map, DateTimeOffset now)
    {
        var game = LivestockTests.FundedProfile(map, now, 115);
        Check(game.BeginPlow() && FarmGame.TryLoad(map, game.Save(), now, out var _) &&
            game.CompletePlow(20, 9, 3, 2) && !game.CompletePlow(20, 9, 3, 2) && game.TotalPlow == 20 && game.ClaimQuest(),
            "original plowing quest 115 requires and pays stage two once");
        var underleveled = LivestockTests.FundedProfile(map, now, 252);
        Check(underleveled.BeginDivine(now) && underleveled.ClaimDivine() && !underleveled.CanClaimQuest,
            "the carried level gate still applies to quest 252");
        var divine = LivestockTests.FundedProfile(map, now, 252, xp: 9_494_250);
        Check(divine.Level == 39 && divine.ActiveQuest!.TakeLevel == 39, "quest 252 starts at the native level 39 threshold");
        var ordinaryRoll = new Random(0);
        Check(divine.BeginDivine(now, ordinaryRoll) && !divine.BeginDivine(now) && !divine.IsDailyDivineFree(now),
            "daily divine entry charges once");
        for (int i = 1; i < FarmGame.DivineMaxRounds; i++)
        {
            Check(divine.ContinueDivine(ordinaryRoll), "draw next original reward");
            while (divine.DivineBlocked) Check(divine.RetryDivine(ordinaryRoll), "retry the missed draw");
        }
        DivinePrize[] prizes = divine.DivineRewards.ToArray();
        Check(prizes.Length == 5 && !divine.ContinueDivine() && FarmGame.TryLoad(map, divine.Save(), now, out var reopened) &&
            reopened.DivineRewards.SequenceEqual(prizes), "restarting keeps all five resolved rewards");
        int Amount(int id) => prizes.Where(prize => prize.Id == id).Sum(prize => prize.Count);
        int gold = divine.Coins, xp = divine.Experience, shells = divine.BonusCurrency, tickets = divine.RewardTickets;
        Check(divine.ClaimDivine() && !divine.ClaimDivine(), "one claim per five-round draw");
        while (divine.PendingDivineItem != 0)
            Check(divine.BeginDivinePlacement() && divine.AbandonDivinePlacement(), "decline this decoration");
        Check(divine.CanClaimQuest &&
            divine.Coins == gold + Amount(701) && divine.Experience == xp + Amount(702) &&
            divine.RewardTickets == tickets + Amount(705) && divine.BonusCurrency == shells + Amount(704),
            "divine grants all rewards once and satisfies quest 252");
        tickets = divine.RewardTickets; shells = divine.BonusCurrency;
        Check(divine.BeginDivine(now) && (tickets > 0 ? divine.RewardTickets == tickets - 1 && divine.BonusCurrency == shells :
            divine.BonusCurrency == shells - 1), "second daily entry uses a ticket before a shell");
        Check(divine.IsDailyDivineFree(now.AddDays(1)), "next local day restores free entry");
        var bathing = new FarmGame(map, now);
        Check(bathing.BeginWashRoom() && !bathing.BeginWashRoom() && !bathing.CompleteWashRoom(0, 2, 3, 1) &&
            FarmGame.TryLoad(map, bathing.Save(), now, out var _), "restore an unclaimed bath game");
        int[] scores = [2, 7, 5, 7, 10, 4];
        foreach (int score in scores)
        {
            if (!bathing.WashRoomPending) Check(bathing.BeginWashRoom(), "begin a distinct bath session");
            Check(bathing.CompleteWashRoom(score, 2, 3, 1) && !bathing.CompleteWashRoom(score, 2, 3, 1), "bath payout exactly once");
        }
        Check(FarmGame.TryLoad(map, bathing.Save(), now, out var bathArchive) && bathArchive.TotalWashRoom == scores.Sum() &&
            bathArchive.WashRoomRecords.SequenceEqual([10,7,5]) && bathArchive.Experience == 12 && bathArchive.Coins == 318,
            "bath leaderboard keeps top three distinct positive scores across restart");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
