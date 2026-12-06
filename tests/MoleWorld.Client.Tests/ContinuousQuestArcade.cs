using MoleWorld.Client;
using MoleWorld.Client.Bugs;
using MoleWorld.Client.CutFruit;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using MoleWorld.Client.WashRoom;
using MoleWorld.Simulation;
using WindEngine;

internal static class ContinuousQuestArcade
{
    private const int Width = 1024, Height = 768;
    private const int Seed = 2;

    // Run the original board controllers against the shipping metadata without rendering a window.
    // Only a result actually earned by the controller goes through the live farm settlement API.
    internal static bool TryComplete(FarmGame game, CatalogQuest quest, DateTimeOffset now, string assets)
    {
        if (quest.Action != "req_game" || quest.Objects.Count != 1 || game.ActiveQuestId != quest.Id ||
            game.AwaitingQuestAcceptance || game.Level < quest.TakeLevel) return false;

        int gameId = quest.Objects[0];
        int stage = quest.Quantity;
        if (gameId == 7) return stage == 1 && game.BeginDivine(now, new Random(Seed)) && game.ClaimDivine();
        if (gameId == 8) return stage == 1 && PlayWashRoom(game, assets);
        if (game.FindArcadeRoom(gameId) is not {} room || game.ArcadeCooldownRemaining(room, now) != 0) return false;

        if (gameId == 1)
        {
            using var data = OpenMetadata(assets, "cutfruit");
            var board = CutFruitGame.Load(data, null!, Seed, game.Level);
            for (int selected = 1; selected < stage; selected++) board.ChooseRelative(1);
            if (board.StageNumber != stage) return false;
            board.Confirm();
            if (!board.HasPlayed || !game.BeginCutFruit()) return false;
            PlayFruit(board);
            board.Confirm();
            return game.CompleteArcadeRound(gameId, room, false, board.HitCount, board.RewardXp, board.RewardCoins,
                board.ClearedStage, board.CompletedRound, now, confirmedReward: board.ConfirmedReward) && board.ClearedStage == stage;
        }

        string group = gameId switch { 2 => "bugs", 3 => "mining", 4 => "plow", _ => "" };
        if (group.Length == 0) return false;
        using var metadata = OpenMetadata(assets, group);
        ArcadeBoard workshop = gameId switch
        {
            2 => BugGame.Load(metadata, null!, Seed, game.Level),
            3 => MiningGame.Load(metadata, null!, 1, game.Level, game.HasMiningPick),
            _ => PlowGame.Load(metadata, null!, Seed, game.Level)
        };
        workshop.ChooseRelative(stage - 1);
        if (workshop.StageNumber != stage) return false;
        workshop.Confirm();
        if (!workshop.HasPlayed || !(gameId switch { 2 => game.BeginBugs(), 3 => game.BeginMining(), _ => game.BeginPlow() }))
            return false;

        switch (workshop)
        {
            case BugGame: SwatBugs(workshop); break;
            case MiningGame: StrikeOre(workshop); break;
            case PlowGame: DriveStakes(workshop, stage); break;
        }
        for (int seconds = 0; seconds < 60 && !workshop.IsResult && !workshop.IsClosed; seconds++) workshop.Update(1);
        workshop.Confirm();
        return game.CompleteArcadeRound(gameId, room, false, workshop.HitCount, workshop.RewardXp, workshop.RewardCoins,
            workshop.ClearedStage, workshop.CompletedRound, now, confirmedReward: workshop.ConfirmedReward) && workshop.ClearedStage == stage;
    }

    private static Stream OpenMetadata(string assets, string group) => File.OpenRead(Path.Combine(assets, group, group + ".json"));

    private static void PlayFruit(CutFruitGame board)
    {
        // Follow the visible fruit with the same sweep used by the Windows stage-three fixture.
        for (int tick = 0; tick < 3_000 && !board.IsResult && !board.IsClosed; tick++)
        {
            board.Update(.05);
            foreach (var target in board.Targets.Where(target => target.Kind != 8 && target.At.X is > 75 and < 955 &&
                target.At.Y is > 110 and < 650).ToArray())
            {
                var point = target.At;
                board.Press(point.X - 45, point.Y, Width, Height);
                board.Move(point.X, point.Y, Width, Height);
                board.Move(point.X + 25, point.Y, Width, Height);
                board.Release(point.X + 25, point.Y, Width, Height);
            }
        }
    }

    private static void SwatBugs(ArcadeBoard board)
    {
        // Search the playable part of the board as in the existing headless manor journey.
        for (int tick = 0; tick < 300 && !board.IsResult && !board.IsClosed; tick++)
        {
            for (int y = 115; y < 751; y += 33)
                for (int x = 76; x < 1000; x += 33) Tap(board, x, y);
            board.Update(.2);
        }
    }

    private static void StrikeOre(ArcadeBoard board)
    {
        foreach (int y in new[] { 370, 475, 555 })
            foreach (int x in new[] { 200, 320, 440, 560 })
                for (int strike = 0; strike < 14 && !board.IsResult; strike++)
                {
                    Tap(board, x, y);
                    board.Update(.315);
                }
    }

    private static void DriveStakes(ArcadeBoard board, int stage)
    {
        // The generator leaves all cells in the starting row free of rocks.
        int row = stage == 1 ? 515 : 587;
        for (int column = 0; column < 6 && !board.IsResult; column++)
        {
            Tap(board, 348 + 76 * column, row);
            board.Update(.5);
        }
    }

    private static void Tap(ArcadeBoard board, int x, int y)
    {
        board.Press(x, y, Width, Height);
        board.Release(x, y, Width, Height);
    }

    private static bool PlayWashRoom(FarmGame game, string assets)
    {
        using var data = OpenMetadata(assets, "washroom");
        var board = WashRoomGame.Load(data, null!, game.WashRoomRecords, Seed);
        board.Confirm();
        if (!board.HasPlayed || !game.BeginWashRoom()) return false;
        // The existing washroom fixture uses seed 2 to send at least one visitor to the right door.
        board.Direct(new Random(Seed).NextDouble() > .5);
        for (int tick = 0; tick < 1_500 && !board.IsResult; tick++) board.Update(1d / 60);
        return game.CompleteWashRoom(board.People, board.RewardXp, board.RewardCoins, board.ClearedStage) && board.ClearedStage == 1;
    }
}
