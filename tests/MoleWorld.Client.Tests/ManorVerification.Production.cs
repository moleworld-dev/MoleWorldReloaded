using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Client.Mining;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;
using WindEngine;

internal sealed partial class ManorVerification
{
    private void PrepareProductionEstate()
    {
        // The first flag is inspected in daylight, thirteen game hours after the worksite is ordered.
        testTime = new(new DateTime(2026, 1, 1, 20, 0, 0, DateTimeKind.Local));
        // Advance animation only at the scripted ticks, so resident walks and bobbing flags
        // have the same positions when the full suite runs under load.
        frameClockPaused = true;
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 23);
        Require(estate.BeginFishing() && estate.CompleteFishing(1, 400000) && estate.BeginCutFruit() &&
            estate.CompleteCutFruit(1, 0, 5000), "fund the isolated production profile");
        estate.UpdateAchievements(0);
        foreach (var achievement in ManorAchievements.All) estate.ReadAchievement(achievement.Id);
        Storage.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
    }

    private IEnumerable<bool> VerifyProduction()
    {
        Vector2 GameFlag(Tile tile)
        {
            var bounds=ArcadeFlagAt(tile);
            return new(bounds.X + bounds.Width * .8f, bounds.Y + bounds.Height / 2);
        }

        void OpenShelf() { Key((KeyCode)'B'); }
        Tile Buy(int id, Tile? facility = null)
        {
            SelectStoreItem(id);
            Tap(new(266, 683));
            Require(InManor && Game.SelectedConstructionId == id,
                $"selected production item {id}: item={Game.SelectedConstructionId}, manor={InManor}, story={InCampaign}, quest={InMainQuestDialog}, level notice={DisplayedManorLevel}");
            var saved = Game.Save();
            var area = facility is {} anchor ? Game.GetProductionArea(anchor) : null;
            var candidates = from x in Enumerable.Range(0, Game.Map.Width)
                             from y in Enumerable.Range(0, Game.Map.Height)
                             let cell = new Tile(x, y)
                             where InMapView(ToScreen(cell)) && !Game.IsWalkBlocked(cell) &&
                                 (area == null || area.Contains(cell))
                             orderby Vector2.DistanceSquared(ToScreen(cell), new Vector2(512, 450))
                             select cell;
            foreach (var tile in candidates)
            {
                Require(FarmGame.TryLoad(Game.Map, saved, CurrentTime, out var preview), "preview production site");
                if (!preview.PlaceConstruction(tile, CurrentTime)) continue;
                if (preview.GetStructureId(tile) != id) continue;
                if (facility is {} located && preview.GetProduction(located, CurrentTime)?.Contributors.Count != 1) continue;
                if (id == FarmGame.MineId)
                {
                    // The starter estate has two stones. Choose a site where only the purchased stone can contribute.
                    preview.Update(0, CurrentTime.AddMilliseconds(100));
                    var finished = DateTimeOffset.FromUnixTimeMilliseconds(preview.ResidenceWorkers[tile].EndsAt);
                    preview.Update(0, finished);
                    if (preview.GetProduction(tile, finished) is not { Contributors.Count: 0 }) continue;
                }
                PlaceOnMap(tile); return tile;
            }
            throw new InvalidOperationException($"No visible site for production item {id} near {facility}.");
        }

        OpenShelf(); yield return true; Capture("production-shelf");
        Tile mill = Buy(FarmGame.LumberMillId);
        FinishBoughtWorksite(mill);
        yield return true;
        OpenShelf(); Buy(7001, mill);
        Require(Game.GetProduction(mill, CurrentTime) is { Coins: 30, Experience: 62, Contributors.Count: 1 }, "log counted in mill influence");
        Key((KeyCode)'E'); Tap(ToScreen(mill));
        yield return true; Capture("lumber-inspector");
        Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.FromSeconds(3.1));
        testTime = testTime.AddHours(12);
        yield return true;
        var banner = ProductionFlagAt(mill);
        Require(banner.Width == 79 && banner.Height == 82 && banner.Y > 50 && banner.Y + banner.Height < Height - 80,
            "wood output uses the visible full-size iPad flag");
        int[] readyMill = Capture("lumber-output");
        MatchScreenArt(readyMill, "LumberOutput", banner.X + 17, banner.Y + 12, 8);
        int bottomAtRest = banner.Y + banner.Height - (int)ToScreen(mill).Y;
        base.OnUpdate(TimeSpan.FromSeconds(1.2));
        banner = ProductionFlagAt(mill);
        int bottomRaised = banner.Y + banner.Height - (int)ToScreen(mill).Y;
        Require(bottomAtRest - bottomRaised >= 33, "the production flag rises 35 points in 1.2 seconds");
        int coins = Game.Coins, xp = Game.Experience;
        Tap(new(banner.X + banner.Width / 2, banner.Y + banner.Height / 2));
        Require(Game.Coins == coins + 30 && Game.Experience == xp + 62 && !Game.IsProductionReady(mill, CurrentTime),
            "the moving mill flag collects the production immediately");
        Require(PlayingFarmSound(FarmGame.LumberMillId) && !PlayingFarmSound(99), "mill reward flag plays SOUND_002");
        yield return true; Capture("lumber-receipt");
        Tap(ToScreen(mill));
        Require(InBuildingInfo && InformationBuildingSite == mill && Game.Coins == coins + 30,
            "the mill footprint opens details while cooling down");
        yield return true; Capture("lumber-detail-contributors");
        Key(KeyCode.Escape);
        testTime = testTime.AddHours(12);
        yield return true;
        Tap(ToScreen(mill));
        Require(InManor && Game.Coins == coins + 60 && Game.Experience == xp + 124 &&
            !Game.IsProductionReady(mill, CurrentTime), "the ready mill can also be collected directly at its footprint");
        OpenShelf(); Tile mine = Buy(FarmGame.MineId);
        FinishBoughtWorksite(mine);
        yield return true;
        OpenShelf(); Buy(8001, mine);
        Require(Game.GetProduction(mine, CurrentTime) is { Coins: 100, Experience: 201, Contributors.Count: 1 }, "rock counted in mine influence");
        testTime = testTime.AddDays(1);
        yield return true; Capture("mine-output");
        coins = Game.Coins; xp = Game.Experience;
        Require(Game.IsProductionReady(mine, CurrentTime) && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 0 &&
            !IsArcadeFlagVisible(mine, CurrentTime), "the ore flag takes over an already-ready game flag");
        var beforeCollect = ManorCameraReference();
        DateTimeOffset oreCollectedAt = CurrentTime;
        Tap(ToScreen(mine));
        Require(InManor && ManorCameraReference() == beforeCollect && Game.Coins == coins + 100 &&
            Game.Experience == xp + 201 && !Game.IsProductionReady(mine, CurrentTime) && IsArcadeFlagVisible(mine, CurrentTime),
            "clicking the ready mine body pays its ore immediately and restores the independently ready game flag");
        Require(PlayingFarmSound(FarmGame.MineId) && !PlayingFarmSound(99), "mine body payout plays SOUND_006");
        yield return true; Capture("mine-body-receipt");
        Tap(ToScreen(mine));
        Require(InArcadeRoom && Game.Coins == coins + 100 && Game.Experience == xp + 201,
            "the cooling mine opens its details without a second ore payout");
        Key(KeyCode.Escape);

        testTime = testTime.AddMinutes(1);
        yield return true;
        Require(InManor && IsArcadeFlagVisible(mine, CurrentTime), "return to the ready mining flag in the manor");
        Tap(GameFlag(mine));
        yield return true;
        Require(!InManor && !InWiltWarning && !InArcadeRoom && !InMainQuestDialog,
            $"the unobstructed side of the mining flag opens its stage selector: " +
            $"manor={InManor}, wilt={InWiltWarning}, room={InArcadeRoom}, quest={InMainQuestDialog}");
        var round = WorkshopBoard<MiningGame>();
        Key(KeyCode.Return);
        base.OnUpdate(TimeSpan.FromSeconds(.016));
        Require(round.HasPlayed && !round.Practice && Game.MiningPending,"ready game flag launches a rewarding mine round");
        yield return true; Capture("mine-flag-playing");
        foreach (int y in new[]{365,465,550}) foreach(int x in new[]{210,345,475,590})
            for(int i=0;i<14 && !round.IsResult;i++) { Tap(new(x,y)); base.OnUpdate(TimeSpan.FromSeconds(.315)); }
        for(int i=0;i<60 && !round.IsResult;i++) base.OnUpdate(TimeSpan.FromSeconds(1));
        Require(round.IsResult && round.RewardXp+round.RewardCoins>0,"an active mine round has a payable result");
        Key(KeyCode.Return); base.OnUpdate(TimeSpan.FromSeconds(.016));
        DateTimeOffset gamePaidAt = CurrentTime;
        Require(Game.Coins==coins+100+round.RewardCoins && Game.Experience==xp+201+round.RewardXp &&
            Game.ArcadeCooldownRemaining(mine, CurrentTime) == 86400 && Game.GetProduction(mine, CurrentTime)?.RemainingSeconds == 86340,
            "active mining pays only its minerals and starts only its own reward cooldown");
        DismissWorkshopNotices();

        testTime = oreCollectedAt.AddDays(1);
        yield return true;
        Require(Game.IsProductionReady(mine, CurrentTime) && Game.ArcadeCooldownRemaining(mine, CurrentTime) == 60 &&
            !IsArcadeFlagVisible(mine, CurrentTime), "the next ore flag is ready while the game timer continues");
        testTime = gamePaidAt.AddDays(1);
        yield return true;
        Require(Game.IsProductionReady(mine, CurrentTime) && IsArcadeFlagVisible(mine, CurrentTime),
            "a later game deadline can place its flag beside the already waiting ore");
        var oreBounds = ProductionFlagAt(mine);
        var gameBounds = ArcadeFlagAt(mine);
        int left = Math.Max(oreBounds.X, gameBounds.X), top = Math.Max(oreBounds.Y, gameBounds.Y);
        int right = Math.Min(oreBounds.X + oreBounds.Width, gameBounds.X + gameBounds.Width);
        int bottom = Math.Min(oreBounds.Y + oreBounds.Height, gameBounds.Y + gameBounds.Height);
        Require(left < right && top < bottom, "both flags share the mine's original anchor");
        coins = Game.Coins; xp = Game.Experience;
        Tap(new((left + right) / 2f, (top + bottom) / 2f));
        Require(InManor && !Game.MiningPending && Game.Coins == coins + 100 && Game.Experience == xp + 201 &&
            !Game.IsProductionReady(mine, CurrentTime) && IsArcadeFlagVisible(mine, CurrentTime),
            "a shared hit goes to the older ore flag and leaves the game ready");
        yield return true; Capture("mine-shared-flag-receipt");
        frameClockPaused = false;
        Console.WriteLine("D3D11 production shelf, lumber output, mine body and flag priority, and separate ore/game cooldowns passed.");
    }
}
