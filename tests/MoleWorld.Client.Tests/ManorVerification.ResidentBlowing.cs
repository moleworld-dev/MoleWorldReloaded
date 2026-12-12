using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyResidentBlowing()
    {
        const int dandelion = 14502, bubbles = 14505, cooldown = 1800, blowAction = 14;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var seed = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(seed, coins: 2000, experience: 4_974_250, shells: 20);
        foreach (var (id, roll) in new[] { (dandelion, 0), (bubbles, 5) })
        {
            Require(seed.BeginDivine(CurrentTime, new DivineWindowRoll(0)) &&
                seed.ContinueDivine(new DivineWindowRoll(roll)) && seed.DivineRound == 2 &&
                seed.DivineRewardId == id && seed.ClaimDivine() && seed.StoredCount(id) == 1,
                $"round two of the fortune awards one {id} into storage");
        }
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 152);
        Require(seed.DispatchResidents(CurrentTime) && seed.AvailableResidentCount == 1, "leave one available manor resident");
        PrepareResidentCampaign();
        seed.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) seed.ReadAchievement(medal.Id);
        Storage.UserData.Write("manor/home.bin", seed.Save());
        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "open the isolated manor");
        frameClockPaused = true;

        var balances = (Game.Coins, Game.BonusCurrency, Game.Experience);
        var sites = new Dictionary<int, Tile>();
        foreach (var (id, near) in new[] { (dandelion, new Tile(84, 18)), (bubbles, new Tile(92, 19)) })
        {
            Tile site = (from x in Enumerable.Range(70, 38) from y in Enumerable.Range(10, 24)
                         let tile = new Tile(x, y)
                         where Game.CanPreviewPlacement(null, tile, id, false, false)
                         orderby Vector2.DistanceSquared(scene.Center(tile), scene.Center(near))
                         select tile).First();
            Require(Game.PlaceStored(id, 0, site, false, CurrentTime) && Game.StoredCount(id) == 0 &&
                Game.GetStructureId(site) == id && Game.GetProduction(site, CurrentTime)?.RemainingSeconds == cooldown &&
                balances == (Game.Coins, Game.BonusCurrency, Game.Experience),
                $"placing {id} consumes its stored copy and starts a thirty-minute cooldown without XP");
            sites.Add(id, site);
        }

        testTime = testTime.AddSeconds(cooldown).AddMilliseconds(-1);
        Require(sites.Values.All(site => !Game.IsProductionReady(site, CurrentTime)), "both decorations are cooling down one millisecond before the deadline");
        testTime = testTime.AddMilliseconds(1);
        var firstUse = testTime;
        foreach (var (id, repeated) in new[] { (dandelion, false), (bubbles, false), (dandelion, true) })
        {
            if (repeated) testTime = firstUse.AddSeconds(cooldown);
            Tile site = sites[id];
            var leftCorner = scene.BedFoot(site) + new Vector2(-30, -15);
            Require(Game.ResidentObjectCorner(site) is { } corner && scene.ActorFoot(corner) == leftCorner,
                $"{id} uses the original left corner");
            PanManorTo(site, new(510, 410)); yield return true;
            Require(Game.IsProductionReady(site, CurrentTime) && !Game.TryCollectProduction(site, CurrentTime) &&
                BlowingParticleCount(site) == 0, $"{id} is ready for a resident call without collectible output");
            var flag = ProductionFlagAt(site);
            string shot = repeated ? $"{id}-repeat" : id.ToString();
            MatchScreenArt(Capture(shot + "-ready"), "Scenery_resident_dispatch", flag.X, flag.Y, 5);
            Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2)); yield return true;
            Require(Game.AvailableResidentCount == 0 && Game.GetProduction(site, CurrentTime)?.RemainingSeconds == cooldown,
                $"the flag for {id} calls the available resident and resets the cooldown");
            if (id == dandelion && !repeated)
            {
                var saved = Storage.UserData.Read("manor/home.bin");
                Require(saved != null && FarmGame.TryLoad(scene.Map, saved, CurrentTime, out var restored) &&
                    restored.GetStructureId(site) == id && restored.GetProduction(site, CurrentTime)?.RemainingSeconds == cooldown &&
                    restored.AvailableResidentCount == 1,
                    "reopening preserves the cooldown and decoration while releasing the transient resident");
            }

            DateTimeOffset? arrived = null;
            bool emitted = false;
            for (int frame = 0; frame < 650 && Game.AvailableResidentCount == 0; frame++)
            {
                testTime = testTime.AddMilliseconds(125);
                base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
                if (arrived == null && YaliFoodResidents.FirstOrDefault(worker => worker.Site == site) is { Action: blowAction } actor)
                {
                    Require(actor.Position == leftCorner && BlowingParticleCount(site) == 0,
                        "the resident reaches the left corner and starts blowing before particles appear");
                    arrived = testTime;
                }
                if (arrived != null && testTime < arrived.Value.AddSeconds(1))
                    Require(BlowingParticleCount(site) == 0, "the source waits one second before starting the emitter");
                if (emitted || BlowingParticleCount(site) < 5) continue;
                Require(arrived.HasValue && Game.AvailableResidentCount == 0, "particles appear during the resident's blowing interaction");
                var image = Capture(shot + "-blowing");
                if (!repeated)
                    MatchActorFrame(art, image, leftCorner - scene.Center(site) + ToScreen(site), "Actor_mole_data", "Actor_mole", [blowAction]);
                emitted = true;
            }
            Require(arrived?.AddSeconds(4) == testTime && emitted && BlowingParticleCount(site) == 0 && Game.AvailableResidentCount == 1 &&
                !YaliFoodResidents.Any(worker => worker.Site == site) && Game.GetStructureId(site) == id &&
                !Game.IsProductionReady(site, CurrentTime) && balances == (Game.Coins, Game.BonusCurrency, Game.Experience),
                $"{shot}: the effect clears, the resident returns, and the decoration remains without a payout");
            if (id == dandelion && !repeated)
            {
                var rest = art.Catalog.FirstVariant(id)!.Value;
                var foot = scene.BedFoot(site) - scene.Center(site) + ToScreen(site);
                MatchScreenArt(Capture(shot + "-rest"), rest.Id, (int)MathF.Round(foot.X - rest.Source.Width * .5f),
                    (int)MathF.Round(foot.Y) - rest.Source.Height, 5, rest.Source);
            }
            Console.WriteLine($"{shot}: original flag and left corner, resident action {blowAction}, particles cleared, {cooldown}s cooldown, no payout.");
        }
    }
}
