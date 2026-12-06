using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class GroundInputTests
{
    internal static void Run(DateTimeOffset now)
    {
        const int producer = 16007;
        Tile spawn = new(75, 16), reserved = new(97, 21), distant = new(95, 14), closedBank = new(116, 16),
            warehouse = new(73, 25), road = new(79, 28), wallCell = new(85, 16);
        var wall = Enumerable.Range(0, 36).Select(y => new Tile(85, y));
        var map = new FarmMap(185, 36, spawn, [reserved], wall, firstRoadColumn: 36,
            initialDecorations: [new(warehouse, FarmGame.GoodsWarehouseId)], nativeCrossings: []);
        var game = LivestockTests.FundedProfile(map, now);
        int coins = game.Coins;
        long revision = game.Revision;
        Check(!game.Click(distant, now) && game.Revision == revision &&
            game.Coins == coins && game.GetLand(distant) == LandStage.Unopened,
            "an unselected floor tile has no world action");

        Check(game.SelectConstruction(5001) && !game.CanPreviewPlacement(null, closedBank, 5001, false, false) &&
            !game.PlaceConstruction(closedBank, now) && !game.PlaceConstruction(wallCell, now) && game.Coins == coins,
            "a house still requires open worker territory and a clear footprint");
        Check(game.SelectConstruction(4001) && game.PlaceConstruction(road, now) && !game.Click(road, now) && !game.IsWalkBlocked(road),
            "roads remain walkable by actors while a road tap has no action");

        Check(game.SelectConstruction(producer) && game.CanPreviewPlacement(null, distant, producer, false, false) &&
            game.PlaceConstruction(distant, now) && game.GetLand(distant) == LandStage.Ready && game.IsProductionReady(distant, now),
            "a confirmed producer lands immediately on a legal site across a fence from the map anchor");
        int xp = game.Experience;
        var first = game.GetProduction(distant, now)!;
        Check(game.Click(distant, now) && game.Experience == xp + first.Experience &&
            game.Click(distant, now) && game.Experience == xp + first.Experience && !game.IsProductionReady(distant, now),
            "tapping an existing ordinary producer collects in place exactly once per interval");
        Check(game.MoveStructure(distant, spawn, now) && game.GetStructureId(spawn) == producer && game.IsWalkBlocked(spawn) &&
            FarmGame.TryLoad(map, game.Save(), now, out game) && game.GetStructureId(spawn) == producer,
            "relocation and loading allow an object on the map spawn anchor");

        byte[] current = game.Save();
        byte[] previous = [..current.AsSpan(0, 13), ..new byte[8], ..current.AsSpan(13)];
        previous[4] = FarmGame.SaveVersion - 1;
        uint hash = 2166136261;
        foreach (byte value in previous.AsSpan(..^4)) hash = unchecked((hash ^ value) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(previous.AsSpan(^4), hash);
        Check(current[4] == FarmGame.SaveVersion && BinaryPrimitives.ReadInt32LittleEndian(current.AsSpan(17)) == game.Coins &&
            !FarmGame.TryLoad(map, previous, now, out _),
            "the current save has no coordinate pair and rejects a checksummed pre-removal layout");

        game.SceneAssignsPlowWorkers = true;
        Check(game.SelectConstruction(FarmGame.LandId) && game.ClickNearestPlot(reserved, now) &&
            game.GetLand(reserved) == LandStage.Building && game.PlowWorkers[reserved].Route.Count == 0 &&
            game.AssignPlowWorker(reserved, new(100, 28), now.AddMilliseconds(100)),
            "a legitimate field can be ordered by location and handed to a separate resident");
        var plow = game.PlowWorkers[reserved];
        var arrives = DateTimeOffset.FromUnixTimeMilliseconds(plow.ArrivesAt);
        Check(plow.Route[0] == new Tile(100, 28) && plow.Route.Count > 1 && game.GetLand(reserved) == LandStage.Building,
            "the resident follows its own route before the field can be used");
        game.Update(0, arrives);
        Check(game.GetLand(reserved) == LandStage.Ready && game.Click(reserved, arrives) && game.GetPlantId(reserved) == FarmGame.SpinachId,
            "the field remains a direct farming target with a separate growing clock");
        Console.WriteLine("PASS inert ground and roads, placement by native region, direct production, positionless current save, and real resident field work.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
