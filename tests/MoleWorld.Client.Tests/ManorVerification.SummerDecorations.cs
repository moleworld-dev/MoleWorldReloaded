using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifySummerDecorations()
    {
        const int peel = FarmGame.WatermelonPeelId, shower = FarmGame.CoolingShowerId, cart = FarmGame.IceCreamCartId;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        // Choose a reproducible tower purchase whose first ordinary prize roll is the peel.
        long purchase = testTime.ToUnixTimeMilliseconds();
        while (new Random(unchecked((int)(purchase ^ (purchase >> 32) ^ 0x9E3779B9L))).Next(100) < 70) purchase++;
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(purchase);
        var seed = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(seed, coins: 20000, experience: 4_974_250, shells: 500);
        Tile FreeNear(FarmGame game, int id, Tile near)
        {
            return (from x in Enumerable.Range(70, 38) from y in Enumerable.Range(10, 24)
                let t = new Tile(x, y) where game.CanPreviewPlacement(null, t, id, false, false)
                orderby Vector2.DistanceSquared(scene.Center(t), scene.Center(near)) select t).First();
        }
        Require(seed.SelectConstruction(FarmGame.WaterTowerId) &&
            seed.PlaceConstruction(FreeNear(seed, FarmGame.WaterTowerId, new(74, 22)), CurrentTime) &&
            seed.WaterNpcTower("lele", CurrentTime) && seed.WaterNpcTower("silt", CurrentTime), "place and fill the actual tower");
        testTime = testTime.AddHours(1);
        Require(seed.OpenWaterTowerRewards(CurrentTime) && seed.GetWaterTower(CurrentTime).Rewards.Single().Id == peel,
            "lock one peel in the tower");
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 152);
        Require(seed.DispatchResidents(CurrentTime) && seed.AvailableResidentCount == 1, "leave one resident in the manor");
        PrepareResidentCampaign();
        seed.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) seed.ReadAchievement(medal.Id);
        Storage.UserData.Write("manor/home.bin",seed.Save());
        Tap(new(512,686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "enter the test manor");
        frameClockPaused = true;

        Tile peelSite = FreeNear(Game, peel, new(84, 18));
        int beans = Game.Coins;
        var tower = Game.GetWaterTower(CurrentTime).Site!.Value;
        PanManorTo(tower,new(510,420)); yield return true;
        Tap(ToScreen(tower));
        ReadyTowerPreview();
        PanManorTo(peelSite,new(510,420)); yield return true;
        Tap(new(512,486)); yield return true;
        Require(EditingObject && Game.WaterTowerDraftId == peel && Game.InventoryCount(peel) == 0, "direct peel placement");
        if (PreviewTile != peelSite) DragBuilding(PreviewTile!.Value, peelSite);
        TapEditTool(0); yield return true;
        Require(Game.GetStructureId(peelSite) == peel && Game.Coins == beans && !Game.GiftInventory.ContainsKey(peel) &&
            Game.GetProduction(peelSite,CurrentTime) is { RemainingSeconds: 300 }, "gift placement starts a five-minute timer");
        Tile showerSite = FreeNear(Game,shower,new(92,19)), cartSite = FreeNear(Game,cart,new(99,19));
        var sites = new Dictionary<int, Tile> { [peel] = peelSite, [shower] = showerSite, [cart] = cartSite };
        int shells = Game.BonusCurrency;
        var roll = new DivineWindowRoll(0);
        Require(Game.BeginDivine(CurrentTime, roll), "start an ordinary five-round fortune");
        for (int i = 1; i < 5; i++) Require(Game.ContinueDivine(roll), "advance the fortune");
        Require(Game.ClaimDivine() && Game.PendingDivineItem == shower && Game.BeginDivinePlacement() &&
            Game.PlaceConstruction(showerSite, CurrentTime) && Game.GetProduction(showerSite,CurrentTime)?.RemainingSeconds == 1800,
            "place the round five shower with its thirty-minute cooldown");
        while (Game.PendingDivineItem != 0)
            Require(Game.BeginDivinePlacement() && Game.AbandonDivinePlacement(), "decline remaining decorations");
        Require(ManorStore.Merchandise(Game,14).Any(row=>row.Id == cart) && Game.SelectConstruction(cart) &&
            Game.PlaceConstruction(cartSite,CurrentTime) && Game.BonusCurrency == shells - 95 && Game.IsProductionReady(cartSite,CurrentTime),
            "the offline ice cream cart sells at its original price and starts ready");
        Require(scene.ActorFoot(Game.ResidentObjectCorner(cartSite)!.Value) == scene.BedFoot(cartSite) + new Vector2(90,-45) &&
            Game.FlipStructure(cartSite,CurrentTime), "the cart serves on the right and can be turned to face the other way");
        var placedAt = testTime;
        testTime = placedAt.AddMinutes(5).AddMilliseconds(-1);
        Require(!Game.IsProductionReady(peelSite,CurrentTime), "the tower prize is still cooling down one millisecond before the deadline");
        testTime = testTime.AddMilliseconds(1);
        Require(Game.IsProductionReady(peelSite,CurrentTime), "the peel becomes ready at five minutes");
        testTime = placedAt.AddMinutes(30);
        var bag = (Game.Coins, Game.BonusCurrency, Game.Experience);
        DateTimeOffset firstUse = testTime;
        double? peelFirstAnimation = null;
        foreach (var (id, ticks, seconds) in new[] { (peel,52,300), (shower,81,1800), (cart,90,3600), (peel,52,300) })
        {
            Tile target = sites[id];
            bool repeated = id == peel && testTime != firstUse;
            if (repeated) testTime = firstUse.AddSeconds(seconds);
            PanManorTo(target,new(510,410)); yield return true;
            var badge = ProductionFlagAt(target);
            Require(Game.IsProductionReady(target,CurrentTime), $"ready to use {id}");
            if (id == peel && !repeated)
                MatchScreenArt(Capture("01-ready-peel"),"Scenery_resident_dispatch",badge.X,badge.Y,5);
            var foot = scene.BedFoot(target) - scene.Center(target) + ToScreen(target);
            if (repeated) Tap(foot - new Vector2(0, 8));
            else if (id == shower) Tap(foot - new Vector2(0, 128));
            else Tap(new(badge.X + badge.Width/2, badge.Y + badge.Height/2));
            yield return true;
            Require(Game.AvailableResidentCount == 0 && Game.GetProduction(target,CurrentTime)?.RemainingSeconds == seconds,
                $"{id} calls the free resident and records the cooldown");
            Require(!Game.TryCollectProduction(target,CurrentTime) && bag == (Game.Coins,Game.BonusCurrency,Game.Experience),
                "interactive furniture cannot be collected as output");
            if (id == peel && !repeated)
            {
                var other = ProductionFlagAt(sites[shower]);
                Tap(new(other.X+other.Width/2, other.Y+other.Height/2)); yield return true;
                Require(Game.IsProductionReady(sites[shower],CurrentTime), "a second call with no free worker leaves the other flag ready");
                var bytes = Storage.UserData.Read("manor/home.bin");
                Require(bytes != null && FarmGame.TryLoad(scene.Map,bytes,CurrentTime,out var disk) && disk.GetStructureId(target) == id &&
                    disk.GetProduction(target,CurrentTime)?.RemainingSeconds == seconds && disk.AvailableResidentCount == 1,
                    "reopening during a trip keeps the object and cooldown and releases the transient resident");
            }
            double? start = null;
            for (int frame = 0; frame < 650 && Game.AvailableResidentCount == 0; frame++)
            {
                testTime = testTime.AddMilliseconds(125);
                base.OnUpdate(TimeSpan.FromSeconds(.125)); yield return true;
                if (PlacedInteractionPlayback(target) is not {} played || start.HasValue || frame < 1) continue;
                // On the repeat the previous finished clip may still be available until arrival.
                if (repeated && played.Started == peelFirstAnimation) continue;
                Require(Math.Abs((played.Ends - played.Started)*24 - ticks)<.001, "object plays exactly one original animation");
                var approach = id switch { peel => new Vector2(0,-30), shower => new(0,-90), _ => new(-90,-45) };
                Require(YaliFoodResidents.Single(w => w.Site == target).Position == scene.BedFoot(target) + approach,
                    "the resident reaches the source footprint vertex before the sprite is hidden");
                start = played.Started;
                if (id == peel && !repeated) peelFirstAnimation = played.Started;
                for (int f = 0; f < 5; f++)
                {
                    testTime = testTime.AddMilliseconds(125);
                    base.OnUpdate(TimeSpan.FromSeconds(.125));
                    yield return true;
                }
                var worldArt = art.Catalog.World(id)!.Value.Source;
                var item = ManorCatalog.Default.FindItem(id)!;
                var offset = id switch { peel => new Vector2(16,25), shower => new(54,174), _ => new(53,150) };
                float anchor = item.SizeX / (float)(item.SizeX + item.SizeY);
                if (Game.IsFlipped(target))
                {
                    anchor = 1 - anchor;
                    offset.X = worldArt.Width - offset.X;
                }
                var origin = new Vector2(MathF.Round(foot.X - worldArt.Width * anchor), MathF.Round(foot.Y - worldArt.Height)) + offset;
                string shot = id == peel ? (repeated ? "04-peel-repeat" : "02-peel-in-use") : $"{id}-in-use";
                MatchActorFrame(art, Capture(shot), origin, $"Scenery_obj_resident_{id}_data", $"Scenery_obj_resident_{id}", [0]);
            }
            Require(start.HasValue && Game.AvailableResidentCount == 1 && Game.GetStructureId(target) == id &&
                !Game.IsProductionReady(target,CurrentTime) && bag == (Game.Coins, Game.BonusCurrency,Game.Experience),
                $"animation ended, resident returned, {id} stayed in place, balances unchanged");
            Console.WriteLine($"{id}: flag/worker, {ticks}/24s clip, {seconds}s cooldown, object retained, no payout. Repeat: {repeated}.");
        }
    }
}
